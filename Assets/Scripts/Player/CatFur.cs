using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.Player
{
    // Our cat's fur, painted in code from the model's shape instead of the source asset's texture:
    // every texel is colored by where it sits on the 3D cat (white muzzle, chest, socks and tail tip,
    // pink inner ears, a darker saddle and ear tips, rings down the tail). The eyes, nose and mouth
    // are separate shapes (CatFace). One pattern per model, then one cheap pass per fur color.
    public static class CatFur
    {
        const int Size = 512;
        public static readonly Color DefaultFur = new Color(0.9f, 0.52f, 0.16f); // the "Tabby" orange

        enum Part : byte { Fur, Dark, White, Pink }

        private class Pattern
        {
            public Part[] part;
            public float[] shade; // brightness wobble so the fur isn't flat
        }

        private static readonly Dictionary<Mesh, Pattern> patterns = new();
        private static readonly Dictionary<(Mesh, Color), Texture2D> textures = new();

        // fur: the player's color (white = the default orange)
        public static Texture2D TextureFor(CatAnatomy a, Color fur)
        {
            if (a == null || a.uv == null || a.uv.Length != a.vertices.Length) return null;
            if (fur == Color.white) fur = DefaultFur;
            if (textures.TryGetValue((a.sourceMesh, fur), out var cached) && cached != null) return cached;
            if (!patterns.TryGetValue(a.sourceMesh, out var pattern)) patterns[a.sourceMesh] = pattern = Paint(a);

            var dark = Color.Lerp(fur, Color.black, 0.45f);
            var white = new Color(0.97f, 0.95f, 0.92f);
            var pink = new Color(1f, 0.62f, 0.7f);
            var pixels = new Color32[Size * Size];
            for (int i = 0; i < pixels.Length; i++)
            {
                Color c = pattern.part[i] switch { Part.Dark => dark, Part.White => white, Part.Pink => pink, _ => fur };
                pixels[i] = c * pattern.shade[i];
            }
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { name = $"CatFur_{ColorUtility.ToHtmlStringRGB(fur)}" };
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            textures[(a.sourceMesh, fur)] = tex;
            return tex;
        }

        // Rasterizes every triangle into the texture and classifies each texel by its 3D spot
        private static Pattern Paint(CatAnatomy a)
        {
            var p = new Pattern { part = new Part[Size * Size], shade = new float[Size * Size] };
            for (int i = 0; i < p.shade.Length; i++) p.shade[i] = 1f;

            var tris = a.triangles;
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                Vector2 u0 = a.uv[i0] * Size, u1 = a.uv[i1] * Size, u2 = a.uv[i2] * Size;
                int minX = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(u0.x, Mathf.Min(u1.x, u2.x))) - 1, 0, Size - 1);
                int maxX = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(u0.x, Mathf.Max(u1.x, u2.x))) + 1, 0, Size - 1);
                int minY = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(u0.y, Mathf.Min(u1.y, u2.y))) - 1, 0, Size - 1);
                int maxY = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(u0.y, Mathf.Max(u1.y, u2.y))) + 1, 0, Size - 1);
                float area = (u1.x - u0.x) * (u2.y - u0.y) - (u2.x - u0.x) * (u1.y - u0.y);
                if (Mathf.Abs(area) < 1e-6f) continue;

                for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    var q = new Vector2(x + 0.5f, y + 0.5f);
                    float w1 = ((q.x - u0.x) * (u2.y - u0.y) - (u2.x - u0.x) * (q.y - u0.y)) / area;
                    float w2 = ((u1.x - u0.x) * (q.y - u0.y) - (q.x - u0.x) * (u1.y - u0.y)) / area;
                    float w0 = 1f - w1 - w2;
                    const float edge = -0.08f; // a little past each edge, so seams don't show the background
                    if (w0 < edge || w1 < edge || w2 < edge) continue;
                    Vector3 pos = a.vertices[i0] * w0 + a.vertices[i1] * w1 + a.vertices[i2] * w2;
                    Vector3 n = (a.normals[i0] * w0 + a.normals[i1] * w1 + a.normals[i2] * w2).normalized;
                    int k = y * Size + x;
                    p.part[k] = Classify(a, pos, n);
                    p.shade[k] = Shade(pos);
                }
            }
            return p;
        }

        private static Part Classify(CatAnatomy a, Vector3 pos, Vector3 n)
        {
            // Pink inside the ears (the side facing forward)
            foreach (var ear in a.ears)
            {
                Vector3 e = a.Local(ear);
                if ((pos - e).sqrMagnitude < 0.11f * 0.11f && pos.y > a.headTop.y - 0.02f)
                    return n.z > 0.25f ? Part.Pink : (pos.y > e.y + 0.05f ? Part.Dark : Part.Fur); // dark ear tips
            }

            // White socks on all four paws
            foreach (var paw in a.paws)
                if ((pos - a.Local(paw)).sqrMagnitude < 0.12f * 0.12f || pos.y < -0.93f) return Part.White;

            // White tail tip, dark rings down the tail
            if ((pos - a.tailEnd).sqrMagnitude < 0.12f * 0.12f) return Part.White;
            if (pos.z < a.hipTop.z - 0.05f && pos.y > a.hipTop.y - 0.05f)
                return Mathf.Repeat((pos - a.hipTop).magnitude * 9f, 1f) < 0.35f ? Part.Dark : Part.Fur;

            // Head: a white muzzle (two puffy cheek pads either side of the mouth, and the chin under
            // it), a small white star on the forehead. The rest of the face keeps the fur color.
            Vector3 fromHead = pos - a.headCenter;
            if (fromHead.magnitude < a.headRadius * 1.25f)
            {
                bool front = fromHead.z > a.headRadius * 0.35f;
                float r = a.headRadius, padY = a.NoseHeight - r * 0.2f;
                for (int side = -1; side <= 1; side += 2)
                {
                    float dx = (pos.x - (a.headCenter.x + side * r * 0.26f)) / (r * 0.4f), dy = (pos.y - padY) / (r * 0.32f);
                    if (front && dx * dx + dy * dy < 1f) return Part.White;
                }
                if (front && pos.y < padY && Mathf.Abs(pos.x - a.headCenter.x) < r * 0.4f) return Part.White;
                if (front && Mathf.Abs(pos.x - a.headCenter.x) < 0.03f && pos.y > a.headCenter.y + a.headRadius * 0.45f) return Part.White;
                return Part.Fur;
            }

            // White chest and belly underneath
            if (n.y < -0.45f) return Part.White;
            if (pos.z > a.shoulderTop.z - 0.02f && n.z > 0.35f && pos.y < a.shoulderTop.y - 0.12f && pos.y > a.shoulderTop.y - 0.42f) return Part.White; // upper chest only: the legs keep their color

            // A darker saddle along the top of the back, between the shoulders and hips
            if (n.y > 0.55f && pos.z < a.shoulderTop.z && pos.z > a.hipTop.z) return Part.Dark;
            return Part.Fur;
        }

        // A soft, fixed wobble in brightness, like brushed felt
        private static float Shade(Vector3 pos)
        {
            float noise = Mathf.PerlinNoise(pos.x * 9f + 31f, pos.y * 9f + pos.z * 7f);
            return 0.9f + noise * 0.16f;
        }
    }
}
