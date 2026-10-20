using UnityEngine;
using Unity.Netcode;

namespace Friendslop.Player
{
    [RequireComponent(typeof(Rigidbody))]
    [RequireComponent(typeof(CapsuleCollider))]
    public class ShovelController : NetworkBehaviour
    {
        [Header("References")]
        public ShovelType shovelType;

        private Rigidbody rb;
        private bool isGrounded;
        private float lastDigTime;
        private float wobbleTimer;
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

            var model = GetComponent<ShovelModelGenerator>();
            if (model != null && shovelType != null)
            {
                model.shovelType = shovelType;
                model.shape = shovelType.shape;
                model.BuildModel();
            }

            rb = GetComponent<Rigidbody>();
            rb.mass = shovelType != null ? shovelType.mass : 1f;
            rb.interpolation = RigidbodyInterpolation.Interpolate;
            rb.constraints = RigidbodyConstraints.FreezeRotationX | RigidbodyConstraints.FreezeRotationZ;

            if (!IsOwner)
            {
                rb.isKinematic = true;
            }
        }

        private void Update()
        {
            if (!IsOwner || !IsSpawned) return;

            GatherInput();
            HandleWobble();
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
            if (!IsOwner && IsSpawned)
            {
                transform.position = Vector3.Lerp(transform.position, netPosition.Value, Time.deltaTime * 15f);
                transform.rotation = Quaternion.Slerp(transform.rotation, netRotation.Value, Time.deltaTime * 15f);
            }
        }

        private void GatherInput()
        {
            float h = Input.GetAxisRaw("Horizontal");
            float v = Input.GetAxisRaw("Vertical");
            moveInput = new Vector3(h, 0f, v).normalized;

            if (Input.GetButtonDown("Jump") && isGrounded)
            {
                float jumpForce = shovelType != null ? shovelType.jumpForce : 10f;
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
            isGrounded = Physics.Raycast(transform.position, Vector3.down, 1.1f, ~LayerMask.GetMask("Player"));

            if (!wasGrounded && isGrounded && shovelType != null)
            {
                float bounce = shovelType.bounceOnLand;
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

        private void HandleWobble()
        {
            if (shovelType == null) return;
            float wobble = shovelType.wobbleFactor;
            if (moveInput.magnitude > 0.1f)
            {
                wobbleTimer += Time.deltaTime * 10f;
                float tilt = Mathf.Sin(wobbleTimer) * wobble * 15f;
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, tilt);
            }
            else
            {
                wobbleTimer = 0f;
                float currentZ = transform.eulerAngles.z;
                if (currentZ > 180f) currentZ -= 360f;
                float smoothZ = Mathf.Lerp(currentZ, 0f, Time.deltaTime * 8f);
                transform.rotation = Quaternion.Euler(0f, transform.eulerAngles.y, smoothZ);
            }

            if (moveInput.magnitude > 0.1f)
            {
                Quaternion targetRot = Quaternion.LookRotation(moveInput);
                float yAngle = Mathf.LerpAngle(transform.eulerAngles.y, targetRot.eulerAngles.y, Time.deltaTime * 10f);
                transform.rotation = Quaternion.Euler(transform.eulerAngles.x, yAngle, transform.eulerAngles.z);
            }
        }

        private void HandleDigInput()
        {
            if (Input.GetMouseButton(0) || Input.GetButton("Fire1"))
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

            Vector3 digDirection = (transform.forward + Vector3.down).normalized;
            Vector3 digOrigin = transform.position;

            DigRequestServerRpc(digOrigin, digDirection);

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

            // Reject digs from somewhere the server doesn't think this player is
            if ((origin - transform.position).sqrMagnitude > 4f) return;

            float range = shovelType.digRange;
            int radius = shovelType.digRadius;
            direction = direction.sqrMagnitude > 0f ? direction.normalized : Vector3.down;

            if (Physics.Raycast(origin, direction, out RaycastHit hit, range))
            {
                var block = hit.collider.GetComponent<Game.BreakableBlock>();
                if (block != null)
                {
                    block.BreakBlock();

                    if (radius > 1)
                    {
                        BreakNeighbors(hit.point, radius);
                    }
                }
            }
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
                NotifyEliminatedServerRpc();
            }
        }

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
