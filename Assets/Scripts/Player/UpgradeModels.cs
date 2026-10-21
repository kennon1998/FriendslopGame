using UnityEngine;
using Friendslop.Game;
using static Friendslop.Player.UpgradeFx;

namespace Friendslop.Player
{
    // A little 3D model for each shop upgrade, built from primitives (no art assets needed).
    // About 0.3 units tall, centered on the origin. Used on the shop counter and above cats.
    public static class UpgradeModels
    {
        static readonly Color Gold = new Color(1f, 0.78f, 0.2f);
        static readonly Color Steel = new Color(0.78f, 0.8f, 0.86f);
        static readonly Color Wood = new Color(0.55f, 0.34f, 0.17f);
        static readonly Color Dirt = new Color(0.42f, 0.27f, 0.13f);

        public static GameObject Build(UpgradeType type)
        {
            var root = new GameObject($"Model_{type}").transform;
            switch (type)
            {
                case UpgradeType.JumpHeight: // springy coil with a red pad
                    CoilObject(root, new Vector3(0f, -0.15f, 0f), 5, 0.24f, 0.07f, 0.014f, Steel);
                    Part(root, PrimitiveType.Cylinder, new Color(0.95f, 0.25f, 0.25f), Look.Plain, new Vector3(0f, 0.11f, 0f), Vector3.zero, new Vector3(0.18f, 0.02f, 0.18f));
                    Part(root, PrimitiveType.Cylinder, Steel, Look.Metal, new Vector3(0f, -0.155f, 0f), Vector3.zero, new Vector3(0.17f, 0.01f, 0.17f));
                    break;

                case UpgradeType.MoveSpeed: // winged sneaker
                {
                    var blue = new Color(0.25f, 0.55f, 1f);
                    Part(root, PrimitiveType.Cube, blue, Look.Plain, new Vector3(0f, 0f, -0.02f), Vector3.zero, new Vector3(0.12f, 0.1f, 0.22f));
                    Part(root, PrimitiveType.Sphere, blue, Look.Plain, new Vector3(0f, -0.01f, 0.1f), Vector3.zero, new Vector3(0.12f, 0.09f, 0.12f));
                    Part(root, PrimitiveType.Cube, Color.white, Look.Plain, new Vector3(0f, -0.06f, 0.01f), Vector3.zero, new Vector3(0.13f, 0.03f, 0.27f));
                    Part(root, PrimitiveType.Cube, Color.white, Look.Glow, new Vector3(0.075f, 0.05f, -0.06f), new Vector3(0f, -25f, 30f), new Vector3(0.01f, 0.09f, 0.14f));
                    Part(root, PrimitiveType.Cube, Color.white, Look.Glow, new Vector3(-0.075f, 0.05f, -0.06f), new Vector3(0f, 25f, -30f), new Vector3(0.01f, 0.09f, 0.14f));
                    break;
                }

                case UpgradeType.FeatherFall: // a curved white feather
                    Part(root, PrimitiveType.Sphere, Color.white, Look.Plain, new Vector3(0f, 0.05f, 0f), new Vector3(0f, 0f, 12f), new Vector3(0.09f, 0.2f, 0.02f));
                    Part(root, PrimitiveType.Sphere, new Color(0.92f, 0.95f, 1f), Look.Plain, new Vector3(0.02f, -0.08f, 0f), new Vector3(0f, 0f, -10f), new Vector3(0.07f, 0.14f, 0.02f));
                    Part(root, PrimitiveType.Cylinder, new Color(0.85f, 0.75f, 0.55f), Look.Plain, new Vector3(0.005f, -0.02f, 0f), new Vector3(0f, 0f, 4f), new Vector3(0.008f, 0.17f, 0.008f));
                    break;

                case UpgradeType.DigSpeed: // shovel with lightning bolt
                    Shovel(root, Gold, 1f);
                    Bolt(root, new Color(1f, 0.55f, 0.1f), new Vector3(0.1f, 0.02f, 0f), 0.7f);
                    break;

                case UpgradeType.DigRadius: // shovel with an extra-wide glowing blade
                    Shovel(root, Gold, 2.1f);
                    break;

                case UpgradeType.DecayResist: // stone block guarded by a blue shield
                    Part(root, PrimitiveType.Cube, new Color(0.55f, 0.55f, 0.58f), Look.Plain, new Vector3(0f, -0.04f, 0f), Vector3.zero, Vector3.one * 0.18f);
                    Part(root, PrimitiveType.Cube, new Color(0.3f, 0.6f, 1f), Look.Glow, new Vector3(0f, 0.04f, -0.1f), new Vector3(0f, 0f, 45f), new Vector3(0.13f, 0.13f, 0.02f));
                    Part(root, PrimitiveType.Cube, Color.white, Look.Glow, new Vector3(0f, 0.04f, -0.112f), new Vector3(0f, 0f, 45f), new Vector3(0.05f, 0.05f, 0.01f));
                    break;

                case UpgradeType.CoinMagnet: // red horseshoe magnet with silver tips, pulling a coin
                {
                    var red = new Color(0.9f, 0.15f, 0.15f);
                    Part(root, PrimitiveType.Cube, red, Look.Plain, new Vector3(0f, 0.09f, 0f), Vector3.zero, new Vector3(0.2f, 0.06f, 0.06f));
                    Part(root, PrimitiveType.Cube, red, Look.Plain, new Vector3(-0.07f, 0.0f, 0f), Vector3.zero, new Vector3(0.06f, 0.14f, 0.06f));
                    Part(root, PrimitiveType.Cube, red, Look.Plain, new Vector3(0.07f, 0.0f, 0f), Vector3.zero, new Vector3(0.06f, 0.14f, 0.06f));
                    Part(root, PrimitiveType.Cube, Steel, Look.Metal, new Vector3(-0.07f, -0.09f, 0f), Vector3.zero, new Vector3(0.061f, 0.05f, 0.061f));
                    Part(root, PrimitiveType.Cube, Steel, Look.Metal, new Vector3(0.07f, -0.09f, 0f), Vector3.zero, new Vector3(0.061f, 0.05f, 0.061f));
                    Part(root, PrimitiveType.Cylinder, Gold, Look.Glow, new Vector3(0f, -0.2f, 0f), new Vector3(90f, 0f, 0f), new Vector3(0.09f, 0.008f, 0.09f));
                    break;
                }

                case UpgradeType.GhostStep: // a friendly little ghost
                {
                    var ghost = new Color(0.92f, 0.95f, 1f, 0.75f);
                    Part(root, PrimitiveType.Sphere, ghost, Look.Glass, new Vector3(0f, 0.06f, 0f), Vector3.zero, new Vector3(0.18f, 0.18f, 0.16f));
                    Part(root, PrimitiveType.Cylinder, ghost, Look.Glass, new Vector3(0f, -0.04f, 0f), Vector3.zero, new Vector3(0.18f, 0.08f, 0.16f));
                    for (int i = -1; i <= 1; i++)
                        Part(root, PrimitiveType.Sphere, ghost, Look.Glass, new Vector3(i * 0.06f, -0.12f, 0f), Vector3.zero, Vector3.one * 0.06f);
                    Part(root, PrimitiveType.Sphere, Color.black, Look.Plain, new Vector3(-0.035f, 0.08f, -0.075f), Vector3.zero, new Vector3(0.03f, 0.045f, 0.02f));
                    Part(root, PrimitiveType.Sphere, Color.black, Look.Plain, new Vector3(0.035f, 0.08f, -0.075f), Vector3.zero, new Vector3(0.03f, 0.045f, 0.02f));
                    break;
                }

                case UpgradeType.Earthquake: // cracked rock with an orange bolt
                    Part(root, PrimitiveType.Cube, new Color(0.5f, 0.38f, 0.28f), Look.Plain, new Vector3(-0.045f, -0.08f, 0f), new Vector3(0f, 0f, 8f), new Vector3(0.11f, 0.1f, 0.16f));
                    Part(root, PrimitiveType.Cube, new Color(0.45f, 0.34f, 0.25f), Look.Plain, new Vector3(0.06f, -0.09f, 0f), new Vector3(0f, 0f, -10f), new Vector3(0.1f, 0.08f, 0.15f));
                    Bolt(root, new Color(1f, 0.55f, 0.15f), new Vector3(0f, 0.06f, 0f), 1f);
                    break;

                case UpgradeType.BlindToss: // lumpy clod of dirt
                    Part(root, PrimitiveType.Sphere, Dirt, Look.Plain, Vector3.zero, Vector3.zero, Vector3.one * 0.22f);
                    Part(root, PrimitiveType.Sphere, Dirt * 0.85f, Look.Plain, new Vector3(0.08f, 0.06f, -0.03f), Vector3.zero, Vector3.one * 0.11f);
                    Part(root, PrimitiveType.Sphere, Dirt * 0.85f, Look.Plain, new Vector3(-0.07f, -0.05f, -0.05f), Vector3.zero, Vector3.one * 0.1f);
                    Part(root, PrimitiveType.Sphere, Dirt * 1.1f, Look.Plain, new Vector3(-0.02f, 0.09f, 0.05f), Vector3.zero, Vector3.one * 0.08f);
                    break;

                case UpgradeType.IcePatch: // glassy ice cube with a frosty core
                    Part(root, PrimitiveType.Cube, new Color(0.7f, 0.93f, 1f, 0.55f), Look.Glass, Vector3.zero, new Vector3(15f, 20f, 10f), Vector3.one * 0.2f);
                    Part(root, PrimitiveType.Cube, Color.white, Look.Glow, Vector3.zero, new Vector3(15f, 20f, 10f), Vector3.one * 0.09f);
                    break;
            }
            return root.gameObject;
        }

        // Upright shovel; bladeWidth widens the blade
        private static void Shovel(Transform root, Color blade, float bladeWidth)
        {
            Part(root, PrimitiveType.Cylinder, Wood, Look.Plain, new Vector3(0f, 0.06f, 0f), Vector3.zero, new Vector3(0.025f, 0.11f, 0.025f));
            Part(root, PrimitiveType.Cube, Wood, Look.Plain, new Vector3(0f, 0.175f, 0f), Vector3.zero, new Vector3(0.07f, 0.02f, 0.02f));
            Part(root, PrimitiveType.Cube, blade, bladeWidth > 1.5f ? Look.Glow : Look.Metal, new Vector3(0f, -0.1f, 0f), Vector3.zero, new Vector3(0.1f * bladeWidth, 0.12f, 0.015f));
        }

        // Zig-zag lightning bolt
        private static void Bolt(Transform root, Color color, Vector3 at, float size)
        {
            Part(root, PrimitiveType.Cube, color, Look.Glow, at + new Vector3(-0.02f, 0.06f, 0f) * size, new Vector3(0f, 0f, -25f), new Vector3(0.035f, 0.1f, 0.03f) * size);
            Part(root, PrimitiveType.Cube, color, Look.Glow, at + new Vector3(0.005f, 0f, 0f) * size, new Vector3(0f, 0f, 60f), new Vector3(0.035f, 0.07f, 0.03f) * size);
            Part(root, PrimitiveType.Cube, color, Look.Glow, at + new Vector3(0.03f, -0.06f, 0f) * size, new Vector3(0f, 0f, -25f), new Vector3(0.035f, 0.1f, 0.03f) * size);
        }

        public static Color CategoryColor(UpgradeCategory category) => category switch
        {
            UpgradeCategory.Mining => new Color(0.95f, 0.7f, 0.2f),
            UpgradeCategory.Movement => new Color(0.35f, 0.6f, 1f),
            UpgradeCategory.Utility => new Color(0.4f, 0.82f, 0.45f),
            UpgradeCategory.Sabotage => new Color(0.92f, 0.32f, 0.3f),
            _ => Color.gray,
        };
    }
}
