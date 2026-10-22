using UnityEngine;
using Friendslop.Common;
using Unity.Netcode;
using System.Collections.Generic;

namespace Friendslop.Game
{
    // Local scenery, identical on every peer: kill plane, walls, roof, floor lights, lava
    public partial class ArenaManager
    {
        // ===================== Box and kill plane =====================

        private void PlaceDeathZone()
        {
            float size = Mathf.Max(ArenaWidth, ArenaDepth) * blockSize + 40f;

            if (deathZone == null)
            {
                var zone = new GameObject("DeathZone") { tag = "DeathZone" };
                var collider = zone.AddComponent<BoxCollider>();
                collider.isTrigger = true;
                deathZone = zone.transform;
            }

            // Scenes from before multiple floors put it at y=-10, which is now the bottom floor
            deathZone.position = new Vector3(0f, KillPlaneY, 0f);
            deathZone.localScale = new Vector3(size, 1f, size);
        }

        private Color wallTint = Color.white; // the map's hue over the wall picture

        private void BuildWalls()
        {
            if (wallRoot != null) return;
            wallRoot = new GameObject("ArenaWalls").transform;

            var template = Resources.Load<Material>("Materials/WallTemplate");
            var material = template != null ? new Material(template) : new Material(Shader.Find("Standard")) { color = new Color(0.82f, 0.82f, 0.85f) };
            var texture = string.IsNullOrEmpty(wallTextureResource) ? null : Resources.Load<Texture2D>(wallTextureResource);
            bool panorama = texture != null && wallTexturePanorama;
            var theme = Theme; // the map's hue (ArenaManager.Maps)
            wallTint = theme.wall;
            if (theme.plainWalls)
            {
                // Plain colored walls instead of the picture (Hellfire's scorched rock)
                texture = null;
                panorama = false;
                material.color = theme.wall;
            }
            if (texture != null && !panorama)
            {
                material.mainTexture = texture;
                material.color = wallTint;
            }

            float halfW = ArenaWidth * blockSize / 2f;
            float halfD = ArenaDepth * blockSize / 2f;
            float bottom = KillPlaneY - 2f;
            // Walls reach the roof, which sits higher above the top floor than the floors are apart
            float top = TopSurfaceY + Mathf.Max(wallHeightAboveTop, roofHeightAboveTop + 0.5f);

            // Round maps get ring walls (and the Funnel its slopes) instead of four flat ones
            if (ArenaLayouts.IsRound(CurrentMap))
            {
                BuildRoundWalls(material, texture, panorama, bottom, top);
                return;
            }

            float height = top - bottom;
            float midY = (top + bottom) / 2f;
            float t = wallThickness;

            // Inner faces line up exactly with the arena edge, so there's no gap to slip down
            Wall("Wall_North", new Vector3(0f, midY, halfD + t / 2f), new Vector3(ArenaWidth * blockSize + 2f * t, height, t), material, texture);
            Wall("Wall_South", new Vector3(0f, midY, -halfD - t / 2f), new Vector3(ArenaWidth * blockSize + 2f * t, height, t), material, texture);
            Wall("Wall_East", new Vector3(halfW + t / 2f, midY, 0f), new Vector3(t, height, ArenaDepth * blockSize), material, texture);
            Wall("Wall_West", new Vector3(-halfW - t / 2f, midY, 0f), new Vector3(t, height, ArenaDepth * blockSize), material, texture);

            if (panorama)
            {
                // A 360 image wrapped once around the inside, a quarter per wall, going clockwise
                // as seen from the middle (north, east, south, west) so the seams line up.
                // Quads face inward: local +Z points out of the arena, local +X is the viewer's right.
                const float inset = 0.01f;
                PanoramaPanel("Panorama_North", new Vector3(0f, midY, halfD - inset), 0f, ArenaWidth * blockSize, height, texture, 0);
                PanoramaPanel("Panorama_East", new Vector3(halfW - inset, midY, 0f), 90f, ArenaDepth * blockSize, height, texture, 1);
                PanoramaPanel("Panorama_South", new Vector3(0f, midY, -halfD + inset), 180f, ArenaWidth * blockSize, height, texture, 2);
                PanoramaPanel("Panorama_West", new Vector3(-halfW + inset, midY, 0f), 270f, ArenaDepth * blockSize, height, texture, 3);
            }
        }

        [Header("Roof")]
        [Tooltip("Height of the roof above the top floor (floors are floorGap apart)")]
        public float roofHeightAboveTop = 10f;
        [Tooltip("Color of the light from the hidden lamps under the roof")]
        public Color roofColor = new Color(1f, 0.96f, 0.88f);
        [Tooltip("Tint of the stone ceiling")]
        public Color roofTint = new Color(0.55f, 0.52f, 0.5f);
        [Tooltip("Hidden lamps under the roof that light the top floor")]
        public float roofLightIntensity = 1.1f;
        public float roofLightRange = 16f;
        [Tooltip("Roof lamps per side (3 = a 3x3 grid)")]
        public int roofLampsPerSide = 3;
        public float roofThickness = 0.6f;

        // Underside of the roof
        public float RoofY => TopSurfaceY + roofHeightAboveTop;

        private void BuildRoof()
        {
            if (wallRoot == null) return;
            float y = TopSurfaceY + roofHeightAboveTop;
            float width = ArenaWidth * blockSize, depth = ArenaDepth * blockSize;

            // A solid stone slab over the whole map, past the walls on every side, and its box
            // collider keeps everyone in. No shadows, so the sun still lights the top floor.
            float overhang = wallThickness + 0.5f;
            var slab = GameObject.CreatePrimitive(PrimitiveType.Cube);
            slab.name = "Roof";
            slab.transform.SetParent(wallRoot, false);
            slab.transform.position = new Vector3(0f, y + roofThickness / 2f, 0f);
            slab.transform.localScale = new Vector3(width + 2f * overhang, roofThickness, depth + 2f * overhang);

            var mat = new Material(PillarMaterial()) { name = "Roof", color = roofTint }; // stone (ArenaManager.Maps)
            mat.mainTextureScale = new Vector2(width / 2f, depth / 2f); // one copy of the texture per 2m
            var r = slab.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // Dark wooden beams across the underside, so it reads as a roof from below
            var beamMat = MaterialFactory.Standard(new Color(0.3f, 0.2f, 0.12f), 0.15f);
            int beams = Mathf.Max(2, Mathf.RoundToInt(depth / 4f));
            for (int i = 0; i < beams; i++)
            {
                float z = (i + 0.5f) / beams * depth - depth / 2f;
                var beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
                beam.name = "RoofBeam";
                Destroy(beam.GetComponent<Collider>());
                beam.transform.SetParent(wallRoot, false);
                beam.transform.position = new Vector3(0f, y - 0.25f, z);
                beam.transform.localScale = new Vector3(width, 0.5f, 0.45f);
                var br = beam.GetComponent<Renderer>();
                br.sharedMaterial = beamMat;
                br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }

            // A grid of hidden lamps just under the roof lights the top floor evenly
            int n = Mathf.Max(1, roofLampsPerSide);
            for (int ix = 0; ix < n; ix++)
            for (int iz = 0; iz < n; iz++)
            {
                var lamp = new GameObject("RoofLamp").AddComponent<Light>();
                lamp.transform.SetParent(wallRoot, false);
                lamp.transform.position = new Vector3((ix + 0.5f) / n * width - width / 2f, y - 0.9f, (iz + 0.5f) / n * depth - depth / 2f);
                lamp.type = LightType.Point;
                lamp.color = CurrentMap == MapType.Classic ? roofColor : RoofLampColor;
                lamp.intensity = roofLightIntensity;
                lamp.range = roofLightRange;
                lamp.shadows = LightShadows.None;
            }
        }

        [Header("Floor Lighting")]
        [Tooltip("Lamps on the walls of every floor below the top one (the sun can't reach them)")]
        public Color floorLightColor = new Color(1f, 0.88f, 0.7f);
        public float floorLightIntensity = 1.6f;
        public float floorLightRange = 15f;
        [Tooltip("Lamp height above the floor surface")]
        public float floorLightHeight = 2.5f;

        private void BuildFloorLights()
        {
            if (wallRoot == null) return;
            var lightsRoot = new GameObject("FloorLights").transform;
            lightsRoot.SetParent(wallRoot, false);

            var lampColor = CurrentMap == MapType.Classic ? floorLightColor : Theme.lamp; // the map's hue

            for (int floor = 1; floor < floorCount; floor++)
            {
                float y = -floor * floorGap + blockHeight / 2f + floorLightHeight;
                foreach (var spot in LampSpots(floor)) // eight lamps around the edge (ArenaManager.Maps)
                {
                    // Just the light: no visible bulb
                    var lamp = new GameObject($"Lamp_Floor{floor + 1}");
                    lamp.transform.SetParent(lightsRoot, false);
                    lamp.transform.position = new Vector3(spot.x, y, spot.z);

                    var light = lamp.AddComponent<Light>();
                    light.type = LightType.Point;
                    light.color = lampColor;
                    light.intensity = floorLightIntensity;
                    light.range = floorLightRange;
                    light.shadows = LightShadows.None; // 16 shadowed point lights would be costly
                    light.renderMode = LightRenderMode.Auto;
                }
            }
        }

        [Header("Lava (under the bottom floor)")]
        [Tooltip("How far below the bottom floor's blocks the lava sits; stays above the kill plane so you visibly sink in")]
        public float lavaDepthBelowBottom = 2.5f;
        [Tooltip("World meters one copy of the lava texture covers")]
        public float lavaTextureMeters = 10f; // (renamed from lavaTileSize = 5 when the texture got smoother)
        public float lavaFlowSpeed = 0.04f;
        public float lavaGlow = 1.4f;
        public Color lavaLightColor = new Color(1f, 0.4f, 0.1f);

        private Material lavaMaterial;

        // Purely visual (no collider): you fall through it into the death zone just below
        private void BuildLava()
        {
            if (wallRoot == null) return;
            float width = ArenaWidth * blockSize, depth = ArenaDepth * blockSize;
            float y = -(floorCount - 1) * floorGap - blockHeight / 2f - lavaDepthBelowBottom;
            y = Mathf.Max(y, KillPlaneY + 0.5f);

            var lava = GameObject.CreatePrimitive(PrimitiveType.Quad);
            lava.name = "Lava";
            Destroy(lava.GetComponent<Collider>());
            lava.transform.SetParent(wallRoot, false);
            lava.transform.position = new Vector3(0f, y, 0f);
            lava.transform.rotation = Quaternion.Euler(90f, 0f, 0f); // visible face points up
            lava.transform.localScale = new Vector3(width, depth, 1f);

            var texture = CreateLavaTexture(256);
            var glowTemplate = Resources.Load<Material>("Materials/GlowTemplate");
            lavaMaterial = MaterialFactory.FromTemplate(glowTemplate);
            lavaMaterial.name = "Lava";
            lavaMaterial.color = Color.white;
            lavaMaterial.mainTexture = texture;
            lavaMaterial.mainTextureScale = new Vector2(width / lavaTextureMeters, depth / lavaTextureMeters);
            lavaMaterial.SetFloat("_Glossiness", 0.6f);
            lavaMaterial.EnableKeyword("_EMISSION");
            lavaMaterial.SetTexture("_EmissionMap", texture); // glows in its own colors, crust stays dark
            lavaMaterial.SetColor("_EmissionColor", Color.white * lavaGlow);
            var r = lava.GetComponent<Renderer>();
            r.sharedMaterial = lavaMaterial;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            // An orange glow coming up off it onto the bottom floor
            for (int ix = -1; ix <= 1; ix += 2)
            for (int iz = -1; iz <= 1; iz += 2)
            {
                var glow = new GameObject("LavaGlow").AddComponent<Light>();
                glow.transform.SetParent(wallRoot, false);
                glow.transform.position = new Vector3(ix * width / 4f, y + 0.8f, iz * depth / 4f);
                glow.type = LightType.Point;
                glow.color = lavaLightColor;
                glow.intensity = 1.2f;
                glow.range = 9f;
                glow.shadows = LightShadows.None;
            }
        }

        // Slowly drifting molten surface
        private void AnimateLava()
        {
            if (lavaMaterial == null) return;
            float t = Time.time * lavaFlowSpeed;
            lavaMaterial.mainTextureOffset = new Vector2(t, t * 0.6f);
        }

        // Molten rock: dark crust, flowing red/orange bands and bright cracks. Built only from waves
        // with whole-number frequencies across the texture, so its edges match exactly and the
        // tiles join with no seams. (No art needed; also used by the main menu backdrop.)
        public static Texture2D CreateLavaTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true)
            {
                name = "Lava", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear, anisoLevel = 4,
            };
            var crust = new Color(0.1f, 0.025f, 0.015f);
            var red = new Color(0.55f, 0.06f, 0.01f);
            var orange = new Color(1f, 0.36f, 0.02f);
            var yellow = new Color(1f, 0.85f, 0.4f);
            var pixels = new Color[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float u = x / (float)size, v = y / (float)size;
                float flow = LavaWaves(u, v, 0f);
                float fine = LavaWaves(u * 3f, v * 3f, 1.7f);              // smaller swirls, still whole-number repeats
                float crack = Mathf.Pow(1f - Mathf.Abs(flow * 2f - 1f), 6f); // bright veins where the bands meet
                float value = Mathf.Clamp01(flow * 0.7f + fine * 0.2f + crack * 0.35f - 0.05f);
                Color c = value < 0.4f ? Color.Lerp(crust, red, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 0.4f, value)))
                        : value < 0.62f ? Color.Lerp(red, orange, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.4f, 0.62f, value)))
                        : Color.Lerp(orange, yellow, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.62f, 0.9f, value)));
                pixels[y * size + x] = c;
            }
            tex.SetPixels(pixels);
            tex.Apply(true);
            return tex;
        }

        // 0..1 field that repeats exactly every 1 unit in u and v: sine waves with whole-number
        // frequencies, run through a gentle swirl (also whole-number waves) so it flows like liquid
        private static float LavaWaves(float u, float v, float phase)
        {
            const float Tau = Mathf.PI * 2f;
            float wu = 0.11f * Mathf.Sin(Tau * (2f * u + v) + phase) + 0.06f * Mathf.Sin(Tau * (u - 3f * v) + 1.3f + phase);
            float wv = 0.11f * Mathf.Sin(Tau * (u - 2f * v) + 2.1f + phase) + 0.06f * Mathf.Sin(Tau * (3f * u + v) + 0.4f + phase);
            float a = u + wu, b = v + wv;
            float n = 0.35f * Mathf.Sin(Tau * (2f * a + 3f * b))
                    + 0.30f * Mathf.Sin(Tau * (-3f * a + 2f * b) + 1.7f)
                    + 0.20f * Mathf.Sin(Tau * (5f * a + b) + 0.6f)
                    + 0.15f * Mathf.Sin(Tau * (a - 6f * b) + 2.9f);
            return 0.5f + 0.5f * n;
        }

        private void PanoramaPanel(string name, Vector3 center, float yaw, float width, float height, Texture2D texture, int quarter)
        {
            var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
            quad.name = name;
            Destroy(quad.GetComponent<Collider>()); // the wall box behind it handles collisions
            quad.transform.SetParent(wallRoot, false);
            quad.transform.position = center;
            quad.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            quad.transform.localScale = new Vector3(width, height, 1f);

            var mat = new Material(Shader.Find("Standard")) { mainTexture = texture, color = wallTint };
            mat.SetFloat("_Glossiness", 0f);
            mat.mainTextureScale = new Vector2(0.25f, 1f);
            mat.mainTextureOffset = new Vector2(0.25f * quarter, 0f);
            var r = quad.GetComponent<Renderer>();
            r.sharedMaterial = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        private void Wall(string name, Vector3 center, Vector3 size, Material baseMaterial, Texture2D texture)
        {
            var wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
            wall.name = name;
            wall.transform.SetParent(wallRoot, false);
            wall.transform.position = center;
            wall.transform.localScale = size;

            var r = wall.GetComponent<Renderer>();
            var mat = new Material(baseMaterial);
            if (texture != null && !wallTexturePanorama)
            {
                // Tile by world size so the texture isn't stretched across a 20m wall
                float along = Mathf.Max(size.x, size.z);
                mat.mainTextureScale = new Vector2(along / wallTextureTileSize, size.y / wallTextureTileSize);
            }
            r.sharedMaterial = mat;
        }
    }
}
