using UnityEngine;
using Unity.Netcode;
using Friendslop.Game;

namespace Friendslop.UI
{
    // Ollie's pixel art and the shop's textures, built once
    public partial class ShopUI
    {
        // ===================== Assets (built once) =====================

        private void EnsureAssets()
        {
            if (dogOpen == null)
            {
                dogOpen = PixelArt(DogRows, false);
                dogBlink = PixelArt(DogRows, true);
                tailUp = PixelArt(TailUpRows, false);
                tailSide = PixelArt(TailSideRows, false);
                coinIcon = CoinHud.MakeCoinIcon(64);
                roundTex = RoundedTexture(48, 16);
            }
            if (Mathf.Approximately(styleScale, s)) return;
            styleScale = s;

            int F(float size) => Mathf.Max(8, Mathf.RoundToInt(size * s));
            signStyle = new GUIStyle(GUI.skin.label) { fontSize = F(46), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            signStyle.normal.textColor = new Color(1f, 0.93f, 0.7f);
            bigStyle = new GUIStyle(GUI.skin.label) { fontSize = F(52), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            labelStyle = new GUIStyle(GUI.skin.label) { fontSize = F(28), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            smallStyle = new GUIStyle(GUI.skin.label) { fontSize = F(22), alignment = TextAnchor.MiddleCenter };
            buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = F(28), fontStyle = FontStyle.Bold };
            bubbleText = new GUIStyle(GUI.skin.label) { fontSize = F(30), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, wordWrap = true };
            glyphStyle = new GUIStyle(GUI.skin.label) { fontSize = F(40), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            glyphStyle.normal.textColor = new Color(0.1f, 0.06f, 0.03f);
            // Tinted by GUI.color: the same white rounded box makes cards, panels and the bubble
            roundBox = new GUIStyle { border = new RectOffset(16, 16, 16, 16) };
            roundBox.normal.background = roundTex;
            // The default label text is light gray; these draw on light cards, so let GUI.color decide
            foreach (var style in new[] { bubbleText, labelStyle, smallStyle, bigStyle })
                style.normal.textColor = Color.white;
        }

        // . clear  D dark ear  B fur  L cream  K black  W shine  P tongue  R collar  Y tag
        static readonly string[] DogRows =
        {
            "...DD..........DD...",
            "..DDDD........DDDD..",
            ".DDDDDBBBBBBBBDDDDD.",
            ".DDDDBBBBBBBBBBDDDD.",
            ".DDDBBBBBBBBBBBBDDD.",
            ".DDDBBWKBBBBWKBBDDD.",
            ".DDDBBKKBBBBKKBBDDD.",
            "..DDBBBBBBBBBBBBDD..",
            "..DDBBBBLLLLBBBBDD..",
            "...DBBBLLKKLLBBBD...",
            "....BBBLLKKLLBBB....",
            "....BBBLKLLKLBBB....",
            ".....BBBLPPLBBB.....",
            "......RRRRRRRR......",
            ".....BBBBYYBBBB.....",
            "....BBBBLLLLBBBB....",
            "...BBBBLLLLLLBBBB...",
            "...BBBBLLLLLLBBBB...",
        };
        static readonly string[] TailUpRows = { "....DD", "...DD.", "..DD..", ".BB...", "BB....", "B....." };
        static readonly string[] TailSideRows = { "......", "......", "DD....", ".DDD..", "..BBBB", "....BB" };

        private static Color PixelColor(char c) => c switch
        {
            'D' => new Color(0.36f, 0.2f, 0.1f),
            'B' => new Color(0.72f, 0.46f, 0.24f),
            'L' => new Color(0.98f, 0.88f, 0.7f),
            'K' => new Color(0.1f, 0.07f, 0.06f),
            'W' => Color.white,
            'P' => new Color(1f, 0.5f, 0.6f),
            'R' => new Color(0.85f, 0.15f, 0.15f),
            'Y' => new Color(1f, 0.82f, 0.2f),
            _ => Color.clear,
        };

        // Blinking: the top eye row turns to fur, leaving a closed-eye line
        private static Texture2D PixelArt(string[] rows, bool blink)
        {
            int h = rows.Length, w = 0;
            foreach (var row in rows) w = Mathf.Max(w, row.Length);
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char c = x < rows[y].Length ? rows[y][x] : '.';
                if (blink && y == 5 && (c == 'W' || c == 'K')) c = 'B';
                tex.SetPixel(x, h - 1 - y, PixelColor(c)); // textures start at the bottom row
            }
            tex.Apply();
            return tex;
        }

        private static Texture2D RoundedTexture(int size, int radius)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                // Distance into the nearest corner's circle; inside the straight edges is solid
                float cx = Mathf.Clamp(x + 0.5f, radius, size - radius);
                float cy = Mathf.Clamp(y + 0.5f, radius, size - radius);
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, cy));
                tex.SetPixel(x, y, new Color(1f, 1f, 1f, Mathf.Clamp01(radius - d + 0.5f)));
            }
            tex.Apply();
            return tex;
        }
    }
}
