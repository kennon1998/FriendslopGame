using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.Player
{
    // Repaints a downloaded boss model in its BossType's natural colors (the Hugo pack is a green
    // zombie cyborg; we want a black-furred gorilla). Fur pixels (a hue range) become the fur
    // color, keeping their shading; eye pixels become the eye color; everything else (brown hands
    // and face, teeth, eye whites) stays. Whole materials can be painted plain fur (cyborg parts,
    // pants). One recolored texture per source, cached. Purely local and cosmetic.
    public static class BossSkins
    {
        const int MaxSize = 1024;
        private static readonly Dictionary<(Texture, BossType), Texture2D> skins = new();

        public static void Apply(Renderer[] renderers, BossType boss)
        {
            foreach (var r in renderers)
            {
                var mats = r.materials; // instanced copies, so the pack's assets are untouched
                foreach (var m in mats)
                {
                    if (IsPlainFur(m, boss))
                    {
                        if (m.HasProperty("_MainTex")) m.mainTexture = null;
                        if (m.HasProperty("_Color")) m.color = boss.furColor * 1.15f;
                        if (m.HasProperty("_EmissionColor")) m.SetColor("_EmissionColor", Color.black);
                        m.DisableKeyword("_EMISSION");
                    }
                    else if (m.HasProperty("_MainTex") && m.mainTexture != null)
                    {
                        var skin = Recolor(m.mainTexture, boss);
                        if (skin != null) m.mainTexture = skin;
                    }
                    if (m.HasProperty("_Glossiness")) m.SetFloat("_Glossiness", 0.1f); // fur, not plastic
                    if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0f);
                }
                r.materials = mats;
            }
        }

        private static bool IsPlainFur(Material m, BossType boss)
        {
            if (boss.plainFurMaterials == null) return false;
            string n = m.name.ToLowerInvariant();
            foreach (var part in boss.plainFurMaterials)
                if (!string.IsNullOrEmpty(part) && n.Contains(part.ToLowerInvariant())) return true;
            return false;
        }

        private static Texture2D Recolor(Texture original, BossType boss)
        {
            if (skins.TryGetValue((original, boss), out var cached) && cached != null) return cached;
            // Read at up to 1024 square: the Hugo texture is 4096, which would hitch for seconds
            int texW = Mathf.Min(original.width, MaxSize), texH = Mathf.Min(original.height, MaxSize);
            var source = CatSkins.ReadPixels(original, texW, texH);
            if (source == null) return null;

            // Average brightness of the fur, so its shading carries over around the new color
            double sum = 0; int count = 0;
            foreach (var c in source)
            {
                Color.RGBToHSV(c, out float h, out float s, out float v);
                if (InHue(h, boss.recolorFurHue) && s > 0.25f) { sum += v; count++; }
            }
            float baseValue = count > 0 ? Mathf.Max(0.05f, (float)(sum / count)) : 0.5f;

            var pixels = new Color32[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                var src = source[i];
                Color.RGBToHSV(src, out float h, out float s, out float v);
                Color target;
                float weight;
                if (InHue(h, boss.recolorFurHue))
                {
                    target = boss.furColor * (v / baseValue);
                    weight = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.35f, s)); // soft edges into the face
                }
                else if (InHue(h, boss.recolorEyeHue) && s > 0.5f && v > 0.35f)
                {
                    target = boss.eyeColor * (v / 0.75f);
                    weight = 1f;
                }
                else { pixels[i] = src; continue; }
                target.a = src.a / 255f;
                pixels[i] = Color32.Lerp(src, target, weight);
            }

            var tex = new Texture2D(texW, texH, TextureFormat.RGBA32, true) { name = original.name + "_natural" };
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            tex.wrapMode = original.wrapMode;
            tex.filterMode = original.filterMode;
            skins[(original, boss)] = tex;
            return tex;
        }

        private static bool InHue(float h, Vector2 range) => h >= range.x && h <= range.y;
    }
}
