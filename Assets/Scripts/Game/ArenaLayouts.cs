using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.Game
{
    public enum MapType
    {
        Classic,
        Funnel,
        StoneGarden,
    }

    public struct MapInfo
    {
        public string name;
        public string tagline;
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
        public static readonly MapType[] All = { MapType.Classic, MapType.Funnel, MapType.StoneGarden };

        public static MapInfo Info(MapType map) => map switch
        {
            MapType.Funnel => new MapInfo { name = "The Funnel", tagline = "Tight squeeze" },
            MapType.StoneGarden => new MapInfo { name = "Stone Garden", tagline = "Watch the pillars" },
            _ => new MapInfo { name = "Classic", tagline = "The original box" },
        };

        // Width (in 1m cells) of the square grid that holds the whole map
        public static int GridSize(MapType map, int classicSize) => map switch
        {
            MapType.Funnel => 30,
            MapType.StoneGarden => 24,
            _ => classicSize,
        };

        public static bool IsRound(MapType map) => map == MapType.Funnel || map == MapType.StoneGarden;

        // The Funnel shrinks layer by layer: 30, 24, 18, 12, then a tiny 6-block circle
        static readonly float[] FunnelDiameters = { 30f, 24f, 18f, 12f, 6f };

        // Radius (m) of a round map's layer; 0 for square maps
        public static float LayerRadius(MapType map, int layer) => map switch
        {
            MapType.Funnel => FunnelDiameters[Mathf.Clamp(layer, 0, FunnelDiameters.Length - 1)] / 2f,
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

        // ===================== Stone Garden pillars =====================

        // 8-12 clusters per layer: 2-3 picked in one quarter of the circle, then copied around in
        // 90 degree turns, so every spawn point sees the same garden. The top layer keeps the
        // spawn ring (radius ~5) clear; the middle stays open; clusters never touch each other.
        public static List<PillarCluster> Pillars(int layer, int seed, int gridSize, float radius)
        {
            var rng = new System.Random(seed * 7919 + layer * 104729 + 17);
            var result = new List<PillarCluster>();
            var taken = new HashSet<int>(); // cells occupied, including a one-cell margin
            int perQuarter = 2 + rng.Next(2); // 2 or 3 -> 8 or 12 in total
            int half = gridSize / 2;

            for (int attempt = 0; attempt < 300 && result.Count < perQuarter * 4; attempt++)
            {
                int size = rng.Next(2) == 0 ? 2 : 3;
                int x = half + rng.Next(Mathf.Max(1, half - size + 1));
                int z = half + rng.Next(Mathf.Max(1, half - size + 1));
                var copies = new PillarCluster[4];
                copies[0] = new PillarCluster { x = x, z = z, size = size };
                for (int k = 1; k < 4; k++) copies[k] = Rotate(copies[k - 1], gridSize);

                bool ok = true;
                foreach (var c in copies)
                    if (!Fits(c, layer, gridSize, radius, taken)) { ok = false; break; }
                if (!ok) continue;

                foreach (var c in copies)
                {
                    result.Add(c);
                    for (int cx = c.x - 1; cx <= c.x + c.size; cx++)
                    for (int cz = c.z - 1; cz <= c.z + c.size; cz++)
                        taken.Add(cx * 1000 + cz);
                }
            }
            return result;
        }

        // A quarter turn around the grid's center
        static PillarCluster Rotate(PillarCluster c, int n) => new PillarCluster { x = n - c.z - c.size, z = c.x, size = c.size };

        static bool Fits(PillarCluster c, int layer, int gridSize, float radius, HashSet<int> taken)
        {
            float start = -gridSize / 2f;
            for (int x = c.x; x < c.x + c.size; x++)
            for (int z = c.z; z < c.z + c.size; z++)
            {
                if (x < 0 || z < 0 || x >= gridSize || z >= gridSize) return false;
                if (taken.Contains(x * 1000 + z)) return false;
                float wx = start + x + 0.5f, wz = start + z + 0.5f;
                float d = Mathf.Sqrt(wx * wx + wz * wz);
                if (d > radius - 1.5f) return false;              // leave a lane along the wall
                if (d < 2.5f) return false;                        // the middle stays open
                if (layer == 0 && d > 3.5f && d < 6.5f) return false; // spawn ring on the top layer
            }
            return true;
        }

        // Every cell under a pillar on this layer, as x * 1000 + z
        public static HashSet<int> PillarCells(List<PillarCluster> clusters)
        {
            var cells = new HashSet<int>();
            foreach (var c in clusters)
                for (int x = c.x; x < c.x + c.size; x++)
                for (int z = c.z; z < c.z + c.size; z++)
                    cells.Add(x * 1000 + z);
            return cells;
        }
    }
}
