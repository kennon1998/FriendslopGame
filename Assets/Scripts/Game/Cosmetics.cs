using UnityEngine;

namespace Friendslop.Game
{
    public enum CosmeticSlot { Hat, Finish, Cape }

    // One thing the store sells. Placement numbers are in the cat model's space (the body is 2
    // units tall, feet at y = -1, facing +Z); CosmeticModels builds the look named by `id`.
    // Placement: a hat's offset is from the top of the skull, a cape's from the top of the back over
    // the shoulders (both measured from the cat mesh by CatAnatomy).
    public class CosmeticItem
    {
        public string id;          // saved in the wallet; never rename one that's been sold
        public string name;
        public CosmeticSlot slot;
        public int price;          // crowns
        public string description;
        public Color color = Color.white;
        public Vector3 offset;     // from the bone it hangs on
        public float scale = 1f;
    }

    // The store's catalogue and the network form of a cat's outfit. New cosmetics are data: add a
    // row to All (with a look in CosmeticModels if it's a new shape).
    public static class Cosmetics
    {
        public static readonly CosmeticItem[] All =
        {
            new CosmeticItem
            {
                id = "crown", name = "Crown", slot = CosmeticSlot.Hat, price = 15,
                description = "Everyone will know.", color = new Color(1f, 0.78f, 0.2f),
                offset = new Vector3(0f, -0.01f, 0f), scale = 1f, // sits on the skull, between the ears
            },
            new CosmeticItem
            {
                id = "golden", name = "Golden", slot = CosmeticSlot.Finish, price = 10,
                description = "Shiny metallic gold fur.", color = new Color(1f, 0.74f, 0.22f),
            },
            new CosmeticItem
            {
                id = "redcape", name = "Red Cape", slot = CosmeticSlot.Cape, price = 5,
                description = "Billows when you run.", color = new Color(0.75f, 0.06f, 0.08f),
                offset = new Vector3(0f, 0.012f, 0.02f), scale = 1f, // tied just in front of the shoulders
            },
        };

        // On the network an item is its index in All + 1, and 0 means nothing in that slot
        public static CosmeticItem FromNet(int value) => value >= 1 && value <= All.Length ? All[value - 1] : null;
        public static int ToNet(CosmeticItem item) => item == null ? 0 : System.Array.IndexOf(All, item) + 1;

        public static CosmeticItem ById(string id)
        {
            foreach (var item in All) if (item.id == id) return item;
            return null;
        }

        // Server: a value that's empty or a real item for that slot (anything else is dropped)
        public static int Validate(int value, CosmeticSlot slot)
        {
            var item = FromNet(value);
            return item != null && item.slot == slot ? value : 0;
        }

        // What each player is wearing (synced in GameManager's player list)
        public static Look LookFor(ulong playerId)
        {
            var gm = GameManager.Instance;
            return gm != null && gm.IsSpawned && gm.TryGetPlayer(playerId, out var e) ? e.Look : default;
        }

        // A whole outfit, network form
        public struct Look : System.IEquatable<Look>
        {
            public int hat, finish, cape;

            public Look(int hat, int finish, int cape) { this.hat = hat; this.finish = finish; this.cape = cape; }

            public CosmeticItem Hat => FromNet(hat);
            public CosmeticItem Finish => FromNet(finish);
            public CosmeticItem Cape => FromNet(cape);

            public bool Equals(Look other) => hat == other.hat && finish == other.finish && cape == other.cape;
            public override bool Equals(object obj) => obj is Look other && Equals(other);
            public override int GetHashCode() => (hat * 31 + finish) * 31 + cape;
        }
    }
}
