using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

namespace Friendslop.Game
{
    public enum UpgradeCategory
    {
        Mining,
        Movement,
        Utility,
        Sabotage,
        Weapon,   // one at a time, lasts the next round only
    }

    public static class UpgradeCategories
    {
        // Each category's color, shared by the shop cards, the 3D shop and the card art
        public static Color ColorOf(UpgradeCategory category) => category switch
        {
            UpgradeCategory.Mining => new Color(0.95f, 0.7f, 0.2f),
            UpgradeCategory.Movement => new Color(0.35f, 0.6f, 1f),
            UpgradeCategory.Utility => new Color(0.4f, 0.82f, 0.45f),
            UpgradeCategory.Sabotage => new Color(0.92f, 0.32f, 0.3f),
            UpgradeCategory.Weapon => new Color(0.68f, 0.45f, 1f),
            _ => Color.gray,
        };
    }

    public enum UpgradeType
    {
        JumpHeight,
        MoveSpeed,
        DigSpeed,
        DigRadius,
        FeatherFall,
        DecayResist,
        CoinMagnet,
        GhostStep,
        Earthquake,
        BlindToss,
        IcePatch,
        GolfClub,   // weapon: launch a cat (value = launch speed)
        Sword,      // weapon: stun a cat (value = stun seconds)
        ExtraLife,  // falling out puts you back on the top floor once (used up; buy another)
    }

    [System.Serializable]
    public class SpleefUpgrade
    {
        public string upgradeName;
        public string description;
        public UpgradeType type;
        public UpgradeCategory category;
        [Tooltip("Strength per stack (unit depends on the upgrade, see its accessor)")]
        public float value;
        public int cost = 4;
        [Tooltip("Each stack you already own adds this much to the next one's price")]
        public int costPerStack = 2;
        [Tooltip("1 = one-time buy")]
        public int maxStacks = 5;
        [Tooltip("Short text icon on the shop card")]
        public string icon = "?";

        public bool IsSabotage => category == UpgradeCategory.Sabotage;
        public bool IsWeapon => category == UpgradeCategory.Weapon;

        // Price of the next stack when you already own `owned`
        public int PriceAt(int owned) => cost + costPerStack * Mathf.Max(0, owned);
    }

    // One upgrade a player owns. Synced to everyone: the owner moves with it, others draw it.
    public struct UpgradeStack : INetworkSerializeByMemcpy, System.IEquatable<UpgradeStack>
    {
        public ulong clientId;
        public int type;
        public int stacks;
        public bool usedThisRound; // activated ones (Ghost Step, sabotage) work once per round
        public UpgradeType Type => (UpgradeType)type;
        public bool Equals(UpgradeStack other) =>
            clientId == other.clientId && type == other.type && stacks == other.stacks && usedThisRound == other.usedThisRound;
    }

    public struct Wallet : INetworkSerializeByMemcpy, System.IEquatable<Wallet>
    {
        public ulong clientId;
        public int coins;
        public int roundPickups; // coins mined this round (shop summary)
        public int roundBonus;   // catch-up coins from this round
        public bool shopDone;
        public bool Equals(Wallet other) =>
            clientId == other.clientId && coins == other.coins && roundPickups == other.roundPickups &&
            roundBonus == other.roundBonus && shopDone == other.shopDone;
    }

    // Coins, the between-rounds shop and the upgrades it sells. Server-authoritative: clients only
    // ask (buy, done, use ability) and every rule is checked here. Upgrades last for one match.
    public partial class UpgradeSystem : NetworkBehaviour
    {
        // (Renamed from allUpgrades when the pick-3 cards became the coin shop, so old scene data can't stick)
        [Header("Shop Items")]
        public List<SpleefUpgrade> shopItems = new();

        [Header("Shop")]
        public int minOffers = 3;
        public int maxOffers = 4;

        // No cap on saved-up coins. (Bonus fields renamed when lowered from 10/2 so old scene values can't stick)
        [Header("Coins")]
        [Tooltip("Catch-up bonus for the first cat out each round...")]
        public int firstOutBonusCoins = 6;
        [Tooltip("...sliding down to this for the last one out before the winner (the winner gets none)")]
        public int lastOutBonusCoins = 1;
        [Tooltip("Blocks you dig per coin earned (decayed blocks don't count)")]
        public int blocksPerMinedCoin = 10;

        public static UpgradeSystem Instance { get; private set; }

        private NetworkList<UpgradeStack> stacks;
        private NetworkList<Wallet> wallets;
        private GameManager gameManager;

        // Server: what each player was offered in the current shop; purchases must come from here
        private readonly Dictionary<ulong, int[]> serverOffers = new();

        // This machine's offers, sent privately when the shop opens (indices into shopItems)
        public int[] LocalOffers { get; private set; } = System.Array.Empty<int>();

        // Local player only: drive the HUD pops, sounds and the shopkeeper's lines
        public event System.Action OnShopOpened;
        public event System.Action<int, bool, string> OnPurchaseResult; // item index, ok, reason
        public event System.Action<int, bool> OnCoinsAwarded;           // amount, isBonus

        private void Awake()
        {
            Instance = this;
            stacks = new NetworkList<UpgradeStack>();
            wallets = new NetworkList<Wallet>();
            PopulateDefaultUpgrades(); // every peer: clients need names, costs and values too
        }

        public override void OnDestroy()
        {
            if (Instance == this) Instance = null;
            base.OnDestroy();
        }

        public override void OnNetworkDespawn()
        {
            ClearAbilityState();
        }

        private void Update()
        {
            if (IsServer && IsSpawned) UpdateAbilitiesOnServer();
            AnimateAbilityVisuals();
        }

        private GameManager Game
        {
            get
            {
                if (gameManager == null) gameManager = GameManager.Instance;
                return gameManager;
            }
        }

        // ===================== Lookups (any peer) =====================

        public SpleefUpgrade Item(UpgradeType type)
        {
            foreach (var item in shopItems)
                if (item.type == type) return item;
            return null;
        }

        private float ValueOf(UpgradeType type) => Item(type)?.value ?? 0f;

        private int StackIndex(ulong clientId, UpgradeType type)
        {
            if (!IsSpawned) return -1;
            for (int i = 0; i < stacks.Count; i++)
                if (stacks[i].clientId == clientId && stacks[i].type == (int)type) return i;
            return -1;
        }

        public int GetUpgradeLevel(ulong clientId, UpgradeType type)
        {
            int i = StackIndex(clientId, type);
            return i >= 0 ? stacks[i].stacks : 0;
        }

        // Jump is an impulse and height grows with its square, so +15% height = sqrt(1.15) force
        public float GetJumpForceMultiplier(ulong clientId) =>
            Mathf.Sqrt(1f + ValueOf(UpgradeType.JumpHeight) * GetUpgradeLevel(clientId, UpgradeType.JumpHeight));

        public float GetMoveSpeedMultiplier(ulong clientId) =>
            1f + ValueOf(UpgradeType.MoveSpeed) * GetUpgradeLevel(clientId, UpgradeType.MoveSpeed);

        // Divides the shovel's dig cooldown
        public float GetDigSpeedMultiplier(ulong clientId) =>
            1f + ValueOf(UpgradeType.DigSpeed) * GetUpgradeLevel(clientId, UpgradeType.DigSpeed);

        // Dig Radius: extra blocks broken per dig (1 stack = 2 blocks per dig in total)
        public int GetExtraDigBlocks(ulong clientId) =>
            Mathf.RoundToInt(ValueOf(UpgradeType.DigRadius)) * GetUpgradeLevel(clientId, UpgradeType.DigRadius);

        public bool HasFeatherFall(ulong clientId) => GetUpgradeLevel(clientId, UpgradeType.FeatherFall) > 0;

        // Feather Fall's value is the fastest you can fall (m/s)
        public float FeatherFallMaxSpeed => Mathf.Max(1f, ValueOf(UpgradeType.FeatherFall));

        // Multiplies how long a block this player starts crumbling takes to break (1 stack = twice as long)
        public float GetDecayTimeMultiplier(ulong clientId) =>
            1f + ValueOf(UpgradeType.DecayResist) * GetUpgradeLevel(clientId, UpgradeType.DecayResist);

        // Extra Life: how many saves this player holds (synced, so the HUD/shop can show it)
        public int GetExtraLives(ulong clientId) => GetUpgradeLevel(clientId, UpgradeType.ExtraLife);

        // Server: spend one Extra Life, if they have one. GameManager calls this instead of
        // knocking them out; it's the only way a life gets used.
        public bool TryUseExtraLife(ulong clientId)
        {
            if (!IsServer) return false;
            int i = StackIndex(clientId, UpgradeType.ExtraLife);
            if (i < 0 || stacks[i].stacks <= 0) return false;
            var s = stacks[i];
            s.stacks--;
            if (s.stacks <= 0) stacks.RemoveAt(i);
            else stacks[i] = s;
            return true;
        }

        // Coin Magnet's value is the reach in blocks (1 block = 1m)
        public float GetCoinPickupRadius(ulong clientId, float touchRadius) =>
            GetUpgradeLevel(clientId, UpgradeType.CoinMagnet) > 0 ? Mathf.Max(touchRadius, ValueOf(UpgradeType.CoinMagnet)) : touchRadius;

        // The one sabotage tool this player carries, or null
        public SpleefUpgrade GetSabotage(ulong clientId)
        {
            if (!IsSpawned) return null;
            for (int i = 0; i < stacks.Count; i++)
            {
                if (stacks[i].clientId != clientId || stacks[i].stacks <= 0) continue;
                var item = Item(stacks[i].Type);
                if (item != null && item.IsSabotage) return item;
            }
            return null;
        }

        // The one shop weapon this player carries this round, or null
        public SpleefUpgrade GetWeapon(ulong clientId)
        {
            if (!IsSpawned) return null;
            for (int i = 0; i < stacks.Count; i++)
            {
                if (stacks[i].clientId != clientId || stacks[i].stacks <= 0) continue;
                var item = Item(stacks[i].Type);
                if (item != null && item.IsWeapon) return item;
            }
            return null;
        }

        public bool IsAbilityUsed(ulong clientId, UpgradeType type)
        {
            int i = StackIndex(clientId, type);
            return i >= 0 && stacks[i].usedThisRound;
        }

        private int WalletIndex(ulong clientId)
        {
            if (!IsSpawned) return -1;
            for (int i = 0; i < wallets.Count; i++)
                if (wallets[i].clientId == clientId) return i;
            return -1;
        }

        public Wallet GetWallet(ulong clientId)
        {
            int i = WalletIndex(clientId);
            return i >= 0 ? wallets[i] : new Wallet { clientId = clientId };
        }

        public int GetCoins(ulong clientId) => GetWallet(clientId).coins;

        // How many connected players have confirmed in the current shop
        public int ShoppersDoneCount(out int total)
        {
            total = 0;
            int done = 0;
            if (Game == null) return 0;
            foreach (var p in Game.Players)
            {
                total++;
                if (GetWallet(p.clientId).shopDone) done++;
            }
            return done;
        }

        // ===================== Server: wallets =====================

        private int EnsureWallet(ulong clientId)
        {
            int i = WalletIndex(clientId);
            if (i >= 0) return i;
            wallets.Add(new Wallet { clientId = clientId });
            return wallets.Count - 1;
        }

        public void AddCoins(ulong clientId, int amount, bool isBonus)
        {
            if (!IsServer || amount <= 0) return;
            int i = EnsureWallet(clientId);
            var w = wallets[i];
            w.coins += amount;
            if (isBonus) w.roundBonus += amount;
            else w.roundPickups += amount;
            wallets[i] = w;
            if (!IsBotId(clientId)) CoinsAwardedClientRpc(amount, isBonus, To(clientId)); // bots have no screen to show it on
        }

        // Server: blocks each player has dug toward their next mining coin (carries across rounds)
        private readonly Dictionary<ulong, int> minedTowardCoin = new();

        // Every blocksPerMinedCoin dug blocks pays one coin
        public void AddMinedBlock(ulong clientId)
        {
            if (!IsServer) return;
            minedTowardCoin.TryGetValue(clientId, out int mined);
            mined++;
            if (mined >= Mathf.Max(1, blocksPerMinedCoin))
            {
                mined = 0;
                AddCoins(clientId, 1, isBonus: false);
            }
            minedTowardCoin[clientId] = mined;
        }

        // Catch-up: the earlier you're out, the more you get. outIndex 0 = first out this round.
        public void GrantEliminationBonus(ulong clientId, int outIndex, int playersAtStart)
        {
            if (!IsServer) return;
            int losers = playersAtStart - 1; // everyone except the winner
            float t = losers <= 1 ? 0f : Mathf.Clamp01(outIndex / (float)(losers - 1));
            int bonus = Mathf.RoundToInt(Mathf.Lerp(firstOutBonusCoins, lastOutBonusCoins, t));
            AddCoins(clientId, bonus, isBonus: true);
            Debug.Log($"[Friendslop] {Game?.NameOf(clientId)} out #{outIndex + 1}: +{bonus} catch-up coins");
        }

        // ===================== Server: match / round lifecycle =====================

        // New match (or Remake): everyone starts from scratch
        public void ResetAllUpgrades()
        {
            if (!IsServer) return;
            stacks.Clear();
            wallets.Clear();
            serverOffers.Clear();
            minedTowardCoin.Clear();
            ClearAbilitiesClientRpc();
            Debug.Log("[Friendslop] Upgrades and coins reset for a new match");
        }

        public void OnRoundStarting()
        {
            if (!IsServer) return;
            serverOffers.Clear();
            for (int i = 0; i < stacks.Count; i++)
            {
                if (!stacks[i].usedThisRound) continue;
                var s = stacks[i];
                s.usedThisRound = false;
                stacks[i] = s;
            }
            for (int i = 0; i < wallets.Count; i++)
            {
                var w = wallets[i];
                w.roundPickups = 0;
                w.roundBonus = 0;
                w.shopDone = false;
                wallets[i] = w;
            }
            ClearAbilitiesClientRpc();
        }

        public void RemovePlayer(ulong clientId)
        {
            if (!IsServer) return;
            for (int i = stacks.Count - 1; i >= 0; i--)
                if (stacks[i].clientId == clientId) stacks.RemoveAt(i);
            int w = WalletIndex(clientId);
            if (w >= 0) wallets.RemoveAt(w);
            serverOffers.Remove(clientId);
            minedTowardCoin.Remove(clientId);
        }

        // ===================== Server: shop =====================

        public void OpenShop()
        {
            if (!IsServer) return;
            serverOffers.Clear();
            // Weapons were for the round that just ended
            for (int i = stacks.Count - 1; i >= 0; i--)
            {
                var item = Item(stacks[i].Type);
                if (item != null && item.IsWeapon) stacks.RemoveAt(i);
            }
            foreach (var clientId in PlayerIds())
            {
                int w = EnsureWallet(clientId);
                var wallet = wallets[w];
                wallet.shopDone = false;
                wallets[w] = wallet;

                var offers = RollOffers(clientId);
                serverOffers[clientId] = offers;
                if (IsBotId(clientId)) BotShop(clientId, offers);
                else ShopOffersClientRpc(offers, To(clientId));
            }
            Debug.Log($"[Friendslop] Shop open for {serverOffers.Count} players");
        }

        // Everyone in the match: people and bots (the synced player list)
        private List<ulong> PlayerIds()
        {
            var ids = new List<ulong>();
            if (Game != null) foreach (var p in Game.Players) ids.Add(p.clientId);
            return ids;
        }

        private static bool IsBotId(ulong id) => id >= Player.ShovelController.BotIdBase;

        // A bot spends at random on what it can afford (up to two things), then it's done
        private void BotShop(ulong botId, int[] offers)
        {
            // Bosses don't shop: their abilities are built in (BossType)
            var bot = Player.ShovelController.ById(botId);
            bool boss = bot != null && bot.Boss != null;
            var slots = new List<int>();
            if (boss) offers = System.Array.Empty<int>();
            for (int i = 0; i < offers.Length; i++) slots.Add(i);
            for (int i = slots.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (slots[i], slots[j]) = (slots[j], slots[i]);
            }
            // Cat bots shop like a player: through their own offers in a random order, buying
            // everything they can afford (TryBuy checks coins and stack limits, as for anyone)
            foreach (int slot in slots)
                TryBuy(botId, slot, out _);
            int w = EnsureWallet(botId);
            var wallet = wallets[w];
            wallet.shopDone = true;
            wallets[w] = wallet;
        }

        // Players who joined during the shop have no offers and don't hold anyone up
        public bool AllShoppersDone()
        {
            foreach (var clientId in PlayerIds())
                if (serverOffers.ContainsKey(clientId) && !GetWallet(clientId).shopDone) return false;
            return true;
        }

        public void CloseShop()
        {
            if (!IsServer) return;
            serverOffers.Clear();
        }

        // 3 or 4 random items this player can still buy (not maxed; not the sabotage they already carry)
        private int[] RollOffers(ulong clientId)
        {
            var valid = new List<int>();
            for (int i = 0; i < shopItems.Count; i++)
            {
                var item = shopItems[i];
                if (GetUpgradeLevel(clientId, item.type) >= item.maxStacks) continue;
                valid.Add(i);
            }
            for (int i = valid.Count - 1; i > 0; i--)
            {
                int j = Random.Range(0, i + 1);
                (valid[i], valid[j]) = (valid[j], valid[i]);
            }
            int count = Mathf.Min(Random.Range(minOffers, maxOffers + 1), valid.Count);
            return valid.GetRange(0, count).ToArray();
        }

        // offerSlot indexes this player's own offer list, so a client can't buy what it wasn't offered
        [ServerRpc(RequireOwnership = false)]
        public void BuyServerRpc(int offerSlot, ServerRpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            string error = TryBuy(sender, offerSlot, out int itemIndex);
            PurchaseResultClientRpc(itemIndex, error == null, error ?? "", To(sender));
        }

        private string TryBuy(ulong clientId, int offerSlot, out int itemIndex)
        {
            itemIndex = -1;
            if (Game == null || Game.CurrentState != GameState.Shop) return "The shop is closed";
            if (!serverOffers.TryGetValue(clientId, out var offers)) return "Nothing on offer for you";
            if (offerSlot < 0 || offerSlot >= offers.Length) return "Not on offer";
            itemIndex = offers[offerSlot];
            if (itemIndex < 0 || itemIndex >= shopItems.Count) return "Not on offer";

            int w = EnsureWallet(clientId);
            var wallet = wallets[w];
            if (wallet.shopDone) return "You're done shopping";

            var item = shopItems[itemIndex];
            int level = GetUpgradeLevel(clientId, item.type);
            if (level >= item.maxStacks) return "Already maxed out";
            int price = item.PriceAt(level);
            if (wallet.coins < price) return "Not enough coins";

            wallet.coins -= price;
            wallets[w] = wallet;

            // One sabotage tool, and one weapon, at a time: a new one replaces the old
            if (item.IsSabotage || item.IsWeapon)
            {
                for (int i = stacks.Count - 1; i >= 0; i--)
                {
                    if (stacks[i].clientId != clientId || stacks[i].type == (int)item.type) continue;
                    var other = Item(stacks[i].Type);
                    if (other != null && other.category == item.category) stacks.RemoveAt(i);
                }
            }

            int s = StackIndex(clientId, item.type);
            if (s >= 0)
            {
                var row = stacks[s];
                row.stacks++;
                stacks[s] = row;
            }
            else
            {
                stacks.Add(new UpgradeStack { clientId = clientId, type = (int)item.type, stacks = 1 });
            }

            Debug.Log($"[Friendslop] {Game.NameOf(clientId)} bought {item.upgradeName} (level {level + 1}) for {price}, {wallet.coins} left");
            return null;
        }

        [ServerRpc(RequireOwnership = false)]
        public void DoneShoppingServerRpc(ServerRpcParams rpcParams = default)
        {
            if (Game == null || Game.CurrentState != GameState.Shop) return;
            ulong sender = rpcParams.Receive.SenderClientId;
            int w = WalletIndex(sender);
            if (w < 0 || wallets[w].shopDone) return;
            var wallet = wallets[w];
            wallet.shopDone = true;
            wallets[w] = wallet;
        }

        // ===================== Client notifications (local player only) =====================

        private static ClientRpcParams To(ulong clientId) => new ClientRpcParams
        {
            Send = new ClientRpcSendParams { TargetClientIds = new[] { clientId } }
        };

        [ClientRpc]
        private void ShopOffersClientRpc(int[] offers, ClientRpcParams rpcParams = default)
        {
            LocalOffers = offers ?? System.Array.Empty<int>();
            OnShopOpened?.Invoke();
        }

        [ClientRpc]
        private void PurchaseResultClientRpc(int itemIndex, bool ok, string reason, ClientRpcParams rpcParams = default)
        {
            Audio.SoundFx.Play2D(ok ? Audio.Sound.ShopBuy : Audio.Sound.ShopDenied, 0.7f);
            OnPurchaseResult?.Invoke(itemIndex, ok, reason);
        }

        [ClientRpc]
        private void CoinsAwardedClientRpc(int amount, bool isBonus, ClientRpcParams rpcParams = default)
        {
            if (isBonus) Audio.SoundFx.Play2D(Audio.Sound.CoinBonus, 0.7f);
            else Audio.SoundFx.Play2D(Audio.Sound.CoinPickup, 0.6f, Random.Range(0.97f, 1.06f));
            OnCoinsAwarded?.Invoke(amount, isBonus);
        }

        // ===================== Data =====================

        private void PopulateDefaultUpgrades()
        {
            if (shopItems.Count > 0) return;

            shopItems = new List<SpleefUpgrade>
            {
                // Movement
                new() { upgradeName = "Jump Height", description = "Jump 25% higher", type = UpgradeType.JumpHeight, category = UpgradeCategory.Movement, value = 0.25f, cost = 6, maxStacks = 5, icon = "^" },
                new() { upgradeName = "Move Speed", description = "Run 25% faster", type = UpgradeType.MoveSpeed, category = UpgradeCategory.Movement, value = 0.25f, cost = 6, maxStacks = 5, icon = ">>>" },
                new() { upgradeName = "Feather Fall", description = "Float down gently and land without the bump", type = UpgradeType.FeatherFall, category = UpgradeCategory.Movement, value = 4f, cost = 5, maxStacks = 1, icon = "v" },
                // Mining
                new() { upgradeName = "Dig Speed", description = "Dig 35% faster", type = UpgradeType.DigSpeed, category = UpgradeCategory.Mining, value = 0.35f, cost = 7, maxStacks = 5, icon = "!" },
                new() { upgradeName = "Dig Radius", description = "Each dig breaks 1 more block, in the direction you face", type = UpgradeType.DigRadius, category = UpgradeCategory.Mining, value = 1f, cost = 9, costPerStack = 3, maxStacks = 3, icon = "[ ]" },
                // Utility
                new() { upgradeName = "Block Decay Immunity", description = "Blocks you step on take 2.5x as long to crumble", type = UpgradeType.DecayResist, category = UpgradeCategory.Utility, value = 1.5f, cost = 7, maxStacks = 3, icon = "#" },
                new() { upgradeName = "Ghost Step", description = "For 8s, blocks you walk on don't start crumbling. Once per round", type = UpgradeType.GhostStep, category = UpgradeCategory.Utility, value = 8f, cost = 11, maxStacks = 1, icon = "o o" },
                new() { upgradeName = "Extra Life", description = "Fall out once and you're back on the top floor instead. Used up when it saves you", type = UpgradeType.ExtraLife, category = UpgradeCategory.Utility, value = 1f, cost = 20, costPerStack = 0, maxStacks = 1, icon = "+1" },
                // Sabotage (one equipped at a time)
                new() { upgradeName = "Earthquake", description = "Crack every block on your floor to 70% broken. Once per round", type = UpgradeType.Earthquake, category = UpgradeCategory.Sabotage, value = 0.7f, cost = 15, maxStacks = 1, icon = "/\\/" },
                new() { upgradeName = "Blind Toss", description = "Throw dirt at the nearest cat: 5s of total darkness. Once per round", type = UpgradeType.BlindToss, category = UpgradeCategory.Sabotage, value = 5f, cost = 12, maxStacks = 1, icon = "(o)" },
                new() { upgradeName = "Ice Patch", description = "The 3x3 blocks around you turn to ice for 8s; everyone else slides. Once per round", type = UpgradeType.IcePatch, category = UpgradeCategory.Sabotage, value = 8f, cost = 13, maxStacks = 1, icon = "*" },
                // Weapons (one at a time, next round only). Dig at a cat up close to swing.
                new() { upgradeName = "Golf Club", description = "FORE! Whack a cat clean across the arena. Next round only", type = UpgradeType.GolfClub, category = UpgradeCategory.Weapon, value = 30f, cost = 8, costPerStack = 0, maxStacks = 1, icon = "/" },
                new() { upgradeName = "Sword", description = "Bonk a cat: stunned for 2s, can't move or dig. Next round only", type = UpgradeType.Sword, category = UpgradeCategory.Weapon, value = 2f, cost = 8, costPerStack = 0, maxStacks = 1, icon = "+" },
            };
        }
    }
}
