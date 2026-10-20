using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;

namespace Friendslop.Game
{
    public enum GameState
    {
        Lobby,
        Starting,
        Playing,
        RoundOver,
        GameOver
    }

    public class GameManager : NetworkBehaviour
    {
        [Header("Round Settings")]
        public int roundsToWin = 3;
        public float countdownDuration = 3f;
        public float roundOverDelay = 2f;

        [Header("References")]
        public ArenaManager arenaManager;
        public Network.NetworkSetup networkSetup;

        private NetworkVariable<GameState> gameState = new(GameState.Lobby);
        private NetworkVariable<float> countdownTimer = new();
        private NetworkVariable<int> roundNumber = new(0);

        private Dictionary<ulong, int> playerScores = new();
        private HashSet<ulong> alivePlayers = new();
        private ulong lastWinnerClientId;
        private int roundStartPlayerCount;

        public System.Action<GameState> OnGameStateChanged;
        public System.Action<ulong, int> OnScoreChanged;
        public System.Action<ulong> OnPlayerEliminated;
        public System.Action<float> OnCountdownTick;

        public GameState CurrentState => gameState.Value;
        public int RoundNumber => roundNumber.Value;
        public float Countdown => countdownTimer.Value;

        public override void OnNetworkSpawn()
        {
            gameState.OnValueChanged += (prev, curr) => OnGameStateChanged?.Invoke(curr);

            if (IsServer)
            {
                NetworkManager.Singleton.OnClientConnectedCallback += OnPlayerJoined;
                NetworkManager.Singleton.OnClientDisconnectCallback += OnPlayerLeft;
            }
        }

        private void Update()
        {
            // Skip during shutdown: players "leave" as the host stops, which would otherwise fire RPCs
            if (!IsServer || !IsSpawned || NetworkManager.ShutdownInProgress) return;

            switch (gameState.Value)
            {
                case GameState.Starting:
                    UpdateCountdown();
                    break;
                case GameState.Playing:
                    CheckRoundEnd();
                    break;
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void RequestStartGameServerRpc(ServerRpcParams rpcParams = default)
        {
            if (gameState.Value != GameState.Lobby && gameState.Value != GameState.GameOver)
                return;

            StartNewGame();
        }

        private void StartNewGame()
        {
            playerScores.Clear();
            foreach (var clientId in NetworkManager.Singleton.ConnectedClientsIds)
            {
                playerScores[clientId] = 0;
            }
            roundNumber.Value = 0;

            StartRound();
        }

        private void StartRound()
        {
            roundNumber.Value++;
            countdownTimer.Value = countdownDuration;
            gameState.Value = GameState.Starting;

            arenaManager?.SetLevel(roundNumber.Value - 1); // block texture rotates each round
            arenaManager?.ResetArena();
            networkSetup?.RespawnAllPlayers();

            alivePlayers.Clear();
            foreach (var clientId in NetworkManager.Singleton.ConnectedClientsIds)
            {
                alivePlayers.Add(clientId);
            }
            roundStartPlayerCount = alivePlayers.Count;

            Debug.Log($"[Friendslop] Round {roundNumber.Value} starting!");
        }

        private void UpdateCountdown()
        {
            countdownTimer.Value -= Time.deltaTime;
            OnCountdownTick?.Invoke(countdownTimer.Value);

            if (countdownTimer.Value <= 0f)
            {
                gameState.Value = GameState.Playing;
                NotifyRoundStartClientRpc();
                Debug.Log("[Friendslop] GO!");
            }
        }

        [ClientRpc]
        private void NotifyRoundStartClientRpc()
        {
            Debug.Log("[Friendslop] Round started!");
        }

        public void PlayerEliminated(ulong clientId)
        {
            if (!IsServer || gameState.Value != GameState.Playing) return;

            alivePlayers.Remove(clientId);
            NotifyEliminationClientRpc(clientId);

            Debug.Log($"[Friendslop] Player {clientId} eliminated! {alivePlayers.Count} remaining.");
        }

        [ClientRpc]
        private void NotifyEliminationClientRpc(ulong clientId)
        {
            OnPlayerEliminated?.Invoke(clientId);
        }

        private void CheckRoundEnd()
        {
            // Solo (testing): the round runs until you fall. Otherwise last shovel standing.
            int endThreshold = roundStartPlayerCount > 1 ? 1 : 0;
            if (alivePlayers.Count <= endThreshold)
            {
                if (alivePlayers.Count == 1)
                {
                    var enumerator = alivePlayers.GetEnumerator();
                    enumerator.MoveNext();
                    lastWinnerClientId = enumerator.Current;

                    if (!playerScores.ContainsKey(lastWinnerClientId))
                        playerScores[lastWinnerClientId] = 0;

                    playerScores[lastWinnerClientId]++;

                    NotifyRoundWinnerClientRpc(lastWinnerClientId, playerScores[lastWinnerClientId]);

                    Debug.Log($"[Friendslop] Player {lastWinnerClientId} wins round {roundNumber.Value}! Score: {playerScores[lastWinnerClientId]}");
                }
                else
                {
                    NotifyRoundDrawClientRpc();
                    Debug.Log("[Friendslop] Round draw, everyone fell!");
                }

                foreach (var kvp in playerScores)
                {
                    if (kvp.Value >= roundsToWin)
                    {
                        gameState.Value = GameState.GameOver;
                        NotifyGameWinnerClientRpc(kvp.Key, kvp.Value);
                        Debug.Log($"[Friendslop] Player {kvp.Key} WINS THE GAME!");
                        return;
                    }
                }

                gameState.Value = GameState.RoundOver;
                Invoke(nameof(StartRound), roundOverDelay);
            }
        }

        [ClientRpc]
        private void NotifyRoundWinnerClientRpc(ulong winnerId, int score)
        {
            OnScoreChanged?.Invoke(winnerId, score);
            Debug.Log($"[Friendslop] Round winner: Player {winnerId} (Score: {score})");
        }

        [ClientRpc]
        private void NotifyRoundDrawClientRpc()
        {
            Debug.Log("[Friendslop] Draw round!");
        }

        [ClientRpc]
        private void NotifyGameWinnerClientRpc(ulong winnerId, int score)
        {
            Debug.Log($"[Friendslop] GAME OVER! Player {winnerId} wins with {score} rounds!");
        }

        private void OnPlayerJoined(ulong clientId)
        {
            if (!playerScores.ContainsKey(clientId))
                playerScores[clientId] = 0;
        }

        private void OnPlayerLeft(ulong clientId)
        {
            alivePlayers.Remove(clientId);
            playerScores.Remove(clientId);
        }

        public int GetScore(ulong clientId)
        {
            return playerScores.TryGetValue(clientId, out int score) ? score : 0;
        }

        public bool IsPlayerAlive(ulong clientId)
        {
            return alivePlayers.Contains(clientId);
        }
    }
}
