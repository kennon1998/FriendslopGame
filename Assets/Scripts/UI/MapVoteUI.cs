using UnityEngine;
using Unity.Netcode;
using Friendslop.Game;

namespace Friendslop.UI
{
    // "Next map" vote panel on the left of the screen, in the lobby and in Ollie's shop. Clicking a
    // map asks the host to record your vote (ArenaManager.VoteMapServerRpc); the host picks the
    // winner as the next round starts. Shows each map's name, tagline and current vote count.
    public class MapVoteUI : MonoBehaviour
    {
        private GameManager gameManager;
        private GUIStyle title, mapName, tagline, count, small;
        private float styleScale = -1f;

        private static MapVoteUI instance;

        public static void Ensure()
        {
            if (instance == null) instance = new GameObject("MapVoteUI").AddComponent<MapVoteUI>();
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        private void OnGUI()
        {
            if (gameManager == null) gameManager = GameManager.Instance;
            var arena = ArenaManager.Instance;
            if (gameManager == null || !gameManager.IsSpawned || arena == null || !arena.IsSpawned) return;
            if (!arena.mapVotingEnabled) return; // random maps for now (ArenaManager.ChooseMapForRound)
            var state = gameManager.CurrentState;
            if (state != GameState.Lobby && state != GameState.Shop) return;
            if (PauseMenu.IsOpen) return;

            GUI.depth = -80; // over the shop screen, under the pause menu
            float s = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
            EnsureStyles(s);
            Rect R(float x, float y, float w, float h) =>
                new Rect((Screen.width - 1920f * s) / 2f + x * s, (Screen.height - 1080f * s) / 2f + y * s, w * s, h * s);

            ulong me = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
            int? myVote = arena.VoteOf(me);
            int rows = ArenaLayouts.All.Length + 1;
            const float x = 40f, w = 400f, rowH = 64f, top = 170f;

            var panel = R(x, top, w, 74f + rows * (rowH + 8f) + 30f);
            GUI.color = new Color(0f, 0f, 0f, 0.6f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Color.white;
            GUI.Label(R(x, top + 8f, w, 34f), "VOTE NEXT MAP", title);
            GUI.Label(R(x, top + 40f, w, 26f), $"Now playing: {ArenaLayouts.Info(arena.CurrentMap).name}", small);

            float y = top + 74f;
            for (int i = 0; i <= ArenaLayouts.All.Length; i++, y += rowH + 8f)
            {
                bool isRandom = i == ArenaLayouts.All.Length;
                int choice = isRandom ? ArenaManager.RandomChoice : i;
                var info = isRandom ? new MapInfo { name = "Random", tagline = "Surprise me" } : ArenaLayouts.Info(ArenaLayouts.All[i]);
                bool mine = myVote == choice;

                var row = R(x + 14f, y, w - 28f, rowH);
                GUI.backgroundColor = mine ? new Color(1f, 0.75f, 0.25f) : new Color(0.85f, 0.85f, 0.9f);
                if (PadNav.Button($"vote.{i}", row, GUIContent.none, GUI.skin.button) && !mine) arena.VoteMapServerRpc(choice);
                GUI.backgroundColor = Color.white;
                GUI.Label(R(x + 30f, y + 4f, w - 120f, 32f), info.name, mapName);
                GUI.Label(R(x + 30f, y + 32f, w - 120f, 26f), info.tagline, tagline);
                int votes = arena.VotesFor(choice);
                GUI.Label(R(x + w - 100f, y, 70f, rowH), votes > 0 ? votes.ToString() : "", count);
            }
            GUI.Label(R(x, y - 2f, w, 26f), myVote.HasValue ? "Most votes wins when the round starts" : "Click a map to vote", small);
        }

        private void EnsureStyles(float s)
        {
            if (Mathf.Approximately(styleScale, s)) return;
            styleScale = s;
            int F(float size) => Mathf.Max(8, Mathf.RoundToInt(size * s));
            title = new GUIStyle(GUI.skin.label) { fontSize = F(28), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            title.normal.textColor = new Color(1f, 0.85f, 0.35f);
            mapName = new GUIStyle(GUI.skin.label) { fontSize = F(24), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            mapName.normal.textColor = new Color(0.12f, 0.08f, 0.05f);
            tagline = new GUIStyle(GUI.skin.label) { fontSize = F(17), fontStyle = FontStyle.Italic, alignment = TextAnchor.MiddleLeft };
            tagline.normal.textColor = new Color(0.25f, 0.2f, 0.15f);
            count = new GUIStyle(GUI.skin.label) { fontSize = F(30), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleRight };
            count.normal.textColor = new Color(0.75f, 0.12f, 0.06f);
            small = new GUIStyle(GUI.skin.label) { fontSize = F(16), alignment = TextAnchor.MiddleCenter };
            small.normal.textColor = new Color(1f, 1f, 1f, 0.75f);
        }
    }
}
