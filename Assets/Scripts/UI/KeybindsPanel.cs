using UnityEngine;
using UnityEngine.InputSystem;
using Friendslop.Player;

namespace Friendslop.UI
{
    // Settings > Keybinds (main menu and pause menu): every rebindable action with its keyboard /
    // mouse key and its controller button. Click one (or A on it) and press the new key; Esc /
    // Start cancels. Taking a key another action uses swaps them. Saved by GameInput. IMGUI, laid
    // out for the same 1200x720 panel as SettingsPanel and scaled by `s`.
    public class KeybindsPanel
    {
        private GUIStyle title, header, label, button, waiting, small;
        private float styleScale = -1f;
        private readonly string idPrefix;

        // A click / A press asks to rebind; it starts once that button is let go, so the click
        // itself isn't taken as the new key
        private GameInput.Rebindable pending, active;
        private bool pendingPad, activePad;

        public KeybindsPanel(string idPrefix) => this.idPrefix = idPrefix + "keys.";

        // Returns true when Back is clicked
        public bool Draw(float s)
        {
            EnsureStyles(s);
            StartPendingRebind();
            if (!GameInput.IsRebinding) active = null;
            if (!GameInput.IsRebinding && PadNav.Cancel()) return true; // B / Circle

            float w = 1200f * s, h = 720f * s;
            var panel = new Rect((Screen.width - w) / 2f, (Screen.height - h) / 2f, w, h);
            GUI.color = new Color(0.08f, 0.09f, 0.12f, 0.97f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Color.white;

            float pad = 40f * s;
            GUI.Label(new Rect(panel.x, panel.y + 10f * s, w, 56f * s), "KEYBINDS", title);

            float labelX = panel.x + pad, labelW = 380f * s;
            float colW = (w - 2f * pad - labelW - 20f * s) / 2f;
            float keyX = labelX + labelW + 10f * s, padX = keyX + colW + 10f * s;
            float y = panel.y + 72f * s;
            GUI.Label(new Rect(labelX, y, labelW, 28f * s), "ACTION", header);
            GUI.Label(new Rect(keyX, y, colW, 28f * s), "KEYBOARD / MOUSE", header);
            GUI.Label(new Rect(padX, y, colW, 28f * s), "CONTROLLER", header);
            y += 32f * s;

            var rows = GameInput.Rebindables;
            float rowH = 29f * s;
            for (int i = 0; i < rows.Count; i++, y += rowH + 1f * s)
            {
                var r = rows[i];
                if (i % 2 == 0)
                {
                    GUI.color = new Color(1f, 1f, 1f, 0.04f);
                    GUI.DrawTexture(new Rect(labelX - 8f * s, y, w - 2f * pad + 16f * s, rowH), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                }
                GUI.Label(new Rect(labelX, y, labelW, rowH), r.label, label);
                Cell(r, false, new Rect(keyX, y + 1f * s, colW, rowH - 2f * s), i);
                Cell(r, true, new Rect(padX, y + 1f * s, colW, rowH - 2f * s), i);
            }

            // Bottom: reset / back, and what to do while waiting for a key
            float fullW = w - 2f * pad, half = (fullW - 20f * s) / 2f, bh = 52f * s;
            float bottomY = panel.yMax - 24f * s - bh;
            string hint = GameInput.IsRebinding
                ? (activePad ? "Press a controller button   (Start cancels)" : "Press a key or mouse button   (Esc cancels)")
                : "Pick a key to change it. Taking a key another action uses swaps the two.";
            GUI.Label(new Rect(labelX, bottomY - 30f * s, fullW, 26f * s), hint, GameInput.IsRebinding ? waiting : small);

            GUI.enabled = !GameInput.IsRebinding;
            if (PadNav.Button(idPrefix + "reset", new Rect(labelX, bottomY, half, bh), "RESET TO DEFAULTS", button))
                GameInput.ResetBindings();
            bool back = PadNav.Button(idPrefix + "back", new Rect(labelX + half + 20f * s, bottomY, half, bh), "BACK", button);
            GUI.enabled = true;
            PadNav.DrawHints(s);
            return back;
        }

        private void Cell(GameInput.Rebindable r, bool gamepad, Rect rect, int row)
        {
            int index = gamepad ? r.padIndex : r.keyIndex;
            bool waitingHere = GameInput.IsRebinding && active == r && activePad == gamepad;
            string text = waitingHere ? "press..." : GameInput.BindingLabel(r, gamepad);
            if (index < 0)
            {
                // Not rebindable here (the stick, or the shared controller sabotage button)
                GUI.Label(rect, text, small);
                return;
            }
            GUI.enabled = !GameInput.IsRebinding;
            GUI.backgroundColor = waitingHere ? new Color(1f, 0.8f, 0.3f) : Color.white;
            if (PadNav.Button($"{idPrefix}{row}.{(gamepad ? "pad" : "key")}", rect, text, button))
            {
                pending = r;
                pendingPad = gamepad;
            }
            GUI.backgroundColor = Color.white;
            GUI.enabled = true;
        }

        private void StartPendingRebind()
        {
            if (pending == null || GameInput.IsRebinding) return;
            if (Mouse.current != null && Mouse.current.leftButton.isPressed) return;
            if (Gamepad.current != null && Gamepad.current.buttonSouth.isPressed) return;
            if (Keyboard.current != null && (Keyboard.current.enterKey.isPressed || Keyboard.current.spaceKey.isPressed)) return;
            active = pending;
            activePad = pendingPad;
            pending = null;
            GameInput.StartRebind(active, activePad);
        }

        private void EnsureStyles(float s)
        {
            if (Mathf.Approximately(styleScale, s)) return;
            styleScale = s;
            title = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(46 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            header = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(18 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            header.normal.textColor = new Color(0.55f, 0.8f, 1f);
            label = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(20 * s), alignment = TextAnchor.MiddleLeft };
            button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(18 * s), fontStyle = FontStyle.Bold };
            small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(17 * s), alignment = TextAnchor.MiddleCenter };
            small.normal.textColor = new Color(1f, 1f, 1f, 0.55f);
            waiting = new GUIStyle(small);
            waiting.normal.textColor = new Color(1f, 0.85f, 0.35f);
        }
    }
}
