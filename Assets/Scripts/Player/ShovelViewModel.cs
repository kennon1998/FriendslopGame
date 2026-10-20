using UnityEngine;
using UnityEngine.Rendering;

namespace Friendslop.Player
{
    // First-person shovel held in front of the camera. Swings on every dig, bobs while walking.
    // Purely local and cosmetic; other players see the third-person chop in ShovelController.
    public class ShovelViewModel : MonoBehaviour
    {
        [Header("Pose")]
        public Vector3 restPosition = new Vector3(0.38f, -0.42f, 0.75f);
        public Vector3 restEuler = new Vector3(-20f, -15f, 0f);

        [Header("Swing")]
        [Tooltip("Degrees the blade chops forward/down at the bottom of a swing")]
        public float swingAngle = 75f;
        public Vector3 swingOffset = new Vector3(-0.12f, -0.15f, 0.25f);
        public float maxSwingDuration = 0.3f;

        [Header("Bob")]
        public float bobAmount = 0.025f;
        public float bobSpeed = 11f;

        private ShovelController owner;
        private Friendslop.Camera.FirstPersonCamera view;
        private ShovelType builtFor;
        private Transform holder;
        private float swingTime = -1f;
        private float swingDuration = 0.25f;
        private float bobTimer;

        private void LateUpdate()
        {
            var local = ShovelController.Local;
            if (local != owner)
                Bind(local);

            if (holder == null) return;

            if (view == null) view = GetComponent<Friendslop.Camera.FirstPersonCamera>();
            bool firstPersonView = view == null || view.IsFirstPerson;
            bool visible = firstPersonView && owner != null && owner.transform.position.y > -4f;
            holder.gameObject.SetActive(visible);
            if (!visible) return;

            // Swing: fast chop down, slower recover
            float swing = 0f;
            if (swingTime >= 0f)
            {
                swingTime += Time.deltaTime;
                float t = swingTime / swingDuration;
                if (t >= 1f)
                    swingTime = -1f;
                else
                    swing = t < 0.35f ? Mathf.SmoothStep(0f, 1f, t / 0.35f) : Mathf.SmoothStep(1f, 0f, (t - 0.35f) / 0.65f);
            }

            // Bob while walking on the ground
            if (owner.IsMoving && owner.IsGrounded)
                bobTimer += Time.deltaTime * bobSpeed;
            else
                bobTimer = Mathf.Lerp(bobTimer, Mathf.Round(bobTimer / Mathf.PI) * Mathf.PI, Time.deltaTime * 6f);
            Vector3 bob = new Vector3(Mathf.Cos(bobTimer * 0.5f) * bobAmount, Mathf.Abs(Mathf.Sin(bobTimer)) * bobAmount, 0f);

            holder.localPosition = restPosition + swingOffset * swing + bob;
            holder.localRotation = Quaternion.Euler(restEuler + new Vector3(swingAngle * swing, 0f, -10f * swing));
        }

        private void Bind(ShovelController local)
        {
            if (owner != null) owner.OnDig -= StartSwing;
            owner = local;
            if (owner != null) owner.OnDig += StartSwing;

            if (owner != null && owner.shovelType != builtFor)
                Build(owner.shovelType);
        }

        private void OnDestroy()
        {
            if (owner != null) owner.OnDig -= StartSwing;
        }

        private void StartSwing()
        {
            float cooldown = owner != null && owner.shovelType != null ? owner.shovelType.digCooldown : 0.25f;
            swingDuration = Mathf.Clamp(cooldown * 0.95f, 0.1f, maxSwingDuration);
            swingTime = 0f;
        }

        private void Build(ShovelType type)
        {
            if (holder != null) Destroy(holder.gameObject);
            builtFor = type;
            if (type == null) return;

            holder = new GameObject("ViewModel").transform;
            holder.SetParent(transform, false);
            holder.localPosition = restPosition;
            holder.localRotation = Quaternion.Euler(restEuler);

            // Handle runs back toward the camera, blade points away from it
            var handle = Part(PrimitiveType.Cylinder, type.handleColor,
                new Vector3(0f, 0f, -0.25f), new Vector3(90f, 0f, 0f), new Vector3(0.06f, 0.3f, 0.06f));
            handle.name = "Handle";

            Vector3 bladePos = new Vector3(0f, 0f, 0.2f);
            switch (type.shape)
            {
                case ShovelModelGenerator.ShovelShape.RoundScoop:
                    Part(PrimitiveType.Sphere, type.primaryColor, bladePos, Vector3.zero, new Vector3(0.28f, 0.07f, 0.32f));
                    break;
                case ShovelModelGenerator.ShovelShape.PointyTrowel:
                    Part(PrimitiveType.Cube, type.primaryColor, bladePos, new Vector3(0f, 45f, 0f), new Vector3(0.18f, 0.03f, 0.18f));
                    break;
                case ShovelModelGenerator.ShovelShape.SnowPlow:
                    Part(PrimitiveType.Cube, type.primaryColor, bladePos, Vector3.zero, new Vector3(0.45f, 0.05f, 0.22f));
                    break;
                case ShovelModelGenerator.ShovelShape.Spork:
                    Part(PrimitiveType.Sphere, type.primaryColor, bladePos, Vector3.zero, new Vector3(0.22f, 0.06f, 0.26f));
                    for (int i = -1; i <= 1; i++)
                        Part(PrimitiveType.Cube, type.primaryColor, bladePos + new Vector3(i * 0.06f, 0f, 0.17f), Vector3.zero, new Vector3(0.025f, 0.025f, 0.12f));
                    break;
                default:
                    Part(PrimitiveType.Cube, type.primaryColor, bladePos, Vector3.zero, new Vector3(0.24f, 0.03f, 0.28f));
                    break;
            }
        }

        private GameObject Part(PrimitiveType primitive, Color color, Vector3 pos, Vector3 euler, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(primitive);
            DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(holder, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;

            var r = go.GetComponent<Renderer>();
            r.material = new Material(Shader.Find("Standard")) { color = color };
            r.shadowCastingMode = ShadowCastingMode.Off;
            return go;
        }
    }
}
