using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.Game
{
    // This player's crowns, the cosmetics they own, and what they've equipped. Saved on this PC
    // (PlayerPrefs) per profile: the Steam build sets ProfileId to the Steam ID, so two Steam
    // accounts on one PC keep separate wallets. A local save can be edited; that's accepted while
    // this is among friends (later: Steam stats, once the game has its own App ID).
    public static class CosmeticWallet
    {
        public static string ProfileId = "local";

        private static string Key(string what) => $"Friendslop.Wallet.{ProfileId}.{what}";

        public static event System.Action Changed;

        public static int Crowns => PlayerPrefs.GetInt(Key("Crowns"), 0);

        public static void AddCrowns(int amount)
        {
            if (amount <= 0) return;
            PlayerPrefs.SetInt(Key("Crowns"), Crowns + amount);
            Save();
        }

        public static bool Owns(CosmeticItem item) => item != null && OwnedIds().Contains(item.id);

        // Spends the crowns and equips it straight away. False if it's owned or unaffordable.
        public static bool Buy(CosmeticItem item)
        {
            if (item == null || Owns(item) || Crowns < item.price) return false;
            PlayerPrefs.SetInt(Key("Crowns"), Crowns - item.price);
            var owned = OwnedIds();
            owned.Add(item.id);
            PlayerPrefs.SetString(Key("Owned"), string.Join(",", owned));
            Debug.Log($"[Friendslop] Bought {item.name} for {item.price} crowns ({Crowns} left)");
            Equip(item.slot, item); // saves
            return true;
        }

        public static CosmeticItem Equipped(CosmeticSlot slot)
        {
            var item = Cosmetics.ById(PlayerPrefs.GetString(Key("Equipped." + slot), ""));
            return item != null && item.slot == slot && Owns(item) ? item : null;
        }

        // null takes that slot off
        public static void Equip(CosmeticSlot slot, CosmeticItem item)
        {
            if (item != null && (item.slot != slot || !Owns(item))) return;
            PlayerPrefs.SetString(Key("Equipped." + slot), item != null ? item.id : "");
            Save();
        }

        // What to send the host
        public static Cosmetics.Look EquippedLook => new Cosmetics.Look(
            Cosmetics.ToNet(Equipped(CosmeticSlot.Hat)),
            Cosmetics.ToNet(Equipped(CosmeticSlot.Finish)),
            Cosmetics.ToNet(Equipped(CosmeticSlot.Cape)));

        // The next owned item in that slot, in catalogue order, passing through "none"
        public static CosmeticItem Cycle(CosmeticSlot slot, CosmeticItem from, int step)
        {
            var choices = new List<CosmeticItem> { null };
            foreach (var item in Cosmetics.All)
                if (item.slot == slot && Owns(item)) choices.Add(item);
            int at = Mathf.Max(0, choices.IndexOf(from));
            return choices[((at + step) % choices.Count + choices.Count) % choices.Count];
        }

        public static bool OwnsAny(CosmeticSlot slot)
        {
            foreach (var item in Cosmetics.All)
                if (item.slot == slot && Owns(item)) return true;
            return false;
        }

        private static HashSet<string> OwnedIds()
        {
            var set = new HashSet<string>();
            foreach (var id in PlayerPrefs.GetString(Key("Owned"), "").Split(','))
                if (!string.IsNullOrEmpty(id)) set.Add(id);
            return set;
        }

        private static void Save()
        {
            PlayerPrefs.Save();
            Changed?.Invoke();
        }
    }
}
