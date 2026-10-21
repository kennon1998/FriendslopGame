using UnityEngine;
using Unity.Netcode;
using Friendslop.Game;

namespace Friendslop.UI
{
    // Between-rounds shop screen. Ollie the shopkeeper dog (pixel art, pure flavor) sits behind a
    // wooden counter with your 3-4 offers on it. Buying and "done" are requests; UpgradeSystem
    // decides. Drawn with IMGUI like the scoreboard, laid out at 1920x1080 and scaled to fit.
    public class ShopUI : MonoBehaviour
    {
        [Tooltip("Characters per second for the speech bubble")]
        public float typeSpeed = 45f;
        [Tooltip("Ollie says something new after this long with nothing happening")]
        public float idleLineSeconds = 6f;

        static readonly string[] Greetings =
        {
            "Welcome to Ollie's Shop, no cap!",
            "Sniff sniff... you smell like coins. Bussin.",
            "Chat, is this a customer? W.",
            "Yo! Shovel drip restocked fr fr.",
            "Skibidi dig dig, welcome in!",
            "Bark! My aura is maxed. How's yours?",
        };
        static readonly string[] PityGreetings =
        {
            "Bro fell off. Literally. Here, shop.",
            "You got spleefed? That's an L. Coins help.",
            "Lava said hi? Massive crashout. Treat yourself.",
            "Down bad AND down a floor. I gotchu.",
            "NPC behavior out there. Let's fix that.",
        };
        static readonly string[] BuyLines =
        {
            "W purchase. Aura +1000.",
            "Sheesh! Big spender energy!",
            "That upgrade is bussin fr.",
            "Sigma pick. I respect it. *wag wag*",
            "Ok you're actually cooking now.",
            "Mewing, mogging, mining. You got it all.",
        };
        static readonly string[] SabotageLines =
        {
            "Heh. Somebody's about to get cooked.",
            "Diabolical. I didn't sell you that, no cap.",
            "Villain arc unlocked. Bark!",
            "Their floor? Gone. Reduced to atoms.",
        };
        static readonly string[] BrokeLines =
        {
            "Broke cat alert. Go mine some blocks.",
            "Not enough coins? That's crazy. L.",
            "Bro thinks I take IOUs. I don't.",
            "Fanum tax hit your wallet? Rough.",
            "10 blocks = 1 coin. Do the math, bestie.",
        };
        static readonly string[] IdleLines =
        {
            "No refunds. I ate the receipts.",
            "Pro tip: blocks crumble. Stop standing still.",
            "Lowkey the lava is kinda warm ngl.",
            "Is that a squirrel?! ...nah, I'm delulu.",
            "Every 10 blocks you dig = 1 coin. Grindset.",
            "I'm 4 meters tall. Aura farming 24/7.",
            "Who let the dogs out? Me. I'm the dog.",
            "Tung tung tung tung... dig dig sahur.",
            "Chat, should I raise prices? ...yes.",
            "Rate my shop 1 to 10. Wrong, it's 11.",
            "Ohio final boss? Just a cat with a shovel.",
            "Digging under your friends is peak gameplay.",
        };
        static readonly string[] DoneLines =
        {
            "Go dig 'em up, champ! Lock in.",
            "Go cook 'em. Don't fall in the lava!",
            "Lock in. The floor won't save you.",
            "Go mog the lobby. Woof!",
        };

        private GameManager gameManager;
        private UpgradeSystem upgrades;
        private GameState lastState;
        private bool doneClicked;
        private float buyBusyUntil;
        private int[] shownOffers;

        private string line = "";
        private float lineAt;
        private float happyAt = -100f;

        public static void Ensure()
        {
            if (FindAnyObjectByType<ShopUI>() == null)
                new GameObject("ShopUI").AddComponent<ShopUI>();
        }

        private void Update()
        {
            if (gameManager == null) gameManager = FindAnyObjectByType<GameManager>();
            if (upgrades != UpgradeSystem.Instance)
            {
                if (upgrades != null) upgrades.OnPurchaseResult -= OnPurchaseResult;
                upgrades = UpgradeSystem.Instance;
                if (upgrades != null) upgrades.OnPurchaseResult += OnPurchaseResult;
            }

            var state = gameManager != null && gameManager.IsSpawned ? gameManager.CurrentState : GameState.Lobby;
            if (state != lastState)
            {
                if (state == GameState.Shop) OnShopOpened();
                lastState = state;
            }

            // The 3D shop room (if the art packs are set up), showing this machine's offers
            var stage = ShopStage.Ensure();
            if (IsOpen && stage.Available)
            {
                if (!ShopStage.Active || shownOffers != upgrades.LocalOffers)
                {
                    shownOffers = upgrades.LocalOffers;
                    stage.Show(shownOffers);
                }
            }
            else if (ShopStage.Active) stage.Hide();

            if (IsOpen && Time.unscaledTime - lineAt > idleLineSeconds + line.Length / typeSpeed)
                Say(Pick(IdleLines));
        }

        private void OnDestroy()
        {
            if (upgrades != null) upgrades.OnPurchaseResult -= OnPurchaseResult;
        }

        private bool IsOpen => gameManager != null && gameManager.IsSpawned && gameManager.CurrentState == GameState.Shop && upgrades != null;

        private ulong Me => NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;

        private void OnShopOpened()
        {
            doneClicked = false;
            buyBusyUntil = 0f;
            bool hadRoughRound = upgrades != null && upgrades.GetWallet(Me).roundBonus > 0;
            Say(Pick(hadRoughRound ? PityGreetings : Greetings));
            Audio.SoundFx.Play2D(Audio.Sound.Woof, 0.6f);
        }

        private void OnPurchaseResult(int itemIndex, bool ok, string reason)
        {
            buyBusyUntil = 0f;
            if (ok)
            {
                var item = itemIndex >= 0 && itemIndex < upgrades.shopItems.Count ? upgrades.shopItems[itemIndex] : null;
                Say(Pick(item != null && item.IsSabotage ? SabotageLines : BuyLines));
                happyAt = Time.unscaledTime;
                if (ShopStage.Active) ShopStage.Current.Celebrate(itemIndex);
                if (Random.value < 0.5f) Audio.SoundFx.Play2D(Audio.Sound.Woof, 0.5f, Random.Range(1f, 1.15f));
            }
            else
            {
                Say(reason == "Not enough coins" ? Pick(BrokeLines) : $"Arf? {reason}.");
            }
        }

        private void Say(string text)
        {
            line = text;
            lineAt = Time.unscaledTime;
        }

        private static string Pick(string[] lines) => lines[Random.Range(0, lines.Length)];

        // ===================== Drawing =====================

        private float s, ox, oy;
        private Rect R(float x, float y, float w, float h) => new Rect(ox + x * s, oy + y * s, w * s, h * s);

        private GUIStyle signStyle, bigStyle, labelStyle, smallStyle, cardTitle, cardText, cardSmall, buttonStyle, buttonSmallStyle, bubbleText, glyphStyle, roundBox;
        private float styleScale = -1f;
        private Texture2D dogOpen, dogBlink, tailUp, tailSide, coinIcon, roundTex;

        private void OnGUI()
        {
            if (!IsOpen) return;
            GUI.depth = -75; // over the HUD and the death screen, under the pause menu

            s = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
            ox = (Screen.width - 1920f * s) / 2f;
            oy = (Screen.height - 1080f * s) / 2f;
            EnsureAssets();

            var wallet = upgrades.GetWallet(Me);
            bool done = doneClicked || wallet.shopDone;
            var offers = upgrades.LocalOffers;

            // 3D room: the scene is the backdrop and the cards sit along the bottom.
            // Otherwise the 2D pixel-art shop (asset packs not set up).
            bool room = ShopStage.Active;
            if (room)
            {
                Fill(new Rect(0, oy + 690f * s, Screen.width, Screen.height), new Color(0.05f, 0.03f, 0.02f, 0.55f));
                // Hung at the very top of the screen: the speech bubble never goes above y = 160
                DrawSign();
            }
            else
            {
                DrawWall();
                DrawSign();
                DrawDog();
                DrawCounter(offers);
            }
            DrawTimer(done);
            DrawWallet(wallet);
            DrawBubble(room);
            DrawCards(offers, wallet, done, room ? 712f : 400f);
            DrawFooter(done, room);
        }

        private void Fill(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private void Rounded(Rect r, Color c)
        {
            GUI.color = c;
            GUI.Box(r, GUIContent.none, roundBox);
            GUI.color = Color.white;
        }

        private void DrawWall()
        {
            Fill(new Rect(0, 0, Screen.width, Screen.height), new Color(0.33f, 0.2f, 0.15f));
            // Cozy striped wallpaper
            float stripe = 60f * s;
            for (float x = ox - stripe * 20f; x < Screen.width; x += stripe * 2f)
                if (x + stripe > 0f) Fill(new Rect(x, 0, stripe, Screen.height), new Color(0.37f, 0.23f, 0.17f));
        }

        private void DrawSign()
        {
            var sign = R(610, 22, 700, 92);
            Fill(new Rect(sign.x + 6f * s, sign.y + 6f * s, sign.width, sign.height), new Color(0f, 0f, 0f, 0.35f));
            Fill(sign, new Color(0.25f, 0.14f, 0.07f));
            Fill(new Rect(sign.x + 6f * s, sign.y + 6f * s, sign.width - 12f * s, sign.height - 12f * s), new Color(0.6f, 0.39f, 0.2f));
            GUI.Label(sign, "OLLIE'S SHOP", signStyle);
            // Hanging ropes
            Fill(R(700, 0, 6, 26), new Color(0.2f, 0.12f, 0.06f));
            Fill(R(1214, 0, 6, 26), new Color(0.2f, 0.12f, 0.06f));
        }

        private void DrawTimer(bool done)
        {
            var box = R(40, 36, 430, 110);
            Rounded(box, new Color(0f, 0f, 0f, 0.45f));
            float left = gameManager.ShopSecondsLeft;
            bool allReady = upgrades.ShoppersDoneCount(out int total) >= total && total > 0;
            GUI.Label(R(40, 44, 430, 34), allReady ? "Everyone's ready!" : "Next round in", labelStyle);
            GUI.color = left <= 3f ? new Color(1f, 0.55f, 0.4f) : Color.white;
            GUI.Label(R(40, 76, 430, 64), $"{Mathf.CeilToInt(left)}", bigStyle);
            GUI.color = Color.white;
        }

        private void DrawWallet(Wallet wallet)
        {
            var box = R(1450, 36, 430, 110);
            Rounded(box, new Color(0f, 0f, 0f, 0.45f));
            GUI.DrawTexture(R(1474, 50, 56, 56), coinIcon);
            GUI.color = new Color(1f, 0.85f, 0.3f);
            GUI.Label(R(1544, 46, 330, 64), wallet.coins.ToString(), bigStyle);
            GUI.color = new Color(1f, 1f, 1f, 0.75f);
            string summary = wallet.roundBonus > 0
                ? $"+{wallet.roundPickups} mined, +{wallet.roundBonus} catch-up bonus"
                : $"+{wallet.roundPickups} mined this round";
            GUI.Label(R(1450, 108, 430, 32), summary, smallStyle);
            GUI.color = Color.white;
        }

        // Ollie: 20x18 pixel art at 12px a pixel, lower half hidden by the counter
        private const float Px = 12f;
        private const float DogX = 840f, DogY = 150f, CounterY = 330f;

        private void DrawDog()
        {
            float now = Time.unscaledTime;
            float happy = now - happyAt;
            // Hops on a purchase, gently breathes otherwise
            float hop = happy < 0.35f ? Mathf.Sin(happy / 0.35f * Mathf.PI) * 18f : Mathf.Sin(now * 2f) * 2f;
            bool fastWag = happy < 1.5f;
            bool tailFrame = Mathf.Sin(now * (fastWag ? 22f : 7f)) > 0f;
            bool blink = Mathf.Repeat(now, 3.7f) < 0.14f;

            GUI.DrawTexture(R(DogX + 15 * Px, DogY + 8 * Px - hop, 6 * Px, 6 * Px), tailFrame ? tailUp : tailSide);

            // Head tilts a little when happy
            var dogRect = R(DogX, DogY - hop, 20 * Px, 18 * Px);
            var matrix = GUI.matrix;
            if (happy < 0.6f) GUIUtility.RotateAroundPivot(Mathf.Sin(happy / 0.6f * Mathf.PI) * 6f, dogRect.center);
            GUI.DrawTexture(dogRect, blink ? dogBlink : dogOpen);
            GUI.matrix = matrix;

            // Click the dog for a woof
            if (GUI.Button(dogRect, GUIContent.none, GUIStyle.none))
            {
                Audio.SoundFx.Play2D(Audio.Sound.Woof, 0.6f, Random.Range(0.95f, 1.2f));
                happyAt = now;
                Say(Pick(IdleLines));
            }
        }

        private void DrawBubble(bool room)
        {
            var bubble = R(1110, 150, 560, 116);
            var tail = R(1092, 192, 34, 34);
            // In the 3D room, float it up and to the right of Ollie's head
            var head = room ? ShopStage.Current.DogHeadOnScreen() : null;
            if (head.HasValue)
            {
                float bx = Mathf.Clamp(head.Value.x + 90f * s, 10f, Screen.width - 570f * s);
                float by = Mathf.Clamp(head.Value.y - 190f * s, 160f * s, Screen.height - 400f * s);
                bubble = new Rect(bx, by, 560f * s, 116f * s);
                tail = new Rect(bx - 12f * s, by + bubble.height - 34f * s, 34f * s, 34f * s);
            }
            // Tail: a white diamond poking toward Ollie
            var matrix = GUI.matrix;
            GUIUtility.RotateAroundPivot(45f, tail.center);
            Fill(tail, Color.white);
            GUI.matrix = matrix;
            Rounded(bubble, Color.white);

            int shown = Mathf.Clamp(Mathf.FloorToInt((Time.unscaledTime - lineAt) * typeSpeed), 0, line.Length);
            GUI.color = new Color(0.12f, 0.08f, 0.05f);
            GUI.Label(new Rect(bubble.x + 22f * s, bubble.y, bubble.width - 44f * s, bubble.height), line.Substring(0, shown), bubbleText);
            GUI.color = Color.white;
        }

        private void DrawCounter(int[] offers)
        {
            // Paws resting on the counter, then the counter in front of the dog
            Fill(new Rect(0, oy + CounterY * s, Screen.width, Screen.height), new Color(0.42f, 0.25f, 0.12f));
            Fill(new Rect(0, oy + (CounterY - 8f) * s, Screen.width, 30f * s), new Color(0.63f, 0.42f, 0.22f));
            Fill(new Rect(0, oy + (CounterY + 22f) * s, Screen.width, 6f * s), new Color(0.3f, 0.17f, 0.08f));
            for (float y = CounterY + 100f; y < 1080f + 400f; y += 90f)
                Fill(new Rect(0, oy + y * s, Screen.width, 3f * s), new Color(0.36f, 0.21f, 0.1f));

            var paw = new Color(0.98f, 0.88f, 0.7f);
            foreach (float px in new[] { DogX + 4 * Px, DogX + 12 * Px })
            {
                Fill(R(px, CounterY - 18f, 4 * Px, 26f), paw);
                for (int t = 1; t < 4; t++) Fill(R(px + t * Px, CounterY - 12f, 2f, 14f), new Color(0.7f, 0.55f, 0.4f));
            }

            // The goods on display: one little box per offer, on either side of Ollie
            float[] spots = { 300f, 560f, 1300f, 1560f };
            for (int i = 0; i < offers.Length && i < spots.Length; i++)
            {
                var item = ItemAt(offers[i]);
                if (item == null) continue;
                var box = R(spots[i], CounterY - 66f, 96f, 66f);
                Fill(new Rect(box.x + 5f * s, box.y + 5f * s, box.width, box.height), new Color(0f, 0f, 0f, 0.25f));
                Fill(box, CategoryColor(item.category) * 0.75f);
                Fill(new Rect(box.x + 5f * s, box.y + 5f * s, box.width - 10f * s, box.height - 10f * s), CategoryColor(item.category));
                GUI.Label(box, item.icon, glyphStyle);
            }
        }

        private SpleefUpgrade ItemAt(int index) =>
            index >= 0 && index < upgrades.shopItems.Count ? upgrades.shopItems[index] : null;

        private static Color CategoryColor(UpgradeCategory category) => category switch
        {
            UpgradeCategory.Mining => new Color(0.95f, 0.7f, 0.2f),
            UpgradeCategory.Movement => new Color(0.35f, 0.6f, 1f),
            UpgradeCategory.Utility => new Color(0.4f, 0.82f, 0.45f),
            UpgradeCategory.Sabotage => new Color(0.92f, 0.32f, 0.3f),
            _ => Color.gray,
        };

        private void DrawCards(int[] offers, Wallet wallet, bool done, float top)
        {
            if (offers.Length == 0)
            {
                GUI.Label(R(0, top + 100, 1920, 60), "Ollie has nothing for you this time. You'll be in the next round!", labelStyle);
                return;
            }

            const float w = 340f, h = 300f, gap = 26f;
            float total = offers.Length * w + (offers.Length - 1) * gap;
            float x = (1920f - total) / 2f - (ShopStage.Active ? 110f : 0f); // leave room for the Done button
            var sabotage = upgrades.GetSabotage(Me);
            int hovered = -1;

            for (int slot = 0; slot < offers.Length; slot++, x += w + gap)
            {
                var item = ItemAt(offers[slot]);
                if (item == null) continue;
                int level = upgrades.GetUpgradeLevel(Me, item.type);
                int price = item.PriceAt(level);
                bool maxed = level >= item.maxStacks;
                Color cat = CategoryColor(item.category);

                var card = R(x, top, w, h);
                if (card.Contains(Event.current.mousePosition)) hovered = slot;
                bool lift = hovered == slot;
                if (lift) card.y -= 8f * s;
                Rounded(new Rect(card.x + 8f * s, card.y + 8f * s, card.width, card.height), new Color(0f, 0f, 0f, 0.3f));
                Rounded(card, lift ? new Color(1f, 0.98f, 0.9f) : new Color(0.97f, 0.93f, 0.84f));
                float y0 = card.y / s - oy / s; // card top in layout units (follows the hover lift)
                Fill(R(x, y0 + 14, w, 36), cat);
                GUI.color = new Color(0.1f, 0.06f, 0.03f);
                GUI.Label(R(x, y0 + 14, w, 36), $"{item.icon}   {item.category.ToString().ToUpperInvariant()}", cardSmall);

                GUI.color = new Color(0.12f, 0.08f, 0.05f);
                GUI.Label(R(x + 12, y0 + 56, w - 24, 42), item.upgradeName, cardTitle);
                GUI.color = new Color(0.25f, 0.18f, 0.12f);
                GUI.Label(R(x + 18, y0 + 98, w - 36, 80), item.description, cardText);

                // Stacks you already have
                string stackText;
                if (item.IsSabotage)
                    stackText = sabotage == item ? "Equipped" : sabotage != null ? $"Replaces your {sabotage.upgradeName}" : "Sabotage: one at a time";
                else if (item.maxStacks == 1)
                    stackText = level > 0 ? "Owned" : "One-time buy";
                else
                    stackText = $"Owned {level} / {item.maxStacks}";
                var key = Player.AbilityInput.KeyFor(item.type);
                if (key != KeyCode.None) stackText += $"   -   key {key}";
                GUI.color = new Color(0.35f, 0.25f, 0.15f);
                GUI.Label(R(x + 12, y0 + 182, w - 24, 28), stackText, cardSmall);
                GUI.color = Color.white;

                // Price (climbs with each stack you own) and buy button
                GUI.DrawTexture(R(x + 20, y0 + 226, 44, 44), coinIcon);
                GUI.color = new Color(0.45f, 0.3f, 0.05f);
                GUI.Label(R(x + 66, y0 + 222, 70, 52), maxed ? "-" : price.ToString(), cardTitle);
                GUI.color = Color.white;

                string label = maxed ? (item.IsSabotage ? "EQUIPPED" : item.maxStacks == 1 ? "OWNED" : "MAXED")
                    : done ? "DONE"
                    : wallet.coins < price ? $"NEED {price - wallet.coins} MORE"
                    : "BUY";
                bool canBuy = label == "BUY" && Time.unscaledTime >= buyBusyUntil;
                if (ShopStage.Active) ShopStage.Current.SetAvailable(slot, !maxed && wallet.coins >= price);
                GUI.enabled = canBuy;
                GUI.backgroundColor = canBuy ? new Color(0.35f, 0.85f, 0.4f) : new Color(0.6f, 0.6f, 0.6f);
                bool longLabel = label.Length > 7;
                if (GUI.Button(R(x + 140, y0 + 222, w - 160, 54), label, longLabel ? buttonSmallStyle : buttonStyle))
                {
                    buyBusyUntil = Time.unscaledTime + 0.6f; // until the server answers
                    upgrades.BuyServerRpc(slot);
                }
                GUI.enabled = true;
                GUI.backgroundColor = Color.white;
            }

            // Lifts the matching item on the 3D counter
            if (ShopStage.Active && Event.current.type == EventType.Repaint) ShopStage.Current.SetHovered(hovered);
        }

        private void DrawFooter(bool done, bool room)
        {
            // What you're carrying into the next round
            var owned = new System.Text.StringBuilder();
            foreach (var item in upgrades.shopItems)
            {
                int level = upgrades.GetUpgradeLevel(Me, item.type);
                if (level <= 0) continue;
                if (owned.Length > 0) owned.Append("   ");
                owned.Append(item.maxStacks > 1 ? $"{item.upgradeName} x{level}" : item.upgradeName);
            }
            GUI.color = new Color(1f, 1f, 1f, 0.8f);
            GUI.Label(R(0, room ? 1028 : 760, 1920, 34), owned.Length > 0 ? $"Your upgrades:   {owned}" : "No upgrades yet. Every 10 blocks you dig is a coin!", smallStyle);
            GUI.color = Color.white;

            // 3D room: Done sits to the right of the cards; 2D: centered underneath
            var doneRect = room ? R(1640, 760, 250, 200) : R(740, 900, 440, 86);
            if (!done)
            {
                GUI.backgroundColor = new Color(1f, 0.8f, 0.3f);
                if (GUI.Button(doneRect, room ? "DONE\nSHOPPING" : "DONE SHOPPING", buttonStyle))
                {
                    doneClicked = true;
                    upgrades.DoneShoppingServerRpc();
                    Say(Pick(DoneLines));
                    Audio.SoundFx.Play2D(Audio.Sound.Woof, 0.6f);
                }
                GUI.backgroundColor = Color.white;
            }
            else
            {
                int ready = upgrades.ShoppersDoneCount(out int total);
                string waiting = ready >= total ? "Everyone's ready!\nHere we go..." : $"Waiting for the others...\n({ready}/{total} ready)";
                GUI.Label(room ? doneRect : R(0, 910, 1920, 60), room ? waiting : waiting.Replace("\n", "  "), labelStyle);
            }
        }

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
            cardTitle = new GUIStyle(GUI.skin.label) { fontSize = F(32), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            cardText = new GUIStyle(GUI.skin.label) { fontSize = F(23), alignment = TextAnchor.UpperCenter, wordWrap = true };
            cardSmall = new GUIStyle(GUI.skin.label) { fontSize = F(21), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = F(28), fontStyle = FontStyle.Bold };
            buttonSmallStyle = new GUIStyle(buttonStyle) { fontSize = F(20) }; // long labels like "NEED 12 MORE" fit the button
            bubbleText = new GUIStyle(GUI.skin.label) { fontSize = F(30), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, wordWrap = true };
            glyphStyle = new GUIStyle(GUI.skin.label) { fontSize = F(40), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            glyphStyle.normal.textColor = new Color(0.1f, 0.06f, 0.03f);
            // Tinted by GUI.color: the same white rounded box makes cards, panels and the bubble
            roundBox = new GUIStyle { border = new RectOffset(16, 16, 16, 16) };
            roundBox.normal.background = roundTex;
            // The default label text is light gray; these draw on light cards, so let GUI.color decide
            foreach (var style in new[] { cardTitle, cardText, cardSmall, bubbleText, labelStyle, smallStyle, bigStyle })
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
