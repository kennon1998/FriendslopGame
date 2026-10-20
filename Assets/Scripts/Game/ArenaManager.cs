using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

namespace Friendslop.Game
{
    // The single power-up orb on the map (id 0 = none)
    public struct PickupState : INetworkSerializeByMemcpy, System.IEquatable<PickupState>
    {
        public int id;
        public int type;
        public Vector3 position;
        public bool Exists => id != 0;
        public PowerUpType Type => (PowerUpType)type;
        public bool Equals(PickupState other) => id == other.id && type == other.type && position == other.position;
    }

    public class ArenaManager : NetworkBehaviour
    {
        // Field names changed when the arena grew to 20x20x3, so values saved in older
        // scenes (15x15x1) are ignored and these defaults apply without re-running setup.
        [Header("Arena Settings")]
        public int gridWidth = 20;
        public int gridDepth = 20;
        [Tooltip("Stacked floors; dig through one and you drop to the next")]
        public int floors = 3;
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
        [Tooltip("World units one copy of the wall texture covers")]
        public float wallTextureTileSize = 4f;

        [Header("Power Ups")]
        [Tooltip("Random delay before the next orb appears (after round start or a grab)")]
        public float minSpawnDelay = 6f;
        public float maxSpawnDelay = 18f;
        [Tooltip("How close (body center to orb) counts as touching it")]
        public float pickupRadius = 0.9f;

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
        public float KillPlaneY => -(floors - 1) * floorGap - blockHeight / 2f - 4f;
        // A little above the kill plane: the camera switches to spectating here
        public float SpectateBelowY => -(floors - 1) * floorGap - blockHeight / 2f - 1.5f;
        public float TopSurfaceY => blockHeight / 2f;

        private List<BreakableBlock> allBlocks = new();
        private int totalBlocks;
        private int brokenBlocks;
        private Material[] blockMaterials;
        private GameManager gameManager;
        private float nextSpawnAt = -1f;
        private int nextPickupId;
        private GameObject orbVisual;
        private int orbVisualId;
        private Transform wallRoot;

        // Which texture set this round uses; synced so every peer re-skins the same way
        private NetworkVariable<int> level = new(0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private NetworkVariable<PickupState> currentPowerUp = new(default,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        private void Awake()
        {
            Instance = this;
        }

        public override void OnNetworkSpawn()
        {
            level.OnValueChanged += (prev, curr) => RefreshBlockAppearance();
            currentPowerUp.OnValueChanged += (prev, curr) => RefreshPickupVisuals();

            BuildWalls(); // local scenery, identical on every peer
            PlaceDeathZone();
            RefreshPickupVisuals();

            if (IsServer)
            {
                GenerateArena();
            }
        }

        public override void OnNetworkDespawn()
        {
            if (orbVisual != null) Destroy(orbVisual);
            orbVisual = null;
        }

        private void Update()
        {
            AnimatePickups();

            if (!IsServer || !IsSpawned) return;
            if (gameManager == null) gameManager = FindAnyObjectByType<GameManager>();
            if (gameManager == null || gameManager.CurrentState != GameState.Playing) return;

            // Only one orb at a time; the next waits a fresh random delay after each grab
            if (currentPowerUp.Value.Exists) return;
            if (nextSpawnAt < 0f) ScheduleNextPowerUp();
            if (Time.time >= nextSpawnAt) SpawnPowerUp();
        }

        private void ScheduleNextPowerUp()
        {
            nextSpawnAt = Time.time + Random.Range(minSpawnDelay, maxSpawnDelay);
        }

        // ===================== Blocks =====================

        public void GenerateArena()
        {
            ClearArena();
            brokenBlocks = 0;

            float startX = -(gridWidth * blockSize) / 2f;
            float startZ = -(gridDepth * blockSize) / 2f;

            for (int floor = 0; floor < floors; floor++)
            {
                float y = floor * -floorGap;

                for (int x = 0; x < gridWidth; x++)
                {
                    for (int z = 0; z < gridDepth; z++)
                    {
                        Vector3 position = new Vector3(
                            startX + x * blockSize + blockSize / 2f,
                            y,
                            startZ + z * blockSize + blockSize / 2f
                        );

                        GameObject blockObj = CreateBlock(position);
                        allBlocks.Add(blockObj.GetComponent<BreakableBlock>());
                        blockObj.GetComponent<NetworkObject>().Spawn();
                    }
                }
            }

            totalBlocks = allBlocks.Count;

            var mats = GetMaterials();
            Debug.Log($"[Friendslop] Arena: {gridWidth}x{gridDepth} x {floors} floors = {totalBlocks} blocks, " +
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

        // Deterministic from position so clients can color blocks without it being synced.
        // With textures this is just a subtle checker tint; without, the old flat layer colors.
        public Color GetBlockColor(Vector3 position)
        {
            int ix = Mathf.FloorToInt(position.x);
            int iz = Mathf.FloorToInt(position.z);
            bool even = ((ix + iz) & 1) == 0;

            if (GetMaterials().Length > 0)
                return even ? Color.white : new Color(0.88f, 0.88f, 0.88f);

            return layerColors[LayerOf(position) % layerColors.Length] * (even ? 1f : 0.85f);
        }

        // Texture rotates each level (round); each floor is offset so they never match
        public Material GetBlockMaterial(Vector3 position)
        {
            var materials = GetMaterials();
            if (materials.Length == 0) return null;
            int index = (level.Value + LayerOf(position)) % materials.Length;
            return materials[index];
        }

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
            for (int i = 0; i < albedos.Count; i++)
            {
                var mat = template != null ? new Material(template) : new Material(Shader.Find("Standard"));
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
                blockMaterials[i] = mat;
            }
            return blockMaterials;
        }

        private void RefreshBlockAppearance()
        {
            foreach (var block in FindObjectsByType<BreakableBlock>(FindObjectsSortMode.None))
                block.ApplyAppearance();
        }

        public void OnBlockBroken()
        {
            brokenBlocks++;
        }

        public void ResetArena()
        {
            brokenBlocks = 0;
            foreach (var block in allBlocks)
            {
                if (block != null)
                    block.ResetBlock();
            }

            if (IsServer)
            {
                currentPowerUp.Value = default;
                ScheduleNextPowerUp(); // counts from the round start (includes the countdown)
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
        }

        // ===================== Box and kill plane =====================

        private void PlaceDeathZone()
        {
            float size = Mathf.Max(gridWidth, gridDepth) * blockSize + 40f;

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

        private void BuildWalls()
        {
            if (wallRoot != null) return;
            wallRoot = new GameObject("ArenaWalls").transform;

            var template = Resources.Load<Material>("Materials/WallTemplate");
            var material = template != null ? new Material(template) : new Material(Shader.Find("Standard")) { color = new Color(0.82f, 0.82f, 0.85f) };
            var texture = string.IsNullOrEmpty(wallTextureResource) ? null : Resources.Load<Texture2D>(wallTextureResource);
            if (texture != null)
            {
                material.mainTexture = texture;
                material.color = Color.white;
            }

            float halfW = gridWidth * blockSize / 2f;
            float halfD = gridDepth * blockSize / 2f;
            float bottom = KillPlaneY - 2f;
            float top = TopSurfaceY + wallHeightAboveTop;
            float height = top - bottom;
            float midY = (top + bottom) / 2f;
            float t = wallThickness;

            // Inner faces line up exactly with the arena edge, so there's no gap to slip down
            Wall("Wall_North", new Vector3(0f, midY, halfD + t / 2f), new Vector3(gridWidth * blockSize + 2f * t, height, t), material, texture);
            Wall("Wall_South", new Vector3(0f, midY, -halfD - t / 2f), new Vector3(gridWidth * blockSize + 2f * t, height, t), material, texture);
            Wall("Wall_East", new Vector3(halfW + t / 2f, midY, 0f), new Vector3(t, height, gridDepth * blockSize), material, texture);
            Wall("Wall_West", new Vector3(-halfW - t / 2f, midY, 0f), new Vector3(t, height, gridDepth * blockSize), material, texture);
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
            if (texture != null)
            {
                // Tile by world size so the texture isn't stretched across a 20m wall
                float along = Mathf.Max(size.x, size.z);
                mat.mainTextureScale = new Vector2(along / wallTextureTileSize, size.y / wallTextureTileSize);
            }
            r.sharedMaterial = mat;
        }

        // ===================== Power ups =====================

        private void SpawnPowerUp()
        {
            // Float above a random intact block, on any floor
            for (int attempt = 0; attempt < 30; attempt++)
            {
                var block = allBlocks[Random.Range(0, allBlocks.Count)];
                if (block == null || block.IsBroken) continue;

                var type = PowerUps.All[Random.Range(0, PowerUps.All.Length)];
                Vector3 pos = block.transform.position + Vector3.up * (blockHeight / 2f + 0.8f);
                currentPowerUp.Value = new PickupState { id = ++nextPickupId, type = (int)type, position = pos };
                Debug.Log($"[Friendslop] Power up spawned: {PowerUps.Get(type).name}");
                return;
            }
            ScheduleNextPowerUp(); // nowhere to put it right now; try again later
        }

        // Called by the owning client when it touches the orb; server validates and applies it
        [ServerRpc(RequireOwnership = false)]
        public void ClaimPickupServerRpc(int pickupId, ServerRpcParams rpcParams = default)
        {
            var orb = currentPowerUp.Value;
            if (!orb.Exists || orb.id != pickupId) return; // someone else got it first

            ulong sender = rpcParams.Receive.SenderClientId;
            if (!NetworkManager.ConnectedClients.TryGetValue(sender, out var client) || client.PlayerObject == null)
                return;

            // The claimer must actually be near it (generous for latency)
            var grabber = client.PlayerObject.GetComponent<Player.ShovelController>();
            Vector3 body = client.PlayerObject.transform.position + Vector3.up * 0.6f;
            if (grabber == null || Vector3.Distance(body, orb.position) > pickupRadius + 2f)
                return;

            currentPowerUp.Value = default;
            ScheduleNextPowerUp();

            var type = orb.Type;
            var info = PowerUps.Get(type);
            grabber.ApplyPowerUpOnServer(type, info.duration);
            PowerUpGrabbedClientRpc(sender, (int)type);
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

        // Owner-side: the id of the orb if this body position is touching it, or -1
        public int FindTouchedPickup(Vector3 bodyCenter)
        {
            var orb = currentPowerUp.Value;
            if (orb.Exists && Vector3.Distance(bodyCenter, orb.position) <= pickupRadius)
                return orb.id;
            return -1;
        }

        private void RefreshPickupVisuals()
        {
            var orb = currentPowerUp.Value;
            if (orbVisual != null && (!orb.Exists || orb.id != orbVisualId))
            {
                Destroy(orbVisual);
                orbVisual = null;
            }
            if (orb.Exists && orbVisual == null)
            {
                orbVisual = CreatePickupVisual(orb.position, orb.Type);
                orbVisualId = orb.id;
            }
        }

        private GameObject CreatePickupVisual(Vector3 position, PowerUpType type)
        {
            var info = PowerUps.Get(type);
            var template = Resources.Load<Material>("Materials/PickupGlass");
            var shellMat = template != null ? new Material(template) : new Material(Shader.Find("Standard"));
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
            shell.transform.localScale = Vector3.one * 0.65f;
            shell.GetComponent<Renderer>().sharedMaterial = shellMat;

            var core = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(core.GetComponent<Collider>());
            core.transform.SetParent(bob, false);
            core.transform.localScale = Vector3.one * 0.24f;
            core.transform.localRotation = Quaternion.Euler(45f, 0f, 45f);
            core.GetComponent<Renderer>().sharedMaterial = coreMat;

            // A soft colored light so it reads from across the arena
            var light = root.gameObject.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = info.color;
            light.range = 3f;
            light.intensity = 1.5f;

            return root.gameObject;
        }

        private void AnimatePickups()
        {
            if (orbVisual == null) return;
            var root = orbVisual.transform;
            root.Rotate(0f, 45f * Time.deltaTime, 0f, Space.World); // slow spin
            if (root.childCount > 0)
            {
                var bob = root.GetChild(0);
                bob.localPosition = Vector3.up * Mathf.Sin(Time.time * 2.5f) * 0.15f;
                if (bob.childCount > 1) bob.GetChild(1).Rotate(60f * Time.deltaTime, 90f * Time.deltaTime, 0f, Space.Self);
            }
        }
    }
}
