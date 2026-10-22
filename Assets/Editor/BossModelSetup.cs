using System.Linq;
using UnityEditor;
using UnityEngine;
using Friendslop.Player;

// Builds Assets/Resources/BossModels/Gorilla.prefab (BossType.modelResource) from the GAMWILL
// "Bionic Cartoon Zombie Gorilla" pack (Hugo), with ModelLocomotion wired to its idle and run
// clips. The natural colors are applied at runtime (BossSkins), so the pack stays untouched.
// Without this prefab the Gorilla boss uses its blocky body.
public static class BossModelSetup
{
    const string PackFolder = "Assets/GAMWILL Character Pack Monster  Bionic Cartoon Zombie Gorilla";
    const string GorillaPrefabPath = PackFolder + "/Prefab/HUGO_T_Pose.prefab";
    const string IdleClipPath = PackFolder + "/Animation/Idle_1.fbx";
    const string RunClipPath = PackFolder + "/Animation/Run.fbx";
    const string OutputFolder = "Assets/Resources/BossModels";
    const string OutputPath = OutputFolder + "/Gorilla.prefab";

    public static bool PackImported => System.IO.File.Exists(GorillaPrefabPath);

    [InitializeOnLoadMethod]
    static void AutoCreate()
    {
        // Once after the pack is imported, as long as the boss model hasn't been made yet
        EditorApplication.delayCall += () =>
        {
            if (!System.IO.File.Exists(OutputPath) && System.IO.File.Exists(GorillaPrefabPath))
                SetupBossModels();
        };
    }

    [MenuItem("Friendslop/Setup Boss Models")]
    public static void SetupBossModels()
    {
        var gorilla = AssetDatabase.LoadAssetAtPath<GameObject>(GorillaPrefabPath);
        if (gorilla == null)
        {
            Debug.LogError($"[Friendslop] Gorilla prefab not found at {GorillaPrefabPath}");
            return;
        }

        var idle = FirstClip(IdleClipPath);
        var run = FirstClip(RunClipPath);

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(gorilla);
        PrefabUtility.UnpackPrefabInstance(instance, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
        var locomotion = instance.GetComponent<ModelLocomotion>();
        if (locomotion == null) locomotion = instance.AddComponent<ModelLocomotion>();
        locomotion.idleClip = idle;
        locomotion.walkClip = run;
        locomotion.walkClipSpeed = 5f; // a run cycle, not a walk: it matches a faster ground speed

        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(OutputFolder))
            AssetDatabase.CreateFolder("Assets/Resources", "BossModels");

        PrefabUtility.SaveAsPrefabAsset(instance, OutputPath);
        Object.DestroyImmediate(instance);
        AssetDatabase.SaveAssets();

        Debug.Log($"[Friendslop] Boss model created at {OutputPath} (idle: {(idle ? idle.name : "missing")}, run: {(run ? run.name : "missing")})");
    }

    static AnimationClip FirstClip(string fbxPath)
    {
        return AssetDatabase.LoadAllAssetsAtPath(fbxPath)
            .OfType<AnimationClip>()
            .FirstOrDefault(c => !c.name.StartsWith("__preview__"));
    }
}
