using System.Text;

namespace Friendslop.Game
{
    // Blocks slurs in player names. Runs on the client (so you get told to pick another name)
    // and again on the server (so a modified client can't sneak one through).
    // Catches leetspeak (n1gg3r), separators (n.i.g) and stretched letters (niiig).
    public static class NameFilter
    {
        // Matched anywhere in the name. Only long/unambiguous terms belong here.
        // Entries are written plainly; they get the same normalization as names.
        static readonly string[] Anywhere =
        {
            "nigger", "nigga", "niggr", "faggot", "fagot", "tranny", "trannie", "retard",
            "chink", "kike", "wetback", "beaner", "towelhead", "raghead", "spick",
            "darkie", "jigaboo", "porchmonkey", "junglebunny", "golliwog", "shemale",
            "hitler", "siegheil",
        };

        // Matched only as a whole word, because they hide inside innocent words
        // (raccoon, Spicy, Pakistan, therapist, torpedo, Goku, ...). Repeated letters are kept
        // for these, so "coons" doesn't turn into "cons".
        static readonly string[] WholeWord =
        {
            "fag", "fags", "spic", "spics", "coon", "coons", "paki", "pakis", "dyke", "dykes",
            "nig", "nigs", "jap", "japs", "gook", "gooks", "kikes", "homo", "rape", "negro",
            "sambo", "nazi", "nazis", "kkk", "rapist", "pedo", "pedos",
        };

        static string[] anywhereNormalized, wholeWordNormalized;

        public static bool IsAllowed(string name)
        {
            if (string.IsNullOrEmpty(name)) return true;
            if (anywhereNormalized == null)
            {
                anywhereNormalized = NormalizeAll(Anywhere, true);
                wholeWordNormalized = NormalizeAll(WholeWord, false);
            }

            // Whole name with separators removed: catches "n i g g a" and "n.1.g"
            string squashed = Normalize(name, true);
            foreach (var term in anywhereNormalized)
                if (squashed.Contains(term)) return false;
            string squashedKeepRepeats = Normalize(name, false);
            foreach (var term in wholeWordNormalized)
                if (squashedKeepRepeats == term) return false;

            // Each word on its own, for the whole-word list ("big fag", "coon_cat")
            foreach (var word in name.Split(' ', '_', '-', '.', ',', '/', '\\'))
            {
                string w = Normalize(word, false);
                foreach (var term in wholeWordNormalized)
                    if (w == term) return false;
            }
            return true;
        }

        static string[] NormalizeAll(string[] terms, bool collapseRepeats)
        {
            var result = new string[terms.Length];
            for (int i = 0; i < terms.Length; i++) result[i] = Normalize(terms[i], collapseRepeats);
            return result;
        }

        // Lowercase, undo common leetspeak, drop everything that isn't a letter,
        // and optionally collapse repeated letters ("niiigggerrr" -> "niger")
        static string Normalize(string s, bool collapseRepeats)
        {
            var sb = new StringBuilder(s.Length);
            char last = '\0';
            foreach (char raw in s.ToLowerInvariant())
            {
                char c = raw switch
                {
                    '0' => 'o', '1' => 'i', '!' => 'i', '|' => 'i', '3' => 'e', '4' => 'a', '@' => 'a',
                    '5' => 's', '$' => 's', '7' => 't', '+' => 't', '8' => 'b', '9' => 'g', '6' => 'g',
                    _ => raw,
                };
                if (c < 'a' || c > 'z') continue;
                if (collapseRepeats && c == last) continue;
                sb.Append(c);
                last = c;
            }
            return sb.ToString();
        }
    }
}
