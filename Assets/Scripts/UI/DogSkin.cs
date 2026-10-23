using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.UI
{
    // Ollie's coat: white with black spots and black ears, painted in code over the dog pack's
    // German Shepherd. The source texture only lends its fur grain (as light shading) and its
    // eyes, tongue and blackest bits (nose, pupils, paw pads), and one eye gets a black patch.
    // Spots are placed by 3D position on the body, so they don't break up at the texture seams.
    // Built once, shared by every Ollie.
    public static class DogSkin
    {
        const int Size = 1024;
        const float SpotCell = 0.11f;   // spot spacing, in dog heights
        static readonly Color White = new Color(0.97f, 0.96f, 0.94f);
        static readonly Color Black = new Color(0.07f, 0.07f, 0.08f);

        // The face island in the pack's texture (u, v from the bottom left): only here do the
        // fairly dark bits (eyes, mouth) survive, and the ears at its top go black
        static readonly Rect FaceIsland = new Rect(0.61f, 0f, 0.39f, 0.35f);
        static readonly Rect EarsInFace = new Rect(0.66f, 0.235f, 0.3f, 0.11f);
        // His eyes in that island: the right one gets a black patch around it (the eye itself stays)
        static readonly Vector2 PatchedEye = new Vector2(0.757f, 0.151f), OtherEye = new Vector2(0.851f, 0.151f);
        const float EyeRadius = 0.011f, PatchRadius = 0.034f;

        private static readonly Dictionary<Texture, Texture2D> skins = new();

        public static Texture2D TextureFor(SkinnedMeshRenderer skin, Texture original)
        {
            if (skin == null || original == null) return null;
            if (skins.TryGetValue(original, out var cached) && cached != null) return cached;

            var source = Player.CatSkins.ReadPixels(original, Size, Size);
            if (source == null) return null;
            var spot = SpotMask(skin);

            var pixels = new Color32[Size * Size];
            for (int y = 0; y < Size; y++)
            for (int x = 0; x < Size; x++)
            {
                int i = y * Size + x;
                Color src = source[i];
                float lum = src.r * 0.3f + src.g * 0.59f + src.b * 0.11f;
                var uv = new Vector2((x + 0.5f) / Size, (y + 0.5f) / Size);
                bool face = FaceIsland.Contains(uv);

                // Kept from the original: the eyes themselves, red / pink (tongue, mouth), and only the
                // blackest bits (nose, pupils, paw pads); anything in between turned his face grubby
                bool eye = (uv - PatchedEye).sqrMagnitude < EyeRadius * EyeRadius || (uv - OtherEye).sqrMagnitude < EyeRadius * EyeRadius;
                bool red = src.r > 0.5f && src.r > src.g * 2.4f && src.r > src.b * 2.2f; // tongue red, not tan fur
                if (eye || red) { pixels[i] = Keep(src, 1f); continue; }
                if (lum < 0.1f) { pixels[i] = Keep(Black, 1f, src.a); continue; } // black, not the original's dark brown

                // Fur grain from the original, as a light wobble in brightness
                float grain = Mathf.Clamp(0.86f + (lum - 0.45f) * 0.45f, 0.72f, 1.02f);
                bool black = (face && EarsInFace.Contains(uv)) || (face && (uv - PatchedEye).sqrMagnitude < PatchRadius * PatchRadius)
                    || (spot != null && spot[i]);
                Color c = (black ? Black : White) * grain;
                c.a = src.a; // the see-through fur tufts keep their shape
                pixels[i] = c;
            }

            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, true) { name = "Ollie_Dalmatian" };
            tex.SetPixels32(pixels);
            tex.Apply(true, true);
            skins[original] = tex;
            return tex;
        }

        private static Color Keep(Color src, float k) => new Color(src.r * k, src.g * k, src.b * k, src.a);
        private static Color Keep(Color c, float k, float alpha) => new Color(c.r * k, c.g * k, c.b * k, alpha);

        // Which texels are spots: each triangle is painted into the texture and every texel tests its
        // 3D spot against a scatter of round spots (one per grid cell, some cells left empty)
        private static bool[] SpotMask(SkinnedMeshRenderer skin)
        {
            var baked = new Mesh();
            skin.BakeMesh(baked, false);
            var verts = baked.vertices;
            var uvs = baked.uv;
            var tris = baked.triangles;
            Object.Destroy(baked);
            if (verts.Length == 0 || uvs.Length != verts.Length) return null;

            // In dog heights from the lowest point, whatever the mesh's own units
            var b = new Bounds(verts[0], Vector3.zero);
            foreach (var v in verts) b.Encapsulate(v);
            float height = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            for (int i = 0; i < verts.Length; i++) verts[i] = (verts[i] - b.min) / height;

            var mask = new bool[Size * Size];
            for (int t = 0; t + 2 < tris.Length; t += 3)
            {
                int i0 = tris[t], i1 = tris[t + 1], i2 = tris[t + 2];
                Vector2 u0 = uvs[i0] * Size, u1 = uvs[i1] * Size, u2 = uvs[i2] * Size;
                int minX = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(u0.x, Mathf.Min(u1.x, u2.x))) - 1, 0, Size - 1);
                int maxX = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(u0.x, Mathf.Max(u1.x, u2.x))) + 1, 0, Size - 1);
                int minY = Mathf.Clamp(Mathf.FloorToInt(Mathf.Min(u0.y, Mathf.Min(u1.y, u2.y))) - 1, 0, Size - 1);
                int maxY = Mathf.Clamp(Mathf.CeilToInt(Mathf.Max(u0.y, Mathf.Max(u1.y, u2.y))) + 1, 0, Size - 1);
                float area = (u1.x - u0.x) * (u2.y - u0.y) - (u2.x - u0.x) * (u1.y - u0.y);
                if (Mathf.Abs(area) < 1e-6f) continue;
                for (int y = minY; y <= maxY; y++)
                for (int x = minX; x <= maxX; x++)
                {
                    float qx = x + 0.5f, qy = y + 0.5f;
                    float w1 = ((qx - u0.x) * (u2.y - u0.y) - (u2.x - u0.x) * (qy - u0.y)) / area;
                    float w2 = ((u1.x - u0.x) * (qy - u0.y) - (qx - u0.x) * (u1.y - u0.y)) / area;
                    float w0 = 1f - w1 - w2;
                    if (w0 < -0.05f || w1 < -0.05f || w2 < -0.05f) continue;
                    if (IsSpot(verts[i0] * w0 + verts[i1] * w1 + verts[i2] * w2)) mask[y * Size + x] = true;
                }
            }
            return mask;
        }

        // Round spots of mixed sizes, one per grid cell (about a third of the cells are empty)
        private static bool IsSpot(Vector3 p)
        {
            Vector3 g = p / SpotCell;
            int cx = Mathf.FloorToInt(g.x), cy = Mathf.FloorToInt(g.y), cz = Mathf.FloorToInt(g.z);
            for (int dx = -1; dx <= 1; dx++)
            for (int dy = -1; dy <= 1; dy++)
            for (int dz = -1; dz <= 1; dz++)
            {
                int x = cx + dx, y = cy + dy, z = cz + dz;
                if (Hash(x, y, z, 0) < 0.33f) continue;
                var center = new Vector3(x + Hash(x, y, z, 1), y + Hash(x, y, z, 2), z + Hash(x, y, z, 3));
                float radius = 0.2f + 0.16f * Hash(x, y, z, 4);
                if ((g - center).sqrMagnitude < radius * radius) return true;
            }
            return false;
        }

        // A fixed random number in [0, 1) for a grid cell (the same every run, so Ollie never changes)
        private static float Hash(int x, int y, int z, int salt)
        {
            unchecked
            {
                uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663) ^ (uint)(z * 83492791) ^ (uint)(salt * 2654435761);
                h ^= h >> 13; h *= 0x5bd1e995; h ^= h >> 15;
                return (h & 0xFFFFFF) / 16777216f;
            }
        }
    }
}
