using System.Collections.Generic;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Friendslop.Game
{
    // Launch with -perftest [seconds] (default 60): hosts a game, fills it with 7 bots, measures
    // frame cost while rounds are being played, writes perftest.txt next to Player.log and quits.
    // A development build (Friendslop > Build Perf Test) also times each part of the frame.
    public class PerfTest : MonoBehaviour
    {
        private const float StartTimeoutSeconds = 120f;

        // Parts of Unity's frame worth watching; ones this build doesn't have are skipped
        private static readonly string[] Sections =
        {
            "Update.ScriptRunBehaviourUpdate", "PreLateUpdate.ScriptRunBehaviourLateUpdate",
            "FixedUpdate.ScriptRunBehaviourFixedUpdate", "FixedUpdate.PhysicsFixedUpdate",
            "PreUpdate.SendMouseEvents", "PostLateUpdate.UpdateAllRenderers", "PostLateUpdate.FinishFrameRendering",
            "Camera.Render", "Shadows.RenderShadowmap", "Render.OpaqueGeometry", "GUI.Repaint", "GUIUtility.ProcessEvent",
            "PreLateUpdate.DirectorUpdateAnimationBegin", "PreLateUpdate.DirectorUpdateAnimationEnd",
            "Gfx.WaitForPresentOnGfxThread", "GC.Collect",
        };

        private float duration = 60f;
        private float launchedAt;
        private bool hostRequested, botsAdded;
        private readonly List<float> frameMs = new();
        private float measuredMs;
        private double cpuSum, gcSum, batchSum;
        private int cpuCount, batchCount;
        private readonly Dictionary<string, ProfilerRecorder> sections = new();
        private readonly Dictionary<string, double> sectionSums = new();

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void LaunchIfAsked()
        {
            var args = System.Environment.GetCommandLineArgs();
            int at = System.Array.IndexOf(args, "-perftest");
            if (at < 0) return;
            var go = new GameObject("PerfTest");
            DontDestroyOnLoad(go);
            var test = go.AddComponent<PerfTest>();
            if (at + 1 < args.Length && float.TryParse(args[at + 1], out float seconds)) test.duration = Mathf.Max(5f, seconds);
            Debug.Log($"[Friendslop] Perf test: {test.duration:0}s of play with 7 bots");
        }

        private void Start()
        {
            launchedAt = Time.unscaledTime;
            PerfStats.Start();
            foreach (var name in Sections)
            {
                var recorder = PerfStats.Record(name);
                if (recorder.Valid) { sections[name] = recorder; sectionSums[name] = 0; }
            }
        }

        private void Update()
        {
            var gm = GameManager.Instance;
            if (gm == null || !gm.IsSpawned)
            {
                // Host from the menu, the same way HOST GAME does
                if (!hostRequested && SceneManager.GetActiveScene().name != UI.SceneLoader.ArenaScene)
                {
                    hostRequested = true;
                    Network.NetworkSetup.PendingAutoHost = true;
                    UI.SceneLoader.Load(UI.SceneLoader.ArenaScene);
                }
                CheckTimeout();
                return;
            }

            if (gm.IsServer && gm.CurrentState == GameState.Lobby)
            {
                if (!botsAdded)
                {
                    botsAdded = true;
                    for (int i = 0; i < 7; i++) gm.AddBotServerRpc();
                }
                ulong me = gm.NetworkManager.LocalClientId;
                if (gm.TryGetPlayer(me, out var entry) && !entry.ready) gm.SetReadyServerRpc(true);
                CheckTimeout();
                return;
            }

            if (gm.CurrentState != GameState.Playing) return; // shop and round breaks don't count

            float ms = Time.unscaledDeltaTime * 1000f;
            if (frameMs.Count == 0) { frameMs.Add(0f); return; } // skip the first (loading) frame
            frameMs.Add(ms);
            float cpu = PerfStats.MainThreadMs;
            if (cpu >= 0f) { cpuSum += cpu; cpuCount++; }
            long batches = PerfStats.Batches;
            if (batches >= 0) { batchSum += batches; batchCount++; }
            long gc = PerfStats.GcBytes;
            if (gc >= 0) gcSum += gc;
            foreach (var kv in sections)
                if (kv.Value.Count > 0) sectionSums[kv.Key] += kv.Value.LastValue / 1e6;

            measuredMs += ms;
            if (measuredMs / 1000f >= duration) Finish();
        }

        private void CheckTimeout()
        {
            if (Time.unscaledTime - launchedAt < StartTimeoutSeconds) return;
            Debug.LogError("[Friendslop] Perf test: the game never started; quitting");
            enabled = false;
            Application.Quit(1);
        }

        private void Finish()
        {
            enabled = false;
            frameMs.RemoveAt(0);
            int n = frameMs.Count;
            var sorted = new List<float>(frameMs);
            sorted.Sort();
            float total = 0f;
            foreach (float f in frameMs) total += f;
            float avg = total / n;
            // Average of the slowest 1% of frames: what stutter feels like
            int worstCount = Mathf.Max(1, n / 100);
            float worst = 0f;
            for (int i = n - worstCount; i < n; i++) worst += sorted[i];
            worst /= worstCount;
            int hitches = 0;
            foreach (float f in frameMs) if (f > 50f) hitches++;

            var sb = new StringBuilder();
            sb.AppendLine($"Friendslop perf test, {System.DateTime.Now:yyyy-MM-dd HH:mm}, {Application.version}, {(Debug.isDebugBuild ? "development" : "release")} build");
            sb.AppendLine($"{SystemInfo.processorType} / {SystemInfo.graphicsDeviceName} / {Screen.width}x{Screen.height}, quality {QualitySettings.names[QualitySettings.GetQualityLevel()]}, vsync {QualitySettings.vSyncCount}, frame limit {Application.targetFrameRate}");
            sb.AppendLine($"{n} frames over {total / 1000f:0.0}s of play");
            sb.AppendLine($"Average {1000f / avg:0} FPS ({avg:0.00} ms); 1% low {1000f / worst:0} FPS ({worst:0.0} ms); median {sorted[n / 2]:0.00} ms; worst {sorted[n - 1]:0.0} ms; {hitches} frames over 50 ms");
            if (cpuCount > 0) sb.AppendLine($"Main thread {cpuSum / cpuCount:0.00} ms/frame");
            if (batchCount > 0) sb.AppendLine($"Draw batches {batchSum / batchCount:0}/frame");
            sb.AppendLine($"Garbage {gcSum / n / 1024:0.0} KB/frame");
            if (sections.Count > 0)
            {
                sb.AppendLine("Frame sections (ms/frame):");
                var order = new List<string>(sectionSums.Keys);
                order.Sort((a, b) => sectionSums[b].CompareTo(sectionSums[a]));
                foreach (var name in order) sb.AppendLine($"  {sectionSums[name] / n,7:0.000}  {name}");
            }
            else sb.AppendLine("(Frame sections need a development build: Friendslop > Build Perf Test)");

            string path = System.IO.Path.Combine(Application.persistentDataPath, "perftest.txt");
            System.IO.File.WriteAllText(path, sb.ToString());
            Debug.Log($"[Friendslop] Perf test done, written to {path}\n{sb}");
            Application.Quit();
        }
    }
}
