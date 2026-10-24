using UnityEngine;

namespace Friendslop.Game
{
    // The local player's name. With Steam running it's always their Steam name (no name box);
    // without Steam, the name they typed, remembered between launches.
    public static class PlayerProfile
    {
        // Steam display names go up to 32 characters, so a full Steam name always shows
        public const int MaxNameLength = 32;
        // PlayerEntry.name is a FixedString128Bytes (125 bytes of UTF-8); stay under it
        const int MaxNameBytes = 120;
        const string PrefsKey = "Friendslop.PlayerName";

        private static string localName;

        public static bool UsesSteamName => Network.SteamManager.IsReady && Sanitize(Network.SteamManager.SteamName) != "";

        public static string LocalName
        {
            get
            {
                if (UsesSteamName) return Sanitize(Network.SteamManager.SteamName);
                if (localName == null)
                    localName = Sanitize(PlayerPrefs.GetString(PrefsKey, ""));
                // Not saved: the Steam name is only a suggestion (the name screen still checks it)
                if (localName == "") return Sanitize(Network.SteamManager.SteamName);
                return localName;
            }
            set
            {
                localName = Sanitize(value);
                PlayerPrefs.SetString(PrefsKey, localName);
                PlayerPrefs.Save();
            }
        }

        public static bool HasName => !string.IsNullOrEmpty(LocalName);

        // Trimmed, printable, at most MaxNameLength characters; also applied by the server
        public static string Sanitize(string raw)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            var sb = new System.Text.StringBuilder();
            foreach (char c in raw.Trim())
            {
                if (char.IsControl(c) || c == '<' || c == '>') continue; // no rich-text tags
                sb.Append(c);
                if (sb.Length >= MaxNameLength) break;
            }
            return FitBytes(sb.ToString(), MaxNameBytes).Trim();
        }

        // Cut to at most maxBytes of UTF-8 without splitting a character (for FixedStrings)
        public static string FitBytes(string text, int maxBytes)
        {
            if (string.IsNullOrEmpty(text) || System.Text.Encoding.UTF8.GetByteCount(text) <= maxBytes) return text ?? "";
            int bytes = 0, i = 0;
            while (i < text.Length)
            {
                int len = char.IsSurrogatePair(text, i) ? 2 : 1;
                int add = System.Text.Encoding.UTF8.GetByteCount(text.Substring(i, len));
                if (bytes + add > maxBytes) break;
                bytes += add;
                i += len;
            }
            return text.Substring(0, i);
        }
    }
}
