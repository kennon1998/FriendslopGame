using System.Text;
using UnityEngine;
using Unity.Netcode;
using Friendslop.Game;

namespace Friendslop.UI
{
    // Prank "game over" screen: when the match ends (after the last round), the game fakes a
    // crypto-miner terminal takeover for everyone (black screen, red text, a made-up wallet
    // address), then fades to the winner screen. Optionally also when you fall out.
    // It's only drawn inside the game; nothing actually happens to the computer.
    public class DeathScreen : MonoBehaviour
    {
        [Tooltip("Also play it every time you fall out (it used to; now it's saved for the end of the match)")]
        public bool showOnElimination = false;
        [Tooltip("Seconds the fake terminal stays fully up before fading")]
        public float holdSeconds = 4.5f;
        public float fadeSeconds = 0.8f;
        [Tooltip("Characters typed per second")]
        public float typeSpeed = 180f;

        private GameManager gameManager;
        private float shownAt = -100f;
        private string wallet;
        private string poolHost;
        private int workerId;
        private Font mono;
        private GUIStyle textStyle, bigStyle, smallStyle;
        private float styleScale;

        // Bech32 alphabet, so the fake address looks like a real modern Bitcoin address
        const string Bech32 = "qpzry9x8gf2tvdw0s3jn54khce6mua7l";
        // Made-up hosts and tool names only. Real miner names, real pool domains, or "disable
        // Windows Defender" text in the .exe would match antivirus signatures and get the game flagged.
        static readonly string[] Pools = { "pool.catcoin.lol:4444", "eu1.meowpool.fish:14433", "stratum.spleefhash.zzz:3333", "litterbox-mining.cat:10128" };

        public bool IsShowing => Time.time - shownAt < holdSeconds + fadeSeconds;

        private static DeathScreen instance;

        public static void Ensure()
        {
            if (instance == null) instance = new GameObject("DeathScreen").AddComponent<DeathScreen>();
        }

        private void Update()
        {
            if (gameManager == null)
            {
                gameManager = GameManager.Instance;
                if (gameManager != null)
                {
                    gameManager.OnPlayerEliminated += OnEliminated;
                    gameManager.OnGameStateChanged += OnStateChanged;
                }
            }
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            if (gameManager != null)
            {
                gameManager.OnPlayerEliminated -= OnEliminated;
                gameManager.OnGameStateChanged -= OnStateChanged;
            }
        }

        private void OnEliminated(ulong clientId)
        {
            if (!showOnElimination) return;
            if (NetworkManager.Singleton == null || clientId != NetworkManager.Singleton.LocalClientId) return;
            Show(matchOver: false);
        }

        private void OnStateChanged(GameState state)
        {
            if (state == GameState.GameOver) Show(matchOver: true); // the match just ended, for everyone
            // Let it play out between rounds; only a return to the lobby cuts it short
            if (state == GameState.Lobby) shownAt = -100f;
        }

        private bool matchOver;

        public void Show(bool matchOver)
        {
            this.matchOver = matchOver;
            shownAt = Time.time;
            wallet = MakeFakeWallet();
            poolHost = Pools[Random.Range(0, Pools.Length)];
            workerId = Random.Range(1000, 9999);
            Audio.SoundFx.Play2D(Audio.Sound.HitWarning, 0.9f, 0.7f);
        }

        // "bc1q" + 38 random bech32 characters (42 total, the length of a real P2WPKH address).
        // Random, so it isn't anybody's real wallet.
        private static string MakeFakeWallet()
        {
            var sb = new StringBuilder("bc1q");
            for (int i = 0; i < 38; i++) sb.Append(Bech32[Random.Range(0, Bech32.Length)]);
            return sb.ToString();
        }

        private void EnsureStyles(float s)
        {
            if (textStyle != null && Mathf.Approximately(styleScale, s)) return;
            styleScale = s;
            if (mono == null)
                mono = Font.CreateDynamicFontFromOSFont(new[] { "Consolas", "Lucida Console", "Courier New" }, 32);

            textStyle = new GUIStyle(GUI.skin.label) { font = mono, fontSize = Mathf.RoundToInt(28 * s), wordWrap = true, richText = false };
            textStyle.normal.textColor = new Color(1f, 0.15f, 0.12f);
            bigStyle = new GUIStyle(textStyle) { fontSize = Mathf.RoundToInt(48 * s), fontStyle = FontStyle.Bold };
            smallStyle = new GUIStyle(textStyle) { fontSize = Mathf.RoundToInt(22 * s) };
        }

        private void OnGUI()
        {
            float t = Time.time - shownAt;
            if (t < 0f || t > holdSeconds + fadeSeconds || string.IsNullOrEmpty(wallet)) return;

            float s = Mathf.Max(0.75f, Screen.height / 1080f);
            EnsureStyles(s);
            GUI.depth = -50; // over the HUD, under the pause menu

            float alpha = t < holdSeconds ? 1f : 1f - (t - holdSeconds) / fadeSeconds;
            GUI.color = new Color(0f, 0f, 0f, alpha);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 1f, 1f, alpha);

            // Faint scanlines for the CRT-terminal look
            var lineColor = new Color(1f, 0f, 0f, 0.05f * alpha);
            for (float y = 0; y < Screen.height; y += 4f * s)
            {
                GUI.color = lineColor;
                GUI.DrawTexture(new Rect(0, y, Screen.width, 1f), Texture2D.whiteTexture);
            }
            GUI.color = new Color(1f, 1f, 1f, alpha);

            // Hashrate climbs and jitters; progress fills over the hold time
            float progress = Mathf.Clamp01(t / (holdSeconds * 0.9f));
            int hashrate = Mathf.RoundToInt(Mathf.Lerp(820f, 14200f, Mathf.SmoothStep(0f, 1f, progress)) + Random.Range(-140f, 140f));
            int filled = Mathf.RoundToInt(progress * 24f);
            string bar = "[" + new string('#', filled) + new string('.', 24 - filled) + $"] {progress * 100f:0}%";

            string script =
                "> Unauthorized process detected... elevating privileges\n" +
                "> Disabling real-time protection ... OK\n" +
                "> Initializing KittyMiner v6.9.0 (CPU + GPU)\n" +
                $"> Connecting to pool stratum+tcp://{poolHost}\n" +
                $"> Worker: friendslop-{workerId}\n" +
                $"> Payout wallet: {wallet}\n" +
                "> GPU: NVIDIA GeForce detected ... allocating 100%\n";

            // Typewriter: reveal the script over time
            int shown = Mathf.Clamp(Mathf.FloorToInt(t * typeSpeed), 0, script.Length);
            string typed = script.Substring(0, shown);
            bool cursorOn = (Time.time * 2f % 1f) < 0.5f;

            float pad = 70f * s;
            float y0 = Screen.height * 0.12f;
            GUI.Label(new Rect(pad, y0, Screen.width - 2f * pad, 70f * s), "!! SYSTEM COMPROMISED !!", bigStyle);
            GUI.Label(new Rect(pad, y0 + 90f * s, Screen.width - 2f * pad, Screen.height * 0.6f),
                typed + (shown < script.Length && cursorOn ? "_" : ""), textStyle);

            if (shown >= script.Length)
            {
                float y1 = y0 + 90f * s + 7.6f * 36f * s;
                GUI.Label(new Rect(pad, y1, Screen.width - 2f * pad, 40f * s), $"> Mining... hashrate: {hashrate:N0} H/s", textStyle);
                GUI.Label(new Rect(pad, y1 + 44f * s, Screen.width - 2f * pad, 40f * s), "> " + bar + (cursorOn ? " _" : ""), textStyle);
            }

            // The tell, once it starts fading
            if (t > holdSeconds - 0.6f)
                GUI.Label(new Rect(pad, Screen.height - 110f * s, Screen.width - 2f * pad, 40f * s),
                    matchOver ? "...jk. GAME OVER" : "...jk. you fell. spectating", smallStyle);

            GUI.color = Color.white;
        }
    }
}
