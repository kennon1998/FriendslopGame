using UnityEngine;
using UnityEngine.UI;
using TMPro;
using Unity.Netcode;

namespace Friendslop.UI
{
    public class LobbyUI : MonoBehaviour
    {
        [Header("Connection Panel")]
        public GameObject connectionPanel;
        public TMP_InputField addressInput;
        public TMP_InputField portInput;
        public Button hostButton;
        public Button joinButton;

        [Header("Lobby Panel")]
        public GameObject lobbyPanel;
        public TextMeshProUGUI playerCountText;
        public Button startGameButton;

        [Header("In-Game HUD")]
        public GameObject hudPanel;
        public TextMeshProUGUI roundText;
        public TextMeshProUGUI countdownText;
        public TextMeshProUGUI scoreText;
        public TextMeshProUGUI eliminatedText;

        [Header("Game Over Panel")]
        public GameObject gameOverPanel;
        public TextMeshProUGUI winnerText;
        public Button playAgainButton;

        [Header("Menu Background")]
        public string backgroundResource = "MenuBackground";
        // Width / height of the original image. Unity's default import rescales
        // non-power-of-two textures, so the loaded texture's own size can't be trusted.
        public float backgroundAspect = 1536f / 1024f;
        [Range(0f, 1f)] public float backgroundDim = 0.35f;
        [Tooltip("Behind the player cards in the lobby (the name / join screen uses backgroundResource)")]
        public string lobbyBackgroundResource = "LobbyBackground";
        public float lobbyBackgroundAspect = 1672f / 941f;

        [Header("References")]
        public Network.NetworkSetup networkSetup;

        private Game.GameManager gameManager;

        private void Start()
        {
            // Play pressed with the arena scene open (editor): start from the main menu like the
            // real game, instead of this scene's old Host / Join screen
            if (!MainMenu.Shown && !Network.NetworkSetup.PendingAutoHost && string.IsNullOrEmpty(Network.NetworkSetup.PendingJoin))
            {
                UnityEngine.SceneManagement.SceneManager.LoadScene(SceneLoader.MainMenuScene);
                return;
            }

            // First screen: name, HOST GAME, JOIN GAME. Join opens the code / IP box (SetJoinMode).
            if (hostButton != null)
                hostButton.onClick.AddListener(OnHostButton);
            if (joinButton != null)
                joinButton.onClick.AddListener(OnJoinButton);
            if (addressInput != null)
                addressInput.onSubmit.AddListener(_ => { if (joinMode) OnJoinClicked(); });
            if (startGameButton != null)
                startGameButton.onClick.AddListener(OnStartGameClicked);
            if (playAgainButton != null)
                playAgainButton.onClick.AddListener(OnStartGameClicked);

            ShowPanel(connectionPanel);

            if (addressInput != null && addressInput.placeholder is TMP_Text placeholder)
                placeholder.text = "Join code or IP address";

            AddBackground(connectionPanel, backgroundResource, backgroundAspect);
            AddBackground(lobbyPanel, lobbyBackgroundResource, lobbyBackgroundAspect);
            CreateNameInput();
            PauseMenu.Ensure(); // Esc menu works from the first screen onward
            ShopUI.Ensure();
            CoinHud.Ensure();
            Audio.MusicPlayer.Ensure();
            MapVoteUI.Ensure();
            LobbyRoster.Ensure(); // the player cards with live cats, colors and ready
            KillFeedUI.Ensure();  // who dug who out (GameManager.Credit)
            PodiumScreen.Ensure(); // the top three after the last round

            // Coming back from a game (the scene was reloaded)
            if (!string.IsNullOrEmpty(Network.NetworkSetup.PendingMenuMessage))
            {
                SetStatus(Network.NetworkSetup.PendingMenuMessage);
                Network.NetworkSetup.PendingMenuMessage = null;
            }
            // No port box: games use NetworkSetup.defaultPort (7777); join codes don't need one
            if (portInput != null) portInput.gameObject.SetActive(false);
            if (addressInput != null) addressInput.text = ""; // the scene's 127.0.0.1 default
            SetJoinMode(false);

            // The main menu's HOST GAME / JOIN GAME (or Play Again's new lobby): go straight there.
            // The old join screen's boxes stay hidden meanwhile; they come back only if joining fails.
            if (Network.NetworkSetup.PendingAutoHost)
            {
                Network.NetworkSetup.PendingAutoHost = false;
                SetConnectionControlsVisible(false);
                SetStatus("Starting game...");
                Invoke(nameof(OnHostClicked), 0.2f); // after NetworkSetup.Start has registered prefabs
            }
            else if (!string.IsNullOrEmpty(Network.NetworkSetup.PendingJoin))
            {
                if (addressInput != null) addressInput.text = Network.NetworkSetup.PendingJoin;
                SetConnectionControlsVisible(false);
                bool steamInvite = Network.NetworkSetup.PendingJoin.StartsWith(Network.SteamManager.JoinPrefix);
                SetStatus(steamInvite ? "Joining your friend's game..." : $"Joining {Network.NetworkSetup.PendingJoin}...");
                Network.NetworkSetup.PendingJoin = null;
                Invoke(nameof(OnJoinClicked), 0.2f); // a failed join brings the boxes back with the reason
            }
        }

        // ----- Menu background (cat art behind the name / join code screens) -----

        private void AddBackground(GameObject panel, string resource, float aspect)
        {
            if (panel == null || string.IsNullOrEmpty(resource)) return;
            var texture = Resources.Load<Texture2D>(resource);
            if (texture == null)
            {
                Debug.LogWarning($"[Friendslop] Menu background '{resource}' not found in Resources");
                return;
            }

            // Fills the screen and crops the overflow, like CSS background-size: cover
            var go = new GameObject("Background", typeof(RectTransform));
            go.transform.SetParent(panel.transform, false);
            go.transform.SetAsFirstSibling(); // behind the buttons and inputs
            var image = go.AddComponent<RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            var fitter = go.AddComponent<AspectRatioFitter>();
            fitter.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = aspect;

            // Darken it a bit so the white text and inputs stay readable
            var dim = new GameObject("BackgroundDim", typeof(RectTransform));
            dim.transform.SetParent(panel.transform, false);
            dim.transform.SetSiblingIndex(1);
            var dimRect = (RectTransform)dim.transform;
            dimRect.anchorMin = Vector2.zero;
            dimRect.anchorMax = Vector2.one;
            dimRect.sizeDelta = Vector2.zero;
            var dimImage = dim.AddComponent<Image>();
            dimImage.color = new Color(0f, 0f, 0f, backgroundDim);
            dimImage.raycastTarget = false;
        }

        // ----- Username (required before hosting or joining) -----

        private TMP_InputField nameInput;

        private void CreateNameInput()
        {
            if (connectionPanel == null || nameInput != null) return;

            var go = TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
            go.name = "NameInput";
            go.transform.SetParent(connectionPanel.transform, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = new Vector2(0f, 158f);
            rect.sizeDelta = new Vector2(300f, 44f);

            nameInput = go.GetComponent<TMP_InputField>();
            nameInput.characterLimit = Game.PlayerProfile.MaxNameLength;
            nameInput.text = Game.PlayerProfile.LocalName;
            go.SetActive(!Game.PlayerProfile.UsesSteamName); // with Steam your name is your Steam name
            if (nameInput.placeholder is TMP_Text ph)
                ph.text = $"Your name (max {Game.PlayerProfile.MaxNameLength})";
        }

        private bool EnsureName()
        {
            if (Game.PlayerProfile.UsesSteamName) return true; // the host still filters every name
            string name = Game.PlayerProfile.Sanitize(nameInput != null ? nameInput.text : Game.PlayerProfile.LocalName);
            if (string.IsNullOrEmpty(name))
            {
                SetStatus($"Enter a name first (up to {Game.PlayerProfile.MaxNameLength} characters)");
                if (nameInput != null) nameInput.ActivateInputField();
                return false;
            }
            if (!Game.NameFilter.IsAllowed(name))
            {
                SetStatus("That name isn't allowed. Pick a different one.");
                if (nameInput != null) nameInput.ActivateInputField();
                return false;
            }
            Game.PlayerProfile.LocalName = name;
            if (nameInput != null) nameInput.text = name;
            return true;
        }

        private void OnDestroy()
        {
            if (gameManager == null) return;
            gameManager.OnGameStateChanged -= OnGameStateChanged;
            gameManager.OnPlayerEliminated -= OnPlayerElim;
            gameManager.OnScoreChanged -= OnScoreUpdate;
            gameManager.OnCountdownTick -= OnCountdown;
            gameManager.OnRoundResult -= OnRoundResult;
            gameManager.OnGameWinner -= OnGameWinner;
            gameManager.OnCrownEarned -= OnCrownEarned;
        }

        private void Update()
        {
            UpdateControllerSelection();

            if (gameManager == null)
            {
                gameManager = Game.GameManager.Instance;
                if (gameManager != null)
                {
                    gameManager.OnGameStateChanged += OnGameStateChanged;
                    gameManager.OnPlayerEliminated += OnPlayerElim;
                    gameManager.OnScoreChanged += OnScoreUpdate;
                    gameManager.OnCountdownTick += OnCountdown;
                    gameManager.OnRoundResult += OnRoundResult;
                    gameManager.OnGameWinner += OnGameWinner;
                    gameManager.OnCrownEarned += OnCrownEarned;
                }
            }

            bool live = gameManager != null && gameManager.IsSpawned;

            // countdownTimer is a NetworkVariable, so this works on clients too
            // (OnCountdownTick only fires on the server)
            if (live && gameManager.CurrentState == Game.GameState.Starting)
                OnCountdown(gameManager.Countdown);

            // LobbyRoster draws the player cards and the Ready / Start buttons now; the scene's
            // old player-list text and Start button stay hidden
            if (lobbyPanel != null && lobbyPanel.activeSelf)
            {
                if (playerCountText != null && playerCountText.gameObject.activeSelf) playerCountText.gameObject.SetActive(false);
                if (startGameButton != null && startGameButton.gameObject.activeSelf) startGameButton.gameObject.SetActive(false);
            }

            if (live && scoreText != null && NetworkManager.Singleton != null)
                scoreText.text = $"Score: {gameManager.GetScore(NetworkManager.Singleton.LocalClientId)}";

            if (resultHideAt > 0f && Time.time > resultHideAt && eliminatedText != null)
            {
                eliminatedText.gameObject.SetActive(false);
                resultHideAt = 0f;
            }

            if (copyLabelResetAt > 0f && Time.time > copyLabelResetAt && copyCodeLabel != null)
            {
                copyCodeLabel.text = "COPY";
                copyLabelResetAt = 0f;
            }
        }

        // ----- Round results -----

        private float resultHideAt;

        private void OnRoundResult(string message)
        {
            if (eliminatedText == null) return;
            eliminatedText.gameObject.SetActive(true);
            eliminatedText.text = message;
            resultHideAt = Time.time + 2.5f;
        }

        // Only on the winner's machine, right after the banner
        private void OnCrownEarned(int total)
        {
            if (winnerText != null) winnerText.text += $"\n+1 CROWN!  ({total} total, spend them in the Store)";
        }

        private void OnGameWinner(string banner)
        {
            if (winnerText != null) winnerText.text = banner;
        }

        // ----- Scoreboard (hold Tab) -----

        private GUIStyle boardTitle, boardRow, boardRowDim, boardHeader;
        private float boardScale;

        // ----- Controller on the uGUI screens -----

        // The join and game-over screens are uGUI: the EventSystem (InputSystemUIInputModule) moves
        // between buttons once one is selected, so select one when a gamepad is picked up. The lobby
        // shares the screen with the IMGUI vote panel, so there PadNav drives both and the Start
        // button is one of its targets (OnGUI below); nothing is uGUI-selected, or A would press twice.
        private void UpdateControllerSelection()
        {
            var events = UnityEngine.EventSystems.EventSystem.current;
            if (events == null || !Player.GameInput.UsingGamepad) return;

            if (lobbyPanel != null && lobbyPanel.activeSelf)
            {
                if (events.currentSelectedGameObject != null) events.SetSelectedGameObject(null);
                return;
            }

            Selectable want = null;
            if (connectionPanel != null && connectionPanel.activeSelf) want = hostButton;
            else if (gameOverPanel != null && gameOverPanel.activeSelf && playAgainButton != null && playAgainButton.gameObject.activeInHierarchy) want = playAgainButton;
            var current = events.currentSelectedGameObject;
            if (want != null && (current == null || !current.activeInHierarchy))
                events.SetSelectedGameObject(want.gameObject);
        }

        // Screen rectangle of a uGUI element, in IMGUI coordinates (y down)
        private static Rect GuiRect(RectTransform rt)
        {
            var corners = new Vector3[4];
            rt.GetWorldCorners(corners); // overlay canvas: world = screen pixels
            float xMin = corners[0].x, yMin = corners[0].y, xMax = corners[2].x, yMax = corners[2].y;
            return new Rect(xMin, Screen.height - yMax, xMax - xMin, yMax - yMin);
        }

        private void OnGUI()
        {
            // Lobby: the host's Start button as a controller target next to the vote panel
            if (lobbyPanel != null && lobbyPanel.activeSelf && startGameButton != null && startGameButton.gameObject.activeInHierarchy
                && startGameButton.interactable && PadNav.Region("lobby.start", GuiRect((RectTransform)startGameButton.transform)))
                OnStartGameClicked();

            if (!Player.GameInput.ScoreboardHeld) return; // Tab / View (Share)
            if (gameManager == null || !gameManager.IsSpawned) return;

            // Everything is laid out at 1080p and scaled to the actual screen
            float s = Mathf.Max(0.75f, Screen.height / 1080f);
            if (boardRow == null || !Mathf.Approximately(boardScale, s))
            {
                boardScale = s;
                boardTitle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(40 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };
                boardRow = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(32 * s), alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Overflow };
                boardRowDim = new GUIStyle(boardRow);
                boardRowDim.normal.textColor = new Color(1f, 1f, 1f, 0.45f);
                boardHeader = new GUIStyle(boardRowDim) { fontSize = Mathf.RoundToInt(26 * s) };
            }

            var rows = new System.Collections.Generic.List<Game.PlayerEntry>();
            foreach (var p in gameManager.Players) rows.Add(p);
            rows.Sort((a, b) => b.score.CompareTo(a.score));

            float w = Mathf.Min(Screen.width - 40f, 900f * s);
            float pad = 40f * s, titleH = 64f * s, headerH = 44f * s, rowH = 52f * s;
            float h = titleH + headerH + rowH * Mathf.Max(1, rows.Count) + pad;
            var area = new Rect((Screen.width - w) / 2f, Screen.height * 0.14f, w, h);

            // Columns as fractions of the width so they never overlap
            float nameX = area.x + pad, nameW = w * 0.44f;
            float killsX = area.x + w * 0.50f, killsW = w * 0.14f;
            float pointsX = area.x + w * 0.66f, pointsW = w * 0.14f;
            float statusX = area.x + w * 0.82f, statusW = w * 0.15f;

            GUI.color = new Color(0f, 0f, 0f, 0.8f);
            GUI.DrawTexture(area, Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(area.x, area.y + 10f * s, w, titleH), $"SCOREBOARD   Round {gameManager.RoundNumber} / {gameManager.RoundsPerMatch}", boardTitle);
            float headerY = area.y + titleH;
            GUI.Label(new Rect(nameX, headerY, nameW, headerH), "NAME", boardHeader);
            GUI.Label(new Rect(killsX, headerY, killsW, headerH), "KILLS", boardHeader);
            GUI.Label(new Rect(pointsX, headerY, pointsW, headerH), "POINTS", boardHeader);
            GUI.Label(new Rect(statusX, headerY, statusW, headerH), "STATUS", boardHeader);

            ulong me = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
            for (int i = 0; i < rows.Count; i++)
            {
                var p = rows[i];
                float y = headerY + headerH + rowH * i;
                var style = p.alive ? boardRow : boardRowDim;

                if (p.clientId == me)
                {
                    GUI.color = new Color(1f, 1f, 1f, 0.08f);
                    GUI.DrawTexture(new Rect(area.x + pad * 0.5f, y, w - pad, rowH), Texture2D.whiteTexture);
                    GUI.color = Color.white;
                }

                // Cat color swatch, matching that player's coat in the arena
                float sw = rowH * 0.5f;
                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(new Rect(nameX - 2f, y + (rowH - sw) / 2f - 2f, sw + 4f, sw + 4f), Texture2D.whiteTexture);
                var swatch = Game.PlayerColors.SwatchFor(p.clientId);
                GUI.color = p.alive ? swatch : new Color(swatch.r, swatch.g, swatch.b, 0.45f);
                GUI.DrawTexture(new Rect(nameX, y + (rowH - sw) / 2f, sw, sw), Texture2D.whiteTexture);
                GUI.color = Color.white;

                string name = p.name.ToString() + (p.clientId == me ? "  (you)" : "");
                TextFit.Label(new Rect(nameX + sw + 14f * s, y, nameW - sw - 14f * s, rowH), name, style);
                GUI.Label(new Rect(killsX, y, killsW, rowH), p.kills.ToString(), style);
                GUI.Label(new Rect(pointsX, y, pointsW, rowH), p.score.ToString(), style);
                GUI.Label(new Rect(statusX, y, statusW, rowH), p.alive ? "IN" : "OUT", style);
            }
        }

        // With Steam running, the host opens a friends-only Steam lobby and invites friends.
        // Otherwise (or if Steam fails) it goes online through Relay and shows a join code. If
        // Unity services aren't set up either (not linked to Unity Cloud, no internet), it hosts by IP.
        private async void OnHostClicked()
        {
            if (busy || networkSetup == null || !EnsureName()) return;
            busy = true;
            SetStatus("Creating online game...");

            if (Network.SteamManager.IsReady)
            {
                try
                {
                    await networkSetup.HostSteamAsync();
                    if (!string.IsNullOrEmpty(networkSetup.SteamLobbyCode)) GUIUtility.systemCopyBuffer = networkSetup.SteamLobbyCode;
                    ShowPanel(lobbyPanel);
                    ShowSteamInvite();
                    SetStatus("");
                    busy = false;
                    return;
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"[Friendslop] Steam hosting failed, using a join code instead: {e.Message}\n{e}");
                }
            }

            try
            {
                string code = await networkSetup.HostOnlineAsync();
                GUIUtility.systemCopyBuffer = code;
                ShowPanel(lobbyPanel);
                SetJoinCode($"Join code: <b>{code}</b>\n<size=60%>(copied - send it to your friend)</size>", code);
                SetStatus("");
            }
            catch (System.Exception e)
            {
                string reason = DescribeOnlineError(e);
                Debug.LogWarning($"[Friendslop] Online hosting failed, hosting by IP instead: {reason}\n{e}");
                ApplyAddressAndPort();
                networkSetup.StartHost();
                ShowPanel(lobbyPanel);
                SetJoinCode($"Hosting by IP (port {networkSetup.defaultPort})\n<size=60%>Online codes unavailable: {reason}</size>");
            }
            busy = false;
        }

        // The address box takes either a join code (e.g. K7PX2Q) or an IP address
        private async void OnJoinClicked()
        {
            if (busy || networkSetup == null || !EnsureName()) return;
            string entry = addressInput != null ? addressInput.text.Trim() : "";

            // A Steam invite (SteamManager put the lobby here)
            if (entry.StartsWith(Network.SteamManager.JoinPrefix)
                && ulong.TryParse(entry.Substring(Network.SteamManager.JoinPrefix.Length), out ulong lobbyId))
            {
                if (addressInput != null) addressInput.text = "";
                busy = true;
                SetStatus("Joining your friend's Steam lobby...");
                try
                {
                    await networkSetup.JoinSteamAsync(lobbyId);
                    ShowClientLobby();
                    SetStatus("");
                }
                catch (System.Exception e)
                {
                    Debug.LogWarning($"[Friendslop] Steam join failed: {e.Message}\n{e}");
                    SetConnectionControlsVisible(true);
                    SetStatus($"Couldn't join the Steam lobby: {e.Message}");
                }
                busy = false;
                return;
            }

            if (Network.NetworkSetup.LooksLikeJoinCode(entry))
            {
                busy = true;
                SetStatus($"Joining {entry.ToUpperInvariant()}...");
                try
                {
                    // Steam lobby codes first (the host was on Steam), then Relay codes
                    bool steamJoined = false;
                    try { steamJoined = await networkSetup.TryJoinSteamByCodeAsync(entry); }
                    catch (System.Exception e) { Debug.LogWarning($"[Friendslop] Steam code lookup failed, trying Relay: {e.Message}"); }
                    if (!steamJoined) await networkSetup.JoinOnlineAsync(entry);
                    ShowClientLobby();
                    SetStatus("");
                }
                catch (System.Exception e)
                {
                    string reason = DescribeOnlineError(e);
                    Debug.LogWarning($"[Friendslop] Join by code failed: {reason}\n{e}");
                    SetConnectionControlsVisible(true); // retype the code here
                    SetJoinMode(true);
                    SetStatus($"Couldn't join {entry.ToUpperInvariant()}: {reason}");
                }
                busy = false;
                return;
            }

            ApplyAddressAndPort();
            networkSetup.StartClient();
            ShowClientLobby();
        }

        // Unity service errors wrap the useful message several layers deep
        private static string DescribeOnlineError(System.Exception e)
        {
            if (string.IsNullOrEmpty(Application.cloudProjectId))
                return "project not linked to Unity Cloud (Edit > Project Settings > Services)";

            var inner = e;
            while (inner is System.AggregateException agg && agg.InnerExceptions.Count > 0)
                inner = agg.InnerExceptions[0];
            while (inner.InnerException != null)
                inner = inner.InnerException;
            return inner.Message;
        }

        private void ApplyAddressAndPort()
        {
            if (addressInput != null && !string.IsNullOrEmpty(addressInput.text))
                networkSetup.SetAddress(addressInput.text.Trim());
            if (portInput != null && !string.IsNullOrEmpty(portInput.text))
                networkSetup.SetPort(portInput.text);
        }

        // The first screen's name / code boxes and buttons (the port box stays hidden)
        private void SetConnectionControlsVisible(bool visible)
        {
            if (nameInput != null) nameInput.gameObject.SetActive(visible);
            if (addressInput != null) addressInput.gameObject.SetActive(visible && joinMode);
            if (hostButton != null) hostButton.gameObject.SetActive(visible);
            if (joinButton != null) joinButton.gameObject.SetActive(visible);
        }

        // ----- First screen: HOST GAME / JOIN GAME, then the join code or IP -----

        private bool joinMode;

        // Off: name, HOST GAME, JOIN GAME. On: name, the code / IP box, JOIN LOBBY, BACK
        // (the Host button becomes Back, so the scene needs no extra button)
        private void SetJoinMode(bool on)
        {
            joinMode = on;
            if (addressInput != null)
            {
                addressInput.gameObject.SetActive(on);
                if (on) addressInput.ActivateInputField();
            }
            SetLabel(hostButton, on ? "Back" : "Host Game");
            SetLabel(joinButton, on ? "Join Lobby" : "Join Game");

            // Stacked under the name box with no gaps: Host, Join / or code box, Join Lobby, Back
            Place(addressInput, 96f);
            Place(hostButton, on ? -30f : 90f);
            Place(joinButton, on ? 32f : 28f);
        }

        private static void Place(Component c, float y)
        {
            if (c == null) return;
            var rt = (RectTransform)c.transform;
            rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, y);
        }

        private static void SetLabel(Button button, string text)
        {
            var label = button != null ? button.GetComponentInChildren<TMP_Text>(true) : null;
            if (label != null) label.text = text;
        }

        private void OnHostButton()
        {
            if (busy) return;
            if (joinMode) { SetJoinMode(false); SetStatus(""); } // Back
            else OnHostClicked();
        }

        private void OnJoinButton()
        {
            if (busy) return;
            if (!joinMode)
            {
                if (EnsureName()) SetJoinMode(true); // name first, then the code
                return;
            }
            if (addressInput == null || string.IsNullOrWhiteSpace(addressInput.text))
            {
                SetStatus("Enter a join code or an IP address");
                if (addressInput != null) addressInput.ActivateInputField();
                return;
            }
            OnJoinClicked();
        }

        private void ShowClientLobby()
        {
            ShowPanel(lobbyPanel);
            if (networkSetup.InSteamLobby)
                ShowSteamInvite();
            else if (networkSetup.Session != null)
                SetJoinCode($"In game {networkSetup.Session.Code}\n<size=60%>Waiting for the host to start</size>", networkSetup.Session.Code);
            else
                SetJoinCode("Waiting for the host to start");
            if (startGameButton != null)
                startGameButton.gameObject.SetActive(false);
        }

        // ----- Runtime-created labels, so scenes built before online play still work -----

        private bool busy;
        private TextMeshProUGUI statusText;
        private TextMeshProUGUI joinCodeText;

        private void SetStatus(string message)
        {
            if (statusText == null && connectionPanel != null)
                statusText = CreateLabel(connectionPanel.transform, "StatusText", new Vector2(0f, -180f), 26);
            if (statusText != null) statusText.text = message;
        }

        // ----- Join code box (tan backing + copy button) -----

        private static readonly Vector2 JoinCodePosition = new Vector2(0f, 445f); // top of the screen, above the player cards
        private static readonly Color CodeBoxTan = new Color(0.82f, 0.71f, 0.55f, 0.95f);
        private static readonly Color CodeTextBrown = new Color(0.22f, 0.14f, 0.07f);

        private Image joinCodeBox;
        private Button copyCodeButton;
        private TextMeshProUGUI copyCodeLabel;
        private string copyableCode;
        private bool inviteButton;
        private float copyLabelResetAt;

        // In a Steam lobby the box's button opens the invite list instead of copying a code
        // (the host's code is already on the clipboard)
        private void ShowSteamInvite()
        {
            string code = networkSetup != null ? networkSetup.SteamLobbyCode : null;
            string message = string.IsNullOrEmpty(code)
                ? "Steam lobby\n<size=60%>Invite friends, or they can Join Game from your Steam profile</size>"
                : $"Join code: <b>{code}</b>\n<size=60%>Invite friends, or send them the code</size>";
            SetJoinCode(message, invite: true);
        }

        // copyCode is what the Copy button puts on the clipboard; invite makes it an INVITE
        // button; neither hides the box and button
        private void SetJoinCode(string message, string copyCode = null, bool invite = false)
        {
            if (lobbyPanel == null) return;
            if (joinCodeText == null)
            {
                CreateJoinCodeBox();
                joinCodeText = CreateLabel(lobbyPanel.transform, "JoinCodeText", JoinCodePosition, 40);
                CreateCopyButton();
            }

            joinCodeText.text = message;
            copyableCode = string.IsNullOrEmpty(copyCode) ? null : copyCode;
            inviteButton = invite;
            bool showBox = copyableCode != null || invite;
            joinCodeText.color = showBox ? CodeTextBrown : Color.white;
            joinCodeBox.gameObject.SetActive(showBox);
            copyCodeButton.gameObject.SetActive(showBox);

            // Top-left corner, above the player cards: the tan box hugs the text, COPY sits right of it
            Vector2 textSize = joinCodeText.GetPreferredValues(message);
            var boxSize = new Vector2(textSize.x + 48f, textSize.y + 24f);
            var center = new Vector2(JoinCodeMargin + boxSize.x / 2f, -JoinCodeMargin - boxSize.y / 2f);
            PinTopLeft((RectTransform)joinCodeText.transform, center);
            var boxRect = (RectTransform)joinCodeBox.transform;
            boxRect.sizeDelta = boxSize;
            PinTopLeft(boxRect, center);
            if (!showBox) return;

            var buttonRect = (RectTransform)copyCodeButton.transform;
            PinTopLeft(buttonRect, center + new Vector2(boxSize.x / 2f + 16f + buttonRect.sizeDelta.x / 2f, 0f));
            copyCodeLabel.text = invite ? "INVITE" : "COPY";
        }

        private const float JoinCodeMargin = 24f;

        private static void PinTopLeft(RectTransform rect, Vector2 center)
        {
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.anchoredPosition = center;
        }

        private void CreateJoinCodeBox()
        {
            var go = new GameObject("JoinCodeBox", typeof(RectTransform));
            go.transform.SetParent(lobbyPanel.transform, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = JoinCodePosition;
            joinCodeBox = go.AddComponent<Image>();
            joinCodeBox.color = CodeBoxTan;
            joinCodeBox.raycastTarget = false;
        }

        private void CreateCopyButton()
        {
            var go = new GameObject("CopyCodeButton", typeof(RectTransform));
            go.transform.SetParent(lobbyPanel.transform, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = new Vector2(130f, 52f);
            var image = go.AddComponent<Image>();
            image.color = CodeBoxTan;
            copyCodeButton = go.AddComponent<Button>();
            copyCodeButton.targetGraphic = image;
            copyCodeButton.onClick.AddListener(OnCopyCodeClicked);

            copyCodeLabel = CreateLabel(go.transform, "Label", Vector2.zero, 26);
            ((RectTransform)copyCodeLabel.transform).sizeDelta = rect.sizeDelta;
            copyCodeLabel.color = CodeTextBrown;
            copyCodeLabel.fontStyle = FontStyles.Bold;
        }

        private void OnCopyCodeClicked()
        {
            if (inviteButton) { networkSetup?.OpenSteamInvite(); return; }
            if (copyableCode == null) return;
            GUIUtility.systemCopyBuffer = copyableCode;
            copyCodeLabel.text = "COPIED!";
            copyLabelResetAt = Time.time + 1.5f;
        }

        private static TextMeshProUGUI CreateLabel(Transform parent, string name, Vector2 position, float size)
        {
            var go = new GameObject(name, typeof(RectTransform));
            go.transform.SetParent(parent, false);
            var rect = (RectTransform)go.transform;
            rect.anchorMin = rect.anchorMax = new Vector2(0.5f, 0.5f);
            rect.anchoredPosition = position;
            rect.sizeDelta = new Vector2(1100f, 140f);

            var text = go.AddComponent<TextMeshProUGUI>();
            text.fontSize = size;
            text.alignment = TextAlignmentOptions.Center;
            text.color = Color.white;
            text.raycastTarget = false;
            return text;
        }

        private void OnStartGameClicked()
        {
            gameManager?.RequestStartGameServerRpc();
        }

        private void OnGameStateChanged(Game.GameState state)
        {
            switch (state)
            {
                case Game.GameState.Lobby: // host's Remake
                    ShowPanel(lobbyPanel);
                    if (countdownText != null) countdownText.gameObject.SetActive(false);
                    if (startGameButton != null)
                        startGameButton.gameObject.SetActive(NetworkManager.Singleton != null && NetworkManager.Singleton.IsServer);
                    break;

                case Game.GameState.Starting:
                    ShowPanel(hudPanel);
                    if (countdownText != null) countdownText.gameObject.SetActive(true);
                    if (eliminatedText != null) eliminatedText.gameObject.SetActive(false);
                    break;

                case Game.GameState.Playing:
                    if (countdownText != null) countdownText.gameObject.SetActive(false);
                    if (roundText != null)
                        roundText.text = Game.ArenaManager.Instance != null
                            ? $"Round {gameManager.RoundNumber}  -  {Game.ArenaLayouts.Info(Game.ArenaManager.Instance.CurrentMap).name}"
                            : $"Round {gameManager.RoundNumber}";
                    break;

                case Game.GameState.GameOver:
                    ShowPanel(null); // PodiumScreen takes the whole screen, then it is back to the lobby
                    break;

                case Game.GameState.RoundOver:
                    break;
            }
        }

        private int lastCountdownNumber = -1;

        private void OnCountdown(float time)
        {
            int number = time <= 0f ? 0 : Mathf.CeilToInt(time);
            if (number != lastCountdownNumber)
            {
                // Beep on 3, 2, 1, higher tone on GO
                if (number > 0) Audio.SoundFx.Play2D(Audio.Sound.CountdownBeep, 0.6f);
                else if (lastCountdownNumber > 0) Audio.SoundFx.Play2D(Audio.Sound.CountdownGo, 0.7f);
                lastCountdownNumber = number;
            }

            if (countdownText != null)
            {
                if (time <= 0f)
                    countdownText.text = "DIG!";
                else
                    countdownText.text = number.ToString();
            }
        }

        private void OnPlayerElim(ulong clientId)
        {
            if (clientId == NetworkManager.Singleton.LocalClientId)
            {
                if (eliminatedText != null)
                {
                    eliminatedText.gameObject.SetActive(true);
                    eliminatedText.text = "YOU FELL!";
                }
            }
        }

        private void OnScoreUpdate(ulong clientId, int score)
        {
            if (NetworkManager.Singleton != null && clientId == NetworkManager.Singleton.LocalClientId)
                Audio.SoundFx.Play2D(Audio.Sound.RoundWin, 0.8f);

            if (scoreText != null)
            {
                scoreText.text = $"Score: {score}";
            }
        }

        private void ShowPanel(GameObject panel)
        {
            if (connectionPanel != null) connectionPanel.SetActive(panel == connectionPanel);
            if (lobbyPanel != null) lobbyPanel.SetActive(panel == lobbyPanel);
            if (hudPanel != null) hudPanel.SetActive(panel == hudPanel);
            if (gameOverPanel != null) gameOverPanel.SetActive(panel == gameOverPanel);
        }
    }
}
