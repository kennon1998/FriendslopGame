using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Friendslop.UI;

// Creates Assets/Scenes/MainMenu.unity (camera, light and one MainMenu object; MainMenu builds
// everything else at runtime) and puts the scenes in Build Settings: MainMenu = 0, SpleefArena = 1.
// Runs by itself when the editor loads if the scene is missing, like MaterialTemplates;
// rerun from the menu to rebuild it.
public static class MainMenuSetup
{
    public const string MenuScenePath = "Assets/Scenes/MainMenu.unity";
    public const string ArenaScenePath = "Assets/Scenes/SpleefArena.unity";

    [InitializeOnLoadMethod]
    static void AutoCreate()
    {
        EditorApplication.delayCall += () =>
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) return;
            if (!System.IO.File.Exists(MenuScenePath)) Build(log: false);
            else if (!BuildSettingsCorrect()) ApplyBuildSettings();
        };
    }

    [MenuItem("Friendslop/Setup Main Menu Scene")]
    public static void Rebuild() => Build(log: true);

    static void Build(bool log)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Scenes"))
            AssetDatabase.CreateFolder("Assets", "Scenes");

        // Built additively so whatever scene is open stays open and untouched
        var previous = SceneManager.GetActiveScene();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
        SceneManager.SetActiveScene(scene);

        var light = new GameObject("Directional Light").AddComponent<Light>();
        light.type = LightType.Directional;
        light.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
        light.intensity = 1.2f;
        light.color = new Color(1f, 0.95f, 0.85f);
        light.shadows = LightShadows.Soft;

        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0.2f, 0.6f, 0.9f);
        cam.fieldOfView = 50f;
        camGo.AddComponent<AudioListener>();
        camGo.transform.position = new Vector3(0f, 9f, -24f);
        camGo.transform.LookAt(new Vector3(0f, -3f, 0f));

        var menu = new GameObject("MainMenu");
        menu.AddComponent<MainMenu>();
        menu.AddComponent<MenuBackdrop>();

        EditorSceneManager.SaveScene(scene, MenuScenePath);
        if (previous.IsValid()) SceneManager.SetActiveScene(previous);
        EditorSceneManager.CloseScene(scene, true);

        ApplyBuildSettings();
        AssetDatabase.SaveAssets();

        string msg = $"Main menu scene created at {MenuScenePath}; Build Settings: MainMenu (0), SpleefArena (1)";
        Debug.Log($"[Friendslop] {msg}");
        if (log) EditorUtility.DisplayDialog("Friendslop", msg, "OK");
    }

    // MainMenu first so the built game opens on it; the arena second (NGO needs it listed too)
    public static void ApplyBuildSettings()
    {
        var scenes = new System.Collections.Generic.List<EditorBuildSettingsScene>();
        if (System.IO.File.Exists(MenuScenePath)) scenes.Add(new EditorBuildSettingsScene(MenuScenePath, true));
        scenes.Add(new EditorBuildSettingsScene(ArenaScenePath, true));
        EditorBuildSettings.scenes = scenes.ToArray();
    }

    static bool BuildSettingsCorrect()
    {
        var s = EditorBuildSettings.scenes;
        return s.Length == 2 && s[0].path == MenuScenePath && s[1].path == ArenaScenePath && s[0].enabled && s[1].enabled;
    }
}
