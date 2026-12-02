using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static readonly int CloudDebugId = Shader.PropertyToID("_StabbyCloudDebug");

        static System.Collections.IEnumerator CloudHorizonTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            var lines = new List<string>();
            PrecipSystem.PinnedPrecip = 0f;
            var modes = (System.Environment.GetEnvironmentVariable("STABBY_CLOUD_MODES") ?? "0").Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
            var eye = PeakEye();
            var views = new (string name, float hour, float cover, float fov, float turn, float pitch)[]
            {
                ("cloudh-noon-side", PinnedMidday, 0.45f, 30f, 90f, -0.12f),
                ("cloudh-noon-away", PinnedMidday, 0.45f, 30f, 180f, -0.12f),
                ("cloudh-noon-sparse", PinnedMidday, 0.25f, 30f, 135f, -0.12f),
                ("cloudh-dusk", DuskHour, 0.45f, 30f, -25f, -0.12f),
                ("cloudh-normal", PinnedMidday, 0.45f, 60f, 90f, -0.3f),
                ("cloudh-up", PinnedMidday, 0.45f, 60f, 90f, -3f),
            };
            var pick = System.Environment.GetEnvironmentVariable("STABBY_CLOUD_VIEWS");
            foreach (var v in views)
            {
                if (!string.IsNullOrEmpty(pick) && !pick.Split(',').Contains(v.name)) continue;
                PrecipSystem.PinnedCover = v.cover;
                cam.fieldOfView = v.fov;
                for (var w = SkyView(cam, null, lines, eye, v.hour, Stabby.World.SkyDef.FullMoon, v.name, false, v.turn, v.pitch); w.MoveNext();) yield return null;
                foreach (var m in modes)
                {
                    Shader.SetGlobalFloat(CloudDebugId, m);
                    for (var w = Settle(10); w.MoveNext();) yield return null;
                    Shot(cam, null, "warmup", 1280, 720);
                    Shot(cam, dir, $"{v.name}-m{m:0}", 1280, 720);
                }
                Shader.SetGlobalFloat(CloudDebugId, 0);
            }
            var bench = System.Environment.GetEnvironmentVariable("STABBY_CLOUD_BENCH");
            if (!string.IsNullOrEmpty(bench))
            {
                var pair = bench.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                foreach (int vi in new[] { 0, 4 })
                {
                    var v = views[vi];
                    PrecipSystem.PinnedCover = v.cover;
                    cam.fieldOfView = v.fov;
                    for (var w = SkyView(cam, null, lines, eye, v.hour, Stabby.World.SkyDef.FullMoon, v.name, false, v.turn, v.pitch); w.MoveNext();) yield return null;
                    lines.Add(BenchCloudModes(cam, v.name, pair[0], pair[1], 5));
                }
            }
            Shader.SetGlobalFloat(CloudDebugId, 0);
            cam.fieldOfView = 60f;
            PrecipSystem.PinnedPrecip = null;
            PrecipSystem.PinnedCover = null;
            GameStatus.Lines["~cloudhorizon"] = string.Join("\n", lines);
        }

        static string BenchCloudModes(Camera cam, string label, float a, float b, int runs)
        {
            var on = new double[runs];
            var off = new double[runs];
            var ma = new double[runs];
            var mb = new double[runs];
            Shader.SetGlobalFloat(CloudsOffId, 0);
            BenchAt(cam, 3840, 2160);
            for (int k = 0; k < runs; k++)
            {
                bool first = (k & 1) == 0;
                Shader.SetGlobalFloat(CloudsOffId, 1);
                off[k] = BenchAt(cam, 3840, 2160);
                Shader.SetGlobalFloat(CloudsOffId, 0);
                Shader.SetGlobalFloat(CloudDebugId, first ? a : b);
                double x = BenchAt(cam, 3840, 2160);
                Shader.SetGlobalFloat(CloudDebugId, first ? b : a);
                double y = BenchAt(cam, 3840, 2160);
                ma[k] = first ? x : y;
                mb[k] = first ? y : x;
            }
            Shader.SetGlobalFloat(CloudDebugId, 0);
            double Med(double[] v) { var c = (double[])v.Clone(); System.Array.Sort(c); return c.Length % 2 == 1 ? c[c.Length / 2] : (c[c.Length / 2 - 1] + c[c.Length / 2]) / 2; }
            return $"bench {label} 2160p ms ({runs} interleaved runs, medians): clouds off {Med(off):F2}, mode {a:0} {Med(ma):F2} (cost {Med(ma) - Med(off):F2}), mode {b:0} {Med(mb):F2} (cost {Med(mb) - Med(off):F2}); runs off [{string.Join(" ", off.Select(v => v.ToString("F2")))}] {a:0} [{string.Join(" ", ma.Select(v => v.ToString("F2")))}] {b:0} [{string.Join(" ", mb.Select(v => v.ToString("F2")))}]";
        }
    }
}
