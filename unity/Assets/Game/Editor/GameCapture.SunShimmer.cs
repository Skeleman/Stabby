using System.Collections.Generic;
using Stabby.Game.Urp;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const int ShimmerSteps = 40, ShimmerBenchFrames = 60;
        static readonly (float ahead, float above) ShimmerAnchor = (ShadowPin.AheadM, ShadowPin.AboveM);
        const float HeldTurnDeg = 0.25f, ShimmerLum = 0.02f;
        static readonly (string name, float hour)[] ShimmerHours = { ("low sun", 7f), ("morning", 9.5f), ("noon", 12f), ("moon", 22.5f) };

        static readonly string[] ShimmerPlaces = { "forest", "forest eye level", "inn" };

        enum SunRule { Still, Held, Turned, TurnedAtEye }

        static Vector3 LightAt(float hour)
        {
            var s = DayNightSystem.Loaded.At(hour, Stabby.World.SkyDef.FullMoon);
            return new Vector3(s.DirX, s.DirY, s.DirZ);
        }

        static void UseRule(SunRule rule)
        {
            (ShadowPin.AheadM, ShadowPin.AboveM) = rule == SunRule.TurnedAtEye ? (0f, 0f) : ShimmerAnchor;
            if (rule >= SunRule.Turned) ShadowPin.Enable();
            else ShadowPin.Disable();
            DayNightSystem.LightOverride = null;
        }

        static void HoldLight(float hour)
        {
            var next = Quaternion.LookRotation(LightAt(hour));
            if (DayNightSystem.LightOverride == null || Quaternion.Angle(DayNightSystem.LightOverride.Value, next) >= HeldTurnDeg) DayNightSystem.LightOverride = next;
        }

        static float Moved(float[] a, float[] b)
        {
            int n = 0;
            for (int i = 0; i < a.Length; i++) if (Mathf.Abs(a[i] - b[i]) > ShimmerLum) n++;
            return 100f * n / a.Length;
        }

        static (double cpu, double all) ShimmerBench(Camera cam, int w, int h, Light sun, Quaternion a, Quaternion b)
        {
            GameStatus.ToolFrame = Time.frameCount;
            var rt = new RenderTexture(w, h, 24);
            var px = new Texture2D(1, 1, TextureFormat.RGB24, false);
            var was = sun.transform.rotation;
            cam.targetTexture = rt;
            RenderTexture.active = rt;
            for (int k = 0; k < 5; k++) cam.Render();
            px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            double cpu = 0, all = 0;
            var clock = new System.Diagnostics.Stopwatch();
            for (int k = 0; k < ShimmerBenchFrames; k++)
            {
                sun.transform.rotation = Quaternion.Slerp(a, b, k / (float)ShimmerBenchFrames);
                clock.Restart();
                cam.Render();
                cpu += clock.Elapsed.TotalMilliseconds;
                px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
                all += clock.Elapsed.TotalMilliseconds;
            }
            sun.transform.rotation = was;
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(px);
            return (cpu / ShimmerBenchFrames, all / ShimmerBenchFrames);
        }

        static System.Collections.IEnumerator SunShimmerTour(Camera cam, string dir)
        {
            var server = ServerWorld();
            var lines = new List<string>();
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            if (server == null || !AimBiome(cam, "temperate-forest") || !AimForest(cam, "temperate-forest", 1)) { GameStatus.Lines["~sunshimmer"] = GameStatus.Failure = "sunshimmer: no temperate forest found"; yield break; }
            var pose = cam.transform.position;
            var look = cam.transform.rotation;
            PlaceServerPlayers(server, new Vector2(pose.x, pose.z));
            cam.transform.SetPositionAndRotation(pose, look);
            for (var w = ShowHour(ShimmerHours[1].hour); w.MoveNext();) yield return null;
            PinClock(true);
            for (var w = Settle(300); w.MoveNext();) yield return null;
            var asset = UniversalRenderPipeline.asset;
            Light sun = RenderSettings.sun != null ? RenderSettings.sun : System.Array.Find(Object.FindObjectsByType<Light>(), l => l.type == LightType.Directional);
            float stepHours = DayNightSystem.StepSeconds * 24f / DayNightSystem.Loaded.DayLengthS;
            lines.Add($"pose eye {pose.x:F0},{pose.y:F0},{pose.z:F0}, FOV 60, shader clock pinned; {asset.mainLightShadowmapResolution} px shadows, distance {asset.shadowDistance:F0} m, {asset.shadowCascadeCount} cascades, split {ShadowViewSystem.Map.Far0:F0} m, texels {ShadowViewSystem.Map.Texel0:F3}/{ShadowViewSystem.Map.Texel1:F3}; step {DayNightSystem.StepSeconds} s = {stepHours * 60f:F3} game min; walk {GameSettings.WalkSpeed} m/s");

            var bench = new Dictionary<string, List<double>>();
            for (int run = 0; run < 5; run++)
                foreach (var rule in new[] { SunRule.Held, SunRule.Turned })
                    foreach (var (bw, bh) in new[] { (1920, 1080), (3840, 2160) })
                    {
                        UseRule(rule);
                        yield return null;
                        yield return null;
                        var a = Quaternion.LookRotation(LightAt(ShimmerHours[1].hour));
                        var b = rule == SunRule.Held ? a : Quaternion.LookRotation(LightAt(ShimmerHours[1].hour + ShimmerBenchFrames * stepHours));
                        var (cpu, all) = ShimmerBench(cam, bw, bh, sun, a, b);
                        foreach (var (what, v) in new[] { ("main thread", cpu), ("frame", all) })
                        {
                            string key = $"{rule} {bh}p {what}";
                            if (!bench.TryGetValue(key, out var list)) bench[key] = list = new List<double>();
                            list.Add(v);
                        }
                    }
            foreach (var (key, list) in bench) { list.Sort(); lines.Add($"bench {key}: median {list[list.Count / 2]:F2} ms, range {list[0]:F2}-{list[list.Count - 1]:F2}"); }

            var small = new RenderTexture(ProbeW, ProbeH, 24);
            var smallTex = new Texture2D(ProbeW, ProbeH, TextureFormat.RGB24, false);
            var full = new RenderTexture(1920, 1080, 24);
            var fullTex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
            try
            {
                for (int place = 0; place < ShimmerPlaces.Length; place++)
                {
                    if (place == 1)
                    {
                        pose.y = GroundHeight(pose.x, pose.z) + 1.7f;
                        look = Quaternion.LookRotation(-Vector3.ProjectOnPlane(look * Vector3.forward, Vector3.up));
                    }
                    if (place == 2)
                    {
                        if (!AimInn(cam, 1)) { lines.Add("no inn placed"); break; }
                        (pose, look) = (cam.transform.position, cam.transform.rotation);
                        PlaceServerPlayers(server, new Vector2(pose.x, pose.z));
                    }
                    float above = pose.y - GroundHeight(pose.x, pose.z);
                    var ahead = Vector3.ProjectOnPlane(look * (place == 2 ? Vector3.right : Vector3.forward), Vector3.up).normalized * (GameSettings.WalkSpeed * DayNightSystem.StepSeconds);
                    lines.Add($"{ShimmerPlaces[place]}: eye {pose}, {above:F1} m up, looking {look * Vector3.forward}");
                    UseRule(SunRule.Turned);
                    cam.transform.SetPositionAndRotation(pose, look);
                    for (var w = ShowHour(ShimmerHours[1].hour); w.MoveNext();) yield return null;
                    for (var w = Settle(300); w.MoveNext();) yield return null;
                    Shot(cam, null, "warmup");
                    Shot(cam, dir, "sunshimmer" + place);
                    foreach (bool walk in new[] { false, true })
                        foreach (var (name, hour) in place == 0 ? ShimmerHours : ShimmerHours[..3])
                            foreach (SunRule rule in System.Enum.GetValues(typeof(SunRule)))
                                for (int rep = 0; rep < (walk || rule == SunRule.Still ? 1 : 2); rep++)
                                {
                                    float at = hour + rep * 0.11f;
                                    UseRule(rule);
                                    cam.transform.SetPositionAndRotation(pose, look);
                                    if (rule < SunRule.Turned) HoldLight(at);
                                    for (var w = ShowHour(at); w.MoveNext();) yield return null;
                                    for (var w = Settle(30); w.MoveNext();) yield return null;
                                    float[] before = Probe(cam, small, smallTex), beforeFull = Probe(cam, full, fullTex);
                                    var rot = sun.transform.rotation;
                                    int turns = 0;
                                    float[] first = beforeFull, sway = new float[beforeFull.Length];
                                    float coarse = 0, fine = 0, worst = 0, seen = 0, seenFull = 0;
                                    for (int s = 1; s <= ShimmerSteps; s++)
                                    {
                                        float[] a = before, aFull = beforeFull;
                                        if (walk)
                                        {
                                            var p = pose + ahead * s;
                                            p.y = GroundHeight(p.x, p.z) + above;
                                            cam.transform.SetPositionAndRotation(p, look);
                                            for (int k = 0; k < 4; k++) yield return null;
                                            a = Probe(cam, small, smallTex);
                                            aFull = Probe(cam, full, fullTex);
                                        }
                                        if (rule != SunRule.Still)
                                        {
                                            if (rule == SunRule.Held) HoldLight(at + s * stepHours);
                                            for (var w = ShowHour(at + s * stepHours); w.MoveNext();) yield return null;
                                        }
                                        yield return null;
                                        yield return null;
                                        if (!sun.transform.rotation.Equals(rot)) turns++;
                                        rot = sun.transform.rotation;
                                        float[] b = Probe(cam, small, smallTex), bFull = Probe(cam, full, fullTex);
                                        float c = Moved(a, b), f = Moved(aFull, bFull);
                                        coarse += c / ShimmerSteps;
                                        fine += f / ShimmerSteps;
                                        worst = Mathf.Max(worst, f);
                                        seen += Moved(before, b) / ShimmerSteps;
                                        seenFull += Moved(beforeFull, bFull) / ShimmerSteps;
                                        for (int i = 0; i < sway.Length; i++) sway[i] += Mathf.Abs(bFull[i] - aFull[i]);
                                        (before, beforeFull) = (b, bFull);
                                    }
                                    double total = 0, net = 0;
                                    for (int i = 0; i < sway.Length; i++) { total += sway[i]; net += Mathf.Abs(beforeFull[i] - first[i]); }
                                    lines.Add($"P{place} {name} {hour:F1} {(walk ? "walk" : "still")} {rule} #{rep}: turned {turns}/{ShimmerSteps}, per step {coarse:F2}% of {ProbeH}p, {fine:F2}% of 1080p (worst step {worst:F2}%), change {1e5 * total / sway.Length / ShimmerSteps:F0} of which net {1e5 * net / sway.Length / ShimmerSteps:F0}" + (walk ? $"; with the camera's own motion {seen:F2}% / {seenFull:F2}%" : ""));
                                }
                }
            }
            finally
            {
                cam.targetTexture = null;
                foreach (var o in new Object[] { small, smallTex, full, fullTex }) Object.DestroyImmediate(o);
                UseRule(SunRule.Turned);
                PinClock(false);
            }
            cam.transform.SetPositionAndRotation(pose, look);
            if (GameStatus.Line("terrain", out var t)) lines.Add(t);
            GameStatus.Lines["~sunshimmer"] = string.Join("\n", lines);
        }
    }
}
