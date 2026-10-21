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
        GameOver,
        Shop,      // between rounds: everyone spends coins (UpgradeSystem)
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
        [Tooltip("A match is always this many rounds; most round wins takes it (replaced first-to-3)")]
        public int roundsPerMatch = 10;
        public float countdownDuration = 3f;
        public float roundOverDelay = 2f;

        [Header("Shop (between rounds)")]
        [Tooltip("The shop closes by itself after this long")] // (renamed from shopSeconds=15 when it went to 20)
        public float shopDurationSeconds = 20f;
        [Tooltip("Once everyone has confirmed, the next round starts this much later")]
        public float shopReadyDelay = 3f;

        [Header("Pause")]
        [Tooltip("A shared pause ends by itself after this long, so nobody can freeze everyone forever")]
        public float maxPauseSeconds = 20f;
        [Tooltip("After a pause ends, the players who paused can't pause the game again for this long")]
        public float pauseCooldownSeconds = 30f;

        [Header("References")]
        public ArenaManager arenaManager;
        public Network.NetworkSetup networkSetup;

        private NetworkVariable<GameState> gameState = new(GameState.Lobby);
        private NetworkVariable<float> countdownTimer = new();
        private NetworkVariable<int> roundNumber = new(0);
        private NetworkList<PlayerEntry> players;

        // Shared pause: true while anyone has the pause menu open; every peer freezes time
        private NetworkVariable<bool> paused = new(false);
        private NetworkVariable<FixedString64Bytes> pausedBy = new(default);
        private NetworkVariable<double> pauseEndsAt = new(0); // server time; network time keeps ticking while paused
        private readonly HashSet<ulong> pausers = new();
        private readonly HashSet<ulong> pauseParticipants = new(); // everyone who held this pause, for the cooldown
        private readonly Dictionary<ulong, double> pauseBlockedUntil = new();
        private float pauseStartedAt;

        public bool IsPaused => IsSpawned && paused.Value;
        public string PausedBy => pausedBy.Value.ToString();
        public float PauseSecondsLeft => IsPaused ? Mathf.Max(0f, (float)(pauseEndsAt.Value - NetworkManager.ServerTime.Time)) : 0f;

        private HashSet<ulong> alivePlayers = new();
        private int roundStartPlayerCount;

        private NetworkVariable<double> shopEndsAt = new(0); // server time
        public float ShopSecondsLeft => IsSpawned && gameState.Value == GameState.Shop
            ? Mathf.Max(0f, (float)(shopEndsAt.Value - NetworkManager.ServerTime.Time)) : 0f;
        private UpgradeSystem Upgrades => UpgradeSystem.Instance;

        public System.Action<GameState> OnGameStateChanged;
        public System.Action<ulong, int> OnScoreChanged;
        public System.Action<ulong> OnPlayerEliminated;
        public System.Action<float> OnCountdownTick;
        public System.Action<string> OnRoundResult;   // "Kenno wins the round!" etc.
        public System.Action<string> OnGameWinner;    // "Kenno WINS!" / "A & B TIE!"

        public GameState CurrentState => gameState.Value;
        public int RoundNumber => roundNumber.Value;
        public float Countdown => countdownTimer.Value;
        // Digging only counts while a round is live (not during the 3-2-1 or between rounds)
        public bool DiggingAllowed => gameState.Value == GameState.Playing && !paused.Value;
        public NetworkList<PlayerEntry> Players => players;

        public static GameManager Instance { get; private set; }

        private void Awake()
        {
            Instance = this;
            players = new NetworkList<PlayerEntry>();
        }

        public override void OnDestroy()
        {
            if (Instance == this) Instance = null;
            base.OnDestroy();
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
            if (appliedPause) { Time.timeScale = 1f; appliedPause = false; }
            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientConnectedCallback -= OnPlayerJoined;
                NetworkManager.Singleton.OnClientDisconnectCallback -= OnPlayerLeft;
            }
        }

        private bool appliedPause;

        private void Update()
        {
            // Every peer: freeze time while the game is paused (network messages still flow)
            bool wantPause = IsSpawned && paused.Value;
            if (wantPause != appliedPause)
            {
                appliedPause = wantPause;
                Time.timeScale = wantPause ? 0f : 1f;
            }

            // Skip during shutdown: players "leave" as the host stops, which would otherwise fire RPCs
            if (!IsServer || !IsSpawned || NetworkManager.ShutdownInProgress) return;

            // Pause time limit: resume for everyone even if menus are still open
            if (paused.Value && NetworkManager.ServerTime.Time >= pauseEndsAt.Value)
            {
                Debug.Log($"[Friendslop] Pause hit the {maxPauseSeconds:0}s limit; resuming");
                pausers.Clear();
                UpdatePauseState();
            }

            switch (gameState.Value)
            {
                case GameState.Starting:
                    UpdateCountdown();
                    break;
                case GameState.Playing:
                    CheckRoundEnd();
                    break;
                case GameState.Shop:
                    UpdateShop();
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
            if (!NameFilter.IsAllowed(clean))
            {
                Debug.LogWarning($"[Friendslop] Client {clientId} sent a blocked name; using a default");
                clean = "";
            }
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

        // ===================== Shared pause =====================

        // Each client reports whether its pause menu is open
        [ServerRpc(RequireOwnership = false)]
        public void SetPauseServerRpc(bool menuOpen, ServerRpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (menuOpen)
            {
                // Still on cooldown from their last pause: their menu opens, but the game keeps running
                if (pauseBlockedUntil.TryGetValue(sender, out double until) && NetworkManager.ServerTime.Time < until)
                    return;
                pausers.Add(sender);
                pauseParticipants.Add(sender);
            }
            else pausers.Remove(sender);
            UpdatePauseState();
        }

        private void UpdatePauseState()
        {
            bool now = pausers.Count > 0;

            var names = new System.Text.StringBuilder();
            foreach (var id in pausers)
            {
                if (names.Length > 0) names.Append(", ");
                names.Append(NameOf(id));
            }
            string who = names.ToString();
            if (who.Length > 60) who = who.Substring(0, 60);
            pausedBy.Value = new FixedString64Bytes(who);

            if (now == paused.Value) return;
            paused.Value = now;

            float serverNow = NetworkManager.ServerTime.TimeAsFloat;
            if (now)
            {
                pauseStartedAt = serverNow;
                // Others joining in later don't extend it
                pauseEndsAt.Value = NetworkManager.ServerTime.Time + maxPauseSeconds;
            }
            else
            {
                // Orb lifetimes run on network time, which kept ticking; give them the time back
                arenaManager?.ShiftOrbExpiry(serverNow - pauseStartedAt);
                // Same for the shop timer
                if (gameState.Value == GameState.Shop) shopEndsAt.Value += serverNow - pauseStartedAt;

                double blockedUntil = NetworkManager.ServerTime.Time + pauseCooldownSeconds;
                foreach (var id in pauseParticipants) pauseBlockedUntil[id] = blockedUntil;
                pauseParticipants.Clear();
            }
            Debug.Log(now ? $"[Friendslop] Game paused by {who}" : "[Friendslop] Game resumed");
        }

        private void OnPlayerLeft(ulong clientId)
        {
            if (pausers.Remove(clientId)) UpdatePauseState(); // a pauser leaving can't freeze everyone
            pauseParticipants.Remove(clientId);
            pauseBlockedUntil.Remove(clientId);
            alivePlayers.Remove(clientId);
            Upgrades?.RemovePlayer(clientId);
            int i = IndexOf(clientId);
            if (i >= 0) players.RemoveAt(i);
        }

        public int GetScore(ulong clientId) => TryGetPlayer(clientId, out var e) ? e.score : 0;

        public bool IsPlayerAlive(ulong clientId) => TryGetPlayer(clientId, out var e) && e.alive;

        // ===================== Round flow =====================

        [ServerRpc(RequireOwnership = false)]
        public void RequestStartGameServerRpc(ServerRpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return; // host only
            if (gameState.Value != GameState.Lobby && gameState.Value != GameState.GameOver)
                return;

            StartNewGame();
        }

        // Host's "Remake": everyone back to the lobby, scores/rounds/upgrades wiped, same join code
        [ServerRpc(RequireOwnership = false)]
        public void RequestRemakeServerRpc(ServerRpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return; // host only
            if (gameState.Value == GameState.Lobby) return;

            CancelInvoke(nameof(StartRound)); // a round-over delay may be pending
            CancelInvoke(nameof(OpenShop));
            roundNumber.Value = 0;
            alivePlayers.Clear();
            for (int i = 0; i < players.Count; i++)
            {
                var e = players[i];
                e.score = 0;
                e.alive = true;
                players[i] = e;
            }
            UpgradeSystem.Instance?.ResetAllUpgrades();

            arenaManager?.SetLevel(0);
            arenaManager?.ClearVotes();
            arenaManager?.ResetArena();
            networkSetup?.RespawnAllPlayers();
            gameState.Value = GameState.Lobby;
            Debug.Log("[Friendslop] Host remade the game; back to the lobby");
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
            Upgrades?.ResetAllUpgrades(); // coins and upgrades last one match

            StartRound();
        }

        private void StartRound()
        {
            roundNumber.Value++;
            countdownTimer.Value = countdownDuration;
            gameState.Value = GameState.Starting;

            arenaManager?.ChooseMapForRound(); // map vote from the lobby / shop (or the rotation)
            arenaManager?.SetLevel(roundNumber.Value - 1); // block texture rotates each round
            arenaManager?.ResetArena();
            // No coins lying around any more: they only come from mining and the catch-up bonus
            networkSetup?.RespawnAllPlayers();
            Upgrades?.OnRoundStarting(); // abilities recharge, round coin tallies reset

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

            // Catch-up coins: 0 = first one out this round
            int outIndex = roundStartPlayerCount - alivePlayers.Count - 1;
            Upgrades?.GrantEliminationBonus(clientId, Mathf.Max(0, outIndex), roundStartPlayerCount);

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
            }
            else
            {
                NotifyRoundResultClientRpc(ulong.MaxValue, 0, "Everyone fell!");
                Debug.Log("[Friendslop] Round draw, everyone fell!");
            }

            if (roundNumber.Value >= roundsPerMatch)
            {
                EndMatch();
                return;
            }

            gameState.Value = GameState.RoundOver;
            Invoke(nameof(OpenShop), roundOverDelay);
        }

        // After the last round: most round wins takes the match (ties share it)
        private void EndMatch()
        {
            int best = 0;
            foreach (var p in players) best = Mathf.Max(best, p.score);
            var names = new List<string>();
            ulong winnerId = ulong.MaxValue;
            foreach (var p in players)
            {
                if (best <= 0 || p.score != best) continue;
                names.Add(p.name.ToString());
                winnerId = p.clientId;
            }

            string banner = names.Count == 0 ? "GAME OVER"
                : names.Count == 1 ? $"{names[0]} WINS!"
                : $"{string.Join(" & ", names)} TIE!";
            gameState.Value = GameState.GameOver;
            NotifyGameWinnerClientRpc(names.Count == 1 ? winnerId : ulong.MaxValue, banner);
            Debug.Log($"[Friendslop] Match over after {roundNumber.Value} rounds: {banner}");
        }

        // ===================== Shop between rounds =====================

        private void OpenShop()
        {
            if (!IsServer || gameState.Value != GameState.RoundOver) return;
            if (Upgrades == null)
            {
                StartRound();
                return;
            }
            shopEndsAt.Value = NetworkManager.ServerTime.Time + shopDurationSeconds;
            gameState.Value = GameState.Shop;
            Upgrades.OpenShop();
        }

        // Closes when the timer runs out, or a few seconds after the last player confirms
        private void UpdateShop()
        {
            if (paused.Value) return; // the timer is pushed back when the pause ends
            double now = NetworkManager.ServerTime.Time;
            if (Upgrades != null && Upgrades.AllShoppersDone() && shopEndsAt.Value > now + shopReadyDelay)
                shopEndsAt.Value = now + shopReadyDelay;
            if (now < shopEndsAt.Value) return;

            Upgrades?.CloseShop();
            Debug.Log("[Friendslop] Shop closed");
            StartRound();
        }

        [ClientRpc]
        private void NotifyRoundResultClientRpc(ulong winnerId, int score, string message)
        {
            if (winnerId != ulong.MaxValue) OnScoreChanged?.Invoke(winnerId, score);
            OnRoundResult?.Invoke(message);
        }

        [ClientRpc]
        private void NotifyGameWinnerClientRpc(ulong winnerId, string banner)
        {
            OnGameWinner?.Invoke(banner);
            Debug.Log($"[Friendslop] GAME OVER! {banner}");
        }
    }
}
