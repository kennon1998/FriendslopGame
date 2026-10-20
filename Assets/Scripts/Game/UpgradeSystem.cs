using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

namespace Friendslop.Game
{
    [System.Serializable]
    public class SpleefUpgrade
    {
        public string upgradeName;
        public string description;
        public UpgradeType type;
        public float value;
        public int maxStacks = 5;
        public Sprite icon;
    }

    public enum UpgradeType
    {
        MiningSpeed,
        MiningRadius,
        MiningRange,
        InstantMine,
        MoveSpeed,
        JumpHeight,
        DoubleJump,
        DashAbility,
        BlockRegen,
        Earthquake,
        Slippery,
        BigShovel,
        TinyTerror,
        WeakenBlocks,
        KnockbackDig,
        ThrowDirt,
    }

    public class UpgradeSystem : NetworkBehaviour
    {
        [Header("Available Upgrades")]
        public List<SpleefUpgrade> allUpgrades = new();

        [Header("Selection Settings")]
        public int choicesPerRound = 3;

        private Dictionary<ulong, Dictionary<UpgradeType, int>> playerUpgradeStacks = new();

        public override void OnNetworkSpawn()
        {
            if (IsServer)
            {
                PopulateDefaultUpgrades();
            }
        }

        public int GetUpgradeLevel(ulong clientId, UpgradeType type)
        {
            if (playerUpgradeStacks.TryGetValue(clientId, out var upgrades))
            {
                return upgrades.TryGetValue(type, out int stacks) ? stacks : 0;
            }
            return 0;
        }

        public float GetMiningSpeedMultiplier(ulong clientId)
        {
            int level = GetUpgradeLevel(clientId, UpgradeType.MiningSpeed);
            return 1f + (level * 0.3f);
        }

        public float GetMoveSpeedMultiplier(ulong clientId)
        {
            int level = GetUpgradeLevel(clientId, UpgradeType.MoveSpeed);
            float slippery = GetUpgradeLevel(clientId, UpgradeType.Slippery) > 0 ? 0.3f : 0f;
            return 1f + (level * 0.15f) + slippery;
        }

        public float GetJumpMultiplier(ulong clientId)
        {
            int level = GetUpgradeLevel(clientId, UpgradeType.JumpHeight);
            return 1f + (level * 0.25f);
        }

        public int GetMiningRadius(ulong clientId)
        {
            return 1 + GetUpgradeLevel(clientId, UpgradeType.MiningRadius);
        }

        public bool HasDoubleJump(ulong clientId)
        {
            return GetUpgradeLevel(clientId, UpgradeType.DoubleJump) > 0;
        }

        public bool HasDash(ulong clientId)
        {
            return GetUpgradeLevel(clientId, UpgradeType.DashAbility) > 0;
        }

        public int[] GenerateChoices(ulong clientId)
        {
            List<int> validIndices = new();

            for (int i = 0; i < allUpgrades.Count; i++)
            {
                var upgrade = allUpgrades[i];
                int currentStacks = GetUpgradeLevel(clientId, upgrade.type);
                if (currentStacks < upgrade.maxStacks)
                {
                    validIndices.Add(i);
                }
            }

            for (int i = validIndices.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (validIndices[i], validIndices[j]) = (validIndices[j], validIndices[i]);
            }

            int count = Mathf.Min(choicesPerRound, validIndices.Count);
            int[] result = new int[count];
            for (int i = 0; i < count; i++)
            {
                result[i] = validIndices[i];
            }
            return result;
        }

        [ServerRpc(RequireOwnership = false)]
        public void SelectUpgradeServerRpc(int upgradeIndex, ServerRpcParams rpcParams = default)
        {
            ulong clientId = rpcParams.Receive.SenderClientId;

            if (upgradeIndex < 0 || upgradeIndex >= allUpgrades.Count)
                return;

            var upgrade = allUpgrades[upgradeIndex];

            if (!playerUpgradeStacks.ContainsKey(clientId))
                playerUpgradeStacks[clientId] = new Dictionary<UpgradeType, int>();

            if (!playerUpgradeStacks[clientId].ContainsKey(upgrade.type))
                playerUpgradeStacks[clientId][upgrade.type] = 0;

            if (playerUpgradeStacks[clientId][upgrade.type] < upgrade.maxStacks)
            {
                playerUpgradeStacks[clientId][upgrade.type]++;
                NotifyUpgradeAppliedClientRpc(clientId, upgrade.upgradeName,
                    playerUpgradeStacks[clientId][upgrade.type]);

                Debug.Log($"[Friendslop] Player {clientId} picked: {upgrade.upgradeName} " +
                          $"(Level {playerUpgradeStacks[clientId][upgrade.type]})");
            }
        }

        [ClientRpc]
        private void NotifyUpgradeAppliedClientRpc(ulong clientId, string upgradeName, int level)
        {
            Debug.Log($"[Friendslop] Player {clientId} upgraded: {upgradeName} to level {level}");
        }

        public void ResetAllUpgrades()
        {
            playerUpgradeStacks.Clear();
        }

        private void PopulateDefaultUpgrades()
        {
            if (allUpgrades.Count > 0) return;

            allUpgrades = new List<SpleefUpgrade>
            {
                new() { upgradeName = "Sharper Edge", description = "Mine 30% faster", type = UpgradeType.MiningSpeed, value = 0.3f, maxStacks = 5 },
                new() { upgradeName = "Wide Blade", description = "Mine in a wider area", type = UpgradeType.MiningRadius, value = 1f, maxStacks = 2 },
                new() { upgradeName = "Long Handle", description = "Mine from further away", type = UpgradeType.MiningRange, value = 1f, maxStacks = 3 },
                new() { upgradeName = "Lucky Strike", description = "10% chance to instantly break", type = UpgradeType.InstantMine, value = 0.1f, maxStacks = 3 },
                new() { upgradeName = "Greased Handle", description = "Move 15% faster", type = UpgradeType.MoveSpeed, value = 0.15f, maxStacks = 5 },
                new() { upgradeName = "Spring Loaded", description = "Jump 25% higher", type = UpgradeType.JumpHeight, value = 0.25f, maxStacks = 3 },
                new() { upgradeName = "Air Scoop", description = "Double jump!", type = UpgradeType.DoubleJump, value = 1f, maxStacks = 1 },
                new() { upgradeName = "Dirt Dash", description = "Press shift to dash", type = UpgradeType.DashAbility, value = 1f, maxStacks = 1 },
                new() { upgradeName = "Trail Filler", description = "Blocks briefly regen behind you", type = UpgradeType.BlockRegen, value = 2f, maxStacks = 1 },
                new() { upgradeName = "Heavy Landing", description = "Landing shakes nearby blocks", type = UpgradeType.Earthquake, value = 1f, maxStacks = 2 },
                new() { upgradeName = "Banana Peel", description = "Move faster but slide around", type = UpgradeType.Slippery, value = 1f, maxStacks = 1 },
                new() { upgradeName = "Growth Spurt", description = "Get bigger (more power, bigger target)", type = UpgradeType.BigShovel, value = 0.2f, maxStacks = 3 },
                new() { upgradeName = "Shrink Ray", description = "Get smaller (nimble but weaker)", type = UpgradeType.TinyTerror, value = 0.15f, maxStacks = 3 },
                new() { upgradeName = "Corrosive", description = "Blocks near you slowly weaken", type = UpgradeType.WeakenBlocks, value = 1f, maxStacks = 2 },
                new() { upgradeName = "Shockwave Dig", description = "Breaking blocks pushes players away", type = UpgradeType.KnockbackDig, value = 5f, maxStacks = 2 },
                new() { upgradeName = "Dirt Chucker", description = "Fling dirt at other players", type = UpgradeType.ThrowDirt, value = 1f, maxStacks = 1 },
            };
        }
    }
}
