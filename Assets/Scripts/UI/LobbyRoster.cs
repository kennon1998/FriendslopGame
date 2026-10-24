using UnityEngine;
using Unity.Netcode;
using Friendslop.Game;
using Friendslop.Player;

namespace Friendslop.UI
{
    // The waiting-lobby screen, party-game style: eight tall player cards in two rows of four,
    // each washed in that player's cat color with their name on top, their cat live in 3D
    // (CatPreviewStage), a "< Color >" row (yours cycles), their ready status, and on your own card
    // the Ready button. The host gets Start under the cards. The rules live on the server
    // (GameManager lobby section); this only asks and shows.
    public class LobbyRoster : MonoBehaviour
    {
        const float CardW = 330f, CardH = 380f, Gap = 14f, TopRow = 160f;
        const float ArtY = 46f, ArtH = 200f; // the art area's width/height matches CatPreviewStage's cells
        public const string PrefsKey = "Friendslop.CatColor"; // the color you picked last (the Store preview uses it too)

        private GameManager gameManager;
        private CatPreviewStage stage;
        private bool askedForSavedColor;
        private GUIStyle nameStyle, rowStyle, arrowStyle, badgeStyle, emptyStyle, statusStyle, buttonStyle;
        private float styleScale = -1f;

        private static LobbyRoster instance;

        public static void Ensure()
        {
            if (instance == null) instance = new GameObject("LobbyRoster").AddComponent<LobbyRoster>();
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        private bool Showing =>
            gameManager != null && gameManager.IsSpawned && gameManager.CurrentState == GameState.Lobby &&
            NetworkManager.Singleton != null && NetworkManager.Singleton.IsConnectedClient;

        private void Update()
        {
            if (gameManager == null) gameManager = GameManager.Instance;
            bool show = Showing;
            if (show && stage == null) stage = CatPreviewStage.Ensure();
            if (stage != null) stage.SetVisible(show);
            if (!show)
            {
                if (gameManager == null || !gameManager.IsSpawned) askedForSavedColor = false;
                return;
            }

            // Who stands in which slot: join order
            var players = gameManager.Players;
            for (int slot = 0; slot < CatPreviewStage.Slots; slot++)
            {
                if (slot < players.Count)
                {
                    var bot = GameManager.IsBotId(players[slot].clientId) ? ShovelController.ById(players[slot].clientId) : null;
                    stage.SetSlot(slot, players[slot].clientId, players[slot].color, bot != null ? bot.BossIndex : -1, players[slot].Look);
                }
                else stage.SetSlot(slot, ulong.MaxValue, -1);
            }

            // Ask once for the color you used last time, if nobody has it, and wear your saved outfit
            ulong me = NetworkManager.Singleton.LocalClientId;
            if (!askedForSavedColor && gameManager.TryGetPlayer(me, out var mine))
            {
                askedForSavedColor = true;
                int saved = PlayerPrefs.GetInt(PrefsKey, -1);
                if (saved >= 0 && saved < PlayerColors.Palette.Length && saved != mine.color && !ColorInUse(saved, me))
                    gameManager.ChooseColorServerRpc(saved);
                SendOutfit();
            }
        }

        private void SendOutfit()
        {
            var look = CosmeticWallet.EquippedLook;
            gameManager.ChooseCosmeticsServerRpc(look.hat, look.finish, look.cape);
        }

        private bool ColorInUse(int color, ulong except)
        {
            foreach (var p in gameManager.Players)
                if (p.clientId != except && p.color == color) return true;
            return false;
        }

        // The next color in that direction that no ready player is holding
        private int CycleColor(int from, int step, ulong me)
        {
            int n = PlayerColors.Palette.Length;
            for (int i = 1; i <= n; i++)
            {
                int c = ((from + step * i) % n + n) % n;
                if (!gameManager.ColorLocked(c, me)) return c;
            }
            return from;
        }

        private void PickColor(int color)
        {
            gameManager.ChooseColorServerRpc(color);
            PlayerPrefs.SetInt(PrefsKey, color);
            PlayerPrefs.Save();
        }

        private void OnGUI()
        {
            if (!Showing || PauseMenu.IsOpen) return;
            GUI.depth = -80; // over the lobby screen, under the pause menu

            float s = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
            EnsureStyles(s);
            Rect R(float x, float y, float w, float h) =>
                new Rect((Screen.width - 1920f * s) / 2f + x * s, (Screen.height - 1080f * s) / 2f + y * s, w * s, h * s);

            ulong me = NetworkManager.Singleton.LocalClientId;
            ulong host = NetworkManager.ServerClientId;
            var players = gameManager.Players;

            float rowW = CatPreviewStage.Columns * CardW + (CatPreviewStage.Columns - 1) * Gap;
            float left = (1920f - rowW) / 2f;
            if (styleOpen)
            {
                // The outfit panel sits over the lobby; everything under it waits
                GUI.enabled = false;
            }
            for (int slot = 0; slot < CatPreviewStage.Slots; slot++)
            {
                int col = slot % CatPreviewStage.Columns, row = slot / CatPreviewStage.Columns;
                float x = left + col * (CardW + Gap);
                float y = TopRow + row * (CardH + Gap);
                if (slot < players.Count) DrawCard(R, s, slot, players[slot], x, y, me, host);
                else DrawEmpty(R, s, x, y, slot, me == host);
            }

            if (!gameManager.TryGetPlayer(me, out var mine)) { GUI.enabled = true; styleOpen = false; return; }

            // Under the cards: what's happening, then the host's Start in the bottom middle
            float barY = TopRow + 2f * CardH + Gap + 6f;
            int readyCount = 0;
            foreach (var p in players) if (p.ready) readyCount++;
            float startsIn = gameManager.LobbyStartsIn;
            bool isHost = me == host;
            string status = startsIn >= 0f ? $"Everyone's ready! Starting in {Mathf.CeilToInt(startsIn)}..."
                : !mine.ready && gameManager.ColorClashes(me) ? "Someone else has your color. Pick another one to ready up."
                : !mine.ready ? "Pick your color, then ready up"
                : isHost ? $"Ready ({readyCount}/{players.Count}). Start now, or wait for everyone"
                : $"Waiting for everyone to ready up ({readyCount}/{players.Count})";
            GUI.Label(R(left, barY, rowW, 40), status, statusStyle);

            if (isHost)
            {
                GUI.enabled = mine.ready && !styleOpen;
                GUI.backgroundColor = new Color(1f, 0.8f, 0.3f);
                if (PadNav.Button("lobby.start", R((1920f - 340f) / 2f, barY + 46f, 340, 64), "START GAME", buttonStyle))
                    gameManager.RequestStartGameServerRpc();
                GUI.backgroundColor = Color.white;
                GUI.enabled = !styleOpen;
            }

            // Match length: everyone sees it, the host changes it ("< 10 ROUNDS >")
            var roundsRect = R((1920f - 340f) / 2f - 300f, barY + 46f, 280, 64);
            Fill(roundsRect, new Color(0f, 0f, 0f, 0.5f));
            GUI.Label(roundsRect, $"{gameManager.RoundsPerMatch} ROUNDS", rowStyle);
            if (isHost)
            {
                int[] choices = GameManager.RoundChoices;
                int at = Mathf.Max(0, System.Array.IndexOf(choices, gameManager.RoundsPerMatch));
                if (PadNav.Button("lobby.roundsPrev", R((1920f - 340f) / 2f - 300f, barY + 46f, 54, 64), "<", arrowStyle) && at > 0)
                    gameManager.SetMatchRoundsServerRpc(choices[at - 1]);
                if (PadNav.Button("lobby.roundsNext", R((1920f - 340f) / 2f - 74f, barY + 46f, 54, 64), ">", arrowStyle) && at < choices.Length - 1)
                    gameManager.SetMatchRoundsServerRpc(choices[at + 1]);
            }

            // Floors on every map: everyone sees it, the host changes it ("< 5 FLOORS >"), on the
            // other side of Start
            var arena = ArenaManager.Instance;
            if (arena != null)
            {
                float fx = (1920f + 340f) / 2f + 20f;
                var floorsRect = R(fx, barY + 46f, 280, 64);
                Fill(floorsRect, new Color(0f, 0f, 0f, 0.5f));
                GUI.Label(floorsRect, $"{arena.floorCount} FLOORS", rowStyle);
                if (isHost)
                {
                    if (PadNav.Button("lobby.floorsPrev", R(fx, barY + 46f, 54, 64), "<", arrowStyle) && arena.floorCount > ArenaManager.MinFloors)
                        arena.SetFloorsServerRpc(arena.floorCount - 1);
                    if (PadNav.Button("lobby.floorsNext", R(fx + 226f, barY + 46f, 54, 64), ">", arrowStyle) && arena.floorCount < ArenaManager.MaxFloors)
                        arena.SetFloorsServerRpc(arena.floorCount + 1);
                }
            }

            if (styleOpen)
            {
                GUI.enabled = true;
                DrawStylePanel(R);
            }
        }

        // ----- Your outfit: cycle through the cosmetics you own (bought in the main menu's Store) -----

        private bool styleOpen;
        private static readonly (CosmeticSlot slot, string label)[] StyleRows =
        {
            (CosmeticSlot.Hat, "HAT"), (CosmeticSlot.Finish, "FUR"), (CosmeticSlot.Cape, "CAPE"),
        };

        private void DrawStylePanel(Layout R)
        {
            const float W = 620f, H = 400f;
            float px = (1920f - W) / 2f, py = 300f;
            Fill(R(px, py, W, H), new Color(0.07f, 0.08f, 0.11f, 0.96f));
            Frame(R(px, py, W, H), new Color(1f, 0.8f, 0.3f), 3f * styleScale);
            GUI.Label(R(px, py + 14, W, 44), $"YOUR STYLE      {CosmeticWallet.Crowns} CROWNS", nameStyle);

            float y = py + 76f;
            for (int i = 0; i < StyleRows.Length; i++)
            {
                var (slot, label) = StyleRows[i];
                var worn = CosmeticWallet.Equipped(slot);
                bool owns = CosmeticWallet.OwnsAny(slot);
                GUI.Label(R(px + 20, y, 120, 50), label, rowStyle);
                var box = R(px + 150, y, W - 170, 50);
                Fill(box, new Color(0f, 0f, 0f, 0.45f));
                GUI.Label(box, worn != null ? worn.name : owns ? "None" : "None (buy in the Store)", rowStyle);
                if (owns)
                {
                    int step = 0;
                    if (PadNav.Button($"lobby.style{i}.prev", R(px + 150, y, 54, 50), "<", arrowStyle)) step = -1;
                    if (PadNav.Button($"lobby.style{i}.next", R(px + W - 74, y, 54, 50), ">", arrowStyle)) step = 1;
                    if (step != 0)
                    {
                        CosmeticWallet.Equip(slot, CosmeticWallet.Cycle(slot, worn, step));
                        SendOutfit();
                    }
                }
                y += 64f;
            }

            GUI.Label(R(px, y + 4, W, 30), "Win a match against a friend to earn a crown", rowStyle);
            GUI.backgroundColor = new Color(0.35f, 0.95f, 0.45f);
            if (PadNav.Button("lobby.style.done", R(px + (W - 240f) / 2f, py + H - 74f, 240, 56), "DONE", buttonStyle) || PadNav.Cancel())
                styleOpen = false;
            GUI.backgroundColor = Color.white;
        }

        private delegate Rect Layout(float x, float y, float w, float h);

        private void DrawCard(Layout R, float s, int slot, PlayerEntry p, float x, float y, ulong me, ulong host)
        {
            bool mineCard = p.clientId == me;
            var color = PlayerColors.SwatchAt(p.color);
            bool clash = gameManager.ColorClashes(p.clientId);

            // The whole card in the cat's color, darker toward the rows; the border shows ready / clash
            Fill(R(x, y, CardW, CardH), Shade(color, 0.55f));
            Fill(R(x + 8, y + ArtY, CardW - 16, ArtH), Shade(color, 0.8f));
            var border = p.ready ? new Color(0.35f, 1f, 0.45f) : clash ? new Color(1f, 0.3f, 0.25f) : Shade(color, 0.3f);
            Frame(R(x, y, CardW, CardH), border, (p.ready || clash ? 5f : 3f) * s);

            // Name on top, with tags in the corners
            TextFit.Label(R(x + 8, y + 6, CardW - 16, 38), p.name.ToString(), nameStyle); // a long Steam name shrinks to fit

            // The cat, live, with tags in the picture's top corners
            if (stage != null && stage.Texture != null)
                GUI.DrawTextureWithTexCoords(R(x + 8, y + ArtY, CardW - 16, ArtH), stage.Texture, CatPreviewStage.CellUV(slot));
            if (p.clientId == host) Badge(R(x + 14, y + ArtY + 6, 64, 24), "HOST", new Color(1f, 0.8f, 0.2f), Color.black);
            if (mineCard) Badge(R(x + CardW - 66, y + ArtY + 6, 52, 24), "YOU", Color.white, Color.black);
            // Your outfit (hat, fur, cape): opens the style panel
            if (mineCard && PadNav.Button("lobby.style", R(x + CardW - 108, y + ArtY + ArtH - 40, 94, 32), "STYLE", arrowStyle)) styleOpen = true;
            bool botCard = GameManager.IsBotId(p.clientId);
            var botShovel = botCard ? ShovelController.ById(p.clientId) : null;
            bool bossCard = botShovel != null && botShovel.BossIndex >= 0;
            if (bossCard) Badge(R(x + 14, y + ArtY + 6, 64, 24), "BOSS", new Color(0.9f, 0.25f, 0.2f), Color.white);
            else if (botCard) Badge(R(x + 14, y + ArtY + 6, 56, 24), "BOT", new Color(0.55f, 0.8f, 1f), Color.black);

            // Row 1: "< Color >". Arrows only on your own card (unready to change color)
            float rowY = y + ArtY + ArtH + 8f;
            var rowRect = R(x + 8, rowY, CardW - 16, 36);
            Fill(rowRect, new Color(0f, 0f, 0f, 0.4f));
            string colorName = PlayerColors.Palette[Mathf.Clamp(p.color, 0, PlayerColors.Palette.Length - 1)].name;
            GUI.Label(rowRect, colorName, rowStyle);
            if (mineCard)
            {
                GUI.enabled = !p.ready && !styleOpen;
                if (PadNav.Button("lobby.colorPrev", R(x + 8, rowY, 44, 36), "<", arrowStyle)) PickColor(CycleColor(p.color, -1, me));
                if (PadNav.Button("lobby.colorNext", R(x + CardW - 52, rowY, 44, 36), ">", arrowStyle)) PickColor(CycleColor(p.color, 1, me));
                GUI.enabled = !styleOpen;
            }

            // Row 2: ready status. A bot is always ready, so its row says what it is instead
            // (the host's arrows switch it between bot, each boss, and an open slot)
            rowY += 42f;
            var statusRect = R(x + 8, rowY, CardW - 16, 36);
            int kind = bossCard ? botShovel.BossIndex + 2 : 1;
            if (botCard && me == host) KindRow(R, x, rowY, 36, $"lobby.bot{slot}", p.clientId, kind);
            else if (botCard) { Fill(statusRect, kind >= 2 ? new Color(0.55f, 0.12f, 0.1f, 0.85f) : new Color(0.25f, 0.8f, 0.35f, 0.9f)); GUI.Label(statusRect, kind >= 2 ? KindName(kind) + " BOSS" : "READY", rowStyle); }
            else if (p.ready) { Fill(statusRect, new Color(0.25f, 0.8f, 0.35f, 0.9f)); GUI.Label(statusRect, "READY", rowStyle); }
            else if (clash) { Fill(statusRect, new Color(0.85f, 0.2f, 0.15f, 0.9f)); GUI.Label(statusRect, "SAME COLOR!", rowStyle); }
            else { Fill(statusRect, new Color(0f, 0f, 0f, 0.4f)); GUI.Label(statusRect, "Not ready", rowStyle); }

            // Row 3 (a bot's card): its difficulty; the host can change it or remove the bot
            if (botCard)
            {
                rowY += 42f;
                var bot = ShovelController.ById(p.clientId);
                int diff = bot != null ? Mathf.Clamp(bot.BotDifficulty, 0, GameManager.BotDifficulties.Length - 1) : 1;
                var diffRect = R(x + 8, rowY, CardW - 16 - (me == host ? 52 : 0), 40);
                Fill(diffRect, new Color(0f, 0f, 0f, 0.4f));
                GUI.Label(diffRect, GameManager.BotDifficulties[diff], rowStyle);
                if (me == host)
                {
                    if (PadNav.Button($"lobby.bot{slot}.easier", R(x + 8, rowY, 44, 40), "<", arrowStyle) && diff > 0)
                        gameManager.SetBotDifficultyServerRpc(p.clientId, diff - 1);
                    if (PadNav.Button($"lobby.bot{slot}.harder", R(x + CardW - 104, rowY, 44, 40), ">", arrowStyle) && diff < GameManager.BotDifficulties.Length - 1)
                        gameManager.SetBotDifficultyServerRpc(p.clientId, diff + 1);
                    GUI.backgroundColor = new Color(1f, 0.45f, 0.4f);
                    if (PadNav.Button($"lobby.bot{slot}.remove", R(x + CardW - 52, rowY, 44, 40), "X", arrowStyle))
                        gameManager.RemoveBotServerRpc(p.clientId);
                    GUI.backgroundColor = Color.white;
                }
                return;
            }

            // Row 3 (your card): the Ready button
            if (!mineCard) return;
            rowY += 42f;
            string label = p.ready ? "UNREADY" : clash ? "COLOR TAKEN" : "READY!";
            GUI.enabled = (p.ready || !clash) && !styleOpen;
            GUI.backgroundColor = p.ready ? new Color(0.75f, 0.75f, 0.78f) : new Color(0.35f, 0.95f, 0.45f);
            if (PadNav.Button("lobby.ready", R(x + 8, rowY, CardW - 16, 40), label, buttonStyle))
                gameManager.SetReadyServerRpc(!p.ready);
            GUI.backgroundColor = Color.white;
            GUI.enabled = !styleOpen;
        }

        private void DrawEmpty(Layout R, float s, float x, float y, int slot, bool isHost)
        {
            Fill(R(x, y, CardW, CardH), new Color(0f, 0f, 0f, 0.35f));
            Frame(R(x, y, CardW, CardH), new Color(1f, 1f, 1f, 0.15f), 2f * s);
            GUI.Label(R(x, y, CardW, CardH - (isHost ? 80f : 0f)), "Waiting for player...", emptyStyle);
            if (!isHost) return;
            // The host's arrows fill the slot: open for a player, a bot, or a boss (GameManager.Bots)
            KindRow(R, x, y + CardH - 110, 56, $"lobby.slot{slot}", ulong.MaxValue, 0);
        }

        // What a slot holds, as the host cycles it: 0 open (a player can join), 1 cat bot,
        // 2 and up a boss (BossType.All[kind - 2])
        private static int KindCount => 2 + BossType.All.Count;

        private static string KindName(int kind) =>
            kind == 0 ? "PLAYER" : kind == 1 ? "BOT" : BossType.All[kind - 2].bossName.ToUpperInvariant();

        // "< BOT >": the host's arrows switch the slot's kind; it changes as soon as you click
        private void KindRow(Layout R, float x, float rowY, float h, string id, ulong botId, int kind)
        {
            var rect = R(x + 8, rowY, CardW - 16, h);
            Fill(rect, kind >= 2 ? new Color(0.55f, 0.12f, 0.1f, 0.85f) : new Color(0f, 0f, 0f, 0.4f));
            GUI.Label(rect, KindName(kind), rowStyle);
            if (PadNav.Button(id + ".kindPrev", R(x + 8, rowY, 44, h), "<", arrowStyle)) SetKind(botId, kind, (kind - 1 + KindCount) % KindCount);
            if (PadNav.Button(id + ".kindNext", R(x + CardW - 52, rowY, 44, h), ">", arrowStyle)) SetKind(botId, kind, (kind + 1) % KindCount);
        }

        private void SetKind(ulong botId, int from, int to)
        {
            if (to == from) return;
            if (from == 0) gameManager.AddBotServerRpc(to - 2);           // open -> bot (-1) or boss
            else if (to == 0) gameManager.RemoveBotServerRpc(botId);      // back to an open slot
            else gameManager.SetBotBossServerRpc(botId, to - 2);          // bot <-> boss
        }

        private static Color Shade(Color c, float k) => new Color(c.r * k, c.g * k, c.b * k, 1f);

        private void Badge(Rect r, string text, Color back, Color ink)
        {
            Fill(r, back);
            GUI.color = ink;
            GUI.Label(r, text, badgeStyle);
            GUI.color = Color.white;
        }

        private static void Fill(Rect r, Color c)
        {
            GUI.color = c;
            GUI.DrawTexture(r, Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        private static void Frame(Rect r, Color c, float t)
        {
            Fill(new Rect(r.x, r.y, r.width, t), c);
            Fill(new Rect(r.x, r.yMax - t, r.width, t), c);
            Fill(new Rect(r.x, r.y, t, r.height), c);
            Fill(new Rect(r.xMax - t, r.y, t, r.height), c);
        }

        private void EnsureStyles(float s)
        {
            if (Mathf.Approximately(styleScale, s)) return;
            styleScale = s;
            int F(float size) => Mathf.Max(8, Mathf.RoundToInt(size * s));
            nameStyle = new GUIStyle(GUI.skin.label) { fontSize = F(26), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
            rowStyle = new GUIStyle(GUI.skin.label) { fontSize = F(19), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            arrowStyle = new GUIStyle(GUI.skin.button) { fontSize = F(18) };
            badgeStyle = new GUIStyle(GUI.skin.label) { fontSize = F(15), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            emptyStyle = new GUIStyle(GUI.skin.label) { fontSize = F(22), fontStyle = FontStyle.Italic, alignment = TextAnchor.MiddleCenter };
            statusStyle = new GUIStyle(GUI.skin.label) { fontSize = F(26), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, wordWrap = true };
            buttonStyle = new GUIStyle(GUI.skin.button) { fontSize = F(22), fontStyle = FontStyle.Bold };
            // White text so GUI.color picks each label's color
            foreach (var st in new[] { nameStyle, rowStyle, badgeStyle, statusStyle })
                st.normal.textColor = Color.white;
            emptyStyle.normal.textColor = new Color(1f, 1f, 1f, 0.4f);
        }
    }
}
