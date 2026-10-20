using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// DirectX 12 causes a black / flickering editor on this machine (RTX 4070).
// Pin Windows to DirectX 11; the Windows editor uses the first API in this list too.
public static class GraphicsApiSetup
{
    [InitializeOnLoadMethod]
    static void EnsureD3D11()
    {
        EditorApplication.delayCall += () =>
        {
            var apis = PlayerSettings.GetGraphicsAPIs(BuildTarget.StandaloneWindows64);
            bool pinned = !PlayerSettings.GetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64)
                          && apis.Length > 0 && apis[0] == GraphicsDeviceType.Direct3D11;
            if (!pinned) UseDirectX11();
        };
    }

    [MenuItem("Friendslop/Use DirectX 11")]
    public static void UseDirectX11()
    {
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
        AssetDatabase.SaveAssets();
        Debug.Log("[Friendslop] Windows graphics API set to Direct3D 11. Restart Unity if the title bar still says <DX12>.");
    }
}
