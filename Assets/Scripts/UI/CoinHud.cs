using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using Friendslop.Game;
using Prompt = Friendslop.Player.Prompt;

namespace Friendslop.UI
{
    // In-round HUD for the coin economy: your coin counter (top center) with "+1" pops, and your
    // bought abilities with their keys (bottom left). The shop screen draws its own counter.
    public class CoinHud : MonoBehaviour
    {
        private GameManager gameManager;
        private UpgradeSystem upgrades;
        private GUIStyle countStyle, labelStyle, popStyle, abilityKey, abilityText;
        private float styleScale = -1f;
        private Texture2D coinIcon, pill;

        private class Pop
        {
            public string text;
            public Color color;
            public float bornAt;
            public float xJitter;
        }
        private readonly List<Pop> pops = new();
        private float bumpAt = -100f;

        private static CoinHud instance;

        public static void Ensure()
        {
            if (instance == null) instance = new GameObject("CoinHud").AddComponent<CoinHud>();
        }

        private void Update()
        {
            if (gameManager == null) gameManager = GameManager.Instance;
            if (upgrades != UpgradeSystem.Instance)
            {
                if (upgrades != null) upgrades.OnCoinsAwarded -= OnCoinsAwarded;
                upgrades = UpgradeSystem.Instance;
                if (upgrades != null) upgrades.OnCoinsAwarded += OnCoinsAwarded;
            }
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            if (upgrades != null) upgrades.OnCoinsAwarded -= OnCoinsAwarded;
        }

        private void OnCoinsAwarded(int amount, bool isBonus)
        {
            bumpAt = Time.unscaledTime;
            if (isBonus)
                pops.Add(new Pop { text = $"+{amount} catch-up coins!", color = new Color(1f, 0.85f, 0.3f), bornAt = Time.unscaledTime });
            else
                pops.Add(new Pop { text = $"+{amount}", color = new Color(1f, 0.9f, 0.35f), bornAt = Time.unscaledTime, xJitter = Random.Range(-30f, 30f) });
        }

        private bool Visible
        {
            get
            {
                if (gameManager == null || !gameManager.IsSpawned || upgrades == null || !upgrades.IsSpawned) return false;
                var s = gameManager.CurrentState;
                return s == GameState.Starting || s == GameState.Playing || s == GameState.RoundOver;
            }
        }

        private void EnsureStyles(float s)
        {
            if (Mathf.Approximately(styleScale, s)) return;
            styleScale = s;
            countStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(52 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Overflow };
            countStyle.normal.textColor = Color.white;
            labelStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(17 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.UpperLeft };
            labelStyle.normal.textColor = Color.white;
            if (pill == null) pill = MakePill(256, 76);
            popStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(30 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };
            abilityKey = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(24 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            abilityKey.normal.textColor = Color.black;
            abilityText = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(22 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, richText = true };
            if (coinIcon == null) coinIcon = MakeCoinIcon(96);
        }

        // Nothing here is clickable or uses GUILayout: skip the layout pass and draw once a frame
        // on Repaint (OnGUI otherwise runs for every input event too)
        private void Awake()
        {
            useGUILayout = false;
        }

        private void OnGUI()
        {
            if (!Visible) { pops.Clear(); return; }
            if (Event.current.type != EventType.Repaint) return;
            float s = Mathf.Max(0.75f, Screen.height / 1080f);
            EnsureStyles(s);
            ulong me = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
            DrawCounter(s, upgrades.GetCoins(me));
            DrawAbilities(s, me);
        }

        // Top center: a dark rounded panel with a gold rim, a big coin that spins when coins
        // arrive, and the count ticking up to the new total instead of jumping
        private float shownCoins = -1f;

        private void DrawCounter(float s, int coins)
        {
            if (shownCoins < 0f || coins < shownCoins) shownCoins = coins; // spent, or a new match
            shownCoins = Mathf.MoveTowards(shownCoins, coins, Mathf.Max(8f, (coins - shownCoins) * 6f) * Time.unscaledDeltaTime);

            float since = Time.unscaledTime - bumpAt;
            float bump = since < 0.2f ? Mathf.Lerp(1.3f, 1f, since / 0.2f) : 1f;

            float w = 290f * s, h = 86f * s;
            var box = new Rect((Screen.width - w) / 2f, 12f * s, w, h);
            if (bump > 1f) // a gold flash around the rim
            {
                GUI.color = new Color(1f, 0.85f, 0.3f, (bump - 1f) * 1.6f);
                GUI.DrawTexture(new Rect(box.x - 6f * s, box.y - 6f * s, box.width + 12f * s, box.height + 12f * s), pill);
            }
            GUI.color = Color.white;
            GUI.DrawTexture(box, pill);

            // The coin: idles with a slow sway, flips around once when coins land
            float iconSize = 62f * s * bump;
            float spin = since < 0.6f ? Mathf.Abs(Mathf.Cos(since / 0.6f * Mathf.PI * 2f)) : 0.85f + 0.15f * Mathf.Abs(Mathf.Cos(Time.unscaledTime * 1.5f));
            float iconW = iconSize * Mathf.Max(0.12f, spin);
            float iconX = box.x + 22f * s + (62f * s - iconW) / 2f;
            GUI.DrawTexture(new Rect(iconX, box.center.y - iconSize / 2f, iconW, iconSize), coinIcon);

            // The number with a soft shadow, and a small label
            var numRect = new Rect(box.x + 98f * s, box.y + 4f * s, w - 110f * s, h * 0.7f);
            string count = Mathf.RoundToInt(shownCoins).ToString();
            GUI.color = new Color(0f, 0f, 0f, 0.55f);
            GUI.Label(new Rect(numRect.x + 3f * s, numRect.y + 3f * s, numRect.width, numRect.height), count, countStyle);
            GUI.color = Color.Lerp(new Color(1f, 0.86f, 0.32f), Color.white, (bump - 1f) * 3f);
            GUI.Label(numRect, count, countStyle);
            GUI.color = new Color(1f, 0.85f, 0.45f, 0.75f);
            GUI.Label(new Rect(numRect.x + 2f * s, box.yMax - h * 0.36f, numRect.width, h * 0.3f), "COINS", labelStyle);
            GUI.color = Color.white;

            // Pops float up out of the counter and fade
            for (int i = pops.Count - 1; i >= 0; i--)
            {
                var pop = pops[i];
                float t = (Time.unscaledTime - pop.bornAt) / 1.1f;
                if (t >= 1f) { pops.RemoveAt(i); continue; }
                float y = box.yMax + (10f + 60f * t) * s;
                GUI.color = new Color(pop.color.r, pop.color.g, pop.color.b, 1f - t * t);
                GUI.Label(new Rect(box.x + pop.xJitter * s, y, w, 40f * s), pop.text, popStyle);
            }
            GUI.color = Color.white;
        }

        private static readonly UpgradeType[] Abilities =
            { UpgradeType.GhostStep, UpgradeType.Earthquake, UpgradeType.BlindToss, UpgradeType.IcePatch };

        // One line of the controls panel: the key, what it does, and (abilities) its state
        private struct ControlRow
        {
            public string key, action, state;
            public Color chip;   // the key's color: white for basics, gold for bought abilities
            public bool dim;     // used up this round
        }
        private readonly List<ControlRow> rows = new();

        // Bottom left: everything you can do right now and the key for it, following your
        // keybinds and controller. Changes with what you have: a shop weapon or the Bat turns Dig
        // into a swing, bought abilities show ready / ACTIVE / used, and a ghost gets its own set.
        private void DrawAbilities(float s, ulong me)
        {
            var cat = Player.ShovelController.Local;
            var white = new Color(0.95f, 0.95f, 0.95f);
            var gold = new Color(1f, 0.82f, 0.3f);
            rows.Clear();
            string move = Player.GameInput.UsingGamepad ? "L-Stick" : "WASD";
            if (cat != null && cat.IsGhost)
            {
                rows.Add(new ControlRow { key = move, action = "Fly", chip = white });
                rows.Add(new ControlRow { key = $"{P(Prompt.Jump)} / {P(Prompt.GhostDown)}", action = "Up / down", chip = white });
                rows.Add(new ControlRow { key = P(Prompt.Dig), action = "Boo a block", chip = white });
                rows.Add(new ControlRow { key = P(Prompt.SpectateNext), action = "Watch a cat", chip = white });
            }
            else
            {
                rows.Add(new ControlRow { key = move, action = "Move", chip = white });
                rows.Add(new ControlRow { key = P(Prompt.Jump), action = "Jump", chip = white });
                var weapon = upgrades.GetWeapon(me);
                bool bat = cat != null && cat.HasEffect(PowerUpType.Bat);
                string dig = weapon != null ? $"Dig  /  swing the {weapon.upgradeName} at a cat"
                    : bat ? "Dig  /  bat a cat" : "Dig";
                rows.Add(new ControlRow { key = P(Prompt.Dig), action = dig, chip = weapon != null || bat ? gold : white });
                foreach (var type in Abilities)
                {
                    if (upgrades.GetUpgradeLevel(me, type) <= 0) continue;
                    bool used = upgrades.IsAbilityUsed(me, type);
                    bool active = type == UpgradeType.GhostStep && upgrades.IsGhosting(me);
                    rows.Add(new ControlRow
                    {
                        key = Player.AbilityInput.PromptFor(type),
                        action = upgrades.Item(type)?.upgradeName ?? type.ToString(),
                        state = active ? "<color=#9fe0ff>ACTIVE</color>" : used ? "used" : "<color=#7CFF8A>ready</color>",
                        chip = used ? new Color(0.45f, 0.45f, 0.45f) : active ? new Color(0.75f, 0.9f, 1f) : gold,
                        dim = used,
                    });
                }
            }
            rows.Add(new ControlRow { key = P(Prompt.Meow), action = "Meow  (hold: yowl)", chip = white });
            rows.Add(new ControlRow { key = P(Prompt.ToggleView), action = "Camera view", chip = white });
            rows.Add(new ControlRow { key = P(Prompt.Scoreboard), action = "Scoreboard", chip = white });

            float rowH = 36f * s, gap = 6f * s, pad = 12f * s;
            float keyW = 0f;
            foreach (var r in rows) keyW = Mathf.Max(keyW, abilityKey.CalcSize(new GUIContent(r.key)).x + 18f * s);
            float w = keyW + 330f * s, h = pad * 2f + 30f * s + rows.Count * (rowH + gap) - gap;
            var panel = new Rect(16f * s, Screen.height - h - 16f * s, w, h);

            GUI.color = new Color(0.06f, 0.05f, 0.07f, 0.62f);
            GUI.DrawTexture(panel, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.78f, 0.25f, 0.9f);
            GUI.DrawTexture(new Rect(panel.x, panel.y, panel.width, 3f * s), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.85f, 0.45f, 0.85f);
            GUI.Label(new Rect(panel.x + pad, panel.y + pad - 4f * s, w, 30f * s), "CONTROLS", abilityText);

            float y = panel.y + pad + 30f * s;
            foreach (var r in rows)
            {
                var chip = new Rect(panel.x + pad, y + 2f * s, keyW, rowH - 4f * s);
                GUI.color = new Color(r.chip.r, r.chip.g, r.chip.b, r.dim ? 0.6f : 1f);
                GUI.DrawTexture(chip, Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(chip, r.key, abilityKey); // the key or gamepad button, from your bindings
                GUI.color = r.dim ? new Color(1f, 1f, 1f, 0.45f) : Color.white;
                string text = string.IsNullOrEmpty(r.state) ? r.action : $"{r.action}  {r.state}";
                GUI.Label(new Rect(chip.xMax + 12f * s, y, w - keyW - pad * 2f - 12f * s, rowH), text, abilityText);
                GUI.color = Color.white;
                y += rowH + gap;
            }
        }

        private static string P(Prompt prompt) => Player.GameInput.PromptFor(prompt);

        // The counter's panel: a rounded pill, dark warm brown fading lighter at the top, with a gold
        // rim. Drawn once; stretched sideways it keeps its round ends well enough at this ratio.
        private static Texture2D MakePill(int width, int height)
        {
            var tex = new Texture2D(width, height, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            float r = height / 2f, rim = height * 0.06f;
            var top = new Color(0.24f, 0.16f, 0.1f, 0.92f);
            var bottom = new Color(0.1f, 0.07f, 0.05f, 0.92f);
            var gold = new Color(1f, 0.78f, 0.25f, 1f);
            for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                // Distance outside the rounded rectangle's core line
                float cx = Mathf.Clamp(x + 0.5f, r, width - r);
                float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(cx, r));
                Color c;
                if (d > r) c = Color.clear;
                else if (d > r - rim) c = gold;
                else c = Color.Lerp(bottom, top, y / (float)height);
                if (d <= r && d > r - 1.2f) c.a *= Mathf.Clamp01(r - d); // soft outer edge
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            return tex;
        }

        // A gold disc with a darker inner ring, drawn once into a small texture
        public static Texture2D MakeCoinIcon(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            var gold = new Color(1f, 0.8f, 0.2f);
            var dark = new Color(0.85f, 0.58f, 0.08f);
            var shine = new Color(1f, 0.95f, 0.65f);
            float r = size / 2f;
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = x + 0.5f - r, dy = y + 0.5f - r;
                float d = Mathf.Sqrt(dx * dx + dy * dy) / r;
                Color c;
                if (d > 1f) c = Color.clear;
                else if (d > 0.88f) c = dark;
                else if (d > 0.62f) c = gold;
                else if (d > 0.52f) c = dark;
                else c = (dx < 0f && dy > 0f && d > 0.2f && d < 0.4f) ? shine : gold;
                if (d <= 1f && d > 0.94f) c.a = Mathf.Clamp01((1f - d) / 0.06f); // soft edge
                tex.SetPixel(x, y, c);
            }
            tex.Apply();
            return tex;
        }
    }
}
