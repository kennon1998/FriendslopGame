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

        private List<BreakableBlock> allBlocks = new();
        private int totalBlocks;
        private int brokenBlocks;

        public override void OnNetworkSpawn()
        {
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
                block.transform.localScale = new Vector3(blockSize * 0.95f, 0.3f, blockSize * 0.95f);

                if (block.GetComponent<NetworkObject>() == null)
                    block.AddComponent<NetworkObject>();
                if (block.GetComponent<BreakableBlock>() == null)
                    block.AddComponent<BreakableBlock>();
            }

            // Color is applied by BreakableBlock.OnNetworkSpawn on every peer via GetBlockColor
            block.layer = LayerMask.NameToLayer("Default");

            return block;
        }

        // Deterministic from position so clients can color blocks without it being synced
        public Color GetBlockColor(Vector3 position)
        {
            int layer = Mathf.Clamp(Mathf.RoundToInt(-position.y / layerGap), 0, int.MaxValue);
            Color color = layerColors[layer % layerColors.Length];
            int ix = Mathf.FloorToInt(position.x);
            int iz = Mathf.FloorToInt(position.z);
            float shade = ((ix + iz) & 1) == 0 ? 1f : 0.85f;
            return color * shade;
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
