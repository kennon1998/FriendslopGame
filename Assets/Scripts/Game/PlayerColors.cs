using UnityEngine;

namespace Friendslop.Game
{
    // Each player's cat tint, picked from their client id so every peer agrees without syncing.
    // Tints multiply the cat's texture, so white = the original tabby.
    public static class PlayerColors
    {
        public static readonly (string name, Color tint)[] Palette =
        {
            ("Tabby", Color.white),
            ("Ginger", new Color(1f, 0.72f, 0.45f)),
            ("Slate", new Color(0.62f, 0.66f, 0.74f)),
            ("Shadow", new Color(0.34f, 0.32f, 0.36f)),
            ("Blue", new Color(0.5f, 0.68f, 1f)),
            ("Pink", new Color(1f, 0.62f, 0.8f)),
            ("Mint", new Color(0.6f, 1f, 0.7f)),
            ("Lilac", new Color(0.78f, 0.62f, 1f)),
        };

        public static Color TintFor(ulong clientId) => Palette[(int)(clientId % (ulong)Palette.Length)].tint;
        public static string NameFor(ulong clientId) => Palette[(int)(clientId % (ulong)Palette.Length)].name;

        // A readable swatch for UI (the white "original" tabby shows as orange)
        public static Color SwatchFor(ulong clientId)
        {
            var tint = TintFor(clientId);
            return tint == Color.white ? new Color(1f, 0.62f, 0.25f) : tint;
        }
    }
}
