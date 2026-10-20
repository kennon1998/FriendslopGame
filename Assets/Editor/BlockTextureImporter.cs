using UnityEditor;

// Import settings for Assets/Resources/BlockTextures:
//   <nn>_<Name>_albedo.*  -> color texture, capped at 1024
//   <nn>_<Name>_normal.*  -> normal map (OpenGL / "NormalGL" convention, which Unity uses)
public class BlockTextureImporter : AssetPostprocessor
{
    const string Folder = "Assets/Resources/BlockTextures/";

    void OnPreprocessTexture()
    {
        if (!assetPath.StartsWith(Folder)) return;

        var importer = (TextureImporter)assetImporter;
        importer.maxTextureSize = 1024;
        importer.mipmapEnabled = true;
        importer.anisoLevel = 4;

        if (System.IO.Path.GetFileNameWithoutExtension(assetPath).EndsWith("_normal"))
            importer.textureType = TextureImporterType.NormalMap;
    }
}
