using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float ShimmerHour = 9.5f;
        const int ShimmerSteps = 40;

        static void SoftQuality(UniversalRenderPipelineAsset asset, int q)
        {
            var prop = typeof(UniversalRenderPipelineAsset).GetProperty("softShadowQuality", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            prop?.SetValue(asset, System.Enum.ToObject(prop.PropertyType, q));
        }

        static int SoftQuality(UniversalRenderPipelineAsset asset)
        {
            var prop = typeof(UniversalRenderPipelineAsset).GetProperty("softShadowQuality", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Public);
            return prop == null ? -1 : System.Convert.ToInt32(prop.GetValue(asset));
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
            for (var w = ShowHour(ShimmerHour); w.MoveNext();) yield return null;
            PinClock(true);
            for (var w = Settle(300); w.MoveNext();) yield return null;
            var asset = UniversalRenderPipeline.asset;
            int res = asset.mainLightShadowmapResolution, soft = SoftQuality(asset);
            float quant = DayNightSystem.SunQuantDeg;
            Light sun = RenderSettings.sun != null ? RenderSettings.sun : System.Array.Find(Object.FindObjectsByType<Light>(), l => l.type == LightType.Directional);
            lines.Add($"pose eye {pose.x:F0},{pose.y:F0},{pose.z:F0}, forest close-up 5 m up, FOV 60, hour {ShimmerHour}, shader clock pinned; asset {res} px soft {soft}, sun quant {quant} deg, shadow distance {asset.shadowDistance:F0} m {asset.shadowCascadeCount} cascades");
            int[] resCfg = { 2048, 4096, 4096 };
            int[] softCfg = { 1, 1, 2 };
            string[] labels = { "2048 soft low (before)", "4096 soft low (after)", "4096 soft medium" };
            void Use(int cfg)
            {
                asset.mainLightShadowmapResolution = resCfg[cfg];
                SoftQuality(asset, softCfg[cfg]);
            }
            Use(0);
            for (int k = 0; k < 6; k++) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, "sunshimmer-before");
            Use(1);
            for (int k = 0; k < 6; k++) yield return null;
            Shot(cam, null, "warmup");
            Shot(cam, dir, "sunshimmer-after");
            var rows = new double[labels.Length, 3, 3, 2];
            for (int run = 0; run < 3; run++)
                for (int cfg = 0; cfg < labels.Length; cfg++)
                {
                    Use(cfg);
                    for (int k = 0; k < 4; k++) yield return null;
                    BenchRound(cam, rows, cfg, run);
                }
            for (int cfg = 0; cfg < labels.Length; cfg++) lines.Add(MedianLine(labels[cfg], rows, cfg));

            float stepHours = DayNightSystem.StepSeconds * 24f / Mathf.Max(DayNightSystem.Loaded?.DayLengthS ?? 1440f, 1f);
            var rt = new RenderTexture(ProbeW, ProbeH, 24);
            var tex = new Texture2D(ProbeW, ProbeH, TextureFormat.RGB24, false);
            try
            {
                (string name, int cfg, float q, bool move)[] runs = { ("hold, after", 1, quant, false), ("sun steps, 2048 soft low, no quant (before)", 0, 0f, true), ("sun steps, 4096 soft low, no quant", 1, 0f, true), ("sun steps, 4096 soft medium, no quant", 2, 0f, true), ($"sun steps, 4096 soft low, quant {quant} deg (after)", 1, quant, true) };
                foreach (var r in runs)
                {
                    Use(r.cfg);
                    DayNightSystem.SunQuantDeg = r.q;
                    for (var w = ShowHour(ShimmerHour); w.MoveNext();) yield return null;
                    for (int k = 0; k < 6; k++) yield return null;
                    float[] prev = Probe(cam, rt, tex);
                    var rot = sun != null ? sun.transform.rotation : Quaternion.identity;
                    int rotations = 0, changed = 0;
                    float worst = 0, pixels = 0;
                    for (int s = 1; s <= ShimmerSteps; s++)
                    {
                        if (r.move) { for (var w = ShowHour(ShimmerHour + s * stepHours); w.MoveNext();) yield return null; }
                        yield return null;
                        yield return null;
                        if (sun != null && sun.transform.rotation != rot) { rotations++; rot = sun.transform.rotation; }
                        var lum = Probe(cam, rt, tex);
                        float frame = 0;
                        int moved = 0;
                        for (int by = 0; by < ProbeH / 12; by++)
                            for (int bx = 0; bx < ProbeW / 12; bx++)
                            {
                                float a = 0, b = 0;
                                for (int y = by * 12; y < by * 12 + 12; y++)
                                    for (int x = bx * 12; x < bx * 12 + 12; x++) { a += lum[y * ProbeW + x]; b += prev[y * ProbeW + x]; }
                                frame = Mathf.Max(frame, Mathf.Abs(a - b) / 144f);
                            }
                        for (int i = 0; i < lum.Length; i++) if (Mathf.Abs(lum[i] - prev[i]) > 0.02f) moved++;
                        worst = Mathf.Max(worst, frame);
                        pixels += moved / (float)lum.Length;
                        if (moved > 0) changed++;
                        prev = lum;
                    }
                    lines.Add($"shimmer {r.name}: {ShimmerSteps} steps of {stepHours * 60f:F3} game min, light rotated {rotations} times, {changed} steps with any pixel change > 0.02, mean {100f * pixels / ShimmerSteps:F2}% pixels changed per step, worst 12 px block change {worst:F4}");
                }
            }
            finally
            {
                cam.targetTexture = null;
                Object.DestroyImmediate(rt);
                Object.DestroyImmediate(tex);
                asset.mainLightShadowmapResolution = res;
                SoftQuality(asset, soft);
                DayNightSystem.SunQuantDeg = quant;
                PinClock(false);
            }
            if (GameStatus.Line("terrain", out var t)) lines.Add(t);
            GameStatus.Lines["~sunshimmer"] = string.Join("\n", lines);
        }
    }
}
