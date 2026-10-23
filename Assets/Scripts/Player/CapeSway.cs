using UnityEngine;

namespace Friendslop.Player
{
    // Lifts a cape's loose end off the cat's back as it moves, with a little flutter. The cape lies
    // along the back from a hinge at the shoulders (along -Z); turning around x lifts that end.
    // Local and cosmetic: it reads how fast the hinge itself is moving, so it works the same for
    // your cat, other people's, and the lobby previews.
    public class CapeSway : MonoBehaviour
    {
        const float RestAngle = 3f, MaxLift = 40f, LiftPerSpeed = 6f;

        private Vector3 lastPosition;
        private float speed, angle = RestAngle;

        private void OnEnable()
        {
            lastPosition = transform.position;
        }

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            Vector3 moved = transform.position - lastPosition;
            lastPosition = transform.position;
            moved.y = 0f;
            float instant = moved.magnitude / dt;
            if (instant > 40f) instant = 0f; // a teleport, not a run
            speed = Mathf.Lerp(speed, instant, 1f - Mathf.Exp(-8f * dt));

            float target = RestAngle + Mathf.Min(speed * LiftPerSpeed, MaxLift)
                + Mathf.Sin(Time.time * 9f) * Mathf.Min(speed, 6f) * 0.9f   // flapping while running
                + Mathf.Sin(Time.time * 1.7f) * 1.5f;                        // a slow idle drift
            angle = Mathf.Lerp(angle, target, 1f - Mathf.Exp(-10f * dt));
            // The hinge's own x axis: a positive turn raises the loose end
            transform.localRotation = Quaternion.Euler(angle, 0f, 0f);
        }
    }
}
