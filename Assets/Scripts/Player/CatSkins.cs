using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.Player
{
    // Recolors the cat's orange fur (and its darker stripes) to a player's color, leaving the white
    // patches, pink paws and nose, and the eyes alone. The orange is found by hue once per source
    // texture; each color is then one cheap pass, cached, so 8 cats cost 8 textures at most.
    // Purely local and cosmetic.
    public static class CatSkins
    {
        // The fur's main orange; brighter or darker fur keeps that ratio in the new color (stripes)
        const float BaseFurValue = 0.69f;

        private class Mask
        {
            public int width, height;
            public Color32[] source;
            public float[] weight;  // 0 = leave the pixel alone, 1 = fully fur
            public float[] shade;   // fur brightness relative to the main orange
        }

        private static readonly Dictionary<Texture, Mask> masks = new();
        private static readonly Dictionary<(Texture, Color), Texture2D> skins = new();

        // The original texture with its fur in `fur`, or null if it can't be read
        public static Texture2D Recolor(Texture original, Color fur)
        {
            if (original == null) return null;
            if (skins.TryGetValue((original, fur), out var cached) && cached != null) return cached;
            var mask = MaskFor(original);
            if (mask == null) return null;

            var pixels = new Color32[mask.source.Length];
            for (int i = 0; i < pixels.Length; i++)
            {
                var src = mask.source[i];
                float w = mask.weight[i];
                if (w <= 0f) { pixels[i] = src; continue; }
                float k = mask.shade[i];
                var target = new Color(Mathf.Clamp01(fur.r * k), Mathf.Clamp01(fur.g * k), Mathf.Clamp01(fur.b * k));
                pixels[i] = Color32.Lerp(src, target, w);
            }

            var tex = new Texture2D(mask.width, mask.height, TextureFormat.RGBA32, true) { name = $"{original.name}_{ColorUtility.ToHtmlStringRGB(fur)}" };
            tex.SetPixels32(pixels);
            tex.Apply(true, true); // mipmaps, then free the CPU copy
            tex.wrapMode = original.wrapMode;
            tex.filterMode = original.filterMode;
            skins[(original, fur)] = tex;
            return tex;
        }

        // Which pixels are fur: orange-to-brown hues that are clearly saturated. Edges blending into
        // white are less saturated, so they get a partial weight and stay soft.
        private static Mask MaskFor(Texture original)
        {
            if (masks.TryGetValue(original, out var mask)) return mask;
            var source = ReadPixels(original);
            if (source == null) { masks[original] = null; return null; }

            mask = new Mask { width = original.width, height = original.height, source = source };
            mask.weight = new float[source.Length];
            mask.shade = new float[source.Length];
            for (int i = 0; i < source.Length; i++)
            {
                Color.RGBToHSV(source[i], out float h, out float s, out float v);
                bool orangeHue = h > 0.03f && h < 0.14f; // ~11 to 50 degrees
                mask.weight[i] = orangeHue ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.35f, 0.6f, s)) : 0f;
                mask.shade[i] = v / BaseFurValue;
            }
            masks[original] = mask;
            return mask;
        }

        // Works whether or not the texture is marked readable: copy it through the GPU.
        // width/height default to the texture's own (a boss skin passes a smaller size)
        internal static Color32[] ReadPixels(Texture original, int width = 0, int height = 0)
        {
            if (width <= 0) width = original.width;
            if (height <= 0) height = original.height;
            var rt = RenderTexture.GetTemporary(width, height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var previous = RenderTexture.active;
            try
            {
                Graphics.Blit(original, rt);
                RenderTexture.active = rt;
                var copy = new Texture2D(width, height, TextureFormat.RGBA32, false);
                copy.ReadPixels(new Rect(0, 0, width, height), 0, 0);
                copy.Apply();
                var pixels = copy.GetPixels32();
                Object.Destroy(copy);
                return pixels;
            }
            catch (System.Exception e)
            {
                Debug.LogWarning($"[Friendslop] Couldn't read cat texture {original.name}: {e.Message}");
                return null;
            }
            finally
            {
                RenderTexture.active = previous;
                RenderTexture.ReleaseTemporary(rt);
            }
        }
    }
}
