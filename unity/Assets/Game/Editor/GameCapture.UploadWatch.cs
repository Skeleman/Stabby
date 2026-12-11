using System.Collections.Generic;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static class UploadWatch
        {
            const double SlowMs = 8;
            static readonly List<ProfilerRecorder> recs = new List<ProfilerRecorder>();
            static readonly List<string> names = new List<string>();
            static double[] totals;
            static double worst, total;
            static int frames, slow;
            static bool started;

            public static void Tick()
            {
                if (!started) Start();
                double sum = 0;
                for (int i = 0; i < recs.Count; i++)
                {
                    double ms = recs[i].LastValue * 1e-6;
                    totals[i] += ms;
                    sum += ms;
                }
                frames++;
                total += sum;
                if (sum > worst) worst = sum;
                if (sum > SlowMs) slow++;
            }

            static void Start()
            {
                started = true;
                var handles = new List<ProfilerRecorderHandle>();
                ProfilerRecorderHandle.GetAvailable(handles);
                foreach (var h in handles)
                {
                    var d = ProfilerRecorderHandle.GetDescription(h);
                    if (d.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds || !d.Name.StartsWith("Gfx.") || !d.Name.Contains("Buffer")) continue;
                    var rec = new ProfilerRecorder(h, 1, ProfilerRecorderOptions.Default);
                    rec.Start();
                    recs.Add(rec);
                    names.Add(d.Name);
                }
                totals = new double[recs.Count];
            }

            public static string Cut(string label)
            {
                var parts = new List<string>();
                for (int i = 0; i < recs.Count; i++)
                    if (totals[i] >= 0.05) parts.Add($"{names[i]} {totals[i]:F0}");
                string line = $"{label} gfx buffer markers: worst frame {worst:F1} ms, {slow} of {frames} frames over {SlowMs:F0} ms, total {total:F0} ms ({string.Join(", ", parts)}; {recs.Count} markers watched)";
                worst = total = 0;
                frames = slow = 0;
                if (totals != null) System.Array.Clear(totals, 0, totals.Length);
                return line;
            }
        }
    }
}
