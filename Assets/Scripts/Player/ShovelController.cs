using System.Collections.Generic;
using UnityEngine;
using Friendslop.Common;
using UnityEngine.Rendering;
using Unity.Netcode;

namespace Friendslop.Player
{
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(CapsuleCollider))]
    public partial class ShovelController : NetworkBehaviour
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

        // ===================== Name =====================

        [ServerRpc]
        private void SubmitNameServerRpc(string requestedName)
        {
            if (gameManager == null) gameManager = Game.GameManager.Instance;
            gameManager?.SetPlayerName(PlayerId, requestedName);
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
