using UnityEngine;
using Friendslop.Common;
using Look = Friendslop.Common.ProceduralPrimitives.Look;

namespace Friendslop.Player
{
    // A blocky cheetah built from primitives, for the Cheetah boss (it doesn't dig, so no shovel).
    // Same model space as the cat (feet at -1, facing +Z, ShovelController scales 2 units to the
    // body height), but long and low: thin legs, a deep chest, small head, tear marks, a long
    // spotted tail, and the player's color as a collar. It gallops faster the faster it goes.
    // Purely cosmetic; built on every machine.
    public class CheetahModel : MonoBehaviour
    {
        private Transform frontL, frontR, backL, backR, spine, tail;
        private Vector3 lastPos;
        private float speed, phase;

        public static CheetahModel Build(Transform root, BossType boss, Color playerTint)
        {
            var c = new GameObject("Cheetah").AddComponent<CheetahModel>();
            c.transform.SetParent(root, false);
            Color fur = boss.furColor, spot = boss.backColor, belly = boss.skinColor;

            // Legs: long and thin, pivoting at the shoulders and hips
            c.frontL = Leg(c.transform, new Vector3(-0.2f, -0.05f, 0.6f), fur, belly);
            c.frontR = Leg(c.transform, new Vector3(0.2f, -0.05f, 0.6f), fur, belly);
            c.backL = Leg(c.transform, new Vector3(-0.2f, -0.05f, -0.6f), fur, belly);
            c.backR = Leg(c.transform, new Vector3(0.2f, -0.05f, -0.6f), fur, belly);

            // Body: deep chest, tucked waist, pale belly, spots
            c.spine = Pivot(c.transform, new Vector3(0f, 0.15f, 0f));
            Box(c.spine, fur, new Vector3(0f, 0.02f, 0.45f), Vector3.zero, new Vector3(0.55f, 0.55f, 0.8f));     // chest
            Box(c.spine, fur, new Vector3(0f, 0.06f, -0.35f), Vector3.zero, new Vector3(0.48f, 0.42f, 0.9f));    // waist and hips
            Box(c.spine, belly, new Vector3(0f, -0.2f, 0.1f), Vector3.zero, new Vector3(0.4f, 0.12f, 1.3f));     // belly
            var rng = new System.Random(7); // the same spots on every machine
            for (int i = 0; i < 26; i++)
            {
                float z = Mathf.Lerp(-0.75f, 0.8f, (float)rng.NextDouble());
                float side = rng.NextDouble() < 0.5 ? -1f : 1f;
                float y = Mathf.Lerp(-0.08f, 0.26f, (float)rng.NextDouble());
                bool top = rng.NextDouble() < 0.35;
                float halfW = z > 0f ? 0.276f : 0.241f;
                Vector3 pos = top ? new Vector3(side * Mathf.Lerp(0f, 0.18f, (float)rng.NextDouble()), z > 0f ? 0.3f : 0.275f, z)
                                  : new Vector3(side * halfW, y, z);
                Box(c.spine, spot, pos, Vector3.zero, top ? new Vector3(0.07f, 0.012f, 0.07f) : new Vector3(0.012f, 0.07f, 0.07f));
            }

            // Head: small, forward on a raised neck; pale muzzle, black tear marks, amber eyes
            var head = Pivot(c.spine, new Vector3(0f, 0.3f, 0.95f));
            Box(head, fur, new Vector3(0f, -0.08f, -0.12f), new Vector3(-30f, 0f, 0f), new Vector3(0.28f, 0.3f, 0.3f)); // neck
            Box(head, fur, new Vector3(0f, 0.05f, 0.08f), Vector3.zero, new Vector3(0.36f, 0.3f, 0.32f));
            Box(head, belly, new Vector3(0f, -0.04f, 0.26f), Vector3.zero, new Vector3(0.2f, 0.14f, 0.1f));     // muzzle
            Box(head, spot, new Vector3(0f, 0.0f, 0.315f), Vector3.zero, new Vector3(0.07f, 0.05f, 0.02f));     // nose
            Box(head, spot, new Vector3(-0.09f, -0.01f, 0.245f), new Vector3(0f, 0f, 10f), new Vector3(0.025f, 0.13f, 0.02f)); // tear marks
            Box(head, spot, new Vector3(0.09f, -0.01f, 0.245f), new Vector3(0f, 0f, -10f), new Vector3(0.025f, 0.13f, 0.02f));
            Box(head, boss.eyeColor, new Vector3(-0.09f, 0.09f, 0.245f), Vector3.zero, new Vector3(0.06f, 0.045f, 0.02f));
            Box(head, boss.eyeColor, new Vector3(0.09f, 0.09f, 0.245f), Vector3.zero, new Vector3(0.06f, 0.045f, 0.02f));
            Box(head, Color.black, new Vector3(-0.09f, 0.09f, 0.256f), Vector3.zero, new Vector3(0.02f, 0.035f, 0.01f));
            Box(head, Color.black, new Vector3(0.09f, 0.09f, 0.256f), Vector3.zero, new Vector3(0.02f, 0.035f, 0.01f));
            Box(head, fur, new Vector3(-0.12f, 0.24f, 0.02f), Vector3.zero, new Vector3(0.08f, 0.08f, 0.04f));  // ears
            Box(head, fur, new Vector3(0.12f, 0.24f, 0.02f), Vector3.zero, new Vector3(0.08f, 0.08f, 0.04f));
            Box(head, playerTint, new Vector3(0f, -0.14f, -0.12f), new Vector3(-30f, 0f, 0f), new Vector3(0.31f, 0.06f, 0.33f)); // collar: whose cheetah

            // Tail: long, spotted, ringed black toward a pale tip
            c.tail = Pivot(c.spine, new Vector3(0f, 0.16f, -0.8f));
            for (int i = 0; i < 6; i++)
            {
                Color col = i >= 4 ? (i == 5 ? belly : spot) : (i % 2 == 0 ? fur : spot);
                Box(c.tail, col, new Vector3(0f, -0.06f * i, -0.13f - 0.17f * i), new Vector3(20f, 0f, 0f), new Vector3(0.09f, 0.09f, 0.18f));
            }

            foreach (var r in c.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            c.lastPos = c.transform.position;
            return c;
        }

        private static Transform Leg(Transform parent, Vector3 hip, Color fur, Color paw)
        {
            var leg = Pivot(parent, hip);
            Box(leg, fur, new Vector3(0f, -0.45f, 0f), Vector3.zero, new Vector3(0.14f, 0.9f, 0.16f));
            Box(leg, paw, new Vector3(0f, -0.92f, 0.04f), Vector3.zero, new Vector3(0.15f, 0.06f, 0.2f));
            return leg;
        }

        private static Transform Pivot(Transform parent, Vector3 pos)
        {
            var t = new GameObject("Pivot").transform;
            t.SetParent(parent, false);
            t.localPosition = pos;
            return t;
        }

        private static void Box(Transform parent, Color color, Vector3 pos, Vector3 euler, Vector3 scale)
        {
            ProceduralPrimitives.Part(parent, PrimitiveType.Cube, color, Look.Plain, pos, euler, scale, shadows: true);
        }

        // Gallop: front legs together, back legs together, half a stride apart; the spine
        // flexes and the tail streams out behind at speed. Standing still, the tail swishes.
        private void Update()
        {
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 delta = transform.position - lastPos;
            lastPos = transform.position;
            delta.y = 0f;
            speed = Mathf.Lerp(speed, delta.magnitude / dt, Mathf.Clamp01(dt * 8f));

            float run = Mathf.Clamp01(speed / 6f);
            phase += dt * (3f + speed * 1.3f);
            float s = Mathf.Sin(phase), sBack = Mathf.Sin(phase + Mathf.PI);
            float reach = 50f * run;
            frontL.localRotation = Quaternion.Euler(s * reach, 0f, 0f);
            frontR.localRotation = Quaternion.Euler(Mathf.Sin(phase + 0.4f) * reach, 0f, 0f);
            backL.localRotation = Quaternion.Euler(sBack * reach, 0f, 0f);
            backR.localRotation = Quaternion.Euler(Mathf.Sin(phase + Mathf.PI + 0.4f) * reach, 0f, 0f);
            spine.localPosition = new Vector3(0f, 0.15f + Mathf.Abs(s) * 0.06f * run, 0f);
            spine.localRotation = Quaternion.Euler(s * 4f * run, 0f, 0f);
            float swish = Mathf.Sin(Time.time * 2.5f) * 25f * (1f - run);
            tail.localRotation = Quaternion.Euler(Mathf.Lerp(25f, -5f, run) + s * 6f * run, swish, 0f);
        }
    }
}
