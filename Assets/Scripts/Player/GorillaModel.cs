using UnityEngine;
using Friendslop.Common;
using Look = Friendslop.Common.ProceduralPrimitives.Look;

namespace Friendslop.Player
{
    // A blocky gorilla built from primitives, for boss bots. Same model space as the cat (2 units
    // tall, feet at -1, facing +Z), so ShovelController sizes it the same way. Natural colors
    // (black fur, silverback saddle, dark skin, brown eyes), hunched torso,
    // brow ridge, long knuckle-walking arms that swing with its speed, the player's color as a
    // wristband, and the shovel in its right fist. Purely cosmetic; built on every machine.
    public class GorillaModel : MonoBehaviour
    {
        private Transform armL, armR, legL, legR, torso;
        private Vector3 lastPos;
        private float speed, phase;

        public static GorillaModel Build(Transform root, BossType boss, ShovelType shovel, Color playerTint)
        {
            var g = new GameObject("Gorilla").AddComponent<GorillaModel>();
            g.transform.SetParent(root, false);
            Color fur = boss.furColor, skin = boss.skinColor, dark = fur * 0.6f;
            dark.a = 1f;

            // Legs: short and thick, pivoting at the hip
            g.legL = Pivot(g.transform, new Vector3(-0.28f, -0.45f, -0.1f));
            g.legR = Pivot(g.transform, new Vector3(0.28f, -0.45f, -0.1f));
            foreach (var leg in new[] { g.legL, g.legR })
            {
                Box(leg, fur, new Vector3(0f, -0.25f, 0f), Vector3.zero, new Vector3(0.32f, 0.5f, 0.34f));
                Box(leg, skin, new Vector3(0f, -0.52f, 0.08f), Vector3.zero, new Vector3(0.3f, 0.08f, 0.44f)); // foot
            }

            // Torso: big, hunched forward, with a pale chest
            g.torso = Pivot(g.transform, new Vector3(0f, -0.4f, -0.1f));
            Box(g.torso, fur, new Vector3(0f, 0.15f, 0f), new Vector3(10f, 0f, 0f), new Vector3(0.9f, 0.5f, 0.6f));   // belly
            Box(g.torso, fur, new Vector3(0f, 0.65f, 0.12f), new Vector3(25f, 0f, 0f), new Vector3(1.15f, 0.65f, 0.75f)); // shoulders
            Box(g.torso, skin, new Vector3(0f, 0.55f, 0.47f), new Vector3(25f, 0f, 0f), new Vector3(0.6f, 0.45f, 0.06f)); // chest
            // Silverback: the grey saddle over the back and down to the hips
            Box(g.torso, boss.backColor, new Vector3(0f, 0.6f, -0.12f), new Vector3(25f, 0f, 0f), new Vector3(1.17f, 0.56f, 0.44f));
            Box(g.torso, boss.backColor, new Vector3(0f, 0.2f, -0.16f), new Vector3(10f, 0f, 0f), new Vector3(0.92f, 0.44f, 0.3f));

            // Head: low and forward between the shoulders
            var head = Pivot(g.torso, new Vector3(0f, 1.08f, 0.42f));
            Box(head, fur, Vector3.zero, Vector3.zero, new Vector3(0.48f, 0.46f, 0.44f));
            Box(head, fur, new Vector3(0f, 0.22f, -0.04f), Vector3.zero, new Vector3(0.36f, 0.16f, 0.34f));          // crest
            Box(head, dark, new Vector3(0f, 0.08f, 0.22f), Vector3.zero, new Vector3(0.5f, 0.1f, 0.12f));           // brow
            Box(head, skin, new Vector3(0f, -0.09f, 0.21f), Vector3.zero, new Vector3(0.36f, 0.22f, 0.16f));        // muzzle
            Box(head, dark, new Vector3(-0.06f, -0.03f, 0.29f), Vector3.zero, new Vector3(0.05f, 0.04f, 0.02f));    // nostrils
            Box(head, dark, new Vector3(0.06f, -0.03f, 0.29f), Vector3.zero, new Vector3(0.05f, 0.04f, 0.02f));
            Box(head, boss.eyeColor, new Vector3(-0.12f, 0.01f, 0.225f), Vector3.zero, new Vector3(0.08f, 0.06f, 0.02f)); // eyes
            Box(head, boss.eyeColor, new Vector3(0.12f, 0.01f, 0.225f), Vector3.zero, new Vector3(0.08f, 0.06f, 0.02f));
            Box(head, Color.black, new Vector3(-0.12f, 0.008f, 0.236f), Vector3.zero, new Vector3(0.03f, 0.03f, 0.01f));
            Box(head, Color.black, new Vector3(0.12f, 0.008f, 0.236f), Vector3.zero, new Vector3(0.03f, 0.03f, 0.01f));

            // Arms: long, from the shoulders down to the knuckles
            g.armL = Pivot(g.torso, new Vector3(-0.66f, 0.85f, 0.2f));
            g.armR = Pivot(g.torso, new Vector3(0.66f, 0.85f, 0.2f));
            foreach (var arm in new[] { g.armL, g.armR })
            {
                Box(arm, fur, new Vector3(0f, -0.35f, 0f), Vector3.zero, new Vector3(0.32f, 0.72f, 0.32f)); // upper arm
                Box(arm, fur, new Vector3(0f, -0.97f, 0.06f), Vector3.zero, new Vector3(0.28f, 0.6f, 0.28f)); // forearm
                Box(arm, skin, new Vector3(0f, -1.32f, 0.1f), Vector3.zero, new Vector3(0.3f, 0.16f, 0.3f)); // fist
            }

            // A thin wristband in the player's color, so you can still tell whose gorilla it is
            Box(g.armL, playerTint, new Vector3(0f, -1.2f, 0.06f), Vector3.zero, new Vector3(0.31f, 0.07f, 0.31f));

            // The shovel, gripped in the right fist and pointing ahead
            if (shovel != null)
            {
                var grip = Pivot(g.armR, new Vector3(0f, -1.32f, 0.12f));
                grip.localRotation = Quaternion.Euler(70f, 0f, 0f);
                grip.localScale = Vector3.one * 1.3f;
                ShovelMeshBuilder.Build(grip, shovel, castShadows: true);
            }

            foreach (var r in g.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            g.lastPos = g.transform.position;
            return g;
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

        // Knuckle-walk: arms and legs swing opposite each other, faster the faster it goes;
        // standing still it breathes. Speed comes from position change, so it works for everyone.
        private void Update()
        {
            float dt = Mathf.Max(Time.deltaTime, 0.0001f);
            Vector3 delta = transform.position - lastPos;
            lastPos = transform.position;
            delta.y = 0f;
            speed = Mathf.Lerp(speed, delta.magnitude / dt, Mathf.Clamp01(dt * 8f));

            float walk = Mathf.Clamp01(speed / 3f);
            phase += dt * (2f + speed * 1.6f);
            float swing = Mathf.Sin(phase) * 32f * walk;
            armL.localRotation = Quaternion.Euler(-12f + swing, 0f, -4f);
            armR.localRotation = Quaternion.Euler(-12f - swing, 0f, 4f);
            legL.localRotation = Quaternion.Euler(-swing * 0.8f, 0f, 0f);
            legR.localRotation = Quaternion.Euler(swing * 0.8f, 0f, 0f);
            float breathe = Mathf.Sin(Time.time * 2.2f) * 0.012f * (1f - walk);
            torso.localPosition = new Vector3(0f, -0.4f + breathe + Mathf.Abs(Mathf.Sin(phase)) * 0.04f * walk, -0.1f);
        }
    }
}
