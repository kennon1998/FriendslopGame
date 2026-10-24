using UnityEngine;
using Unity.Netcode;
using System.Collections.Generic;
using Friendslop.Game;
using Friendslop.Player;

namespace Friendslop.UI
{
    // After the last round: the top three cats on a gold / silver / bronze podium, filmed by their
    // own camera far above the arena, with the winner banner, names and round wins over it and a
    // countdown until everyone is back in the lobby (GameManager sends them). The winner wears a
    // crown and roars like a lion on the meow button; everyone else mews like a kitten. Everyone else is
    // listed underneath. Purely local and cosmetic: it reads the synced scoreboard.
    public class PodiumScreen : MonoBehaviour
    {
        const int Places = 3;
        static readonly Vector3 Origin = new Vector3(0f, 6000f, 0f); // away from the lobby stage (5000)
        static readonly float[] StepHeight = { 1.5f, 1.0f, 0.65f };  // 1st, 2nd, 3rd
        static readonly float[] StepX = { 0f, -2.1f, 2.1f };
        static readonly Color[] StepColor = { new Color(1f, 0.78f, 0.2f), new Color(0.78f, 0.8f, 0.86f), new Color(0.8f, 0.5f, 0.25f) };
        static readonly string[] PlaceName = { "1ST", "2ND", "3RD" };

        private GameManager gameManager;
        private UnityEngine.Camera cam;
        private readonly ShovelModelGenerator[] cats = new ShovelModelGenerator[Places];
        private readonly ulong[] placeClient = { ulong.MaxValue, ulong.MaxValue, ulong.MaxValue };
        private readonly bool[] placeCrowned = new bool[Places];
        private readonly float[] popUntil = new float[Places];
        private readonly Dictionary<ulong, float> quietUntil = new(); // one roar or mew at a time each
        private readonly List<PlayerEntry> ranking = new();
        private ShovelType shovelType;
        private string banner = "";
        private string crownLine = "";
        private GUIStyle bannerStyle, nameStyle, placeStyle, smallStyle;
        private float styleScale = -1f;

        private static PodiumScreen instance;

        public static void Ensure()
        {
            if (instance == null) instance = new GameObject("PodiumScreen").AddComponent<PodiumScreen>();
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            if (gameManager != null)
            {
                gameManager.OnGameWinner -= OnGameWinner;
                gameManager.OnCrownEarned -= OnCrownEarned;
            }
        }

        private bool Showing => gameManager != null && gameManager.IsSpawned && gameManager.CurrentState == GameState.GameOver;

        private void OnGameWinner(string text) { banner = text; crownLine = ""; }
        private void OnCrownEarned(int total) => crownLine = $"+1 CROWN!  ({total} total, spend them in the Store)";

        private void Update()
        {
            if (gameManager == null)
            {
                gameManager = GameManager.Instance;
                if (gameManager == null) return;
                gameManager.OnGameWinner += OnGameWinner;
                gameManager.OnCrownEarned += OnCrownEarned;
            }

            bool show = Showing;
            if (show && cam == null) BuildStage();
            if (cam != null) cam.enabled = show;
            if (!show) return;

            // Most round wins first, then most cats dug out
            ranking.Clear();
            foreach (var p in gameManager.Players) ranking.Add(p);
            ranking.Sort((a, b) => a.score != b.score ? b.score.CompareTo(a.score) : b.kills.CompareTo(a.kills));

            for (int place = 0; place < Places; place++)
            {
                if (place < ranking.Count) SetCat(place, ranking[place], place == 0 && HasWinner);
                else if (cats[place] != null) { cats[place].gameObject.SetActive(false); placeClient[place] = ulong.MaxValue; }
            }

            // The winner hops, everyone sways; a cat that roars or mews puffs up for a moment
            for (int place = 0; place < Places; place++)
            {
                var cat = cats[place];
                if (cat == null || !cat.gameObject.activeSelf) continue;
                float t = Time.unscaledTime;
                float hop = place == 0 ? Mathf.Abs(Mathf.Sin(t * 3.2f)) * 0.35f : 0f;
                cat.transform.localPosition = new Vector3(StepX[place], StepHeight[place] + hop, 0f);
                cat.transform.localRotation = Quaternion.Euler(0f, 180f + Mathf.Sin(t * 0.9f + place) * 18f, 0f);
                float left = popUntil[place] - t;
                cat.transform.localScale = Vector3.one * (left > 0f ? 1f + (place == 0 && HasWinner ? 0.18f : 0.08f) * Mathf.Clamp01(left * 4f) : 1f); // deflates over the last moment
            }
        }

        // Exactly one cat with the most round wins (a tie has no winner, as in GameManager.EndMatch)
        private bool HasWinner => ranking.Count > 0 && ranking[0].score > 0 && (ranking.Count == 1 || ranking[1].score < ranking[0].score);
        private bool IsLocalWinner => HasWinner && NetworkManager.Singleton != null && ranking[0].clientId == NetworkManager.Singleton.LocalClientId;

        // A meow during the podium (every peer, from ShovelController.MeowClientRpc): the winner roars
        // like a movie-studio lion, everyone else lets out a weak kitten mew. False when not showing.
        public static bool HandleMeow(ulong clientId)
        {
            var me = instance;
            if (me == null || !me.Showing || me.ranking.Count == 0) return false;
            float now = Time.unscaledTime;
            if (me.quietUntil.TryGetValue(clientId, out float until) && now < until) return true; // still going
            bool winner = me.HasWinner && me.ranking[0].clientId == clientId;
            if (winner) Audio.SoundFx.Play2D(Audio.Sound.LionRoar, 1f);
            else Audio.SoundFx.Play2D(Audio.Sound.KittenMew, 0.55f, Random.Range(0.95f, 1.12f));
            me.quietUntil[clientId] = now + (winner ? 3.2f : 0.35f);
            for (int place = 0; place < Places; place++)
                if (me.placeClient[place] == clientId) me.popUntil[place] = now + (winner ? 3.1f : 0.4f);
            return true;
        }

        private void BuildStage()
        {
            transform.position = Origin;
            int layer = CatPreviewStage.PreviewLayer; // only the preview cameras see it

            cam = new GameObject("PodiumCamera").AddComponent<UnityEngine.Camera>();
            cam.transform.SetParent(transform, false);
            cam.transform.localPosition = new Vector3(0f, 2.4f, -7.5f);
            cam.transform.LookAt(transform.position + new Vector3(0f, 1.3f, 0f));
            cam.fieldOfView = 40f;
            cam.cullingMask = 1 << layer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.1f, 0.12f, 0.22f);
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 60f;
            cam.depth = 50f; // over the arena camera
            cam.enabled = false;

            var key = new GameObject("PodiumLight").AddComponent<Light>();
            key.transform.SetParent(transform, false);
            key.transform.localRotation = Quaternion.Euler(40f, 20f, 0f);
            key.type = LightType.Directional;
            key.intensity = 1.15f;
            key.cullingMask = 1 << layer;
            key.shadows = LightShadows.None;

            if (UnityEngine.Camera.main != null) UnityEngine.Camera.main.cullingMask &= ~(1 << layer);

            // The three steps and a floor under them
            for (int place = 0; place < Places; place++)
            {
                var step = GameObject.CreatePrimitive(PrimitiveType.Cube);
                Destroy(step.GetComponent<Collider>());
                step.name = $"Step{place + 1}";
                step.layer = layer;
                step.transform.SetParent(transform, false);
                step.transform.localPosition = new Vector3(StepX[place], StepHeight[place] / 2f, 0f);
                step.transform.localScale = new Vector3(2f, StepHeight[place], 2f);
                step.GetComponent<Renderer>().sharedMaterial = Common.ProceduralPrimitives.Mat(StepColor[place]);
            }
            var floor = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(floor.GetComponent<Collider>());
            floor.layer = layer;
            floor.transform.SetParent(transform, false);
            floor.transform.localPosition = new Vector3(0f, -0.05f, 0f);
            floor.transform.localScale = new Vector3(14f, 0.1f, 8f);
            floor.GetComponent<Renderer>().sharedMaterial = Common.ProceduralPrimitives.Mat(new Color(0.2f, 0.22f, 0.32f));

            var types = Resources.LoadAll<ShovelType>("ShovelTypes");
            shovelType = types.Length > 0 ? types[0] : null;
        }

        // Puts this player's cat (a boss bot as its boss) on the step, crowned if it won; rebuilt only when it changes
        private void SetCat(int place, PlayerEntry entry, bool crowned)
        {
            var gen = cats[place];
            if (gen == null)
            {
                var go = new GameObject($"PodiumCat{place + 1}");
                go.transform.SetParent(transform, false);
                gen = cats[place] = go.AddComponent<ShovelModelGenerator>();
                gen.addGooglyEyes = false;
            }
            gen.gameObject.SetActive(true);
            if (placeClient[place] == entry.clientId && placeCrowned[place] == crowned) return;
            placeClient[place] = entry.clientId;
            placeCrowned[place] = crowned;

            var bot = GameManager.IsBotId(entry.clientId) ? ShovelController.ById(entry.clientId) : null;
            gen.shovelType = shovelType;
            gen.boss = BossType.Get(bot != null ? bot.BossIndex : -1);
            // The winner wears the crown they just earned, whatever hat they came in
            var look = entry.Look;
            if (crowned) look = new Cosmetics.Look(Cosmetics.ToNet(Cosmetics.ById("crown")), look.finish, look.cape);
            gen.look = gen.boss == null ? look : default;
            gen.customModelTint = PlayerColors.Palette[Mathf.Clamp(entry.color, 0, PlayerColors.Palette.Length - 1)].tint;
            gen.BuildModel();
            if (gen.boss != null) gen.ModelRoot.localScale = Vector3.one * 0.95f;
            foreach (var t in gen.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = CatPreviewStage.PreviewLayer;
        }

        private void OnGUI()
        {
            if (!Showing || cam == null || PauseMenu.IsOpen) return;
            GUI.depth = -85; // over the HUD, under the pause menu

            float s = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
            EnsureStyles(s);

            GUI.color = new Color(1f, 0.85f, 0.3f);
            GUI.Label(new Rect(0, 40f * s, Screen.width, 110f * s), string.IsNullOrEmpty(banner) ? "GAME OVER" : banner, bannerStyle);
            GUI.color = Color.white;
            if (!string.IsNullOrEmpty(crownLine))
                GUI.Label(new Rect(0, 150f * s, Screen.width, 44f * s), crownLine, smallStyle);

            // Name and round wins above each cat, place on the front of its step
            for (int place = 0; place < Places && place < ranking.Count; place++)
            {
                var p = ranking[place];
                bool crowned = place == 0 && HasWinner; // higher, to clear the hop and the crown
                Vector3 head = cam.WorldToScreenPoint(transform.position + new Vector3(StepX[place], StepHeight[place] + (crowned ? 2.6f : 2.1f), 0f));
                Vector3 front = cam.WorldToScreenPoint(transform.position + new Vector3(StepX[place], StepHeight[place] * 0.5f, -1f));
                float hy = Screen.height - head.y, fy = Screen.height - front.y;

                if (crowned)
                {
                    GUI.color = new Color(1f, 0.85f, 0.3f);
                    GUI.Label(new Rect(head.x - 220f * s, hy - 106f * s, 440f * s, 36f * s), "+1 CROWN", smallStyle);
                }
                GUI.color = PlayerColors.Palette[Mathf.Clamp(p.color, 0, PlayerColors.Palette.Length - 1)].tint;
                TextFit.Label(new Rect(head.x - 200f * s, hy - 70f * s, 400f * s, 44f * s), p.name.ToString(), nameStyle);
                GUI.color = Color.white;
                GUI.Label(new Rect(head.x - 220f * s, hy - 30f * s, 440f * s, 32f * s),
                    $"{p.score} {(p.score == 1 ? "win" : "wins")}  -  {p.kills} dug out", smallStyle);
                GUI.Label(new Rect(front.x - 120f * s, fy - 30f * s, 240f * s, 60f * s), PlaceName[place], placeStyle);
            }

            // Everyone off the podium, in order
            float y = Screen.height - 150f * s;
            for (int i = Places; i < ranking.Count; i++)
            {
                var p = ranking[i];
                TextFit.Label(new Rect(0, y, Screen.width, 30f * s), $"{i + 1}.  {p.name}  -  {p.score} {(p.score == 1 ? "win" : "wins")}", smallStyle);
                y += 28f * s;
            }

            GUI.color = new Color(1f, 1f, 1f, 0.75f);
            GUI.Label(new Rect(0, Screen.height - 60f * s, Screen.width, 40f * s),
                $"{Player.GameInput.PromptFor(Player.Prompt.Meow)} to {(IsLocalWinner ? "ROAR" : "meow")}   -   Back to the lobby in {Mathf.CeilToInt(gameManager.PodiumSecondsLeft)}", smallStyle);
            GUI.color = Color.white;
        }

        private void EnsureStyles(float s)
        {
            if (Mathf.Approximately(styleScale, s)) return;
            styleScale = s;
            int F(float size) => Mathf.Max(8, Mathf.RoundToInt(size * s));
            bannerStyle = new GUIStyle(GUI.skin.label) { fontSize = F(84), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            nameStyle = new GUIStyle(GUI.skin.label) { fontSize = F(34), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Clip };
            placeStyle = new GUIStyle(GUI.skin.label) { fontSize = F(44), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            smallStyle = new GUIStyle(GUI.skin.label) { fontSize = F(24), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            // White text so GUI.color picks each label's color
            foreach (var st in new[] { bannerStyle, nameStyle, placeStyle, smallStyle })
                st.normal.textColor = Color.white;
            placeStyle.normal.textColor = new Color(0.15f, 0.1f, 0.05f);
        }
    }
}
