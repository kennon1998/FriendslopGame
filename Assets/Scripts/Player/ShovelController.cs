using System.Collections.Generic;
using UnityEngine;
using Friendslop.Common;
using UnityEngine.Rendering;
using Unity.Netcode;

namespace Friendslop.Player
{
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(CapsuleCollider))]
    public class ShovelController : NetworkBehaviour
    {
        [Header("References")]
        public ShovelType shovelType;

        [Header("First Person")]
        public float mouseSensitivity = 2f;
        [Tooltip("Camera height above the feet; about the cat's head")]
        public float eyeHeight = 1.0f;
        [Tooltip("Added to ShovelType.digRange so you can reach blocks under other players")]
        public float reachBonus = 2f;

        [Header("Movement")]
        [Tooltip("Scales every shovel type's move speed (0.8 = 20% slower)")]
        public float speedMultiplier = 0.8f;
        [Tooltip("Ice Floor: how quickly you can change velocity (m/s per second)")]
        public float iceAcceleration = 4f;

        [Header("Body")]
        [Tooltip("Narrower than a block so you drop through a single dug hole")]
        public float bodyRadius = 0.3f;
        public float bodyHeight = 1.2f;

        // Owner side (highlight + aim); the server uses ServerDigReach
        public float DigReach => ReachFor(HasEffect(Game.PowerUpType.LongShovel));
        private float ReachFor(bool longShovel) =>
            longShovel ? Game.PowerUps.LongShovelReach : (shovelType != null ? shovelType.digRange : 2.5f) + reachBonus;

        // The shovel this machine controls; the camera and view model follow it
        public static ShovelController Local { get; private set; }

        // Every spawned player on this peer (block decay checks what each one stands on)
        public static readonly List<ShovelController> All = new();

        // ===================== Identity (people and bots) =====================
        // PlayerId says WHICH CAT this is: a person's client id, or for a bot (BotManager) a reserved
        // id from BotIdBase up that the host sets before spawning it. Use it for scores, colors,
        // upgrades and blame. OwnerClientId only says which connection runs it: bots belong to the
        // host, so on the host IsOwner is true for them too. IsMine = the person at this machine.

        public const ulong BotIdBase = 1000000;
        private NetworkVariable<ulong> netPlayerId = new(ulong.MaxValue);
        private NetworkVariable<int> netBotDifficulty = new(1);
        private NetworkVariable<int> netBossType = new(-1); // BossType.All index, -1 = a cat

        public ulong PlayerId => netPlayerId.Value != ulong.MaxValue ? netPlayerId.Value : OwnerClientId;
        public bool IsBot => netPlayerId.Value != ulong.MaxValue && netPlayerId.Value >= BotIdBase;
        public bool IsMine => IsOwner && !IsBot;
        public int BotDifficulty => netBotDifficulty.Value;
        public int BossIndex => netBossType.Value;
        public BossType Boss { get; private set; } // set on spawn for a boss bot, on every machine
        public bool CanDig => Boss == null || Boss.canDig;

        // Host, before Spawn: make this cat a bot (bossType -1), or a boss bot
        public void InitBot(ulong botId, int difficulty, int bossType = -1)
        {
            netPlayerId.Value = botId;
            netBotDifficulty.Value = difficulty;
            netBossType.Value = BossType.Get(bossType) != null ? bossType : -1;
        }

        public void SetBotDifficulty(int difficulty)
        {
            if (IsServer && IsBot) netBotDifficulty.Value = Mathf.Clamp(difficulty, 0, 2);
        }

        public static ShovelController ById(ulong playerId)
        {
            foreach (var s in All)
                if (s != null && s.PlayerId == playerId) return s;
            return null;
        }

        // A bot's controls, set every frame by its BotBrain on the host (people use GameInput)
        [System.NonSerialized] public Vector2 botMove;
        [System.NonSerialized] public bool botJump, botDig;
        [System.NonSerialized] public float botYaw, botPitch;

        // Fired on the owner each time a dig swing starts (drives the view model animation)
        public event System.Action OnDig;

        public float Yaw => yaw;
        public float Pitch => pitch;
        public Vector3 EyePosition => transform.position + Vector3.up * eyeHeight;
        public Vector3 LookDirection => Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
        public bool IsMoving => moveInput.sqrMagnitude > 0.01f;
        public bool IsGrounded => isGrounded;
        public bool IsDigging => netIsDigging.Value; // synced, so the host sees anyone swinging
        public bool OnSlope => slippery != null; // on a Funnel slope: sliding, no grip, no jumps

        // Host: park a knocked-out bot in place (no gravity) until the next round, or let it go
        public void BotHold(bool hold)
        {
            if (!IsBot || rb == null || rb.isKinematic) return;
            rb.useGravity = !hold;
            if (hold) rb.linearVelocity = Vector3.zero;
        }

        private Rigidbody rb;
        private ShovelModelGenerator modelGen;
        private bool isGrounded;
        private float lastDigTime;
        private float wobbleTimer;
        private float tilt;
        private float yaw;
        private float pitch;
        private Vector3 moveInput;

        private NetworkVariable<Vector3> netPosition = new(writePerm: NetworkVariableWritePermission.Owner);
        private NetworkVariable<Quaternion> netRotation = new(writePerm: NetworkVariableWritePermission.Owner);
        // Sent with position so other machines can predict slightly ahead instead of trailing
        private NetworkVariable<Vector3> netVelocity = new(writePerm: NetworkVariableWritePermission.Owner);

        [Header("Remote Smoothing")]
        [Tooltip("How far ahead (seconds) other players are predicted from their last known speed")]
        public float remoteLead = 0.06f;
        [Tooltip("Smoothing time for other players' movement")]
        public float remoteSmoothTime = 0.05f;
        private Vector3 remoteSmoothVelocity;
        private NetworkVariable<bool> netIsDigging = new(writePerm: NetworkVariableWritePermission.Owner);

        public override void OnNetworkSpawn()
        {
            // Pick a shovel by client id so every peer resolves the same type without syncing it
            if (shovelType == null)
            {
                var types = Resources.LoadAll<ShovelType>("ShovelTypes");
                System.Array.Sort(types, (a, b) => string.CompareOrdinal(a.name, b.name));
                if (types.Length > 0)
                    shovelType = types[(int)(PlayerId % (ulong)types.Length)];
            }

            // A boss: its body size and stats (same shovel look), applied before the body is built
            Boss = IsBot ? BossType.Get(netBossType.Value) : null;
            if (Boss != null)
            {
                shovelType = Boss.MakeShovel(shovelType);
                bodyHeight = Boss.bodyHeight;
                bodyRadius = Boss.bodyRadius;
                eyeHeight = Boss.bodyHeight * 0.8f;
            }

            var capsule = GetComponent<CapsuleCollider>();
            capsule.radius = bodyRadius;
            capsule.height = bodyHeight;
            capsule.center = new Vector3(0f, bodyHeight / 2f, 0f);

            // Frictionless body: with friction, pushing into a block's side while airborne
            // pins you to it. Movement sets velocity directly, so ground grip isn't needed.
            capsule.sharedMaterial = new PhysicsMaterial("ShovelBody")
            {
                dynamicFriction = 0f,
                staticFriction = 0f,
                frictionCombine = PhysicsMaterialCombine.Minimum,
                bounciness = 0f,
                bounceCombine = PhysicsMaterialCombine.Minimum,
            };

            if (GetComponent<MovementSounds>() == null) gameObject.AddComponent<MovementSounds>(); // steps, landings, falling out
            if (GetComponent<BurningFx>() == null) gameObject.AddComponent<BurningFx>();           // flames while on fire (Hellfire)

            modelGen = GetComponent<ShovelModelGenerator>();
            if (modelGen != null && shovelType != null)
            {
                modelGen.shovelType = shovelType;
                modelGen.boss = Boss;
                modelGen.shape = shovelType.shape;
                modelGen.customModelTint = Game.PlayerColors.TintFor(PlayerId);
                // Model is ~2 units tall around its root; fit it to the body
                modelGen.modelOffset = new Vector3(0f, bodyHeight / 2f, 0f);
                modelGen.BuildModel();
                modelGen.ModelRoot.localScale = Vector3.one * (bodyHeight / 2f);
            }

            rb = GetComponent<Rigidbody>();
            rb.mass = shovelType != null ? shovelType.mass : 1f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.constraints = RigidbodyConstraints.FreezeRotation;

            spawnTime = Time.time;
            if (!All.Contains(this)) All.Add(this);
            gameObject.AddComponent<UpgradeVisuals>(); // everyone sees what you bought
            if (IsMine)
            {
                Local = this;
                EnsureFirstPersonCamera();
                yaw = transform.eulerAngles.y;
                SubmitNameServerRpc(Game.PlayerProfile.LocalName);
                gameObject.AddComponent<AbilityInput>();
                gameObject.AddComponent<CoinCollector>();
            }
            else
            {
                if (!IsOwner) rb.isKinematic = true; // other people's cats (and bots, on clients) follow the network
                UI.Nameplate.Attach(transform, PlayerId, bodyHeight); // you don't need your own
            }
            if (IsBot && IsServer)
            {
                yaw = botYaw = transform.eulerAngles.y;
                gameObject.AddComponent<BotBrain>(); // the host drives its bots
            }
        }

        public override void OnNetworkDespawn()
        {
            if (Local == this) Local = null;
            All.Remove(this);
        }

        public override void OnDestroy()
        {
            All.Remove(this);
            base.OnDestroy();
        }

        // First person hides our own mesh (the camera is inside it) but keeps its shadow
        public void SetBodyVisible(bool visible)
        {
            if (modelGen == null || modelGen.ModelRoot == null) return;
            var mode = visible ? ShadowCastingMode.On : ShadowCastingMode.ShadowsOnly;
            foreach (var r in modelGen.ModelRoot.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = mode;
        }

        // Scenes built before first person still carry the old top-down SpleefCamera;
        // upgrade them at runtime so re-running Setup Full Scene isn't required
        private static void EnsureFirstPersonCamera()
        {
            var cam = UnityEngine.Camera.main;
            if (cam == null) return;

            var oldCam = cam.GetComponent<Friendslop.Camera.SpleefCamera>();
            if (oldCam != null) oldCam.enabled = false;

            if (cam.GetComponent<Friendslop.Camera.FirstPersonCamera>() == null)
            {
                cam.gameObject.AddComponent<Friendslop.Camera.FirstPersonCamera>();
                cam.nearClipPlane = 0.05f;
                cam.fieldOfView = 75f;
            }
            if (cam.GetComponent<ShovelViewModel>() == null)
                cam.gameObject.AddComponent<ShovelViewModel>();
        }

        private void Update()
        {
            if (!IsOwner || !IsSpawned) return;

            HandleLook();
            GatherInput();
            HandleWobble();
            UpdateTarget();
            HandleDigInput();
            CheckPickups();
            ReportStep();
            CheckMeow();

            netPosition.Value = transform.position;
            netRotation.Value = transform.rotation;
            netVelocity.Value = rb.linearVelocity;
        }

        private void FixedUpdate()
        {
            if (!IsOwner || !IsSpawned) return;
            if (IsGhost) { GhostMove(); return; } // knocked out: fly around as a ghost

            CheckSlippery();
            ApplyMovement();
            ApplyFeatherFall();
            CheckGrounded();
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;

            UpdateEffectVisuals();

            if (!IsOwner)
            {
                // Predict a little ahead along their velocity, then smooth toward it.
                // Big jumps (respawn teleports) snap instead of sliding across the arena.
                Vector3 target = netPosition.Value + netVelocity.Value * remoteLead;
                if ((target - transform.position).sqrMagnitude > 9f)
                {
                    transform.position = target;
                    remoteSmoothVelocity = Vector3.zero;
                }
                else
                {
                    transform.position = Vector3.SmoothDamp(transform.position, target, ref remoteSmoothVelocity, remoteSmoothTime);
                }
                transform.rotation = Quaternion.Slerp(transform.rotation, netRotation.Value, 1f - Mathf.Exp(-25f * Time.deltaTime));
            }

            // Forward chop while digging: seen by others, and by you in third person
            var root = modelGen != null ? modelGen.ModelRoot : null;
            if (root != null)
            {
                Quaternion target = netIsDigging.Value ? Quaternion.Euler(40f, 0f, 0f) : Quaternion.identity;
                root.localRotation = Quaternion.Slerp(root.localRotation, target, Time.deltaTime * 20f);
            }
        }

        private static bool LookActive => Cursor.lockState == CursorLockMode.Locked;

        private void HandleLook()
        {
            if (IsBot) { yaw = botYaw; pitch = Mathf.Clamp(botPitch, -85f, 85f); return; } // BotBrain aims
            if (!LookActive) return;
            // Mouse or right stick (GameInput)
            Vector2 look = GameInput.LookDegrees(mouseSensitivity, Game.GameSettings.MouseSensitivity);
            yaw += look.x;
            pitch = Mathf.Clamp(pitch - look.y, -85f, 85f);
        }

        private void GatherInput()
        {
            // Paused (your menu, or someone else paused everyone): your cat stands still
            if ((!IsBot && UI.PauseMenu.IsOpen) || (gameManager != null && gameManager.IsPaused))
            {
                moveInput = Vector3.zero;
                return;
            }

            // Watching another cat (ghost follow-cam): your ghost waits where it is
            if (!IsBot && Friendslop.Camera.FirstPersonCamera.Following)
            {
                moveInput = Vector3.zero;
                return;
            }

            // WASD / arrows / left stick
            Vector2 stick = IsBot ? Vector2.ClampMagnitude(botMove, 1f) : GameInput.Move;
            float h = stick.x, v = stick.y;
            if (HasEffect(Game.PowerUpType.ReverseControls)) h = -h;
            moveInput = Vector3.ClampMagnitude(Quaternion.Euler(0f, yaw, 0f) * new Vector3(h, 0f, v), 1f);

            // Forgiving jumps: still works just after the floor crumbles away (coyote time), and a
            // press just before landing goes off on landing (jump buffer)
            if (IsBot ? botJump : GameInput.JumpPressed) jumpPressedAt = Time.time;
            botJump = false;
            if (isGrounded) { lastGroundedAt = Time.time; airJumpsLeft = (shovelType != null ? shovelType.airJumps : 0) + (IsPoweredUp ? 1 : 0); }
            bool wantsJump = Time.time - jumpPressedAt <= JumpBufferSeconds;
            bool canJump = Time.time - lastGroundedAt <= CoyoteSeconds && Time.time - lastJumpAt > 0.25f;
            // Double jump (bosses): a jump in mid-air, once the first one has had a moment
            // (never off a Funnel slope: air jumps were how bosses climbed back up and got stuck)
            bool airJump = !canJump && !isGrounded && slippery == null && airJumpsLeft > 0 && Time.time - lastJumpAt > 0.2f;
            if (wantsJump && (canJump || airJump) && !IsStunned && !IsGhost)
            {
                if (!canJump) airJumpsLeft--;
                jumpPressedAt = lastGroundedAt = -100f;
                lastJumpAt = Time.time;
                float jumpForce = (shovelType != null ? shovelType.jumpForce : 6f) * JumpUpgradeMultiplier * (IsPoweredUp ? Boss.powerUpJump : 1f);
                if (HasEffect(Game.PowerUpType.SuperJump))
                {
                    jumpForce *= Game.PowerUps.SuperJumpMultiplier;
                    Audio.SoundFx.Play2D(Audio.Sound.SuperJump, 0.5f, Random.Range(0.95f, 1.1f));
                }
                // Already dropping (a coyote jump): start from level so the jump isn't eaten
                var fall = rb.linearVelocity;
                // (an air jump always starts from level, so it's the same height every time)
                if (fall.y < 0f || !canJump) rb.linearVelocity = new Vector3(fall.x, 0f, fall.z);
                rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
            }
        }

        private const float CoyoteSeconds = 0.12f, JumpBufferSeconds = 0.12f;
        private float lastGroundedAt = -100f, jumpPressedAt = -100f, lastJumpAt = -100f;
        private int airJumpsLeft;
        public int AirJumpsLeft => airJumpsLeft; // the owner's count (bots: the host)

        private void ApplyMovement()
        {
            // Just got batted: no steering for a moment, or the launch would be cancelled instantly
            if (Time.time < launchedUntil) return;

            // Sword stun: rooted to the spot (still falls if the floor goes)
            if (IsStunned)
            {
                rb.linearVelocity = new Vector3(0f, rb.linearVelocity.y, 0f);
                return;
            }

            float speed = (shovelType != null ? shovelType.moveSpeed : 6f) * speedMultiplier * CurrentBuffMultiplier;
            // Leapers (the Gorilla) carry more speed through the air, so their jumps go further
            if (!isGrounded && shovelType != null) speed *= shovelType.airSpeedMultiplier;
            if (IsPoweredUp) speed *= Boss.powerUpSpeed; // a boss just landed a stun
            Vector3 targetVelocity = moveInput * speed;
            Vector3 velocityChange = targetVelocity - new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);

            // On a Funnel slope: barely any steering, and a push downhill on top of gravity
            if (slippery != null)
            {
                velocityChange = Vector3.ClampMagnitude(velocityChange, 0.8f * Time.fixedDeltaTime);
                Vector3 downhill = Vector3.ProjectOnPlane(Vector3.down, slopeNormal).normalized;
                rb.AddForce(downhill * slippery.slideAcceleration, ForceMode.Acceleration);
                rb.AddForce(velocityChange, ForceMode.VelocityChange);
                return;
            }

            // Ice Floor: almost no traction, so you keep sliding and turn slowly
            if (HasEffect(Game.PowerUpType.IceFloor) || OnEnemyIcePatch)
                velocityChange = Vector3.ClampMagnitude(velocityChange, iceAcceleration * Time.fixedDeltaTime);

            rb.AddForce(velocityChange, ForceMode.VelocityChange);
        }

        private Game.SlipperySurface slippery; // the slope under our feet, if any
        private Vector3 slopeNormal = Vector3.up;

        // A slippery surface just under the feet? (A longer ray than the ground check: on a steep
        // slope the capsule's side touches first, so the surface sits further below its center.)
        private void CheckSlippery()
        {
            slippery = null;
            if (Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, out RaycastHit hit, 1f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                slippery = hit.collider.GetComponent<Game.SlipperySurface>();
                slopeNormal = hit.normal;
            }
        }

        private void CheckGrounded()
        {
            bool wasGrounded = isGrounded;
            isGrounded = Physics.Raycast(transform.position + Vector3.up * 0.1f, Vector3.down, 0.3f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) && slippery == null; // no jumping back up a slope

            if (!wasGrounded && isGrounded && shovelType != null && !HasFeatherFall)
            {
                transform.localScale = new Vector3(1.2f, 0.8f, 1.2f);
                StartCoroutine(BounceBack());
            }
        }

        private System.Collections.IEnumerator BounceBack()
        {
            float t = 0f;
            while (t < 0.2f)
            {
                t += Time.deltaTime;
                float progress = t / 0.2f;
                float scaleX = Mathf.Lerp(1.2f, 1f, progress);
                float scaleY = Mathf.Lerp(0.8f, 1f, progress);
                transform.localScale = new Vector3(scaleX, scaleY, scaleX);
                yield return null;
            }
            transform.localScale = Vector3.one;
        }

        // Body faces where you look; wobble is a side-to-side roll others can see
        private void HandleWobble()
        {
            float wobble = shovelType != null ? shovelType.wobbleFactor : 0f;
            if (IsMoving)
            {
                wobbleTimer += Time.deltaTime * 10f;
                tilt = Mathf.Sin(wobbleTimer) * wobble * 15f;
            }
            else
            {
                wobbleTimer = 0f;
                tilt = Mathf.Lerp(tilt, 0f, Time.deltaTime * 8f);
            }

            Quaternion rotation = Quaternion.Euler(0f, yaw, tilt);
            rb.rotation = rotation;
            transform.rotation = rotation;
        }

        private Game.BreakableBlock targetBlock;

        // Same ray the server uses, so the highlighted block is exactly what a dig will hit
        // Shared hit buffer: these casts run every frame, so avoid allocating new arrays
        private static readonly RaycastHit[] HitBuffer = new RaycastHit[32];
        private static readonly IComparer<RaycastHit> ByDistance = Comparer<RaycastHit>.Create((a, b) => a.distance.CompareTo(b.distance));

        private static Game.BreakableBlock FindBlock(Vector3 origin, Vector3 direction, float range)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, HitBuffer, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            System.Array.Sort(HitBuffer, 0, count, ByDistance);
            for (int i = 0; i < count; i++)
            {
                var col = HitBuffer[i].collider;
                var block = col.GetComponent<Game.BreakableBlock>();
                if (block != null) return block;
                if (col.GetComponentInParent<ShovelController>() != null) continue; // players (ourselves included) don't block
                return null; // a wall or Stone Garden pillar is in the way
            }
            return null;
        }

        // Where the crosshair points, as a direction from our eyes. In third person the camera
        // sits behind us, so cast from the camera first, then aim the dig from the eyes at that point.
        private Vector3 AimDirection()
        {
            if (IsBot) return LookDirection; // a bot aims with its own head, not the host's camera
            var cam = UnityEngine.Camera.main;
            if (cam == null) return LookDirection;

            Vector3 camPos = cam.transform.position;
            Vector3 camFwd = cam.transform.forward;
            Vector3 aimPoint = camPos + camFwd * 30f;

            int count = Physics.RaycastNonAlloc(camPos, camFwd, HitBuffer, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            for (int i = 0; i < count; i++)
            {
                var hit = HitBuffer[i];
                if (hit.collider.attachedRigidbody == rb) continue; // our own body
                if (hit.distance < best) { best = hit.distance; aimPoint = hit.point + camFwd * 0.05f; }
            }

            Vector3 dir = aimPoint - EyePosition;
            return dir.sqrMagnitude > 0.0001f ? dir.normalized : LookDirection;
        }

        private Game.GameManager gameManager;

        private bool DiggingAllowed
        {
            get
            {
                if (gameManager == null) gameManager = Game.GameManager.Instance;
                return gameManager == null || gameManager.DiggingAllowed;
            }
        }

        private void UpdateTarget()
        {
            if (IsBot) return; // the highlight is for the person at this machine
            var block = LookActive && DiggingAllowed ? FindBlock(EyePosition, AimDirection(), DigReach) : null;
            if (block == targetBlock) return;

            if (targetBlock != null) targetBlock.SetHighlighted(false);
            targetBlock = block;
            if (targetBlock != null) targetBlock.SetHighlighted(true);
        }

        private void HandleDigInput()
        {
            if (IsBot) { if (botDig) TryDig(); return; } // BotBrain decides when
            // Only while the cursor is captured, so clicking menus never digs
            if (LookActive && GameInput.DigHeld) // left mouse / right trigger
            {
                if (IsGhost) TryBoo(); else TryDig();
            }
        }

        private void TryDig()
        {
            if (shovelType == null || !DiggingAllowed || !CanDig) return;
            if (IsStunned) return;
            if (Time.time - lastDigTime < DigCooldown) return;

            // Shop weapon: swinging at a cat up close hits them instead of digging
            var weapon = Upgrades != null ? Upgrades.GetWeapon(PlayerId) : null;
            if (weapon != null && Time.time - lastWeaponTime >= WeaponCooldown(weapon.type))
            {
                var victim = FindPlayer(EyePosition, AimDirection(), WeaponReach);
                if (victim != null)
                {
                    lastDigTime = lastWeaponTime = Time.time;
                    netIsDigging.Value = true;
                    OnDig?.Invoke();
                    WeaponHitServerRpc(victim.PlayerId);
                    StartCoroutine(ResetDigFlag());
                    return;
                }
            }

            // Bat: swinging at a nearby cat hits them instead of digging
            if (HasEffect(Game.PowerUpType.Bat) && Time.time - lastBatTime >= Game.PowerUps.BatCooldown)
            {
                var victim = FindPlayer(EyePosition, AimDirection(), Game.PowerUps.BatReach);
                if (victim != null)
                {
                    lastDigTime = lastBatTime = Time.time;
                    netIsDigging.Value = true;
                    OnDig?.Invoke();
                    BatHitServerRpc(victim.PlayerId);
                    StartCoroutine(ResetDigFlag());
                    return;
                }
            }

            lastDigTime = Time.time;
            netIsDigging.Value = true;
            OnDig?.Invoke();
            Audio.SoundFx.Play2D(Audio.Sound.DigSwing, 0.5f, Random.Range(0.9f, 1.15f));

            // Clients break the block on their own screen right away; the server confirms (or the
            // block pops back if it disagrees). The host is the server, so it never needs to guess.
            if (!IsServer && targetBlock != null) targetBlock.PredictBreak();

            DigRequestServerRpc(EyePosition, AimDirection());

            StartCoroutine(ResetDigFlag());
        }

        private System.Collections.IEnumerator ResetDigFlag()
        {
            yield return new WaitForSeconds(0.15f);
            netIsDigging.Value = false;
        }

        // Range and radius come from the server's copy of the shovel type, never from the client
        [ServerRpc]
        private void DigRequestServerRpc(Vector3 origin, Vector3 direction)
        {
            // Blocks are unbreakable during the 3-2-1 countdown and between rounds
            if (shovelType == null || !DiggingAllowed || !CanDig) return; // a non-digging boss (Cheetah) never digs

            // Reject digs from somewhere the server doesn't think this player's eyes are
            if ((origin - EyePosition).sqrMagnitude > 9f) return;

            if (!TakeServerDigToken()) return;

            int radius = ServerDigRadius; // includes Big Dig
            direction = direction.sqrMagnitude > 0f ? direction.normalized : Vector3.down;

            // Looks through players (including our own capsule) to the first block
            var block = FindBlock(origin, direction, ReachFor(ServerHasEffect(Game.PowerUpType.LongShovel)));
            if (block == null) return;

            block.BreakBlock(PlayerId);
            if (radius > 1)
                BreakNeighbors(block.transform.position, radius);

            // Dig Radius upgrade (server's synced copy): one extra block per stack, in a line
            // from the dug block in the direction you're facing
            int extra = Upgrades != null ? Upgrades.GetExtraDigBlocks(PlayerId) : 0;
            if (extra > 0) BreakInLine(block.transform.position, direction, extra);
        }

        private void BreakInLine(Vector3 center, Vector3 direction, int count)
        {
            Vector3 flat = new Vector3(direction.x, 0f, direction.z);
            if (flat.sqrMagnitude < 0.0001f) flat = new Vector3(transform.forward.x, 0f, transform.forward.z); // looking straight down
            // Snap to the grid: whichever of x / z you're facing more along
            Vector3 step = Mathf.Abs(flat.x) > Mathf.Abs(flat.z) ? new Vector3(Mathf.Sign(flat.x), 0f, 0f) : new Vector3(0f, 0f, Mathf.Sign(flat.z));
            for (int i = 1; i <= count; i++)
            {
                foreach (var col in Physics.OverlapSphere(center + step * i, 0.3f))
                {
                    var next = col.GetComponent<Game.BreakableBlock>();
                    if (next != null) next.BreakBlock(PlayerId);
                }
            }
        }

        // Server-side dig rate limit, so a modified client can't dig faster than its shovel's
        // cooldown. A small burst is allowed because lag can deliver several digs at once;
        // on average it still can't beat one dig per cooldown.
        const float DigBurst = 3f;
        private float serverDigTokens = DigBurst;
        private float serverDigTokensAt;

        private bool TakeServerDigToken()
        {
            float cooldown = Mathf.Max(0.05f, DigCooldown);
            serverDigTokens = Mathf.Min(DigBurst, serverDigTokens + (Time.time - serverDigTokensAt) / cooldown);
            serverDigTokensAt = Time.time;
            if (serverDigTokens < 1f) return false;
            serverDigTokens -= 1f;
            return true;
        }

        private void BreakNeighbors(Vector3 center, int radius)
        {
            float blockSize = 1f;
            for (int x = -(radius - 1); x <= (radius - 1); x++)
            {
                for (int z = -(radius - 1); z <= (radius - 1); z++)
                {
                    if (x == 0 && z == 0) continue;
                    Vector3 checkPos = center + new Vector3(x * blockSize, 0f, z * blockSize);
                    Collider[] hits = Physics.OverlapSphere(checkPos, 0.3f);
                    foreach (var col in hits)
                    {
                        var block = col.GetComponent<Game.BreakableBlock>();
                        if (block != null) block.BreakBlock(PlayerId);
                    }
                }
            }
        }

        private void OnTriggerEnter(Collider other)
        {
            if (other.CompareTag("DeathZone") && IsOwner)
            {
                Debug.Log($"[Friendslop] Fell out at {transform.position} after {Time.time - spawnTime:0.0}s " +
                          $"(last dig {(lastDigTime > 0f ? $"{Time.time - lastDigTime:0.0}s ago" : "never")})");
                NotifyEliminatedServerRpc();
            }
        }

        private float spawnTime;

        // ===================== Step reports (block decay) =====================

        private Game.BreakableBlock lastStepBlock;

        // Tell the server the moment we step onto a new block, from our exact position
        private void ReportStep()
        {
            if (IsGhost) { lastStepBlock = null; return; } // ghosts don't crumble blocks
            // Outside a live round, forget the last block, so standing still when "GO" hits
            // still counts as stepping on it
            if (!DiggingAllowed) { lastStepBlock = null; return; }

            var block = Game.ArenaManager.BlockUnder(transform.position);
            if (block == lastStepBlock) return;
            lastStepBlock = block;
            if (block == null || block.IsBroken) return;
            var arena = Game.ArenaManager.Instance;
            if (arena == null) return;
            if (IsBot) arena.ServerStep(this, block.NetworkObjectId); // bots run on the host
            else arena.ReportStepServerRpc(block.NetworkObjectId);
        }

        // ===================== Name =====================

        [ServerRpc]
        private void SubmitNameServerRpc(string requestedName)
        {
            if (gameManager == null) gameManager = Game.GameManager.Instance;
            gameManager?.SetPlayerName(PlayerId, requestedName);
        }

        // ===================== Power-up effects =====================
        // Tracked on every peer: the owner uses them for gameplay (movement, input, camera),
        // everyone uses them for visuals (mud on slowed players, the glowing Big Dig shovel).

        private readonly Dictionary<Game.PowerUpType, float> effectEndsAt = new();
        // Server only: effects whose rules the server enforces (dig radius, reach, bat hits)
        private readonly Dictionary<Game.PowerUpType, float> serverEffectEndsAt = new();
        private bool ServerHasEffect(Game.PowerUpType type) => serverEffectEndsAt.TryGetValue(type, out float end) && Time.time < end;

        public bool HasEffect(Game.PowerUpType type) => effectEndsAt.TryGetValue(type, out float end) && Time.time < end;
        public float EffectTimeLeft(Game.PowerUpType type) => effectEndsAt.TryGetValue(type, out float end) ? Mathf.Max(0f, end - Time.time) : 0f;

        public float CurrentBuffMultiplier =>
            (HasEffect(Game.PowerUpType.SpeedBoost) ? Game.PowerUps.SpeedMultiplier : 1f) *
            (HasEffect(Game.PowerUpType.SlowTrap) ? Game.PowerUps.SlowMultiplier : 1f) *
            (IsBurning ? Game.ArenaManager.BurnSpeedMultiplier : 1f) *
            (Upgrades != null ? Upgrades.GetMoveSpeedMultiplier(PlayerId) : 1f);

        // Start (or extend) an effect on this player from outside a power-up orb (Blind Toss, Earthquake)
        public void ApplyEffect(Game.PowerUpType type, float seconds)
        {
            float end = Time.time + seconds;
            if (!effectEndsAt.TryGetValue(type, out float current) || current < end)
                effectEndsAt[type] = end;
        }

        // ===================== Shop upgrades =====================
        // Stacks are synced by UpgradeSystem. Movement ones apply here on the owner (movement is
        // owner-authoritative); dig speed and radius are enforced by the server in the dig RPC.

        private static Game.UpgradeSystem Upgrades => Game.UpgradeSystem.Instance;

        private float JumpUpgradeMultiplier => Upgrades != null ? Upgrades.GetJumpForceMultiplier(PlayerId) : 1f;

        public float DigCooldown => (shovelType != null ? shovelType.digCooldown : 0.25f) /
            Mathf.Max(0.01f, Upgrades != null ? Upgrades.GetDigSpeedMultiplier(PlayerId) : 1f);

        private bool HasFeatherFall => Upgrades != null && Upgrades.HasFeatherFall(PlayerId);

        private bool OnEnemyIcePatch => Upgrades != null && Upgrades.IsOnEnemyIce(PlayerId, transform.position);

        // Feather Fall: a gentle top speed while falling, so drops to the next floor are soft and steerable
        private void ApplyFeatherFall()
        {
            if (!HasFeatherFall) return;
            float maxFall = Upgrades.FeatherFallMaxSpeed;
            var v = rb.linearVelocity;
            if (v.y < -maxFall) rb.linearVelocity = new Vector3(v.x, -maxFall, v.z);
        }

        // The local player's most recent grab, for the on-screen flash
        public Game.PowerUpType LastGrabbed { get; private set; }
        public float LastGrabbedTime { get; private set; } = -100f;

        // Called on every peer for every shovel when anyone grabs an orb
        public void OnPowerUpGrabbed(ulong grabberId, Game.PowerUpType type)
        {
            var info = Game.PowerUps.Get(type);
            bool isGrabber = PlayerId == grabberId;
            bool affected = info.hitsOthers ? !isGrabber : isGrabber;

            if (affected)
                effectEndsAt[type] = Time.time + info.duration; // grabbing again refreshes

            if (isGrabber && IsMine)
            {
                LastGrabbed = type;
                LastGrabbedTime = Time.time;
                pendingPickupClaim = -1;
            }

            // Sounds only for the player on this machine: what you grabbed, or what hit you
            if (IsMine)
            {
                if (isGrabber) Audio.SoundFx.Play2D(Audio.Sound.Grab);
                else if (affected) Audio.SoundFx.Play2D(Audio.Sound.HitWarning, 0.8f);
                if (affected) Audio.SoundFx.Play2D(Audio.SoundFx.ForPowerUp(type));
            }
        }

        // Server-side part of a self effect (the grabber's own power-ups)
        public void ApplyPowerUpOnServer(Game.PowerUpType type, float duration)
        {
            serverEffectEndsAt[type] = Time.time + duration;
        }

        private int ServerDigRadius => Mathf.Min(Game.PowerUps.MaxDigRadius,
            (shovelType != null ? shovelType.digRadius : 1) + (ServerHasEffect(Game.PowerUpType.BigDig) ? Game.PowerUps.BigDigRadiusBonus : 0));

        // --- Bat ---

        private float lastBatTime = -100f;       // owner: local swing cooldown
        private float serverLastBatTime = -100f; // server: the cooldown that counts
        private float launchedUntil;             // owner: no steering until then

        // First other cat along the aim ray, within range
        private ShovelController FindPlayer(Vector3 origin, Vector3 direction, float range)
        {
            int count = Physics.RaycastNonAlloc(origin, direction, HitBuffer, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            System.Array.Sort(HitBuffer, 0, count, ByDistance);
            for (int i = 0; i < count; i++)
            {
                var col = HitBuffer[i].collider;
                if (col.attachedRigidbody == rb) continue; // ourselves
                var other = col.GetComponentInParent<ShovelController>();
                if (other != null) return other;
                if (col.GetComponent<Game.BreakableBlock>() != null) return null; // a block is in the way
            }
            return null;
        }

        // The client only names a target; the server checks the bat, range, cooldown and that
        // the target is alive, then decides the launch velocity itself
        [ServerRpc]
        private void BatHitServerRpc(ulong targetClientId)
        {
            if (!ServerHasEffect(Game.PowerUpType.Bat) || !DiggingAllowed) return;
            if (targetClientId == PlayerId) return;
            if (Time.time - serverLastBatTime < Game.PowerUps.BatCooldown * 0.8f) return; // a little slack for lag
            if (gameManager != null && !gameManager.IsPlayerAlive(targetClientId)) return;

            var target = ById(targetClientId); // a person or a bot
            if (target == null) return;
            Vector3 delta = target.transform.position - transform.position;
            if (delta.magnitude > Game.PowerUps.BatReach + 1.5f) return; // positions lag a bit behind

            serverLastBatTime = Time.time;
            Vector3 flat = new Vector3(delta.x, 0f, delta.z);
            if (flat.sqrMagnitude < 0.01f) flat = transform.forward;
            Vector3 velocity = flat.normalized * Game.PowerUps.BatLaunchSpeed + Vector3.up * Game.PowerUps.BatLaunchUp;
            target.LaunchClientRpc(velocity, (int)Audio.Sound.BatHit);
            Game.GameManager.Instance?.CreditFall(targetClientId, PlayerId, Game.GameManager.FallCause.Whacked);
            Debug.Log($"[Friendslop] {gameManager?.NameOf(PlayerId)} batted {gameManager?.NameOf(targetClientId)}");
        }

        // --- Ghost cats: knocked out mid-round, you float around the arena and can boo blocks ---
        // Every peer works out who's a ghost from the synced player list. Ghosts have no collider
        // (nothing hits them, they hit nothing), no gravity, and a see-through look. The owner flies
        // its ghost (movement stays owner-authoritative); boos are checked by the server.

        private const float GhostSpeed = 7f, BooCooldown = 8f, BooReach = 7f;
        private bool ghostApplied;
        private float lastBooTime = -100f, serverLastBooTime = -100f;

        public bool IsGhost
        {
            get
            {
                if (IsBot) return false; // a knocked-out bot just waits for the next round
                var gm = Game.GameManager.Instance;
                if (gm == null || !gm.IsSpawned) return false;
                var state = gm.CurrentState;
                return (state == Game.GameState.Playing || state == Game.GameState.RoundOver) && !gm.IsPlayerAlive(PlayerId);
            }
        }

        public float BooSecondsLeft => Mathf.Max(0f, BooCooldown - (Time.time - lastBooTime));

        // Every peer, every frame: switch in or out of ghost form
        private void UpdateGhost()
        {
            bool ghost = IsGhost;
            if (ghost == ghostApplied) return;
            ghostApplied = ghost;

            var capsule = GetComponent<CapsuleCollider>();
            if (capsule != null) capsule.enabled = !ghost;
            if (IsOwner)
            {
                rb.useGravity = !ghost;
                rb.linearVelocity = Vector3.zero;
                var arena = Game.ArenaManager.Instance;
                if (ghost && arena != null)
                {
                    // Back up into the arena, just under the roof, to haunt
                    var spot = new Vector3(0f, arena.RoofY - 2.5f, 0f);
                    rb.position = spot;
                    transform.position = spot;
                    netPosition.Value = spot;
                }
            }

            if (ghost) ApplyGhostLook();
            else RebuildModel(); // solid again for the next round
        }

        // Pale and see-through, no shadow
        private void ApplyGhostLook()
        {
            if (modelGen == null || modelGen.ModelRoot == null) return;
            var mat = ProceduralPrimitives.Mat(new Color(0.85f, 0.92f, 1f, 0.4f), ProceduralPrimitives.Look.Glass);
            foreach (var r in modelGen.ModelRoot.GetComponentsInChildren<Renderer>(true))
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                r.sharedMaterials = mats;
                r.shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // Owner, FixedUpdate: free flight. Space rises, C / LB sinks; stays inside the arena.
        private void GhostMove()
        {
            float up = 0f;
            if (!UI.PauseMenu.IsOpen && !Friendslop.Camera.FirstPersonCamera.Following)
                up = (GameInput.JumpHeld ? 1f : 0f) - (GameInput.GhostDownHeld ? 1f : 0f);
            rb.linearVelocity = (moveInput + Vector3.up * up) * GhostSpeed;

            var arena = Game.ArenaManager.Instance;
            if (arena == null) return;
            float half = arena.ArenaWidth / 2f - 0.5f;
            var p = rb.position;
            var clamped = new Vector3(Mathf.Clamp(p.x, -half, half), Mathf.Clamp(p.y, arena.KillPlaneY + 3f, arena.RoofY - 0.8f), Mathf.Clamp(p.z, -half, half));
            if (clamped != p) rb.position = clamped;
        }

        // Owner: dig input while a ghost = boo the block you're looking at
        private void TryBoo()
        {
            if (BooSecondsLeft > 0f || Friendslop.Camera.FirstPersonCamera.Following) return;
            if (FindBlock(EyePosition, AimDirection(), BooReach) == null) return;
            lastBooTime = Time.time;
            BooServerRpc(EyePosition, AimDirection());
        }

        // Checked like a dig: really a ghost, cooldown, eyes where the server thinks they are
        [ServerRpc]
        private void BooServerRpc(Vector3 origin, Vector3 direction)
        {
            if (!IsGhost) return;
            if (Time.time - serverLastBooTime < BooCooldown * 0.9f) return;
            if ((origin - EyePosition).sqrMagnitude > 9f) return;
            direction = direction.sqrMagnitude > 0f ? direction.normalized : Vector3.down;
            var block = FindBlock(origin, direction, BooReach);
            if (block == null) return;
            serverLastBooTime = Time.time;
            Game.ArenaManager.Instance?.ServerBoo(block);
        }

        // --- Meow (T / Y): tap to meow, hold for a yowl. Works alive, dead, and in the lobby ---

        private const float MeowCooldown = 0.35f, YowlCooldown = 1.5f, YowlHoldSeconds = 0.45f;
        private float meowHeldSince = -1f;
        private bool yowledThisHold;
        private float serverLastMeow = -100f;

        private void CheckMeow()
        {
            if (IsBot) return; // bots meow through BotMeow
            if (Friendslop.UI.PauseMenu.IsOpen) return;
            if (GameInput.MeowPressed)
            {
                meowHeldSince = Time.time;
                yowledThisHold = false;
                MeowServerRpc(false);
            }
            else if (meowHeldSince >= 0f && GameInput.MeowHeld && !yowledThisHold && Time.time - meowHeldSince >= YowlHoldSeconds)
            {
                yowledThisHold = true;
                MeowServerRpc(true);
            }
            if (!GameInput.MeowHeld) meowHeldSince = -1f;
        }

        // Host: a bot meows (BotBrain)
        public void BotMeow(bool yowl) { if (IsBot && IsServer) MeowServerRpc(yowl); }

        // The server rate-limits so nobody can flood everyone's speakers
        [ServerRpc]
        private void MeowServerRpc(bool yowl)
        {
            if (Time.time - serverLastMeow < (yowl ? YowlCooldown * 0.5f : MeowCooldown)) return;
            serverLastMeow = Time.time;
            MeowClientRpc(yowl);
        }

        [ClientRpc]
        private void MeowClientRpc(bool yowl)
        {
            // Each cat color has its own voice: lighter colors a little higher
            float pitch = 0.85f + 0.035f * Game.PlayerColors.IndexFor(PlayerId) + Random.Range(-0.03f, 0.03f);
            var sound = yowl ? Audio.Sound.Yowl : Audio.Sound.Meow;
            if (Boss != null)
            {
                // Bosses have their own voices; a little pitch spread so two gorillas differ
                sound = Boss.body == BossType.Body.Cheetah
                    ? (yowl ? Audio.Sound.CheetahSnarl : Audio.Sound.CheetahChirp)
                    : (yowl ? Audio.Sound.GorillaRoar : Audio.Sound.GorillaGrunt);
                pitch = 1f + Random.Range(-0.06f, 0.06f);
            }
            Audio.SoundFx.PlayAt(sound, EyePosition, yowl ? 1f : 0.85f, pitch);
            meowPopUntil = Time.time + (yowl ? (Boss != null && Boss.body == BossType.Body.Gorilla ? 2.2f : 1.4f) : 0.5f);
        }

        // The head puffs up a little while meowing, so you can see who it was
        private float meowPopUntil;

        private void UpdateMeowPop()
        {
            if (modelGen == null || modelGen.ModelRoot == null) return;
            float left = meowPopUntil - Time.time;
            if (left < -0.5f) return; // settled back to normal size; leave the scale alone
            float pop = left > 0f ? 1f + 0.06f * Mathf.Sin(Mathf.Clamp01(left * 2f) * Mathf.PI) : 1f;
            modelGen.ModelRoot.localScale = Vector3.one * (bodyHeight / 2f) * pop;
        }

        // --- Shop weapons (Golf Club, Sword) ---

        public const float WeaponReach = 3.2f;
        private const float GolfClubCooldown = 2.5f, SwordCooldown = 1.5f;
        private const float GolfClubLift = 14f;   // on top of the club's launch speed (its upgrade value)
        private const float SwordShove = 4f;

        private static float WeaponCooldown(Game.UpgradeType type) => type == Game.UpgradeType.GolfClub ? GolfClubCooldown : SwordCooldown;

        private float lastWeaponTime = -100f;       // owner: local swing cooldown
        private float serverLastWeaponTime = -100f; // server: the cooldown that counts
        private float weaponShownUntil;             // every peer: the weapon is in the cat's mouth until then
        private ShovelMeshBuilder.Held weaponShown;

        // Like the bat: the client names a target; the server checks the weapon is really theirs,
        // the range, the cooldown and that the target is alive, then decides what happens
        [ServerRpc]
        private void WeaponHitServerRpc(ulong targetClientId)
        {
            var weapon = Upgrades != null ? Upgrades.GetWeapon(PlayerId) : null;
            if (weapon == null || !DiggingAllowed || IsStunned) return;
            if (targetClientId == PlayerId) return;
            if (Time.time - serverLastWeaponTime < WeaponCooldown(weapon.type) * 0.8f) return; // a little slack for lag
            if (gameManager != null && !gameManager.IsPlayerAlive(targetClientId)) return;

            var target = ById(targetClientId); // a person or a bot
            if (target == null) return;
            Vector3 delta = target.transform.position - transform.position;
            if (delta.magnitude > WeaponReach + 1.5f) return; // positions lag a bit behind

            serverLastWeaponTime = Time.time;
            Vector3 flat = new Vector3(delta.x, 0f, delta.z);
            if (flat.sqrMagnitude < 0.01f) flat = transform.forward;
            flat.Normalize();

            if (weapon.type == Game.UpgradeType.GolfClub)
            {
                // FORE: clean across the arena
                target.LaunchClientRpc(flat * weapon.value + Vector3.up * GolfClubLift, (int)Audio.Sound.BatHit);
            }
            else
            {
                target.LaunchClientRpc(flat * SwordShove + Vector3.up * 2f, (int)Audio.Sound.BatHit);
                target.StunClientRpc(weapon.value);
            }
            WeaponSwungClientRpc((int)weapon.type);
            Game.GameManager.Instance?.CreditFall(targetClientId, PlayerId, Game.GameManager.FallCause.Whacked);
            Debug.Log($"[Friendslop] {gameManager?.NameOf(PlayerId)} hit {gameManager?.NameOf(targetClientId)} with {weapon.upgradeName}");
        }

        // Everyone sees the weapon come out for the swing
        [ClientRpc]
        private void WeaponSwungClientRpc(int weaponType)
        {
            weaponShown = (Game.UpgradeType)weaponType == Game.UpgradeType.GolfClub ? ShovelMeshBuilder.Held.GolfClub : ShovelMeshBuilder.Held.Sword;
            weaponShownUntil = Time.time + 0.8f;
        }

        // --- Boss stun (Gorilla slam, Cheetah pounce) ---
        // Boss bots run on the host, so their BotBrain calls ServerBossStun directly; no client ever
        // asks for it. The server checks the cooldown, reach and target, then stuns, cracks the
        // floor under the target (Gorilla) and powers the boss up for a few seconds.

        private float serverLastBossStun = -100f;
        private float poweredUntil; // every peer; movement only reads it on the owner (the host)
        public bool IsPoweredUp => Boss != null && Time.time < poweredUntil;
        public bool BossStunReady => IsServer && Boss != null && Boss.stunSeconds > 0f && Time.time - serverLastBossStun >= Boss.stunCooldown;

        public bool ServerBossStun(ShovelController target)
        {
            if (!BossStunReady || target == null || target == this || !DiggingAllowed || IsStunned) return false;
            if (gameManager != null && !gameManager.IsPlayerAlive(target.PlayerId)) return false;
            if (target.IsStunned) return false; // no stun-locking
            if (target.Boss != null) return false; // bosses don't stun each other
            Vector3 delta = target.transform.position - transform.position;
            if (new Vector2(delta.x, delta.z).magnitude > Boss.stunReach || Mathf.Abs(delta.y) > 1.5f) return false;

            serverLastBossStun = Time.time;
            target.StunClientRpc(Boss.stunSeconds);
            if (Boss.stunCrackRadius > 0f)
            {
                // Never the blocks under the boss itself (half a block plus its body, plus a step)
                var arena = Game.ArenaManager.Instance;
                float spare = arena != null ? arena.blockSize * 0.5f + Boss.bodyRadius + 0.5f : 0f;
                arena?.ServerCrackAround(target.transform.position, Boss.stunCrackRadius, Boss.stunCrackProgress, transform.position, spare);
            }
            BossStunClientRpc(target.transform.position);
            Game.GameManager.Instance?.CreditFall(target.PlayerId, PlayerId, Game.GameManager.FallCause.Whacked);
            Debug.Log($"[Friendslop] {gameManager?.NameOf(PlayerId)} stunned {gameManager?.NameOf(target.PlayerId)}");
            return true;
        }

        [ClientRpc]
        private void BossStunClientRpc(Vector3 at)
        {
            if (Boss == null) return;
            poweredUntil = Time.time + Boss.powerUpSeconds;
            if (IsOwner && Boss.powerUpSeconds > 0f) airJumpsLeft++; // the extra air jump is usable right away
            bool gorilla = Boss.body == BossType.Body.Gorilla;
            Audio.SoundFx.PlayAt(Audio.Sound.BatHit, at, 0.9f, gorilla ? 0.7f : 1.1f);
            Audio.SoundFx.PlayAt(gorilla ? Audio.Sound.Earthquake : Audio.Sound.CheetahSnarl, at, gorilla ? 0.7f : 0.8f);
        }

        // --- Stun (Sword) ---

        private float stunnedUntil; // every peer: the owner can't move, jump, dig or use abilities; everyone sees stars
        public bool IsStunned => Time.time < stunnedUntil;
        private Transform stunStars;

        [ClientRpc]
        private void StunClientRpc(float seconds)
        {
            stunnedUntil = Mathf.Max(stunnedUntil, Time.time + Mathf.Clamp(seconds, 0f, 5f));
            if (IsMine) Audio.SoundFx.Play2D(Audio.Sound.HitWarning, 0.7f);
        }

        // Five little stars circling over a stunned cat's head
        private void UpdateStunStars()
        {
            bool stunned = IsStunned;
            if (stunned && stunStars == null)
            {
                stunStars = new GameObject("StunStars").transform;
                stunStars.SetParent(transform, false);
                for (int i = 0; i < 5; i++)
                {
                    float a = i * Mathf.PI * 2f / 5f;
                    var star = ProceduralPrimitives.Part(stunStars, PrimitiveType.Cube, new Color(1f, 0.9f, 0.25f), ProceduralPrimitives.Look.Glow,
                        new Vector3(Mathf.Cos(a) * 0.35f, 0f, Mathf.Sin(a) * 0.35f), new Vector3(0f, 0f, 45f), Vector3.one * 0.09f);
                    star.name = "Star";
                }
            }
            if (stunStars == null) return;
            var view = IsMine && UnityEngine.Camera.main != null ? UnityEngine.Camera.main.GetComponent<Friendslop.Camera.FirstPersonCamera>() : null;
            stunStars.gameObject.SetActive(stunned && !(view != null && view.IsFirstPerson)); // not in your own face
            if (!stunned) return;
            stunStars.localPosition = new Vector3(0f, bodyHeight + 0.25f + Mathf.Sin(Time.time * 6f) * 0.05f, 0f);
            stunStars.Rotate(0f, 360f * Time.deltaTime, 0f, Space.Self);
        }

        // Server: shove this player (Hellfire's fire jets, spike balls, eruptions). The server
        // decides the hit and the velocity; the owner's machine applies it.
        public void ServerKnockback(Vector3 velocity, Audio.Sound sound)
        {
            if (!IsServer) return;
            LaunchClientRpc(velocity, (int)sound);
            Game.GameManager.Instance?.CreditFall(PlayerId, ulong.MaxValue, Game.GameManager.FallCause.Hazard); // kill feed: the map did it
        }

        // Everyone hears the hit; only the victim's own machine moves them (movement is owner-authoritative)
        [ClientRpc]
        private void LaunchClientRpc(Vector3 velocity, int sound)
        {
            Audio.SoundFx.PlayAt((Audio.Sound)sound, transform.position + Vector3.up * (bodyHeight / 2f));
            if (!IsOwner) return;
            rb.linearVelocity = velocity;
            launchedUntil = Time.time + Game.PowerUps.BatStunSeconds;
        }

        // --- Burning (Hellfire: too many fire jet hits) ---

        private float burnUntil; // every peer: for the flames; the owner also moves slower
        public bool IsBurning => Time.time < burnUntil;

        public void ServerIgnite(float seconds)
        {
            if (IsServer) IgniteClientRpc(seconds);
        }

        [ClientRpc]
        private void IgniteClientRpc(float seconds)
        {
            burnUntil = Time.time + seconds;
            Audio.SoundFx.PlayAt(Audio.Sound.Ignite, transform.position + Vector3.up * (bodyHeight / 2f), 0.9f);
        }

        // --- Visuals, on every peer ---

        private GameObject mudVisual;
        private bool glowApplied;
        private ModelLocomotion locomotion;

        // The owner picked a new cat color in the lobby: rebuild the model in it
        private void UpdateCatColor()
        {
            if (modelGen == null || modelGen.ModelRoot == null || shovelType == null) return;
            var tint = Game.PlayerColors.TintFor(PlayerId);
            if (tint == modelGen.customModelTint) return;
            modelGen.customModelTint = tint;
            RebuildModel();
        }

        // Fresh cat model (new color, or back from being a ghost)
        private void RebuildModel()
        {
            if (modelGen == null || shovelType == null) return;
            modelGen.BuildModel();
            modelGen.ModelRoot.localScale = Vector3.one * (bodyHeight / 2f);
            locomotion = null;
            glowApplied = false;
            heldShown = ShovelMeshBuilder.Held.Shovel;
            // Your own body stays hidden (shadow only) in first person
            var view = UnityEngine.Camera.main != null ? UnityEngine.Camera.main.GetComponent<Friendslop.Camera.FirstPersonCamera>() : null;
            if (IsMine && view != null && view.IsFirstPerson) SetBodyVisible(false);
        }

        private void UpdateEffectVisuals()
        {
            UpdateGhost();
            UpdateCatColor();
            UpdateMeowPop();

            // Slow Trap: a mud puddle clings to the feet and the walk drags
            bool slowed = HasEffect(Game.PowerUpType.SlowTrap);
            if (slowed && mudVisual == null) mudVisual = CreateMud();
            if (mudVisual != null)
            {
                mudVisual.SetActive(slowed);
                if (slowed)
                {
                    float wobble = 1f + Mathf.Sin(Time.time * 6f) * 0.08f;
                    mudVisual.transform.localScale = new Vector3(1.1f * wobble, 0.08f, 1.1f / wobble);
                }
            }
            if (locomotion == null && modelGen != null && modelGen.ModelRoot != null)
                locomotion = modelGen.ModelRoot.GetComponentInChildren<ModelLocomotion>();
            if (locomotion != null) locomotion.rateScale = slowed ? 0.45f : 1f;

            // What's in the cat's mouth (carried and first-person): a shop weapon for a moment after
            // swinging it, the bat for as long as the Bat lasts, otherwise the shovel. Rechecked
            // now and then: the first-person shovel can be rebuilt while something else is out.
            var held = Time.time < weaponShownUntil ? weaponShown
                : HasEffect(Game.PowerUpType.Bat) ? ShovelMeshBuilder.Held.Bat
                : ShovelMeshBuilder.Held.Shovel;
            if (held != heldShown)
            {
                // Glow comes off what's showing now and goes back on (below) to whatever replaces it
                if (glowApplied) SetShovelGlow(false);
                glowApplied = false;
                foreach (var root in ShovelRoots()) ShovelMeshBuilder.ShowHeld(root, held);
                heldShown = held;
            }
            else if (held != ShovelMeshBuilder.Held.Shovel && Time.frameCount % 30 == 0)
            {
                foreach (var root in ShovelRoots()) ShovelMeshBuilder.ShowHeld(root, held);
            }

            UpdateStunStars();

            // Big Dig / Long Shovel / Bat: the carried shovel (and the first-person one) glows in that power-up's color
            bool glowing = false;
            foreach (var type in GlowingEffects)
            {
                if (!HasEffect(type)) continue;
                glowing = true;
                glowColor = Game.PowerUps.Get(type).color;
                break;
            }
            if (glowing != glowApplied)
            {
                SetShovelGlow(glowing);
                glowApplied = glowing;
            }
            if (glowing) PulseShovelGlow();
        }

        private GameObject CreateMud()
        {
            var mud = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            mud.name = "MudPuddle";
            DestroyImmediate(mud.GetComponent<Collider>());
            mud.transform.SetParent(transform, false);
            mud.transform.localPosition = new Vector3(0f, 0.04f, 0f);
            var r = mud.GetComponent<Renderer>();
            r.sharedMaterial = MaterialFactory.Standard(new Color(0.3f, 0.19f, 0.08f), 0.75f); // glossy: wet look
            return mud;
        }

        private readonly List<Renderer> glowRenderers = new();
        private static readonly Game.PowerUpType[] GlowingEffects = { Game.PowerUpType.Bat, Game.PowerUpType.LongShovel, Game.PowerUpType.BigDig };
        private Color glowColor = new Color(1f, 0.8f, 0.2f);

        private ShovelMeshBuilder.Held heldShown = ShovelMeshBuilder.Held.Shovel;

        // The carried shovel and, for your own cat, the first-person one
        private List<Transform> ShovelRoots()
        {
            var roots = new List<Transform>();
            if (modelGen != null && modelGen.ModelRoot != null)
                foreach (var t in modelGen.ModelRoot.GetComponentsInChildren<Transform>(true))
                    if (t.name == "Shovel") roots.Add(t);
            if (IsMine && UnityEngine.Camera.main != null)
            {
                var view = UnityEngine.Camera.main.transform.Find("ViewModel");
                if (view != null)
                    foreach (var t in view.GetComponentsInChildren<Transform>(true))
                        if (t.name == "Shovel") roots.Add(t);
            }
            return roots;
        }

        private void SetShovelGlow(bool on)
        {
            glowRenderers.Clear();
            if (modelGen != null && modelGen.ModelRoot != null)
            {
                foreach (var t in modelGen.ModelRoot.GetComponentsInChildren<Transform>())
                    if (t.name == "Shovel") glowRenderers.AddRange(t.GetComponentsInChildren<Renderer>());
            }
            if (IsMine && UnityEngine.Camera.main != null)
            {
                var view = UnityEngine.Camera.main.transform.Find("ViewModel");
                if (view != null) glowRenderers.AddRange(view.GetComponentsInChildren<Renderer>());
            }

            foreach (var r in glowRenderers)
            {
                var mat = r.material;
                if (on)
                {
                    mat.EnableKeyword("_EMISSION");
                    mat.SetColor("_EmissionColor", glowColor * 3f);
                }
                else
                {
                    mat.SetColor("_EmissionColor", Color.black);
                    mat.DisableKeyword("_EMISSION");
                }
            }
        }

        private void PulseShovelGlow()
        {
            float pulse = 2.5f + Mathf.Sin(Time.time * 8f) * 1f;
            foreach (var r in glowRenderers)
                if (r != null) r.material.SetColor("_EmissionColor", glowColor * pulse);
        }

        private int pendingPickupClaim = -1;
        private float pendingClaimTime;

        // Owner touches an orb -> ask the server for it (once; the server decides)
        private void CheckPickups()
        {
            if (IsGhost) return; // ghosts can't grab orbs
            var arena = Game.ArenaManager.Instance;
            if (arena == null) return;
            if (pendingPickupClaim >= 0 && Time.time - pendingClaimTime < 1f) return;

            int id = arena.FindTouchedPickup(transform.position + Vector3.up * (bodyHeight / 2f));
            if (id < 0) return;
            pendingPickupClaim = id;
            pendingClaimTime = Time.time;
            if (IsBot) arena.ServerClaimPickup(this, id); // bots run on the host
            else arena.ClaimPickupServerRpc(id);
        }

        // ===================== Teleport =====================

        // Server-side entry point; the owning client applies the move
        public void TeleportTo(Vector3 position)
        {
            if (!IsServer) return;
            var target = new ClientRpcParams
            {
                Send = new ClientRpcSendParams { TargetClientIds = new[] { OwnerClientId } }
            };
            TeleportClientRpc(position, target);
        }

        [ClientRpc]
        private void TeleportClientRpc(Vector3 position, ClientRpcParams rpcParams = default)
        {
            if (!IsOwner) return;
            rb.linearVelocity = Vector3.zero;
            rb.angularVelocity = Vector3.zero;
            rb.position = position;
            transform.position = position;
            netPosition.Value = position;
            netVelocity.Value = Vector3.zero;
        }

        [ServerRpc]
        private void NotifyEliminatedServerRpc()
        {
            Game.GameManager.Instance?.PlayerEliminated(PlayerId);
        }
    }
}
