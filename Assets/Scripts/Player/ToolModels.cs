using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.Player
{
    // Turns the tool pack's models into meshes in ShovelMeshBuilder's space (handle toward -Z,
    // working end at +Z, flat side up), whatever axes they were exported with. The shovel is split
    // into a handle and a blade so the blade can be tinted by tool tier and widened by Dig Radius.
    // Also owns the Minecraft-style tool tiers. Purely cosmetic and local.
    public static class ToolModels
    {
        public const string AssetName = "ToolAssets";

        private static ToolAssets assets;
        private static bool loaded;

        public static ToolAssets Assets
        {
            get
            {
                if (!loaded)
                {
                    loaded = true;
                    assets = Resources.Load<ToolAssets>(AssetName);
                }
                return assets;
            }
        }

        public class Baked
        {
            public Mesh handle;  // everything behind the blade (the whole model when not split)
            public Mesh blade;   // pivot at bladeStart on the handle axis; null when not split
            public float bladeStart;
        }

        private static Baked shovel, bat;
        private static Material palette;

        // Bigger than the procedural shovel: back of the handle still at -0.55 (where it's held), tip at +0.75
        public static Baked Shovel
        {
            get
            {
                if (shovel == null && Assets != null && Assets.HasShovel) shovel = Bake(Assets.shovel, 1.3f, 0.75f, split: true);
                return shovel;
            }
        }

        public static Baked Bat
        {
            get
            {
                if (bat == null && Assets != null && Assets.HasBat) bat = Bake(Assets.bat, 1.2f, 0.65f, split: false);
                return bat;
            }
        }

        private static Baked golfClub, sword;

        // Shop weapons, held like the bat: club head / blade tip forward
        public static Baked GolfClub
        {
            get
            {
                if (golfClub == null && Assets != null && Assets.golfClub != null && Assets.palette != null)
                    golfClub = Bake(Assets.golfClub, 1.35f, 0.8f, split: false);
                return golfClub;
            }
        }

        public static Baked Sword
        {
            get
            {
                // The guard makes the handle end the wide one, so the thin end (the blade) goes forward
                if (sword == null && Assets != null && Assets.sword != null && Assets.palette != null)
                    sword = Bake(Assets.sword, 1.25f, 0.7f, split: false, thinEndIsFront: true);
                return sword;
            }
        }

        // The pack's models with Built-in Standard (its own materials are made for URP)
        public static Material Palette
        {
            get
            {
                if (palette == null)
                {
                    palette = new Material(Shader.Find("Standard")) { name = "ToolPalette", color = Color.white };
                    palette.mainTexture = Assets != null ? Assets.palette : null;
                    palette.SetFloat("_Glossiness", 0.25f);
                }
                return palette;
            }
        }

        // ===================== Display props (shop pictures, the counter) =====================

        private static readonly Dictionary<GameObject, Baked> props = new();

        // A pack tool standing upright, working end (the wider end) on top, `height` tall and
        // centered on the origin; null if the pack isn't set up
        public static GameObject UprightTool(GameObject source, float height, bool thinEndIsFront = false)
        {
            if (source == null || Assets == null || Assets.palette == null) return null;
            if (!props.TryGetValue(source, out var baked)) props[source] = baked = Bake(source, 1f, 0.5f, split: false, thinEndIsFront);
            if (baked == null) return null;

            var root = new GameObject(source.name);
            var model = new GameObject("Mesh");
            model.transform.SetParent(root.transform, false);
            model.transform.localRotation = Quaternion.Euler(-90f, 0f, 0f); // +Z (working end) -> up
            model.transform.localScale = Vector3.one * height;
            model.AddComponent<MeshFilter>().sharedMesh = baked.handle;
            model.AddComponent<MeshRenderer>().sharedMaterial = Palette;
            return root;
        }

        // The tool-pack shovel standing blade-down with its blade `bladeWidth` times as wide in
        // `bladeMaterial`; null if the pack isn't set up
        public static GameObject UprightShovel(float height, float bladeWidth, Material bladeMaterial)
        {
            var model = Shovel;
            if (model == null || model.blade == null) return null;
            const float back = -0.55f, front = 0.75f; // the baked shovel's extent (see Shovel)
            float k = height / (front - back);

            var root = new GameObject("Shovel");
            var holder = new GameObject("Model").transform;
            holder.SetParent(root.transform, false);
            holder.localRotation = Quaternion.Euler(90f, 0f, 0f); // +Z (blade) -> down
            holder.localScale = Vector3.one * k;
            holder.localPosition = new Vector3(0f, (front + back) / 2f * k, 0f); // centered

            var handle = new GameObject("Handle");
            handle.transform.SetParent(holder, false);
            handle.AddComponent<MeshFilter>().sharedMesh = model.handle;
            handle.AddComponent<MeshRenderer>().sharedMaterial = Palette;

            var blade = new GameObject("Blade");
            blade.transform.SetParent(holder, false);
            blade.transform.localPosition = new Vector3(0f, 0f, model.bladeStart);
            blade.transform.localScale = new Vector3(bladeWidth, 2.5f, 1f);
            blade.AddComponent<MeshFilter>().sharedMesh = model.blade;
            blade.AddComponent<MeshRenderer>().sharedMaterial = bladeMaterial;
            return root;
        }

        // A copy of a pack prefab as authored (for things that already stand upright, like the
        // sack), recolored for Built-in, `height` tall and centered; null if missing
        public static GameObject Prop(GameObject source, float height)
        {
            if (source == null || Assets == null || Assets.palette == null) return null;
            var copy = Object.Instantiate(source);
            foreach (var c in copy.GetComponentsInChildren<Collider>(true)) Object.DestroyImmediate(c);
            foreach (var rb in copy.GetComponentsInChildren<Rigidbody>(true)) Object.DestroyImmediate(rb);
            var renderers = copy.GetComponentsInChildren<Renderer>();
            if (renderers.Length == 0) { Object.Destroy(copy); return null; }

            var bounds = renderers[0].bounds;
            foreach (var r in renderers)
            {
                var mats = new Material[r.sharedMaterials.Length];
                for (int i = 0; i < mats.Length; i++) mats[i] = Palette;
                r.sharedMaterials = mats;
                bounds.Encapsulate(r.bounds);
            }

            var root = new GameObject(source.name);
            float k = height / Mathf.Max(0.0001f, bounds.size.y);
            copy.transform.SetParent(root.transform, true);
            copy.transform.localScale *= k;
            copy.transform.localPosition = (copy.transform.localPosition - bounds.center) * k;
            return root;
        }

        // ===================== Tiers =====================

        public struct Tier
        {
            public string name;
            public Color color;
            public float metallic, gloss;
        }

        public static readonly Tier[] Tiers =
        {
            new Tier { name = "Wood", color = new Color(0.55f, 0.37f, 0.2f), metallic = 0f, gloss = 0.2f },
            new Tier { name = "Stone", color = new Color(0.52f, 0.52f, 0.52f), metallic = 0f, gloss = 0.15f },
            new Tier { name = "Iron", color = new Color(0.86f, 0.86f, 0.88f), metallic = 0.8f, gloss = 0.6f },
            new Tier { name = "Gold", color = new Color(1f, 0.8f, 0.22f), metallic = 1f, gloss = 0.75f },
            new Tier { name = "Diamond", color = new Color(0.35f, 0.95f, 0.9f), metallic = 0.3f, gloss = 0.9f },
            new Tier { name = "Netherite", color = new Color(0.27f, 0.22f, 0.26f), metallic = 0.9f, gloss = 0.55f },
        };

        // Mining stacks bought (Dig Speed + Dig Radius, 0 to 8) -> tier index
        public static int TierFor(int miningStacks) => miningStacks switch
        {
            <= 0 => 0,
            1 => 1,
            2 or 3 => 2,
            4 or 5 => 3,
            6 or 7 => 4,
            _ => 5,
        };

        private static readonly Dictionary<int, Material> tierMaterials = new();

        public static Material TierMaterial(int tier)
        {
            tier = Mathf.Clamp(tier, 0, Tiers.Length - 1);
            if (tierMaterials.TryGetValue(tier, out var mat) && mat != null) return mat;
            var t = Tiers[tier];
            mat = new Material(Shader.Find("Standard")) { name = $"Tool_{t.name}", color = t.color };
            mat.SetFloat("_Metallic", t.metallic);
            mat.SetFloat("_Glossiness", t.gloss);
            tierMaterials[tier] = mat;
            return mat;
        }

        // ===================== Baking =====================

        private static Baked Bake(GameObject source, float length, float frontZ, bool split, bool thinEndIsFront = false)
        {
            // Every visible mesh in the model, in the model root's space
            var verts = new List<Vector3>();
            var normals = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            var toRoot = source.transform.worldToLocalMatrix;
            foreach (var mf in source.GetComponentsInChildren<MeshFilter>(true))
            {
                if (!ActiveInModel(mf.transform, source.transform) || mf.sharedMesh == null) continue;
                var mesh = mf.sharedMesh;
                if (!mesh.isReadable)
                {
                    Debug.LogWarning($"[Friendslop] Tool mesh {mesh.name} isn't readable; turn on Read/Write in its import settings");
                    continue;
                }
                var m = toRoot * mf.transform.localToWorldMatrix;
                int offset = verts.Count;
                var mv = mesh.vertices;
                var mn = mesh.normals;
                var mu = mesh.uv;
                for (int i = 0; i < mv.Length; i++)
                {
                    verts.Add(m.MultiplyPoint3x4(mv[i]));
                    normals.Add(mn.Length == mv.Length ? m.MultiplyVector(mn[i]).normalized : Vector3.up);
                    uvs.Add(mu.Length == mv.Length ? mu[i] : Vector2.zero);
                }
                foreach (int t in mesh.triangles) tris.Add(t + offset);
            }
            if (verts.Count == 0) return null;

            // Long axis = handle; the end with the wider cross-section is the working end
            var bounds = new Bounds(verts[0], Vector3.zero);
            foreach (var v in verts) bounds.Encapsulate(v);
            int a = bounds.size.x >= bounds.size.y && bounds.size.x >= bounds.size.z ? 0 : bounds.size.y >= bounds.size.z ? 1 : 2;
            int b = (a + 1) % 3, c = (a + 2) % 3;
            float lo = bounds.min[a], hi = bounds.max[a], span = Mathf.Max(0.0001f, hi - lo);

            var front = SliceBounds(verts, a, hi - span * 0.3f, hi);
            var back = SliceBounds(verts, a, lo, lo + span * 0.3f);
            bool frontIsHigh = (front.size[b] + front.size[c] >= back.size[b] + back.size[c]) != thinEndIsFront; // a sword points its thin end
            float s = frontIsHigh ? 1f : -1f;
            var work = frontIsHigh ? front : back;
            var grip = frontIsHigh ? back : front;

            // Across the working end: thinnest axis becomes up (flat blade), widest becomes sideways
            int t2 = work.size[b] <= work.size[c] ? b : c;
            int w = t2 == b ? c : b;
            // Keep the mapping a proper rotation (no mirror), or the faces would turn inside out
            float sx = Parity(w, t2, a) * s;

            float k = length / span;
            Vector3 axisCenter = grip.center; // center the cross-section on the handle
            float zFront = frontIsHigh ? hi : lo;

            Vector3 Map(Vector3 v) => new Vector3(
                sx * (v[w] - axisCenter[w]) * k,
                (v[t2] - axisCenter[t2]) * k,
                s * (v[a] - zFront) * k + frontZ);
            Vector3 MapDir(Vector3 n) => new Vector3(sx * n[w], n[t2], s * n[a]).normalized;

            var mapped = new Vector3[verts.Count];
            var mappedNormals = new Vector3[verts.Count];
            for (int i = 0; i < verts.Count; i++)
            {
                mapped[i] = Map(verts[i]);
                mappedNormals[i] = MapDir(normals[i]);
            }
            var uvArray = uvs.ToArray();

            var result = new Baked();
            if (!split)
            {
                result.handle = MakeMesh(source.name, mapped, mappedNormals, uvArray, tris, 0f);
                return result;
            }

            result.bladeStart = BladeStart(mapped, frontZ - length, frontZ);
            var handleTris = new List<int>();
            var bladeTris = new List<int>();
            for (int i = 0; i < tris.Count; i += 3)
            {
                float z = (mapped[tris[i]].z + mapped[tris[i + 1]].z + mapped[tris[i + 2]].z) / 3f;
                var list = z >= result.bladeStart ? bladeTris : handleTris;
                list.Add(tris[i]); list.Add(tris[i + 1]); list.Add(tris[i + 2]);
            }
            result.handle = MakeMesh(source.name + "_Handle", mapped, mappedNormals, uvArray, handleTris, 0f);
            result.blade = MakeMesh(source.name + "_Blade", mapped, mappedNormals, uvArray, bladeTris, result.bladeStart);
            return result;
        }

        // Where the blade begins: walking back from the tip, the first slice that's handle-thin
        private static float BladeStart(Vector3[] v, float zBack, float zFront)
        {
            const int bins = 24;
            var width = new float[bins];
            var used = new bool[bins];
            float binSize = (zFront - zBack) / bins;
            foreach (var p in v)
            {
                int i = Mathf.Clamp(Mathf.FloorToInt((p.z - zBack) / binSize), 0, bins - 1);
                width[i] = Mathf.Max(width[i], Mathf.Abs(p.x));
                used[i] = true;
            }
            float handle = float.MaxValue;
            for (int i = 0; i < bins; i++) if (used[i]) handle = Mathf.Min(handle, width[i]);

            int start = bins - 1;
            for (int i = bins - 1; i >= 0; i--)
            {
                if (!used[i]) continue;
                if (width[i] < handle * 1.6f) break;
                start = i;
            }
            return zBack + start * binSize;
        }

        private static Bounds SliceBounds(List<Vector3> verts, int axis, float from, float to)
        {
            bool first = true;
            var bounds = new Bounds();
            foreach (var v in verts)
            {
                if (v[axis] < from || v[axis] > to) continue;
                if (first) { bounds = new Bounds(v, Vector3.zero); first = false; }
                else bounds.Encapsulate(v);
            }
            return bounds;
        }

        // +1 if (x, y, z) <- (i, j, l) is an even permutation of the axes, -1 if odd
        private static float Parity(int i, int j, int l)
        {
            int inversions = (i > j ? 1 : 0) + (i > l ? 1 : 0) + (j > l ? 1 : 0);
            return inversions % 2 == 0 ? 1f : -1f;
        }

        // Variant prefabs pick one model out of several by hiding the rest
        private static bool ActiveInModel(Transform t, Transform root)
        {
            for (; t != null; t = t.parent)
            {
                if (!t.gameObject.activeSelf) return false;
                if (t == root) break;
            }
            return true;
        }

        private static Mesh MakeMesh(string name, Vector3[] verts, Vector3[] normals, Vector2[] uvs, List<int> tris, float zShift)
        {
            var shifted = verts;
            if (zShift != 0f)
            {
                shifted = new Vector3[verts.Length];
                for (int i = 0; i < verts.Length; i++) shifted[i] = verts[i] - new Vector3(0f, 0f, zShift);
            }
            var mesh = new Mesh { name = name };
            if (shifted.Length > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.vertices = shifted;
            mesh.normals = normals;
            mesh.uv = uvs;
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
