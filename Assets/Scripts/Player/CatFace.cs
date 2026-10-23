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
            BuildMouth(face, holder, a, nose);

            // Whiskers: three thin dark lines fanning out from each side of the muzzle
            for (int side = -1; side <= 1; side += 2)
            {
                var root = a.FaceSurface(a.headCenter.x + side * r * 0.32f, nose.y - r * 0.08f);
                for (int k = -1; k <= 1; k++)
                {
                    var whisker = ProceduralPrimitives.Part(holder, PrimitiveType.Cube, CartoonOutline.Ink, ProceduralPrimitives.Look.Plain,
                        root + new Vector3(side * r * 0.18f, k * r * 0.07f, -r * 0.04f), new Vector3(0f, side * -12f, side * k * -12f),
                        new Vector3(r * 0.4f, r * 0.032f, r * 0.032f));
                    whisker.name = "Whisker";
                }
            }

            face.nextBlinkAt = Time.time + Random.Range(1f, 4f);
        }

        // Mouth: a 3D jaw clamped on the shovel handle. Two puffy white pads (the ":3" upper lip)
        // hang over the handle, a round chin sits under it, the dark inside of the mouth shows
        // around it, and two fangs bite down on its front. Placed where the held shovel's handle
        // crosses the middle of the face and tilted along it; a short line runs down from the
        // nose to the lip. Without a held shovel it sits under the nose, closed on nothing.
        private static void BuildMouth(CatFace face, Transform holder, CatAnatomy a, Vector3 nose)
        {
            float r = a.headRadius;
            float m = Mathf.Clamp((nose.y - a.noseTip.y) / 0.3f, r * 1f, r * 1.6f); // the mouth's own size unit
            float hr = m * 0.06f;                                                    // handle radius
            Vector3 bite = a.FaceSurface(a.headCenter.x, nose.y - m * 0.3f);
            Vector3 along = Vector3.right;

            var shovel = FindDeep(a.modelRoot, "HeldShovel");
            if (shovel != null)
            {
                // The handle is the held shovel's Z axis (ShovelMeshBuilder), 0.065 thick
                var p = a.modelRoot.InverseTransformPoint(shovel.position);
                var dir = a.modelRoot.InverseTransformDirection(shovel.forward).normalized;
                if (Mathf.Abs(dir.x) > 0.3f)
                {
                    bite = p + dir * ((a.headCenter.x - p.x) / dir.x);
                    bite.y = Mathf.Clamp(bite.y, a.noseTip.y - r, nose.y - m * 0.12f);
                    along = dir.x > 0f ? dir : -dir;
                    hr = 0.0325f * shovel.lossyScale.x / Mathf.Max(0.0001f, a.modelRoot.lossyScale.x);
                }
            }

            face.mouth = new GameObject("Mouth").transform;
            face.mouth.SetParent(holder, false);
            face.mouth.localPosition = bite;
            // Lie along the handle (a crooked grin when it slopes), facing forward
            var flat = new Vector3(along.x, along.y, 0f);
            face.mouth.localRotation = Quaternion.FromToRotation(Vector3.right, flat.sqrMagnitude > 0.0001f ? flat.normalized : Vector3.right);

            // How deep the jaw runs: from the face (or the handle, if it's further back) to just
            // in front of the handle, so the lips wrap it and still meet the head
            float faceZ = a.FaceSurface(a.headCenter.x, bite.y + hr + m * 0.06f).z - bite.z;
            float front = Mathf.Max(hr * 1.4f, faceZ + m * 0.08f);
            float back = Mathf.Min(faceZ, 0f) - m * 0.05f;
            float depth = front - back, mid = (front + back) * 0.5f;

            var muzzle = new Color(0.97f, 0.95f, 0.92f);
            var plain = ProceduralPrimitives.Look.Plain;
            ProceduralPrimitives.Part(face.mouth, PrimitiveType.Sphere, new Color(0.3f, 0.06f, 0.1f), plain,
                new Vector3(0f, 0f, mid - depth * 0.15f), Vector3.zero, new Vector3(m * 0.4f, hr * 2f + m * 0.03f, depth * 0.7f)).name = "Inside";
            for (int side = -1; side <= 1; side += 2)
            {
                var pad = ProceduralPrimitives.Part(face.mouth, PrimitiveType.Sphere, muzzle, plain,
                    new Vector3(side * m * 0.11f, hr + m * 0.05f, mid), Vector3.zero, new Vector3(m * 0.26f, m * 0.19f, depth));
                pad.name = "LipPad";
                CartoonOutline.Add(pad.GetComponent<Renderer>(), 0.007f);
                var fang = ProceduralPrimitives.Part(face.mouth, PrimitiveType.Sphere, Color.white, plain,
                    new Vector3(side * m * 0.06f, hr * 0.5f, front - m * 0.015f), Vector3.zero, new Vector3(m * 0.04f, m * 0.1f, m * 0.035f));
                fang.name = "Fang";
                CartoonOutline.Add(fang.GetComponent<Renderer>(), 0.003f);
            }
            var chin = ProceduralPrimitives.Part(face.mouth, PrimitiveType.Sphere, muzzle, plain,
                new Vector3(0f, -hr - m * 0.045f, mid - depth * 0.05f), Vector3.zero, new Vector3(m * 0.28f, m * 0.14f, depth * 0.9f));
            chin.name = "Chin";
            CartoonOutline.Add(chin.GetComponent<Renderer>(), 0.007f);

            // Nose line: from under the nose down to where the two pads meet
            var lipTop = bite + face.mouth.localRotation * new Vector3(0f, hr + m * 0.12f, front - m * 0.02f);
            var noseBottom = nose + Vector3.down * r * 0.06f;
            var span = noseBottom - lipTop;
            if (span.y > 0.001f)
                ProceduralPrimitives.Part(holder, PrimitiveType.Cube, CartoonOutline.Ink, plain,
                    (noseBottom + lipTop) * 0.5f, Quaternion.FromToRotation(Vector3.up, span.normalized).eulerAngles,
                    new Vector3(m * 0.035f, span.magnitude, m * 0.02f)).name = "NoseLine";
        }

        private static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            foreach (Transform c in t)
            {
                var f = FindDeep(c, name);
                if (f != null) return f;
            }
            return null;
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
