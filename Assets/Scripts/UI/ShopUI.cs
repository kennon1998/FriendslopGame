using UnityEngine;
using Unity.Netcode;
using Friendslop.Game;

namespace Friendslop.UI
{
    // Between-rounds shop screen. Ollie the shopkeeper dog (pixel art, pure flavor) sits behind a
    // wooden counter with your 3-4 offers on it. Buying and "done" are requests; UpgradeSystem
    // decides. Drawn with IMGUI like the scoreboard, laid out at 1920x1080 and scaled to fit.
    public partial class ShopUI : MonoBehaviour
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
    }
}
