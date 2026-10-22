using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.Game
{
    public enum MapType
    {
        Classic,
        Funnel,
        StoneGarden,
        Hellfire,
        Bridges,
        SwissCheese,
        SpinCycle,
        MeteorShower,
        Pinball,
    }

    public struct MapInfo
    {
        public string name;
        public string tagline;
    }

    // A map's color mood: multiplied over the block textures and the wall picture, and the color
    // of every lamp, so the whole arena takes on the hue (Hellfire's scorched red, and so on)
    public struct MapTheme
    {
        public Color block;   // light checker squares; the dark ones are this * 0.85
        public Color wall;
        public Color lamp;
        public bool plainWalls; // drop the wall picture for flat wall color (Hellfire)
    }

    // Stone Garden obstacle: an unbreakable square column of stone. x / z is the grid cell of its
    // lowest corner; size is 2 or 3 cells.
    public struct PillarCluster
    {
        public int x, z, size;
    }

    // The shape of every map: which grid cells hold blocks on each layer, how big round layers are,
    // and where Stone Garden's pillars stand. Pure math with no state, so every peer gets the same
    // answer; anything random takes a seed that the host picks and syncs (ArenaManager.Maps).
    public static class ArenaLayouts
    {
        public static readonly MapType[] All = { MapType.Classic, MapType.Funnel, MapType.StoneGarden, MapType.Hellfire, MapType.Bridges, MapType.SwissCheese, MapType.SpinCycle, MapType.MeteorShower, MapType.Pinball };

        public static MapInfo Info(MapType map) => map switch
        {
            MapType.Funnel => new MapInfo { name = "The Funnel", tagline = "Tight squeeze" },
            MapType.StoneGarden => new MapInfo { name = "Stone Garden", tagline = "Watch the pillars" },
            MapType.Hellfire => new MapInfo { name = "Hellfire Arena", tagline = "Floor is lava... literally" },
            MapType.Bridges => new MapInfo { name = "Bridges", tagline = "Cut them off" },
            MapType.SwissCheese => new MapInfo { name = "Swiss Cheese", tagline = "Mind the holes" },
            MapType.SpinCycle => new MapInfo { name = "Spin Cycle", tagline = "Jump the sweepers" },
            MapType.MeteorShower => new MapInfo { name = "Meteor Shower", tagline = "Look up" },
            MapType.Pinball => new MapInfo { name = "Pinball", tagline = "Boing" },
            _ => new MapInfo { name = "Classic", tagline = "The original box" },
        };

        public static MapTheme Theme(MapType map) => map switch
        {
            // Scorched red rock, dark ember walls, orange firelight
            MapType.Hellfire => new MapTheme { block = new Color(1f, 0.52f, 0.4f), wall = new Color(0.3f, 0.09f, 0.06f), lamp = new Color(1f, 0.45f, 0.2f), plainWalls = true },
            // Desert sand pit
            MapType.Funnel => new MapTheme { block = new Color(1f, 0.84f, 0.58f), wall = new Color(1f, 0.8f, 0.55f), lamp = new Color(1f, 0.72f, 0.4f) },
            // Mossy zen garden
            MapType.StoneGarden => new MapTheme { block = new Color(0.74f, 1f, 0.68f), wall = new Color(0.7f, 0.95f, 0.7f), lamp = new Color(0.7f, 1f, 0.55f) },
            // Cool sky high above the clouds
            MapType.Bridges => new MapTheme { block = new Color(0.74f, 0.87f, 1f), wall = new Color(0.65f, 0.8f, 1f), lamp = new Color(0.6f, 0.8f, 1f) },
            // Cheese yellow
            MapType.SwissCheese => new MapTheme { block = new Color(1f, 0.93f, 0.48f), wall = new Color(1f, 0.9f, 0.45f), lamp = new Color(1f, 0.88f, 0.4f) },
            // Soapy laundromat aqua
            MapType.SpinCycle => new MapTheme { block = new Color(0.64f, 1f, 0.95f), wall = new Color(0.6f, 0.94f, 1f), lamp = new Color(0.5f, 1f, 1f) },
            // Deep-space purple
            MapType.MeteorShower => new MapTheme { block = new Color(0.8f, 0.64f, 1f), wall = new Color(0.55f, 0.4f, 0.9f), lamp = new Color(0.75f, 0.5f, 1f) },
            // Neon arcade pink
            MapType.Pinball => new MapTheme { block = new Color(1f, 0.64f, 0.9f), wall = new Color(1f, 0.5f, 0.85f), lamp = new Color(1f, 0.4f, 0.85f) },
            // The original box: just a touch of warm afternoon sun
            _ => new MapTheme { block = new Color(1f, 0.96f, 0.88f), wall = new Color(1f, 0.96f, 0.88f), lamp = new Color(1f, 0.88f, 0.7f) },
        };

        // Width (in 1m cells) of the square grid that holds the whole map
        public static int GridSize(MapType map, int classicSize) => map switch
        {
            MapType.Funnel => 30,
            MapType.StoneGarden => 24,
            MapType.Hellfire => 20,
            MapType.Bridges => BridgesCore + 2, // room to shift each layer a block either way
            MapType.SwissCheese => 25,
            MapType.SpinCycle or MapType.MeteorShower or MapType.Pinball => 22,
            _ => classicSize,
        };

        public static bool IsRound(MapType map) => map == MapType.Funnel || map == MapType.StoneGarden;

        // The Funnel shrinks evenly from a 30-block circle on top to a tiny 6-block one at the
        // bottom, however many floors there are (5 floors: 30, 24, 18, 12, 6)
        const float FunnelTop = 30f, FunnelBottom = 6f;

        // Radius (m) of a round map's layer; 0 for square maps
        public static float LayerRadius(MapType map, int layer, int floors) => map switch
        {
            MapType.Funnel => Mathf.Lerp(FunnelTop, FunnelBottom, floors <= 1 ? 0f : Mathf.Clamp01(layer / (float)(floors - 1))) / 2f,
            MapType.StoneGarden => 12f,
            _ => 0f,
        };

        // Share (0..1) of a 1x1 cell centered at (cx, cz) that lies inside a circle of radius r
        // around the origin. Cells with only a sliver inside get no block.
        public static float Coverage(float cx, float cz, float r)
        {
            const int n = 6;
            int inside = 0;
            for (int i = 0; i < n; i++)
            for (int j = 0; j < n; j++)
            {
                float px = cx - 0.5f + (i + 0.5f) / n, pz = cz - 0.5f + (j + 0.5f) / n;
                if (px * px + pz * pz <= r * r) inside++;
            }
            return inside / (float)(n * n);
        }

        // Whole cell inside the circle: a plain cube. Otherwise the edge block is cut to the curve.
        public static bool FullyInside(float cx, float cz, float r)
        {
            for (int i = -1; i <= 1; i += 2)
            for (int j = -1; j <= 1; j += 2)
            {
                float px = cx + i * 0.5f, pz = cz + j * 0.5f;
                if (px * px + pz * pz > r * r) return false;
            }
            return true;
        }

        // ===================== Bridges =====================

        // A 25x25 layout: a 7x7 platform in each corner, joined by an X of two 3-block-wide
        // bridges crossing in the middle. Each platform hangs on one bridge arm, so cutting that
        // arm strands it. Every layer is the same shape shifted by up to a block, so dropping
        // through never lands quite where you'd expect.
        public const int BridgesCore = 25;
        const int BridgesPlatform = 7;
        static readonly Vector2Int[] BridgeOffsets =
        {
            new Vector2Int(0, 0), new Vector2Int(1, 1), new Vector2Int(-1, 0), new Vector2Int(0, -1), new Vector2Int(1, -1),
        };

        public static bool BridgesCell(int layer, int x, int z)
        {
            var o = BridgeOffsets[layer % BridgeOffsets.Length];
            int cx = x - 1 - o.x, cz = z - 1 - o.y; // into the 25x25 core (the grid has a 1-cell margin)
            const int n = BridgesCore, p = BridgesPlatform;
            if (cx < 0 || cz < 0 || cx >= n || cz >= n) return false;
            bool platform = (cx < p || cx >= n - p) && (cz < p || cz >= n - p);
            bool bridge = Mathf.Abs(cx - cz) <= 1 || Mathf.Abs(cx + cz - (n - 1)) <= 1;
            return platform || bridge;
        }

        // World position (x, z) of the middle of a top-layer corner platform: 0..3 = (-,-) (+,-) (-,+) (+,+)
        public static Vector2 BridgesPlatformCenter(int platform)
        {
            var o = BridgeOffsets[0];
            float grid = BridgesCore + 2;
            float c = -grid / 2f + 1f + BridgesPlatform / 2f; // middle of the low corner platform
            float far = c + (BridgesCore - BridgesPlatform);
            return new Vector2(((platform & 1) == 0 ? c : far) + o.x, ((platform & 2) == 0 ? c : far) + o.y);
        }

        // ===================== Swiss Cheese =====================

        // A full 25x25 grid with 15% of blocks missing from the start, in different random spots on
        // every layer (and a fresh pattern each time the map comes up). The top layer's spawn ring
        // is always solid so nobody spawns over a hole.
        public const float SwissHoleChance = 0.15f;

        public static bool SwissCell(int layer, int x, int z, int seed, int gridSize)
        {
            if (layer == 0)
            {
                float wx = -gridSize / 2f + x + 0.5f, wz = -gridSize / 2f + z + 0.5f;
                float d = Mathf.Sqrt(wx * wx + wz * wz);
                if (d > 3.8f && d < 6.2f) return true;
            }
            unchecked
            {
                uint h = (uint)seed * 73856093u ^ (uint)layer * 19349663u ^ (uint)x * 83492791u ^ (uint)z * 2654435761u;
                h ^= h >> 13;
                h *= 0x5bd1e995u;
                h ^= h >> 15;
                return (h & 0xFFFF) / 65536f >= SwissHoleChance;
            }
        }

        // ===================== Pinball bumpers =====================

        // Where the bumpers stand on one layer, as world (x, z). 5 on the top layer, one more per
        // layer down; at least 4m apart, off the walls, and clear of the top layer's spawn ring.
        public static List<Vector2> Bumpers(int layer, int seed, int gridSize)
        {
            var rng = new System.Random(seed * 3571 + layer * 7727 + 5);
            var result = new List<Vector2>();
            float half = gridSize / 2f - 2f;
            int want = 5 + layer;
            for (int attempt = 0; attempt < 500 && result.Count < want; attempt++)
            {
                var p = new Vector2((float)(rng.NextDouble() * 2.0 - 1.0) * half, (float)(rng.NextDouble() * 2.0 - 1.0) * half);
                if (layer == 0 && p.magnitude > 3.5f && p.magnitude < 6.5f) continue;
                bool crowded = false;
                foreach (var q in result) if ((q - p).sqrMagnitude < 16f) { crowded = true; break; }
                if (!crowded) result.Add(p);
            }
            return result;
        }

        // ===================== Stone Garden pillars =====================

        // 10-15 clusters of 1x1 to 3x3 scattered anywhere in the circle, middle included (no
        // mirroring, so every garden is different). The first 2-3 are thrown near the middle so it
        // isn't always open. Still a lane along the wall, and clusters never touch each other.
        // Spawns dodge them instead (ArenaManager.SpawnPosition).
        public static List<PillarCluster> Pillars(int layer, int seed, int gridSize, float radius)
        {
            var rng = new System.Random(seed * 7919 + layer * 104729 + 17);
            var result = new List<PillarCluster>();
            var taken = new HashSet<Vector2Int>(); // cells occupied, including a one-cell margin
            int want = 10 + rng.Next(6);     // 10 to 15
            int nearMiddle = 2 + rng.Next(2); // 2 or 3 of them close to the center
            float half = gridSize / 2f;

            for (int attempt = 0; attempt < 800 && result.Count < want; attempt++)
            {
                int roll = rng.Next(4);
                int size = roll == 0 ? 1 : roll == 1 ? 3 : 2;
                PillarCluster c;
                if (result.Count < nearMiddle && attempt < 300)
                {
                    // Somewhere within ~5m of the middle
                    double angle = rng.NextDouble() * System.Math.PI * 2.0, dist = rng.NextDouble() * 5.0;
                    int cx = Mathf.FloorToInt(half + (float)(System.Math.Cos(angle) * dist) - size / 2f);
                    int cz = Mathf.FloorToInt(half + (float)(System.Math.Sin(angle) * dist) - size / 2f);
                    c = new PillarCluster { x = cx, z = cz, size = size };
                }
                else
                {
                    c = new PillarCluster { x = rng.Next(gridSize - size + 1), z = rng.Next(gridSize - size + 1), size = size };
                }
                if (!Fits(c, layer, gridSize, radius, taken)) continue;
                result.Add(c);
                for (int cx = c.x - 1; cx <= c.x + c.size; cx++)
                for (int cz = c.z - 1; cz <= c.z + c.size; cz++)
                    taken.Add(new Vector2Int(cx, cz));
            }
            return result;
        }

        static bool Fits(PillarCluster c, int layer, int gridSize, float radius, HashSet<Vector2Int> taken)
        {
            float start = -gridSize / 2f;
            for (int x = c.x; x < c.x + c.size; x++)
            for (int z = c.z; z < c.z + c.size; z++)
            {
                if (x < 0 || z < 0 || x >= gridSize || z >= gridSize) return false;
                if (taken.Contains(new Vector2Int(x, z))) return false;
                float wx = start + x + 0.5f, wz = start + z + 0.5f;
                float d = Mathf.Sqrt(wx * wx + wz * wz);
                if (d > radius - 1.5f) return false; // leave a lane along the wall
            }
            return true;
        }

        // Every grid cell under a pillar on this layer
        public static HashSet<Vector2Int> PillarCells(List<PillarCluster> clusters)
        {
            var cells = new HashSet<Vector2Int>();
            foreach (var c in clusters)
                for (int x = c.x; x < c.x + c.size; x++)
                for (int z = c.z; z < c.z + c.size; z++)
                    cells.Add(new Vector2Int(x, z));
            return cells;
        }
    }
}
