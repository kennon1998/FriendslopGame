using System.Collections.Generic;
using UnityEngine;

namespace Friendslop.UI
{
    // IMGUI text that always fits: the font shrinks (never below 7) until the text fits its box.
    // Used for anything whose length varies, like full Steam names and the shop cards' text.
    public static class TextFit
    {
        private static readonly Dictionary<(string, GUIStyle, int, int, bool), int> sizes = new();
        private static readonly Dictionary<GUIStyle, GUIStyle> copies = new();

        // A copy of the style at the largest font size (up to its own) where the text fits the rect.
        // Use it straight away: the copy is shared and resized on the next call.
        public static GUIStyle Style(Rect r, string text, GUIStyle style, bool wrap = false)
        {
            if (!copies.TryGetValue(style, out var fit)) copies[style] = fit = new GUIStyle(style);
            fit.wordWrap = wrap;
            fit.clipping = TextClipping.Clip;
            var key = (text, style, Mathf.RoundToInt(r.width), Mathf.RoundToInt(r.height) * 1000 + style.fontSize, wrap);
            if (!sizes.TryGetValue(key, out int size))
            {
                var content = new GUIContent(text);
                for (size = style.fontSize; size > 7; size--)
                {
                    fit.fontSize = size;
                    if (wrap ? fit.CalcHeight(content, r.width) <= r.height : fit.CalcSize(content).x <= r.width) break;
                }
                if (sizes.Count > 1024) sizes.Clear();
                sizes[key] = size;
            }
            fit.fontSize = size;
            return fit;
        }

        public static void Label(Rect r, string text, GUIStyle style, bool wrap = false) =>
            GUI.Label(r, text, Style(r, text, style, wrap));
    }
}
