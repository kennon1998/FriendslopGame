using UnityEngine;
using Unity.Collections;
using Unity.Netcode;

namespace Friendslop.Game
{
    // Bots: the host adds them from the lobby (up to 8 cats in all). Each bot is a normal player
    // cat spawned by the host with a reserved PlayerId (ShovelController.BotIdBase and up), owned
    // by the host and driven by its BotBrain there. SERVER-AUTHORITATIVE: only the host can add,
    // remove or change bots; they're always ready and shop for themselves (UpgradeSystem.BotShop).
    public partial class GameManager
    {
        public const int MaxPlayers = 8;
        public static readonly string[] BotDifficulties = { "Easy", "Normal", "Hard" };

        static readonly string[] BotNames =
        {
            "Whiskers", "Mittens", "Biscuit", "Noodle", "Pickles", "Waffles",
            "Meatball", "Turbo", "Gizmo", "Nugget", "Sprout", "Pudding",
        };

        private ulong nextBotId = Player.ShovelController.BotIdBase;

        public static bool IsBotId(ulong playerId) => playerId >= Player.ShovelController.BotIdBase;

        [ServerRpc(RequireOwnership = false)]
        public void AddBotServerRpc(ServerRpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return; // host only
            if (gameState.Value != GameState.Lobby || players.Count >= MaxPlayers) return;
            if (networkSetup == null) networkSetup = FindAnyObjectByType<Network.NetworkSetup>();
            if (networkSetup == null) return;

            ulong id = nextBotId++;
            OnPlayerJoined(id); // entry with a free color
            string name = FreeBotName();
            UpdateEntry(id, e => { e.name = new FixedString64Bytes(name); e.ready = true; return e; });
            if (networkSetup.SpawnBot(id, 1, players.Count - 1) == null)
            {
                OnPlayerLeft(id);
                return;
            }
            Debug.Log($"[Friendslop] Added {name}");
        }

        [ServerRpc(RequireOwnership = false)]
        public void RemoveBotServerRpc(ulong botId, ServerRpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return; // host only
            if (gameState.Value != GameState.Lobby || !IsBotId(botId)) return;
            RemoveBot(botId);
        }

        private void RemoveBot(ulong botId)
        {
            var bot = Player.ShovelController.ById(botId);
            if (bot != null && bot.NetworkObject != null && bot.NetworkObject.IsSpawned) bot.NetworkObject.Despawn(true);
            OnPlayerLeft(botId);
            Debug.Log($"[Friendslop] Removed bot {botId}");
        }

        // Server: a person joined a full lobby; the newest bot steps aside for them
        private void MakeRoomForPerson()
        {
            while (players.Count > MaxPlayers)
            {
                ulong newest = ulong.MaxValue;
                foreach (var p in players)
                    if (IsBotId(p.clientId) && (newest == ulong.MaxValue || p.clientId > newest)) newest = p.clientId;
                if (newest == ulong.MaxValue) return;
                RemoveBot(newest);
            }
        }

        [ServerRpc(RequireOwnership = false)]
        public void SetBotDifficultyServerRpc(ulong botId, int difficulty, ServerRpcParams rpcParams = default)
        {
            if (rpcParams.Receive.SenderClientId != NetworkManager.ServerClientId) return; // host only
            if (!IsBotId(botId)) return;
            Player.ShovelController.ById(botId)?.SetBotDifficulty(difficulty);
        }

        // Server, in the lobby: bots are always ready (Remake and a new match clear everyone's ready)
        private void KeepBotsReady()
        {
            for (int i = 0; i < players.Count; i++)
            {
                if (!IsBotId(players[i].clientId) || players[i].ready) continue;
                var e = players[i];
                e.ready = true;
                players[i] = e;
            }
        }

        private string FreeBotName()
        {
            var start = Random.Range(0, BotNames.Length);
            for (int i = 0; i < BotNames.Length; i++)
            {
                string name = "Bot " + BotNames[(start + i) % BotNames.Length];
                bool used = false;
                foreach (var p in players)
                    if (p.name.ToString() == name) { used = true; break; }
                if (!used) return name;
            }
            return $"Bot {nextBotId - Player.ShovelController.BotIdBase}";
        }
    }
}
