using UnityEngine;

namespace Friendslop.Game
{
    // The local player's name. With Steam running it's always their Steam name (no name box);
    // without Steam, the name they typed, remembered between launches.
    public static class PlayerProfile
    {
        public const int MaxNameLength = 10;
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
            return sb.ToString().Trim();
        }
    }
}
