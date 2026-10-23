using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.Player
{
    // A dark cartoon outline around a model: one extra material slot drawing the mesh again in the
    // Friendslop/CartoonOutline shader (back faces, pushed out). Hiding the renderer (first person)
    // hides its outline too. One material per color and width, shared.
    public static class CartoonOutline
    {
        public static readonly Color Ink = new Color(0.09f, 0.06f, 0.05f);

        private static Shader shader;
        private static bool looked;
        private static readonly Dictionary<(Color, float), Material> materials = new();

        public static void Add(Renderer r, float width, Color color)
        {
            if (r == null) return;
            if (!looked)
            {
                looked = true;
                shader = Resources.Load<Shader>("Shaders/CartoonOutline");
                if (shader == null) Debug.LogWarning("[Friendslop] Resources/Shaders/CartoonOutline is missing; no outlines");
            }
            if (shader == null) return;
            if (!materials.TryGetValue((color, width), out var mat) || mat == null)
            {
                mat = new Material(shader) { name = "CartoonOutline", enableInstancing = true };
                mat.SetColor("_Color", color);
                mat.SetFloat("_Width", width);
                materials[(color, width)] = mat;
            }
            var mats = r.sharedMaterials;
            foreach (var m in mats) if (m == mat) return;
            var more = new Material[mats.Length + 1];
            mats.CopyTo(more, 0);
            more[mats.Length] = mat;
            r.sharedMaterials = more;
        }

        public static void Add(Renderer r, float width) => Add(r, width, Ink);
    }
}
