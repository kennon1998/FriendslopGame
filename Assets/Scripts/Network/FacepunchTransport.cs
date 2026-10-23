// Adapted from the Facepunch Transport in Unity's multiplayer-community-contributions
// (Transports/com.community.netcode.transport.facepunch, MIT License, Copyright (c) 2021 Unity
// Technologies). Changes for this game:
//   - SteamManager owns Steam: this never starts it, pumps its callbacks, or shuts it down
//     (the original shut Steam off every time a game ended)
//   - Messages are copied with Marshal.Copy, so the project doesn't need unsafe code
//   - Our namespace and log prefix
//   - Sends skip Steam's Nagle delay (Netcode already batches each tick into one message)
//   - Real round-trip times from Steam, and a bigger receive buffer per frame
using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Steamworks;
using Steamworks.Data;
using Unity.Netcode;
using UnityEngine;

namespace Friendslop.Network
{
    using SocketConnection = Connection;

    // Netcode transport over Steam's relay (Steam Datagram Relay): no port forwarding, and nobody
    // sees anyone else's IP. The host opens a relay socket; clients connect to the host's Steam ID.
    // NetworkSetup adds this at runtime and picks it over UnityTransport for Steam lobbies.
    public class FacepunchTransport : NetworkTransport, IConnectionManager, ISocketManager
    {
        [Tooltip("The Steam user to connect to as a client (the lobby owner); set by NetworkSetup")]
        public ulong targetSteamId;

        private ConnectionManager connectionManager;
        private SocketManager socketManager;
        private Dictionary<ulong, Client> connectedClients;
        private bool relayReady;

        private LogLevel LogLevel => NetworkManager.Singleton.LogLevel;

        private class Client
        {
            public SteamId steamId;
            public SocketConnection connection;
        }

        // ===================== NetworkTransport =====================

        protected override void OnEarlyUpdate()
        {
            // Warm up the relay as soon as Steam is up (it can take a moment to find relays)
            if (!relayReady && SteamClient.IsValid)
            {
                relayReady = true;
                SteamNetworkingUtils.InitRelayNetworkAccess();
                if (LogLevel <= LogLevel.Developer) Debug.Log("[Friendslop] Steam relay network access started");
            }
        }

        public override ulong ServerClientId => 0;

        public override void DisconnectLocalClient()
        {
            connectionManager?.Connection.Close();
            if (LogLevel <= LogLevel.Developer) Debug.Log("[Friendslop] Steam transport: disconnecting local client");
        }

        public override void DisconnectRemoteClient(ulong clientId)
        {
            if (connectedClients.TryGetValue(clientId, out Client user))
            {
                // Flush any pending messages before closing the connection
                user.connection.Flush();
                user.connection.Close();
                connectedClients.Remove(clientId);
                if (LogLevel <= LogLevel.Developer) Debug.Log($"[Friendslop] Steam transport: disconnecting client {clientId}");
            }
            else if (LogLevel <= LogLevel.Normal)
                Debug.LogWarning($"[Friendslop] Steam transport: can't disconnect client {clientId}, not connected");
        }

        // Steam's measured ping (ms). Netcode uses it to keep a client's clock in step with the host.
        public override ulong GetCurrentRtt(ulong clientId)
        {
            int ping = -1;
            if (clientId == ServerClientId && connectionManager != null)
                ping = connectionManager.Connection.QuickStatus().Ping;
            else if (connectedClients != null && connectedClients.TryGetValue(clientId, out Client user))
                ping = user.connection.QuickStatus().Ping;
            return ping > 0 ? (ulong)ping : 0;
        }

        public override void Initialize(NetworkManager networkManager = null)
        {
            connectedClients = new Dictionary<ulong, Client>();
            if (!SteamClient.IsValid)
                Debug.LogError("[Friendslop] Steam transport started without Steam running");
        }

        // NoNagle: send right away. Without it Steam holds every message a few ms hoping to merge
        // it with the next, which only adds lag here because Netcode already sends one batch a tick.
        private static SendType NetworkDeliveryToSendType(NetworkDelivery delivery)
        {
            return delivery switch
            {
                NetworkDelivery.Unreliable => SendType.Unreliable | SendType.NoNagle,
                NetworkDelivery.UnreliableSequenced => SendType.Unreliable | SendType.NoNagle,
                _ => SendType.Reliable | SendType.NoNagle
            };
        }

        public override void Shutdown()
        {
            try
            {
                if (LogLevel <= LogLevel.Developer) Debug.Log("[Friendslop] Steam transport: shutting down");
                // Quitting the game shuts Steam down first, and Steam already closed everything then
                if (SteamClient.IsValid)
                {
                    connectionManager?.Close();
                    socketManager?.Close();
                }
                connectionManager = null;
                socketManager = null;
                // Steam itself keeps running (SteamManager): only this game's connections close
            }
            catch (Exception e)
            {
                if (LogLevel <= LogLevel.Error) Debug.LogError($"[Friendslop] Steam transport: error while shutting down: {e}");
            }
        }

        public override void Send(ulong clientId, ArraySegment<byte> data, NetworkDelivery delivery)
        {
            var sendType = NetworkDeliveryToSendType(delivery);

            if (clientId == ServerClientId)
                connectionManager?.Connection.SendMessage(data.Array, data.Offset, data.Count, sendType);
            else if (connectedClients.TryGetValue(clientId, out Client user))
                user.connection.SendMessage(data.Array, data.Offset, data.Count, sendType);
            else if (LogLevel <= LogLevel.Normal)
                Debug.LogWarning($"[Friendslop] Steam transport: can't send to client {clientId}, not connected");
        }

        // Received messages arrive through the IConnectionManager / ISocketManager callbacks below
        // (InvokeOnTransportEvent), so polling only pumps them. The default buffer takes only 32
        // messages a frame; anything past that waited a frame, and a backlog kept growing.
        private const int ReceiveBufferSize = 256;

        public override NetworkEvent PollEvent(out ulong clientId, out ArraySegment<byte> payload, out float receiveTime)
        {
            connectionManager?.Receive(ReceiveBufferSize);
            socketManager?.Receive(ReceiveBufferSize);

            clientId = 0;
            receiveTime = Time.realtimeSinceStartup;
            payload = default;
            return NetworkEvent.Nothing;
        }

        public override bool StartClient()
        {
            if (LogLevel <= LogLevel.Developer) Debug.Log($"[Friendslop] Steam transport: connecting to {targetSteamId}");
            connectionManager = SteamNetworkingSockets.ConnectRelay<ConnectionManager>(targetSteamId);
            connectionManager.Interface = this;
            return true;
        }

        public override bool StartServer()
        {
            if (LogLevel <= LogLevel.Developer) Debug.Log("[Friendslop] Steam transport: hosting");
            socketManager = SteamNetworkingSockets.CreateRelaySocket<SocketManager>();
            socketManager.Interface = this;
            return true;
        }

        // ===================== Client side (IConnectionManager) =====================

        private byte[] payloadCache = new byte[4096];

        private ArraySegment<byte> CopyPayload(IntPtr data, int size)
        {
            if (payloadCache.Length < size)
                payloadCache = new byte[Math.Max(payloadCache.Length * 2, size)];
            Marshal.Copy(data, payloadCache, 0, size);
            return new ArraySegment<byte>(payloadCache, 0, size);
        }

        void IConnectionManager.OnConnecting(ConnectionInfo info)
        {
            if (LogLevel <= LogLevel.Developer) Debug.Log($"[Friendslop] Steam transport: connecting to Steam user {info.Identity.SteamId}");
        }

        void IConnectionManager.OnConnected(ConnectionInfo info)
        {
            InvokeOnTransportEvent(NetworkEvent.Connect, ServerClientId, default, Time.realtimeSinceStartup);
            if (LogLevel <= LogLevel.Developer) Debug.Log($"[Friendslop] Steam transport: connected to Steam user {info.Identity.SteamId}");
        }

        void IConnectionManager.OnDisconnected(ConnectionInfo info)
        {
            InvokeOnTransportEvent(NetworkEvent.Disconnect, ServerClientId, default, Time.realtimeSinceStartup);
            if (LogLevel <= LogLevel.Developer) Debug.Log($"[Friendslop] Steam transport: disconnected from Steam user {info.Identity.SteamId}");
        }

        void IConnectionManager.OnMessage(IntPtr data, int size, long messageNum, long recvTime, int channel)
        {
            InvokeOnTransportEvent(NetworkEvent.Data, ServerClientId, CopyPayload(data, size), Time.realtimeSinceStartup);
        }

        // ===================== Host side (ISocketManager) =====================

        void ISocketManager.OnConnecting(SocketConnection connection, ConnectionInfo info)
        {
            if (LogLevel <= LogLevel.Developer) Debug.Log($"[Friendslop] Steam transport: accepting Steam user {info.Identity.SteamId}");
            connection.Accept();
        }

        void ISocketManager.OnConnected(SocketConnection connection, ConnectionInfo info)
        {
            if (!connectedClients.ContainsKey(connection.Id))
            {
                connectedClients.Add(connection.Id, new Client { connection = connection, steamId = info.Identity.SteamId });
                InvokeOnTransportEvent(NetworkEvent.Connect, connection.Id, default, Time.realtimeSinceStartup);
                if (LogLevel <= LogLevel.Developer) Debug.Log($"[Friendslop] Steam transport: Steam user {info.Identity.SteamId} connected");
            }
            else if (LogLevel <= LogLevel.Normal)
                Debug.LogWarning($"[Friendslop] Steam transport: connection {connection.Id} is already connected");
        }

        void ISocketManager.OnDisconnected(SocketConnection connection, ConnectionInfo info)
        {
            if (connectedClients.Remove(connection.Id))
            {
                InvokeOnTransportEvent(NetworkEvent.Disconnect, connection.Id, default, Time.realtimeSinceStartup);
                if (LogLevel <= LogLevel.Developer) Debug.Log($"[Friendslop] Steam transport: Steam user {info.Identity.SteamId} disconnected");
            }
            else if (LogLevel <= LogLevel.Normal)
                Debug.LogWarning($"[Friendslop] Steam transport: connection {connection.Id} wasn't connected");
        }

        void ISocketManager.OnMessage(SocketConnection connection, NetIdentity identity, IntPtr data, int size, long messageNum, long recvTime, int channel)
        {
            InvokeOnTransportEvent(NetworkEvent.Data, connection.Id, CopyPayload(data, size), Time.realtimeSinceStartup);
        }
    }
}
