using UnityEngine;

namespace Friendslop.Game
{
    // The local player's chosen name, remembered between launches. Before they've picked one,
    // it starts as their Steam name (when Steam is running).
    public static class PlayerProfile
    {
        public const int MaxNameLength = 10;
        const string PrefsKey = "Friendslop.PlayerName";

        private static string localName;

        public static string LocalName
        {
            get
            {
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
