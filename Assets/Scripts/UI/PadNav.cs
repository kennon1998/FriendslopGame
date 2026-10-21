using System.Collections.Generic;
using UnityEngine;
using Friendslop.Player;

namespace Friendslop.UI
{
    // Controller navigation for the IMGUI screens (main menu, pause, settings, shop, map vote),
    // which Unity's EventSystem can't drive. Widgets register their rectangle as they draw; the
    // D-pad / left stick moves a highlight to the nearest widget in that direction (across every
    // screen showing at once), A presses it, left/right adjusts sliders and pickers, B is read by
    // each screen as "back". Mouse use is unchanged; all of this only runs while the last input
    // came from a gamepad.
    public static class PadNav
    {
        class Item
        {
            public string id;
            public Rect rect;
            public bool horizontal; // left/right adjusts it instead of moving the focus
        }

        static readonly List<Item> building = new(); // registered so far this frame
        static List<Item> items = new();             // last frame's widgets: what navigation moves between
        static int buildFrame = -1, stepFrame = -1, submitFrame = -1, cancelFrame = -1;
        static string focused;
        static Vector2Int heldDirection;
        static float repeatAt;

        public static bool Active => GameInput.UsingGamepad;

        // The direction pressed this frame (with auto-repeat while held), or zero
        public static Vector2Int FrameDirection { get; private set; }

        // ===================== Widgets =====================

        public static bool Button(string id, Rect rect, string text, GUIStyle style) =>
            Button(id, rect, new GUIContent(text), style);

        public static bool Button(string id, Rect rect, GUIContent content, GUIStyle style)
        {
            bool focus = Track(id, rect, false);
            bool clicked = GUI.Button(rect, content, style);
            if (focus && GUI.enabled && Submit()) clicked = true;
            return clicked;
        }

        // A slider; `row` is what gets highlighted (the whole settings row, not just the bar)
        public static float Slider(string id, Rect row, Rect bar, float value, float min, float max)
        {
            bool focus = Track(id, row, true);
            float result = GUI.HorizontalSlider(bar, value, min, max);
            if (focus && Event.current.type == EventType.Repaint)
            {
                float x = GameInput.Navigate.x;
                if (Mathf.Abs(x) > 0.3f) result = Mathf.Clamp(result + Mathf.Sign(x) * (max - min) * 0.6f * Time.unscaledDeltaTime, min, max);
            }
            return result;
        }

        // A "< value >" picker row: left/right steps through `count` options
        public static int Picker(string id, Rect row, int index, int count)
        {
            bool focus = Track(id, row, true);
            if (focus && Event.current.type == EventType.Repaint && FrameDirection.x != 0)
                index = Mathf.Clamp(index + FrameDirection.x, 0, count - 1);
            return index;
        }

        public static bool IsFocused(string id) => Active && focused == id;

        // Something drawn elsewhere (a uGUI button) that the focus can land on; true when A is pressed on it
        public static bool Region(string id, Rect rect)
        {
            bool focus = Track(id, rect, false);
            return focus && Submit();
        }

        // While set (e.g. "pause."), only widgets whose id starts with it can take the focus: the
        // pause menu keeps the shop behind it out of reach. Set from Update, before anything draws.
        public static string ModalPrefix { get; set; }

        // B / Circle, handed out once per frame (several screens may ask)
        public static bool Cancel()
        {
            if (!GameInput.CancelPressed || cancelFrame == Time.frameCount) return false;
            cancelFrame = Time.frameCount;
            return true;
        }

        // ===================== Focus =====================

        static bool Submit()
        {
            if (!GameInput.SubmitPressed || submitFrame == Time.frameCount) return false;
            submitFrame = Time.frameCount; // OnGUI runs several times a frame: press only once
            return true;
        }

        static bool Track(string id, Rect rect, bool horizontal)
        {
            if (ModalPrefix != null && !id.StartsWith(ModalPrefix)) return false;
            if (Event.current.type == EventType.Repaint)
            {
                if (buildFrame != Time.frameCount)
                {
                    // First repaint of a new frame: last frame's widgets become the navigation map
                    items = new List<Item>(building);
                    building.Clear();
                    buildFrame = Time.frameCount;
                }
                building.Add(new Item { id = id, rect = rect, horizontal = horizontal });
            }
            Step();
            bool focus = Active && focused == id;
            if (focus && Event.current.type == EventType.Repaint) DrawFocus(rect);
            return focus;
        }

        // Once per frame: keep the focus on something that exists, and move it on D-pad presses
        static void Step()
        {
            if (stepFrame == Time.frameCount) return;
            stepFrame = Time.frameCount;
            FrameDirection = Vector2Int.zero;
            if (!Active || items.Count == 0) return;

            var current = items.Find(i => i.id == focused);
            if (current == null)
            {
                focused = items[0].id; // first widget drawn (e.g. RESUME, PLAY)
                return;
            }

            // Quantize the stick / D-pad to one of four directions, with repeat while held
            Vector2 nav = GameInput.Navigate;
            var dir = nav.magnitude < 0.5f ? Vector2Int.zero
                : Mathf.Abs(nav.x) > Mathf.Abs(nav.y) ? new Vector2Int(nav.x > 0f ? 1 : -1, 0)
                : new Vector2Int(0, nav.y > 0f ? 1 : -1);
            if (dir == Vector2Int.zero) { heldDirection = dir; return; }
            if (dir != heldDirection)
            {
                heldDirection = dir;
                repeatAt = Time.unscaledTime + 0.4f;
            }
            else if (Time.unscaledTime >= repeatAt)
            {
                repeatAt = Time.unscaledTime + 0.12f;
            }
            else return;
            FrameDirection = dir;

            if (dir.x != 0 && current.horizontal) return; // the slider / picker uses left and right
            var next = Nearest(current, dir);
            if (next != null) focused = next.id;
        }

        // The closest widget whose center lies in that direction, preferring ones straight ahead
        static Item Nearest(Item from, Vector2Int dir)
        {
            Vector2 d = new Vector2(dir.x, -dir.y); // screen y grows downward
            Item best = null;
            float bestScore = float.MaxValue;
            foreach (var item in items)
            {
                if (item.id == from.id) continue;
                Vector2 delta = item.rect.center - from.rect.center;
                float along = Vector2.Dot(delta, d);
                if (along <= 1f) continue;
                float across = Mathf.Abs(delta.x * d.y - delta.y * d.x);
                float score = along + across * 2.5f;
                if (score < bestScore) { bestScore = score; best = item; }
            }
            return best;
        }

        static void DrawFocus(Rect r)
        {
            float pulse = 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 6f);
            GUI.color = new Color(1f, 0.85f, 0.2f, pulse);
            const float t = 4f;
            GUI.DrawTexture(new Rect(r.x - t, r.y - t, r.width + 2f * t, t), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x - t, r.yMax, r.width + 2f * t, t), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.x - t, r.y, t, r.height), Texture2D.whiteTexture);
            GUI.DrawTexture(new Rect(r.xMax, r.y, t, r.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        // Bottom-left reminder of the menu buttons, while a gamepad is in use
        private static GUIStyle hintStyle;
        private static float hintScale = -1f;

        public static void DrawHints(float s)
        {
            if (!Active || Event.current.type != EventType.Repaint) return;
            if (hintStyle == null || !Mathf.Approximately(hintScale, s))
            {
                hintScale = s;
                hintStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(22 * s), fontStyle = FontStyle.Bold };
                hintStyle.normal.textColor = new Color(1f, 1f, 1f, 0.85f);
            }
            var style = hintStyle;
            string text = $"{GameInput.PromptFor(Prompt.Navigate)}  Move     {GameInput.PromptFor(Prompt.Confirm)}  Select     {GameInput.PromptFor(Prompt.Back)}  Back";
            var r = new Rect(24f * s, Screen.height - 54f * s, 700f * s, 36f * s);
            GUI.color = new Color(0f, 0f, 0f, 0.5f);
            GUI.DrawTexture(new Rect(r.x - 10f * s, r.y - 4f * s, style.CalcSize(new GUIContent(text)).x + 20f * s, r.height + 8f * s), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(r, text, style);
        }
    }
}
