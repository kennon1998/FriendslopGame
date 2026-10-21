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
            float outY = Game.ArenaManager.Instance != null ? Game.ArenaManager.Instance.SpectateBelowY : -4f;
            bool visible = firstPersonView && owner != null && owner.transform.position.y > outY && !Friendslop.UI.ShopStage.Active;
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
            ShovelMeshBuilder.Build(holder, type, castShadows: false);
        }
    }
}
