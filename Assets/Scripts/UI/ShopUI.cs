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
            "Ayo the GOAT just walked in. Hi.",
            "Welcome welcome. Wipe your paws, fr.",
            "It's giving... customer. Slay.",
            "Oh you're back? Main character moment.",
            "Ollie's Shop: where sigmas spend.",
            "Rizz detected. Discounts not detected.",
            "Tralalero tralala, welcome in!",
            "Bombardiro shovelini has arrived!",
            "Pull up. The shop is open, no printer.",
            "Hiii bestie. Coins out, let's go.",
            "Certified dig moment. Come shop.",
            "Woof woof means welcome. I'm bilingual.",
        };
        static readonly string[] PityGreetings =
        {
            "Bro fell off. Literally. Here, shop.",
            "You got spleefed? That's an L. Coins help.",
            "Lava said hi? Massive crashout. Treat yourself.",
            "Down bad AND down a floor. I gotchu.",
            "NPC behavior out there. Let's fix that.",
            "Bro got cooked, grilled AND served.",
            "That fall was not very sigma of you.",
            "Gravity mogged you. Happens to the best.",
            "You were the floor's side quest. Unlucky.",
            "Skill issue? Nah. Shovel issue. Shop.",
            "It's ok. Even Ohio cats fall sometimes.",
            "Ratio'd by a hole. Let's bounce back.",
            "Emotional damage. Retail therapy time.",
            "Down astronomical. Up stonks soon.",
        };
        static readonly string[] BuyLines =
        {
            "W purchase. Aura +1000.",
            "Sheesh! Big spender energy!",
            "That upgrade is bussin fr.",
            "Sigma pick. I respect it. *wag wag*",
            "Ok you're actually cooking now.",
            "Mewing, mogging, mining. You got it all.",
            "Gyatt dang, that's a good pick.",
            "Receipt? In my belly. Enjoy!",
            "That's the meta. You read the patch notes.",
            "+10 rizz, +10 dig. Stonks.",
            "Rare W spotted in the wild.",
            "The lobby is NOT ready for you.",
            "Absolute cinema. *chef's paw*",
            "Locked in AND loaded. Respect.",
            "Bussin bussin. Five stars from Ollie.",
            "Cash money, dig honey. Thank you!",
            "Ok main character, I see you.",
            "That's so fire it's a Hellfire map.",
            "Your shovel is now 300% more drip.",
            "Purchase approved by the council of dogs.",
        };
        static readonly string[] SabotageLines =
        {
            "Heh. Somebody's about to get cooked.",
            "Diabolical. I didn't sell you that, no cap.",
            "Villain arc unlocked. Bark!",
            "Their floor? Gone. Reduced to atoms.",
            "Evil laugh? Evil laugh. Mwah ha... woof.",
            "Toxic? Nah. Strategic.",
            "Your friends will never recover fr.",
            "Bro chose violence. Valid.",
            "This one's banned in 12 dog parks.",
            "Crashout incoming. Grab popcorn.",
            "Opp-ortunity knocks. Heh.",
            "I'm not saying it's mean. It's mean.",
        };
        static readonly string[] BrokeLines =
        {
            "Broke cat alert. Go mine some blocks.",
            "Not enough coins? That's crazy. L.",
            "Bro thinks I take IOUs. I don't.",
            "Fanum tax hit your wallet? Rough.",
            "10 blocks = 1 coin. Do the math, bestie.",
            "Wallet looking like a decayed block.",
            "Insufficient aura. And insufficient coins.",
            "Window shopping is free. That's it.",
            "Card declined. Dog sigh.",
            "Brokie behavior detected. Dig more.",
            "I accept coins, not vibes. Sorry.",
            "Bro is NOT him financially. Yet.",
            "Bark bark (that means no).",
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
            "Brr brr patapim. Sorry, intrusive thought.",
            "Ballerina cappuccina. Cappuccina!",
            "Lirili larila, shopping is a vibe.",
            "Chimpanzini bananini... wait wrong game.",
            "I'm not a dog. I'm a lifestyle.",
            "Ever seen a cat buy a shovel? Peak cinema.",
            "Bro is taking longer than a loading screen.",
            "Rent's due. I'm watching your coins.",
            "Glazing my own shop rn. It's that good.",
            "Did you know? Lava is hot. Fun fact.",
            "My tail wag speed? Unmeasurable.",
            "The cats think they run this. Cute.",
            "Wait, are you mewing? Your jawline mogs.",
            "Sus... you've been looking at that card.",
            "Holding the line. Holding the counter.",
            "My barista era is temporary. Shop era is forever.",
            "Got the zoomies. Ignore me.",
            "Fun fact: I've never dug a hole. Dogs, right?",
            "I'd buy Dig Speed. But I'm not you.",
            "This counter is load-bearing. Don't lean.",
            "Ok but who ate my treats. Chat?",
            "I'm in my shopkeeper villain arc.",
            "The real upgrade was the friends we spleefed.",
            "Hurry up, the shovel market is volatile.",
        };
        static readonly string[] DoneLines =
        {
            "Go dig 'em up, champ! Lock in.",
            "Go cook 'em. Don't fall in the lava!",
            "Lock in. The floor won't save you.",
            "Go mog the lobby. Woof!",
            "Go touch grass. Then dig it up.",
            "Make 'em fall. Make me proud.",
            "Go be the final boss. Bark!",
            "Send 'em to the shadow realm. Respectfully.",
            "May your floor hold and theirs not.",
            "See you next round, legend.",
            "Go farm aura. And coins. Mostly coins.",
            "GG in advance. Don't throw.",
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

        private static ShopUI instance;

        public static void Ensure()
        {
            if (instance == null) instance = new GameObject("ShopUI").AddComponent<ShopUI>();
        }

        private void Update()
        {
            if (gameManager == null) gameManager = GameManager.Instance;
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

            // Card pictures are photographed here, outside OnGUI
            if (IsOpen && upgrades != null)
            {
                artTypes.Clear();
                foreach (int index in upgrades.LocalOffers)
                    if (ItemAt(index) is SpleefUpgrade item) artTypes.Add(item.type);
                CardArt.Prepare(artTypes);
            }
        }

        private readonly System.Collections.Generic.List<UpgradeType> artTypes = new();

        private void OnDestroy()
        {
            if (instance == this) instance = null;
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

        private GUIStyle signStyle, bigStyle, labelStyle, smallStyle, buttonStyle, bubbleText, glyphStyle, roundBox;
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
                Fill(new Rect(0, oy + 590f * s, Screen.width, Screen.height), new Color(0.05f, 0.03f, 0.02f, 0.55f));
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
            DrawCards(offers, wallet, done, room ? 612f : 300f);
            DrawFooter(done, room);
            PadNav.DrawHints(s);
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
                Fill(box, UpgradeCategories.ColorOf(item.category) * 0.75f);
                Fill(new Rect(box.x + 5f * s, box.y + 5f * s, box.width - 10f * s, box.height - 10f * s), UpgradeCategories.ColorOf(item.category));
                GUI.Label(box, item.icon, glyphStyle);
            }
        }

        private SpleefUpgrade ItemAt(int index) =>
            index >= 0 && index < upgrades.shopItems.Count ? upgrades.shopItems[index] : null;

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
            GUI.Label(R(0, room ? 1042 : 846, 1920, 34), owned.Length > 0 ? $"Your upgrades:   {owned}" : "No upgrades yet. Every 10 blocks you dig is a coin!", smallStyle);
            GUI.color = Color.white;

            // 3D room: Done sits to the right of the cards; 2D: centered underneath
            var doneRect = room ? R(1640, 760, 250, 200) : R(740, 900, 440, 86);
            if (!done)
            {
                GUI.backgroundColor = new Color(1f, 0.8f, 0.3f);
                if (PadNav.Button("shop.done", doneRect, room ? "DONE\nSHOPPING" : "DONE SHOPPING", buttonStyle))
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
