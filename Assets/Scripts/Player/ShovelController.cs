using UnityEngine;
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

        [Header("Body")]
        [Tooltip("Narrower than a block so you drop through a single dug hole")]
        public float bodyRadius = 0.3f;
        public float bodyHeight = 1.2f;

        public float DigReach => (shovelType != null ? shovelType.digRange : 2.5f) + reachBonus;

        // The shovel this machine controls; the camera and view model follow it
        public static ShovelController Local { get; private set; }

        // Fired on the owner each time a dig swing starts (drives the view model animation)
        public event System.Action OnDig;

        public float Yaw => yaw;
        public float Pitch => pitch;
        public Vector3 EyePosition => transform.position + Vector3.up * eyeHeight;
        public Vector3 LookDirection => Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
        public bool IsMoving => moveInput.sqrMagnitude > 0.01f;
        public bool IsGrounded => isGrounded;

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
        private NetworkVariable<bool> netIsDigging = new(writePerm: NetworkVariableWritePermission.Owner);

        public override void OnNetworkSpawn()
        {
            // Pick a shovel by client id so every peer resolves the same type without syncing it
            if (shovelType == null)
            {
                var types = Resources.LoadAll<ShovelType>("ShovelTypes");
                System.Array.Sort(types, (a, b) => string.CompareOrdinal(a.name, b.name));
                if (types.Length > 0)
                    shovelType = types[(int)(OwnerClientId % (ulong)types.Length)];
            }

            var capsule = GetComponent<CapsuleCollider>();
            capsule.radius = bodyRadius;
            capsule.height = bodyHeight;
            capsule.center = new Vector3(0f, bodyHeight / 2f, 0f);

            modelGen = GetComponent<ShovelModelGenerator>();
            if (modelGen != null && shovelType != null)
            {
                modelGen.shovelType = shovelType;
                modelGen.shape = shovelType.shape;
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
            if (IsOwner)
            {
                Local = this;
                EnsureFirstPersonCamera();
                yaw = transform.eulerAngles.y;
            }
            else
            {
                rb.isKinematic = true;
            }
        }

        public override void OnNetworkDespawn()
        {
            if (Local == this) Local = null;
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

            netPosition.Value = transform.position;
            netRotation.Value = transform.rotation;
        }

        private void FixedUpdate()
        {
            if (!IsOwner || !IsSpawned) return;

            ApplyMovement();
            CheckGrounded();
        }

        private void LateUpdate()
        {
            if (!IsSpawned) return;

            if (!IsOwner)
            {
                transform.position = Vector3.Lerp(transform.position, netPosition.Value, Time.deltaTime * 15f);
                transform.rotation = Quaternion.Slerp(transform.rotation, netRotation.Value, Time.deltaTime * 15f);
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
            if (!LookActive) return;
            yaw += Input.GetAxis("Mouse X") * mouseSensitivity;
            pitch = Mathf.Clamp(pitch - Input.GetAxis("Mouse Y") * mouseSensitivity, -85f, 85f);
        }

        private void GatherInput()
        {
            float h = Input.GetAxisRaw("Horizontal");
            float v = Input.GetAxisRaw("Vertical");
            moveInput = Vector3.ClampMagnitude(Quaternion.Euler(0f, yaw, 0f) * new Vector3(h, 0f, v), 1f);

            if (Input.GetButtonDown("Jump") && isGrounded)
            {
                float jumpForce = shovelType != null ? shovelType.jumpForce : 6f;
                rb.AddForce(Vector3.up * jumpForce, ForceMode.Impulse);
            }
        }

        private void ApplyMovement()
        {
            float speed = shovelType != null ? shovelType.moveSpeed : 6f;
            Vector3 targetVelocity = moveInput * speed;
            Vector3 velocityChange = targetVelocity - new Vector3(rb.linearVelocity.x, 0f, rb.linearVelocity.z);
            rb.AddForce(velocityChange, ForceMode.VelocityChange);
        }

        private void CheckGrounded()
        {
            bool wasGrounded = isGrounded;
            isGrounded = Physics.Raycast(transform.position + Vector3.up * 0.1f, Vector3.down, 0.3f,
                Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);

            if (!wasGrounded && isGrounded && shovelType != null)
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
        private static Game.BreakableBlock FindBlock(Vector3 origin, Vector3 direction, float range)
        {
            var hits = Physics.RaycastAll(origin, direction, range, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                var block = hit.collider.GetComponent<Game.BreakableBlock>();
                if (block != null) return block;
            }
            return null;
        }

        // Where the crosshair points, as a direction from our eyes. In third person the camera
        // sits behind us, so cast from the camera first, then aim the dig from the eyes at that point.
        private Vector3 AimDirection()
        {
            var cam = UnityEngine.Camera.main;
            if (cam == null) return LookDirection;

            Vector3 camPos = cam.transform.position;
            Vector3 camFwd = cam.transform.forward;
            Vector3 aimPoint = camPos + camFwd * 30f;

            var hits = Physics.RaycastAll(camPos, camFwd, 30f, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            foreach (var hit in hits)
            {
                if (hit.collider.attachedRigidbody == rb) continue; // our own body
                if (hit.distance < best) { best = hit.distance; aimPoint = hit.point + camFwd * 0.05f; }
            }

            Vector3 dir = aimPoint - EyePosition;
            return dir.sqrMagnitude > 0.0001f ? dir.normalized : LookDirection;
        }

        private void UpdateTarget()
        {
            var block = LookActive ? FindBlock(EyePosition, AimDirection(), DigReach) : null;
            if (block == targetBlock) return;

            if (targetBlock != null) targetBlock.SetHighlighted(false);
            targetBlock = block;
            if (targetBlock != null) targetBlock.SetHighlighted(true);
        }

        private void HandleDigInput()
        {
            // Only while the cursor is captured, so clicking menus never digs
            if (LookActive && (Input.GetMouseButton(0) || Input.GetButton("Fire1")))
            {
                TryDig();
            }
        }

        private void TryDig()
        {
            if (shovelType == null) return;
            if (Time.time - lastDigTime < shovelType.digCooldown) return;

            lastDigTime = Time.time;
            netIsDigging.Value = true;
            OnDig?.Invoke();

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
            if (shovelType == null) return;

            // Reject digs from somewhere the server doesn't think this player's eyes are
            if ((origin - EyePosition).sqrMagnitude > 9f) return;

            int radius = shovelType.digRadius;
            direction = direction.sqrMagnitude > 0f ? direction.normalized : Vector3.down;

            // Looks through players (including our own capsule) to the first block
            var block = FindBlock(origin, direction, DigReach);
            if (block == null) return;

            block.BreakBlock();
            if (radius > 1)
                BreakNeighbors(block.transform.position, radius);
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
                        if (block != null) block.BreakBlock();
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
        }

        [ServerRpc]
        private void NotifyEliminatedServerRpc()
        {
            FindFirstObjectByType<Game.GameManager>()?.PlayerEliminated(OwnerClientId);
        }
    }
}
