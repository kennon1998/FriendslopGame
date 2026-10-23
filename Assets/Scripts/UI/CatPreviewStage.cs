using UnityEngine;
using Friendslop.Player;

namespace Friendslop.UI
{
    // Live 3D cats for the lobby cards. Eight cats (the same model, colors and shovel as in the
    // arena) stand in a 4 x 2 grid far above the arena, on their own layer, filmed by one hidden
    // orthographic camera into a single texture. LobbyRoster draws each cell of that texture on its
    // card. Purely local and cosmetic; the camera only runs while the lobby is showing.
    public class CatPreviewStage : MonoBehaviour
    {
        public const int Slots = 8;
        public const int Columns = 4;
        public const int PreviewLayer = 31; // unnamed and unused: only this camera and light see it

        // One cell in world meters; matches the picture area of a lobby card
        const float CellW = 3.768f, CellH = 2.4f;
        static readonly Vector3 Origin = new Vector3(0f, 5000f, 0f); // past every camera's far plane

        public RenderTexture Texture { get; private set; }

        private UnityEngine.Camera cam;
        private readonly ShovelModelGenerator[] cats = new ShovelModelGenerator[Slots];
        private readonly ulong[] slotClient = new ulong[Slots];
        private readonly int[] slotColor = new int[Slots];
        private readonly int[] slotBoss = new int[Slots];
        private readonly Game.Cosmetics.Look[] slotLook = new Game.Cosmetics.Look[Slots];
        private ShovelType shovelType;

        private static CatPreviewStage instance;

        public static CatPreviewStage Ensure()
        {
            if (instance == null) instance = new GameObject("CatPreviewStage").AddComponent<CatPreviewStage>();
            return instance;
        }

        private void Awake()
        {
            transform.position = Origin;

            Texture = new RenderTexture(2261, 720, 24, RenderTextureFormat.ARGB32) { name = "LobbyCats", antiAliasing = 4 };
            cam = new GameObject("PreviewCamera").AddComponent<UnityEngine.Camera>();
            cam.transform.SetParent(transform, false);
            cam.transform.localPosition = new Vector3(0f, 0f, -20f);
            cam.orthographic = true;
            cam.orthographicSize = CellH; // two rows of CellH
            cam.cullingMask = 1 << PreviewLayer;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0f, 0f, 0f, 0f); // see-through: the card shows behind the cat
            cam.nearClipPlane = 1f;
            cam.farClipPlane = 40f;
            cam.targetTexture = Texture;
            cam.enabled = false;

            // A key light just for the cats (the arena's lamps are far away)
            var key = new GameObject("PreviewLight").AddComponent<Light>();
            key.transform.SetParent(transform, false);
            key.transform.localRotation = Quaternion.Euler(35f, 25f, 0f);
            key.type = LightType.Directional;
            key.intensity = 1.1f;
            key.cullingMask = 1 << PreviewLayer;
            key.shadows = LightShadows.None;

            // The main camera never needs to draw the stage
            if (UnityEngine.Camera.main != null) UnityEngine.Camera.main.cullingMask &= ~(1 << PreviewLayer);

            var types = Resources.LoadAll<ShovelType>("ShovelTypes");
            shovelType = types.Length > 0 ? types[0] : null;
            for (int i = 0; i < Slots; i++) { slotClient[i] = ulong.MaxValue; slotColor[i] = -1; slotBoss[i] = -1; }
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
            if (Texture != null) Texture.Release();
        }

        public void SetVisible(bool visible)
        {
            if (cam != null) cam.enabled = visible;
        }

        // Puts this player's cat (in this color) in the slot, or empties it (clientId = ulong.MaxValue).
        // A boss bot (bossIndex >= 0) stands there as its boss instead, scaled down to fit the card.
        public void SetSlot(int slot, ulong clientId, int color, int bossIndex = -1, Game.Cosmetics.Look look = default)
        {
            if (slotClient[slot] == clientId && slotColor[slot] == color && slotBoss[slot] == bossIndex && slotLook[slot].Equals(look)) return;
            slotClient[slot] = clientId;
            slotColor[slot] = color;
            slotBoss[slot] = bossIndex;
            slotLook[slot] = look;

            if (clientId == ulong.MaxValue)
            {
                if (cats[slot] != null) cats[slot].gameObject.SetActive(false);
                return;
            }

            var gen = cats[slot];
            if (gen == null)
            {
                var go = new GameObject($"PreviewCat{slot}");
                go.transform.SetParent(transform, false);
                int col = slot % Columns, row = slot / Columns;
                // Feet near the bottom of the cell, turned three-quarters toward the camera
                go.transform.localPosition = new Vector3((col - (Columns - 1) / 2f) * CellW, (row == 0 ? 0f : -CellH) + 0.15f, 0f);
                go.transform.localRotation = Quaternion.Euler(0f, 180f + 35f, 0f);
                gen = cats[slot] = go.AddComponent<ShovelModelGenerator>();
                gen.addGooglyEyes = false;
            }
            gen.gameObject.SetActive(true);
            gen.shovelType = shovelType;
            gen.boss = BossType.Get(bossIndex);
            gen.look = gen.boss == null ? look : default;
            gen.customModelTint = Game.PlayerColors.Palette[Mathf.Clamp(color, 0, Game.PlayerColors.Palette.Length - 1)].tint;
            gen.BuildModel();
            if (gen.boss != null) gen.ModelRoot.localScale = Vector3.one * 0.95f; // a touch bigger than a cat, still inside the card
            foreach (var t in gen.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = PreviewLayer;
        }

        // A little idle sway so the cats feel alive
        private void Update()
        {
            if (cam == null || !cam.enabled) return;
            for (int i = 0; i < Slots; i++)
            {
                if (cats[i] == null || !cats[i].gameObject.activeSelf) continue;
                float yaw = 180f + 35f + Mathf.Sin(Time.unscaledTime * 0.8f + i) * 12f;
                cats[i].transform.localRotation = Quaternion.Euler(0f, yaw, 0f);
            }
        }

        // Where slot's cell sits in the texture (0..1, y up), for GUI.DrawTextureWithTexCoords
        public static Rect CellUV(int slot)
        {
            int col = slot % Columns, row = slot / Columns;
            return new Rect(col / (float)Columns, row == 0 ? 0.5f : 0f, 1f / Columns, 0.5f);
        }
    }
}
