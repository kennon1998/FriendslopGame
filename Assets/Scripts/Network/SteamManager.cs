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
            }
            catch (System.Exception e)
            {
                // Steam isn't running, isn't logged in, or steam_api64.dll is missing
                IsReady = false;
                Debug.LogWarning($"[Friendslop] Steam unavailable, using join codes instead: {e.Message}");
            }
        }

        private void Update()
        {
            if (IsReady) SteamClient.RunCallbacks();
        }

        private void OnApplicationQuit()
        {
            if (!IsReady) return;
            IsReady = false;
            SteamClient.Shutdown();
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
