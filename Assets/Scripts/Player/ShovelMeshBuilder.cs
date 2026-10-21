using UnityEngine;
using Friendslop.Common;
using UnityEngine.Rendering;

namespace Friendslop.Player
{
    // Builds the held shovel: the tool pack's model when it's set up (ToolModels), otherwise a small
    // shovel from primitives, shaped and colored by ShovelType. A hidden bat, golf club and sword ride
    // along for the Bat power-up and shop weapons (ShowHeld). Handle toward -Z, blade at +Z.
    // No colliders. Shared by the first-person view model and the shovel the cat carries.
    public static class ShovelMeshBuilder
    {
        public const string BladeTipName = "BladeTip"; // tinted by tool tier (UpgradeVisuals)
        private const string BatName = "BatModel";
        private const float BladeThickness = 2.5f; // the tool pack's blade is a thin plate; 2.5x reads better

        public static Transform Build(Transform parent, ShovelType type, bool castShadows)
        {
            var root = new GameObject("Shovel").transform;
            root.SetParent(parent, false);
            if (type == null) return root;

            AddBat(root, castShadows);
            var model = ToolModels.Shovel;
            if (model != null && model.blade != null)
            {
                ModelPart(root, "Handle", model.handle, ToolModels.Palette, castShadows, Vector3.zero);
                // Blade pivot sits on the handle axis, so Dig Radius can widen it (UpgradeVisuals)
                var bladePivot = new GameObject("Blade").transform;
                bladePivot.SetParent(root, false);
                bladePivot.localPosition = new Vector3(0f, 0f, model.bladeStart);
                bladePivot.localScale = new Vector3(1f, BladeThickness, 1f); // chunkier than the real thin plate
                ModelPart(bladePivot, BladeTipName, model.blade, ToolModels.TierMaterial(0), castShadows, Vector3.zero);
                return root;
            }

            Part(root, PrimitiveType.Cylinder, type.handleColor, castShadows,
                new Vector3(0f, 0f, -0.25f), new Vector3(90f, 0f, 0f), new Vector3(0.06f, 0.3f, 0.06f)).name = "Handle";

            // Blade parts share a pivot on the handle axis, so Dig Radius can widen them (UpgradeVisuals)
            var blade = new GameObject("Blade").transform;
            blade.SetParent(root, false);
            Vector3 bladePos = new Vector3(0f, 0f, 0.2f);
            switch (type.shape)
            {
                case ShovelModelGenerator.ShovelShape.RoundScoop:
                    Part(blade, PrimitiveType.Sphere, type.primaryColor, castShadows, bladePos, Vector3.zero, new Vector3(0.28f, 0.07f, 0.32f));
                    break;
                case ShovelModelGenerator.ShovelShape.PointyTrowel:
                    Part(blade, PrimitiveType.Cube, type.primaryColor, castShadows, bladePos, new Vector3(0f, 45f, 0f), new Vector3(0.18f, 0.03f, 0.18f));
                    break;
                case ShovelModelGenerator.ShovelShape.SnowPlow:
                    Part(blade, PrimitiveType.Cube, type.primaryColor, castShadows, bladePos, Vector3.zero, new Vector3(0.45f, 0.05f, 0.22f));
                    break;
                case ShovelModelGenerator.ShovelShape.Spork:
                    Part(blade, PrimitiveType.Sphere, type.primaryColor, castShadows, bladePos, Vector3.zero, new Vector3(0.22f, 0.06f, 0.26f));
                    for (int i = -1; i <= 1; i++)
                        Part(blade, PrimitiveType.Cube, type.primaryColor, castShadows, bladePos + new Vector3(i * 0.06f, 0f, 0.17f), Vector3.zero, new Vector3(0.025f, 0.025f, 0.12f));
                    break;
                default:
                    Part(blade, PrimitiveType.Cube, type.primaryColor, castShadows, bladePos, Vector3.zero, new Vector3(0.24f, 0.03f, 0.28f));
                    break;
            }
            return root;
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
