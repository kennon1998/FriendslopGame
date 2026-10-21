using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.Common
{
    // The two ways runtime materials get made here. Shared plain colors are cached, so spawning
    // a hundred dirt clods makes one material, not a hundred. A renderer that needs its own copy
    // (a tint, a glow) asks for renderer.material, which Unity clones on first use.
    public static class MaterialFactory
    {
        private static readonly Dictionary<(Color, float), Material> standard = new();

        // A plain Standard-shader material in this color, shared by everyone who asks for it
        public static Material Standard(Color color, float glossiness = 0.5f)
        {
            if (standard.TryGetValue((color, glossiness), out var cached) && cached != null) return cached;
            var mat = new Material(Shader.Find("Standard")) { color = color };
            mat.SetFloat("_Glossiness", glossiness);
            standard[(color, glossiness)] = mat;
            return mat;
        }

        // A fresh copy of a Resources material template (it keeps its shader variants in builds),
        // or a plain Standard material if the template is missing
        public static Material FromTemplate(Material template) =>
            template != null ? new Material(template) : new Material(Shader.Find("Standard"));

        public static Material FromTemplate(string resourcePath) =>
            FromTemplate(Resources.Load<Material>(resourcePath));
    }
}
