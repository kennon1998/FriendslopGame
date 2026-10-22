using UnityEngine;
using Friendslop.Game;
using static Friendslop.Common.ProceduralPrimitives;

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

                case UpgradeType.MoveSpeed: // a winged running shoe in side view, toe forward (+X), speed streaks behind
                {
                    var blue = new Color(0.2f, 0.5f, 1f);
                    var navy = new Color(0.1f, 0.22f, 0.55f);
                    // Chunky white sole with a gold trim, rounded toe, body and a raised heel collar
                    Part(root, PrimitiveType.Cube, Color.white, Look.Plain, new Vector3(0f, -0.085f, 0f), Vector3.zero, new Vector3(0.3f, 0.04f, 0.12f));
                    Part(root, PrimitiveType.Cube, Gold, Look.Glow, new Vector3(0f, -0.064f, -0.0605f), Vector3.zero, new Vector3(0.29f, 0.008f, 0.004f));
                    Part(root, PrimitiveType.Sphere, blue, Look.Plain, new Vector3(0.085f, -0.035f, 0f), Vector3.zero, new Vector3(0.14f, 0.1f, 0.115f));
                    Part(root, PrimitiveType.Cube, blue, Look.Plain, new Vector3(-0.03f, -0.025f, 0f), Vector3.zero, new Vector3(0.2f, 0.1f, 0.112f));
                    Part(root, PrimitiveType.Cube, navy, Look.Plain, new Vector3(-0.1f, 0.045f, 0f), new Vector3(0f, 0f, -8f), new Vector3(0.07f, 0.07f, 0.105f));
                    // White swoosh along the side, and laces across the top
                    Part(root, PrimitiveType.Cube, Color.white, Look.Glow, new Vector3(0f, -0.015f, -0.058f), new Vector3(0f, 0f, 14f), new Vector3(0.16f, 0.022f, 0.004f));
                    for (int i = 0; i < 3; i++)
                        Part(root, PrimitiveType.Cube, Color.white, Look.Plain, new Vector3(-0.03f + i * 0.04f, 0.03f - i * 0.012f, 0f), new Vector3(0f, 0f, -12f), new Vector3(0.012f, 0.008f, 0.1f));
                    // Three feathers fanned out of the heel
                    for (int i = 0; i < 3; i++)
                    {
                        float angle = 35f + i * 22f;
                        var dir = Quaternion.Euler(0f, 0f, angle) * Vector3.up;
                        Part(root, PrimitiveType.Sphere, Color.Lerp(Color.white, new Color(0.8f, 0.9f, 1f), i * 0.4f), Look.Plain,
                            new Vector3(-0.11f, 0.06f, -0.062f) + dir * (0.06f + i * 0.008f), new Vector3(0f, 0f, angle), new Vector3(0.035f, 0.13f - i * 0.015f, 0.012f));
                    }
                    // Speed streaks trailing off the heel
                    var streak = new Color(0.45f, 0.85f, 1f);
                    Part(root, PrimitiveType.Cube, streak, Look.Glow, new Vector3(-0.25f, 0.0f, 0f), Vector3.zero, new Vector3(0.12f, 0.012f, 0.012f));
                    Part(root, PrimitiveType.Cube, streak, Look.Glow, new Vector3(-0.27f, -0.04f, 0f), Vector3.zero, new Vector3(0.16f, 0.012f, 0.012f));
                    Part(root, PrimitiveType.Cube, streak, Look.Glow, new Vector3(-0.24f, -0.08f, 0f), Vector3.zero, new Vector3(0.1f, 0.012f, 0.012f));
                    break;
                }

                case UpgradeType.FeatherFall: // a curved white feather
                    Part(root, PrimitiveType.Sphere, Color.white, Look.Plain, new Vector3(0f, 0.05f, 0f), new Vector3(0f, 0f, 12f), new Vector3(0.09f, 0.2f, 0.02f));
                    Part(root, PrimitiveType.Sphere, new Color(0.92f, 0.95f, 1f), Look.Plain, new Vector3(0.02f, -0.08f, 0f), new Vector3(0f, 0f, -10f), new Vector3(0.07f, 0.14f, 0.02f));
                    Part(root, PrimitiveType.Cylinder, new Color(0.85f, 0.75f, 0.55f), Look.Plain, new Vector3(0.005f, -0.02f, 0f), new Vector3(0f, 0f, 4f), new Vector3(0.008f, 0.17f, 0.008f));
                    break;

                case UpgradeType.DigSpeed: // the tool pack's pickaxe (or a gold shovel) with a lightning bolt
                    if (!Attach(root, ToolModels.UprightTool(ToolModels.Assets?.pickaxe, 0.36f), new Vector3(-0.03f, 0f, 0f), new Vector3(0f, 0f, 20f)))
                        Shovel(root, Gold, 1f);
                    Bolt(root, new Color(1f, 0.55f, 0.1f), new Vector3(0.11f, 0.02f, -0.04f), 0.7f);
                    break;

                case UpgradeType.DigRadius: // the tool pack's shovel with an extra-wide gold blade
                    if (!Attach(root, ToolModels.UprightShovel(0.38f, 2.2f, ToolModels.TierMaterial(3)), Vector3.zero, new Vector3(0f, 0f, 12f)))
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

                case UpgradeType.Earthquake: // the tool pack's hammer smashing a cracked rock
                    Part(root, PrimitiveType.Cube, new Color(0.5f, 0.38f, 0.28f), Look.Plain, new Vector3(-0.045f, -0.12f, 0f), new Vector3(0f, 0f, 8f), new Vector3(0.11f, 0.08f, 0.16f));
                    Part(root, PrimitiveType.Cube, new Color(0.45f, 0.34f, 0.25f), Look.Plain, new Vector3(0.06f, -0.125f, 0f), new Vector3(0f, 0f, -10f), new Vector3(0.1f, 0.07f, 0.15f));
                    if (Attach(root, ToolModels.UprightTool(ToolModels.Assets?.hammer, 0.3f), new Vector3(0.02f, 0.04f, 0f), new Vector3(0f, 0f, -30f)))
                        Bolt(root, new Color(1f, 0.55f, 0.15f), new Vector3(-0.1f, 0.06f, -0.04f), 0.6f);
                    else
                        Bolt(root, new Color(1f, 0.55f, 0.15f), new Vector3(0f, 0.06f, 0f), 1f);
                    break;

                case UpgradeType.BlindToss: // a big cartoon eye (facing -Z, toward the camera) getting splatted with dirt
                {
                    // Eyeball, green iris, pupil and a shine
                    Part(root, PrimitiveType.Sphere, Color.white, Look.Plain, Vector3.zero, Vector3.zero, new Vector3(0.27f, 0.22f, 0.12f));
                    Part(root, PrimitiveType.Sphere, new Color(0.25f, 0.7f, 0.3f), Look.Plain, new Vector3(-0.01f, -0.005f, -0.056f), Vector3.zero, new Vector3(0.115f, 0.115f, 0.02f));
                    Part(root, PrimitiveType.Sphere, Color.black, Look.Plain, new Vector3(-0.01f, -0.005f, -0.064f), Vector3.zero, new Vector3(0.055f, 0.06f, 0.02f));
                    Part(root, PrimitiveType.Sphere, Color.white, Look.Glow, new Vector3(-0.03f, 0.022f, -0.072f), Vector3.zero, new Vector3(0.022f, 0.022f, 0.01f));
                    // A heavy orange eyelid drooping over the top, with three lashes
                    var fur = new Color(0.95f, 0.6f, 0.25f);
                    Part(root, PrimitiveType.Sphere, fur, Look.Plain, new Vector3(0f, 0.075f, 0.004f), new Vector3(0f, 0f, -6f), new Vector3(0.29f, 0.11f, 0.135f));
                    for (int i = -1; i <= 1; i++)
                        Part(root, PrimitiveType.Cube, Color.black, Look.Plain, new Vector3(i * 0.06f, 0.125f, -0.03f), new Vector3(0f, 0f, i * -20f), new Vector3(0.008f, 0.04f, 0.008f));
                    // Dirt splat across the lower half, a drip, and a clod still flying in
                    Part(root, PrimitiveType.Sphere, Dirt, Look.Plain, new Vector3(0.05f, -0.04f, -0.066f), new Vector3(0f, 0f, 20f), new Vector3(0.11f, 0.075f, 0.02f));
                    Part(root, PrimitiveType.Sphere, Dirt * 0.85f, Look.Plain, new Vector3(-0.03f, -0.065f, -0.06f), Vector3.zero, new Vector3(0.06f, 0.045f, 0.02f));
                    Part(root, PrimitiveType.Sphere, Dirt * 0.9f, Look.Plain, new Vector3(0.07f, -0.1f, -0.055f), Vector3.zero, new Vector3(0.025f, 0.05f, 0.02f));
                    Part(root, PrimitiveType.Sphere, Dirt, Look.Plain, new Vector3(0.17f, 0.1f, -0.09f), Vector3.zero, Vector3.one * 0.065f);
                    Part(root, PrimitiveType.Sphere, Dirt * 1.1f, Look.Plain, new Vector3(0.22f, 0.15f, -0.1f), Vector3.zero, Vector3.one * 0.03f);
                    break;
                }

                case UpgradeType.GolfClub: // the tool pack's golf club over a golf ball on a tee
                    Part(root, PrimitiveType.Sphere, Color.white, Look.Plain, new Vector3(0.09f, -0.14f, -0.02f), Vector3.zero, Vector3.one * 0.06f);
                    Part(root, PrimitiveType.Cylinder, new Color(0.95f, 0.85f, 0.4f), Look.Plain, new Vector3(0.09f, -0.18f, -0.02f), Vector3.zero, new Vector3(0.015f, 0.02f, 0.015f));
                    if (!Attach(root, ToolModels.UprightTool(ToolModels.Assets?.golfClub, 0.4f), new Vector3(-0.02f, 0.02f, 0f), new Vector3(0f, 0f, 160f)))
                    {
                        Part(root, PrimitiveType.Cylinder, Steel, Look.Metal, new Vector3(-0.02f, 0.02f, 0f), new Vector3(0f, 0f, -20f), new Vector3(0.015f, 0.17f, 0.015f));
                        Part(root, PrimitiveType.Cube, Steel, Look.Metal, new Vector3(0.04f, -0.14f, 0f), new Vector3(0f, 0f, -20f), new Vector3(0.08f, 0.035f, 0.03f));
                    }
                    break;

                case UpgradeType.Sword: // the tool pack's katana with a ring of stun stars
                    if (!Attach(root, ToolModels.UprightTool(ToolModels.Assets?.sword, 0.4f, thinEndIsFront: true), Vector3.zero, new Vector3(0f, 0f, -25f)))
                    {
                        Part(root, PrimitiveType.Cube, Steel, Look.Metal, new Vector3(0f, 0.05f, 0f), new Vector3(0f, 0f, -25f), new Vector3(0.03f, 0.26f, 0.008f));
                        Part(root, PrimitiveType.Cube, new Color(0.6f, 0.1f, 0.1f), Look.Plain, new Vector3(0.05f, -0.1f, 0f), new Vector3(0f, 0f, -25f), new Vector3(0.025f, 0.08f, 0.025f));
                    }
                    for (int i = 0; i < 3; i++)
                        Part(root, PrimitiveType.Cube, new Color(1f, 0.9f, 0.25f), Look.Glow, new Vector3(-0.1f + i * 0.1f, 0.17f + (i == 1 ? 0.03f : 0f), -0.03f), new Vector3(0f, 0f, 45f), Vector3.one * 0.035f);
                    break;

                case UpgradeType.ExtraLife: // a glowing red heart (two tilted cubes and a point) with a gold plus
                {
                    var heart = new Color(0.95f, 0.2f, 0.3f);
                    Part(root, PrimitiveType.Cube, heart, Look.Glow, new Vector3(-0.045f, 0.03f, 0f), new Vector3(0f, 0f, 45f), new Vector3(0.12f, 0.17f, 0.08f));
                    Part(root, PrimitiveType.Cube, heart, Look.Glow, new Vector3(0.045f, 0.03f, 0f), new Vector3(0f, 0f, -45f), new Vector3(0.12f, 0.17f, 0.08f));
                    Part(root, PrimitiveType.Cube, Gold, Look.Glow, new Vector3(0f, 0.04f, -0.05f), Vector3.zero, new Vector3(0.09f, 0.025f, 0.01f));
                    Part(root, PrimitiveType.Cube, Gold, Look.Glow, new Vector3(0f, 0.04f, -0.05f), Vector3.zero, new Vector3(0.025f, 0.09f, 0.01f));
                    break;
                }

                case UpgradeType.IcePatch: // glassy ice cube with a frosty core
                    Part(root, PrimitiveType.Cube, new Color(0.7f, 0.93f, 1f, 0.55f), Look.Glass, Vector3.zero, new Vector3(15f, 20f, 10f), Vector3.one * 0.2f);
                    Part(root, PrimitiveType.Cube, Color.white, Look.Glow, Vector3.zero, new Vector3(15f, 20f, 10f), Vector3.one * 0.09f);
                    break;
            }
            return root.gameObject;
        }

        // Parents a tool-pack model (if there is one) into the picture; false = use the fallback
        private static bool Attach(Transform root, GameObject model, Vector3 pos, Vector3 euler)
        {
            if (model == null) return false;
            model.transform.SetParent(root, false);
            model.transform.localPosition = pos;
            model.transform.localRotation = Quaternion.Euler(euler);
            return true;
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
    }
}
