using UnityEngine;
using Steamworks;

namespace Friendslop.Network
{
    // Starts Steam (Facepunch.Steamworks) when the game launches and keeps it running: pumps its
    // callbacks every frame and shuts it down on quit. Lives for the whole session
    // (DontDestroyOnLoad), created before the first scene loads, so nothing in a scene needs it.
    // No Steam client running (or not logged in): IsReady stays false and the game carries on
    // with join codes / direct IP.
    public class SteamManager : MonoBehaviour
    {
        // 480 is Valve's shared test app ("Spacewar"). Swap in our own App ID once Steamworks
        // gives us one; that's the only change needed here.
        public const uint AppId = 480;

        public static SteamManager Instance { get; private set; }
        public static bool IsReady { get; private set; }
        public static string SteamName => IsReady ? SteamClient.Name : "";

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Boot()
        {
            if (Instance != null) return;
            var go = new GameObject("SteamManager");
            DontDestroyOnLoad(go);
            Instance = go.AddComponent<SteamManager>();
        }

        private void Awake()
        {
            try
            {
                // asyncCallbacks off: we pump them ourselves in Update, on the main thread
                SteamClient.Init(AppId, false);
                IsReady = true;
                Debug.Log($"[Friendslop] Steam ready: {SteamClient.Name} ({SteamClient.SteamId})");
                Game.CosmeticWallet.ProfileId = SteamClient.SteamId.ToString(); // crowns and cosmetics per Steam account
                LoadWalletFromCloud();
                Game.CosmeticWallet.Changed += SaveWalletToCloud; // every crown won or spent
                SteamFriends.OnGameLobbyJoinRequested += OnJoinRequested;
                launchLobby = LobbyFromCommandLine();
            }
            catch (System.Exception e)
            {
                // Steam isn't running, isn't logged in, or steam_api64.dll is missing
                IsReady = false;
                Debug.LogWarning($"[Friendslop] Steam unavailable, using join codes instead: {e.Message}");
            }
        }

        private void Start()
        {
            // Launched by accepting an invite while the game was closed: join once the menu is up
            if (launchLobby != 0) JoinLobby(launchLobby);
            launchLobby = 0;
        }

        private void Update()
        {
            if (IsReady) SteamClient.RunCallbacks();
        }

        // ===== Crowns and cosmetics in Steam Cloud, so they follow the Steam account to any PC =====
        // The cloud copy wins over this PC's (crowns, outfit); owned items are combined. No cloud
        // copy yet (first launch with this): this PC's wallet is uploaded. Cloud off for the account
        // or the app: the PC's own save keeps working as before.

        private const string WalletFile = "wallet.txt";

        private static bool CloudOn => IsReady && SteamRemoteStorage.IsCloudEnabled;

        private static void LoadWalletFromCloud()
        {
            if (!CloudOn)
            {
                Debug.Log("[Friendslop] Steam Cloud is off; crowns are saved on this PC only");
                return;
            }
            if (!SteamRemoteStorage.FileExists(WalletFile))
            {
                SaveWalletToCloud();
                return;
            }
            var data = SteamRemoteStorage.FileRead(WalletFile);
            string text = data != null ? System.Text.Encoding.UTF8.GetString(data) : "";
            if (Game.CosmeticWallet.Import(text))
                Debug.Log($"[Friendslop] Wallet loaded from Steam Cloud: {Game.CosmeticWallet.Crowns} crowns");
            else
                Debug.LogWarning("[Friendslop] Steam Cloud wallet unreadable; keeping this PC's");
        }

        private static void SaveWalletToCloud()
        {
            if (!CloudOn) return;
            var data = System.Text.Encoding.UTF8.GetBytes(Game.CosmeticWallet.Export());
            if (!SteamRemoteStorage.FileWrite(WalletFile, data))
                Debug.LogWarning("[Friendslop] Couldn't save the wallet to Steam Cloud (kept on this PC)");
        }

        // ===== Joining a friend: an accepted invite, or "Join Game" in the Steam friends list =====

        // NetworkSetup.PendingJoin holds this prefix + the lobby ID; LobbyUI joins it on load
        public const string JoinPrefix = "steam:";
        private ulong launchLobby;

        private void OnJoinRequested(Steamworks.Data.Lobby lobby, SteamId friend)
        {
            Debug.Log($"[Friendslop] Steam join request: lobby {lobby.Id} (friend {friend})");
            JoinLobby(lobby.Id);
        }

        // From any menu: (re)load the arena scene, which joins on load like a typed join code.
        // Already in a game: ignore it (leave from the pause menu first).
        private static void JoinLobby(ulong lobbyId)
        {
            var nm = Unity.Netcode.NetworkManager.Singleton;
            if (nm != null && nm.IsListening)
            {
                Debug.Log("[Friendslop] Already in a game; leave it first to join a friend");
                return;
            }
            NetworkSetup.PendingJoin = JoinPrefix + lobbyId;
            UI.SceneLoader.Load(UI.SceneLoader.ArenaScene);
        }

        // Steam starts the game with "+connect_lobby <id>" when an invite is accepted while it's closed
        private static ulong LobbyFromCommandLine()
        {
            string[] args = System.Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length - 1; i++)
                if (args[i] == "+connect_lobby" && ulong.TryParse(args[i + 1], out ulong id)) return id;
            return 0;
        }

        private void OnApplicationQuit()
        {
            if (!IsReady) return;
            IsReady = false;
            SteamFriends.OnGameLobbyJoinRequested -= OnJoinRequested;
            Game.CosmeticWallet.Changed -= SaveWalletToCloud;
            SteamClient.Shutdown();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
