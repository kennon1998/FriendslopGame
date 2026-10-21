using UnityEngine;
using Unity.Netcode;
using Friendslop.Game;

namespace Friendslop.UI
{
    // Esc menu: resume, sound, controls and graphics options, quit.
    // Solo (host with nobody else connected) the whole game freezes; online it can't pause
    // for everyone, so your cat just stops while the world keeps running.
    public class PauseMenu : MonoBehaviour
    {
        public static bool IsOpen { get; private set; }

        private bool frozeTime;
        private string savedMessage;
        private float savedMessageUntil; // unscaled: the game may be frozen while this shows
        private GUIStyle title, label, small, button, valueStyle;
        private float styleScale;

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

            // Keep the freeze in sync if someone joins a solo game while it's paused
            if (IsOpen) ApplyFreeze(ShouldFreeze());
        }

        private static bool ShouldFreeze()
        {
            var nm = NetworkManager.Singleton;
            return nm != null && nm.IsServer && nm.IsListening && nm.ConnectedClientsIds.Count <= 1;
        }

        private void SetOpen(bool open)
        {
            IsOpen = open;
            if (open)
            {
                ApplyFreeze(ShouldFreeze());
            }
            else
            {
                ApplyFreeze(false);
                GameSettings.Save();
            }
        }

        private void ApplyFreeze(bool freeze)
        {
            if (freeze == frozeTime) return;
            frozeTime = freeze;
            Time.timeScale = freeze ? 0f : 1f;
        }

        private void OnDisable()
        {
            if (frozeTime) Time.timeScale = 1f;
            frozeTime = false;
            IsOpen = false;
        }

        // ===================== Drawing =====================

        private void EnsureStyles(float s)
        {
            if (title != null && Mathf.Approximately(styleScale, s)) return;
            styleScale = s;
            title = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(52 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            label = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(26 * s), alignment = TextAnchor.MiddleLeft };
            valueStyle = new GUIStyle(label) { alignment = TextAnchor.MiddleRight };
            small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(20 * s), alignment = TextAnchor.MiddleCenter, wordWrap = true };
            small.normal.textColor = new Color(1f, 1f, 1f, 0.7f);
            button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(26 * s), fontStyle = FontStyle.Bold };
        }

        // ----- FPS counter (smoothed so it's readable) -----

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

        private void OnGUI()
        {
            float s = Mathf.Max(0.75f, Screen.height / 1080f);
            if (GameSettings.ShowFps && Event.current.type == EventType.Repaint) DrawFps(s);
            if (!IsOpen) return;

            EnsureStyles(s);
            GUI.depth = -100;

            // Dim everything behind the menu
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
            GUI.color = Color.white;

            float w = Mathf.Min(Screen.width - 40f, 720f * s), h = Mathf.Min(Screen.height - 20f, 1060f * s);
            var panel = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
            GUI.color = new Color(0.08f, 0.09f, 0.12f, 0.95f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Color.white;

            float pad = 36f * s, rowH = 46f * s, x = panel.x + pad, cw = w - 2f * pad;
            float y = panel.y + 20f * s;

            GUI.Label(new Rect(panel.x, y, w, 70f * s), "PAUSED", title);
            y += 70f * s;
            GUI.Label(new Rect(x, y, cw, 30f * s), frozeTime ? "Game frozen (solo)" : "Online: the game keeps running while you're paused", small);
            y += 42f * s;

            if (GUI.Button(new Rect(x, y, cw, 56f * s), "RESUME  (Esc)", button)) SetOpen(false);
            y += 76f * s;

            // ---- Sound ----
            Section(ref y, x, cw, s, "SOUND");
            GameSettings.MasterVolume = Slider(ref y, x, cw, rowH, s, "Master volume", GameSettings.MasterVolume, 0f, 1f, $"{GameSettings.MasterVolume * 100f:0}%");
            GameSettings.EffectsVolume = Slider(ref y, x, cw, rowH, s, "Effects volume", GameSettings.EffectsVolume, 0f, 1f, $"{GameSettings.EffectsVolume * 100f:0}%");

            // ---- Controls ----
            Section(ref y, x, cw, s, "CONTROLS");
            GameSettings.MouseSensitivity = Slider(ref y, x, cw, rowH, s, "Mouse sensitivity", GameSettings.MouseSensitivity, 0.1f, 3f, $"{GameSettings.MouseSensitivity:0.00}x");

            // ---- Graphics ----
            Section(ref y, x, cw, s, "GRAPHICS");
            GameSettings.FieldOfView = Mathf.Round(Slider(ref y, x, cw, rowH, s, "Field of view", GameSettings.FieldOfView, 55f, 110f, $"{GameSettings.FieldOfView:0}°"));

            // Quality: < name >
            var names = QualitySettings.names;
            int q = GameSettings.QualityLevel;
            GUI.Label(new Rect(x, y, cw * 0.45f, rowH), "Quality", label);
            float bx = x + cw * 0.45f, bw = cw * 0.55f, arrow = 52f * s;
            if (GUI.Button(new Rect(bx, y + 4f * s, arrow, rowH - 8f * s), "<", button) && q > 0) GameSettings.QualityLevel = q - 1;
            GUI.Label(new Rect(bx + arrow, y, bw - 2f * arrow, rowH), names.Length > 0 ? names[GameSettings.QualityLevel] : "-", new GUIStyle(label) { alignment = TextAnchor.MiddleCenter });
            if (GUI.Button(new Rect(bx + bw - arrow, y + 4f * s, arrow, rowH - 8f * s), ">", button) && q < names.Length - 1) GameSettings.QualityLevel = q + 1;
            y += rowH + 6f * s;

            bool fullscreen = Toggle(ref y, x, cw, rowH, s, "Fullscreen", GameSettings.Fullscreen);
            if (fullscreen != GameSettings.Fullscreen) GameSettings.Fullscreen = fullscreen;
            bool vsync = Toggle(ref y, x, cw, rowH, s, "V-Sync", GameSettings.VSync);
            if (vsync != GameSettings.VSync) GameSettings.VSync = vsync;

            // Frame limit: < value >  (V-Sync overrides it, so say so)
            var options = GameSettings.FrameLimitOptions;
            int current = System.Array.IndexOf(options, GameSettings.FrameLimit);
            if (current < 0) current = 0;
            string limitText = options[current] == 0 ? "Unlimited" : $"{options[current]} FPS";
            if (GameSettings.VSync) limitText += "  (V-Sync on)";
            GUI.Label(new Rect(x, y, cw * 0.45f, rowH), "Frame limit", label);
            float fx = x + cw * 0.45f, fw = cw * 0.55f, farrow = 52f * s;
            if (GUI.Button(new Rect(fx, y + 4f * s, farrow, rowH - 8f * s), "<", button) && current > 0) GameSettings.FrameLimit = options[current - 1];
            GUI.Label(new Rect(fx + farrow, y, fw - 2f * farrow, rowH), limitText, new GUIStyle(label) { alignment = TextAnchor.MiddleCenter, fontSize = Mathf.RoundToInt(22 * s) });
            if (GUI.Button(new Rect(fx + fw - farrow, y + 4f * s, farrow, rowH - 8f * s), ">", button) && current < options.Length - 1) GameSettings.FrameLimit = options[current + 1];
            y += rowH + 6f * s;

            bool shadows = Toggle(ref y, x, cw, rowH, s, "Shadows", GameSettings.Shadows);
            if (shadows != GameSettings.Shadows) GameSettings.Shadows = shadows;
            bool showFps = Toggle(ref y, x, cw, rowH, s, "Show FPS", GameSettings.ShowFps);
            if (showFps != GameSettings.ShowFps) GameSettings.ShowFps = showFps;

            // ---- Save / reset ----
            float saveY = panel.yMax - 152f * s;
            float half = (cw - 16f * s) / 2f;
            if (GUI.Button(new Rect(x, saveY, half, 56f * s), "SAVE SETTINGS", button))
            {
                GameSettings.Save();
                savedMessage = "Settings saved";
                savedMessageUntil = Time.unscaledTime + 2f;
            }
            if (GUI.Button(new Rect(x + half + 16f * s, saveY, half, 56f * s), "RESET TO DEFAULTS", button))
            {
                GameSettings.ResetToDefaults();
                savedMessage = "Settings reset to defaults";
                savedMessageUntil = Time.unscaledTime + 2f;
            }
            if (Time.unscaledTime < savedMessageUntil)
            {
                var ok = new GUIStyle(small);
                ok.normal.textColor = new Color(0.5f, 1f, 0.6f);
                GUI.Label(new Rect(x, saveY - 34f * s, cw, 30f * s), savedMessage, ok);
            }

            // ---- Quit ----
            float quitY = panel.yMax - 76f * s;
            if (GUI.Button(new Rect(x, quitY, cw, 56f * s), "QUIT GAME", button))
            {
                GameSettings.Save();
#if UNITY_EDITOR
                UnityEditor.EditorApplication.isPlaying = false;
#else
                Application.Quit();
#endif
            }
        }

        private void Section(ref float y, float x, float w, float s, string name)
        {
            var style = new GUIStyle(label) { fontStyle = FontStyle.Bold };
            style.normal.textColor = new Color(0.55f, 0.8f, 1f);
            GUI.Label(new Rect(x, y, w, 36f * s), name, style);
            y += 40f * s;
        }

        private float Slider(ref float y, float x, float w, float rowH, float s, string name, float value, float min, float max, string shown)
        {
            GUI.Label(new Rect(x, y, w * 0.4f, rowH), name, label);
            float result = GUI.HorizontalSlider(new Rect(x + w * 0.42f, y + rowH * 0.4f, w * 0.43f, rowH * 0.3f), value, min, max);
            GUI.Label(new Rect(x + w * 0.85f, y, w * 0.15f, rowH), shown, valueStyle);
            y += rowH + 4f * s;
            return result;
        }

        private bool Toggle(ref float y, float x, float w, float rowH, float s, string name, bool value)
        {
            GUI.Label(new Rect(x, y, w * 0.45f, rowH), name, label);
            float bw = w * 0.55f;
            bool clicked = GUI.Button(new Rect(x + w * 0.45f, y + 4f * s, bw, rowH - 8f * s), value ? "ON" : "OFF", button);
            y += rowH + 6f * s;
            return clicked ? !value : value;
        }
    }
}
