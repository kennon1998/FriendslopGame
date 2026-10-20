using UnityEngine;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;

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

            var transport = NetworkManager.Singleton.GetComponent<UnityTransport>();
            if (transport != null)
            {
                transport.ConnectionData.Address = defaultAddress;
                transport.ConnectionData.Port = defaultPort;
            }

            NetworkManager.Singleton.OnClientConnectedCallback += OnClientConnected;
            NetworkManager.Singleton.OnClientDisconnectCallback += OnClientDisconnected;
        }

        private void OnDestroy()
        {
            if (NetworkManager.Singleton != null)
            {
                NetworkManager.Singleton.OnClientConnectedCallback -= OnClientConnected;
                NetworkManager.Singleton.OnClientDisconnectCallback -= OnClientDisconnected;
            }
        }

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

        private Vector3 GetSpawnPosition(int index)
        {
            if (spawnPoints != null && spawnPoints.Length > 0)
            {
                return spawnPoints[index % spawnPoints.Length].position;
            }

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

            int i = 0;
            foreach (var kvp in NetworkManager.Singleton.ConnectedClients)
            {
                var playerObj = kvp.Value.PlayerObject;
                if (playerObj != null)
                {
                    // Movement is owner-authoritative, so the owning client has to apply the move
                    var shovel = playerObj.GetComponent<Player.ShovelController>();
                    if (shovel != null)
                        shovel.TeleportTo(GetSpawnPosition(i));
                }
                i++;
            }
        }
    }
}
