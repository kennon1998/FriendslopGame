using System.Collections.Generic;
using UnityEngine;
using Unity.Netcode;
using Friendslop.Game;

namespace Friendslop.UI
{
    // In-round HUD for the coin economy: your coin counter (top center) with "+1" pops, and your
    // bought abilities with their keys (bottom left). The shop screen draws its own counter.
    public class CoinHud : MonoBehaviour
    {
        private GameManager gameManager;
        private UpgradeSystem upgrades;
        private GUIStyle countStyle, popStyle, abilityKey, abilityText;
        private float styleScale = -1f;
        private Texture2D coinIcon;

        private class Pop
        {
            public string text;
            public Color color;
            public float bornAt;
            public float xJitter;
        }
        private readonly List<Pop> pops = new();
        private float bumpAt = -100f;

        public static void Ensure()
        {
            if (FindAnyObjectByType<CoinHud>() == null)
                new GameObject("CoinHud").AddComponent<CoinHud>();
        }

        private void Update()
        {
            if (gameManager == null) gameManager = FindAnyObjectByType<GameManager>();
            if (upgrades != UpgradeSystem.Instance)
            {
                if (upgrades != null) upgrades.OnCoinsAwarded -= OnCoinsAwarded;
                upgrades = UpgradeSystem.Instance;
                if (upgrades != null) upgrades.OnCoinsAwarded += OnCoinsAwarded;
            }
        }

        private void OnDestroy()
        {
            if (upgrades != null) upgrades.OnCoinsAwarded -= OnCoinsAwarded;
        }

        private void OnCoinsAwarded(int gained, int offered, bool isBonus)
        {
            bumpAt = Time.unscaledTime;
            if (isBonus)
                pops.Add(new Pop { text = gained > 0 ? $"+{gained} catch-up coins!" : "Wallet full!", color = new Color(1f, 0.85f, 0.3f), bornAt = Time.unscaledTime });
            else
                pops.Add(new Pop { text = gained > 0 ? "+1" : "MAX", color = gained > 0 ? new Color(1f, 0.9f, 0.35f) : new Color(1f, 0.6f, 0.4f), bornAt = Time.unscaledTime, xJitter = Random.Range(-30f, 30f) });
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
            countStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(34 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft };
            popStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(30 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, clipping = TextClipping.Overflow };
            abilityKey = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(24 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
            abilityKey.normal.textColor = Color.black;
            abilityText = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(22 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleLeft, richText = true };
            if (coinIcon == null) coinIcon = MakeCoinIcon(32);
        }

        private void OnGUI()
        {
            if (!Visible) { pops.Clear(); return; }
            float s = Mathf.Max(0.75f, Screen.height / 1080f);
            EnsureStyles(s);
            ulong me = NetworkManager.Singleton != null ? NetworkManager.Singleton.LocalClientId : ulong.MaxValue;
            DrawCounter(s, upgrades.GetCoins(me));
            DrawAbilities(s, me);
        }

        private void DrawCounter(float s, int coins)
        {
            // Little bump when coins arrive
            float since = Time.unscaledTime - bumpAt;
            float bump = since < 0.15f ? Mathf.Lerp(1.25f, 1f, since / 0.15f) : 1f;

            float w = 220f * s, h = 54f * s;
            var box = new Rect((Screen.width - w) / 2f, 14f * s, w, h);
            GUI.color = new Color(0f, 0f, 0f, 0.5f);
            GUI.DrawTexture(box, Texture2D.whiteTexture);
            GUI.color = Color.white;

            float icon = 38f * s * bump;
            GUI.DrawTexture(new Rect(box.x + 14f * s - (icon - 38f * s) / 2f, box.center.y - icon / 2f, icon, icon), coinIcon);
            bool full = coins >= upgrades.maxCoins;
            GUI.color = full ? new Color(1f, 0.65f, 0.4f) : new Color(1f, 0.88f, 0.35f);
            GUI.Label(new Rect(box.x + 64f * s, box.y, w - 70f * s, h), $"{coins} / {upgrades.maxCoins}", countStyle);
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

        private void DrawAbilities(float s, ulong me)
        {
            float x = 24f * s, y = Screen.height - 80f * s, size = 46f * s;
            foreach (var type in Abilities)
            {
                if (upgrades.GetUpgradeLevel(me, type) <= 0) continue;
                var item = upgrades.Item(type);
                bool used = upgrades.IsAbilityUsed(me, type);
                bool active = type == UpgradeType.GhostStep && upgrades.IsGhosting(me);

                var key = new Rect(x, y, size, size);
                GUI.color = new Color(0f, 0f, 0f, 0.6f);
                GUI.DrawTexture(new Rect(key.x - 3f, key.y - 3f, key.width + 6f, key.height + 6f), Texture2D.whiteTexture);
                GUI.color = used ? new Color(0.45f, 0.45f, 0.45f) : active ? new Color(0.8f, 0.9f, 1f) : new Color(1f, 0.85f, 0.3f);
                GUI.DrawTexture(key, Texture2D.whiteTexture);
                GUI.color = Color.white;
                GUI.Label(key, Player.AbilityInput.KeyFor(type).ToString(), abilityKey);

                string state = active ? "ACTIVE" : used ? "used" : "ready";
                GUI.color = used ? new Color(1f, 1f, 1f, 0.45f) : Color.white;
                GUI.Label(new Rect(key.xMax + 10f * s, y, 300f * s, size), $"{item?.upgradeName}  <color=#ffffffaa>{state}</color>", abilityText);
                GUI.color = Color.white;
                y -= size + 14f * s;
            }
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
