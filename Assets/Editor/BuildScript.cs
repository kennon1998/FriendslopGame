using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

public static class BuildScript
{
    const string DefaultScene = "Assets/Scenes/SpleefArena.unity";
    const string WindowsPath = "Builds/Windows/FriendslopSpleef.exe";
    const string PerfTestPath = "Builds/PerfTest/FriendslopSpleef.exe";

    [MenuItem("Friendslop/Build Windows")]
    public static void BuildWindows() => Build(WindowsPath);

    // A development build, so the -perftest run can time each part of the frame. Run it with:
    //   Builds\PerfTest\FriendslopSpleef.exe -perftest 60
    [MenuItem("Friendslop/Build Perf Test (Development)")]
    public static void BuildPerfTest() => Build(PerfTestPath, BuildOptions.Development);

    // Same game, Steam included (steam branch): Friendslop.Network.SteamManager passes the App ID
    // to Steam itself, so no steam_appid.txt is needed next to the exe. The MIT licenses of the
    // Steam libraries ship with it (ThirdPartyNotices.txt at the project root).
    [MenuItem("Friendslop/Build Steam")]
    public static void BuildSteam()
    {
        if (Build("Builds/Steam/FriendslopSpleef.exe"))
            System.IO.File.Copy("ThirdPartyNotices.txt", "Builds/Steam/ThirdPartyNotices.txt", true);
    }

    // For BuildRequestWatcher: true if the build succeeded
    public static bool BuildWindowsResult() => Build(WindowsPath);
    public static bool BuildPerfTestResult() => Build(PerfTestPath, BuildOptions.Development);

    static bool Build(string path, BuildOptions buildOptions = BuildOptions.None)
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
            return true;
        }

        Debug.LogError($"[Friendslop] Build failed: {summary.result}, {summary.totalErrors} errors");
        if (Application.isBatchMode)
            EditorApplication.Exit(1);
        return false;
    }
}
