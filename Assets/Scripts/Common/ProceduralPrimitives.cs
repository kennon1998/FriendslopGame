using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Friendslop.Common
{
    // Small shared builders for procedural visuals (upgrades, map hazards, the shop): materials
    // from the Resources templates (so builds keep the shader variants), primitives, soft particle
    // systems, and a metal coil mesh. Local and cosmetic.
    public static class ProceduralPrimitives
    {
        public enum Look { Plain, Metal, Glow, Glass }

        private static readonly Dictionary<(Color, Look), Material> materials = new();
        private static Material particleMaterial;
        private static Texture2D softDot;

        public static Material Mat(Color color, Look look = Look.Plain)
        {
            if (materials.TryGetValue((color, look), out var cached) && cached != null) return cached;

            Material mat;
            switch (look)
            {
                case Look.Glow:
                {
                    var t = Resources.Load<Material>("Materials/GlowTemplate");
                    mat = t != null ? new Material(t) : new Material(Shader.Find("Standard"));
                    mat.SetColor("_EmissionColor", color * 1.2f);
                    break;
                }
                case Look.Glass:
                {
                    var t = Resources.Load<Material>("Materials/PickupGlass");
                    mat = t != null ? new Material(t) : new Material(Shader.Find("Standard"));
                    mat.SetColor("_EmissionColor", new Color(color.r, color.g, color.b) * 0.5f);
                    break;
                }
                default:
                    mat = new Material(Shader.Find("Standard"));
                    break;
            }
            mat.color = color;
            mat.SetFloat("_Metallic", look == Look.Metal ? 0.85f : 0f);
            mat.SetFloat("_Glossiness", look == Look.Metal ? 0.8f : look == Look.Glass ? 0.95f : 0.35f);
            materials[(color, look)] = mat;
            return mat;
        }

        // A primitive with no collider, parented and posed in one go
        public static GameObject Part(Transform parent, PrimitiveType primitive, Color color, Look look,
            Vector3 pos, Vector3 euler, Vector3 scale, bool shadows = false)
        {
            var go = GameObject.CreatePrimitive(primitive);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localRotation = Quaternion.Euler(euler);
            go.transform.localScale = scale;
            var r = go.GetComponent<Renderer>();
            r.sharedMaterial = Mat(color, look);
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
            return go;
        }

        // ---------- Particles ----------

        private static Texture2D SoftDot
        {
            get
            {
                if (softDot != null) return softDot;
                const int size = 32;
                softDot = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int y = 0; y < size; y++)
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size / 2f, size / 2f)) / (size / 2f);
                    float a = Mathf.Clamp01(1f - d);
                    softDot.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
                softDot.Apply();
                return softDot;
            }
        }

        // Sprites/Default is always in builds and draws particle vertex colors with alpha
        public static Material ParticleMaterial
        {
            get
            {
                if (particleMaterial == null)
                    particleMaterial = new Material(Shader.Find("Sprites/Default")) { mainTexture = SoftDot };
                return particleMaterial;
            }
        }

        public struct ParticleSettings
        {
            public Color colorA, colorB;
            public float rate, lifetime, speed, size, radius, gravity;
            public bool worldSpace;
        }

        public static ParticleSystem Particles(Transform parent, Vector3 localPos, ParticleSettings p)
        {
            var go = new GameObject("Particles");
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.loop = true;
            main.startLifetime = new ParticleSystem.MinMaxCurve(p.lifetime * 0.6f, p.lifetime);
            main.startSpeed = new ParticleSystem.MinMaxCurve(p.speed * 0.5f, p.speed);
            main.startSize = new ParticleSystem.MinMaxCurve(p.size * 0.6f, p.size);
            main.startColor = new ParticleSystem.MinMaxGradient(p.colorA, p.colorB);
            main.gravityModifier = p.gravity;
            main.simulationSpace = p.worldSpace ? ParticleSystemSimulationSpace.World : ParticleSystemSimulationSpace.Local;
            main.maxParticles = 200;

            var emission = ps.emission;
            emission.rateOverTime = p.rate;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = Mathf.Max(0.01f, p.radius);

            // Fade out over life
            var fade = ps.colorOverLifetime;
            fade.enabled = true;
            var g = new Gradient();
            g.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                      new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 0.6f), new GradientAlphaKey(0f, 1f) });
            fade.color = g;

            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = ParticleMaterial;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;

            ps.Play();
            return ps;
        }

        // One-off burst (purchase confetti, splats). Destroys itself.
        public static void Burst(Vector3 position, Color colorA, Color colorB, int count, float speed, float size, float gravity = 1f)
        {
            var go = new GameObject("Burst");
            go.transform.position = position;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.6f, 1.1f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speed * 0.4f, speed);
            main.startSize = new ParticleSystem.MinMaxCurve(size * 0.5f, size);
            main.startColor = new ParticleSystem.MinMaxGradient(colorA, colorB);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = ParticleMaterial;
            r.shadowCastingMode = ShadowCastingMode.Off;
            ps.Play();
            Object.Destroy(go, 2f);
        }

        // ---------- Coil spring mesh ----------

        // A tube wound into a helix, bottom at y = 0, `height` tall
        public static Mesh Coil(int coils, float height, float radius, float wire, int segmentsPerCoil = 14, int sides = 6)
        {
            int rings = coils * segmentsPerCoil + 1;
            var verts = new Vector3[rings * sides];
            var normals = new Vector3[rings * sides];
            var tris = new int[(rings - 1) * sides * 6];

            for (int i = 0; i < rings; i++)
            {
                float t = i / (float)(rings - 1);
                float a = t * coils * Mathf.PI * 2f;
                var center = new Vector3(Mathf.Cos(a) * radius, t * height, Mathf.Sin(a) * radius);
                // Frame around the wire: outward from the axis, and up
                var outward = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                for (int k = 0; k < sides; k++)
                {
                    float b = k / (float)sides * Mathf.PI * 2f;
                    var n = outward * Mathf.Cos(b) + Vector3.up * Mathf.Sin(b);
                    verts[i * sides + k] = center + n * wire;
                    normals[i * sides + k] = n;
                }
            }

            int ti = 0;
            for (int i = 0; i < rings - 1; i++)
            for (int k = 0; k < sides; k++)
            {
                int a0 = i * sides + k, a1 = i * sides + (k + 1) % sides;
                int b0 = a0 + sides, b1 = a1 + sides;
                // Wound so Cross(edge1, edge2) points away from the wire (Unity's front face)
                tris[ti++] = a0; tris[ti++] = a1; tris[ti++] = b0;
                tris[ti++] = a1; tris[ti++] = b1; tris[ti++] = b0;
            }

            var mesh = new Mesh { name = "Coil", vertices = verts, normals = normals, triangles = tris };
            mesh.RecalculateBounds();
            return mesh;
        }

        public static GameObject CoilObject(Transform parent, Vector3 localPos, int coils, float height, float radius, float wire, Color color)
        {
            var go = new GameObject("Coil", typeof(MeshFilter), typeof(MeshRenderer));
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPos;
            go.GetComponent<MeshFilter>().sharedMesh = Coil(coils, height, radius, wire);
            var r = go.GetComponent<MeshRenderer>();
            r.sharedMaterial = Mat(color, Look.Metal);
            r.shadowCastingMode = ShadowCastingMode.On;
            return go;
        }
    }
}
