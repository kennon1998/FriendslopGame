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
        public int color;    // index into PlayerColors.Palette, picked in the lobby
        public bool ready;   // lobby only
        public int kills;    // cats this player dug out (or knocked out) this match
        public int hat, finish, cape; // cosmetics worn (Cosmetics network form: 0 = none)

        public Cosmetics.Look Look => new Cosmetics.Look(hat, finish, cape);

        public void NetworkSerialize<T>(BufferSerializer<T> serializer) where T : IReaderWriter
        {
            serializer.SerializeValue(ref clientId);
            serializer.SerializeValue(ref name);
            serializer.SerializeValue(ref score);
            serializer.SerializeValue(ref alive);
            serializer.SerializeValue(ref color);
            serializer.SerializeValue(ref ready);
            serializer.SerializeValue(ref kills);
            serializer.SerializeValue(ref hat);
            serializer.SerializeValue(ref finish);
            serializer.SerializeValue(ref cape);
        }

        public bool Equals(PlayerEntry other) =>
            clientId == other.clientId && name.Equals(other.name) && score == other.score && alive == other.alive &&
            color == other.color && ready == other.ready && kills == other.kills &&
            hat == other.hat && finish == other.finish && cape == other.cape;
    }

    public partial class GameManager : NetworkBehaviour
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
        public System.Action<int> OnCrownEarned;      // on the winner's machine: their new crown total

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

            if (IsServer && System.Array.IndexOf(RoundChoices, roundsPerMatch) >= 0) matchRounds.Value = roundsPerMatch;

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
                case GameState.Lobby:
                    UpdateLobby();
                    break;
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
                color = FirstFreeColor(),
            });
            if (!IsBotId(clientId)) MakeRoomForPerson(); // a bot steps aside if the lobby is full (GameManager.Bots)
        }

        // ===================== Lobby: cat colors and ready =====================
        // SERVER-AUTHORITATIVE: clients ask, the server checks the rules and writes the synced
        // player list. Picking a color unreadies you; a ready player's color is locked to everyone
        // else; you can't ready on a color someone else has. Everyone ready starts the game after a
        // short countdown; the host can start any time once they're ready themselves.

        [Header("Lobby")]
        [Tooltip("Once everyone is ready, the game starts this many seconds later (anyone unreadying cancels it)")]
        public float allReadyStartSeconds = 3f;

        private NetworkVariable<double> lobbyStartAt = new(0); // server time; 0 = not counting down

        // Match length, picked by the host in the lobby (roundsPerMatch is only the starting value)
        public static readonly int[] RoundChoices = { 5, 10, 15, 20 };
        private NetworkVariable<int> matchRounds = new(10);
        public int RoundsPerMatch => IsSpawned && matchRounds.Value > 0 ? matchRounds.Value : roundsPerMatch;

        [ServerRpc(RequireOwnership = false)]
        public void SetMatchRoundsServerRpc(int rounds, ServerRpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return; // host only
            if (gameState.Value != GameState.Lobby) return;
            if (System.Array.IndexOf(RoundChoices, rounds) < 0) return;
            matchRounds.Value = rounds;
        }

        public float LobbyStartsIn => IsSpawned && gameState.Value == GameState.Lobby && lobbyStartAt.Value > 0
            ? Mathf.Max(0f, (float)(lobbyStartAt.Value - NetworkManager.ServerTime.Time)) : -1f;

        public int ColorOf(ulong clientId) => TryGetPlayer(clientId, out var e) ? e.color : -1;
        public bool IsReady(ulong clientId) => TryGetPlayer(clientId, out var e) && e.ready;

        // Someone else has this player's color
        public bool ColorClashes(ulong clientId)
        {
            if (!TryGetPlayer(clientId, out var me)) return false;
            foreach (var p in players)
                if (p.clientId != clientId && p.color == me.color) return true;
            return false;
        }

        // A ready player (other than `except`) holds this color, so nobody else can pick it
        public bool ColorLocked(int color, ulong except)
        {
            foreach (var p in players)
                if (p.clientId != except && p.ready && p.color == color) return true;
            return false;
        }

        public bool AllReady
        {
            get
            {
                if (players.Count == 0) return false;
                foreach (var p in players) if (!p.ready) return false;
                return true;
            }
        }

        private int FirstFreeColor(ulong except = ulong.MaxValue)
        {
            for (int c = 0; c < PlayerColors.Palette.Length; c++)
            {
                bool used = false;
                foreach (var p in players)
                    if (p.clientId != except && p.color == c) { used = true; break; }
                if (!used) return c;
            }
            return 0;
        }

        [ServerRpc(RequireOwnership = false)]
        public void ChooseColorServerRpc(int color, ServerRpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (gameState.Value != GameState.Lobby) return;
            if (color < 0 || color >= PlayerColors.Palette.Length) return;
            if (ColorLocked(color, sender)) return;
            UpdateEntry(sender, e => { e.color = color; e.ready = false; return e; });
        }

        // The outfit a player wears this game (lobby only). Ownership lives in each player's own
        // save, so the server can only check that each value is a real item for its slot.
        [ServerRpc(RequireOwnership = false)]
        public void ChooseCosmeticsServerRpc(int hat, int finish, int cape, ServerRpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (gameState.Value != GameState.Lobby) return;
            hat = Cosmetics.Validate(hat, CosmeticSlot.Hat);
            finish = Cosmetics.Validate(finish, CosmeticSlot.Finish);
            cape = Cosmetics.Validate(cape, CosmeticSlot.Cape);
            UpdateEntry(sender, e => { e.hat = hat; e.finish = finish; e.cape = cape; return e; });
        }

        [ServerRpc(RequireOwnership = false)]
        public void SetReadyServerRpc(bool ready, ServerRpcParams rpcParams = default)
        {
            ulong sender = rpcParams.Receive.SenderClientId;
            if (gameState.Value != GameState.Lobby) return;
            if (ready && ColorClashes(sender)) return; // pick a color nobody else has first
            UpdateEntry(sender, e => { e.ready = ready; return e; });
        }

        // Server, every frame in the lobby: everyone ready -> count down -> start
        private void UpdateLobby()
        {
            KeepBotsReady(); // GameManager.Bots
            if (!AllReady)
            {
                if (lobbyStartAt.Value != 0) lobbyStartAt.Value = 0;
                return;
            }
            double now = NetworkManager.ServerTime.Time;
            if (lobbyStartAt.Value == 0) lobbyStartAt.Value = now + allReadyStartSeconds;
            else if (now >= lobbyStartAt.Value) StartFromLobby();
        }

        private void StartFromLobby()
        {
            lobbyStartAt.Value = 0;
            // The host can start with people still choosing: anyone sharing a color gets a free one
            for (int i = 0; i < players.Count; i++)
            {
                if (!ColorClashes(players[i].clientId) || players[i].ready) continue;
                var e = players[i];
                e.color = FirstFreeColor(e.clientId);
                players[i] = e;
            }
            for (int i = 0; i < players.Count; i++)
            {
                var e = players[i];
                e.ready = false; // fresh for the next time everyone is back in the lobby
                players[i] = e;
            }
            StartNewGame();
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
            if (gameState.Value == GameState.GameOver)
            {
                StartNewGame(); // Play Again
                return;
            }
            if (gameState.Value != GameState.Lobby) return;
            if (!IsReady(NetworkManager.ServerClientId)) return; // the host can force a start, but only once ready

            StartFromLobby();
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
                e.kills = 0;
                e.alive = true;
                e.ready = false; // back in the lobby: everyone readies up again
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
                e.kills = 0;
                players[i] = e;
            }
            roundNumber.Value = 0;
            Upgrades?.ResetAllUpgrades(); // coins and upgrades last one match

            StartRound();
        }

        private void StartRound()
        {
            roundNumber.Value++;
            ClearFallCredits(); // GameManager.Credit
            countdownTimer.Value = countdownDuration;
            gameState.Value = GameState.Starting;

            arenaManager?.ChooseMapForRound(); // map vote from the lobby / shop (or the rotation)
            arenaManager?.SetLevel(roundNumber.Value - 1); // block texture rotates each round
            arenaManager?.ResetArena();
            // No coins lying around any more: they only come from mining and the catch-up bonus
            networkSetup?.RespawnAllPlayers();
            Upgrades?.OnRoundStarting(); // abilities recharge, round coin tallies reset

            alivePlayers.Clear();
            var everyone = new List<ulong>(); // people and bots
            foreach (var p in players) everyone.Add(p.clientId);
            foreach (var clientId in everyone)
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
            if (!alivePlayers.Contains(clientId)) return;

            // Extra Life: spend it and drop them back onto the top floor instead (server decides
            // where; the owner just gets teleported). No floor left up there: the life is kept.
            var cat = Player.ShovelController.ById(clientId);
            var arena = arenaManager != null ? arenaManager : ArenaManager.Instance;
            if (cat != null && arena != null && Upgrades != null && Upgrades.GetExtraLives(clientId) > 0
                && arena.TryTopFloorRespawn(out Vector3 spot) && Upgrades.TryUseExtraLife(clientId))
            {
                cat.TeleportTo(spot);
                ExtraLifeUsedClientRpc(clientId, spot);
                Debug.Log($"[Friendslop] {NameOf(clientId)} used an Extra Life");
                return;
            }

            alivePlayers.Remove(clientId);

            UpdateEntry(clientId, e => { e.alive = false; return e; });
            NotifyEliminationClientRpc(clientId);
            AnnounceFall(clientId); // kill feed: who dug them out (GameManager.Credit)

            // Catch-up coins: 0 = first one out this round
            int outIndex = roundStartPlayerCount - alivePlayers.Count - 1;
            Upgrades?.GrantEliminationBonus(clientId, Mathf.Max(0, outIndex), roundStartPlayerCount);

            Debug.Log($"[Friendslop] {NameOf(clientId)} eliminated! {alivePlayers.Count} remaining.");
        }

        // Everyone sees and hears the save (a sparkle where they land); the saved player hears it up close
        [ClientRpc]
        private void ExtraLifeUsedClientRpc(ulong clientId, Vector3 spot)
        {
            Audio.SoundFx.PlayAt(Audio.Sound.CoinBonus, spot, 0.9f, 1.2f);
            Common.ProceduralPrimitives.Burst(spot, new Color(1f, 0.35f, 0.45f), new Color(1f, 0.85f, 0.3f), 24, 2.5f, 0.25f, 0.3f);
            if (NetworkManager.Singleton != null && clientId == NetworkManager.Singleton.LocalClientId)
                Audio.SoundFx.Play2D(Audio.Sound.CoinBonus, 0.8f);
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
            // Bosses alone can't keep a round going: once every cat is out, it's over.
            int endThreshold = roundStartPlayerCount > 1 ? 1 : 0;
            bool onlyBossesLeft = alivePlayers.Count > 0 && AllBosses(alivePlayers);
            if (alivePlayers.Count > endThreshold && !onlyBossesLeft) return;

            if (onlyBossesLeft && alivePlayers.Count > 1)
            {
                NotifyRoundResultClientRpc(ulong.MaxValue, 0, "The bosses win!");
                Debug.Log("[Friendslop] Round over, only bosses left");
            }
            else if (alivePlayers.Count == 1 && roundStartPlayerCount > 1)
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

            if (roundNumber.Value >= RoundsPerMatch)
            {
                EndMatch();
                return;
            }

            gameState.Value = GameState.RoundOver;
            Invoke(nameof(OpenShop), roundOverDelay);
        }

        private static bool AllBosses(HashSet<ulong> ids)
        {
            foreach (var id in ids)
            {
                var cat = Player.ShovelController.ById(id);
                if (cat == null || cat.Boss == null) return false;
            }
            return true;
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

            // A crown for an outright win over at least one other person (beating only bots
            // doesn't count, so crowns can't be farmed solo; a tie gives none)
            int people = 0;
            foreach (var p in players) if (!IsBotId(p.clientId)) people++;
            if (names.Count == 1 && !IsBotId(winnerId) && people >= 2)
            {
                AwardCrownClientRpc(new ClientRpcParams { Send = new ClientRpcSendParams { TargetClientIds = new[] { winnerId } } });
                Debug.Log($"[Friendslop] {NameOf(winnerId)} earns a crown");
            }
        }

        // The winner's own machine adds it to their saved wallet
        [ClientRpc]
        private void AwardCrownClientRpc(ClientRpcParams rpcParams = default)
        {
            CosmeticWallet.AddCrowns(1);
            OnCrownEarned?.Invoke(CosmeticWallet.Crowns);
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
