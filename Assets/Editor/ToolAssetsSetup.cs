using UnityEditor;
using UnityEngine;
using Friendslop.Player;

// Points Resources/ToolAssets at the downloaded tool pack (WeaponsAndPropsAssetPack_NAS), so the
// held shovel and the Bat power-up can load its models at runtime (and builds include them).
// Runs by itself when the editor loads, like ShopAssetsSetup; rerun from the menu after moving
// or re-importing the pack.
public static class ToolAssetsSetup
{
    const string AssetPath = "Assets/Resources/" + ToolModels.AssetName + ".asset";
    const string Pack = "Assets/WeaponsAndPropsAssetPack_NAS/";
    const string ShovelPath = Pack + "Prefabs/Tools/MetalShovel.prefab";
    const string BatPath = Pack + "Prefabs/Bats/WoodenBatHandleOrange.prefab";
    const string PalettePath = Pack + "Textures/GradientPalette.png";
    const string PickaxePath = Pack + "Prefabs/Tools/MetalPickaxe.prefab";
    const string HammerPath = Pack + "Prefabs/Tools/MetalHammer.prefab";
    const string BagPath = Pack + "Prefabs/Containers/Bag(Closed).prefab";
    const string GolfClubPath = Pack + "Prefabs/Bats/GolfBatHandleBlack.prefab";
    const string SwordPath = Pack + "Prefabs/Weapons/KatanaHandleRed.prefab";

    [InitializeOnLoadMethod]
    static void AutoCreate()
    {
        EditorApplication.delayCall += () =>
        {
            if (!System.IO.File.Exists(ShovelPath)) return; // no pack: the procedural shovel is used
            var existing = AssetDatabase.LoadAssetAtPath<ToolAssets>(AssetPath);
            // Also when a newer version of this script links more of the pack than the asset has
            if (existing == null || !existing.HasShovel || existing.pickaxe == null || existing.sword == null) Build(log: false);
        };
    }

    [MenuItem("Friendslop/Rebuild Tool Assets")]
    public static void Rebuild() => Build(log: true);

    static void Build(bool log)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");

        var existing = AssetDatabase.LoadAssetAtPath<ToolAssets>(AssetPath);
        var a = existing != null ? existing : ScriptableObject.CreateInstance<ToolAssets>();
        a.shovel = AssetDatabase.LoadAssetAtPath<GameObject>(ShovelPath);
        a.bat = AssetDatabase.LoadAssetAtPath<GameObject>(BatPath);
        a.palette = AssetDatabase.LoadAssetAtPath<Texture2D>(PalettePath);
        a.pickaxe = AssetDatabase.LoadAssetAtPath<GameObject>(PickaxePath);
        a.hammer = AssetDatabase.LoadAssetAtPath<GameObject>(HammerPath);
        a.bag = AssetDatabase.LoadAssetAtPath<GameObject>(BagPath);
        MakeReadable(a.shovel);
        MakeReadable(a.bat);
        a.golfClub = AssetDatabase.LoadAssetAtPath<GameObject>(GolfClubPath);
        a.sword = AssetDatabase.LoadAssetAtPath<GameObject>(SwordPath);
        MakeReadable(a.pickaxe);
        MakeReadable(a.hammer);
        MakeReadable(a.golfClub);
        MakeReadable(a.sword);

        if (existing == null) AssetDatabase.CreateAsset(a, AssetPath);
        else EditorUtility.SetDirty(a);
        AssetDatabase.SaveAssets();

        string msg = a.HasShovel
            ? $"Tool models linked (shovel{(a.HasBat ? ", bat" : ", no bat")})"
            : "Tool pack incomplete; the procedural shovel is used";
        if (log) EditorUtility.DisplayDialog("Friendslop", msg, "OK");
        Debug.Log($"[Friendslop] {msg} ({AssetPath})");
    }

    // ToolModels reads the meshes at runtime to re-orient them, which needs Read/Write on
    static void MakeReadable(GameObject model)
    {
        if (model == null) return;
        foreach (var mf in model.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.sharedMesh == null) continue;
            var importer = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(mf.sharedMesh)) as ModelImporter;
            if (importer == null || importer.isReadable) continue;
            importer.isReadable = true;
            importer.SaveAndReimport();
        }
    }
}
