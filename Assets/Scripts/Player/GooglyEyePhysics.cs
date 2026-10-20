using UnityEngine;

namespace Friendslop.Player
{
    public class GooglyEyePhysics : MonoBehaviour
    {
        private Transform pupil;
        private Vector2 pupilVelocity;
        private Vector2 pupilOffset;
        private Vector3 lastPosition;

        private const float MaxOffset = 0.35f;
        private const float Gravity = 8f;
        private const float Damping = 3f;
        private const float Bounciness = 0.6f;

        private void Start()
        {
            if (transform.childCount > 0)
                pupil = transform.GetChild(0);
            lastPosition = transform.position;
        }

        private void Update()
        {
            if (pupil == null) return;

            Vector3 worldDelta = transform.position - lastPosition;
            lastPosition = transform.position;

            Vector2 localDelta = new Vector2(
                Vector3.Dot(worldDelta, transform.right),
                Vector3.Dot(worldDelta, transform.up)
            );

            pupilVelocity -= localDelta * 30f;
            pupilVelocity.y -= Gravity * Time.deltaTime;
            pupilVelocity *= 1f - Damping * Time.deltaTime;
            pupilOffset += pupilVelocity * Time.deltaTime;

            if (pupilOffset.magnitude > MaxOffset)
            {
                pupilOffset = pupilOffset.normalized * MaxOffset;
                Vector2 normal = -pupilOffset.normalized;
                pupilVelocity = Vector2.Reflect(pupilVelocity, normal) * Bounciness;
            }

            pupil.localPosition = new Vector3(pupilOffset.x, pupilOffset.y, 0.3f);
        }
    }
}
