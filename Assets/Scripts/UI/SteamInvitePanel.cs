using System.Collections.Generic;
using Steamworks;
using UnityEngine;

namespace Friendslop.UI
{
    // INVITE in a Steam lobby: your online Steam friends, each with an INVITE button that sends a
    // normal Steam invite to this lobby. Our own list instead of Steam's overlay window, because the
    // overlay often can't attach to a Unity game (never in the editor, and not when the exe is
    // started outside Steam). The overlay is still one click away for when it does work.
    public class SteamInvitePanel : MonoBehaviour
    {
        private static SteamInvitePanel instance;

        private struct Row
        {
            public SteamId id;
            public string name;
            public bool inGame;  // already playing Friendslop (or Spacewar, while we use its App ID)
        }

        private Network.NetworkSetup setup;
        private readonly List<Row> rows = new();
        private readonly Dictionary<ulong, float> sentUntil = new(); // SENT shows briefly, then INVITE works again
        private float nextRefresh;
        private Vector2 scroll;
        private GUIStyle title, rowStyle, small, button;
        private float styleScale = -1f;

        public static bool IsOpen => instance != null && instance.enabled;

        public static void Open(Network.NetworkSetup setup)
        {
            if (!Network.SteamManager.IsReady) return;
            if (instance == null) instance = new GameObject("SteamInvitePanel").AddComponent<SteamInvitePanel>();
            instance.setup = setup;
            instance.enabled = true;
            instance.nextRefresh = 0f;
        }

        public static void Close()
        {
            if (instance != null) instance.enabled = false;
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        private void Update()
        {
            if (!Network.SteamManager.IsReady || setup == null || setup.SteamLobby == null) { enabled = false; return; }
            if (Time.unscaledTime < nextRefresh) return;
            nextRefresh = Time.unscaledTime + 2f;
            rows.Clear();
            foreach (var f in SteamFriends.GetFriends())
            {
                if (!f.IsOnline) continue;
                rows.Add(new Row { id = f.Id, name = f.Name, inGame = f.IsPlayingThisGame });
            }
            rows.Sort((a, b) => a.inGame != b.inGame ? (a.inGame ? -1 : 1) : string.Compare(a.name, b.name, System.StringComparison.OrdinalIgnoreCase));
        }

        private void OnGUI()
        {
            var lobby = setup != null ? setup.SteamLobby : null;
            if (lobby == null) return;
            GUI.depth = -90; // over the lobby, under the pause menu

            float s = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
            EnsureStyles(s);
            Rect R(float x, float y, float w, float h) =>
                new Rect((Screen.width - 1920f * s) / 2f + x * s, (Screen.height - 1080f * s) / 2f + y * s, w * s, h * s);

            const float W = 640f, H = 700f;
            float px = (1920f - W) / 2f, py = (1080f - H) / 2f;
            GUI.color = new Color(0.07f, 0.08f, 0.11f, 0.97f);
            GUI.DrawTexture(R(px, py, W, H), Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(R(px, py + 16, W, 50), "INVITE FRIENDS", title);
            GUI.Label(R(px, py + 64, W, 30), rows.Count == 0 ? "None of your Steam friends are online" : "Your online Steam friends", small);

            // The list scrolls if it's long
            var view = R(px + 20, py + 104, W - 40, H - 214);
            float rowH = 60f * s;
            scroll = GUI.BeginScrollView(view, scroll, new Rect(0, 0, view.width - 20f * s, rows.Count * rowH));
            for (int i = 0; i < rows.Count; i++)
            {
                var r = rows[i];
                float y = i * rowH;
                GUI.color = new Color(1f, 1f, 1f, i % 2 == 0 ? 0.06f : 0.03f);
                GUI.DrawTexture(new Rect(0, y, view.width - 20f * s, rowH - 4f * s), Texture2D.whiteTexture);
                GUI.color = Color.white;
                string label = r.inGame ? $"{r.name}  <size={Mathf.RoundToInt(16 * s)}><color=#7CFF8A>in game</color></size>" : r.name;
                GUI.Label(new Rect(14f * s, y, view.width - 220f * s, rowH - 4f * s), label, rowStyle);

                bool sent = sentUntil.TryGetValue(r.id, out float until) && Time.unscaledTime < until;
                GUI.enabled = !sent;
                GUI.backgroundColor = sent ? Color.white : new Color(0.35f, 0.95f, 0.45f);
                if (PadNav.Button($"invite.{r.id.Value}", new Rect(view.width - 190f * s, y + 8f * s, 160f * s, rowH - 20f * s), sent ? "SENT" : "INVITE", button))
                {
                    if (lobby.Value.InviteFriend(r.id))
                    {
                        sentUntil[r.id] = Time.unscaledTime + 3f;
                        Debug.Log($"[Friendslop] Invited {r.name} to the Steam lobby");
                    }
                    else Debug.LogWarning($"[Friendslop] Steam didn't send the invite to {r.name}");
                }
                GUI.backgroundColor = Color.white;
                GUI.enabled = true;
            }
            GUI.EndScrollView();

            // Steam's own window, for when the overlay does work (launched from Steam)
            if (PadNav.Button("invite.overlay", R(px + 30, py + H - 92, 270, 64), "STEAM OVERLAY", button))
                SteamFriends.OpenGameInviteOverlay(lobby.Value.Id);
            if (PadNav.Button("invite.close", R(px + W - 300, py + H - 92, 270, 64), "DONE", button) || PadNav.Cancel())
                enabled = false;
        }

        private void EnsureStyles(float s)
        {
            if (Mathf.Approximately(styleScale, s)) return;
            styleScale = s;
            title = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(40 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            title.normal.textColor = new Color(1f, 0.82f, 0.3f);
            small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(20 * s), alignment = TextAnchor.MiddleCenter };
            small.normal.textColor = new Color(1f, 1f, 1f, 0.7f);
            rowStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(24 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, richText = true, clipping = TextClipping.Clip };
            rowStyle.normal.textColor = Color.white;
            button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(24 * s), fontStyle = FontStyle.Bold };
        }
    }
}
