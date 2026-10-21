using UnityEditor;
using UnityEngine;
using Friendslop.UI;

// Points Resources/ShopAssets at the downloaded dog and cafe packs, so the 3D shop can load
// them at runtime (and builds include them). Runs by itself when the editor loads, like
// MaterialTemplates; rerun from the menu after moving or re-importing the packs.
public static class ShopAssetsSetup
{
    const string AssetPath = "Assets/Resources/ShopAssets.asset";
    const string Dog = "Assets/RSG_DogsPack/HDRP/";
    const string Cafe = "Assets/Mnostva Art/FREE_Interiors_2/Prefabs/";

    [InitializeOnLoadMethod]
    static void AutoCreate()
    {
        EditorApplication.delayCall += () =>
        {
            bool packsThere = System.IO.File.Exists(Dog + "Prefabs/P_GermanShepherd.prefab") ||
                              System.IO.File.Exists(Cafe + "Cafe_Cabinet_1.prefab");
            if (!packsThere) return; // nothing to point at; the shop uses its 2D fallback
            var existing = AssetDatabase.LoadAssetAtPath<ShopAssets>(AssetPath);
            if (existing == null || !existing.HasShop) Build(log: false);
        };
    }

    [MenuItem("Friendslop/Rebuild Shop Assets")]
    public static void Rebuild() => Build(log: true);

    static void Build(bool log)
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");

        var existing = AssetDatabase.LoadAssetAtPath<ShopAssets>(AssetPath);
        var a = existing != null ? existing : ScriptableObject.CreateInstance<ShopAssets>();

        a.dog = Load<GameObject>(Dog + "Prefabs/P_GermanShepherd.prefab");
        a.dogAlbedo = Load<Texture2D>(Dog + "Textures/T_GermanShepherd_B.png");
        a.dogNormal = Load<Texture2D>(Dog + "Textures/T_GermanShepherd_N.png");
        a.dogAnimator = Load<RuntimeAnimatorController>(Dog + "Animations/AC_Dogs_Type_01.controller");

        a.counterLeft = Load<GameObject>(Cafe + "Cafe_Cabinet_1.prefab");
        a.counterRight = Load<GameObject>(Cafe + "Cafe_Cabinet_2.prefab");
        a.register = Load<GameObject>(Cafe + "Cafe_Cafe_Cash_Register_1.prefab");
        a.coffeeMachine = Load<GameObject>(Cafe + "Cafe_Coffee_Machine_1.prefab");
        a.table = Load<GameObject>(Cafe + "Cafe_Table_1.prefab");
        a.chair = Load<GameObject>(Cafe + "Cafe_Chair_1.prefab");
        a.floorShelf = Load<GameObject>(Cafe + "Cafe_Shelf_1.prefab");
        a.wallShelf = Load<GameObject>(Cafe + "Cafe_Shelf_with_hooks_1.prefab");
        a.menuBoard = Load<GameObject>(Cafe + "Cafe_Board_1.prefab");
        a.wallSign = Load<GameObject>(Cafe + "Cafe_Coffee_Bean_Sign_1.prefab");
        a.plant = Load<GameObject>(Cafe + "Cafe_Plant_1.prefab");
        a.carpet = Load<GameObject>(Cafe + "Cafe_Carpet_1.prefab");
        a.cookieStand = Load<GameObject>(Cafe + "Cafe_Cookie_Stand_1.prefab");
        a.cupStand = Load<GameObject>(Cafe + "Cafe_Cup_Stand_1.prefab");
        a.clutter = new[]
        {
            Load<GameObject>(Cafe + "Cafe_Coffee_Bag_1.prefab"),
            Load<GameObject>(Cafe + "Cafe_Coffee_Bag_2.prefab"),
            Load<GameObject>(Cafe + "Cafe_Coffee_Bag_3.prefab"),
            Load<GameObject>(Cafe + "Cafe_Cup_1.prefab"),
            Load<GameObject>(Cafe + "Cafe_Cup_3.prefab"),
            Load<GameObject>(Cafe + "Cafe_Bottle_with_Coffee_1.prefab"),
            Load<GameObject>(Cafe + "Cafe_Coffee_Cup_To_Go_1.prefab"),
            Load<GameObject>(Cafe + "Cafe_Chemex_with_Coffee_1.prefab"),
        };

        if (existing == null) AssetDatabase.CreateAsset(a, AssetPath);
        else EditorUtility.SetDirty(a);
        AssetDatabase.SaveAssets();

        string msg = a.HasShop ? "3D shop assets linked" : "3D shop assets incomplete (dog or cafe pack missing); the shop uses its 2D screen";
        if (log) EditorUtility.DisplayDialog("Friendslop", msg, "OK");
        Debug.Log($"[Friendslop] {msg} ({AssetPath})");
    }

    static T Load<T>(string path) where T : Object
    {
        var asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null) Debug.LogWarning($"[Friendslop] Shop asset not found: {path}");
        return asset;
    }
}
