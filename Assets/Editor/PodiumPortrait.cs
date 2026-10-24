using System.IO;
using Friendslop.Game;
using Friendslop.UI;
using Unity.Collections;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Renders the end-of-match podium (with three sample cats) to Builds/podium.png, so the set can
// be checked without playing a whole match. Built in a hidden preview scene; nothing is added to
// the open scene. Menu: Friendslop > Podium Portrait, or write "podium" to
// Builds/build-request.txt (BuildRequestWatcher).
public static class PodiumPortrait
{
    [MenuItem("Friendslop/Podium Portrait")]
    public static void RenderMenu() => Render();

    public static bool Render()
    {
        var scene = EditorSceneManager.NewPreviewScene();
        var rt = new RenderTexture(1600, 900, 24) { antiAliasing = 4 };
        try
        {
            var go = new GameObject("PodiumPreview");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go, scene);
            var podium = go.AddComponent<PodiumScreen>();
            var sample = new[]
            {
                new PlayerEntry { clientId = 1, name = new FixedString128Bytes("Winner"), color = 0, score = 6, kills = 9 },
                new PlayerEntry { clientId = 2, name = new FixedString128Bytes("Second"), color = 3, score = 3, kills = 4 },
                new PlayerEntry { clientId = 3, name = new FixedString128Bytes("Third"), color = 5, score = 1, kills = 2 },
            };
            var cam = podium.BuildForPreview(sample);
            if (cam == null) { Debug.LogWarning("[Friendslop] Podium Portrait: no camera"); return false; }
            cam.scene = scene;
            cam.targetTexture = rt;
            cam.Render();

            var prev = RenderTexture.active;
            RenderTexture.active = rt;
            var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
            tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
            tex.Apply();
            RenderTexture.active = prev;
            Directory.CreateDirectory("Builds");
            File.WriteAllBytes("Builds/podium.png", tex.EncodeToPNG());
            Object.DestroyImmediate(tex);
            Debug.Log("[Friendslop] Podium Portrait written to Builds/podium.png");
            return true;
        }
        finally
        {
            Object.DestroyImmediate(rt);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }
}
