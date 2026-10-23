using UnityEngine;
using Friendslop.Common;
using TMPro;
using Friendslop.Player;

namespace Friendslop.UI
{
    // Ollie's Shovels: the cafe props repainted in the shop's own colors, plus our own decor: a sign
    // across the front of the counter, a rack of our cartoon shovels, and crates of arena blocks.
    public partial class ShopStage
    {
        [Header("Shop colors")]
        public Color counterPaint = new Color(0.78f, 0.22f, 0.18f);   // red
        public Color furniturePaint = new Color(0.95f, 0.72f, 0.22f); // mustard: table, chairs
        public Color shelfPaint = new Color(0.2f, 0.28f, 0.5f);       // navy
        public Color wallPaint = new Color(0.8f, 0.9f, 0.97f);        // pale sky blue
        public Color trimPaint = new Color(0.16f, 0.22f, 0.42f);      // navy
        public Color signText = new Color(1f, 0.82f, 0.25f);

        static readonly Color CrateWood = new Color(0.66f, 0.46f, 0.25f);

        // Multiplies a prop's own textures by `paint` (instanced materials, so the asset is untouched)
        private static void Paint(Transform prop, Color paint)
        {
            if (prop == null) return;
            foreach (var r in prop.GetComponentsInChildren<Renderer>())
            {
                var mats = r.materials;
                foreach (var m in mats)
                    if (m.HasProperty("_Color")) m.color = paint;
                r.materials = mats;
            }
        }

        // "OLLIE'S SHOVELS" on a navy board across the front of the counter, facing the camera
        private void BuildCounterSign(float frontZ, float width)
        {
            float h = Mathf.Clamp(counterTop * 0.32f, 0.22f, 0.4f);
            var board = ProceduralPrimitives.Part(room, PrimitiveType.Cube, trimPaint, ProceduralPrimitives.Look.Plain,
                new Vector3(0f, counterTop * 0.6f, frontZ - 0.03f), Vector3.zero, new Vector3(width, h, 0.04f), shadows: true);
            board.name = "CounterSign";
            ProceduralPrimitives.Part(room, PrimitiveType.Cube, signText, ProceduralPrimitives.Look.Plain,
                new Vector3(0f, counterTop * 0.6f, frontZ - 0.02f), Vector3.zero, new Vector3(width + 0.06f, h + 0.06f, 0.02f));
            Label("CounterSignText", "OLLIE'S SHOVELS", new Vector3(0f, counterTop * 0.6f, frontZ - 0.06f),
                new Vector2(width * 0.92f, h * 0.9f), signText, Quaternion.identity).textWrappingMode = TextWrappingModes.NoWrap;
        }

        // A wall rack of our cartoon shovels, one of each type, standing blade-down, in rising tiers
        private void BuildShovelRack(Vector3 at)
        {
            var rack = new GameObject("ShovelRack").transform;
            rack.SetParent(room, false);
            rack.localPosition = at;
            rack.localRotation = Quaternion.Euler(0f, 90f, 0f); // along the left wall, facing into the room
            var wood = new Color(0.45f, 0.28f, 0.16f);
            foreach (float y in new[] { 1.1f, 2.1f })
                ProceduralPrimitives.Part(rack, PrimitiveType.Cube, wood, ProceduralPrimitives.Look.Plain,
                    new Vector3(0f, y, -0.05f), Vector3.zero, new Vector3(2.2f, 0.12f, 0.08f), shadows: true);

            var types = Resources.LoadAll<ShovelType>("ShovelTypes");
            System.Array.Sort(types, (a, b) => string.CompareOrdinal(a.name, b.name));
            for (int i = 0; i < types.Length && i < 5; i++)
            {
                var holder = new GameObject($"RackShovel_{types[i].name}").transform;
                holder.SetParent(rack, false);
                holder.localPosition = new Vector3(-0.8f + i * 0.4f, 1.18f, 0.12f);
                holder.localRotation = Quaternion.Euler(90f + (i % 2 == 0 ? 4f : -4f), 0f, 0f); // blade down, a little lean
                holder.localScale = Vector3.one * 1.5f;
                var shovel = ShovelMeshBuilder.Build(holder, types[i], castShadows: true);
                var tier = ToolModels.TierMaterial(i + 1); // Stone, Iron, Gold, Diamond, Netherite
                foreach (var r in shovel.GetComponentsInChildren<Renderer>(true))
                    if (r.name == ShovelMeshBuilder.BladeTipName) r.sharedMaterial = tier;
            }
        }

        // Text on a flat surface facing the camera (room -Z side), in the shop's font
        private TextMeshPro Label(string name, string words, Vector3 at, Vector2 size, Color color, Quaternion rotation)
        {
            var go = new GameObject(name);
            go.transform.SetParent(room, false);
            go.transform.localPosition = at;
            go.transform.localRotation = rotation;
            var text = go.AddComponent<TextMeshPro>();
            var font = Resources.Load<TMP_FontAsset>("Fonts & Materials/Bangers SDF");
            if (font != null) text.font = font;
            text.text = words;
            text.alignment = TextAlignmentOptions.Center;
            text.color = color;
            text.rectTransform.sizeDelta = size;
            text.enableAutoSizing = true;
            text.fontSizeMin = 0.3f;
            text.fontSizeMax = 20f;
            return text;
        }

        // Our chalkboard on the back wall, instead of the cafe's coffee menu
        private void BuildChalkboard(Vector3 at)
        {
            var frame = new Color(0.45f, 0.28f, 0.16f);
            ProceduralPrimitives.Part(room, PrimitiveType.Cube, frame, ProceduralPrimitives.Look.Plain,
                at, Vector3.zero, new Vector3(1.9f, 1.05f, 0.05f), shadows: true).name = "Chalkboard";
            ProceduralPrimitives.Part(room, PrimitiveType.Cube, new Color(0.13f, 0.22f, 0.17f), ProceduralPrimitives.Look.Plain,
                at + new Vector3(0f, 0f, -0.03f), Vector3.zero, new Vector3(1.75f, 0.9f, 0.02f));
            var chalk = new Color(0.95f, 0.95f, 0.88f);
            Label("ChalkTitle", "DIG DEALS", at + new Vector3(0f, 0.22f, -0.05f), new Vector2(1.5f, 0.32f), signText, Quaternion.identity);
            Label("ChalkLine", "Ollie's shovels dig the floor out\nfrom under your friends!", at + new Vector3(0f, -0.15f, -0.05f), new Vector2(1.6f, 0.42f), chalk, Quaternion.identity);
        }

        // A welcome mat in front of the counter, instead of the cafe's coffee rug
        private void BuildRug(Vector3 at)
        {
            ProceduralPrimitives.Part(room, PrimitiveType.Cube, counterPaint * 0.85f, ProceduralPrimitives.Look.Plain,
                at + Vector3.up * 0.01f, Vector3.zero, new Vector3(1.9f, 0.02f, 1f)).name = "Rug";
            ProceduralPrimitives.Part(room, PrimitiveType.Cube, signText, ProceduralPrimitives.Look.Plain,
                at + Vector3.up * 0.009f, Vector3.zero, new Vector3(2.02f, 0.016f, 1.12f));
            Label("RugText", "WIPE YOUR PAWS", at + Vector3.up * 0.025f, new Vector2(1.7f, 0.5f), signText, Quaternion.Euler(90f, 0f, 0f));
        }

        // A mound of dirt with one of our shovels stuck in it (on the back table, instead of the coffee machine)
        private void BuildDirtPile(Vector3 at)
        {
            var dirt = new Color(0.4f, 0.26f, 0.15f);
            ProceduralPrimitives.Part(room, PrimitiveType.Sphere, dirt, ProceduralPrimitives.Look.Plain,
                at, Vector3.zero, new Vector3(0.9f, 0.45f, 0.7f), shadows: true).name = "DirtPile";
            ProceduralPrimitives.Part(room, PrimitiveType.Sphere, dirt * 1.15f, ProceduralPrimitives.Look.Plain,
                at + new Vector3(0.25f, 0.05f, -0.1f), Vector3.zero, new Vector3(0.45f, 0.3f, 0.4f), shadows: true);
            var types = Resources.LoadAll<ShovelType>("ShovelTypes");
            if (types.Length == 0) return;
            var holder = new GameObject("PileShovel").transform;
            holder.SetParent(room, false);
            holder.localPosition = at + new Vector3(-0.1f, 0.85f, 0f);
            holder.localRotation = Quaternion.Euler(105f, 20f, 0f); // blade down into the dirt, leaning back
            holder.localScale = Vector3.one * 1.2f;
            ShovelMeshBuilder.Build(holder, types[0], castShadows: true);
        }

        // A wooden crate with slats; `blocks` fills it with little arena blocks peeking over the top
        private void BuildCrate(Vector3 at, float size, float yaw, bool blocks)
        {
            var crate = new GameObject("Crate").transform;
            crate.SetParent(room, false);
            crate.localPosition = at;
            crate.localRotation = Quaternion.Euler(0f, yaw, 0f);
            ProceduralPrimitives.Part(crate, PrimitiveType.Cube, CrateWood, ProceduralPrimitives.Look.Plain,
                new Vector3(0f, size / 2f, 0f), Vector3.zero, Vector3.one * size, shadows: true);
            var slat = CrateWood * 0.72f;
            for (int k = 0; k < 4; k++) // a dark band around each side, top and bottom
            {
                var rot = Quaternion.Euler(0f, k * 90f, 0f);
                foreach (float y in new[] { 0.12f, 0.88f })
                    ProceduralPrimitives.Part(crate, PrimitiveType.Cube, slat, ProceduralPrimitives.Look.Plain,
                        rot * new Vector3(0f, 0f, -size / 2f - 0.005f) + Vector3.up * size * y, new Vector3(0f, k * 90f, 0f),
                        new Vector3(size * 1.01f, size * 0.12f, 0.02f));
                ProceduralPrimitives.Part(crate, PrimitiveType.Cube, slat, ProceduralPrimitives.Look.Plain,
                    rot * new Vector3(0f, 0f, -size / 2f - 0.005f) + Vector3.up * size * 0.5f, new Vector3(0f, k * 90f, 45f),
                    new Vector3(size * 1.25f, size * 0.1f, 0.02f));
            }
            if (!blocks) return;
            Color[] colors = { new Color(0.4f, 0.75f, 0.35f), new Color(0.95f, 0.75f, 0.25f), new Color(0.35f, 0.6f, 0.9f),
                               new Color(0.85f, 0.35f, 0.3f), new Color(0.7f, 0.45f, 0.85f), new Color(0.95f, 0.95f, 0.9f) };
            for (int i = 0; i < 6; i++)
            {
                float bx = ((i % 3) - 1) * size * 0.3f, bz = (i / 3 - 0.5f) * size * 0.35f;
                ProceduralPrimitives.Part(crate, PrimitiveType.Cube, colors[i], ProceduralPrimitives.Look.Plain,
                    new Vector3(bx, size * (0.98f + 0.04f * (i % 2)), bz), new Vector3(0f, i * 23f, i % 2 == 0 ? 8f : -6f),
                    Vector3.one * size * 0.26f, shadows: true);
            }
        }
    }
}
