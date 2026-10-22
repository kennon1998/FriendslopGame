using UnityEngine;
using TMPro;
using Friendslop.Game;

namespace Friendslop.UI
{
    // Title screen (MainMenu scene, build index 0): wobbling title over the orbiting arena
    // (MenuBackdrop), with your name and Host Game / Join Game / Settings / Credits / Quit. Host
    // goes straight to a new lobby; Join asks for the join code first. Both hand off to the arena
    // scene through NetworkSetup.PendingAutoHost / PendingJoin. Everything is built at runtime,
    // so the scene only needs this one object.
    public class MainMenu : MonoBehaviour
    {
        [Header("Title")]
        public string titleText = "FRIENDSLOP SPLEEF";
        public float titleSize = 150f;
        [Tooltip("Degrees the title rocks back and forth")]
        public float wobbleDegrees = 3f;
        public float wobbleSpeed = 1.7f;

        [Header("Credits")]
        public string studioName = "LejeuneBros";

        private enum Page { Main, Join, Settings, Credits }
        private Page page = Page.Main;
        private string nameDraft, codeDraft = "", error = "";
        private readonly SettingsPanel settings = new("menu.settings.");
        private RectTransform title;

        private GUIStyle button, heading, big, small, errorStyle, field, codeField;
        private float styleScale = -1f;

        private void Start()
        {
            // NGO keeps its NetworkManager alive across scene loads; the arena scene brings its own,
            // so a leftover one (from the arena's pause menu) would become a duplicate there
            if (Unity.Netcode.NetworkManager.Singleton != null)
            {
                Unity.Netcode.NetworkManager.Singleton.Shutdown();
                Destroy(Unity.Netcode.NetworkManager.Singleton.gameObject);
            }

            GameSettings.ApplyAll();
            Audio.MusicPlayer.Ensure(); // calm loop: no game is running here
            if (GetComponent<MenuBackdrop>() == null) gameObject.AddComponent<MenuBackdrop>(); // shows if the picture is missing
            BuildBackground();
            BuildTitle();
        }

        [Header("Background")]
        [Tooltip("Picture in Resources behind the title (covers the orbiting arena)")]
        public string backgroundResource = "MenuBackground";
        public float backgroundAspect = 1536f / 1024f;

        // Fills the screen and crops the overflow, on its own canvas under the title's
        private void BuildBackground()
        {
            var texture = string.IsNullOrEmpty(backgroundResource) ? null : Resources.Load<Texture2D>(backgroundResource);
            if (texture == null) return;

            var canvasGo = new GameObject("BackgroundCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = -10;

            var go = new GameObject("Background", typeof(RectTransform));
            go.transform.SetParent(canvasGo.transform, false);
            var image = go.AddComponent<UnityEngine.UI.RawImage>();
            image.texture = texture;
            image.raycastTarget = false;
            var fitter = go.AddComponent<UnityEngine.UI.AspectRatioFitter>();
            fitter.aspectMode = UnityEngine.UI.AspectRatioFitter.AspectMode.EnvelopeParent;
            fitter.aspectRatio = backgroundAspect;
        }

        private void Update()
        {
            // Coming back from a game leaves the cursor locked to the arena camera
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;

            if (title != null)
            {
                float t = Time.time;
                title.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * wobbleSpeed) * wobbleDegrees);
                title.localScale = Vector3.one * (1f + Mathf.Sin(t * wobbleSpeed * 1.4f + 1f) * 0.03f);
                title.gameObject.SetActive(page != Page.Settings); // the settings panel covers the middle
            }

            // Esc / Start / B: back to the main page (settings handles its own B)
            if (page != Page.Main && (Player.GameInput.PausePressed || (page == Page.Credits && PadNav.Cancel())))
            {
                if (page == Page.Settings) GameSettings.Save();
                page = Page.Main;
            }
        }

        // The title is TextMeshPro (the Bangers font), on its own overlay canvas
        private void BuildTitle()
        {
            var canvasGo = new GameObject("TitleCanvas");
            var canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = canvasGo.AddComponent<UnityEngine.UI.CanvasScaler>();
            scaler.uiScaleMode = UnityEngine.UI.CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;

            var go = new GameObject("Title", typeof(RectTransform));
            go.transform.SetParent(canvasGo.transform, false);
            title = (RectTransform)go.transform;
            title.anchorMin = title.anchorMax = new Vector2(0.5f, 1f);
            title.anchoredPosition = new Vector2(0f, -190f);
            title.sizeDelta = new Vector2(1800f, 260f);

            var text = go.AddComponent<TextMeshProUGUI>();
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Bangers SDF");
            if (font != null) text.font = font;
            text.text = titleText;
            text.fontSize = titleSize;
            text.alignment = TextAlignmentOptions.Center;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.color = new Color(1f, 0.82f, 0.25f);
            text.outlineWidth = 0.25f;
            text.outlineColor = new Color32(70, 35, 15, 255);
            text.raycastTarget = false;
        }

        // ===================== Pages =====================

        private void OnGUI()
        {
            float s = Mathf.Min(Screen.width / 1920f, Screen.height / 1080f);
            EnsureStyles(s);
            bool loading = SceneLoader.IsLoading;
            GUI.enabled = !loading;

            switch (page)
            {
                case Page.Main: DrawMain(s); break;
                case Page.Join: DrawJoin(s); PadNav.DrawHints(s); break;
                case Page.Credits: DrawCredits(s); PadNav.DrawHints(s); break;
                case Page.Settings:
                    float ps = Mathf.Max(0.45f, Mathf.Min(Screen.width / 1240f, Screen.height / 760f));
                    if (settings.Draw(ps)) page = Page.Main;
                    break;
            }
            GUI.enabled = true;
        }

        // Your name, then HOST GAME (straight into a new lobby) and JOIN GAME (the join code page)
        private void DrawMain(float s)
        {
            float w = 440f * s, h = 70f * s, gap = 14f * s; // five buttons and the name box under the title
            float x = (Screen.width - w) / 2f;
            float y = Screen.height * 0.41f;

            nameDraft ??= Game.PlayerProfile.LocalName;
            GUI.Label(new Rect(x, y, w, 34f * s), "YOUR NAME", small);
            y += 36f * s;
            nameDraft = GUI.TextField(new Rect(x, y, w, 56f * s), nameDraft, Game.PlayerProfile.MaxNameLength, field);
            y += 56f * s + 6f * s;
            GUI.Label(new Rect(x - 200f * s, y, w + 400f * s, 34f * s), error, errorStyle);
            y += 38f * s;

            GUI.backgroundColor = new Color(1f, 0.7f, 0.25f);
            if (PadNav.Button("menu.host", new Rect(x, y, w, h), "HOST GAME", button) && SaveName())
            {
                Network.NetworkSetup.PendingAutoHost = true; // the arena scene hosts on load: straight to the lobby
                SceneLoader.Load(SceneLoader.ArenaScene);
            }
            y += h + gap;
            GUI.backgroundColor = new Color(0.55f, 0.8f, 1f);
            if (PadNav.Button("menu.join", new Rect(x, y, w, h), "JOIN GAME", button) && SaveName())
            {
                page = Page.Join;
                error = "";
            }
            GUI.backgroundColor = Color.white;
            y += h + gap;
            if (PadNav.Button("menu.settings", new Rect(x, y, w, h), "SETTINGS", button)) page = Page.Settings;
            y += h + gap;
            if (PadNav.Button("menu.credits", new Rect(x, y, w, h), "CREDITS", button)) page = Page.Credits;
            y += h + gap;
            if (PadNav.Button("menu.quit", new Rect(x, y, w, h), "QUIT", button)) SceneLoader.Quit();
            PadNav.DrawHints(s);
        }

        // JOIN GAME: type the host's join code (an IP address works too for LAN games)
        private void DrawJoin(float s)
        {
            float w = 760f * s, h = 470f * s;
            var panel = new Rect((Screen.width - w) / 2f, Screen.height * 0.42f, w, h);
            GUI.color = new Color(0.08f, 0.09f, 0.12f, 0.92f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(panel.x, panel.y + 26f * s, w, 60f * s), "JOIN GAME", heading);
            GUI.Label(new Rect(panel.x, panel.y + 92f * s, w, 40f * s), "Enter the join code your host sent you", small);

            float fw = 440f * s;
            GUI.SetNextControlName("menu.join.code");
            codeDraft = GUI.TextField(new Rect(panel.x + (w - fw) / 2f, panel.y + 145f * s, fw, 80f * s), codeDraft, 21, codeField);
            if (string.IsNullOrEmpty(GUI.GetNameOfFocusedControl())) GUI.FocusControl("menu.join.code");
            GUI.Label(new Rect(panel.x, panel.y + 232f * s, w, 34f * s), error, errorStyle);

            bool enter = Event.current.type == EventType.KeyDown && (Event.current.keyCode == KeyCode.Return || Event.current.keyCode == KeyCode.KeypadEnter);
            float bw = 320f * s, bh = 70f * s, by = panel.yMax - bh - 30f * s;
            GUI.backgroundColor = new Color(0.55f, 0.8f, 1f);
            if (PadNav.Button("menu.join.go", new Rect(panel.x + w / 2f - bw - 10f * s, by, bw, bh), "JOIN", button) || enter)
            {
                string code = codeDraft.Trim();
                if (string.IsNullOrEmpty(code)) error = "Type the join code first";
                else
                {
                    Network.NetworkSetup.PendingJoin = Network.NetworkSetup.LooksLikeJoinCode(code) ? code.ToUpperInvariant() : code;
                    SceneLoader.Load(SceneLoader.ArenaScene);
                }
            }
            GUI.backgroundColor = Color.white;
            if (PadNav.Button("menu.join.back", new Rect(panel.x + w / 2f + 10f * s, by, bw, bh), "BACK", button) || (page == Page.Join && PadNav.Cancel()))
            {
                page = Page.Main;
                error = "";
            }
        }

        // The name is required to host or join (the same rules as the old join screen)
        private bool SaveName()
        {
            string name = Game.PlayerProfile.Sanitize(nameDraft);
            if (string.IsNullOrEmpty(name)) { error = $"Enter a name first (up to {Game.PlayerProfile.MaxNameLength} characters)"; return false; }
            if (!Game.NameFilter.IsAllowed(name)) { error = "That name isn't allowed. Pick a different one."; return false; }
            Game.PlayerProfile.LocalName = name;
            nameDraft = name;
            error = "";
            return true;
        }

        private void DrawCredits(float s)
        {
            float w = 760f * s, h = 460f * s;
            var panel = new Rect((Screen.width - w) / 2f, Screen.height * 0.4f, w, h);
            GUI.color = new Color(0.08f, 0.09f, 0.12f, 0.92f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = Color.white;

            GUI.Label(new Rect(panel.x, panel.y + 30f * s, w, 60f * s), "CREDITS", heading);
            GUI.Label(new Rect(panel.x, panel.y + 110f * s, w, 40f * s), "A game by", small);
            GUI.Label(new Rect(panel.x, panel.y + 150f * s, w, 110f * s), studioName, big);
            GUI.Label(new Rect(panel.x, panel.y + 270f * s, w, 40f * s), "Thanks for playing!", small);

            float bw = 320f * s, bh = 70f * s;
            if (PadNav.Button("menu.credits.back", new Rect(panel.x + (w - bw) / 2f, panel.yMax - bh - 30f * s, bw, bh), "BACK", button))
                page = Page.Main;
        }

        private void EnsureStyles(float s)
        {
            if (Mathf.Approximately(styleScale, s)) return;
            styleScale = s;
            button = new GUIStyle(GUI.skin.button) { fontSize = Mathf.RoundToInt(36 * s), fontStyle = FontStyle.Bold };
            heading = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(48 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            heading.normal.textColor = new Color(0.55f, 0.8f, 1f);
            big = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(80 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            big.normal.textColor = new Color(1f, 0.82f, 0.25f);
            small = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(28 * s), alignment = TextAnchor.MiddleCenter };
            small.normal.textColor = new Color(1f, 1f, 1f, 0.75f);
            errorStyle = new GUIStyle(small);
            errorStyle.normal.textColor = new Color(1f, 0.55f, 0.45f);
            field = new GUIStyle(GUI.skin.textField) { fontSize = Mathf.RoundToInt(32 * s), alignment = TextAnchor.MiddleCenter };
            codeField = new GUIStyle(field) { fontSize = Mathf.RoundToInt(48 * s), fontStyle = FontStyle.Bold };
        }
    }
}
