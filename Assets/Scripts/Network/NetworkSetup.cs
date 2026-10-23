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
            await EnsureServicesAsync();
            var options = new SessionOptions { MaxPlayers = maxPlayers, IsPrivate = true }.WithRelayNetwork();
            Session = await MultiplayerService.Instance.CreateSessionAsync(options);
            Debug.Log($"[Friendslop] Hosting online. Join code: {Session.Code}");
            return Session.Code;
        }

        // Joins a Relay session by code and starts this machine as client
        public async Task JoinOnlineAsync(string joinCode)
        {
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
            if (Session != null)
            {
                try { await Session.LeaveAsync(); } catch { /* quitting anyway */ }
            }
        }

        // ===== Direct IP (same network, or port-forwarded) =====

        public void StartHost()
        {
            NetworkManager.Singleton.StartHost();
            Debug.Log("[Friendslop] Started as Host");
        }

        public void StartClient()
        {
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
