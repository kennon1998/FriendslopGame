using System.IO;
using UnityEditor;
using UnityEngine;

// Lets a build be started from outside while the editor is open (batch builds can't run then:
// the editor locks the project). Write one word to Builds/build-request.txt:
//   perftest  -> Friendslop > Build Perf Test (Development)
//   windows   -> Friendslop > Build Windows
//   portrait  -> Friendslop > Cat Portrait (close-ups of the cat to Builds/portrait-*.png)
//   podium    -> Friendslop > Podium Portrait (the end-of-match podium to Builds/podium.png)
// The editor picks up script changes first, then builds, and writes the outcome to
// Builds/build-result.txt. Checked every couple of seconds; skipped while in Play mode.
[InitializeOnLoad]
public static class BuildRequestWatcher
{
    const string RequestPath = "Builds/build-request.txt";
    const string RefreshingPath = "Builds/build-request.refreshing";
    const string ResultPath = "Builds/build-result.txt";

    static double nextCheck;

    static BuildRequestWatcher()
    {
        EditorApplication.update += Check;
    }

    static void Check()
    {
        if (EditorApplication.timeSinceStartup < nextCheck) return;
        nextCheck = EditorApplication.timeSinceStartup + 2.0;
        if (EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;

        // Step 1: a new request. Pick up changed scripts first (this may recompile and reload)
        if (File.Exists(RequestPath))
        {
            File.Copy(RequestPath, RefreshingPath, true);
            File.Delete(RequestPath);
            Debug.Log("[Friendslop] Build requested: refreshing scripts first");
            AssetDatabase.Refresh();
            return;
        }

        // Step 2: scripts are up to date: build
        if (!File.Exists(RefreshingPath)) return;
        string what = File.ReadAllText(RefreshingPath).Trim().ToLowerInvariant();
        File.Delete(RefreshingPath);
        if (EditorUtility.scriptCompilationFailed)
        {
            File.WriteAllText(ResultPath, $"failed {System.DateTime.Now:HH:mm:ss}: scripts have compile errors (see the console)");
            return;
        }

        bool ok;
        switch (what)
        {
            case "perftest": ok = BuildScript.BuildPerfTestResult(); break;
            case "windows": ok = BuildScript.BuildWindowsResult(); break;
            case "portrait": ok = CatPortrait.Render(); break;
            case "podium": ok = PodiumPortrait.Render(); break;
            default:
                File.WriteAllText(ResultPath, $"failed {System.DateTime.Now:HH:mm:ss}: unknown build \"{what}\"");
                return;
        }
        File.WriteAllText(ResultPath, $"{(ok ? "succeeded" : "failed")} {System.DateTime.Now:HH:mm:ss}: {what}");
    }
}
