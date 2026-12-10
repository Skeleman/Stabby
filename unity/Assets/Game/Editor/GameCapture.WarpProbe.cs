using System.Collections.Generic;
using System.Linq;
using Unity.Profiling;
using UnityEditor.Profiling;
using UnityEditorInternal;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const double WarpHitchMs = 100.0;
        const float WarpProfileS = 5f;

        static System.Collections.IEnumerator WarpProbe(Camera cam, string name, float[] from)
        {
            if (!float.TryParse(System.Environment.GetEnvironmentVariable("STABBY_WARP_PROBE"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float secs) || secs <= 0f) yield break;
            var target = cam.transform;
            Vector3 toPos = target.position;
            Quaternion toRot = target.rotation;
            if (from != null)
            {
                cam.transform.SetPositionAndRotation(new Vector3(from[1], from[2], from[3]), new Quaternion(from[4], from[5], from[6], from[7]));
                float w0 = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - w0 < 3f || (!ObjectViewSystem.ReadyAround(cam.transform.position, 2f) && Time.realtimeSinceStartup - w0 < 40f)) yield return null;
                Debug.Log($"[warp] {name}: waited {Time.realtimeSinceStartup - w0:F1} s at the far pose, ready {ObjectViewSystem.ReadyAround(cam.transform.position, 2f)}");
                cam.transform.SetPositionAndRotation(toPos, toRot);
            }
            string raw = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"stabby-warp-{name}");
            UnityEngine.Profiling.Profiler.logFile = raw;
            UnityEngine.Profiling.Profiler.enableBinaryLog = true;
            UnityEngine.Profiling.Profiler.enabled = true;
            var spawnRecs = ObjectMarkers(n => n == "ObjectView.Spawn");
            var main = new List<double>();
            var hitchAt = new List<string>();
            int gcLast = System.GC.CollectionCount(0), gc0 = gcLast;
            double spawnMax = 0;
            float objReady = -1f, nextGrass = 0f;
            var grass = new List<(float t, long n)>();
            float t0 = Time.realtimeSinceStartup;
            using (var rc = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "CPU Main Thread Frame Time"))
            {
                while (Time.realtimeSinceStartup - t0 < secs)
                {
                    yield return null;
                    float t = Time.realtimeSinceStartup - t0;
                    if (t > WarpProfileS && UnityEngine.Profiling.Profiler.enabled) UnityEngine.Profiling.Profiler.enabled = false;
                    main.Add(rc.LastValue / 1e6);
                    int gcs = System.GC.CollectionCount(0);
                    if (rc.LastValue / 1e6 > WarpHitchMs) hitchAt.Add($"{t:F1}s:{rc.LastValue / 1e6:F0}ms/gc{gcs - gcLast}/{System.GC.GetTotalMemory(false) >> 20}MB");
                    gcLast = gcs;
                    foreach (var r in spawnRecs) spawnMax = System.Math.Max(spawnMax, r.LastValue / 1e6);
                    if (objReady < 0f && ObjectViewSystem.ReadyAround(cam.transform.position, 2f)) objReady = t;
                    if (t >= nextGrass)
                    {
                        var m = System.Text.RegularExpressions.Regex.Match(GrassViewSystem.Counts(), @"grass blades (\d+)");
                        grass.Add((t, m.Success ? long.Parse(m.Groups[1].Value) : 0));
                        nextGrass += 0.5f;
                    }
                }
            }
            foreach (var r in spawnRecs) r.Dispose();
            UnityEngine.Profiling.Profiler.enabled = false;
            UnityEngine.Profiling.Profiler.enableBinaryLog = false;
            UnityEngine.Profiling.Profiler.logFile = "";
            yield return null;
            bool loadedRaw = ProfilerDriver.LoadProfile(raw + ".raw", false);
            long final = grass.Count > 0 ? grass[grass.Count - 1].n : 0;
            float grassAt = -1f;
            foreach (var g in grass) if (final > 0 && g.n * 2 >= final) { grassAt = g.t; break; }
            var sorted = main.OrderBy(x => x).ToArray();
            double p99 = sorted.Length > 0 ? sorted[(int)(sorted.Length * 0.99)] : 0, max = sorted.Length > 0 ? sorted[sorted.Length - 1] : 0;
            Debug.Log($"[warp] {name}: {main.Count} frames in {secs:F0} s, main max {max:F1} ms p99 {p99:F1} ms, over {WarpHitchMs:F0} ms {main.Count(x => x > WarpHitchMs)}, spawn max {spawnMax:F1} ms, objects ready {objReady:F1} s, grass half {grassAt:F1} s of {final} blades, pending {ObjectViewSystem.Pending} why {ObjectViewSystem.PendingWhy}");
            Debug.Log($"[warp] {name}: {gcLast - gc0} GCs; hitches at {string.Join(" ", hitchAt)}");
            Debug.Log($"[warp] {name}: profile loaded {loadedRaw} frames {ProfilerDriver.firstFrameIndex}..{ProfilerDriver.lastFrameIndex}");
            int hitches = 0;
            for (int f = ProfilerDriver.firstFrameIndex; f >= 0 && f <= ProfilerDriver.lastFrameIndex && hitches < 24; f++)
            {
                using (var mv = ProfilerDriver.GetRawFrameDataView(f, 0))
                {
                    if (!mv.valid || mv.frameTimeMs < WarpHitchMs) continue;
                    hitches++;
                    var found = new List<string>();
                    for (int th = 1; th < 256; th++)
                        using (var v = ProfilerDriver.GetRawFrameDataView(f, th))
                        {
                            if (!v.valid) break;
                            for (int i = 0; i < v.sampleCount; i++)
                            {
                                double ms = v.GetSampleTimeMs(i);
                                double at = (v.GetSampleStartTimeNs(i) - (double)mv.frameStartTimeNs) / 1e6;
                                string s = v.GetSampleName(i) ?? "";
                                string tn = v.threadName ?? "";
                                if (s.Length == 0 || s.StartsWith("Idle") || s.EndsWith("Job") && !s.Contains(":") && !s.Contains("(") || !(tn.Contains("Worker") || tn.Contains("Job")) || tn.Contains("Enlighten")) continue;
                                if (ms < 5 && at < mv.frameTimeMs - 40) continue;
                                found.Add($"{tn}:{s}@{at:F0}+{ms:F1}");
                            }
                        }
                    Debug.Log($"[warp] {name} hitch frame {f} {mv.frameTimeMs:F0} ms: {string.Join(" | ", found.Take(120))}");
                }
            }
            ProfilerDriver.ClearAllFrames();
            try { System.IO.File.Delete(raw + ".raw"); } catch (System.IO.IOException) { }
        }
    }
}
