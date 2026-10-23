using System.IO;
using Friendslop.Player;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// Renders close-ups of a freshly built cat (front and three-quarter) to Builds/portrait-*.png,
// so the face can be checked without entering Play mode. Builds the cat in a hidden preview
// scene; nothing is added to the open scene. Menu: Friendslop > Cat Portrait, or write
// "portrait" to Builds/build-request.txt (BuildRequestWatcher).
public static class CatPortrait
{
    [MenuItem("Friendslop/Cat Portrait")]
    public static void RenderMenu() => Render();

    public static bool Render()
    {
        var types = Resources.LoadAll<ShovelType>("ShovelTypes");
        if (types.Length == 0) { Debug.LogWarning("[Friendslop] Cat Portrait: no ShovelType assets"); return false; }

        var scene = EditorSceneManager.NewPreviewScene();
        var rt = new RenderTexture(768, 768, 24) { antiAliasing = 4 };
        try
        {
            var root = new GameObject("PortraitCat");
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, scene);
            var gen = root.AddComponent<ShovelModelGenerator>();
            gen.shovelType = types[0];
            gen.customModelTint = new Color(1f, 0.62f, 0.3f); // a ginger cat
            gen.BuildModel();
            if (gen.ModelRoot == null) { Debug.LogWarning("[Friendslop] Cat Portrait: no model built"); return false; }

            var light = new GameObject("Light").AddComponent<Light>();
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(light.gameObject, scene);
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            light.transform.rotation = Quaternion.Euler(35f, 160f, 0f);

            var cam = new GameObject("Camera").AddComponent<UnityEngine.Camera>();
            UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(cam.gameObject, scene);
            cam.scene = scene;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.55f, 0.75f, 0.95f);
            cam.fieldOfView = 22f;
            cam.nearClipPlane = 0.01f;
            cam.targetTexture = rt;

            var face = FindDeep(gen.ModelRoot, "Mouth") ?? FindDeep(gen.ModelRoot, "Face") ?? gen.ModelRoot;
            var target = face.position + Vector3.up * 0.08f;
            Directory.CreateDirectory("Builds");
            Shoot(cam, rt, target, Quaternion.Euler(8f, 180f, 0f), 1.4f, "Builds/portrait-front.png");
            Shoot(cam, rt, target, Quaternion.Euler(10f, 215f, 0f), 1.6f, "Builds/portrait-side.png");
            Shoot(cam, rt, target + Vector3.down * 0.15f, Quaternion.Euler(6f, 200f, 0f), 3.2f, "Builds/portrait-body.png");
            Shoot(cam, rt, target, Quaternion.Euler(0f, 270f, 0f), 2.2f, "Builds/portrait-profile.png");
            Debug.Log("[Friendslop] Cat Portrait written to Builds/portrait-*.png");
            return true;
        }
        finally
        {
            Object.DestroyImmediate(rt);
            EditorSceneManager.ClosePreviewScene(scene);
        }
    }

    // Camera `distance` back from `target`, looking along `look` (yaw 180 = facing the cat's front)
    private static void Shoot(UnityEngine.Camera cam, RenderTexture rt, Vector3 target, Quaternion look, float distance, string path)
    {
        var dir = look * Vector3.forward;
        cam.transform.SetPositionAndRotation(target - dir * distance, Quaternion.LookRotation(dir));
        cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGB24, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
    }

    private static Transform FindDeep(Transform t, string name)
    {
        if (t.name == name) return t;
        foreach (Transform c in t)
        {
            var f = FindDeep(c, name);
            if (f != null) return f;
        }
        return null;
    }
}
