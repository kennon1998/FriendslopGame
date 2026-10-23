using UnityEngine;
using Friendslop.Common;

namespace Friendslop.Player
{
    // Our cat's face: big dark-rimmed eyes, a pink nose, a "w" over an open mouth (tongue, fangs)
    // and whiskers, built from shapes on the head bone and placed on the face surface measured by
    // CatAnatomy. Blinks now and then, and the eyes go wide while falling. Local and cosmetic.
    public class CatFace : MonoBehaviour
    {
        private Transform leftEye, rightEye, mouth;
        private Vector3 eyeScale;
        private float nextBlinkAt, blinkUntil;
        private Vector3 lastPosition;
        private float fallSpeed;

        public static void Build(CatAnatomy a)
        {
            if (a == null || a.head == null) return;
            var holder = new GameObject("Face").transform;
            holder.SetParent(a.head, false);
            holder.SetPositionAndRotation(a.modelRoot.position, a.modelRoot.rotation);
            // Sized in model root units whatever the head bone's own scale
            holder.localScale = new Vector3(
                a.modelRoot.lossyScale.x / Mathf.Max(0.0001f, a.head.lossyScale.x),
                a.modelRoot.lossyScale.y / Mathf.Max(0.0001f, a.head.lossyScale.y),
                a.modelRoot.lossyScale.z / Mathf.Max(0.0001f, a.head.lossyScale.z));
            var face = holder.gameObject.AddComponent<CatFace>();

            float r = a.headRadius;
            float eyeY = a.headCenter.y + r * 0.12f;
            float eyeX = r * 0.42f;
            face.eyeScale = new Vector3(r * 0.42f, r * 0.5f, r * 0.16f);
            face.leftEye = face.Eye(holder, a.FaceSurface(a.headCenter.x - eyeX, eyeY), -1f);
            face.rightEye = face.Eye(holder, a.FaceSurface(a.headCenter.x + eyeX, eyeY), 1f);

            // Nose up on the front of the face (not the snout tip: the head curves back under it),
            // and the mouth between it and the snout tip
            var nose = a.FaceSurface(a.headCenter.x, a.NoseHeight) + Vector3.forward * 0.01f;
            ProceduralPrimitives.Part(holder, PrimitiveType.Sphere, new Color(0.95f, 0.45f, 0.55f), ProceduralPrimitives.Look.Plain,
                nose, Vector3.zero, new Vector3(r * 0.22f, r * 0.14f, r * 0.12f));
            // Mouth: a short line down from the nose into a curvy ":3" upper lip (two round bowls),
            // and under it a wide-open mouth (ink rim, dark inside, pink tongue) biting the shovel
            // handle. Two fangs hang from the lip. Sized to the room left above the snout tip, and
            // tilted to lie on the face.
            float mouthTop = nose.y - r * 0.1f;
            float m = Mathf.Clamp((mouthTop - a.noseTip.y) / 0.36f, r * 1f, r * 1.6f); // the mouth's own size unit
            var top = a.FaceSurface(a.headCenter.x, mouthTop);
            var bottom = a.FaceSurface(a.headCenter.x, mouthTop - m * 0.36f);
            face.mouth = new GameObject("Mouth").transform;
            face.mouth.SetParent(holder, false);
            face.mouth.localPosition = top + Vector3.forward * 0.004f;
            var down = top - bottom;
            if (down.y > 0.0001f) face.mouth.localRotation = Quaternion.FromToRotation(Vector3.up, down.normalized);
            var ink = CartoonOutline.Ink;
            float line = m * 0.04f, lipZ = m * 0.03f;
            ProceduralPrimitives.Part(face.mouth, PrimitiveType.Cube, ink, ProceduralPrimitives.Look.Plain,
                new Vector3(0f, m * 0.035f, lipZ), Vector3.zero, new Vector3(line, m * 0.08f, line * 0.5f));
            for (int side = -1; side <= 1; side += 2)
                LipBowl(face.mouth, ink, new Vector3(side * m * 0.1f, 0f, lipZ), m * 0.1f, line);

            var open = new Vector3(0f, -m * 0.21f, 0f);
            ProceduralPrimitives.Part(face.mouth, PrimitiveType.Sphere, ink, ProceduralPrimitives.Look.Plain,
                open, Vector3.zero, new Vector3(m * 0.36f, m * 0.3f, m * 0.05f));
            ProceduralPrimitives.Part(face.mouth, PrimitiveType.Sphere, new Color(0.3f, 0.06f, 0.1f), ProceduralPrimitives.Look.Plain,
                open + new Vector3(0f, 0f, m * 0.01f), Vector3.zero, new Vector3(m * 0.3f, m * 0.24f, m * 0.05f));
            ProceduralPrimitives.Part(face.mouth, PrimitiveType.Sphere, new Color(0.98f, 0.5f, 0.58f), ProceduralPrimitives.Look.Plain,
                open + new Vector3(0f, -m * 0.07f, m * 0.022f), Vector3.zero, new Vector3(m * 0.2f, m * 0.1f, m * 0.04f));
            for (int side = -1; side <= 1; side += 2) // small diamonds tucked up under the bowls
                ProceduralPrimitives.Part(face.mouth, PrimitiveType.Cube, Color.white, ProceduralPrimitives.Look.Plain,
                    new Vector3(side * m * 0.09f, -m * 0.13f, m * 0.025f), new Vector3(0f, 0f, 45f),
                    new Vector3(m * 0.05f, m * 0.05f, m * 0.015f));

            // Whiskers: three thin dark lines fanning out from each side of the muzzle
            for (int side = -1; side <= 1; side += 2)
            {
                var root = a.FaceSurface(a.headCenter.x + side * r * 0.32f, nose.y - r * 0.08f);
                for (int k = -1; k <= 1; k++)
                {
                    var whisker = ProceduralPrimitives.Part(holder, PrimitiveType.Cube, ink, ProceduralPrimitives.Look.Plain,
                        root + new Vector3(side * r * 0.18f, k * r * 0.07f, -r * 0.04f), new Vector3(0f, side * -12f, side * k * -12f),
                        new Vector3(r * 0.4f, r * 0.032f, r * 0.032f));
                    whisker.name = "Whisker";
                }
            }

            face.nextBlinkAt = Time.time + Random.Range(1f, 4f);
        }

        // Half a ring hanging below `center` (one bowl of the ":3"), as short overlapping ink bars
        private static void LipBowl(Transform parent, Color ink, Vector3 center, float radius, float thickness)
        {
            const int segments = 10;
            for (int i = 0; i < segments; i++)
            {
                float a0 = Mathf.PI + Mathf.PI * i / segments, a1 = Mathf.PI + Mathf.PI * (i + 1) / segments;
                var p0 = new Vector3(Mathf.Cos(a0), Mathf.Sin(a0), 0f) * radius;
                var p1 = new Vector3(Mathf.Cos(a1), Mathf.Sin(a1), 0f) * radius;
                var d = p1 - p0;
                ProceduralPrimitives.Part(parent, PrimitiveType.Cube, ink, ProceduralPrimitives.Look.Plain,
                    center + (p0 + p1) * 0.5f, new Vector3(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg),
                    new Vector3(d.magnitude + thickness * 0.6f, thickness, thickness * 0.5f));
            }
        }

        // A dark rim, white, a big dark pupil looking slightly inward, and a shine
        private Transform Eye(Transform holder, Vector3 surface, float side)
        {
            var eye = new GameObject(side < 0 ? "LeftEye" : "RightEye").transform;
            eye.SetParent(holder, false);
            eye.localPosition = surface + Vector3.forward * (eyeScale.z * 0.3f);
            eye.localRotation = Quaternion.Euler(0f, side * 14f, 0f); // follows the curve of the face
            eye.localScale = eyeScale;
            ProceduralPrimitives.Part(eye, PrimitiveType.Sphere, CartoonOutline.Ink, ProceduralPrimitives.Look.Plain,
                new Vector3(0f, 0f, -0.12f), Vector3.zero, new Vector3(1.18f, 1.16f, 1f));
            ProceduralPrimitives.Part(eye, PrimitiveType.Sphere, Color.white, ProceduralPrimitives.Look.Plain,
                Vector3.zero, Vector3.zero, Vector3.one);
            ProceduralPrimitives.Part(eye, PrimitiveType.Sphere, new Color(0.06f, 0.05f, 0.08f), ProceduralPrimitives.Look.Glass,
                new Vector3(-side * 0.06f, -0.04f, 0.32f), Vector3.zero, new Vector3(0.66f, 0.72f, 0.5f));
            ProceduralPrimitives.Part(eye, PrimitiveType.Sphere, Color.white, ProceduralPrimitives.Look.Glow,
                new Vector3(-side * 0.06f + 0.14f, 0.18f, 0.55f), Vector3.zero, Vector3.one * 0.2f);
            return eye;
        }

        private void OnEnable() => lastPosition = transform.position;

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || leftEye == null) return;

            // Falling fast: eyes wide open
            float vy = (transform.position.y - lastPosition.y) / dt;
            lastPosition = transform.position;
            if (vy < -40f || vy > 40f) vy = 0f; // a teleport
            fallSpeed = Mathf.Lerp(fallSpeed, Mathf.Max(0f, -vy), 1f - Mathf.Exp(-6f * dt));
            float wide = Mathf.Lerp(1f, 1.3f, Mathf.InverseLerp(3f, 8f, fallSpeed));

            // A blink every few seconds
            if (Time.time >= nextBlinkAt)
            {
                blinkUntil = Time.time + 0.12f;
                nextBlinkAt = Time.time + Random.Range(2.5f, 6f);
            }
            float open = Time.time < blinkUntil && wide < 1.05f ? 0.12f : 1f;

            var s = new Vector3(eyeScale.x * wide, eyeScale.y * wide * open, eyeScale.z);
            leftEye.localScale = s;
            rightEye.localScale = s;
            if (mouth != null) mouth.localScale = Vector3.one * wide;
        }
    }
}
