using UnityEngine;
using Unity.Collections;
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

    // One scoreboard row, synced to everyone
    public struct PlayerEntry : INetworkSerializable, System.IEquatable<PlayerEntry>
    {
        public ulong clientId;
        public FixedString64Bytes name;
        public int score;
        public bool alive;

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref clientId);
            serializer.SerializeValue(ref name);
            serializer.SerializeValue(ref score);
            serializer.SerializeValue(ref alive);
        }

        public bool Equals(PlayerEntry other) =>
            clientId == other.clientId && name.Equals(other.name) && score == other.score && alive == other.alive;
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
        private NetworkList<PlayerEntry> players;

        private HashSet<ulong> alivePlayers = new();
        private int roundStartPlayerCount;

        public System.Action<GameState> OnGameStateChanged;
        public System.Action<ulong, int> OnScoreChanged;
        public System.Action<ulong> OnPlayerEliminated;
        public System.Action<float> OnCountdownTick;
        public System.Action<string> OnRoundResult;   // "Kenno wins the round!" etc.
        public System.Action<string> OnGameWinner;    // winner's name

        public GameState CurrentState => gameState.Value;
        public int RoundNumber => roundNumber.Value;
        public float Countdown => countdownTimer.Value;
        // Digging only counts while a round is live (not during the 3-2-1 or between rounds)
        public bool DiggingAllowed => gameState.Value == GameState.Playing;
        public NetworkList<PlayerEntry> Players => players;

        private void Awake()
        {
            players = new NetworkList<PlayerEntry>();
        }

        public override void OnNetworkSpawn()
        {
            gameState.OnValueChanged += (prev, curr) => OnGameStateChanged?.Invoke(curr);

            if (IsServer)
            {
                NetworkManager.Singleton.OnClientConnectedCallback += OnPlayerJoined;
                NetworkManager.Singleton.OnClientDisconnectCallback += OnPlayerLeft;

                // The host may have connected before this object spawned
                foreach (var id in NetworkManager.Singleton.ConnectedClientsIds)
                    OnPlayerJoined(id);
            }
        }

        public override void OnNetworkDespawn()
        {
            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientConnectedCallback -= OnPlayerJoined;
                NetworkManager.Singleton.OnClientDisconnectCallback -= OnPlayerLeft;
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

        // ===================== Players and scores =====================

        private int IndexOf(ulong clientId)
        {
            for (int i = 0; i < players.Count; i++)
                if (players[i].clientId == clientId) return i;
            return -1;
        }

        public bool TryGetPlayer(ulong clientId, out PlayerEntry entry)
        {
            int i = IndexOf(clientId);
            entry = i >= 0 ? players[i] : default;
            return i >= 0;
        }

        public string NameOf(ulong clientId) =>
            TryGetPlayer(clientId, out var e) && e.name.Length > 0 ? e.name.ToString() : $"Player {clientId}";

        private void UpdateEntry(ulong clientId, System.Func<PlayerEntry, PlayerEntry> change)
        {
            int i = IndexOf(clientId);
            if (i >= 0) players[i] = change(players[i]);
        }

        // Server: called by each player's ShovelController once it spawns
        public void SetPlayerName(ulong clientId, string requested)
        {
            if (!IsServer) return;
            OnPlayerJoined(clientId); // the name can arrive before the connect callback ran here
            string clean = PlayerProfile.Sanitize(requested);
            if (string.IsNullOrEmpty(clean)) clean = $"Cat{clientId}";
            UpdateEntry(clientId, e => { e.name = new FixedString64Bytes(clean); return e; });
            Debug.Log($"[Friendslop] Client {clientId} is \"{clean}\"");
        }

        private void OnPlayerJoined(ulong clientId)
        {
            if (IndexOf(clientId) >= 0) return;
            players.Add(new PlayerEntry
            {
                clientId = clientId,
                name = new FixedString64Bytes($"Player {clientId}"),
                score = 0,
                // Joining mid-round means waiting for the next one
                alive = gameState.Value == GameState.Lobby || gameState.Value == GameState.GameOver,
            });
        }

        private void OnPlayerLeft(ulong clientId)
        {
            alivePlayers.Remove(clientId);
            int i = IndexOf(clientId);
            if (i >= 0) players.RemoveAt(i);
        }

        public int GetScore(ulong clientId) => TryGetPlayer(clientId, out var e) ? e.score : 0;

        public bool IsPlayerAlive(ulong clientId) => TryGetPlayer(clientId, out var e) && e.alive;

        // ===================== Round flow =====================

        [ServerRpc(RequireOwnership = false)]
        public void RequestStartGameServerRpc(ServerRpcParams rpcParams = default)
        {
            if (gameState.Value != GameState.Lobby && gameState.Value != GameState.GameOver)
                return;

            StartNewGame();
        }

        private void StartNewGame()
        {
            for (int i = 0; i < players.Count; i++)
            {
                var e = players[i];
                e.score = 0;
                players[i] = e;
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
                UpdateEntry(clientId, e => { e.alive = true; return e; });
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
            if (!alivePlayers.Remove(clientId)) return;

            UpdateEntry(clientId, e => { e.alive = false; return e; });
            NotifyEliminationClientRpc(clientId);

            Debug.Log($"[Friendslop] {NameOf(clientId)} eliminated! {alivePlayers.Count} remaining.");
        }

        [ClientRpc]
        private void NotifyEliminationClientRpc(ulong clientId)
        {
            OnPlayerEliminated?.Invoke(clientId);
        }

        private void CheckRoundEnd()
        {
            // Solo (testing): the round runs until you fall, and nobody scores.
            // Otherwise last cat standing gets a point.
            int endThreshold = roundStartPlayerCount > 1 ? 1 : 0;
            if (alivePlayers.Count > endThreshold) return;

            if (alivePlayers.Count == 1 && roundStartPlayerCount > 1)
            {
                var enumerator = alivePlayers.GetEnumerator();
                enumerator.MoveNext();
                ulong winner = enumerator.Current;

                UpdateEntry(winner, e => { e.score++; return e; });
                int score = GetScore(winner);
                NotifyRoundResultClientRpc(winner, score, $"{NameOf(winner)} wins the round!");
                Debug.Log($"[Friendslop] {NameOf(winner)} wins round {roundNumber.Value}! Score: {score}");

                if (score >= roundsToWin)
                {
                    gameState.Value = GameState.GameOver;
                    NotifyGameWinnerClientRpc(winner, NameOf(winner));
                    Debug.Log($"[Friendslop] {NameOf(winner)} WINS THE GAME!");
                    return;
                }
            }
            else
            {
                NotifyRoundResultClientRpc(ulong.MaxValue, 0, "Everyone fell!");
                Debug.Log("[Friendslop] Round draw, everyone fell!");
            }

            gameState.Value = GameState.RoundOver;
            Invoke(nameof(StartRound), roundOverDelay);
        }

        [ClientRpc]
        private void NotifyRoundResultClientRpc(ulong winnerId, int score, string message)
        {
            if (winnerId != ulong.MaxValue) OnScoreChanged?.Invoke(winnerId, score);
            OnRoundResult?.Invoke(message);
        }

        [ClientRpc]
        private void NotifyGameWinnerClientRpc(ulong winnerId, string winnerName)
        {
            OnGameWinner?.Invoke(winnerName);
            Debug.Log($"[Friendslop] GAME OVER! {winnerName} wins!");
        }
    }
}
