using UnityEngine;
using Friendslop.Common;
using Unity.Netcode;
using System.Collections.Generic;

namespace Friendslop.Game
{
    // A power-up orb (each floor has at most one)
    public struct PickupState : INetworkSerializeByMemcpy, System.IEquatable<PickupState>
    {
        public int id;
        public int type;
        public int floor;
        public Vector3 position;
        public float expiresAt; // network server time, so every peer agrees when it vanishes
        public PowerUpType Type => (PowerUpType)type;
        public bool Equals(PickupState other) =>
            id == other.id && type == other.type && floor == other.floor && position == other.position && expiresAt == other.expiresAt;
    }

    public partial class ArenaManager : NetworkBehaviour
    {
        // Field names changed when the arena grew to 20x20x3, so values saved in older
        // scenes (15x15x1) are ignored and these defaults apply without re-running setup.
        [Header("Arena Settings")]
        public int gridWidth = 20;
        public int gridDepth = 20;
        [Tooltip("Stacked floors; dig through one and you drop to the next")]
        public int floorCount = 5;
        [Tooltip("Vertical distance between floors")]
        public float floorGap = 5f;
        public float blockSize = 1f;
        [Tooltip("Block height; 1 = full Minecraft-style cube")]
        public float blockHeight = 1f;
        [Tooltip("Small gap between blocks so the grid reads clearly")]
        public float blockGap = 0.02f;

        [Header("Walls")]
        public float wallThickness = 1f;
        [Tooltip("How far the walls rise above the top floor")]
        public float wallHeightAboveTop = 8f;
        [Tooltip("Optional texture for the walls: put it in a Resources folder with this name")]
        public string wallTextureResource = "WallTexture";
        [Tooltip("Wrap the texture once around all four walls (for 360 panoramas). Off = tile it.")]
        public bool wallTexturePanorama = true;
        [Tooltip("When tiling: world units one copy of the wall texture covers")]
        public float wallTextureTileSize = 4f;

        [Header("Block Decay")]
        // (Renamed at each change, 1-5s -> 2-6s -> 1.33-4s -> 0.89-2.67s -> 0.89-1.78s, so old in-editor values don't stick)
        [Tooltip("Seconds from first being stepped on until a top-floor block breaks")]
        public float topFloorDecayTime = 2f / 2.25f;
        [Tooltip("Seconds on the bottom floor; floors in between scale evenly")]
        public float bottomFloorDecaySeconds = 4f / 2.25f; // lower floors much closer to the top floor

        [Header("Floor Collapse (whole floors dissolve on a clock, top first)")]
        [Tooltip("Seconds of play before the top floor dissolves")]
        public float firstFloorCollapseSeconds = 25f;
        [Tooltip("Seconds between each floor below it dissolving")]
        public float floorCollapseStepSeconds = 10f;
        [Tooltip("Seconds of play before the bottom floor dissolves")]
        public float lastFloorCollapseSeconds = 90f;
        [Tooltip("Seconds a floor cracks and rattles before it goes")]
        public float collapseWarningSeconds = 3f;
        [Tooltip("Seconds a floor takes to crumble away once it goes")]
        public float dissolveSeconds = 1.5f;

        [Header("Power Ups (one orb per floor, each on its own timer)")]
        // (Renamed at each change, 6-18s -> 3-9s -> 2-6s, so old in-editor values don't stick)
        [Tooltip("Random delay before a floor's next orb appears (after round start, a grab, or a despawn)")]
        public float orbSpawnDelayMinSeconds = 2f;
        public float orbSpawnDelayMaxSeconds = 6f;
        [Tooltip("An orb nobody grabs vanishes after this many seconds")]
        public float orbStaySeconds = 8f; // (renamed from orbLifetimeSeconds=5 so the old scene value cannot stick)
        [Tooltip("How close (body center to orb) counts as touching it")]
        public float orbTouchRadius = 1.4f; // (renamed from pickupRadius=0.9 so the old scene value cannot stick)

        [Header("Block Appearance")]
        public Color[] layerColors = new Color[]
        {
            new Color(0.3f, 0.8f, 0.4f),
            new Color(0.3f, 0.5f, 0.9f),
            new Color(0.9f, 0.4f, 0.3f),
        };

        [Header("References")]
        public GameObject blockPrefab;
        public Transform deathZone;

        [Header("Block Textures")]
        [Tooltip("Resources folder holding <nn>_<Name>_albedo / _normal textures, used in name order")]
        public string textureFolder = "BlockTextures";

        public static ArenaManager Instance { get; private set; }

        // Below the bottom floor: falling past this means you're out
        public float KillPlaneY => -(floorCount - 1) * floorGap - blockHeight / 2f - 4f;
        // A little above the kill plane: the camera switches to spectating here
        public float SpectateBelowY => -(floorCount - 1) * floorGap - blockHeight / 2f - 1.5f;
        public float TopSurfaceY => blockHeight / 2f;

        private List<BreakableBlock> allBlocks = new();
        private int totalBlocks;
        private int brokenBlocks;
        private Material[] blockMaterials;
        private GameManager gameManager;
        private float[] nextSpawnAt;   // server: per floor, when that floor's next orb appears
        private int nextPickupId;
        private Transform wallRoot;

        // Which texture set this round uses; synced so every peer re-skins the same way
        private NetworkVariable<int> level = new(0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private NetworkList<PickupState> orbs;

        private void Awake()
        {
            Instance = this;
            orbs = new NetworkList<PickupState>();
            coins = new NetworkList<CoinState>(); // ArenaManager.Coins.cs
            votes = new NetworkList<MapVote>();   // ArenaManager.Maps.cs
        }

        public override void OnDestroy()
        {
            if (Instance == this) Instance = null;
            base.OnDestroy();
        }

        public override void OnNetworkSpawn()
        {
            level.OnValueChanged += (prev, curr) => RefreshBlockAppearance();
            orbs.OnListChanged += _ => RefreshPickupVisuals();
            coins.OnListChanged += _ => RefreshCoinVisuals();

            // Walls, lights, roof, lava and pillars: local scenery, identical on every peer, rebuilt
            // whenever the host switches maps (ArenaManager.Maps)
            layout.OnValueChanged += (prev, curr) => OnLayoutChanged();
            // Floors: the host's lobby setting (ArenaManager.Maps). The host publishes its starting
            // count; a joining peer takes the host's before building anything.
            floors.OnValueChanged += (prev, curr) => ApplyFloors(curr);
            if (IsServer) floors.Value = floorCount = Mathf.Clamp(floorCount, MinFloors, MaxFloors);
            else if (floors.Value >= MinFloors) floorCount = floors.Value;
            RebuildScenery();
            RefreshPickupVisuals();
            RefreshCoinVisuals();

            if (IsServer)
            {
                GenerateArena();
            }
        }

        public override void OnNetworkDespawn()
        {
            foreach (var v in orbVisuals.Values)
                if (v.root != null) Destroy(v.root);
            orbVisuals.Clear();
            ClearCoinVisuals();
        }

        private float ServerNow => NetworkManager != null ? NetworkManager.ServerTime.TimeAsFloat : Time.time;

        private void Update()
        {
            AnimatePickups();
            AnimateCoins();
            AnimateLava();
            if (!IsSpawned) return;

            if (gameManager == null) gameManager = GameManager.Instance;
            bool playing = gameManager != null && gameManager.CurrentState == GameState.Playing;

            UpdateBlockDecay(playing);

            if (IsHellfire) AnimateSpikeBalls(); // every peer, from the shared clock
            AnimateObstacles(); // Spin Cycle sweepers, Pinball bumpers (ArenaManager.Obstacles)
            AnimatePotato(); // the Hot Potato bomb over its holder (ArenaManager.SpecialOrbs)

            if (!IsServer || !playing) return;

            if (IsHellfire && gameManager.DiggingAllowed) UpdateHellfireServer(); // ArenaManager.Hellfire
            if (gameManager.DiggingAllowed) UpdateObstaclesServer(); // ArenaManager.Obstacles
            if (gameManager.DiggingAllowed) UpdatePotatoServer();
            if (gameManager.DiggingAllowed) UpdateCollapseServer(); // ArenaManager.Collapse

            // Each floor runs independently: at most one orb per floor. An orb vanishes if nobody
            // grabs it in time; either way that floor's next one waits a fresh random delay.
            EnsureSpawnTimers();
            for (int i = orbs.Count - 1; i >= 0; i--)
            {
                if (ServerNow < orbs[i].expiresAt) continue;
                var gone = orbs[i];
                orbs.RemoveAt(i);
                ScheduleNextPowerUp(gone.floor);
                Debug.Log($"[Friendslop] Floor {gone.floor + 1}: {PowerUps.Get(gone.Type).name} despawned (nobody grabbed it)");
            }

            for (int floor = 0; floor < floorCount; floor++)
            {
                if (HasOrbOnFloor(floor)) continue;
                if (nextSpawnAt[floor] < 0f) ScheduleNextPowerUp(floor);
                if (Time.time >= nextSpawnAt[floor]) SpawnPowerUp(floor);
            }
        }

        // ===================== Blocks =====================

        public void GenerateArena()
        {
            ClearArena();
            brokenBlocks = 0;
            builtLayout = layout.Value;

            float startX = -(ArenaWidth * blockSize) / 2f;
            float startZ = -(ArenaDepth * blockSize) / 2f;

            for (int floor = 0; floor < floorCount; floor++)
            {
                float y = floor * -floorGap;
                var floorList = new List<BreakableBlock>();
                floorBlocks.Add(floorList);

                for (int x = 0; x < ArenaWidth; x++)
                {
                    for (int z = 0; z < ArenaDepth; z++)
                    {
                        // The map decides the shape: round layers, holes left for pillars (ArenaManager.Maps)
                        if (!HasBlock(floor, x, z)) continue;
                        Vector3 position = new Vector3(
                            startX + x * blockSize + blockSize / 2f,
                            y,
                            startZ + z * blockSize + blockSize / 2f
                        );

                        GameObject blockObj = CreateBlock(position);
                        var block = blockObj.GetComponent<BreakableBlock>();
                        allBlocks.Add(block);
                        floorList.Add(block);
                        blockObj.GetComponent<NetworkObject>().Spawn();
                    }
                }
            }

            totalBlocks = allBlocks.Count;

            var mats = GetMaterials();
            Debug.Log($"[Friendslop] Arena: {ArenaLayouts.Info(CurrentMap).name}, {ArenaWidth}x{ArenaDepth} x {floorCount} floors = {totalBlocks} blocks, " +
                      $"{mats.Length} block textures loaded from Resources/{textureFolder}" +
                      (mats.Length > 0 ? $" (round texture: {GetBlockMaterial(Vector3.zero).name})" : ""));
        }

        private GameObject CreateBlock(Vector3 position)
        {
            GameObject block;

            if (blockPrefab != null)
            {
                block = Instantiate(blockPrefab, position, Quaternion.identity);
            }
            else
            {
                block = GameObject.CreatePrimitive(PrimitiveType.Cube);
                block.transform.position = position;

                if (block.GetComponent<NetworkObject>() == null)
                    block.AddComponent<NetworkObject>();
                if (block.GetComponent<BreakableBlock>() == null)
                    block.AddComponent<BreakableBlock>();
            }

            // Size set here (not just on the prefab); NGO sends scale with the spawn
            float width = blockSize - blockGap;
            block.transform.localScale = new Vector3(width, blockHeight, width);

            // Color is applied by BreakableBlock.OnNetworkSpawn on every peer via GetBlockColor
            block.layer = LayerMask.NameToLayer("Default");

            return block;
        }

        private int LayerOf(Vector3 position) =>
            Mathf.Clamp(Mathf.RoundToInt(-position.y / floorGap), 0, int.MaxValue);

        private static bool IsEvenCell(Vector3 position) =>
            ((Mathf.FloorToInt(position.x) + Mathf.FloorToInt(position.z)) & 1) == 0;

        // Deterministic from position so clients can color blocks without it being synced.
        // Textured blocks return white: their checker shade is baked into a second shared
        // material, so no per-block tint is needed and GPU instancing can batch them.
        // Without textures this is the old flat layer colors.
        public Color GetBlockColor(Vector3 position)
        {
            if (GetMaterials().Length > 0) return Color.white;
            return layerColors[LayerOf(position) % layerColors.Length] * (IsEvenCell(position) ? 1f : 0.85f);
        }

        // Texture rotates each level (round); each floor is offset so they never match
        public Material GetBlockMaterial(Vector3 position)
        {
            var materials = GetMaterials();
            if (materials.Length == 0) return null;
            int index = (level.Value + LayerOf(position)) % materials.Length;
            return ThemedMaterial(index, IsEvenCell(position)); // the map's hue (ArenaManager.Maps)
        }

        private Material[] blockMaterialsDark;

        public void SetLevel(int newLevel)
        {
            if (!IsServer) return;
            level.Value = Mathf.Max(0, newLevel);
            var mat = GetBlockMaterial(Vector3.zero);
            Debug.Log($"[Friendslop] Level {level.Value}: top floor texture {(mat != null ? mat.name : "none (flat colors)")}");
        }

        private Material[] GetMaterials()
        {
            if (blockMaterials != null) return blockMaterials;

            var albedos = new List<Texture2D>();
            foreach (var tex in Resources.LoadAll<Texture2D>(textureFolder))
            {
                if (tex.name.EndsWith("_albedo")) albedos.Add(tex);
            }
            albedos.Sort((a, b) => string.CompareOrdinal(a.name, b.name));

            // Copy the template asset so builds keep the normal-mapped shader variant
            var template = Resources.Load<Material>("Materials/BlockTemplate");

            blockMaterials = new Material[albedos.Count];
            blockMaterialsDark = new Material[albedos.Count];
            for (int i = 0; i < albedos.Count; i++)
            {
                var mat = MaterialFactory.FromTemplate(template);
                mat.name = albedos[i].name.Replace("_albedo", "");
                mat.mainTexture = albedos[i];
                mat.SetFloat("_Glossiness", 0.1f);

                string prefix = albedos[i].name.Substring(0, albedos[i].name.Length - "_albedo".Length);
                var normal = Resources.Load<Texture2D>($"{textureFolder}/{prefix}_normal");
                if (normal != null)
                {
                    mat.SetTexture("_BumpMap", normal);
                    mat.EnableKeyword("_NORMALMAP");
                }
                else
                {
                    mat.DisableKeyword("_NORMALMAP");
                }
                mat.color = Color.white;
                mat.enableInstancing = true; // 2000 blocks draw in a few batches instead of 2000 calls
                blockMaterials[i] = mat;

                var dark = new Material(mat) { name = mat.name + "_dark", color = new Color(0.88f, 0.88f, 0.88f) };
                dark.enableInstancing = true;
                blockMaterialsDark[i] = dark;
            }
            return blockMaterials;
        }

        private void RefreshBlockAppearance()
        {
            foreach (var block in FindObjectsByType<BreakableBlock>(FindObjectsSortMode.None))
                block.ApplyAppearance();
        }

        public void OnBlockBroken(BreakableBlock block, ulong minerId)
        {
            brokenBlocks++;
            DropCoinsOn(block); // a coin sitting on it falls and is lost
            // Only digging pays; decayed blocks pass NoMiner and earn nothing
            if (minerId != BreakableBlock.NoMiner)
            {
                UpgradeSystem.Instance?.AddMinedBlock(minerId);
                CreditStandersOn(block, minerId);
            }
        }

        // Dig credit (server): anyone standing on this block, or at its edge, owes a fall to whoever dug it
        private void CreditStandersOn(BreakableBlock block, ulong minerId)
        {
            var gm = GameManager.Instance;
            if (!IsServer || gm == null) return;
            Vector3 top = block.RestPosition + Vector3.up * (blockHeight / 2f);
            foreach (var p in Player.ShovelController.All) // people and bots
            {
                if (p == null) continue;
                Vector3 feet = p.transform.position;
                float flat = new Vector2(feet.x - top.x, feet.z - top.z).magnitude;
                if (flat < 0.95f && feet.y > top.y - 0.4f && feet.y < top.y + 1.5f)
                    gm.CreditFall(p.PlayerId, minerId, GameManager.FallCause.DugOut);
            }
        }

        public void ResetArena()
        {
            brokenBlocks = 0;
            ClearDecay();
            if (IsServer) { ResetHazards(); ResetObstacles(); ResetSpecialOrbs(); ResetCollapse(); } // Hellfire and obstacle timers start over
            foreach (var block in allBlocks)
            {
                if (block != null)
                    block.ResetBlock();
            }

            if (IsServer)
            {
                orbs.Clear();
                coins.Clear(); // GameManager.StartRound scatters a fresh set
                // Counts from the round start (includes the countdown); each floor rolls its own delay
                for (int floor = 0; floor < floorCount; floor++) ScheduleNextPowerUp(floor);
            }
        }

        private void ClearArena()
        {
            foreach (var block in allBlocks)
            {
                if (block != null)
                {
                    if (block.IsSpawned)
                        block.GetComponent<NetworkObject>().Despawn();
                    Destroy(block.gameObject);
                }
            }
            allBlocks.Clear();
            floorBlocks.Clear();
        }
    }
}
