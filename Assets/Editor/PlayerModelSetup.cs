using System.Linq;
using UnityEditor;
using UnityEngine;
using Friendslop.Player;

// Builds Assets/Resources/PlayerModel.prefab (which ShovelModelGenerator picks up at runtime)
// from the Ladymito Free_cat asset, with ModelLocomotion wired to its idle and walk clips.
public static class PlayerModelSetup
{
    const string CatPrefabPath = "Assets/Ladymito/Free_cat/Prefabs/cat.prefab";
    const string CatModelPath = "Assets/Ladymito/Free_cat/Models/cat.fbx";
    const string OutputPath = "Assets/Resources/PlayerModel.prefab";

    [InitializeOnLoadMethod]
    static void AutoCreate()
    {
        // Run once after import, as long as the cat exists and no player model has been made yet
        EditorApplication.delayCall += () =>
        {
            if (!System.IO.File.Exists(OutputPath) && System.IO.File.Exists(CatPrefabPath))
                UseCatAsPlayerModel();
        };
    }

    [MenuItem("Friendslop/Use Cat As Player Model")]
    public static void UseCatAsPlayerModel()
    {
        var catPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(CatPrefabPath);
        if (catPrefab == null)
        {
            Debug.LogError($"[Friendslop] Cat prefab not found at {CatPrefabPath}");
            return;
        }

        var clips = AssetDatabase.LoadAllAssetsAtPath(CatModelPath)
            .OfType<AnimationClip>()
            .Where(c => !c.name.StartsWith("__preview__"))
            .ToArray();
        var idle = clips.FirstOrDefault(c => c.name.EndsWith("|idle"));
        var walk = clips.FirstOrDefault(c => c.name.EndsWith("|walk"));

        var instance = (GameObject)PrefabUtility.InstantiatePrefab(catPrefab);
        var locomotion = instance.GetComponent<ModelLocomotion>();
        if (locomotion == null) locomotion = instance.AddComponent<ModelLocomotion>();
        locomotion.idleClip = idle;
        locomotion.walkClip = walk;

        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");

        PrefabUtility.SaveAsPrefabAsset(instance, OutputPath);
        Object.DestroyImmediate(instance);
        AssetDatabase.SaveAssets();

        Debug.Log($"[Friendslop] Player model created at {OutputPath} (idle: {(idle ? idle.name : "missing")}, walk: {(walk ? walk.name : "missing")})");
    }
}
