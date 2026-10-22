using System.Collections.Generic;
using UnityEngine;
using Friendslop.Game;

namespace Friendslop.UI
{
    // Top-right kill feed: one brain-rot line per fall, names in each cat's color, fading after a
    // few seconds. Local and cosmetic; the server sends who fell, who gets the blame and why
    // (GameManager.Credit).
    public class KillFeedUI : MonoBehaviour
    {
        const float ShowSeconds = 6f;
        const int MaxLines = 5;

        static readonly string[] DugOut =
        {
            "{v} got their floor STOLEN by {k}",
            "{k} dug {v} into the shadow realm",
            "{k} sent {v} to the lava. No cap.",
            "{v} got spleefed by {k}",
            "{k} ate {v}'s floor. Fanum tax.",
            "{k} mogged {v} off the map",
        };
        static readonly string[] SelfDug =
        {
            "{v} dug their own grave",
            "{v} spleefed themselves. Fraud.",
            "{v} played themselves fr",
        };
        static readonly string[] Whacked =
        {
            "{k} sent {v} flying",
            "{v} got bonked into orbit by {k}",
            "FORE! {k} launched {v}",
        };
        static readonly string[] Hazard =
        {
            "{v} got cooked by the map",
            "The arena said no to {v}",
            "{v} lost to the environment. L.",
        };
        static readonly string[] Swapped =
        {
            "{k} swapped places with {v}. Nothing personal.",
            "{v} got switcherooed into the lava by {k}",
            "{k} pulled the ol' swap on {v}",
        };
        static readonly string[] Potato =
        {
            "{v} was left holding the potato ({k} passed it)",
            "{k} handed {v} a bomb. Kaboom.",
            "{v} got potato'd by {k}",
        };
        static readonly string[] Crumbled =
        {
            "{v} was claimed by the lava",
            "{v}'s floor crumbled. No one to blame.",
            "{v} stood still too long",
        };

        private struct Line { public string text; public float at; }
        private readonly List<Line> lines = new();
        private GameManager gameManager;
        private GUIStyle style;
        private float styleScale = -1f;

        private static KillFeedUI instance;

        public static void Ensure()
        {
            if (instance == null) instance = new GameObject("KillFeedUI").AddComponent<KillFeedUI>();
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            if (gameManager != null) gameManager.OnFallFeed -= OnFall;
        }

        private void Update()
        {
            if (gameManager == null && GameManager.Instance != null)
            {
                gameManager = GameManager.Instance;
                gameManager.OnFallFeed += OnFall;
            }
            lines.RemoveAll(l => Time.time - l.at > ShowSeconds);
        }

        private void OnFall(ulong victim, ulong by, GameManager.FallCause cause, int seed)
        {
            var pool = cause switch
            {
                GameManager.FallCause.DugOut => DugOut,
                GameManager.FallCause.SelfDug => SelfDug,
                GameManager.FallCause.Whacked => Whacked,
                GameManager.FallCause.Hazard => Hazard,
                GameManager.FallCause.Swapped => Swapped,
                GameManager.FallCause.HotPotato => Potato,
                _ => Crumbled,
            };
            string text = pool[seed % pool.Length].Replace("{v}", Name(victim)).Replace("{k}", Name(by));
            lines.Add(new Line { text = text, at = Time.time });
            if (lines.Count > MaxLines) lines.RemoveAt(0);

            // Your kill: a big message in the middle of the screen (the server already paid the coins)
            var net = Unity.Netcode.NetworkManager.Singleton;
            if (net != null && by == net.LocalClientId && victim != by)
            {
                killText = $"YOU DUG OUT {Name(victim)}!";
                killCoins = gameManager != null ? gameManager.coinsPerKill : 2;
                killAt = Time.time;
                Audio.SoundFx.Play2D(Audio.Sound.RoundWin, 0.45f, 1.25f);
            }
        }

        // ----- Your kill (center of the screen) -----

        const float KillShowSeconds = 2.2f;
        private string killText;
        private int killCoins;
        private float killAt = -100f;
        private GUIStyle killStyle, killSubStyle;

        private void DrawKill(float s)
        {
            float since = Time.time - killAt;
            if (since < 0f || since > KillShowSeconds || string.IsNullOrEmpty(killText)) return;
            float pop = since < 0.15f ? Mathf.Lerp(1.5f, 1f, since / 0.15f) : 1f;
            float alpha = since > KillShowSeconds - 0.5f ? (KillShowSeconds - since) / 0.5f : 1f;
            killStyle.fontSize = Mathf.RoundToInt(64 * s * pop);

            float y = Screen.height * 0.3f;
            var r = new Rect(0f, y, Screen.width, 90f * s);
            GUI.color = new Color(0f, 0f, 0f, 0.7f * alpha); // drop shadow
            GUI.Label(new Rect(r.x + 4f * s, r.y + 4f * s, r.width, r.height), StripColor(killText), killStyle);
            GUI.color = new Color(1f, 1f, 1f, alpha);
            GUI.Label(r, killText, killStyle);
            GUI.color = new Color(1f, 0.85f, 0.3f, alpha);
            GUI.Label(new Rect(0f, r.yMax, Screen.width, 44f * s), $"+{killCoins} COINS   KILL!", killSubStyle);
            GUI.color = Color.white;
        }

        private static string StripColor(string rich) => System.Text.RegularExpressions.Regex.Replace(rich, "<.*?>", "");

        // The player's name in their cat's color (rich text)
        private string Name(ulong clientId)
        {
            if (clientId == ulong.MaxValue || gameManager == null) return "someone";
            string hex = ColorUtility.ToHtmlStringRGB(PlayerColors.SwatchFor(clientId));
            return $"<color=#{hex}><b>{gameManager.NameOf(clientId)}</b></color>";
        }

        private void OnGUI()
        {
            if (PauseMenu.IsOpen) return;
            float s = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
            if (!Mathf.Approximately(styleScale, s))
            {
                styleScale = s;
                style = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(24 * s), alignment = TextAnchor.MiddleRight, richText = true };
                style.normal.textColor = Color.white;
                killStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(64 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, richText = true, clipping = TextClipping.Overflow };
                killStyle.normal.textColor = Color.white;
                killSubStyle = new GUIStyle(killStyle) { fontSize = Mathf.RoundToInt(34 * s) };
            }
            DrawKill(s);
            if (lines.Count == 0) return;

            float w = 640f * s, h = 40f * s, y = 24f * s;
            for (int i = lines.Count - 1; i >= 0; i--, y += h + 6f * s)
            {
                float age = Time.time - lines[i].at;
                float alpha = age > ShowSeconds - 1f ? ShowSeconds - age : 1f;
                var r = new Rect(Screen.width - w - 24f * s, y, w, h);
                GUI.color = new Color(0f, 0f, 0f, 0.55f * alpha);
                GUI.DrawTexture(r, Texture2D.whiteTexture);
                GUI.color = new Color(1f, 1f, 1f, alpha);
                GUI.Label(new Rect(r.x, r.y, r.width - 12f * s, r.height), lines[i].text, style);
            }
            GUI.color = Color.white;
        }
    }
}
