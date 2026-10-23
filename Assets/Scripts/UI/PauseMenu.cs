using UnityEngine;
using Unity.Netcode;
using Friendslop.Game;

namespace Friendslop.UI
{
    // Esc menu. Opening it pauses the game for everyone (GameManager freezes time on every peer);
    // others see who paused. Pauses are time-limited with a cooldown (GameManager decides). Buttons: resume, settings
    // (the shared SettingsPanel), remake / leave, main menu, quit.
    public class PauseMenu : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }

        private GameManager gameManager;
        private bool reportedOpen;

        private GUIStyle title, small, button, banner;
        private float styleScale = -1f;

        private static PauseMenu instance;

        public static void Ensure()
        {
            if (instance == null) instance = new GameObject("PauseMenu").AddComponent<PauseMenu>();
        }

        private void Awake()
        {
            GameSettings.ApplyAll();
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        private void Update()
        {
            if (Player.GameInput.PausePressed) // Esc / Start
                SetOpen(!IsOpen);
            else if (IsOpen && !showSettings && PadNav.Cancel()) // B closes it (in settings, B is "back")
                SetOpen(false);
            // While open, the controller can't wander onto the shop or vote panel behind it
            PadNav.ModalPrefix = IsOpen ? "pause." : null;

            if (gameManager == null) gameManager = GameManager.Instance;

            // Tell the host whenever our menu state changes (also re-sends after joining)
            bool connected = gameManager != null && gameManager.IsSpawned;
            if (connected && reportedOpen != IsOpen)
            {
                gameManager.SetPauseServerRpc(IsOpen);
                reportedOpen = IsOpen;
            }
            if (!connected) reportedOpen = false;
        }

        private void SetOpen(bool open)
        {
            IsOpen = open;
            if (!open)
            {
                GameSettings.Save();
                showSettings = false;
            }
        }

        private void OnDisable()
        {
            PadNav.ModalPrefix = null;
            if (IsOpen && gameManager != null && gameManager.IsSpawned)
                gameManager.SetPauseServerRpc(false);
            IsOpen = false;
        }

        // ===================== FPS counter =====================

        private float smoothedDelta = 1f / 60f;
        private GUIStyle fpsStyle;

        private void LateUpdate()
        {
            smoothedDelta = Mathf.Lerp(smoothedDelta, Time.unscaledDeltaTime, 0.05f);
        }

        private void DrawFps(float s)
        {
            if (fpsStyle == null || fpsStyle.fontSize != Mathf.RoundToInt(20 * s))
                fpsStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(20 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.LowerRight };

            float fps = 1f / Mathf.Max(0.0001f, smoothedDelta);
            // The text is rebuilt a few times a second, not every repaint (no garbage per frame)
            if (Time.unscaledTime >= nextFpsText)
            {
                nextFpsText = Time.unscaledTime + 0.25f;
                Game.PerfStats.Start();
                fpsText = $"{fps:0} FPS  {smoothedDelta * 1000f:0.0} ms";
                // Where the frame goes: script/physics time on the main thread, draw batches, garbage
                float main = Game.PerfStats.MainThreadMs;
                long batches = Game.PerfStats.Batches, gc = Game.PerfStats.GcBytes;
                if (main >= 0f) fpsText += $"\nCPU {main:0.0} ms";
                if (batches >= 0) fpsText += $"  {batches} draws";
                if (gc >= 0) fpsText += $"  {gc / 1024f:0.0} KB GC";
            }
            fpsStyle.normal.textColor = fps >= 55f ? new Color(0.5f, 1f, 0.5f) : fps >= 30f ? new Color(1f, 0.85f, 0.3f) : new Color(1f, 0.4f, 0.35f);
            bool twoLines = fpsText.IndexOf('\n') >= 0;
            float height = (twoLines ? 62f : 36f) * s;
            var r = new Rect(Screen.width - 340f * s, Screen.height - height - 10f * s, 320f * s, height);
            GUI.color = new Color(0f, 0f, 0f, 0.45f);
            GUI.DrawTexture(new Rect(r.x + 20f * s, r.y, r.width - 20f * s, r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(r.x, r.y, r.width - 10f * s, r.height), fpsText, fpsStyle);
        }

        private float nextFpsText;
        private string fpsText = "";

        // ===================== Drawing =====================

        private void EnsureStyles(float s)
        {
            if (Mathf.Approximately(styleScale, s)) return;
            styleScale = s;
            title = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(52 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(20 * s), alignment = TextAnchor.MiddleCenter, wordWrap = true };
            small.normal.textColor = new Color(1f, 1f, 1f, 0.7f);
            button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(24 * s), fontStyle = FontStyle.Bold };
            banner = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(44 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        }

        private void OnGUI()
        {
            float fpsScale = Mathf.Max(0.75f, Screen.height / 1080f);
            if (GameSettings.ShowFps && Event.current.type == EventType.Repaint) DrawFps(fpsScale);

            bool othersPaused = !IsOpen && gameManager != null && gameManager.IsPaused;
            if (!IsOpen && !othersPaused) return;

            // The menu is designed for a 1200x720 area and scaled to fit any window
            float s = Mathf.Min(Screen.width / 1240f, Screen.height / 760f);
            s = Mathf.Max(s, 0.45f);
            EnsureStyles(s);
            GUI.depth = -100;

            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            if (othersPaused)
            {
                GUI.Label(new Rect(0, Screen.height * 0.42f, Screen.width, 60f * s), "PAUSED", banner);
                GUI.Label(new Rect(0, Screen.height * 0.42f + 64f * s, Screen.width, 34f * s), $"by {gameManager.PausedBy}  -  resumes in {Mathf.CeilToInt(gameManager.PauseSecondsLeft)}s", small);
                return;
            }

            if (showSettings)
            {
                if (settings.Draw(s)) showSettings = false;
                return;
            }
            DrawMenu(s);
        }

        private readonly SettingsPanel settings = new("pause.settings.");
        private bool showSettings;

        // A column of big buttons: resume, settings, then whatever leaving options fit the situation
        private void DrawMenu(float s)
        {
            bool online = gameManager != null && gameManager.IsSpawned;
            bool isHost = online && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
            bool canRemake = isHost && gameManager.CurrentState != GameState.Lobby;
            int count = 3 + (canRemake || (online && !isHost) ? 1 : 0) + (online ? 1 : 0) + (online ? 0 : 1);

            float w = 520f * s, bh = 62f * s, spacing = 14f * s;
            float h = 150f * s + count * (bh + spacing) + 30f * s;
            var panel = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
            GUI.color = new Color(0.08f, 0.09f, 0.12f, 0.96f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(panel.x, panel.y + 16f * s, w, 64f * s), "PAUSED", title);
            string status = !online ? "Not in a game"
                : gameManager.IsPaused ? $"Paused for everyone  -  resumes in {Mathf.CeilToInt(gameManager.PauseSecondsLeft)}s"
                : "The game is still running! (pause limit reached)";
            GUI.Label(new Rect(panel.x + 20f * s, panel.y + 84f * s, w - 40f * s, 50f * s), status, small);

            float bx = panel.x + 40f * s, bw = w - 80f * s, y = panel.y + 150f * s;
            Rect Next() { var r = new Rect(bx, y, bw, bh); y += bh + spacing; return r; }

            if (PadNav.Button("pause.resume", Next(), $"RESUME  ({Player.GameInput.PromptFor(Player.Prompt.Pause)})", button)) SetOpen(false);
            if (PadNav.Button("pause.settings", Next(), "SETTINGS", button)) showSettings = true;

            if (canRemake)
            {
                if (ConfirmButton(Next(), "remake", "REMAKE"))
                {
                    gameManager.RequestRemakeServerRpc();
                    SetOpen(false);
                }
            }
            else if (online && !isHost)
            {
                if (ConfirmButton(Next(), "hostnew", "LEAVE & HOST NEW")) Leave(true);
            }

            if (online && ConfirmButton(Next(), "leave", isHost ? "END GAME" : "LEAVE GAME")) Leave(false);

            // Off-line (the join screen): back to the title screen. In a game, leave first.
            if (!online && PadNav.Button("pause.mainmenu", Next(), "MAIN MENU", button))
            {
                SetOpen(false);
                SceneLoader.Load(SceneLoader.MainMenuScene);
            }

            if (PadNav.Button("pause.quit", Next(), "QUIT GAME", button)) SceneLoader.Quit();
            PadNav.DrawHints(s);
        }

        private void Leave(bool hostNewLobby)
        {
            SetOpen(false);
            var setup = FindAnyObjectByType<Network.NetworkSetup>();
            if (setup != null) setup.LeaveGame(hostNewLobby);
        }

        // ===================== Widgets =====================

        private string confirmAction;
        private float confirmUntil; // unscaled: time may be frozen

        // Destructive buttons need a second click within 3 seconds
        private bool ConfirmButton(Rect r, string action, string text)
        {
            bool armed = confirmAction == action && Time.unscaledTime < confirmUntil;
            if (!PadNav.Button("pause." + action, r, armed ? (PadNav.Active ? "PRESS AGAIN TO CONFIRM" : "CLICK TO CONFIRM") : text, button)) return false;
            if (armed)
            {
                confirmAction = null;
                return true;
            }
            confirmAction = action;
            confirmUntil = Time.unscaledTime + 3f;
            return false;
        }
    }
}
