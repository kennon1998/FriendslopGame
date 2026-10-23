using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildScript
{
    const string DefaultScene = "Assets/Scenes/SpleefArena.unity";

    [MenuItem("Friendslop/Build Windows")]
    public static void BuildWindows() => Build("Builds/Windows/FriendslopSpleef.exe", BuildOptions.None);

    // A development build, so the -perftest run can time each part of the frame. Run it with:
    //   Builds\PerfTest\FriendslopSpleef.exe -perftest 60
    [MenuItem("Friendslop/Build Perf Test (Development)")]
    public static void BuildPerfTest() => Build("Builds/PerfTest/FriendslopSpleef.exe", BuildOptions.Development);

    private static void Build(string path, BuildOptions buildOptions)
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
            options = buildOptions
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
