using System.Collections.Generic;
using UnityEngine;
using Friendslop.Common;
using Unity.Netcode;

namespace Friendslop.Game
{
    // One player's map vote. choice = index into ArenaLayouts.All, or ArenaManager.RandomChoice.
    public struct MapVote : INetworkSerializeByMemcpy, System.IEquatable<MapVote>
    {
        public ulong clientId;
        public int choice;
        public bool Equals(MapVote other) => clientId == other.clientId && choice == other.choice;
    }

    // Maps: which arena is built, the map vote, and the map-specific scenery (ring walls, the
    // Funnel's slopes, Stone Garden's pillars). SERVER-AUTHORITATIVE: the host tallies votes at the
    // start of each round, picks the map (and a seed for anything random in it) and syncs both as
    // one number; every peer then builds identical scenery from it. Blocks are respawned by the host
    // when the map changes. Votes are a server-owned NetworkList; clients only ask to vote.
    public partial class ArenaManager
    {
        public const int RandomChoice = -1;

        // map * 1,000,000 + seed, in one variable so map and seed always arrive together
        private NetworkVariable<int> layout = new(0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private NetworkList<MapVote> votes; // created in Awake
        private int builtLayout = int.MinValue; // server: the layout the current blocks were made for
        private readonly List<List<BreakableBlock>> floorBlocks = new(); // server: blocks per floor

        // ===================== Floors (host's lobby setting) =====================
        // How many floors every map has, picked by the host in the lobby. floorCount (the inspector
        // value) is the starting count and the copy everything reads; this keeps every peer on the
        // same number. Changing it in the lobby rebuilds the blocks and the scenery.
        public const int MinFloors = 2, MaxFloors = 7;
        private NetworkVariable<int> floors = new(0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        [ServerRpc(RequireOwnership = false)]
        public void SetFloorsServerRpc(int count, ServerRpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return; // host only
            if (gameManager == null) gameManager = GameManager.Instance;
            if (gameManager == null || gameManager.CurrentState != GameState.Lobby) return;
            count = Mathf.Clamp(count, MinFloors, MaxFloors);
            if (count == floorCount) return;
            floors.Value = count;
            ApplyFloors(count);
            GenerateArena();
            Debug.Log($"[Friendslop] Floors: {count}");
        }

        // Every peer: take the synced count and rebuild what depends on it
        private void ApplyFloors(int count)
        {
            if (count < MinFloors || count == floorCount) return;
            floorCount = count;
            OnLayoutChanged(); // walls, Funnel slopes, lava, death zone and block shapes
        }

        public MapType CurrentMap =>(MapType)Mathf.Clamp(layout.Value / 1000000, 0, ArenaLayouts.All.Length - 1);
        private int MapSeed => layout.Value % 1000000;

        // Size of the square grid the current map sits in (Classic keeps the inspector values)
        public int ArenaWidth => CurrentMap == MapType.Classic ? gridWidth : ArenaLayouts.GridSize(CurrentMap, gridWidth);
        public int ArenaDepth => CurrentMap == MapType.Classic ? gridDepth : ArenaLayouts.GridSize(CurrentMap, gridDepth);

        // ===================== Shape =====================

        // Whether grid cell (x, z) on this floor gets a breakable block
        private bool HasBlock(int floor, int x, int z)
        {
            var map = CurrentMap;
            if (map == MapType.Bridges) return ArenaLayouts.BridgesCell(floor, x, z);
            if (map == MapType.SwissCheese) return ArenaLayouts.SwissCell(floor, x, z, MapSeed, ArenaWidth);
            if (!ArenaLayouts.IsRound(map)) return true;
            float cx = -ArenaWidth / 2f + x + 0.5f, cz = -ArenaDepth / 2f + z + 0.5f;
            if (ArenaLayouts.Coverage(cx, cz, ArenaLayouts.LayerRadius(map, floor, floorCount)) < 0.2f) return false; // just a sliver
            if (map == MapType.StoneGarden && PillarCells(floor).Contains(new Vector2Int(x, z))) return false;    // the pillar stands here
            return true;
        }

        // ===================== Look =====================

        private MapTheme Theme => ArenaLayouts.Theme(CurrentMap);

        private readonly Dictionary<(MapType, int, bool), Material> themedMaterials = new();

        // Every peer: the round's block texture tinted in the map's hue (light and dark checker)
        private Material ThemedMaterial(int index, bool even)
        {
            var key = (CurrentMap, index, even);
            if (themedMaterials.TryGetValue(key, out var mat) && mat != null) return mat;
            var baseMat = GetMaterials()[index];
            var tint = Theme.block;
            mat = new Material(baseMat)
            {
                name = $"{baseMat.name}_{CurrentMap}{(even ? "" : "_dark")}",
                color = even ? tint : new Color(tint.r * 0.85f, tint.g * 0.85f, tint.b * 0.85f),
            };
            mat.enableInstancing = true;
            themedMaterials[key] = mat;
            return mat;
        }

        // The roof lamps lean toward the map's lamp color; the lower floors take it fully
        private Color RoofLampColor => Color.Lerp(roofColor, Theme.lamp, 0.6f);

        private readonly Dictionary<(float, float, float), Mesh> shapeCache = new();

        // Every peer, for every block: round maps cut the edge blocks to the circle
        public void ApplyBlockShape(BreakableBlock block)
        {
            var map = CurrentMap;
            Mesh mesh = null;
            if (ArenaLayouts.IsRound(map))
            {
                Vector3 p = block.RestPosition;
                float r = ArenaLayouts.LayerRadius(map, LayerAt(p), floorCount);
                if (!ArenaLayouts.FullyInside(p.x, p.z, r))
                {
                    var key = (r, p.x, p.z);
                    if (!shapeCache.TryGetValue(key, out mesh))
                    {
                        mesh = BlockShapes.ClippedCell(new Vector2(p.x, p.z), (blockSize - blockGap) / 2f, r, blockHeight, block.RestScale);
                        shapeCache[key] = mesh;
                    }
                }
            }
            block.SetShape(mesh);
        }

        // Every peer: the host switched maps (or this peer just joined)
        private void OnLayoutChanged()
        {
            RebuildScenery();
            foreach (var block in FindObjectsByType<BreakableBlock>(FindObjectsSortMode.None))
            {
                ApplyBlockShape(block);
                block.ApplyAppearance(); // Hellfire re-skins its blocks
            }
        }

        private void RebuildScenery()
        {
            if (wallRoot != null) Destroy(wallRoot.gameObject);
            wallRoot = null;
            BuildWalls();
            BuildFloorLights();
            BuildRoof();
            BuildLava();
            PlaceDeathZone();
            BuildHellfire(); // fire nozzles and spike balls (ArenaManager.Hellfire)
            BuildPillars();
            BuildObstacles(); // sweepers, bumpers (ArenaManager.Obstacles)
        }

        // Where player `index` starts a round (NetworkSetup). Most maps: a ring of radius 5 around
        // the middle. Bridges has nothing there, so players start on the corner platforms.
        public Vector3 SpawnPosition(int index, int maxPlayers)
        {
            if (CurrentMap == MapType.Bridges)
            {
                Vector2 c = ArenaLayouts.BridgesPlatformCenter(index % 4);
                float side = index / 4 % 2 == 0 ? -1.3f : 1.3f; // a second player on a platform stands beside the first
                return new Vector3(c.x + side, 1.5f, c.y);
            }
            float angle = index * 360f / Mathf.Max(1, maxPlayers) * Mathf.Deg2Rad;
            var spot = new Vector3(Mathf.Cos(angle) * 5f, 1.5f, Mathf.Sin(angle) * 5f);
            if (CurrentMap != MapType.StoneGarden || ClearOfPillars(spot)) return spot;

            // Stone Garden: a pillar stands there. Search nearby, a little around the ring and in
            // or out, for the closest clear spot (same order on every peer, so it's deterministic)
            for (float radius = 5f; radius <= 10f; radius += 1f)
            for (int step = 1; step <= 18; step++)
            {
                float a = angle + (step % 2 == 0 ? 1f : -1f) * (step + 1) / 2 * 10f * Mathf.Deg2Rad;
                var tryAt = new Vector3(Mathf.Cos(a) * radius, 1.5f, Mathf.Sin(a) * radius);
                if (ClearOfPillars(tryAt)) return tryAt;
                var inner = new Vector3(Mathf.Cos(a) * (10f - radius), 1.5f, Mathf.Sin(a) * (10f - radius));
                if (ClearOfPillars(inner)) return inner;
            }
            return spot;
        }

        // No pillar on the cell under this spot or any cell around it (the body is wider than a cell)
        private bool ClearOfPillars(Vector3 position)
        {
            var cells = PillarCells(0);
            float start = -ArenaWidth / 2f;
            int x = Mathf.FloorToInt(position.x - start), z = Mathf.FloorToInt(position.z - start);
            for (int dx = -1; dx <= 1; dx++)
            for (int dz = -1; dz <= 1; dz++)
                if (cells.Contains(new Vector2Int(x + dx, z + dz))) return false;
            // Off the floor is no good either
            float wx = start + x + 0.5f, wz = start + z + 0.5f;
            return Mathf.Sqrt(wx * wx + wz * wz) < ArenaLayouts.LayerRadius(MapType.StoneGarden, 0, floorCount) - 1.5f;
        }

        // Eight lamps per lower floor, around its edge (wall middles and corners)
        private Vector3[] LampSpots(int floor)
        {
            if (ArenaLayouts.IsRound(CurrentMap))
            {
                float r = ArenaLayouts.LayerRadius(CurrentMap, floor, floorCount) - 0.6f;
                var ring = new Vector3[8];
                for (int i = 0; i < ring.Length; i++)
                {
                    float a = i * Mathf.PI * 2f / ring.Length;
                    ring[i] = new Vector3(Mathf.Sin(a) * r, 0f, Mathf.Cos(a) * r);
                }
                return ring;
            }
            float halfW = ArenaWidth * blockSize / 2f - 0.5f;
            float halfD = ArenaDepth * blockSize / 2f - 0.5f;
            float cornerW = halfW - 0.5f, cornerD = halfD - 0.5f; // corners tucked in a little
            return new[]
            {
                new Vector3(0f, 0f, halfD), new Vector3(halfW, 0f, 0f), new Vector3(0f, 0f, -halfD), new Vector3(-halfW, 0f, 0f),
                new Vector3(cornerW, 0f, cornerD), new Vector3(cornerW, 0f, -cornerD), new Vector3(-cornerW, 0f, -cornerD), new Vector3(-cornerW, 0f, cornerD),
            };
        }

        // ===================== Round walls =====================

        // A curved wall around the top layer (around every layer in Stone Garden). The Funnel adds a
        // sloped ring under each layer's edge down to the next, smaller one: fall through a hole
        // near the rim and you slide down onto the platform below instead of into the void.
        private void BuildRoundWalls(Material material, Texture2D texture, bool panorama, float bottom, float top)
        {
            var map = CurrentMap;
            var ringMat = new Material(material);
            if (texture != null)
            {
                ringMat.mainTexture = texture;
                ringMat.color = wallTint;
            }
            float r0 = ArenaLayouts.LayerRadius(map, 0, floorCount);
            float ringBottom = map == MapType.Funnel ? -blockHeight / 2f : bottom;
            MeshPiece("RingWall", BlockShapes.RingWall(r0, ringBottom, top, 96, panorama ? 0f : wallTextureTileSize), ringMat, collider: false);
            RingColliders(r0, ringBottom, top);

            if (map != MapType.Funnel) return;
            var slopeMat = new Material(material) { color = new Color(0.62f, 0.56f, 0.5f) };
            if (texture != null && !panorama) slopeMat.mainTexture = texture;
            for (int layer = 1; layer < floorCount; layer++)
            {
                float rTop = ArenaLayouts.LayerRadius(map, layer - 1, floorCount), yTop = -(layer - 1) * floorGap - blockHeight / 2f;
                float rBottom = ArenaLayouts.LayerRadius(map, layer, floorCount), yBottom = -layer * floorGap + blockHeight / 2f;
                var slope = MeshPiece($"FunnelSlope_{layer + 1}", BlockShapes.Slope(rTop, yTop, rBottom, yBottom, 96, wallTextureTileSize), slopeMat, collider: true);
                slope.AddComponent<SlipperySurface>(); // no grip, no jumping: you slide down to the next layer
            }
        }

        private GameObject MeshPiece(string name, Mesh mesh, Material material, bool collider)
        {
            var go = new GameObject(name);
            go.transform.SetParent(wallRoot, false);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = material;
            if (collider) go.AddComponent<MeshCollider>().sharedMesh = mesh;
            return go;
        }

        // The curved wall's physics: thick flat boxes standing just outside the curve (a mesh
        // collider would be one-sided and paper thin)
        private void RingColliders(float radius, float y0, float y1)
        {
            const int segments = 64;
            float t = wallThickness;
            float width = 2f * radius * Mathf.Tan(Mathf.PI / segments) + 0.05f;
            for (int i = 0; i < segments; i++)
            {
                float a = (i + 0.5f) * Mathf.PI * 2f / segments;
                var dir = new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a));
                var box = new GameObject("RingCollider").AddComponent<BoxCollider>();
                box.transform.SetParent(wallRoot, false);
                box.transform.position = dir * (radius + t / 2f) + Vector3.up * ((y0 + y1) / 2f);
                box.transform.rotation = Quaternion.LookRotation(dir);
                box.size = new Vector3(width, y1 - y0, t);
            }
        }

        // ===================== Stone Garden pillars =====================

        private int pillarLayout = int.MinValue;
        private readonly List<List<PillarCluster>> pillarClusters = new();
        private readonly List<HashSet<Vector2Int>> pillarCells = new();
        private readonly Dictionary<int, Mesh> pillarMeshes = new();
        private Material pillarMaterial;

        // Recomputed from the synced seed whenever the layout changes; identical on every peer.
        // Pillars run through every layer, so one layout (made with the top layer's rules, which
        // keep the spawn ring clear) is used on all of them.
        private void EnsurePillars()
        {
            if (pillarLayout == layout.Value) return;
            pillarLayout = layout.Value;
            pillarClusters.Clear();
            pillarCells.Clear();
            if (CurrentMap != MapType.StoneGarden) return;
            var clusters = ArenaLayouts.Pillars(0, MapSeed, ArenaWidth, ArenaLayouts.LayerRadius(CurrentMap, 0, floorCount));
            var cells = ArenaLayouts.PillarCells(clusters);
            for (int floor = 0; floor < floorCount; floor++)
            {
                pillarClusters.Add(clusters);
                pillarCells.Add(cells);
            }
        }

        private HashSet<Vector2Int> PillarCells(int floor)
        {
            EnsurePillars();
            return floor < pillarCells.Count ? pillarCells[floor] : new HashSet<Vector2Int>();
        }

        // Unbreakable stone columns running through every layer, from below the bottom one up into
        // the roof: no top to stand on and no pit above one to hide in. Plain scenery (no
        // BreakableBlock), so digging, decay and blasts all leave them alone.
        private void BuildPillars()
        {
            if (CurrentMap != MapType.StoneGarden || wallRoot == null) return;
            EnsurePillars();
            if (pillarClusters.Count == 0) return;
            var material = PillarMaterial();
            float start = -ArenaWidth / 2f;
            float bottom = KillPlaneY - 2f, top = TopSurfaceY + roofHeightAboveTop + 0.5f;
            float height = top - bottom;
            foreach (var c in pillarClusters[0])
            {
                var go = new GameObject("StonePillar");
                go.transform.SetParent(wallRoot, false);
                go.transform.position = new Vector3(start + c.x + c.size / 2f, (top + bottom) / 2f, start + c.z + c.size / 2f);
                int key = c.size * 10000 + Mathf.RoundToInt(height * 10f);
                if (!pillarMeshes.TryGetValue(key, out var mesh))
                    pillarMeshes[key] = mesh = BlockShapes.MeterBox(new Vector3(c.size, height, c.size));
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                go.AddComponent<MeshRenderer>().sharedMaterial = material;
                go.AddComponent<BoxCollider>().size = new Vector3(c.size, height, c.size);
            }
        }

        // Dark, rough stone: the gravel texture (if there is one) darkened, with a stronger bump
        private Material PillarMaterial()
        {
            if (pillarMaterial != null) return pillarMaterial;
            Texture2D albedo = null, fallback = null;
            foreach (var tex in Resources.LoadAll<Texture2D>(textureFolder))
            {
                if (!tex.name.EndsWith("_albedo")) continue;
                if (fallback == null) fallback = tex;
                if (tex.name.Contains("Gravel") || tex.name.Contains("Rock") || tex.name.Contains("Stone")) albedo = tex;
            }
            albedo ??= fallback;

            var template = Resources.Load<Material>("Materials/BlockTemplate");
            pillarMaterial = MaterialFactory.FromTemplate(template);
            pillarMaterial.name = "StonePillar";
            pillarMaterial.color = new Color(0.36f, 0.34f, 0.35f);
            pillarMaterial.SetFloat("_Glossiness", 0.03f);
            if (albedo != null)
            {
                pillarMaterial.mainTexture = albedo;
                string prefix = albedo.name.Substring(0, albedo.name.Length - "_albedo".Length);
                var normal = Resources.Load<Texture2D>($"{textureFolder}/{prefix}_normal");
                if (normal != null)
                {
                    pillarMaterial.SetTexture("_BumpMap", normal);
                    pillarMaterial.SetFloat("_BumpScale", 1.8f);
                    pillarMaterial.EnableKeyword("_NORMALMAP");
                }
            }
            return pillarMaterial;
        }

        // ===================== Voting =====================

        // Lobby and shop only. Each player has one vote and can change it.
        [ServerRpc(RequireOwnership = false)]
        public void VoteMapServerRpc(int choice, ServerRpcParams rpcParams = default)
        {
            if (gameManager == null) gameManager = GameManager.Instance;
            var state = gameManager != null ? gameManager.CurrentState : GameState.Lobby;
            if (state != GameState.Lobby && state != GameState.Shop) return;
            if (choice != RandomChoice && (choice < 0 || choice >= ArenaLayouts.All.Length)) return;

            ulong sender = rpcParams.Receive.SenderClientId;
            for (int i = 0; i < votes.Count; i++)
            {
                if (votes[i].clientId != sender) continue;
                if (votes[i].choice == choice) return;
                var v = votes[i];
                v.choice = choice;
                votes[i] = v;
                return;
            }
            votes.Add(new MapVote { clientId = sender, choice = choice });
        }

        public int VotesFor(int choice)
        {
            int n = 0;
            foreach (var v in votes) if (v.choice == choice) n++;
            return n;
        }

        // This player's vote, or null
        public int? VoteOf(ulong clientId)
        {
            foreach (var v in votes) if (v.clientId == clientId) return v.choice;
            return null;
        }

        [Header("Maps")]
        [Tooltip("Off: every round is a random map, never the same one twice in a row, and the vote panel is hidden")]
        public bool mapVotingEnabled = false;

        private MapType? lastRoundMap; // server: never the same map two rounds running

        // Server, as each round starts. Voting off: a random map other than last round's.
        // Voting on: the most-voted map wins (a tie, or "Random" winning, is settled at random);
        // nobody voted: the rotation moves on to the next map.
        public void ChooseMapForRound()
        {
            if (!IsServer) return;
            if (!mapVotingEnabled)
            {
                var pool = new List<MapType>();
                foreach (var m in ArenaLayouts.All) if (m != lastRoundMap) pool.Add(m);
                var pick = pool[Random.Range(0, pool.Count)];
                lastRoundMap = pick;
                votes.Clear();
                SetMap(pick);
                return;
            }
            var tally = new int[ArenaLayouts.All.Length];
            int randomVotes = 0, total = 0;
            foreach (var v in votes)
            {
                if (!NetworkManager.ConnectedClients.ContainsKey(v.clientId)) continue; // left since voting
                total++;
                if (v.choice == RandomChoice) randomVotes++;
                else tally[v.choice]++;
            }

            MapType next;
            if (total == 0)
            {
                next = ArenaLayouts.All[((int)CurrentMap + 1) % ArenaLayouts.All.Length];
            }
            else
            {
                int best = randomVotes;
                foreach (int t in tally) best = Mathf.Max(best, t);
                var options = new List<int>();
                for (int i = 0; i < tally.Length; i++) if (tally[i] == best) options.Add(i);
                if (randomVotes == best) options.Add(RandomChoice);
                int pick = options[Random.Range(0, options.Count)];
                next = pick == RandomChoice ? ArenaLayouts.All[Random.Range(0, ArenaLayouts.All.Length)] : ArenaLayouts.All[pick];
            }

            votes.Clear();
            lastRoundMap = next;
            SetMap(next);
        }

        // Server: switch maps. A new map gets a fresh seed (new pillar layout) and fresh blocks;
        // the same map again keeps its layout, so nothing is rebuilt.
        public void SetMap(MapType map)
        {
            if (!IsServer) return;
            int seed = map == CurrentMap && builtLayout != int.MinValue ? MapSeed : Random.Range(1, 999999);
            layout.Value = (int)map * 1000000 + seed;
            if (layout.Value != builtLayout)
            {
                GenerateArena();
                Debug.Log($"[Friendslop] Map: {ArenaLayouts.Info(map).name}");
            }
        }

        public void ClearVotes()
        {
            if (IsServer) votes.Clear();
        }
    }
}
