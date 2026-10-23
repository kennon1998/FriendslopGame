using UnityEngine;
using Friendslop.Common;
using UnityEngine.Rendering;

namespace Friendslop.Player
{
    // Builds the held shovel: our own cartoon shovel from primitives. A wooden handle with a D grip
    // and a wrap in the shovel type's color, a dark socket, and a chunky blade shaped by ShovelType.
    // The blade parts are named BladeTip so the tool tier recolors them (Wood ... Netherite). A
    // hidden bat, golf club and sword ride along for the Bat power-up and shop weapons (ShowHeld).
    // Handle toward -Z, blade at +Z, about 1.5 long (the size the cat's mouth and the first-person
    // view are set up for). No colliders. Shared by the view model and the shovel the cat carries.
    public static class ShovelMeshBuilder
    {
        public const string BladeTipName = "BladeTip"; // tinted by tool tier (UpgradeVisuals)
        private const string BatName = "BatModel";
        private const float BladeStart = 0.44f;  // where the blade's pivot sits on the handle axis
        static readonly Color Socket = new Color(0.22f, 0.22f, 0.25f);

        public static Transform Build(Transform parent, ShovelType type, bool castShadows)
        {
            var root = new GameObject("Shovel").transform;
            root.SetParent(parent, false);
            if (type == null) return root;

            AddBat(root, castShadows);

            // Handle: a wooden shaft, a wrap in the shovel's color near the back, and a D grip
            var wood = type.handleColor;
            Part(root, PrimitiveType.Cylinder, wood, castShadows,
                new Vector3(0f, 0f, -0.09f), new Vector3(90f, 0f, 0f), new Vector3(0.065f, 0.51f, 0.065f)).name = "Handle";
            Part(root, PrimitiveType.Cylinder, type.primaryColor, castShadows,
                new Vector3(0f, 0f, -0.44f), new Vector3(90f, 0f, 0f), new Vector3(0.078f, 0.07f, 0.078f)).name = "Wrap";
            for (int side = -1; side <= 1; side += 2) // the D: two posts out to a crossbar
                Part(root, PrimitiveType.Cylinder, wood, castShadows,
                    new Vector3(side * 0.045f, 0f, -0.64f), new Vector3(90f, side * -22f, 0f), new Vector3(0.04f, 0.06f, 0.04f));
            Part(root, PrimitiveType.Cylinder, type.primaryColor, castShadows,
                new Vector3(0f, 0f, -0.695f), new Vector3(0f, 0f, 90f), new Vector3(0.05f, 0.075f, 0.05f)).name = "Grip";

            // A dark metal socket where the handle meets the blade, with a rivet
            Part(root, PrimitiveType.Cylinder, Socket, castShadows,
                new Vector3(0f, 0f, 0.4f), new Vector3(90f, 0f, 0f), new Vector3(0.085f, 0.06f, 0.085f));
            Part(root, PrimitiveType.Sphere, Socket * 1.6f, castShadows,
                new Vector3(0f, 0.045f, 0.4f), Vector3.zero, Vector3.one * 0.025f);

            // Blade parts share a pivot on the handle axis, so Dig Radius can widen them (UpgradeVisuals)
            var blade = new GameObject("Blade").transform;
            blade.SetParent(root, false);
            blade.localPosition = new Vector3(0f, 0f, BladeStart);
            var metal = ToolModels.TierMaterial(0);
            switch (type.shape)
            {
                case ShovelModelGenerator.ShovelShape.RoundScoop: // a deep rounded scoop
                    Metal(blade, metal, castShadows, PrimitiveType.Sphere, new Vector3(0f, 0f, 0.2f), Vector3.zero, new Vector3(0.34f, 0.08f, 0.42f));
                    Metal(blade, metal, castShadows, PrimitiveType.Cube, new Vector3(0f, 0.025f, 0.03f), Vector3.zero, new Vector3(0.2f, 0.04f, 0.08f));
                    break;
                case ShovelModelGenerator.ShovelShape.PointyTrowel: // a diamond with a ridge down the middle
                    Metal(blade, metal, castShadows, PrimitiveType.Cube, new Vector3(0f, 0f, 0.2f), new Vector3(0f, 45f, 0f), new Vector3(0.26f, 0.035f, 0.26f));
                    Metal(blade, metal, castShadows, PrimitiveType.Cube, new Vector3(0f, 0.025f, 0.2f), Vector3.zero, new Vector3(0.035f, 0.03f, 0.34f));
                    break;
                case ShovelModelGenerator.ShovelShape.SnowPlow: // wide and flat with a curled-up front lip
                    Metal(blade, metal, castShadows, PrimitiveType.Cube, new Vector3(0f, 0f, 0.15f), Vector3.zero, new Vector3(0.52f, 0.04f, 0.28f));
                    Metal(blade, metal, castShadows, PrimitiveType.Cube, new Vector3(0f, 0.04f, 0.3f), new Vector3(-35f, 0f, 0f), new Vector3(0.52f, 0.035f, 0.1f));
                    break;
                case ShovelModelGenerator.ShovelShape.Spork: // a round bowl with three prongs
                    Metal(blade, metal, castShadows, PrimitiveType.Sphere, new Vector3(0f, 0f, 0.14f), Vector3.zero, new Vector3(0.28f, 0.06f, 0.3f));
                    for (int i = -1; i <= 1; i++)
                        Metal(blade, metal, castShadows, PrimitiveType.Cube, new Vector3(i * 0.075f, 0f, 0.33f), Vector3.zero, new Vector3(0.04f, 0.04f, 0.16f));
                    break;
                default: // Flat Spade: a square blade with step plates on top and a rounded edge
                    Metal(blade, metal, castShadows, PrimitiveType.Cube, new Vector3(0f, 0f, 0.18f), Vector3.zero, new Vector3(0.32f, 0.04f, 0.34f));
                    Metal(blade, metal, castShadows, PrimitiveType.Cylinder, new Vector3(0f, 0f, 0.35f), new Vector3(0f, 0f, 90f), new Vector3(0.045f, 0.16f, 0.045f));
                    for (int side = -1; side <= 1; side += 2)
                        Metal(blade, metal, castShadows, PrimitiveType.Cube, new Vector3(side * 0.1f, 0.03f, 0.03f), Vector3.zero, new Vector3(0.1f, 0.03f, 0.05f));
                    break;
            }
            return root;
        }

        // One blade piece, named so the tool tier recolors it
        private static void Metal(Transform blade, Material material, bool castShadows, PrimitiveType primitive, Vector3 pos, Vector3 euler, Vector3 scale)
        {
            var go = Part(blade, primitive, Color.white, castShadows, pos, euler, scale);
            go.name = BladeTipName;
            go.GetComponent<Renderer>().sharedMaterial = material;
        }

        // What the cat holds instead of the shovel: the Bat power-up, or a shop weapon mid-swing
        public enum Held { Shovel, Bat, GolfClub, Sword }

        private static string ModelName(Held held) => held switch
        {
            Held.Bat => BatName,
            Held.GolfClub => "GolfClubModel",
            Held.Sword => "SwordModel",
            _ => null,
        };

        // Swap the shovel for one of the hidden models built alongside it (or back). If that model
        // is missing (pack not set up), the shovel stays: it glows in for the bat.
        public static void ShowHeld(Transform shovelRoot, Held held)
        {
            string name = ModelName(held);
            var model = name != null ? shovelRoot.Find(name) : null;
            if (name != null && model == null) held = Held.Shovel;
            foreach (Transform child in shovelRoot)
            {
                bool isModel = child.name == BatName || child.name == "GolfClubModel" || child.name == "SwordModel";
                child.gameObject.SetActive(held == Held.Shovel ? !isModel : child == model);
            }
        }

        private static void AddBat(Transform root, bool castShadows)
        {
            AddHidden(root, BatName, ToolModels.Bat, castShadows);
            AddHidden(root, ModelName(Held.GolfClub), ToolModels.GolfClub, castShadows);
            AddHidden(root, ModelName(Held.Sword), ToolModels.Sword, castShadows);
        }

        private static void AddHidden(Transform root, string name, ToolModels.Baked model, bool castShadows)
        {
            if (model == null) return;
            ModelPart(root, name, model.handle, ToolModels.Palette, castShadows, Vector3.zero).SetActive(false);
        }

        private static GameObject ModelPart(Transform parent, string name, Mesh mesh, Material material, bool castShadows, Vector3 pos)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        private static GameObject Part(Transform parent, PrimitiveType primitive, Color color, bool castShadows,
            Vector3 pos, Vector3 euler, Vector3 scale)
        {
            var go = GameObject.CreatePrimitive(primitive);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;

            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = MaterialFactory.Standard(color);
            r.shadowCastingMode = castShadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }
    }
}
