using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Material assets the game copies at runtime. Having them as assets in Resources makes
// builds keep the Standard shader variants they need (normal maps, transparency),
// which builds otherwise strip because no scene material uses them.
public static class MaterialTemplates
{
    const string Folder = "Assets/Resources/Materials";
    public const string BlockPath = Folder + "/BlockTemplate.mat";
    public const string PickupPath = Folder + "/PickupGlass.mat";
    public const string WallPath = Folder + "/WallTemplate.mat";
    public const string GlowPath = Folder + "/GlowTemplate.mat";

    [InitializeOnLoadMethod]
    static void AutoCreate()
    {
        EditorApplication.delayCall += () =>
        {
            var existingBlock = AssetDatabase.LoadAssetAtPath<Material>(BlockPath);
            bool blockNeedsInstancing = existingBlock != null && !existingBlock.enableInstancing;
            if (!System.IO.File.Exists(BlockPath) || !System.IO.File.Exists(PickupPath) || !System.IO.File.Exists(WallPath)
                || !System.IO.File.Exists(GlowPath) || blockNeedsInstancing)
                CreateAll();
        };
    }

    [MenuItem("Friendslop/Rebuild Material Templates")]
    public static void CreateAll()
    {
        if (!AssetDatabase.IsValidFolder("Assets/Resources"))
            AssetDatabase.CreateFolder("Assets", "Resources");
        if (!AssetDatabase.IsValidFolder(Folder))
            AssetDatabase.CreateFolder("Assets/Resources", "Materials");

        var standard = Shader.Find("Standard");

        var block = new Material(standard) { name = "BlockTemplate" };
        block.SetFloat("_Glossiness", 0.1f);
        block.EnableKeyword("_NORMALMAP");
        block.enableInstancing = true; // keeps the instanced shader variants in builds
        Save(block, BlockPath);

        var wall = new Material(standard) { name = "WallTemplate", color = new Color(0.82f, 0.82f, 0.85f) };
        wall.SetFloat("_Glossiness", 0.05f);
        Save(wall, WallPath);

        var pickup = new Material(standard) { name = "PickupGlass" };
        pickup.SetFloat("_Mode", 2f); // Fade
        pickup.SetOverrideTag("RenderType", "Transparent");
        pickup.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
        pickup.SetInt("_DstBlend", (int)BlendMode.OneMinusSrcAlpha);
        pickup.SetInt("_ZWrite", 0);
        pickup.DisableKeyword("_ALPHATEST_ON");
        pickup.EnableKeyword("_ALPHABLEND_ON");
        pickup.DisableKeyword("_ALPHAPREMULTIPLY_ON");
        pickup.EnableKeyword("_EMISSION");
        pickup.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        pickup.renderQueue = (int)RenderQueue.Transparent;
        pickup.color = new Color(0.3f, 0.95f, 1f, 0.35f);
        pickup.SetColor("_EmissionColor", new Color(0.2f, 0.8f, 1f) * 1.5f);
        pickup.SetFloat("_Glossiness", 0.9f);
        Save(pickup, PickupPath);

        // Opaque + emission: keeps the variant the Big Dig shovel glow switches on at runtime
        var glow = new Material(standard) { name = "GlowTemplate" };
        glow.EnableKeyword("_EMISSION");
        glow.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        glow.SetColor("_EmissionColor", new Color(1f, 0.8f, 0.2f) * 3f);
        Save(glow, GlowPath);

        AssetDatabase.SaveAssets();
        Debug.Log("[Friendslop] Material templates created in " + Folder);
    }

    static void Save(Material mat, string path)
    {
        var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (existing != null)
        {
            existing.CopyPropertiesFromMaterial(mat);
            existing.shaderKeywords = mat.shaderKeywords;
            existing.renderQueue = mat.renderQueue;
            existing.enableInstancing = mat.enableInstancing;
            existing.SetOverrideTag("RenderType", mat.GetTag("RenderType", false));
            EditorUtility.SetDirty(existing);
        }
        else
        {
            AssetDatabase.CreateAsset(mat, path);
        }
    }
}
