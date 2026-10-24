using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.SceneManagement;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;

namespace Friendslop.Network
{
    public class NetworkSetup : MonoBehaviour
    {
        [Header("Network Settings")]
        public string defaultAddress = "127.0.0.1";
        public ushort defaultPort = 7777;
        public int maxPlayers = 8;

        [Header("Player Spawning")]
        public GameObject playerPrefab;
        public Transform[] spawnPoints;

        [Header("Networked Prefabs")]
        [Tooltip("Spawned at runtime by ArenaManager; must be registered on every peer")]
        public GameObject blockPrefab;

        private void Start()
        {
            // Register before Start/Join on every peer. NetworkConfig.PlayerPrefab stays empty
            // so NGO doesn't auto-spawn a second player on top of SpawnPlayerForClient.
            if (playerPrefab != null) NetworkManager.Singleton.AddNetworkPrefab(playerPrefab);
            if (blockPrefab != null) NetworkManager.Singleton.AddNetworkPrefab(blockPrefab);

            // Lower latency: 60 network ticks/s (default 30) and 100 Hz physics (default 50).
            // Every player must run the same build (Netcode checks the tick rate on join).
            NetworkManager.Singleton.NetworkConfig.TickRate = 60;
            Time.fixedDeltaTime = 0.01f;

            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            if (transport != null)
            {
                transport.ConnectionData.Address = defaultAddress;
                transport.ConnectionData.Port = defaultPort;
            }

            NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;
            NetworkManager.Singleton.OnClientStopped += OnClientStopped;
        }

        private void OnDestroy()
        {
            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
                NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
                NetworkManager.Singleton.OnClientStopped -= OnClientStopped;
            }
        }

        // ===== Leaving: back to a fresh main menu =====

        // Survive the scene reload; LobbyUI reads them on the new menu
        public static string PendingMenuMessage;
        public static bool PendingAutoHost;
        // Set by the main menu's Join page: a join code (or IP) the arena scene joins on load
        public static string PendingJoin;

        private bool leaving;
        private bool returnToMenu;

        // Leave on purpose (pause menu). hostNewLobby: host a fresh lobby once back on the menu.
        public async void LeaveGame(bool hostNewLobby)
        {
            if (leaving) return;
            leaving = true;
            PendingAutoHost = hostNewLobby;
            PendingMenuMessage = null;
            LeaveSteamLobby();

            if (Session != null)
            {
                try { await Session.LeaveAsync(); }
                catch (System.Exception e) { Debug.LogWarning($"[Friendslop] Leaving the online session failed: {e.Message}"); }
                Session = null;
            }

            // Leaving the session may already have stopped Netcode; OnClientStopped then did the rest
            if (NetworkManager.Singleton != null && NetworkManager.Singleton.IsListening)
                NetworkManager.Singleton.Shutdown();
            else
                returnToMenu = true;
        }

        // Fires on every stop: our own leave, the host quitting, or the connection dropping
        private void OnClientStopped(bool wasHost)
        {
            LeaveSteamLobby();
            if (!leaving)
                PendingMenuMessage = wasHost ? "The game stopped" : "Disconnected: the host left or the connection dropped";
            Debug.Log($"[Friendslop] Network stopped ({(leaving ? "left" : "disconnected")}); returning to the menu");
            returnToMenu = true;
        }

        private void Update()
        {
            if (!returnToMenu) return;
            returnToMenu = false;

            // Back to the title screen (store, host, join), or reload the arena to host a fresh
            // lobby. Loading a scene resets every runtime-built thing (arena, menus, subscriptions).
            // NGO keeps the NetworkManager in DontDestroyOnLoad, so destroy it or the reloaded
            // scene's copy would be a duplicate.
            Time.timeScale = 1f;
            if (NetworkManager.Singleton != null) Destroy(NetworkManager.Singleton.gameObject);
            if (PendingAutoHost) SceneManager.LoadScene(SceneManager.GetActiveScene().buildIndex);
            else SceneManager.LoadScene(UI.SceneLoader.MainMenuScene);
        }

        // ===== Online play through Unity Relay (join codes, no port forwarding) =====

        public ISession Session { get; private set; }

        private async Task EnsureServicesAsync()
        {
            if (UnityServices.State == ServicesInitializationState.Uninitialized)
            {
                // A fresh anonymous profile per launch, so two copies on one PC are two players
                var options = new InitializationOptions();
                options.SetProfile("p" + Random.Range(100000, 999999));
                await UnityServices.InitializeAsync(options);
            }
            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        // Creates a private Relay session and starts this machine as host. Returns the join code.
        public async Task<string> HostOnlineAsync()
        {
            UseTransport(steam: false);
            await EnsureServicesAsync();
            var options = new SessionOptions { MaxPlayers = maxPlayers, IsPrivate = true }.WithRelayNetwork();
            Session = await MultiplayerService.Instance.CreateSessionAsync(options);
            Debug.Log($"[Friendslop] Hosting online. Join code: {Session.Code}");
            return Session.Code;
        }

        // Joins a Relay session by code and starts this machine as client
        public async Task JoinOnlineAsync(string joinCode)
        {
            UseTransport(steam: false);
            await EnsureServicesAsync();
            Session = await MultiplayerService.Instance.JoinSessionByCodeAsync(joinCode.Trim().ToUpperInvariant());
            Debug.Log($"[Friendslop] Joined online session {Session.Code}");
        }

        public static bool LooksLikeJoinCode(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return false;
            text = text.Trim();
            if (text.Length < 4 || text.Length > 12) return false;
            foreach (char c in text)
                if (!char.IsLetterOrDigit(c)) return false;
            return true;
        }

        private async void OnApplicationQuit()
        {
            LeaveSteamLobby();
            if (Session != null)
            {
                try { await Session.LeaveAsync(); } catch { /* quitting anyway */ }
            }
        }

        // ===== Online play through Steam (friends-only lobby + Steam relay, invite to join) =====

        // Every game on the shared test App ID (480) shares one lobby pool: this tag marks ours,
        // and joining checks for it. The version part keeps mismatched builds apart.
        const string LobbyGameKey = "game";
        const string LobbyGameValue = "friendslop-spleef-1";
        // A short code friends can type on the Join page, found through Steam's lobby search
        const string LobbyCodeKey = "code";
        const string CodeAlphabet = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789"; // no 0/O or 1/I mixups

        public Steamworks.Data.Lobby? SteamLobby { get; private set; }
        public bool InSteamLobby => SteamLobby.HasValue;
        public string SteamLobbyCode => SteamLobby.HasValue ? SteamLobby.Value.GetData(LobbyCodeKey) : null;

        // Netcode talks through UnityTransport (Relay, IP) or the Steam relay; pick before starting
        private void UseTransport(bool steam)
        {
            var nm = NetworkManager.Singleton;
            if (steam)
            {
                var facepunch = nm.GetComponent<FacepunchTransport>();
                if (facepunch == null) facepunch = nm.gameObject.AddComponent<FacepunchTransport>();
                nm.NetworkConfig.NetworkTransport = facepunch;
            }
            else
            {
                var unity = nm.GetComponent<UnityTransport>();
                if (unity != null) nm.NetworkConfig.NetworkTransport = unity;
            }
        }

        // Creates a Steam lobby and starts this machine as host on the Steam relay. Friends join from
        // an invite, "Join Game" in their Steam friends list, or by typing its join code. The lobby
        // is public so the code search can find it, but nothing in the game lists lobbies.
        public async Task HostSteamAsync()
        {
            if (!SteamManager.IsReady) throw new System.Exception("Steam isn't running");
            var created = await Steamworks.SteamMatchmaking.CreateLobbyAsync(maxPlayers);
            if (!created.HasValue) throw new System.Exception("Steam couldn't create a lobby");

            var lobby = created.Value;
            lobby.SetPublic();
            lobby.SetJoinable(true);
            lobby.SetData(LobbyGameKey, LobbyGameValue);
            lobby.SetData(LobbyCodeKey, MakeLobbyCode());
            SteamLobby = lobby;

            UseTransport(steam: true);
            if (!NetworkManager.Singleton.StartHost())
            {
                LeaveSteamLobby();
                throw new System.Exception("couldn't start hosting");
            }
            Debug.Log($"[Friendslop] Hosting Steam lobby {lobby.Id}");
        }

        // Joins a friend's Steam lobby and connects to its owner (the host) over the Steam relay
        public async Task JoinSteamAsync(ulong lobbyId)
        {
            if (!SteamManager.IsReady) throw new System.Exception("Steam isn't running");
            var lobby = new Steamworks.Data.Lobby(lobbyId);
            var result = await lobby.Join();
            if (result != Steamworks.RoomEnter.Success) throw new System.Exception($"Steam said: {result}");
            SteamLobby = lobby;

            if (lobby.GetData(LobbyGameKey) != LobbyGameValue)
            {
                LeaveSteamLobby();
                throw new System.Exception("that lobby is a different game or version");
            }

            UseTransport(steam: true);
            NetworkManager.Singleton.GetComponent<FacepunchTransport>().targetSteamId = lobby.Owner.Id;
            if (!NetworkManager.Singleton.StartClient())
            {
                LeaveSteamLobby();
                throw new System.Exception("couldn't connect");
            }
            Debug.Log($"[Friendslop] Joined Steam lobby {lobby.Id}, connecting to {lobby.Owner.Name}");
        }

        // Looks for our Steam lobby with this join code and joins it. False if there's none
        // (or no Steam), so the caller can try the code as a Relay code instead.
        public async Task<bool> TryJoinSteamByCodeAsync(string joinCode)
        {
            if (!SteamManager.IsReady) return false;
            var found = await Steamworks.SteamMatchmaking.LobbyList
                .WithKeyValue(LobbyGameKey, LobbyGameValue)
                .WithKeyValue(LobbyCodeKey, joinCode.Trim().ToUpperInvariant())
                .FilterDistanceWorldwide()
                .WithMaxResults(1)
                .RequestAsync();
            if (found == null || found.Length == 0) return false;
            await JoinSteamAsync(found[0].Id.Value);
            return true;
        }

        private static string MakeLobbyCode()
        {
            var chars = new char[6];
            for (int i = 0; i < chars.Length; i++) chars[i] = CodeAlphabet[Random.Range(0, CodeAlphabet.Length)];
            return new string(chars);
        }

        // Our friends list for this lobby (anyone in it can invite). Steam's overlay window often
        // can't attach to a Unity game, so UI.SteamInvitePanel sends the invites itself.
        public void OpenSteamInvite()
        {
            if (SteamLobby.HasValue) UI.SteamInvitePanel.Open(this);
        }

        private void LeaveSteamLobby()
        {
            if (!SteamLobby.HasValue) return;
            if (SteamManager.IsReady) SteamLobby.Value.Leave();
            SteamLobby = null;
        }

        // ===== Direct IP (same network, or port-forwarded) =====

        public void StartHost()
        {
            UseTransport(steam: false);
            NetworkManager.Singleton.StartHost();
            Debug.Log("[Friendslop] Started as Host");
        }

        public void StartClient()
        {
            UseTransport(steam: false);
            NetworkManager.Singleton.StartClient();
            Debug.Log($"[Friendslop] Connecting to {defaultAddress}:{defaultPort}");
        }

        public void StartServer()
        {
            NetworkManager.Singleton.StartServer();
            Debug.Log("[Friendslop] Started as Dedicated Server");
        }

        public void SetAddress(string address)
        {
            defaultAddress = address;
            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            if (transport != null)
            {
                transport.ConnectionData.Address = address;
            }
        }

        public void SetPort(string portStr)
        {
            if (ushort.TryParse(portStr, out ushort port))
            {
                defaultPort = port;
                var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
                if (transport != null)
                {
                    transport.ConnectionData.Port = port;
                }
            }
        }

        private void OnClientConnected(ulong clientId)
        {
            Debug.Log($"[Friendslop] Client connected: {clientId}");

            if (NetworkManager.Singleton.IsServer)
            {
                SpawnPlayerForClient(clientId);
            }
        }

        private void OnClientDisconnected(ulong clientId)
        {
            Debug.Log($"[Friendslop] Client disconnected: {clientId}");
        }

        private void SpawnPlayerForClient(ulong clientId)
        {
            if (playerPrefab == null)
            {
                Debug.LogError("[Friendslop] Player prefab not assigned!");
                return;
            }

            Vector3 spawnPos = GetSpawnPosition((int)clientId);

            GameObject player = Instantiate(playerPrefab, spawnPos, Quaternion.identity);
            player.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId);

            Debug.Log($"[Friendslop] Spawned player for client {clientId} at {spawnPos}");
        }

        // Host: spawn a bot cat. Ownership: the host owns it (no connection of its own) and its
        // BotBrain drives it there; PlayerId (set before Spawn) is what tells it apart.
        public Player.ShovelController SpawnBot(ulong botId, int difficulty, int index, int bossType = -1)
        {
            if (playerPrefab == null || !NetworkManager.Singleton.IsServer) return null;
            var go = Instantiate(playerPrefab, GetSpawnPosition(index), Quaternion.identity);
            var shovel = go.GetComponent<Player.ShovelController>();
            if (shovel == null) { Destroy(go); return null; }
            shovel.InitBot(botId, difficulty, bossType);
            go.GetComponent<NetworkObject>().Spawn(true);
            return shovel;
        }

        private Vector3 GetSpawnPosition(int index)
        {
            if (spawnPoints != null && spawnPoints.Length > 0)
            {
                return spawnPoints[index % spawnPoints.Length].position;
            }

            // The current map knows where there's ground to stand on (ArenaManager.Maps)
            if (Game.ArenaManager.Instance != null)
                return Game.ArenaManager.Instance.SpawnPosition(index, maxPlayers);

            float angle = (index * 360f / maxPlayers) * Mathf.Deg2Rad;
            float radius = 5f;
            return new Vector3(
                Mathf.Cos(angle) * radius,
                1.5f,
                Mathf.Sin(angle) * radius
            );
        }

        public void RespawnAllPlayers()
        {
            if (!NetworkManager.Singleton.IsServer) return;

            // People and bots, in a steady order. Movement is owner-authoritative, so each cat's
            // owner (the host, for bots) applies the move.
            var cats = new List<Player.ShovelController>(Player.ShovelController.All);
            cats.RemoveAll(c => c == null);
            cats.Sort((a, b) => a.PlayerId.CompareTo(b.PlayerId));
            for (int i = 0; i < cats.Count; i++)
                cats[i].TeleportTo(GetSpawnPosition(i));
        }
    }
}
