using UnityEngine;

namespace Friendslop.Game
{
    // Each player's cat tint. Players pick one in the lobby (GameManager keeps it in the synced
    // player list). Tints multiply the cat's texture, so white = the original tabby.
    public static class PlayerColors
    {
        // Deep, matte fur colors (CatSkins swaps the cat's orange fur for these; white patches stay).
        // "Tabby" (white) keeps the original orange. The first 8 are the most distinct from each other.
        public static readonly (string name, Color tint)[] Palette =
        {
            ("Tabby", Color.white),
            ("Crimson", new Color(0.62f, 0.08f, 0.1f)),
            ("Navy", new Color(0.1f, 0.2f, 0.55f)),
            ("Forest", new Color(0.1f, 0.4f, 0.16f)),
            ("Plum", new Color(0.4f, 0.13f, 0.52f)),
            ("Mustard", new Color(0.78f, 0.58f, 0.08f)),
            ("Charcoal", new Color(0.17f, 0.17f, 0.19f)),
            ("Rose", new Color(0.72f, 0.25f, 0.44f)),
            ("Teal", new Color(0.05f, 0.42f, 0.44f)),
            ("Rust", new Color(0.55f, 0.22f, 0.06f)),
            ("Olive", new Color(0.36f, 0.4f, 0.12f)),
            ("Cocoa", new Color(0.3f, 0.18f, 0.09f)),
        };

        // The color each player picked in the lobby (synced in GameManager's player list); before
        // their entry arrives, a guess from the client id
        public static int IndexFor(ulong clientId)
        {
            var gm = GameManager.Instance;
            int picked = gm != null && gm.IsSpawned ? gm.ColorOf(clientId) : -1;
            return picked >= 0 && picked < Palette.Length ? picked : (int)(clientId % (ulong)Palette.Length);
        }

        public static Color TintFor(ulong clientId) => Palette[IndexFor(clientId)].tint;
        public static string NameFor(ulong clientId) => Palette[IndexFor(clientId)].name;
        public static Color SwatchFor(ulong clientId) => SwatchAt(IndexFor(clientId));

        // A readable swatch for UI: the deep fur colors lifted a little so names and cards stay
        // legible (the white "original" tabby shows as orange)
        public static Color SwatchAt(int index)
        {
            var tint = Palette[Mathf.Clamp(index, 0, Palette.Length - 1)].tint;
            return tint == Color.white ? new Color(1f, 0.62f, 0.25f) : Color.Lerp(tint, Color.white, 0.25f);
        }
    }
}
