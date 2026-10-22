using UnityEngine;
using Friendslop.Game;
using static Friendslop.Common.ProceduralPrimitives;

namespace Friendslop.Player
{
    // A little 3D figure for each power-up orb, built from primitives (no art assets needed), so
    // you can tell them apart from across the arena. About 1 unit tall, centered on the origin;
    // ArenaManager scales it down and puts it on a glowing disc in the power-up's color.
    public static class PowerUpModels
    {
        static readonly Color Gold = new Color(1f, 0.78f, 0.2f);
        static readonly Color Steel = new Color(0.78f, 0.8f, 0.86f);
        static readonly Color Wood = new Color(0.55f, 0.34f, 0.17f);
        static readonly Color DarkWood = new Color(0.3f, 0.18f, 0.09f);
        static readonly Color Spark = new Color(1f, 0.9f, 0.4f);

        public static GameObject Build(PowerUpType type)
        {
            var root = new GameObject($"Figure_{type}").transform;
            var c = PowerUps.Get(type).color;
            switch (type)
            {
                case PowerUpType.BlurBomb: // a round blue bomb with a glowing band and a lit fuse
                    Part(root, PrimitiveType.Sphere, new Color(0.12f, 0.14f, 0.3f), Look.Plain, new Vector3(0f, -0.08f, 0f), Vector3.zero, Vector3.one * 0.62f);
                    Part(root, PrimitiveType.Cylinder, c, Look.Glow, new Vector3(0f, -0.08f, 0f), Vector3.zero, new Vector3(0.64f, 0.04f, 0.64f));
                    Part(root, PrimitiveType.Cylinder, Steel, Look.Metal, new Vector3(0f, 0.25f, 0f), Vector3.zero, new Vector3(0.16f, 0.04f, 0.16f));
                    Part(root, PrimitiveType.Cylinder, new Color(0.8f, 0.7f, 0.5f), Look.Plain, new Vector3(0.04f, 0.35f, 0f), new Vector3(0f, 0f, -25f), new Vector3(0.035f, 0.08f, 0.035f));
                    Part(root, PrimitiveType.Sphere, Spark, Look.Glow, new Vector3(0.09f, 0.44f, 0f), Vector3.zero, Vector3.one * 0.11f);
                    break;

                case PowerUpType.SlowTrap: // a snail in a mud puddle
                {
                    var body = new Color(0.8f, 0.72f, 0.45f);
                    Part(root, PrimitiveType.Cylinder, new Color(0.3f, 0.19f, 0.08f), Look.Plain, new Vector3(0f, -0.45f, 0f), Vector3.zero, new Vector3(0.85f, 0.015f, 0.6f));
                    Part(root, PrimitiveType.Capsule, body, Look.Plain, new Vector3(0.02f, -0.34f, 0f), new Vector3(0f, 0f, 90f), new Vector3(0.18f, 0.36f, 0.18f));
                    Part(root, PrimitiveType.Sphere, c, Look.Plain, new Vector3(-0.06f, -0.06f, 0f), Vector3.zero, new Vector3(0.5f, 0.5f, 0.34f));
                    foreach (float side in new[] { 1f, -1f }) // the spiral on both sides of the shell
                    {
                        Part(root, PrimitiveType.Sphere, new Color(0.38f, 0.22f, 0.09f), Look.Plain, new Vector3(-0.06f, -0.06f, 0.12f * side), Vector3.zero, new Vector3(0.3f, 0.3f, 0.12f));
                        Part(root, PrimitiveType.Sphere, new Color(0.85f, 0.65f, 0.35f), Look.Plain, new Vector3(-0.06f, -0.06f, 0.17f * side), Vector3.zero, new Vector3(0.12f, 0.12f, 0.05f));
                        Part(root, PrimitiveType.Cylinder, body, Look.Plain, new Vector3(0.33f, -0.17f, 0.05f * side), new Vector3(0f, 0f, -15f), new Vector3(0.025f, 0.09f, 0.025f));
                        Part(root, PrimitiveType.Sphere, Color.white, Look.Plain, new Vector3(0.36f, -0.07f, 0.05f * side), Vector3.zero, Vector3.one * 0.065f);
                        Part(root, PrimitiveType.Sphere, Color.black, Look.Plain, new Vector3(0.385f, -0.07f, 0.05f * side), Vector3.zero, Vector3.one * 0.03f);
                    }
                    break;
                }

                case PowerUpType.BigDig: // a big golden shovel, blade down
                    Part(root, PrimitiveType.Cube, Wood, Look.Plain, new Vector3(0f, 0.45f, 0f), Vector3.zero, new Vector3(0.24f, 0.06f, 0.06f));
                    Part(root, PrimitiveType.Cylinder, Wood, Look.Plain, new Vector3(0f, 0.17f, 0f), Vector3.zero, new Vector3(0.06f, 0.28f, 0.06f));
                    Part(root, PrimitiveType.Cylinder, Steel, Look.Metal, new Vector3(0f, -0.1f, 0f), Vector3.zero, new Vector3(0.1f, 0.05f, 0.1f));
                    Part(root, PrimitiveType.Cube, Gold, Look.Metal, new Vector3(0f, -0.3f, 0f), Vector3.zero, new Vector3(0.56f, 0.36f, 0.05f));
                    Part(root, PrimitiveType.Cube, c, Look.Glow, new Vector3(0f, -0.48f, 0f), Vector3.zero, new Vector3(0.58f, 0.03f, 0.06f));
                    break;

                case PowerUpType.ScreenShake: // a red screen with a zigzag, jittering lines either side
                {
                    Part(root, PrimitiveType.Cube, new Color(0.15f, 0.15f, 0.18f), Look.Plain, new Vector3(0f, 0.05f, 0f), Vector3.zero, new Vector3(0.72f, 0.52f, 0.12f));
                    foreach (float side in new[] { 1f, -1f })
                    {
                        Part(root, PrimitiveType.Cube, c, Look.Glow, new Vector3(0f, 0.05f, 0.065f * side), Vector3.zero, new Vector3(0.6f, 0.4f, 0.01f));
                        float z = 0.075f * side;
                        Segment(root, Color.white, new Vector2(-0.25f, 0.05f), new Vector2(-0.12f, 0.17f), 0.035f, z);
                        Segment(root, Color.white, new Vector2(-0.12f, 0.17f), new Vector2(0f, -0.08f), 0.035f, z);
                        Segment(root, Color.white, new Vector2(0f, -0.08f), new Vector2(0.12f, 0.17f), 0.035f, z);
                        Segment(root, Color.white, new Vector2(0.12f, 0.17f), new Vector2(0.25f, 0.05f), 0.035f, z);
                        Segment(root, c, new Vector2(0.44f * side, -0.08f), new Vector2(0.48f * side, 0.18f), 0.03f, 0f);
                    }
                    Part(root, PrimitiveType.Cube, new Color(0.15f, 0.15f, 0.18f), Look.Plain, new Vector3(0f, -0.28f, 0f), Vector3.zero, new Vector3(0.08f, 0.14f, 0.08f));
                    Part(root, PrimitiveType.Cube, new Color(0.15f, 0.15f, 0.18f), Look.Plain, new Vector3(0f, -0.36f, 0f), Vector3.zero, new Vector3(0.36f, 0.03f, 0.2f));
                    break;
                }

                case PowerUpType.ReverseControls: // two arrows pointing opposite ways
                    Arrow(root, c, new Vector2(-0.38f, 0.17f), new Vector2(0.38f, 0.17f), 0.09f);
                    Arrow(root, c, new Vector2(0.38f, -0.17f), new Vector2(-0.38f, -0.17f), 0.09f);
                    break;

                case PowerUpType.IceFloor: // a pile of ice cubes with a snowflake on top
                {
                    var ice = new Color(c.r, c.g, c.b, 0.65f);
                    Part(root, PrimitiveType.Cube, ice, Look.Glass, new Vector3(-0.13f, -0.28f, 0f), new Vector3(0f, 10f, 0f), Vector3.one * 0.36f);
                    Part(root, PrimitiveType.Cube, ice, Look.Glass, new Vector3(0.18f, -0.3f, 0.05f), new Vector3(0f, 30f, 0f), Vector3.one * 0.32f);
                    Part(root, PrimitiveType.Cube, ice, Look.Glass, new Vector3(0.02f, 0.02f, -0.02f), new Vector3(12f, 35f, 8f), Vector3.one * 0.32f);
                    for (int i = 0; i < 3; i++)
                    {
                        float a = i * 60f * Mathf.Deg2Rad;
                        var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 0.16f;
                        Segment(root, Color.white, new Vector2(0f, 0.36f) - d, new Vector2(0f, 0.36f) + d, 0.035f, 0f);
                    }
                    break;
                }

                case PowerUpType.SpeedBoost: // a lightning bolt
                    Segment(root, c, new Vector2(0.14f, 0.48f), new Vector2(-0.12f, 0.02f), 0.11f, 0f);
                    Segment(root, c, new Vector2(-0.14f, 0.02f), new Vector2(0.14f, 0.02f), 0.11f, 0f);
                    Segment(root, c, new Vector2(0.12f, 0.02f), new Vector2(-0.14f, -0.48f), 0.11f, 0f);
                    break;

                case PowerUpType.Bat: // a baseball bat, leaning
                {
                    var bat = new GameObject("Bat").transform;
                    bat.SetParent(root, false);
                    bat.localRotation = Quaternion.Euler(0f, 0f, -30f);
                    Part(bat, PrimitiveType.Cylinder, DarkWood, Look.Plain, new Vector3(0f, -0.47f, 0f), Vector3.zero, new Vector3(0.1f, 0.015f, 0.1f));
                    Part(bat, PrimitiveType.Cylinder, new Color(0.15f, 0.15f, 0.18f), Look.Plain, new Vector3(0f, -0.33f, 0f), Vector3.zero, new Vector3(0.06f, 0.13f, 0.06f));
                    Part(bat, PrimitiveType.Cylinder, Wood, Look.Plain, new Vector3(0f, -0.12f, 0f), Vector3.zero, new Vector3(0.08f, 0.1f, 0.08f));
                    Part(bat, PrimitiveType.Cylinder, Wood, Look.Plain, new Vector3(0f, 0.17f, 0f), Vector3.zero, new Vector3(0.12f, 0.22f, 0.12f));
                    Part(bat, PrimitiveType.Sphere, Wood, Look.Plain, new Vector3(0f, 0.39f, 0f), Vector3.zero, Vector3.one * 0.12f);
                    break;
                }

                case PowerUpType.SuperJump: // a spring with an up arrow over it
                    CoilObject(root, new Vector3(0f, -0.42f, 0f), 5, 0.5f, 0.17f, 0.035f, Steel);
                    Part(root, PrimitiveType.Cylinder, Steel, Look.Metal, new Vector3(0f, -0.44f, 0f), Vector3.zero, new Vector3(0.42f, 0.02f, 0.42f));
                    Part(root, PrimitiveType.Cylinder, new Color(0.95f, 0.25f, 0.25f), Look.Plain, new Vector3(0f, 0.1f, 0f), Vector3.zero, new Vector3(0.44f, 0.04f, 0.44f));
                    Arrow(root, c, new Vector2(0f, 0.18f), new Vector2(0f, 0.52f), 0.08f);
                    break;

                case PowerUpType.LongShovel: // a very long shovel, leaning
                {
                    var shovel = new GameObject("Shovel").transform;
                    shovel.SetParent(root, false);
                    shovel.localRotation = Quaternion.Euler(0f, 0f, 25f);
                    Part(shovel, PrimitiveType.Cube, Wood, Look.Plain, new Vector3(0f, 0.52f, 0f), Vector3.zero, new Vector3(0.16f, 0.04f, 0.04f));
                    Part(shovel, PrimitiveType.Cylinder, c, Look.Plain, new Vector3(0f, 0.06f, 0f), Vector3.zero, new Vector3(0.04f, 0.46f, 0.04f));
                    Part(shovel, PrimitiveType.Cube, Steel, Look.Metal, new Vector3(0f, -0.48f, 0f), Vector3.zero, new Vector3(0.2f, 0.16f, 0.03f));
                    break;
                }

                case PowerUpType.Swap: // two cat heads with swap arrows over them
                    CatHead(root, new Vector3(-0.24f, -0.2f, 0f), new Color(1f, 0.6f, 0.2f));
                    CatHead(root, new Vector3(0.24f, -0.2f, 0f), new Color(0.55f, 0.55f, 0.62f));
                    Arrow(root, c, new Vector2(-0.34f, 0.2f), new Vector2(0.34f, 0.2f), 0.06f);
                    Arrow(root, c, new Vector2(0.34f, 0.42f), new Vector2(-0.34f, 0.42f), 0.06f);
                    break;

                case PowerUpType.HotPotato: // a lumpy potato with a lit fuse
                {
                    var skin = new Color(0.72f, 0.5f, 0.28f);
                    Part(root, PrimitiveType.Sphere, skin, Look.Plain, new Vector3(0f, -0.12f, 0f), new Vector3(0f, 0f, 15f), new Vector3(0.66f, 0.44f, 0.44f));
                    Part(root, PrimitiveType.Sphere, skin, Look.Plain, new Vector3(0.18f, -0.04f, 0.05f), Vector3.zero, Vector3.one * 0.26f);
                    var spot = new Color(0.45f, 0.3f, 0.15f);
                    Part(root, PrimitiveType.Sphere, spot, Look.Plain, new Vector3(-0.15f, -0.05f, 0.18f), Vector3.zero, Vector3.one * 0.07f);
                    Part(root, PrimitiveType.Sphere, spot, Look.Plain, new Vector3(0.05f, -0.22f, -0.19f), Vector3.zero, Vector3.one * 0.06f);
                    Part(root, PrimitiveType.Sphere, spot, Look.Plain, new Vector3(-0.22f, -0.2f, -0.12f), Vector3.zero, Vector3.one * 0.05f);
                    Part(root, PrimitiveType.Cylinder, new Color(0.8f, 0.7f, 0.5f), Look.Plain, new Vector3(-0.05f, 0.19f, 0f), new Vector3(0f, 0f, 20f), new Vector3(0.035f, 0.1f, 0.035f));
                    Part(root, PrimitiveType.Sphere, c, Look.Glow, new Vector3(-0.1f, 0.31f, 0f), Vector3.zero, Vector3.one * 0.14f);
                    Part(root, PrimitiveType.Sphere, Spark, Look.Glow, new Vector3(-0.1f, 0.31f, 0f), Vector3.zero, Vector3.one * 0.07f);
                    break;
                }

                default: // never spawns as an orb (Blinded); a glowing block just in case
                    Part(root, PrimitiveType.Cube, c, Look.Glow, Vector3.zero, new Vector3(45f, 0f, 45f), Vector3.one * 0.4f);
                    break;
            }
            return root.gameObject;
        }

        // A glowing bar from a to b in the XY plane, at depth z
        private static void Segment(Transform root, Color color, Vector2 a, Vector2 b, float thickness, float z)
        {
            Vector2 d = b - a;
            float angle = Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg;
            Vector2 mid = (a + b) / 2f;
            Part(root, PrimitiveType.Cube, color, Look.Glow, new Vector3(mid.x, mid.y, z), new Vector3(0f, 0f, angle),
                new Vector3(d.magnitude + thickness, thickness, thickness));
        }

        // A chunky arrow from tail to tip in the XY plane
        private static void Arrow(Transform root, Color color, Vector2 tail, Vector2 tip, float thickness)
        {
            Vector2 dir = (tip - tail).normalized;
            Segment(root, color, tail, tip - dir * thickness * 0.5f, thickness, 0f);
            foreach (float turn in new[] { 140f, -140f })
            {
                Vector2 arm = (Vector2)(Quaternion.Euler(0f, 0f, turn) * dir) * 0.18f;
                Segment(root, color, tip, tip + arm, thickness, 0f);
            }
        }

        private static void CatHead(Transform root, Vector3 at, Color fur)
        {
            Part(root, PrimitiveType.Sphere, fur, Look.Plain, at, Vector3.zero, Vector3.one * 0.3f);
            Part(root, PrimitiveType.Cube, fur, Look.Plain, at + new Vector3(-0.08f, 0.13f, 0f), new Vector3(0f, 0f, 45f), new Vector3(0.09f, 0.09f, 0.06f));
            Part(root, PrimitiveType.Cube, fur, Look.Plain, at + new Vector3(0.08f, 0.13f, 0f), new Vector3(0f, 0f, 45f), new Vector3(0.09f, 0.09f, 0.06f));
            foreach (float side in new[] { 1f, -1f })
            {
                Part(root, PrimitiveType.Sphere, Color.black, Look.Plain, at + new Vector3(-0.06f, 0.02f, 0.13f * side), Vector3.zero, Vector3.one * 0.05f);
                Part(root, PrimitiveType.Sphere, Color.black, Look.Plain, at + new Vector3(0.06f, 0.02f, 0.13f * side), Vector3.zero, Vector3.one * 0.05f);
            }
        }
    }
}
