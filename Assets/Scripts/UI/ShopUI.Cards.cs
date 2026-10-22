using UnityEngine;
using Unity.Netcode;
using Friendslop.Game;

namespace Friendslop.UI
{
    // The shop's offers drawn as trading cards
    public partial class ShopUI
    {
        // ===================== Trading cards =====================
        // Each offer is a collectible card: yellow border, body in the upgrade's type color, name
        // and price across the top (where a monster card has its HP), a framed picture of the item
        // (CardArt), a type line, the ability text, then rarity and card number. Rare cards shimmer.

        const float CardW = 236f, CardH = 330f; // layout units, trading-card proportions

        private GUIStyle cardName, cardNameSmall, cardHp, cardType, cardAbility, cardBody, cardFoot, cardFootRight, cardButton, cardButtonSmall, cardEnergy;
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
                if (PadNav.Button($"shop.buy{slot}", R(x + 16f * k, y + 290f * k, (CardW - 32f) * k, 30f * k), label, label.Length > 7 ? cardButtonSmall : cardButton))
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
            var ink = new Color(0.13f, 0.09f, 0.06f);

            // Shadow, yellow border, body: pale type color fading deeper toward the bottom
            Rounded(C(6, 9, CardW, CardH), new Color(0f, 0f, 0f, 0.35f));
            Rounded(C(0, 0, CardW, CardH), hot ? new Color(1f, 0.9f, 0.4f) : new Color(1f, 0.8f, 0.18f));
            Rounded(C(9, 9, CardW - 18, CardH - 18), Color.Lerp(type, Color.white, 0.6f));
            GUI.color = type;
            GUI.DrawTexture(C(11, 120, CardW - 22, CardH - 133), fadeTex);
            GUI.color = Color.white;

            // Header: name on the left in white with a dark outline, price on the right
            var nameStyle = item.upgradeName.Length > 13 ? cardNameSmall : cardName;
            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            foreach (var o in new[] { new Vector2(-1.5f, 0f), new Vector2(1.5f, 0f), new Vector2(0f, -1.5f), new Vector2(0f, 1.5f) })
                GUI.Label(C(17 + o.x, 12 + o.y, CardW - 96, 28), item.upgradeName, nameStyle);
            GUI.color = Color.white;
            GUI.Label(C(17, 12, CardW - 96, 28), item.upgradeName, nameStyle);
            // Price: white when you can afford it (dark outline so it reads on the pale card), red when not
            string priceText = maxed ? "-" : price.ToString();
            bool canAfford = affordable && !maxed;
            if (canAfford)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.75f);
                foreach (var o in new[] { new Vector2(-1.5f, 0f), new Vector2(1.5f, 0f), new Vector2(0f, -1.5f), new Vector2(0f, 1.5f) })
                    GUI.Label(C(CardW - 64 + o.x, 11 + o.y, 40, 28), priceText, cardHp);
            }
            GUI.color = canAfford ? Color.white : new Color(0.75f, 0.12f, 0.06f);
            GUI.Label(C(CardW - 64, 11, 40, 28), priceText, cardHp);
            GUI.color = Color.white;
            GUI.DrawTexture(C(CardW - 82, 16, 20, 20), coinIcon);

            // Picture: a gold frame around a spotlit backdrop in the type's colors, the item on top
            var art = C(17, 41, CardW - 34, 116);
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

            // Type line under the picture
            Fill(C(17, 160, CardW - 34, 18), new Color(0f, 0f, 0f, 0.15f));
            string kind = item.IsSabotage ? "Sabotage  ·  one at a time"
                : item.IsWeapon ? "Weapon  ·  next round only"
                : item.maxStacks > 1 ? $"{item.category} upgrade  ·  Lv {level}/{item.maxStacks}"
                : $"{item.category} upgrade  ·  {(level > 0 ? "owned" : "one of a kind")}";
            GUI.color = ink;
            GUI.Label(C(17, 160, CardW - 34, 18), kind, cardType);

            // Ability: an energy symbol in the type color, a name, then what it does
            GUI.color = Color.white;
            Rounded(C(18, 184, 22, 22), type);
            GUI.color = ink;
            GUI.Label(C(18, 184, 22, 22), item.icon, cardEnergy);
            // White with a dark outline when you can buy it (like the price), red when not
            string ability = AbilityName(item.category);
            if (canAfford)
            {
                GUI.color = new Color(0f, 0f, 0f, 0.75f);
                foreach (var o in new[] { new Vector2(-1.5f, 0f), new Vector2(1.5f, 0f), new Vector2(0f, -1.5f), new Vector2(0f, 1.5f) })
                    GUI.Label(C(46 + o.x, 183 + o.y, CardW - 64, 24), ability, cardAbility);
            }
            GUI.color = canAfford ? Color.white : new Color(0.75f, 0.12f, 0.06f);
            GUI.Label(C(46, 183, CardW - 64, 24), ability, cardAbility);
            GUI.color = ink;
            GUI.Label(C(19, 209, CardW - 38, 60), item.description, cardBody);

            // Bottom row: key or what it replaces, then rarity and card number
            Fill(C(17, 270, CardW - 34, 1.5f), new Color(0f, 0f, 0f, 0.25f));
            string key = Player.AbilityInput.PromptFor(item.type); // key or gamepad button
            string foot = item.IsSabotage && sabotage != null && sabotage != item ? $"Replaces {sabotage.upgradeName}"
                : item.IsWeapon ? "Use: dig at a cat up close"
                : key.Length > 0 ? $"Use: {key}"
                : "Always on";
            GUI.Label(C(18, 272, CardW - 100, 16), foot, cardFoot);
            string symbol = rarity == 0 ? "●" : rarity == 1 ? "◆" : "★";
            GUI.Label(C(CardW - 100, 272, 82, 16), $"{symbol}  {itemIndex + 1:000}/{upgrades.shopItems.Count:000}", cardFootRight);
            GUI.color = Color.white;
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
            cardName = new GUIStyle(GUI.skin.label) { fontSize = F(19), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            cardNameSmall = new GUIStyle(cardName) { fontSize = F(15) };
            cardHp = new GUIStyle(GUI.skin.label) { fontSize = F(22), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight };
            cardType = new GUIStyle(GUI.skin.label) { fontSize = F(12), fontStyle = FontStyle.Italic, alignment = TextAnchor.MiddleCenter };
            cardAbility = new GUIStyle(GUI.skin.label) { fontSize = F(16), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            cardBody = new GUIStyle(GUI.skin.label) { fontSize = F(14), alignment = TextAnchor.UpperLeft, wordWrap = true };
            cardFoot = new GUIStyle(GUI.skin.label) { fontSize = F(12), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip };
            cardFootRight = new GUIStyle(cardFoot) { alignment = TextAnchor.MiddleRight };
            cardEnergy = new GUIStyle(GUI.skin.label) { fontSize = F(11), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            cardButton = new GUIStyle(GUI.skin.button) { fontSize = F(17), fontStyle = FontStyle.Bold };
            cardButtonSmall = new GUIStyle(cardButton) { fontSize = F(13) };
            // White text, so GUI.color picks the ink color per label
            foreach (var style in new[] { cardName, cardNameSmall, cardHp, cardType, cardAbility, cardBody, cardFoot, cardFootRight, cardEnergy })
                style.normal.textColor = Color.white;
        }
    }
}
