using UnityEngine;
using Unity.Netcode;
using Friendslop.Game;

namespace Friendslop.UI
{
    // Esc menu. Opening it pauses the game for everyone (GameManager freezes time on every peer);
    // others see who paused. Pauses are time-limited with a cooldown (GameManager decides). Settings: sound, controls, graphics, frame limit; save/reset; quit.
    public class PauseMenu : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }

        private GameManager gameManager;
        private bool reportedOpen;
        private string savedMessage;
        private float savedMessageUntil; // unscaled: time is frozen while the menu is open

        private GUIStyle title, label, labelCenter, small, button, valueStyle, section, banner;
        private float styleScale = -1f;

        public static void Ensure()
        {
            if (FindAnyObjectByType<PauseMenu>() == null)
                new GameObject("PauseMenu").AddComponent<PauseMenu>();
        }

        private void Awake()
        {
            GameSettings.ApplyAll();
        }

        private void Update()
        {
            if (Input.GetKeyDown(KeyCode.Escape))
                SetOpen(!IsOpen);

            if (gameManager == null) gameManager = FindAnyObjectByType<GameManager>();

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
            if (!open) GameSettings.Save();
        }

        private void OnDisable()
        {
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
            fpsStyle.normal.textColor = fps >= 55f ? new Color(0.5f, 1f, 0.5f) : fps >= 30f ? new Color(1f, 0.85f, 0.3f) : new Color(1f, 0.4f, 0.35f);
            var r = new Rect(Screen.width - 260f * s, Screen.height - 46f * s, 240f * s, 36f * s);
            GUI.color = new Color(0f, 0f, 0f, 0.45f);
            GUI.DrawTexture(new Rect(r.x + 60f * s, r.y, r.width - 60f * s, r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(new Rect(r.x, r.y, r.width - 10f * s, r.height), $"{fps:0} FPS  {smoothedDelta * 1000f:0.0} ms", fpsStyle);
        }

        // ===================== Drawing =====================

        private void EnsureStyles(float s)
        {
            if (Mathf.Approximately(styleScale, s)) return;
            styleScale = s;
            title = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(52 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            label = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(24 * s), alignment = TextAnchor.MiddleLeft };
            labelCenter = new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(22 * s) };
            valueStyle = new GUIStyle(label) { alignment = TextAnchor.MiddleRight };
            small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(20 * s), alignment = TextAnchor.MiddleCenter, wordWrap = true };
            small.normal.textColor = new Color(1f, 1f, 1f, 0.7f);
            button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(24 * s), fontStyle = FontStyle.Bold };
            section = new GUIStyle(label) { fontStyle = FontStyle.Bold };
            section.normal.textColor = new Color(0.55f, 0.8f, 1f);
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

            DrawMenu(s);
        }

        private void DrawMenu(float s)
        {
            float w = 1200f * s, h = 720f * s;
            var panel = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
            GUI.color = new Color(0.08f, 0.09f, 0.12f, 0.96f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Color.white;

            float pad = 40f * s, rowH = 46f * s, gap = 40f * s;
            float colW = (w - 2f * pad - gap) / 2f;
            float leftX = panel.x + pad, rightX = leftX + colW + gap;

            // ---- Header ----
            float y = panel.y + 16f * s;
            GUI.Label(new Rect(panel.x, y, w, 64f * s), "PAUSED", title);
            y += 64f * s;
            bool online = gameManager != null && gameManager.IsSpawned;
            string status = !online ? "Settings"
                : gameManager.IsPaused ? $"The game is paused for everyone  -  resumes in {Mathf.CeilToInt(gameManager.PauseSecondsLeft)}s"
                : "The game is still running! (pause limit reached)";
            GUI.Label(new Rect(panel.x, y, w, 30f * s), status, small);
            float columnsTop = y + 46f * s;

            // ---- Left column: sound + controls ----
            float ly = columnsTop;
            Section(ref ly, leftX, colW, s, "SOUND");
            GameSettings.MasterVolume = Slider(ref ly, leftX, colW, rowH, s, "Master volume", GameSettings.MasterVolume, 0f, 1f, $"{GameSettings.MasterVolume * 100f:0}%");
            GameSettings.EffectsVolume = Slider(ref ly, leftX, colW, rowH, s, "Effects volume", GameSettings.EffectsVolume, 0f, 1f, $"{GameSettings.EffectsVolume * 100f:0}%");
            GameSettings.MusicVolume = Slider(ref ly, leftX, colW, rowH, s, "Music volume", GameSettings.MusicVolume, 0f, 1f, $"{GameSettings.MusicVolume * 100f:0}%");
            ly += 16f * s;
            Section(ref ly, leftX, colW, s, "CONTROLS");
            GameSettings.MouseSensitivity = Slider(ref ly, leftX, colW, rowH, s, "Mouse sensitivity", GameSettings.MouseSensitivity, 0.1f, 3f, $"{GameSettings.MouseSensitivity:0.00}x");
            GameSettings.FieldOfView = Mathf.Round(Slider(ref ly, leftX, colW, rowH, s, "Field of view", GameSettings.FieldOfView, 55f, 110f, $"{GameSettings.FieldOfView:0}°"));

            // ---- Right column: graphics ----
            float ry = columnsTop;
            Section(ref ry, rightX, colW, s, "GRAPHICS");

            var names = QualitySettings.names;
            int q = GameSettings.QualityLevel;
            int newQ = Selector(ref ry, rightX, colW, rowH, s, "Quality", names.Length > 0 ? names[q] : "-", q, names.Length);
            if (newQ != q) GameSettings.QualityLevel = newQ;

            var options = GameSettings.FrameLimitOptions;
            int fi = Mathf.Max(0, System.Array.IndexOf(options, GameSettings.FrameLimit));
            string limitText = (options[fi] == 0 ? "Unlimited" : $"{options[fi]} FPS") + (GameSettings.VSync ? " (V-Sync)" : "");
            int newFi = Selector(ref ry, rightX, colW, rowH, s, "Frame limit", limitText, fi, options.Length);
            if (newFi != fi) GameSettings.FrameLimit = options[newFi];

            bool v;
            if ((v = Toggle(ref ry, rightX, colW, rowH, s, "V-Sync", GameSettings.VSync)) != GameSettings.VSync) GameSettings.VSync = v;
            if ((v = Toggle(ref ry, rightX, colW, rowH, s, "Fullscreen", GameSettings.Fullscreen)) != GameSettings.Fullscreen) GameSettings.Fullscreen = v;
            if ((v = Toggle(ref ry, rightX, colW, rowH, s, "Shadows", GameSettings.Shadows)) != GameSettings.Shadows) GameSettings.Shadows = v;
            if ((v = Toggle(ref ry, rightX, colW, rowH, s, "Show FPS", GameSettings.ShowFps)) != GameSettings.ShowFps) GameSettings.ShowFps = v;

            // ---- Save / reset: directly under the settings ----
            float contentBottom = Mathf.Max(ly, ry) + 20f * s;
            float fullW = w - 2f * pad, half = (fullW - 20f * s) / 2f;
            if (Time.unscaledTime < savedMessageUntil)
            {
                var ok = new GUIStyle(small);
                ok.normal.textColor = new Color(0.5f, 1f, 0.6f);
                GUI.Label(new Rect(leftX, contentBottom - 6f * s, fullW, 28f * s), savedMessage, ok);
            }
            float saveY = contentBottom + 24f * s;
            if (GUI.Button(new Rect(leftX, saveY, half, 54f * s), "SAVE SETTINGS", button))
            {
                GameSettings.Save();
                savedMessage = "Settings saved";
                savedMessageUntil = Time.unscaledTime + 2f;
            }
            if (GUI.Button(new Rect(leftX + half + 20f * s, saveY, half, 54f * s), "RESET TO DEFAULTS", button))
            {
                GameSettings.ResetToDefaults();
                savedMessage = "Settings reset to defaults";
                savedMessageUntil = Time.unscaledTime + 2f;
            }

            // ---- Resume / remake / leave / quit: bottom of the menu ----
            bool isHost = online && NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer;
            bool canRemake = isHost && gameManager.CurrentState != GameState.Lobby;
            int count = 2 + (online ? 1 : 0) + (online && (canRemake || !isHost) ? 1 : 0);
            float bw = (fullW - 20f * s * (count - 1)) / count, bh = 58f * s;
            float bottomY = panel.yMax - pad - bh;
            float bx = leftX;

            if (GUI.Button(new Rect(bx, bottomY, bw, bh), "RESUME  (Esc)", button)) SetOpen(false);
            bx += bw + 20f * s;

            if (canRemake)
            {
                if (ConfirmButton(new Rect(bx, bottomY, bw, bh), "remake", "REMAKE"))
                {
                    gameManager.RequestRemakeServerRpc();
                    SetOpen(false);
                }
                bx += bw + 20f * s;
            }
            else if (online && !isHost)
            {
                if (ConfirmButton(new Rect(bx, bottomY, bw, bh), "hostnew", "LEAVE & HOST NEW"))
                    Leave(true);
                bx += bw + 20f * s;
            }

            if (online)
            {
                if (ConfirmButton(new Rect(bx, bottomY, bw, bh), "leave", isHost ? "END GAME" : "LEAVE GAME"))
                    Leave(false);
                bx += bw + 20f * s;
            }

            if (GUI.Button(new Rect(bx, bottomY, bw, bh), "QUIT GAME", button))
            {
                GameSettings.Save();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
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
            if (!GUI.Button(r, armed ? "CLICK TO CONFIRM" : text, button)) return false;
            if (armed)
            {
                confirmAction = null;
                return true;
            }
            confirmAction = action;
            confirmUntil = Time.unscaledTime + 3f;
            return false;
        }

        private void Section(ref float y, float x, float w, float s, string name)
        {
            GUI.Label(new Rect(x, y, w, 34f * s), name, section);
            GUI.color = new Color(0.55f, 0.8f, 1f, 0.35f);
            GUI.DrawTexture(new Rect(x, y + 34f * s, w, 2f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            y += 44f * s;
        }

        private float Slider(ref float y, float x, float w, float rowH, float s, string name, float value, float min, float max, string shown)
        {
            GUI.Label(new Rect(x, y, w * 0.42f, rowH), name, label);
            float result = GUI.HorizontalSlider(new Rect(x + w * 0.44f, y + rowH * 0.4f, w * 0.38f, rowH * 0.3f), value, min, max);
            GUI.Label(new Rect(x + w * 0.82f, y, w * 0.18f, rowH), shown, valueStyle);
            y += rowH + 6f * s;
            return result;
        }

        private bool Toggle(ref float y, float x, float w, float rowH, float s, string name, bool value)
        {
            GUI.Label(new Rect(x, y, w * 0.42f, rowH), name, label);
            bool clicked = GUI.Button(new Rect(x + w * 0.44f, y + 4f * s, w * 0.56f, rowH - 8f * s), value ? "ON" : "OFF", button);
            y += rowH + 6f * s;
            return clicked ? !value : value;
        }

        // "< text >" picker over `count` options; returns the new index
        private int Selector(ref float y, float x, float w, float rowH, float s, string name, string text, int index, int count)
        {
            GUI.Label(new Rect(x, y, w * 0.42f, rowH), name, label);
            float bx = x + w * 0.44f, bw = w * 0.56f, arrow = 46f * s;
            int result = index;
            if (GUI.Button(new Rect(bx, y + 4f * s, arrow, rowH - 8f * s), "<", button) && index > 0) result = index - 1;
            GUI.Label(new Rect(bx + arrow, y, bw - 2f * arrow, rowH), text, labelCenter);
            if (GUI.Button(new Rect(bx + bw - arrow, y + 4f * s, arrow, rowH - 8f * s), ">", button) && index < count - 1) result = index + 1;
            y += rowH + 6f * s;
            return result;
        }
    }
}
