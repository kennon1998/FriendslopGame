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

        [Header("References")]
        public Network.NetworkSetup networkSetup;

        private Game.GameManager gameManager;

        private void Start()
        {
            if (hostButton != null)
                hostButton.onClick.AddListener(OnHostClicked);
            if (joinButton != null)
                joinButton.onClick.AddListener(OnJoinClicked);
            if (startGameButton != null)
                startGameButton.onClick.AddListener(OnStartGameClicked);
            if (playAgainButton != null)
                playAgainButton.onClick.AddListener(OnStartGameClicked);

            ShowPanel(connectionPanel);

            if (addressInput != null && addressInput.placeholder is TMP_Text placeholder)
                placeholder.text = "Join code or IP address";
        }

        private void Update()
        {
            if (gameManager == null)
            {
                gameManager = FindFirstObjectByType<Game.GameManager>();
                if (gameManager != null)
                {
                    gameManager.OnGameStateChanged += OnGameStateChanged;
                    gameManager.OnPlayerEliminated += OnPlayerElim;
                    gameManager.OnScoreChanged += OnScoreUpdate;
                    gameManager.OnCountdownTick += OnCountdown;
                }
            }

            // countdownTimer is a NetworkVariable, so this works on clients too
            // (OnCountdownTick only fires on the server)
            if (gameManager != null && gameManager.IsSpawned && gameManager.CurrentState == Game.GameState.Starting)
                OnCountdown(gameManager.Countdown);

            if (lobbyPanel != null && lobbyPanel.activeSelf && NetworkManager.Singleton.IsServer)
            {
                if (playerCountText != null)
                {
                    int count = NetworkManager.Singleton.ConnectedClientsIds.Count;
                    playerCountText.text = $"Players: {count}";
                }
            }
        }

        // Host goes online through Relay and shows a join code. If Unity services aren't set up
        // (project not linked to Unity Cloud, no internet), it falls back to hosting by IP.
        private async void OnHostClicked()
        {
            if (busy || networkSetup == null) return;
            busy = true;
            SetStatus("Creating online game...");

            try
            {
                string code = await networkSetup.HostOnlineAsync();
                GUIUtility.systemCopyBuffer = code;
                ShowPanel(lobbyPanel);
                SetJoinCode($"Join code: <b>{code}</b>\n<size=60%>(copied - send it to your friend)</size>");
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
            if (busy || networkSetup == null) return;
            string entry = addressInput != null ? addressInput.text.Trim() : "";

            if (Network.NetworkSetup.LooksLikeJoinCode(entry))
            {
                busy = true;
                SetStatus($"Joining {entry.ToUpperInvariant()}...");
                try
                {
                    await networkSetup.JoinOnlineAsync(entry);
                    ShowClientLobby();
                    SetStatus("");
                }
                catch (System.Exception e)
                {
                    string reason = DescribeOnlineError(e);
                    Debug.LogWarning($"[Friendslop] Join by code failed: {reason}\n{e}");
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

        private void ShowClientLobby()
        {
            ShowPanel(lobbyPanel);
            SetJoinCode(networkSetup.Session != null ? $"In game {networkSetup.Session.Code}\n<size=60%>Waiting for the host to start</size>" : "Waiting for the host to start");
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

        private void SetJoinCode(string message)
        {
            if (joinCodeText == null && lobbyPanel != null)
                joinCodeText = CreateLabel(lobbyPanel.transform, "JoinCodeText", new Vector2(0f, -150f), 40);
            if (joinCodeText != null) joinCodeText.text = message;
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
                case Game.GameState.Starting:
                    ShowPanel(hudPanel);
                    if (countdownText != null) countdownText.gameObject.SetActive(true);
                    if (eliminatedText != null) eliminatedText.gameObject.SetActive(false);
                    break;

                case Game.GameState.Playing:
                    if (countdownText != null) countdownText.gameObject.SetActive(false);
                    if (roundText != null)
                        roundText.text = $"Round {gameManager.RoundNumber}";
                    break;

                case Game.GameState.GameOver:
                    ShowPanel(gameOverPanel);
                    break;

                case Game.GameState.RoundOver:
                    break;
            }
        }

        private void OnCountdown(float time)
        {
            if (countdownText != null)
            {
                if (time <= 0f)
                    countdownText.text = "DIG!";
                else
                    countdownText.text = Mathf.CeilToInt(time).ToString();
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
