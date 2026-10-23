using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildScript
{
    const string DefaultScene = "Assets/Scenes/SpleefArena.unity";

    [MenuItem("Friendslop/Build Windows")]
    public static void BuildWindows()
    {
        Build("Builds/Windows/FriendslopSpleef.exe");
    }

    // Same game, Steam included (steam branch): Friendslop.Network.SteamManager passes the App ID
    // to Steam itself, so no steam_appid.txt is needed next to the exe
    [MenuItem("Friendslop/Build Steam")]
    public static void BuildSteam()
    {
        Build("Builds/Steam/FriendslopSpleef.exe");
    }

    static void Build(string path)
    {
        string[] scenes = EditorBuildSettings.scenes
            .Where(s => s.enabled)
            .Select(s => s.path)
            .ToArray();

        if (scenes.Length == 0)
            scenes = new[] { DefaultScene };

        var options = new BuildPlayerOptions
        {
            scenes = scenes,
            locationPathName = path,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None
        };

        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;

        if (summary.result == BuildResult.Succeeded)
        {
            Debug.Log($"[Friendslop] Build succeeded: {summary.outputPath} ({summary.totalSize / (1024 * 1024)} MB)");
        }
        else
        {
            Debug.LogError($"[Friendslop] Build failed: {summary.result}, {summary.totalErrors} errors");
            if (Application.isBatchMode)
                EditorApplication.Exit(1);
        }
    }
}
