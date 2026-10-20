using UnityEditor;
using UnityEditor.Build;
using UnityEngine;

// Uses Assets/Art/AppIcon.png (heroic tabby) as the game's default icon, which Windows
// builds use for the .exe and the taskbar. Runs once when no icon is set.
public static class AppIconSetup
{
    const string IconPath = "Assets/Art/AppIcon.png";

    [InitializeOnLoadMethod]
    static void AutoApply()
    {
        EditorApplication.delayCall += () =>
        {
            var current = PlayerSettings.GetIcons(NamedBuildTarget.Unknown, IconKind.Any);
            bool unset = current == null || current.Length == 0 || current[0] == null;
            if (unset && System.IO.File.Exists(IconPath)) Apply();
        };
    }

    [MenuItem("Friendslop/Apply App Icon")]
    public static void Apply()
    {
        var importer = AssetImporter.GetAtPath(IconPath) as TextureImporter;
        if (importer != null && (!importer.alphaIsTransparency || importer.mipmapEnabled))
        {
            importer.alphaIsTransparency = true;
            importer.mipmapEnabled = false;
            importer.SaveAndReimport();
        }

        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(IconPath);
        if (icon == null)
        {
            Debug.LogError($"[Friendslop] App icon not found at {IconPath}");
            return;
        }

        PlayerSettings.SetIcons(NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        AssetDatabase.SaveAssets();
        Debug.Log("[Friendslop] App icon set. Rebuild to see it on the .exe.");
    }
}
