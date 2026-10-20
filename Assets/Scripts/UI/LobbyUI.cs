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

        private void OnHostClicked()
        {
            if (addressInput != null && !string.IsNullOrEmpty(addressInput.text))
                networkSetup?.SetAddress(addressInput.text);
            if (portInput != null && !string.IsNullOrEmpty(portInput.text))
                networkSetup?.SetPort(portInput.text);

            networkSetup?.StartHost();
            ShowPanel(lobbyPanel);
        }

        private void OnJoinClicked()
        {
            if (addressInput != null && !string.IsNullOrEmpty(addressInput.text))
                networkSetup?.SetAddress(addressInput.text);
            if (portInput != null && !string.IsNullOrEmpty(portInput.text))
                networkSetup?.SetPort(portInput.text);

            networkSetup?.StartClient();
            ShowPanel(lobbyPanel);

            if (startGameButton != null)
                startGameButton.gameObject.SetActive(false);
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
