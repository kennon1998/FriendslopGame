using UnityEngine;
using Unity.Netcode;
using Friendslop.Game;

namespace Friendslop.UI
{
    // The shop's offers drawn as trading cards
    public partial class ShopUI
    {
        // ===================== Trading cards =====================
        // Each offer is a collectible card: yellow border, body in the upgrade's type color, a dark name
        // banner with the price in a coin chip (where a monster card has its HP), a framed picture of the item
        // (CardArt), a type ribbon, the ability text on a cream panel, then rarity and card number.
        // Rare cards shimmer. Every label shrinks until it fits its box (FitLabel).

        const float CardW = 236f, CardH = 330f; // layout units, trading-card proportions

        private GUIStyle cardName, cardHp, cardType, cardAbility, cardBody, cardFoot, cardFootRight, cardButton, cardEnergy;
        private float cardStyleScale = -1f;
        private Texture2D fadeTex, spotTex;

        private void DrawCards(int[] offers, Wallet wallet, bool done, float top)
        {
            if (offers.Length == 0)
            {
                GUI.Label(R(0, top + 100, 1920, 60), "Ollie has nothing for you this time. You'll be in the next round!", labelStyle);
                return;
            }

            // Smaller in the 3D room (the counter needs the top of the screen); bigger on the 2D screen
            bool room = ShopStage.Active;
            float k = room ? 1.28f : 1.6f;
            EnsureCardStyles(k);
            float w = CardW * k, h = CardH * k, gap = 24f * k;
            float total = offers.Length * w + (offers.Length - 1) * gap;
            float x = (1920f - total) / 2f - (room ? 110f : 0f); // leave room for the Done button
            var sabotage = upgrades.GetSabotage(Me);
            int hovered = -1;

            for (int slot = 0; slot < offers.Length; slot++, x += w + gap)
            {
                var item = ItemAt(offers[slot]);
                if (item == null) continue;
                int level = upgrades.GetUpgradeLevel(Me, item.type);
                int price = item.PriceAt(level);
                bool maxed = level >= item.maxStacks;

                if (R(x, top, w, h).Contains(Event.current.mousePosition) || PadNav.IsFocused($"shop.buy{slot}")) hovered = slot;
                bool hot = hovered == slot;
                float y = top - (hot ? 14f : 0f); // hovered card lifts
                DrawCard(item, offers[slot], x, y, k, level, price, maxed, wallet.coins >= price, sabotage, hot);

                string label = maxed ? (item.IsSabotage || item.IsWeapon ? "EQUIPPED" : item.maxStacks == 1 ? "OWNED" : "MAXED")
                    : done ? "DONE"
                    : wallet.coins < price ? $"NEED {price - wallet.coins} MORE"
                    : "BUY";
                bool canBuy = label == "BUY" && Time.unscaledTime >= buyBusyUntil;
                if (room) ShopStage.Current.SetAvailable(slot, !maxed && wallet.coins >= price);
                GUI.enabled = canBuy;
                GUI.backgroundColor = canBuy ? new Color(0.35f, 0.85f, 0.4f) : new Color(0.6f, 0.6f, 0.6f);
                if (FitButton($"shop.buy{slot}", R(x + 16f * k, y + 291f * k, (CardW - 32f) * k, 28f * k), label, cardButton))
                {
                    buyBusyUntil = Time.unscaledTime + 0.6f; // until the server answers
                    upgrades.BuyServerRpc(slot);
                }
                GUI.enabled = true;
                GUI.backgroundColor = Color.white;
            }

            // Lifts the matching item on the 3D counter
            if (room && Event.current.type == EventType.Repaint) ShopStage.Current.SetHovered(hovered);
        }

        private void DrawCard(SpleefUpgrade item, int itemIndex, float x, float y, float k, int level, int price, bool maxed, bool affordable, SpleefUpgrade sabotage, bool hot)
        {
            Rect C(float lx, float ly, float lw, float lh) => R(x + lx * k, y + ly * k, lw * k, lh * k);
            Color type = UpgradeCategories.ColorOf(item.category);
            Color deep = Color.Lerp(type, Color.black, 0.5f);
            var ink = new Color(0.13f, 0.09f, 0.06f);
            bool canAfford = affordable && !maxed;

            // Shadow, yellow border, body: pale type color fading deeper toward the bottom
            Rounded(C(6, 9, CardW, CardH), new Color(0f, 0f, 0f, 0.35f));
            Rounded(C(0, 0, CardW, CardH), hot ? new Color(1f, 0.9f, 0.4f) : new Color(1f, 0.8f, 0.18f));
            Rounded(C(8, 8, CardW - 16, CardH - 16), Color.Lerp(type, Color.white, 0.55f));
            GUI.color = type;
            GUI.DrawTexture(C(10, 120, CardW - 20, CardH - 132), fadeTex);
            GUI.color = Color.white;

            // Header banner: the name in white (shrunk to fit), the price in a coin chip on the right
            Rounded(C(13, 13, CardW - 26, 32), deep);
            string priceText = maxed ? "-" : price.ToString();
            Rounded(C(CardW - 80, 17, 62, 24), new Color(0f, 0f, 0f, 0.45f));
            GUI.DrawTexture(C(CardW - 76, 20, 18, 18), coinIcon);
            FitLabel(C(CardW - 56, 17, 34, 24), priceText, cardHp, canAfford ? new Color(1f, 0.92f, 0.55f) : new Color(1f, 0.42f, 0.35f));
            FitLabel(C(21, 13, CardW - 108, 32), item.upgradeName, cardName, Color.white, outline: true);

            // Picture: a gold frame around a spotlit backdrop in the type's colors, the item on top
            var art = C(17, 51, CardW - 34, 106);
            float b = 3f * k * s;
            Fill(new Rect(art.x - b, art.y - b, art.width + 2f * b, art.height + 2f * b), new Color(0.86f, 0.74f, 0.4f));
            Fill(art, type * 0.55f + new Color(0f, 0f, 0f, 0.45f));
            GUI.color = Color.Lerp(type, Color.white, 0.55f);
            GUI.DrawTexture(art, spotTex);
            GUI.color = Color.white;
            var picture = CardArt.Get(item.type);
            if (picture != null) GUI.DrawTexture(art, picture, ScaleMode.ScaleToFit);
            else
            {
                GUI.color = ink;
                GUI.Label(art, item.icon, glyphStyle);
                GUI.color = Color.white;
            }
            int rarity = item.cost <= 7 ? 0 : item.cost <= 11 ? 1 : 2;
            if (rarity == 2) DrawFoilShine(art, itemIndex);

            // Type ribbon over the bottom edge of the picture
            string kind = item.IsSabotage ? "Sabotage  ·  one at a time"
                : item.IsWeapon ? "Weapon  ·  next round only"
                : item.maxStacks > 1 ? $"{item.category}  ·  Lv {level}/{item.maxStacks}"
                : $"{item.category}  ·  {(level > 0 ? "owned" : "one of a kind")}";
            Rounded(C(30, 148, CardW - 60, 22), deep);
            FitLabel(C(38, 148, CardW - 76, 22), kind, cardType, Color.white);

            // Text box: an energy symbol, the ability name, then what it does (shrunk until it fits)
            Rounded(C(15, 175, CardW - 30, 92), new Color(1f, 0.97f, 0.88f, 0.95f));
            Rounded(C(21, 180, 22, 22), type);
            GUI.color = ink;
            GUI.Label(C(21, 180, 22, 22), item.icon, cardEnergy);
            FitLabel(C(48, 179, CardW - 70, 24), AbilityName(item.category), cardAbility, deep);
            FitLabel(C(22, 204, CardW - 44, 60), item.description, cardBody, ink, wrap: true);

            // Bottom row: key or what it replaces, then rarity and card number
            string key = Player.AbilityInput.PromptFor(item.type); // key or gamepad button
            string foot = item.IsSabotage && sabotage != null && sabotage != item ? $"Replaces {sabotage.upgradeName}"
                : item.IsWeapon ? "Use: dig at a cat up close"
                : key.Length > 0 ? $"Use: {key}"
                : "Always on";
            FitLabel(C(18, 270, CardW - 104, 18), foot, cardFoot, ink);
            string symbol = rarity == 0 ? "●" : rarity == 1 ? "◆" : "★";
            FitLabel(C(CardW - 84, 270, 66, 18), $"{symbol} {itemIndex + 1:000}/{upgrades.shopItems.Count:000}", cardFootRight, ink);
            GUI.color = Color.white;
        }

        // ----- Text that always fits: the font shrinks until the text fits its box -----

        private readonly System.Collections.Generic.Dictionary<(string, GUIStyle, int, int), int> fitCache = new();
        private readonly System.Collections.Generic.Dictionary<GUIStyle, GUIStyle> fitStyles = new();

        // A copy of the style at the largest font size (up to its own) where the text fits the rect
        private GUIStyle Fitted(Rect r, string text, GUIStyle style, bool wrap)
        {
            if (!fitStyles.TryGetValue(style, out var fit)) fitStyles[style] = fit = new GUIStyle(style);
            fit.wordWrap = wrap;
            fit.clipping = TextClipping.Clip;
            var cacheKey = (text, style, Mathf.RoundToInt(r.width), Mathf.RoundToInt(r.height) * 1000 + style.fontSize);
            if (!fitCache.TryGetValue(cacheKey, out int size))
            {
                var content = new GUIContent(text);
                for (size = style.fontSize; size > 7; size--)
                {
                    fit.fontSize = size;
                    if (wrap ? fit.CalcHeight(content, r.width) <= r.height : fit.CalcSize(content).x <= r.width) break;
                }
                if (fitCache.Count > 512) fitCache.Clear();
                fitCache[cacheKey] = size;
            }
            fit.fontSize = size;
            return fit;
        }

        private void FitLabel(Rect r, string text, GUIStyle style, Color color, bool wrap = false, bool outline = false)
        {
            var fit = Fitted(r, text, style, wrap);
            if (outline)
            {
                float o = Mathf.Max(1f, 1.5f * s);
                GUI.color = new Color(0f, 0f, 0f, 0.8f);
                foreach (var d in new[] { new Vector2(-o, 0f), new Vector2(o, 0f), new Vector2(0f, -o), new Vector2(0f, o) })
                    GUI.Label(new Rect(r.x + d.x, r.y + d.y, r.width, r.height), text, fit);
            }
            GUI.color = color;
            GUI.Label(r, text, fit);
            GUI.color = Color.white;
        }

        // A button whose label shrinks to fit (leaving room for the button's own padding)
        private bool FitButton(string id, Rect r, string text, GUIStyle style)
        {
            var fit = Fitted(new Rect(r.x, r.y, r.width - 14f * s, r.height), text, style, false);
            return PadNav.Button(id, r, text, fit);
        }

        private static string AbilityName(UpgradeCategory category) => category switch
        {
            UpgradeCategory.Mining => "Dig Power",
            UpgradeCategory.Movement => "Agility",
            UpgradeCategory.Utility => "Survival",
            UpgradeCategory.Sabotage => "Mischief",
            UpgradeCategory.Weapon => "Brawl",
            _ => "Ability",
        };

        // Holographic rare: a diagonal band of light sweeping across the picture
        private void DrawFoilShine(Rect art, int seed)
        {
            float cycle = (Time.unscaledTime * 0.45f + seed * 0.37f) % 1.6f - 0.3f; // -0.3 .. 1.3 across
            GUI.BeginGroup(art);
            const int rows = 14;
            float rowH = art.height / rows, band = art.width * 0.16f;
            for (int i = 0; i < rows; i++)
            {
                float bx = cycle * art.width + (rows - i) * rowH * 0.45f - art.height * 0.3f;
                GUI.color = new Color(1f, 1f, 1f, 0.22f);
                GUI.DrawTexture(new Rect(bx, i * rowH, band, rowH + 1f), Texture2D.whiteTexture);
                GUI.color = new Color(0.7f, 0.9f, 1f, 0.15f);
                GUI.DrawTexture(new Rect(bx + band * 1.3f, i * rowH, band * 0.35f, rowH + 1f), Texture2D.whiteTexture);
            }
            GUI.color = Color.white;
            GUI.EndGroup();
        }

        private void EnsureCardStyles(float k)
        {
            if (fadeTex == null)
            {
                // Clear at the top to solid at the bottom: deepens the card body downward
                fadeTex = new Texture2D(1, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int i = 0; i < 64; i++) fadeTex.SetPixel(0, i, new Color(1f, 1f, 1f, Mathf.Lerp(0.85f, 0f, i / 63f)));
                fadeTex.Apply();
                // Soft round glow behind the picture
                const int n = 64;
                spotTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
                for (int py = 0; py < n; py++)
                for (int px = 0; px < n; px++)
                {
                    float d = Vector2.Distance(new Vector2(px, py), new Vector2(n / 2f, n / 2f)) / (n / 2f);
                    spotTex.SetPixel(px, py, new Color(1f, 1f, 1f, Mathf.Clamp01(1f - d) * 0.9f));
                }
                spotTex.Apply();
            }

            float scale = s * k;
            if (Mathf.Approximately(cardStyleScale, scale)) return;
            cardStyleScale = scale;
            int F(float size) => Mathf.Max(7, Mathf.RoundToInt(size * scale));
            cardName = new GUIStyle(GUI.skin.label) { fontSize = F(20), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            cardHp = new GUIStyle(GUI.skin.label) { fontSize = F(22), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight };
            cardType = new GUIStyle(GUI.skin.label) { fontSize = F(13), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            cardAbility = new GUIStyle(GUI.skin.label) { fontSize = F(16), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            cardBody = new GUIStyle(GUI.skin.label) { fontSize = F(15), alignment = TextAnchor.UpperLeft, wordWrap = true };
            cardFoot = new GUIStyle(GUI.skin.label) { fontSize = F(12), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            cardFootRight = new GUIStyle(cardFoot) { alignment = TextAnchor.MiddleRight };
            cardEnergy = new GUIStyle(GUI.skin.label) { fontSize = F(11), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            cardButton = new GUIStyle(GUI.skin.button) { fontSize = F(17), fontStyle = FontStyle.Bold };
            // White text, so GUI.color picks the ink color per label
            foreach (var style in new[] { cardName, cardHp, cardType, cardAbility, cardBody, cardFoot, cardFootRight, cardEnergy })
                style.normal.textColor = Color.white;
        }
    }
}
