using UnityEngine;
using Friendslop.Common;
using UnityEngine.Rendering;

namespace Friendslop.Player
{
    // Builds a small shovel from primitives, shaped and colored by ShovelType.
    // Local space: handle runs toward -Z, blade at +Z, about 0.8 units long. No colliders.
    // Shared by the first-person view model and the shovel the cat carries in third person.
    public static class ShovelMeshBuilder
    {
        public static Transform Build(Transform parent, ShovelType type, bool castShadows)
        {
            var root = new GameObject("Shovel").transform;
            root.SetParent(parent, false);
            if (type == null) return root;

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
