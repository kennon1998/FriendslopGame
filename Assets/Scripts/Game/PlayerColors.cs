using UnityEngine;

namespace Friendslop.Game
{
    // Each player's cat tint, picked from their client id so every peer agrees without syncing.
    // Tints multiply the cat's texture, so white = the original tabby.
    public static class PlayerColors
    {
        // Strong, well-separated hues. The first 8 are the most distinct from each other,
        // since a full 8-player lobby usually gets client ids 0-7.
        public static readonly (string name, Color tint)[] Palette =
        {
            ("Tabby", Color.white),
            ("Cherry", new Color(1f, 0.25f, 0.25f)),
            ("Ocean", new Color(0.25f, 0.5f, 1f)),
            ("Lime", new Color(0.45f, 1f, 0.3f)),
            ("Grape", new Color(0.65f, 0.3f, 1f)),
            ("Banana", new Color(1f, 0.92f, 0.25f)),
            ("Midnight", new Color(0.22f, 0.2f, 0.25f)),
            ("Bubblegum", new Color(1f, 0.4f, 0.75f)),
            ("Aqua", new Color(0.25f, 1f, 0.9f)),
            ("Pumpkin", new Color(1f, 0.55f, 0.15f)),
            ("Forest", new Color(0.2f, 0.55f, 0.25f)),
            ("Ghost", new Color(0.85f, 0.9f, 1f)),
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
