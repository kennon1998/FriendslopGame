using System.Collections.Generic;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;

namespace Friendslop.Game
{
    // Frame cost counters from Unity's profiler, for the FPS overlay and the -perftest run.
    // A counter Unity doesn't expose in this build reads -1. Per-section timings (Record) only
    // exist in development builds (Friendslop > Build Perf Test).
    public static class PerfStats
    {
        private static ProfilerRecorder mainThread, batches, setPass, triangles, gcAlloc;
        private static bool started;

        public static void Start()
        {
            if (started) return;
            started = true;
            mainThread = Record("Main Thread", 15);
            batches = Record("Batches Count");
            setPass = Record("SetPass Calls Count");
            triangles = Record("Triangles Count");
            gcAlloc = Record("GC Allocated In Frame");
        }

        public static float MainThreadMs => mainThread.Valid && mainThread.Count > 0 ? Average(mainThread) / 1e6f : -1f;
        public static long Batches => Last(batches);
        public static long SetPassCalls => Last(setPass);
        public static long Triangles => Last(triangles);
        public static long GcBytes => Last(gcAlloc);

        private static long Last(ProfilerRecorder r) => r.Valid && r.Count > 0 ? r.LastValue : -1;

        private static float Average(ProfilerRecorder r)
        {
            double sum = 0;
            for (int i = 0; i < r.Count; i++) sum += r.GetSample(i).Value;
            return (float)(sum / r.Count);
        }

        private static List<ProfilerRecorderHandle> available;

        // Starts recording the counter or profiler marker with this name (whatever its category).
        // Returns a recorder that never becomes Valid when this build doesn't have it.
        public static ProfilerRecorder Record(string name, int capacity = 1)
        {
            if (available == null)
            {
                available = new List<ProfilerRecorderHandle>();
                ProfilerRecorderHandle.GetAvailable(available);
            }
            foreach (var handle in available)
            {
                if (ProfilerRecorderHandle.GetDescription(handle).Name != name) continue;
                return new ProfilerRecorder(handle, capacity, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.StartImmediately);
            }
            return default;
        }
    }
}
