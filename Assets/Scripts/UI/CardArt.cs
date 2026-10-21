using System.Collections.Generic;
using UnityEngine;
using Friendslop.Game;

namespace Friendslop.UI
{
    // Card pictures for the shop: each upgrade's little 3D model (UpgradeModels) photographed once
    // by a hidden camera into a texture with a transparent background, then cached. The photo
    // studio sits far from everything else so nothing else ends up in the shot.
    public static class CardArt
    {
        const int Width = 320, Height = 220;
        static readonly Vector3 Studio = new Vector3(5000f, 5000f, 5000f);

        static readonly Dictionary<UpgradeType, RenderTexture> cache = new();
        static UnityEngine.Camera camera;
        static Light keyLight, fillLight;

        // The picture if it's ready (call Prepare from Update first), else null
        public static Texture Get(UpgradeType type) =>
            cache.TryGetValue(type, out var rt) && rt != null && rt.IsCreated() ? rt : null;

        // Renders any missing pictures. Call from Update, not OnGUI (rendering mid-GUI upsets it).
        public static void Prepare(IEnumerable<UpgradeType> types)
        {
            foreach (var type in types)
            {
                if (Get(type) != null) continue;
                EnsureStudio();
                cache[type] = Render(type);
            }
        }

        static void EnsureStudio()
        {
            if (camera != null) return;
            var go = new GameObject("CardArtCamera");
            Object.DontDestroyOnLoad(go);
            go.transform.position = Studio + new Vector3(0f, 0.12f, -0.95f);
            go.transform.LookAt(Studio);
            camera = go.AddComponent<UnityEngine.Camera>();
            camera.enabled = false; // only renders when asked
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0f, 0f, 0f, 0f);
            camera.fieldOfView = 30f;
            camera.nearClipPlane = 0.05f;
            camera.farClipPlane = 4f; // sees only the studio

            keyLight = new GameObject("CardKeyLight").AddComponent<Light>();
            keyLight.transform.SetParent(go.transform, false);
            keyLight.transform.position = Studio + new Vector3(0.6f, 0.8f, -0.8f);
            keyLight.type = LightType.Point;
            keyLight.range = 3f;
            keyLight.intensity = 2.2f;

            fillLight = new GameObject("CardFillLight").AddComponent<Light>();
            fillLight.transform.SetParent(go.transform, false);
            fillLight.transform.position = Studio + new Vector3(-0.7f, 0.1f, -0.6f);
            fillLight.type = LightType.Point;
            fillLight.color = new Color(0.75f, 0.85f, 1f);
            fillLight.range = 3f;
            fillLight.intensity = 1.2f;
        }

        static RenderTexture Render(UpgradeType type)
        {
            var rt = new RenderTexture(Width, Height, 16, RenderTextureFormat.ARGB32) { antiAliasing = 4, name = $"CardArt_{type}" };
            rt.Create();

            var model = Player.UpgradeModels.Build(type);
            model.transform.position = Studio;
            model.transform.rotation = Quaternion.Euler(12f, -30f, 0f); // three-quarter view
            model.transform.localScale = Vector3.one * 1.25f;
            foreach (var r in model.GetComponentsInChildren<Renderer>())
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            camera.targetTexture = rt;
            camera.Render();
            camera.targetTexture = null;
            Object.DestroyImmediate(model);
            return rt;
        }
    }
}
