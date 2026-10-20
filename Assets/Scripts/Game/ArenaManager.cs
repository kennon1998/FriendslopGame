using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

namespace Friendslop.Game
{
    public class ArenaManager : NetworkBehaviour
    {
        [Header("Arena Settings")]
        public int arenaWidth = 15;
        public int arenaDepth = 15;
        public int layers = 1;
        public float layerGap = 5f;
        public float blockSize = 1f;
        [Tooltip("Block height; 1 = full Minecraft-style cube")]
        public float blockHeight = 1f;
        [Tooltip("Small gap between blocks so the grid reads clearly")]
        public float blockGap = 0.02f;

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

        private List<BreakableBlock> allBlocks = new();
        private int totalBlocks;
        private int brokenBlocks;
        private Material[] blockMaterials;

        // Which texture set this round uses; synced so every peer re-skins the same way
        private NetworkVariable<int> level = new(0,
            NetworkVariableReadPermission.Everyone,
            NetworkVariableWritePermission.Server);

        public override void OnNetworkSpawn()
        {
            level.OnValueChanged += (prev, curr) => RefreshBlockAppearance();

            if (IsServer)
            {
                GenerateArena();
            }
        }

        public void GenerateArena()
        {
            ClearArena();
            brokenBlocks = 0;

            float startX = -(arenaWidth * blockSize) / 2f;
            float startZ = -(arenaDepth * blockSize) / 2f;

            for (int layer = 0; layer < layers; layer++)
            {
                float y = layer * -layerGap;
                Color layerColor = layerColors[layer % layerColors.Length];

                for (int x = 0; x < arenaWidth; x++)
                {
                    for (int z = 0; z < arenaDepth; z++)
                    {
                        Vector3 position = new Vector3(
                            startX + x * blockSize + blockSize / 2f,
                            y,
                            startZ + z * blockSize + blockSize / 2f
                        );

                        GameObject blockObj = CreateBlock(position, layerColor, layer);
                        var block = blockObj.GetComponent<BreakableBlock>();
                        allBlocks.Add(block);

                        blockObj.GetComponent<NetworkObject>().Spawn();
                    }
                }
            }

            totalBlocks = allBlocks.Count;
            CreateDeathZone(layers);

            var mats = GetMaterials();
            Debug.Log($"[Friendslop] Arena: {totalBlocks} blocks, top surface at y={blockHeight / 2f:0.##}, " +
                      $"{mats.Length} block textures loaded from Resources/{textureFolder}" +
                      (mats.Length > 0 ? $" (round texture: {GetBlockMaterial(Vector3.zero).name})" : ""));
        }

        private GameObject CreateBlock(Vector3 position, Color color, int layer)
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
            Mathf.Clamp(Mathf.RoundToInt(-position.y / layerGap), 0, int.MaxValue);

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

        // Texture rotates each level (round); extra layers are offset so they never match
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
            Debug.Log($"[Friendslop] Level {level.Value}: block texture {(mat != null ? mat.name : "none (flat colors)")}");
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

            blockMaterials = new Material[albedos.Count];
            for (int i = 0; i < albedos.Count; i++)
            {
                var mat = new Material(Shader.Find("Standard")) { name = albedos[i].name.Replace("_albedo", "") };
                mat.mainTexture = albedos[i];
                mat.SetFloat("_Glossiness", 0.1f);

                string prefix = albedos[i].name.Substring(0, albedos[i].name.Length - "_albedo".Length);
                var normal = Resources.Load<Texture2D>($"{textureFolder}/{prefix}_normal");
                if (normal != null)
                {
                    mat.SetTexture("_BumpMap", normal);
                    mat.EnableKeyword("_NORMALMAP");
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

        private void CreateDeathZone(int layerCount)
        {
            if (deathZone != null) return;

            GameObject zone = new GameObject("DeathZone");
            zone.tag = "DeathZone";
            zone.transform.position = new Vector3(0f, -layerCount * layerGap - 3f, 0f);

            var collider = zone.AddComponent<BoxCollider>();
            collider.isTrigger = true;
            collider.size = new Vector3(arenaWidth * blockSize + 20f, 1f, arenaDepth * blockSize + 20f);

            deathZone = zone.transform;
        }

        public void OnBlockBroken()
        {
            brokenBlocks++;

            float breakPercent = (float)brokenBlocks / totalBlocks;
            if (breakPercent > 0.75f)
            {
                // Panic mode placeholder
            }
        }

        public void ResetArena()
        {
            brokenBlocks = 0;
            foreach (var block in allBlocks)
            {
                if (block != null)
                {
                    block.ResetBlock();
                }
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
    }
}
