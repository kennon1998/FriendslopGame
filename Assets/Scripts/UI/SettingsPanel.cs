using UnityEngine;
using Friendslop.Game;

namespace Friendslop.UI
{
    // The settings screen, shared by the main menu and the pause menu (IMGUI, drawn from their
    // OnGUI). Every change applies right away and is stored in PlayerPrefs (GameSettings);
    // Back saves to disk. Laid out for a 1200x720 panel and scaled by `s`.
    public class SettingsPanel
    {
        private GUIStyle title, label, labelCenter, small, button, valueStyle, section;
        private float styleScale = -1f;
        private string message;
        private float messageUntil; // unscaled: time may be frozen by a pause
        private readonly string idPrefix; // controller focus ids ("pause." keeps the pause menu modal)

        private readonly KeybindsPanel keybinds;
        private bool showKeybinds;

        public SettingsPanel(string idPrefix)
        {
            this.idPrefix = idPrefix;
            keybinds = new KeybindsPanel(idPrefix);
        }

        // Returns true when Back is clicked
        public bool Draw(float s)
        {
            // Keybinds is its own page; its Back returns here
            if (showKeybinds)
            {
                if (keybinds.Draw(s)) showKeybinds = false;
                return false;
            }

            EnsureStyles(s);
            if (PadNav.Cancel()) // B / Circle
            {
                GameSettings.Save();
                return true;
            }
            float w = 1200f * s, h = 720f * s;
            var panel = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
            GUI.color = new Color(0.08f, 0.09f, 0.12f, 0.96f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Color.white;

            float pad = 40f * s, rowH = 46f * s, gap = 40f * s;
            float colW = (w - 2f * pad - gap) / 2f;
            float leftX = panel.x + pad, rightX = leftX + colW + gap;

            GUI.Label(new Rect(panel.x, panel.y + 16f * s, w, 64f * s), "SETTINGS", title);
            float columnsTop = panel.y + 100f * s;

            // ---- Left column: sound + controls ----
            float ly = columnsTop;
            Section(ref ly, leftX, colW, s, "SOUND");
            GameSettings.MasterVolume = Slider(ref ly, leftX, colW, rowH, s, "Master volume", GameSettings.MasterVolume, 0f, 1f, $"{GameSettings.MasterVolume * 100f:0}%");
            GameSettings.EffectsVolume = Slider(ref ly, leftX, colW, rowH, s, "SFX volume", GameSettings.EffectsVolume, 0f, 1f, $"{GameSettings.EffectsVolume * 100f:0}%");
            GameSettings.MusicVolume = Slider(ref ly, leftX, colW, rowH, s, "Music volume", GameSettings.MusicVolume, 0f, 1f, $"{GameSettings.MusicVolume * 100f:0}%");
            ly += 16f * s;
            Section(ref ly, leftX, colW, s, "CONTROLS");
            GameSettings.MouseSensitivity = Slider(ref ly, leftX, colW, rowH, s, "Look sensitivity", GameSettings.MouseSensitivity, 0.1f, 3f, $"{GameSettings.MouseSensitivity:0.00}x");
            GameSettings.FieldOfView = Mathf.Round(Slider(ref ly, leftX, colW, rowH, s, "Field of view", GameSettings.FieldOfView, 55f, 110f, $"{GameSettings.FieldOfView:0}°"));
            GUI.Label(new Rect(leftX, ly, colW * 0.42f, rowH), "Keybinds", label);
            if (PadNav.Button(idPrefix + "keybinds", new Rect(leftX + colW * 0.44f, ly + 4f * s, colW * 0.56f, rowH - 8f * s), "CHANGE KEYS...", button))
                showKeybinds = true;
            ly += rowH + 6f * s;

            // ---- Right column: display + graphics ----
            float ry = columnsTop;
            Section(ref ry, rightX, colW, s, "GRAPHICS");

            var resolutions = GameSettings.Resolutions;
            int ri = GameSettings.ResolutionIndex;
            int newRi = Selector(ref ry, rightX, colW, rowH, s, "Resolution", $"{resolutions[ri].width} x {resolutions[ri].height}", ri, resolutions.Length);
            if (newRi != ri) GameSettings.ResolutionIndex = newRi;

            bool v;
            if ((v = Toggle(ref ry, rightX, colW, rowH, s, "Fullscreen", GameSettings.Fullscreen)) != GameSettings.Fullscreen) GameSettings.Fullscreen = v;

            int q = GameSettings.QualityTier;
            int newQ = Selector(ref ry, rightX, colW, rowH, s, "Quality", GameSettings.QualityTierNames[q], q, GameSettings.QualityTierNames.Length);
            if (newQ != q) GameSettings.QualityTier = newQ;

            var options = GameSettings.FrameLimitOptions;
            int fi = Mathf.Max(0, System.Array.IndexOf(options, GameSettings.FrameLimit));
            string limitText = (options[fi] == 0 ? "Unlimited" : $"{options[fi]} FPS") + (GameSettings.VSync ? " (V-Sync)" : "");
            int newFi = Selector(ref ry, rightX, colW, rowH, s, "Frame limit", limitText, fi, options.Length);
            if (newFi != fi) GameSettings.FrameLimit = options[newFi];

            if ((v = Toggle(ref ry, rightX, colW, rowH, s, "V-Sync", GameSettings.VSync)) != GameSettings.VSync) GameSettings.VSync = v;
            if ((v = Toggle(ref ry, rightX, colW, rowH, s, "Shadows", GameSettings.Shadows)) != GameSettings.Shadows) GameSettings.Shadows = v;
            if ((v = Toggle(ref ry, rightX, colW, rowH, s, "Show FPS", GameSettings.ShowFps)) != GameSettings.ShowFps) GameSettings.ShowFps = v;

            // ---- Bottom row: reset / back ----
            float fullW = w - 2f * pad, half = (fullW - 20f * s) / 2f, bh = 58f * s;
            float bottomY = panel.yMax - pad - bh;
            if (Time.unscaledTime < messageUntil)
            {
                var ok = new GUIStyle(small);
                ok.normal.textColor = new Color(0.5f, 1f, 0.6f);
                GUI.Label(new Rect(leftX, bottomY - 36f * s, fullW, 28f * s), message, ok);
            }
            if (PadNav.Button(idPrefix + "reset", new Rect(leftX, bottomY, half, bh), "RESET TO DEFAULTS", button))
            {
                GameSettings.ResetToDefaults();
                message = "Settings reset to defaults";
                messageUntil = Time.unscaledTime + 2f;
            }
            if (PadNav.Button(idPrefix + "back", new Rect(leftX + half + 20f * s, bottomY, half, bh), "BACK", button))
            {
                GameSettings.Save();
                return true;
            }
            PadNav.DrawHints(s);
            return false;
        }

        // ===================== Widgets =====================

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
        }

        private void Section(ref float y, float x, float w, float s, string name)
        {
            GUI.Label(new Rect(x, y, w, 34f * s), name, section);
            GUI.color = new Color(0.55f, 0.8f, 1f, 0.35f);
            GUI.DrawTexture(new Rect(x, y + 34f * s, w, 2f), Texture2D.whiteTexture);
            GUI.color = Color.white;
            y += 44f * s;
        }

        // Each widget also takes controller focus (PadNav): left/right on sliders and pickers, A on toggles

        private float Slider(ref float y, float x, float w, float rowH, float s, string name, float value, float min, float max, string shown)
        {
            GUI.Label(new Rect(x, y, w * 0.42f, rowH), name, label);
            float result = PadNav.Slider(idPrefix + name, new Rect(x, y, w, rowH), new Rect(x + w * 0.44f, y + rowH * 0.4f, w * 0.38f, rowH * 0.3f), value, min, max);
            GUI.Label(new Rect(x + w * 0.82f, y, w * 0.18f, rowH), shown, valueStyle);
            y += rowH + 6f * s;
            return result;
        }

        private bool Toggle(ref float y, float x, float w, float rowH, float s, string name, bool value)
        {
            GUI.Label(new Rect(x, y, w * 0.42f, rowH), name, label);
            bool clicked = PadNav.Button(idPrefix + name, new Rect(x + w * 0.44f, y + 4f * s, w * 0.56f, rowH - 8f * s), value ? "ON" : "OFF", button);
            y += rowH + 6f * s;
            return clicked ? !value : value;
        }

        // "< text >" picker over `count` options; returns the new index
        private int Selector(ref float y, float x, float w, float rowH, float s, string name, string text, int index, int count)
        {
            GUI.Label(new Rect(x, y, w * 0.42f, rowH), name, label);
            float bx = x + w * 0.44f, bw = w * 0.56f, arrow = 46f * s;
            int result = PadNav.Picker(idPrefix + name, new Rect(bx, y + 4f * s, bw, rowH - 8f * s), index, count);
            if (GUI.Button(new Rect(bx, y + 4f * s, arrow, rowH - 8f * s), "<", button) && index > 0) result = index - 1;
            GUI.Label(new Rect(bx + arrow, y, bw - 2f * arrow, rowH), text, labelCenter);
            if (GUI.Button(new Rect(bx + bw - arrow, y + 4f * s, arrow, rowH - 8f * s), ">", button) && index < count - 1) result = index + 1;
            y += rowH + 6f * s;
            return result;
        }
    }
}
