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

        private class OrbVisual
        {
            public GameObject root;
            public Renderer[] renderers; // cached: looked up once, not every frame
            public Light light;
            public Transform label; // floating name over the orb, turned to face the camera
            public float expiresAt;
            public float blinkPhase;
        }
        private readonly Dictionary<int, OrbVisual> orbVisuals = new();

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

        private void EnsureSpawnTimers()
        {
            if (nextSpawnAt != null && nextSpawnAt.Length == floorCount) return;
            nextSpawnAt = new float[floorCount];
            for (int i = 0; i < floorCount; i++) nextSpawnAt[i] = -1f;
        }

        private bool HasOrbOnFloor(int floor)
        {
            foreach (var orb in orbs)
                if (orb.floor == floor) return true;
            return false;
        }

        // ===================== Block decay =====================
        // Step on a block and it's doomed: its timer starts and keeps running after you leave,
        // then it breaks like a mined block (TNT-run style). Only the block directly underneath
        // is affected. Every peer runs this for the cracking visuals; only the server breaks blocks.

        private readonly Dictionary<BreakableBlock, float> decay = new();
        // Block Decay Immunity: the stepper's multiplier on that block's break time
        private readonly Dictionary<BreakableBlock, float> decayTimeScale = new();
        // Earthquake: head start a block gets once someone steps on it (shown as cracks right away)
        private readonly Dictionary<BreakableBlock, float> precracked = new();
        // A boss's trail (Cheetah): when its timer may start, and how long it shakes at the end
        private readonly Dictionary<BreakableBlock, float> decayWaitUntil = new();
        private readonly Dictionary<BreakableBlock, float> decayHold = new();
        private readonly Dictionary<BreakableBlock, float> breakAt = new();
        private readonly List<BreakableBlock> finished = new();
        private readonly List<BreakableBlock> decayKeys = new();

        public float DecaySecondsFor(Vector3 blockPosition)
        {
            if (floorCount <= 1) return topFloorDecayTime;
            float t = Mathf.Clamp01(LayerOf(blockPosition) / (float)(floorCount - 1));
            return Mathf.Lerp(topFloorDecayTime, bottomFloorDecaySeconds, t);
        }

        private bool wasPlaying;

        private void UpdateBlockDecay(bool playing)
        {
            // Round over: forget every timer on every peer (blocks are restored for the next round)
            if (wasPlaying && !playing) ClearDecay();
            wasPlaying = playing;

            // The server starts timers from each player's own step reports (ReportStepServerRpc),
            // which match what that player actually saw. Clients guess from positions, only to
            // show the cracking; their guesses never break anything.
            if (playing && !IsServer)
            {
                var upgrades = UpgradeSystem.Instance;
                foreach (var player in Player.ShovelController.All)
                {
                    if (upgrades != null && upgrades.IsGhosting(player.PlayerId)) continue;
                    var block = BlockUnder(player.transform.position);
                    if (block != null && !block.IsBroken) StartDecay(block, player.PlayerId);
                }
            }

            if (!playing) return; // timers pause during the countdown and between rounds

            finished.Clear();
            decayKeys.Clear();
            decayKeys.AddRange(decay.Keys); // reused list: no garbage every frame
            foreach (var block in decayKeys)
            {
                if (block == null || block.IsBroken) { finished.Add(block); continue; }
                if (decayWaitUntil.TryGetValue(block, out float waitUntil) && Time.time < waitUntil) continue; // not started yet

                float seconds = DecaySecondsFor(block.transform.position) * (decayTimeScale.TryGetValue(block, out float scale) ? scale : 1f);
                float progress = decay[block] + Time.deltaTime / Mathf.Max(0.05f, seconds);
                if (progress >= 1f)
                {
                    // Held blocks shake for a moment at full crack before they drop
                    if (decayHold.TryGetValue(block, out float hold) && hold > 0f)
                    {
                        if (!breakAt.ContainsKey(block))
                        {
                            breakAt[block] = Time.time + hold;
                            block.Shake(hold);
                        }
                        if (Time.time < breakAt[block])
                        {
                            decay[block] = 1f;
                            block.SetDecay(1f);
                            continue;
                        }
                    }
                    if (IsServer)
                    {
                        block.SetDecay(0f);
                        block.BreakBlock();
                        finished.Add(block);
                        continue;
                    }
                    progress = 1f; // clients hold at "about to break" until the server breaks it
                }
                decay[block] = progress;
                block.SetDecay(progress);
            }
            foreach (var block in finished)
            {
                decay.Remove(block);
                decayTimeScale.Remove(block);
                decayWaitUntil.Remove(block);
                decayHold.Remove(block);
                breakAt.Remove(block);
            }
        }

        // First touch starts the timer; standing on it again doesn't restart or speed it up
        private void StartDecay(BreakableBlock block, ulong stepperId)
        {
            if (decay.ContainsKey(block)) return;
            decay[block] = precracked.TryGetValue(block, out float head) ? head : 0f;
            precracked.Remove(block);
            var upgrades = UpgradeSystem.Instance;
            decayTimeScale[block] = upgrades != null ? upgrades.GetDecayTimeMultiplier(stepperId) : 1f;
            // A boss's feet can wreck the floor faster (the Cheetah's crumble in a quarter of the time)
            var boss = Player.ShovelController.ById(stepperId)?.Boss;
            if (boss != null)
            {
                decayTimeScale[block] *= boss.stepCrumbleTime;
                if (boss.stepCrumbleDelay > 0f) decayWaitUntil[block] = Time.time + boss.stepCrumbleDelay;
                if (boss.stepCrumbleHold > 0f) decayHold[block] = boss.stepCrumbleHold;
            }
        }

        // Server: start the block under a player as if they had just stepped on it (Ghost Step ending)
        public void StartDecayUnderPlayer(ulong clientId)
        {
            if (!IsServer || gameManager == null || !gameManager.DiggingAllowed) return;
            var player = Player.ShovelController.ById(clientId);
            if (player == null) return;
            var block = BlockUnder(player.transform.position);
            if (block != null && !block.IsBroken) StartDecay(block, clientId);
        }

        // Earthquake (every peer runs it; only the server's timers break blocks): every intact block
        // on a floor cracks to at least `progress`. Untouched blocks keep that head start until stepped on.
        public void ApplyEarthquake(int layer, float progress, float shakeSeconds)
        {
            foreach (var block in FindObjectsByType<BreakableBlock>(FindObjectsSortMode.None))
            {
                if (block.IsBroken || LayerOf(block.transform.position) != layer) continue;
                CrackBlock(block, progress, shakeSeconds);
            }
        }

        // Server: crack the blocks within `radius` (flat meters) of a spot on its floor, like a little
        // earthquake (the Gorilla's stun slam). The server's decay counts; everyone sees the cracks.
        // Blocks within `spareReach` (flat meters, x or z) of `spare` are left alone: the slammer's
        // own footing, so a slam at close range doesn't crack the floor out from under the boss.
        public void ServerCrackAround(Vector3 feet, float radius, float progress, Vector3 spare = default, float spareReach = 0f)
        {
            if (!IsServer || radius <= 0f) return;
            CrackAround(feet, radius, progress, spare, spareReach);
            CrackAroundClientRpc(feet, radius, progress, spare, spareReach);
        }

        [ClientRpc]
        private void CrackAroundClientRpc(Vector3 feet, float radius, float progress, Vector3 spare, float spareReach)
        {
            if (!IsServer) CrackAround(feet, radius, progress, spare, spareReach);
        }

        private void CrackAround(Vector3 feet, float radius, float progress, Vector3 spare, float spareReach)
        {
            Vector3 under = feet - Vector3.up * (blockHeight * 0.5f);
            var half = new Vector3(radius, blockHeight * 0.25f, radius);
            foreach (var col in Physics.OverlapBox(under, half, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                var block = col.GetComponent<BreakableBlock>();
                if (block == null) continue;
                Vector3 p = block.transform.position;
                if (spareReach > 0f && Mathf.Abs(p.x - spare.x) < spareReach && Mathf.Abs(p.z - spare.z) < spareReach) continue;
                CrackBlock(block, Mathf.Clamp01(progress), 0.6f);
            }
        }

        // Every peer: push one block's crumble at least to `progress` (0..1) and shake it.
        // The server's copy is the one that counts (Earthquake, ghost boos).
        public void CrackBlock(BreakableBlock block, float progress, float shakeSeconds)
        {
            if (block == null || block.IsBroken) return;
            float shown;
            if (decay.TryGetValue(block, out float running))
            {
                shown = Mathf.Max(running, progress);
                decay[block] = shown;
            }
            else
            {
                shown = Mathf.Max(precracked.TryGetValue(block, out float head) ? head : 0f, progress);
                precracked[block] = shown;
            }
            block.SetDecay(shown);
            block.Shake(shakeSeconds);
        }

        public int LayerAt(Vector3 position) => Mathf.Clamp(LayerOf(position), 0, Mathf.Max(0, floorCount - 1));

        // Center of the block cell a position is over, at that floor's block height
        public Vector3 CellCenter(Vector3 position)
        {
            float startX = -(ArenaWidth * blockSize) / 2f;
            float startZ = -(ArenaDepth * blockSize) / 2f;
            int x = Mathf.Clamp(Mathf.FloorToInt((position.x - startX) / blockSize), 0, ArenaWidth - 1);
            int z = Mathf.Clamp(Mathf.FloorToInt((position.z - startZ) / blockSize), 0, ArenaDepth - 1);
            return new Vector3(startX + x * blockSize + blockSize / 2f, -LayerAt(position) * floorGap, startZ + z * blockSize + blockSize / 2f);
        }

        // A player's own machine reports the block it just stepped onto; the timer starts now
        [ServerRpc(RequireOwnership = false)]
        public void ReportStepServerRpc(ulong blockObjectId, ServerRpcParams rpcParams = default)
        {
            if (!NetworkManager.ConnectedClients.TryGetValue(rpcParams.Receive.SenderClientId, out var client) || client.PlayerObject == null) return;
            var shovel = client.PlayerObject.GetComponent<Player.ShovelController>();
            if (shovel != null) ServerStep(shovel, blockObjectId);
        }

        // Server: this cat stepped onto a block (people via the RPC above, bots directly on the host)
        public void ServerStep(Player.ShovelController stepper, ulong blockObjectId)
        {
            if (!IsServer || stepper == null) return;
            if (gameManager == null || gameManager.CurrentState != GameState.Playing || gameManager.IsPaused) return;
            if (!NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(blockObjectId, out var obj)) return;
            var block = obj.GetComponent<BreakableBlock>();
            if (block == null || block.IsBroken || decay.ContainsKey(block)) return;

            // Sanity check: the reporter has to be roughly on top of it
            ulong sender = stepper.PlayerId;
            Vector3 delta = stepper.transform.position - block.transform.position;
            if (new Vector2(delta.x, delta.z).magnitude > 2.5f || Mathf.Abs(delta.y) > 2.5f) return;

            // Ghost Step: nothing you walk on starts crumbling
            var upgrades = UpgradeSystem.Instance;
            if (upgrades != null && upgrades.IsGhosting(sender)) return;

            StartDecay(block, sender);

            // A boss with wide paws (Cheetah) also starts the blocks its feet overlap, from the
            // server's copy of where it is (not from the report)
            var boss = stepper.Boss;
            if (boss != null && boss.stepCrumbleReach > 0f)
            {
                Vector3 under = stepper.transform.position - Vector3.up * (blockHeight * 0.5f);
                var half = new Vector3(boss.stepCrumbleReach, blockHeight * 0.25f, boss.stepCrumbleReach);
                foreach (var col in Physics.OverlapBox(under, half, Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                {
                    var near = col.GetComponent<BreakableBlock>();
                    if (near != null && !near.IsBroken && !decay.ContainsKey(near)) StartDecay(near, sender);
                }
            }
        }

        private void ClearDecay()
        {
            foreach (var block in decay.Keys)
                if (block != null) block.SetDecay(0f);
            foreach (var block in precracked.Keys)
                if (block != null) block.SetDecay(0f);
            decay.Clear();
            decayTimeScale.Clear();
            precracked.Clear();
            decayWaitUntil.Clear();
            decayHold.Clear();
            breakAt.Clear();
        }

        // Server: a random intact, not-crumbling block on the top floor that has intact neighbors
        // on all four sides, to drop a cat back onto (Extra Life). Falls back to any intact top
        // block; false if the whole top floor is gone.
        public bool TryTopFloorRespawn(out Vector3 position)
        {
            position = Vector3.zero;
            if (!IsServer) return false;
            var good = new List<BreakableBlock>();
            var any = new List<BreakableBlock>();
            foreach (var block in FindObjectsByType<BreakableBlock>(FindObjectsSortMode.None))
            {
                if (block.IsBroken || LayerOf(block.transform.position) != 0 || decay.ContainsKey(block)) continue;
                any.Add(block);
                Vector3 c = block.transform.position;
                bool surrounded = true;
                foreach (var step in new[] { Vector3.forward, Vector3.back, Vector3.left, Vector3.right })
                {
                    var next = BlockUnder(c + step * blockSize + Vector3.up * (blockHeight * 0.5f));
                    if (next == null || next.IsBroken || decay.ContainsKey(next)) { surrounded = false; break; }
                }
                if (surrounded) good.Add(block);
            }
            var pool = good.Count > 0 ? good : any;
            if (pool.Count == 0) return false;
            position = pool[Random.Range(0, pool.Count)].transform.position + Vector3.up * (blockHeight * 0.5f + 0.6f);
            return true;
        }

        // Server: the block at this spot is well on its way to crumbling (bots steer around it)
        public bool IsCrumbling(Vector3 feet, float atLeast = 0.4f)
        {
            if (!IsServer) return false;
            var block = BlockUnder(feet);
            return block != null && decay.TryGetValue(block, out float progress) && progress >= atLeast;
        }

        // Straight down from the feet: only the block directly underneath, never its neighbors
        public static BreakableBlock BlockUnder(Vector3 feet)
        {
            if (Physics.Raycast(feet + Vector3.up * 0.1f, Vector3.down, out RaycastHit hit, 0.35f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
                return hit.collider.GetComponent<BreakableBlock>();
            return null;
        }

        private void ScheduleNextPowerUp(int floor)
        {
            EnsureSpawnTimers();
            if (floor >= 0 && floor < nextSpawnAt.Length)
                nextSpawnAt[floor] = Time.time + Random.Range(orbSpawnDelayMinSeconds, orbSpawnDelayMaxSeconds);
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
            if (IsServer) { ResetHazards(); ResetObstacles(); ResetSpecialOrbs(); } // Hellfire and obstacle timers start over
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

        // ===================== Power ups =====================

        private void SpawnPowerUp(int floor)
        {
            // Float above a random intact block on this floor
            if (floor >= 0 && floor < floorBlocks.Count && floorBlocks[floor].Count > 0)
            {
                var candidates = floorBlocks[floor];
                for (int attempt = 0; attempt < 30; attempt++)
                {
                    var block = candidates[Random.Range(0, candidates.Count)];
                    if (block == null || block.IsBroken) continue;

                    var type = PowerUps.All[Random.Range(0, PowerUps.All.Length)];
                    Vector3 pos = block.transform.position + Vector3.up * (blockHeight / 2f + 0.8f);
                    orbs.Add(new PickupState
                    {
                        id = ++nextPickupId, type = (int)type, floor = floor, position = pos,
                        expiresAt = ServerNow + orbStaySeconds,
                    });
                    Debug.Log($"[Friendslop] Floor {floor + 1}: power up spawned: {PowerUps.Get(type).name}");
                    return;
                }
            }
            ScheduleNextPowerUp(floor); // floor too dug out right now; try again later
        }

        // Server: after a pause, push every orb's vanish time back by how long the pause lasted
        public void ShiftOrbExpiry(float seconds)
        {
            if (!IsServer || seconds <= 0f) return;
            for (int i = 0; i < orbs.Count; i++)
            {
                var orb = orbs[i];
                orb.expiresAt += seconds;
                orbs[i] = orb;
            }
        }

        private int IndexOfOrb(int pickupId)
        {
            for (int i = 0; i < orbs.Count; i++)
                if (orbs[i].id == pickupId) return i;
            return -1;
        }

        // Called by the owning client when it touches an orb; server validates and applies it
        [ServerRpc(RequireOwnership = false)]
        public void ClaimPickupServerRpc(int pickupId, ServerRpcParams rpcParams = default)
        {
            if (!NetworkManager.ConnectedClients.TryGetValue(rpcParams.Receive.SenderClientId, out var client) || client.PlayerObject == null)
                return;
            var grabber = client.PlayerObject.GetComponent<Player.ShovelController>();
            if (grabber != null) ServerClaimPickup(grabber, pickupId);
        }

        // Server: this cat touched an orb (people via the RPC above, bots directly on the host)
        public void ServerClaimPickup(Player.ShovelController grabber, int pickupId)
        {
            if (!IsServer || grabber == null) return;
            int index = IndexOfOrb(pickupId);
            if (index < 0) return; // someone else got it first, or it expired
            var orb = orbs[index];
            ulong sender = grabber.PlayerId;

            // The claimer must actually be near it (generous for latency)
            Vector3 body = grabber.transform.position + Vector3.up * 0.6f;
            if (Vector3.Distance(body, orb.position) > orbTouchRadius + 2f)
                return;

            orbs.RemoveAt(index);
            ScheduleNextPowerUp(orb.floor);

            var type = orb.Type;
            var info = PowerUps.Get(type);
            grabber.ApplyPowerUpOnServer(type, info.duration);
            PowerUpGrabbedClientRpc(sender, (int)type);
            OnSpecialOrbGrabbed(sender, type); // Swap, Hot Potato (ArenaManager.SpecialOrbs)
            Debug.Log($"[Friendslop] {(gameManager != null ? gameManager.NameOf(sender) : sender.ToString())} grabbed {info.name}");
        }

        // Everyone hears about every grab; each player works out whether it hits them
        [ClientRpc]
        private void PowerUpGrabbedClientRpc(ulong grabberId, int type)
        {
            var powerUp = (PowerUpType)type;
            foreach (var shovel in FindObjectsByType<Player.ShovelController>(FindObjectsSortMode.None))
                shovel.OnPowerUpGrabbed(grabberId, powerUp);
        }

        // Where the orbs are right now (BotBrain goes for them)
        public void GetOrbPositions(List<Vector3> into)
        {
            into.Clear();
            foreach (var orb in orbs) into.Add(orb.position);
        }

        // Owner-side: the id of an orb this body position is touching, or -1
        public int FindTouchedPickup(Vector3 bodyCenter)
        {
            foreach (var orb in orbs)
                if (Vector3.Distance(bodyCenter, orb.position) <= orbTouchRadius)
                    return orb.id;
            return -1;
        }

        private void RefreshPickupVisuals()
        {
            var alive = new HashSet<int>();
            foreach (var orb in orbs)
            {
                alive.Add(orb.id);
                if (orbVisuals.TryGetValue(orb.id, out var existing))
                {
                    existing.expiresAt = orb.expiresAt; // may have been pushed back by a pause
                }
                else
                {
                    var root = CreatePickupVisual(orb.position, orb.Type);
                    orbVisuals[orb.id] = new OrbVisual
                    {
                        root = root,
                        renderers = root.GetComponentsInChildren<Renderer>(),
                        light = root.GetComponent<Light>(),
                        label = root.transform.Find("Label"),
                        expiresAt = orb.expiresAt,
                    };
                    Audio.SoundFx.PlayAt(Audio.Sound.OrbSpawn, orb.position, 0.7f);
                }
            }

            var gone = new List<int>();
            foreach (var kvp in orbVisuals)
                if (!alive.Contains(kvp.Key)) gone.Add(kvp.Key);
            foreach (int id in gone)
            {
                var root = orbVisuals[id].root;
                if (root != null)
                {
                    Audio.SoundFx.PlayAt(Audio.Sound.OrbVanish, root.transform.position, 0.6f);
                    Destroy(root);
                }
                orbVisuals.Remove(id);
            }
        }

        private GameObject CreatePickupVisual(Vector3 position, PowerUpType type)
        {
            var info = PowerUps.Get(type);
            var template = Resources.Load<Material>("Materials/PickupGlass");
            var shellMat = MaterialFactory.FromTemplate(template);
            shellMat.color = new Color(info.color.r, info.color.g, info.color.b, 0.35f);
            shellMat.SetColor("_EmissionColor", info.color * 1.6f);

            var coreMat = new Material(shellMat);
            coreMat.color = new Color(info.color.r, info.color.g, info.color.b, 0.8f);
            coreMat.SetColor("_EmissionColor", info.color * 2.5f);

            var root = new GameObject($"PowerUp_{info.name}").transform;
            root.position = position;

            // Translucent glowing shell with a denser spinning core, both tinted by type
            var bob = new GameObject("Bob").transform;
            bob.SetParent(root, false);

            var shell = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(shell.GetComponent<Collider>());
            shell.transform.SetParent(bob, false);
            shell.transform.localScale = Vector3.one * 0.85f;
            shell.GetComponent<Renderer>().sharedMaterial = shellMat;

            var core = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(core.GetComponent<Collider>());
            core.transform.SetParent(bob, false);
            core.transform.localScale = Vector3.one * 0.3f;
            core.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
            core.GetComponent<Renderer>().sharedMaterial = coreMat;

            // A soft colored light so it reads from across the arena
            var light = root.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = info.color;
            light.range = 4.5f;
            light.intensity = 1.8f;

            // What it is, readable from across the floor: the name big, then what it does, with a
            // red "!" when it hits everyone else and a green "+" when it's for you
            var labelGo = new GameObject("Label");
            labelGo.transform.SetParent(root, false);
            labelGo.transform.localPosition = Vector3.up * 0.95f;
            var text = labelGo.AddComponent<TMPro.TextMeshPro>();
            var font = Resources.Load<TMPro.TMP_FontAsset>("Fonts & Materials/Bangers SDF");
            if (font != null) text.font = font;
            text.fontSize = 3.6f;
            text.alignment = TMPro.TextAlignmentOptions.Center;
            text.textWrappingMode = TMPro.TextWrappingModes.NoWrap;
            text.color = Color.Lerp(info.color, Color.white, 0.25f);
            text.fontMaterial = new Material(text.fontSharedMaterial);
            text.outlineWidth = 0.3f;
            text.outlineColor = new Color32(15, 12, 20, 255);
            string tag = info.hitsOthers ? "<color=#FF7A6A>! </color>" : "<color=#7CFF8A>+ </color>";
            text.text = $"{tag}{info.name.ToUpperInvariant()}\n<size=55%><color=#FFFFFF>{info.description}</color></size>";

            return root.gameObject;
        }

        private void AnimatePickups()
        {
            float now = ServerNow;
            foreach (var kvp in orbVisuals)
            {
                var v = kvp.Value;
                if (v.root == null) continue;
                var root = v.root.transform;

                // Last second before it vanishes: blink, faster and faster
                float remaining = v.expiresAt - now;
                bool visible = true;
                if (remaining < 1f)
                {
                    float urgency = 1f - Mathf.Clamp01(remaining);     // 0 -> 1 over the last second
                    v.blinkPhase += Time.deltaTime * Mathf.Lerp(4f, 16f, urgency);
                    visible = (v.blinkPhase % 1f) < 0.5f;
                }
                foreach (var r in v.renderers) if (r != null) r.enabled = visible;
                if (v.light != null) v.light.enabled = visible;

                root.Rotate(0f, 45f * Time.deltaTime, 0f, Space.World); // slow spin
                if (v.label != null && UnityEngine.Camera.main != null) // the name always faces you
                    v.label.rotation = Quaternion.LookRotation(v.label.position - UnityEngine.Camera.main.transform.position);
                if (root.childCount > 0)
                {
                    var bob = root.GetChild(0);
                    bob.localPosition = Vector3.up * Mathf.Sin(Time.time * 2.5f + kvp.Key) * 0.15f;
                    if (bob.childCount > 1) bob.GetChild(1).Rotate(60f * Time.deltaTime, 90f * Time.deltaTime, 0f, Space.Self);
                }
            }
        }
    }
}
