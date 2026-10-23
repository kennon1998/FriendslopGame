using System.Collections.Generic;
using System.Text;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace Friendslop.Game
{
    // Launch with -perftest [seconds] (default 60): hosts a game, fills it with 7 bots, measures
    // frame cost while rounds are being played, then switches each kind of script off in turn to
    // see what it costs (about 2 more minutes), writes perftest.txt next to Player.log and quits.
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
            // Development builds only collect render stats (draw calls) while the profiler runs
            if (Debug.isDebugBuild) UnityEngine.Profiling.Profiler.enabled = true;
            foreach (var name in Sections)
            {
                var recorder = PerfStats.Record(name);
                if (recorder.Valid) { sections[name] = recorder; sectionSums[name] = 0; }
            }
        }

        private void Update()
        {
            // Uncapped, so savings show up instead of hiding under the monitor's refresh rate. Every
            // frame, because loading the menu and arena re-applies the player's settings (only this
            // run: nothing is saved)
            QualitySettings.vSyncCount = 0;
            Application.targetFrameRate = -1;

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
            if (baselineReport != null) { Eliminate(ms); return; }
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
            if (measuredMs / 1000f >= duration) FinishBaseline();
        }

        // ===================== Finding the culprit =====================
        // After the main measurement, each kind of our scripts (and a few engine features) is
        // flipped off and on every second, several times, and the report compares the "off"
        // seconds with the "on" seconds. Alternating cancels the drift as a round goes on (the
        // arena gets dug away, then rebuilt), which swamped one long window per suspect.

        private class Suspect
        {
            public string name;
            public int count;
            public System.Action off, on;
            public bool isOff;
            public float windowTime;
            public int windows;
            public readonly Totals offTotals = new(), onTotals = new();
        }

        private class Totals
        {
            public int frames;
            public double ms, gc, gui, batches;
            public double Ms => frames > 0 ? ms / frames : 0;
            public double Gc => frames > 0 ? gc / frames : 0;
            public double Gui => frames > 0 ? gui / frames : 0;
            public double Batches => frames > 0 ? batches / frames : 0;
        }

        private const float WindowSeconds = 1f, SettleSeconds = 0.25f;
        private const int Cycles = 6; // off+on pairs per suspect
        private float SuspectSeconds => WindowSeconds * Cycles * 2;
        private string baselineReport;
        private readonly List<Suspect> suspects = new();
        private int suspectAt;

        private void FinishBaseline()
        {
            frameMs.RemoveAt(0);
            int n = frameMs.Count;
            baselineReport = BuildReport();

            // A run with nothing changed, first and last: how much the numbers drift on their own
            suspects.Add(new Suspect { name = "(nothing changed: control, first)", count = 0, off = () => { }, on = () => { } });
            if (!System.Array.Exists(System.Environment.GetCommandLineArgs(), a => a == "-perfrender")) AddScriptSuspects();
            AddRenderSuspects();
            suspects.Add(new Suspect { name = "(nothing changed: control, last)", count = 0, off = () => { }, on = () => { } });

            Debug.Log($"[Friendslop] Perf test: baseline done, now trying {suspects.Count} things off for {SuspectSeconds:0}s each");
            suspectAt = 0;
            StartSuspect(suspects[0]);
        }

        // One suspect per kind of our scripts; never the ones that run the match itself
        private void AddScriptSuspects()
        {
            var byType = new Dictionary<System.Type, List<Behaviour>>();
            foreach (var b in FindObjectsByType<Behaviour>(FindObjectsSortMode.None))
            {
                if (b == this || !b.enabled) continue;
                var t = b.GetType();
                if (t.Namespace == null || !t.Namespace.StartsWith("Friendslop") || t.Namespace.StartsWith("Friendslop.Network")) continue;
                if (b is GameManager || b is Player.ShovelController || b is UI.SceneLoader) continue;
                if (!byType.TryGetValue(t, out var list)) byType[t] = list = new List<Behaviour>();
                list.Add(b);
            }
            var gui = new List<Behaviour>();
            foreach (var kv in byType)
            {
                var list = kv.Value;
                AddSuspect(kv.Key.Name, list);
                if (kv.Key.GetMethod("OnGUI", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic) != null)
                    gui.AddRange(list);
            }
            AddSuspect("(every on-screen UI script)", gui);
        }

        // Rendering experiments (alone with -perfrender)
        private void AddRenderSuspects()
        {
            var cam = UnityEngine.Camera.main;
            if (cam != null) AddSuspect("(the main camera: all 3D drawing)", new List<Behaviour> { cam });
            var shadows = QualitySettings.shadows;
            suspects.Add(new Suspect
            {
                name = "(shadows)", count = 1,
                off = () => QualitySettings.shadows = ShadowQuality.Disable,
                on = () => QualitySettings.shadows = shadows,
            });

            var points = new List<Light>();
            foreach (var l in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (l.type == LightType.Point && l.enabled) points.Add(l);
            var modes = new List<LightRenderMode>();
            foreach (var l in points) modes.Add(l.renderMode);
            suspects.Add(new Suspect
            {
                name = "(point lights in one pass: ForceVertex)", count = points.Count,
                off = () => { foreach (var l in points) if (l != null) l.renderMode = LightRenderMode.ForceVertex; },
                on = () => { for (int i = 0; i < points.Count; i++) if (points[i] != null) points[i].renderMode = modes[i]; },
            });
            suspects.Add(new Suspect
            {
                name = "(point lights switched off)", count = points.Count,
                off = () => { foreach (var l in points) if (l != null) l.enabled = false; },
                on = () => { foreach (var l in points) if (l != null) l.enabled = true; },
            });
            if (cam != null)
            {
                var path = cam.renderingPath;
                suspects.Add(new Suspect
                {
                    name = "(deferred rendering)", count = 1,
                    off = () => cam.renderingPath = RenderingPath.DeferredShading,
                    on = () => cam.renderingPath = path,
                });
            }
        }

        private void AddSuspect(string name, List<Behaviour> list)
        {
            if (list.Count == 0) return;
            suspects.Add(new Suspect
            {
                name = name, count = list.Count,
                off = () => { foreach (var b in list) if (b != null) b.enabled = false; },
                on = () => { foreach (var b in list) if (b != null) b.enabled = true; },
            });
        }

        private void Eliminate(float ms)
        {
            var s = suspects[suspectAt];
            s.windowTime += ms / 1000f;
            if (s.windowTime > SettleSeconds)
            {
                var t = s.isOff ? s.offTotals : s.onTotals;
                t.frames++;
                t.ms += ms;
                long gc = PerfStats.GcBytes;
                if (gc >= 0) t.gc += gc;
                long batchCount = PerfStats.Batches;
                if (batchCount >= 0) t.batches += batchCount;
                if (sections.TryGetValue("GUI.Repaint", out var r) && r.Count > 0) t.gui += r.LastValue / 1e6;
            }
            if (s.windowTime < WindowSeconds) return;

            // Next window: flip
            s.windowTime = 0f;
            s.windows++;
            if (s.isOff) { s.on(); s.isOff = false; }
            else if (s.windows < Cycles * 2) { s.off(); s.isOff = true; }
            if (s.windows < Cycles * 2) return;

            if (s.isOff) s.on();
            suspectAt++;
            if (suspectAt >= suspects.Count) Finish();
            else StartSuspect(suspects[suspectAt]);
        }

        private static void StartSuspect(Suspect s)
        {
            s.off();
            s.isOff = true;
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
            var sb = new StringBuilder(baselineReport);
            sb.AppendLine();
            sb.AppendLine($"Each flipped off/on every {WindowSeconds:0}s, {Cycles} times; what switching it off saved (positive = it costs this much):");
            sb.AppendLine("   ms/frame   KB garbage/frame   UI ms/frame   frame ms on -> off   draws on -> off   thing (how many)");
            suspects.Sort((a, b) => Saved(b).CompareTo(Saved(a)));
            foreach (var s in suspects)
            {
                if (s.offTotals.frames == 0 || s.onTotals.frames == 0) { sb.AppendLine($"   (no play frames)  {s.name}"); continue; }
                var on = s.onTotals;
                var off = s.offTotals;
                sb.AppendLine($"   {on.Ms - off.Ms,8:0.00}   {(on.Gc - off.Gc) / 1024,16:0.0}   {on.Gui - off.Gui,11:0.00}   {on.Ms,8:0.00} -> {off.Ms,5:0.00}   {on.Batches,7:0} -> {off.Batches,5:0}   {s.name} ({s.count})");
            }

            string path = System.IO.Path.Combine(Application.persistentDataPath, "perftest.txt");
            System.IO.File.WriteAllText(path, sb.ToString());
            Debug.Log($"[Friendslop] Perf test done, written to {path}\n{sb}");
            Application.Quit();
        }

        // Sorts by garbage saved, then time saved
        private static double Saved(Suspect s) =>
            s.offTotals.frames == 0 || s.onTotals.frames == 0 ? double.MinValue
            : (s.onTotals.Gc - s.offTotals.Gc) / 1024 + (s.onTotals.Ms - s.offTotals.Ms) * 10;

        private string BuildReport()
        {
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
            return sb.ToString();
        }
    }
}
