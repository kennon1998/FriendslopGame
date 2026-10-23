using UnityEngine;
using Friendslop.Common;
using Unity.Netcode;
using System.Collections.Generic;

namespace Friendslop.Game
{
    // A coin sitting on top of a block
    public struct CoinState : INetworkSerializeByMemcpy, System.IEquatable<CoinState>
    {
        public int id;
        public ulong blockId; // NetworkObjectId of the block it sits on
        public Vector3 position;
        public bool Equals(CoinState other) => id == other.id && blockId == other.blockId && position == other.position;
    }

    // Coins: the server scatters them over every floor at round start (more on the riskier top
    // floors). They stay all round; if a coin's block breaks, it falls and is lost. The owner's
    // machine notices touching one and asks for it; the server checks and pays out (UpgradeSystem).
    public partial class ArenaManager
    {
        [Header("Coins")]
        [Tooltip("Coins on the top floor each round; floors below scale evenly down to the bottom count")]
        // (Renamed when lowered from 15/5 so old scene values can't stick)
        public int coinsOnTopFloor = 8;
        public int coinsOnBottomFloor = 3;
        [Tooltip("How close (body center to coin) counts as touching it")]
        public float coinTouchRadius = 0.8f;
        [Tooltip("Coin center height above the block's top face")]
        public float coinHover = 0.4f;

        private NetworkList<CoinState> coins; // created in Awake
        private int nextCoinId;

        private class CoinVisual
        {
            public GameObject root;
            public Transform spin;
            public ulong blockId;
            public BreakableBlock block;
            public Vector3 basePosition;
            public bool leaving;          // falling or flying to whoever grabbed it
            public float leftAt;
            public Player.ShovelController collector;
            public Vector3 velocity;
            public float orphanedAt = -1f; // gone from the list, waiting a moment for the reason
        }
        private readonly Dictionary<int, CoinVisual> coinVisuals = new();
        private readonly List<int> coinScratch = new();
        private Material coinMaterial, coinFaceMaterial;

        public int CoinsOnFloor(int floor)
        {
            if (floorCount <= 1) return coinsOnTopFloor;
            float t = Mathf.Clamp01(floor / (float)(floorCount - 1));
            return Mathf.RoundToInt(Mathf.Lerp(coinsOnTopFloor, coinsOnBottomFloor, t));
        }

        // ===================== Server =====================

        // Round start: a fresh set on random intact blocks (blocks are stored floor by floor)
        public void SpawnCoins()
        {
            if (!IsServer) return;
            coins.Clear();
            // (Not called at the moment: coins only come from mining and the catch-up bonus)
            var cells = new List<BreakableBlock>();
            int total = 0;
            for (int floor = 0; floor < floorCount; floor++)
            {
                if (floor >= floorBlocks.Count) break;
                cells.Clear();
                cells.AddRange(floorBlocks[floor]);

                int placed = 0, want = CoinsOnFloor(floor);
                while (placed < want && cells.Count > 0)
                {
                    int pick = Random.Range(0, cells.Count);
                    var block = cells[pick];
                    cells[pick] = cells[cells.Count - 1];
                    cells.RemoveAt(cells.Count - 1);
                    if (block == null || block.IsBroken) continue;

                    coins.Add(new CoinState
                    {
                        id = ++nextCoinId,
                        blockId = block.NetworkObjectId,
                        position = block.transform.position + Vector3.up * (blockHeight / 2f + coinHover),
                    });
                    placed++;
                }
                total += placed;
            }
            Debug.Log($"[Friendslop] {total} coins scattered ({CoinsOnFloor(0)} on top, {CoinsOnFloor(floorCount - 1)} on the bottom floor)");
        }

        private void DropCoinsOn(BreakableBlock block)
        {
            if (!IsServer || block == null || !IsSpawned) return;
            ulong blockId = block.NetworkObjectId;
            for (int i = coins.Count - 1; i >= 0; i--)
            {
                if (coins[i].blockId != blockId) continue;
                int coinId = coins[i].id;
                coins.RemoveAt(i);
                CoinGoneClientRpc(coinId, ulong.MaxValue);
            }
        }

        private int IndexOfCoin(int coinId)
        {
            for (int i = 0; i < coins.Count; i++)
                if (coins[i].id == coinId) return i;
            return -1;
        }

        // The owning client says it touched a coin; the server checks the round, the player and the distance
        [ServerRpc(RequireOwnership = false)]
        public void ClaimCoinServerRpc(int coinId, ServerRpcParams rpcParams = default)
        {
            if (gameManager == null || !gameManager.DiggingAllowed) return; // live rounds only
            ulong sender = rpcParams.Receive.SenderClientId;
            if (!gameManager.IsPlayerAlive(sender)) return;
            int index = IndexOfCoin(coinId);
            if (index < 0) return; // someone else got it first, or its block broke
            if (!NetworkManager.ConnectedClients.TryGetValue(sender, out var client) || client.PlayerObject == null) return;

            var upgrades = UpgradeSystem.Instance;
            float reach = upgrades != null ? upgrades.GetCoinPickupRadius(sender, coinTouchRadius) : coinTouchRadius;
            var cat = client.PlayerObject.GetComponent<Player.ShovelController>(); // its newest position, not the delayed on-screen one
            Vector3 body = (cat != null ? cat.LatestPosition : client.PlayerObject.transform.position) + Vector3.up * 0.6f;
            if (Vector3.Distance(body, coins[index].position) > reach + 2f) return; // generous for latency

            coins.RemoveAt(index);
            CoinGoneClientRpc(coinId, sender);
            upgrades?.AddCoins(sender, 1, isBonus: false);
        }

        // Owner side: a coin within reach of this body position that we haven't already asked for, or -1
        public int FindCoinInReach(Vector3 bodyCenter, float reach, ICollection<int> alreadyClaimed)
        {
            if (!IsSpawned) return -1;
            float best = reach * reach;
            int found = -1;
            for (int i = 0; i < coins.Count; i++)
            {
                var coin = coins[i];
                if (alreadyClaimed.Contains(coin.id)) continue;
                float d = (coin.position - bodyCenter).sqrMagnitude;
                if (d <= best) { best = d; found = coin.id; }
            }
            return found;
        }

        // ===================== Visuals, every peer =====================

        // Why a coin left: grabbed (collector) or its block broke (ulong.MaxValue)
        [ClientRpc]
        private void CoinGoneClientRpc(int coinId, ulong collectorId)
        {
            if (!coinVisuals.TryGetValue(coinId, out var v) || v.leaving) return;
            Player.ShovelController collector = null;
            if (collectorId != ulong.MaxValue)
                foreach (var p in Player.ShovelController.All)
                    if (p != null && p.PlayerId == collectorId) collector = p;
            StartCoinLeaving(v, collector, collectorId == ulong.MaxValue);
        }

        private void StartCoinLeaving(CoinVisual v, Player.ShovelController collector, bool falling)
        {
            v.leaving = true;
            v.leftAt = Time.time;
            v.collector = falling ? null : collector;
            v.velocity = new Vector3(Random.Range(-0.6f, 0.6f), 1.5f, Random.Range(-0.6f, 0.6f));
            if (v.root == null) return;

            if (falling)
                Audio.SoundFx.PlayAt(Audio.Sound.CoinLost, v.root.transform.position, 0.5f);
            else if (collector == null || !collector.IsMine) // the collector hears it in 2D from UpgradeSystem
                Audio.SoundFx.PlayAt(Audio.Sound.CoinPickup, v.root.transform.position, 0.45f);
        }

        private void RefreshCoinVisuals()
        {
            if (coins == null) return;
            coinScratch.Clear();
            for (int i = 0; i < coins.Count; i++)
            {
                var coin = coins[i];
                coinScratch.Add(coin.id);
                if (coinVisuals.ContainsKey(coin.id)) continue;
                coinVisuals[coin.id] = new CoinVisual
                {
                    root = CreateCoinVisual(coin.position, out var spin),
                    spin = spin,
                    blockId = coin.blockId,
                    basePosition = coin.position,
                };
            }

            // Removed from the list: the reason (grab or fall) arrives by RPC, possibly a moment later
            foreach (var kvp in coinVisuals)
                if (!coinScratch.Contains(kvp.Key) && !kvp.Value.leaving && kvp.Value.orphanedAt < 0f)
                    kvp.Value.orphanedAt = Time.unscaledTime;
        }

        private void ClearCoinVisuals()
        {
            foreach (var v in coinVisuals.Values)
                if (v.root != null) Destroy(v.root);
            coinVisuals.Clear();
        }

        private void AnimateCoins()
        {
            if (coinVisuals.Count == 0) return;
            coinScratch.Clear();
            foreach (var kvp in coinVisuals)
            {
                var v = kvp.Value;
                if (v.root == null) { coinScratch.Add(kvp.Key); continue; }
                var root = v.root.transform;

                if (v.leaving)
                {
                    if (AnimateLeavingCoin(v)) { Destroy(v.root); coinScratch.Add(kvp.Key); }
                    continue;
                }

                // Gone with no reason given (round reset): just remove it
                if (v.orphanedAt >= 0f && Time.unscaledTime - v.orphanedAt > 0.4f)
                {
                    Destroy(v.root);
                    coinScratch.Add(kvp.Key);
                    continue;
                }

                // Its block broke on this screen (may beat the server's message): start falling now
                if (v.block == null && NetworkManager != null && NetworkManager.SpawnManager != null &&
                    NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(v.blockId, out var obj))
                    v.block = obj.GetComponent<BreakableBlock>();
                if (v.block != null && v.block.IsBroken)
                {
                    StartCoinLeaving(v, null, falling: true);
                    continue;
                }

                root.position = v.basePosition + Vector3.up * (Mathf.Sin(Time.time * 2.2f + kvp.Key) * 0.06f);
                v.spin.Rotate(0f, 150f * Time.deltaTime, 0f, Space.World);
            }
            foreach (int id in coinScratch) coinVisuals.Remove(id);
        }

        // Returns true when the animation is over
        private bool AnimateLeavingCoin(CoinVisual v)
        {
            var root = v.root.transform;
            float t = Time.time - v.leftAt;

            if (v.collector != null)
            {
                // Zips into whoever grabbed it, shrinking
                const float zip = 0.18f;
                float k = Mathf.Clamp01(t / zip);
                Vector3 target = v.collector.transform.position + Vector3.up * 0.6f;
                root.position = Vector3.Lerp(root.position, target, k);
                root.localScale = Vector3.one * Mathf.Lerp(1f, 0.2f, k);
                v.spin.Rotate(0f, 900f * Time.deltaTime, 0f, Space.World);
                return t >= zip;
            }

            // Falls with its block, tumbling
            v.velocity += Physics.gravity * Time.deltaTime;
            root.position += v.velocity * Time.deltaTime;
            v.spin.Rotate(300f * Time.deltaTime, 500f * Time.deltaTime, 0f, Space.World);
            root.localScale = Vector3.one * Mathf.Lerp(1f, 0.4f, Mathf.Clamp01((t - 0.6f) / 0.6f));
            return t >= 1.2f;
        }

        // Small spinning gold coin: a disc with a darker raised face, standing on its edge
        private GameObject CreateCoinVisual(Vector3 position, out Transform spin)
        {
            if (coinMaterial == null)
            {
                var glowTemplate = Resources.Load<Material>("Materials/GlowTemplate");
                coinMaterial = MaterialFactory.FromTemplate(glowTemplate);
                coinMaterial.color = new Color(1f, 0.78f, 0.15f);
                coinMaterial.SetColor("_EmissionColor", new Color(1f, 0.65f, 0.1f) * 0.55f); // readable on dim lower floors
                coinMaterial.SetFloat("_Metallic", 0.6f);
                coinMaterial.SetFloat("_Glossiness", 0.8f);
                coinFaceMaterial = new Material(coinMaterial) { color = new Color(0.9f, 0.6f, 0.08f) };
                coinFaceMaterial.SetColor("_EmissionColor", new Color(1f, 0.55f, 0.05f) * 0.35f);
            }

            var root = new GameObject("Coin").transform;
            root.position = position;
            spin = new GameObject("Spin").transform;
            spin.SetParent(root, false);

            // Cylinders are 2 units tall along Y; tip them onto their edge
            var rim = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            DestroyImmediate(rim.GetComponent<Collider>()); // never there for a physics step
            rim.transform.SetParent(spin, false);
            rim.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            rim.transform.localScale = new Vector3(0.42f, 0.035f, 0.42f);
            rim.GetComponent<Renderer>().sharedMaterial = coinMaterial;

            var face = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            DestroyImmediate(face.GetComponent<Collider>());
            face.transform.SetParent(spin, false);
            face.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            face.transform.localScale = new Vector3(0.28f, 0.045f, 0.28f);
            face.GetComponent<Renderer>().sharedMaterial = coinFaceMaterial;

            return root.gameObject;
        }
    }
}
