using System.Collections.Generic;
using System.IO;
using Stabby.World;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Unity.Profiling;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const int BudgetPairs = 3;
        const float BudgetFov = 60f, BudgetFovNudge = 0.02f;
        static readonly float budgetHour = float.TryParse(System.Environment.GetEnvironmentVariable("STABBY_BUDGET_HOUR"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float hour) ? hour : SlotHour;
        static int BudgetH = int.TryParse(System.Environment.GetEnvironmentVariable("STABBY_BUDGET_LINES"), out int lines) && lines >= 360 ? lines : 2160;
        static int BudgetW => BudgetH * 16 / 9;

        static readonly string[] BudgetLayers = { "strata", "clouds", "foliage", "impostors", "grass", "water" };
        static readonly string[] FoliageLayers = { "wind", "limb", "foliageshadow", "shadowclip", "smallshadow", "impearly" };
        static readonly string[] FoliagePixelLayers = { "bark", "moss", "lichen", "leafdetail", "leafcards" };
        static readonly string[] BaseLayers = { "shadows", "cascades", "shadowres", "terrain", "terrainflat", "detail", "detailfoliage", "post", "sky", "copies", "hdr", "scale75" };
        static readonly string[] TerrainLayers = { "walldetail", "parallax", "relief", "wallbeds", "rocknoise", "coats", "litter", "micro", "floorcover", "prelude", "earth", "wet", "blade", "lookup", "coatbump", "parallax2", "", "", "", "rock", "patterns", "stones" };
        static int budgetTmProbe;
        static readonly string[] ShadowLayers = { "castterrain", "castobjects", "castcreatures", "castwater", "cascade0", "cascade1", "cascade2", "cascade3", "terraincast", "castall", "softshadow", "castlevel0", "castlevel1", "castlevel2", "castlevel3", "castlevel4", "castlevel5", "castlevel6", "castlevel7", "castlevel8", "castreach", "casttier", "castmain" };
        static readonly string[] AskedLayers = { "priming", "once" };
        static readonly string[] FrameLayers = { "terraincast", "smallshadow", "castall", "castlevel0", "castlevel1", "castlevel2", "castlevel3", "castlevel4", "castlevel5", "castlevel6", "castlevel7", "castlevel8", "castreach", "casttier", "castmain" };
        static int budgetCastProbe;

        static System.Collections.IEnumerator FrameBudgetTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            Ground ground = default;
            GeneratedWorld map = null;
            ObjectField field = null;
            TerrainViewDef mesh = null;
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                var sync = w.GetExistingSystemManaged<ClientMapSystem>();
                map = sync?.Map;
                mesh = sync?.Objects?.Terrain;
                field = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field;
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() == 1) ground = q.GetSingleton<Ground>();
            }
            if (map == null || field == null || !ground.Blob.IsCreated) { GameStatus.Lines["~budget"] = GameStatus.Failure = "budget: no map, field or ground"; yield break; }
            cam.fieldOfView = BudgetFov;
            PrecipSystem.PinnedPrecip = 0f;
            PrecipSystem.PinnedCover = 0.45f;
            int.TryParse(System.Environment.GetEnvironmentVariable("STABBY_TM_PROBE"), out budgetTmProbe);
            Shader.SetGlobalFloat("_StabbyTmProbe", budgetTmProbe);
            var lines = new List<string>();
            budgetLines = lines; budgetView = -1;
            var peak = PeakEye();
            string[] views = { "meadow", "forest", "canyon", "lake", "vista", "overcast" };
            var poses = new List<ViewPose>();
            System.Threading.Tasks.Task<TownPlan[]> plans = null;
            string posePath = System.Environment.GetEnvironmentVariable("STABBY_BUDGET_POSES");
            if (!string.IsNullOrEmpty(posePath))
            {
                poses = ViewPose.Read(posePath, out var bad);
                if (bad != null) { GameStatus.Lines["~budget"] = GameStatus.Failure = "budget: " + bad; yield break; }
                if (poses.Count == 0) { GameStatus.Lines["~budget"] = GameStatus.Failure = "budget: no pose in " + posePath; yield break; }
                views = poses.ConvertAll(q => q.Name).ToArray();
                if (poses.Exists(q => q.Rule))
                {
                    plans = System.Threading.Tasks.Task.Run(() => field.TownPlans());
                    while (!plans.IsCompleted) yield return null;
                }
            }
            var cases = new List<(float quads, int lines)>();
            float meshQuads = mesh?.QuadPixels ?? 0;
            int askedLines = BudgetH;
            DetailView.ToolLines = BudgetH;
            string caseText = System.Environment.GetEnvironmentVariable("STABBY_BUDGET_QUADS");
            if (!string.IsNullOrEmpty(caseText))
            {
                if (!BudgetCases(caseText, cases) || mesh == null || poses.Count == 0) { GameStatus.Lines["~budget"] = GameStatus.Failure = $"budget: STABBY_BUDGET_QUADS={caseText} must be terrain quad sizes from 1 to 100 pixels, written 10.8 or 10.8@810 for 810 lines, and needs STABBY_BUDGET_POSES"; yield break; }
                var names = new List<string>();
                var each = new List<ViewPose>();
                foreach (var pose in poses)
                    foreach (var (quads, rows) in cases)
                    {
                        names.Add($"{pose.Name}-q{quads.ToString(System.Globalization.CultureInfo.InvariantCulture)}{(rows == askedLines ? "" : "-" + rows)}");
                        each.Add(pose);
                    }
                (views, poses) = (names.ToArray(), each);
            }
            bool gpuRows = System.Environment.GetEnvironmentVariable("STABBY_BUDGET_GPU") == "1";
            string blocks = System.Environment.GetEnvironmentVariable("STABBY_BUDGET_BLOCKS");
            budgetViews = views;
            budgetPoses = poses.Count > 0;
            for (int v = 0; v < views.Length; v++)
            {
                string name = views[v], pose = poses.Count > 0 ? poses[v].Name : name;
                for (var w = ShowHour(budgetHour, SlotMoon); w.MoveNext();) yield return null;
                bool aimed = true;
                bool rule = poses.Count > 0 && poses[v].Rule;
                if (rule) aimed = DensityAim(cam, pose, ground, map, plans);
                else if (poses.Count > 0) cam.transform.SetPositionAndRotation(poses[v].Eye(ground), poses[v].Rotation);
                else if (v == 0) aimed = AimMeadow(cam);
                else if (v == 1) { aimed = AimBiome(cam, "temperate-forest") && AimForest(cam, "temperate-forest", 2); cam.transform.rotation = Quaternion.Euler(4f, cam.transform.eulerAngles.y, 0f); }
                else if (v == 2) aimed = AimValleyCanyon(cam, ground, map);
                else if (v == 3) aimed = AimLake(cam);
                else if (v == 4) { for (var w = SkyView(cam, null, lines, peak, PinnedMidday, SkyDef.FullMoon, name, false, 90f, 0.12f); w.MoveNext();) yield return null; }
                else { PrecipSystem.PinnedCover = 0.9f; for (var w = DeckView(cam, null, lines, name); w.MoveNext();) yield return null; }
                if (!aimed) { lines.Add($"budget {name}: no view"); continue; }
                lines.Add($"budget pose {ViewPose.Of(pose, rule, ground, cam.transform)}");
                if (cases.Count > 0) for (var w = BudgetMesh(cam, mesh, cases[v % cases.Count]); w.MoveNext();) yield return null;
                for (var w = Settle(v < 4 || poses.Count > 0 ? 240 : 0); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, $"budget-{name}");
                Shot(cam, dir, $"budget-{name}-1080", 1920, 1080);
                var passes = new string[1];
                for (var w = GpuPasses(cam, passes); w.MoveNext();) yield return w.Current;
                Vector4 farTier = Shader.GetGlobalVector("_StabbyFarTier"), surface = Shader.GetGlobalVector("_StabbySurface");
                lines.Add($"budget {name} gpu passes: {passes[0]}; far tier {farTier}, surface {surface}");
                if (System.Environment.GetEnvironmentVariable("STABBY_BUDGET_TALLY") == "1")
                    foreach (string without in new[] { "", "castreach", "casttier", "castmain" })
                    {
                        BudgetLayer(cam, without, true);
                        BudgetBench(cam, "", false);
                        yield return null;
                        ObjectInstances.Tallying = true;
                        BudgetBench(cam, "", false);
                        ObjectInstances.Tallying = false;
                        foreach (var w in Unity.Entities.World.All) if (w.Name == GameSettings.ViewClient) w.GetExistingSystemManaged<ObjectViewSystem>()?.DrawTally(without == "" ? name : name + " no " + without, lines);
                        for (var w = GpuPasses(cam, passes); w.MoveNext();) yield return w.Current;
                        lines.Add($"tally {name} no {without} gpu: {passes[0]}");
                        var jobs = new List<(string name, double ms, int n)>();
                        for (var w = Markers(cam, 24, jobs, "VisJob", "EmitJob", "LodJob"); w.MoveNext();) yield return w.Current;
                        lines.Add($"tally {name} no {without} cpu: " + string.Join(", ", jobs.ConvertAll(j => $"{j.name} {j.ms:F3} ms")));
                        BudgetLayer(cam, without, false);
                    }
                var p = cam.transform.position;
                var baseMs = new List<double>();
                var parts = new List<string>();
                double sum = 0;
                var layers = BudgetLayerNames(v, poses.Count > 0);
                budgetView = v; budgetName = name; budgetLayersNow = layers; budgetParts = parts; budgetBase = baseMs; budgetSum = 0; budgetEyeNow = p;
                foreach (var layer in layers)
                {
                    var on = new double[BudgetPairs];
                    var off = new double[BudgetPairs];
                    for (int k = 0; k < BudgetPairs; k++)
                    {
                        bool offFirst = (k & 1) == 1;
                        bool frames = System.Array.IndexOf(FrameLayers, layer) >= 0;
                        BudgetLayer(cam, layer, offFirst);
                        if (frames) for (int f = 0; f < 8; f++) yield return null;
                        double a = BudgetBench(cam, layer, offFirst);
                        BudgetLayer(cam, layer, !offFirst);
                        if (frames) for (int f = 0; f < 8; f++) yield return null;
                        double b = BudgetBench(cam, layer, !offFirst);
                        BudgetLayer(cam, layer, false);
                        if (frames) for (int f = 0; f < 8; f++) yield return null;
                        on[k] = offFirst ? b : a;
                        off[k] = offFirst ? a : b;
                        yield return null;
                    }
                    string shots = System.Environment.GetEnvironmentVariable("STABBY_BUDGET_SHOTS");
                    if (!string.IsNullOrEmpty(shots) && System.Array.IndexOf(shots.Split(','), layer) >= 0)
                    {
                        Shot(cam, dir, $"budget-{name}-{layer}-on", BudgetW, BudgetH);
                        BudgetLayer(cam, layer, true);
                        for (int f = 0; f < 8; f++) yield return null;
                        Shot(cam, dir, $"budget-{name}-{layer}-off", BudgetW, BudgetH);
                        BudgetLayer(cam, layer, false);
                        for (int f = 0; f < 8; f++) yield return null;
                    }
                    baseMs.AddRange(on);
                    System.Array.Sort(on);
                    System.Array.Sort(off);
                    double d = on[BudgetPairs / 2] - off[BudgetPairs / 2];
                    if (System.Array.IndexOf(BudgetLayers, layer) >= 0 && layer != "impostors") sum += d;
                    var gpu = new string[1];
                    if (gpuRows) for (var w = GpuRow(cam, layer, gpu); w.MoveNext();) yield return w.Current;
                    parts.Add($"{layer} {d:F2} (on {on[BudgetPairs / 2]:F2}, off {off[BudgetPairs / 2]:F2}{gpu[0]})");
                    budgetSum = sum;
                    Progress();
                }
                var split = new string[1];
                for (var w = BudgetExtras(cam, split); w.MoveNext();) yield return w.Current;
                lines.Add(BudgetHead(name, baseMs, parts, sum) + $", {split[0]}, eye {p.x:F0},{p.y:F0},{p.z:F0}, objects pending {ObjectViewSystem.Pending}, {GrassViewSystem.Counts()}, {(GameStatus.Live.TryGetValue("terrain", out var terrain) ? terrain() : "no terrain")}");
                if (!string.IsNullOrEmpty(blocks)) lines.Add($"budget {name} {TerrainBlocks(cam, blocks == "dump" && BudgetH == askedLines ? Path.Combine(dir, "blocks-" + name) : null)}");
                budgetView = -1;
                budgetDone = v + 1;
                GameStatus.Lines["~budget"] = string.Join("\n", lines);
                Progress();
                if (v == 5 && poses.Count == 0) PrecipSystem.PinnedCover = 0.45f;
            }
            BudgetH = askedLines;
            DetailView.ToolLines = ShotLines;
            if (mesh != null) mesh.QuadPixels = meshQuads;
            for (var w = ShowHour(PinnedMidday); w.MoveNext();) yield return null;
            PrecipSystem.PinnedPrecip = null;
            PrecipSystem.PinnedCover = null;
            lines.Add(BudgetMissing());
            GameStatus.Lines["~budget"] = string.Join("\n", lines);
        }

        static List<string> budgetLines, budgetLayersNow, budgetParts;
        static List<double> budgetBase;
        static string[] budgetViews;
        static string budgetName;
        static bool budgetPoses;
        static int budgetView = -1, budgetDone;
        static double budgetSum;
        static Vector3 budgetEyeNow;

        static List<string> BudgetLayerNames(int v, bool posed)
        {
            var layers = new List<string>(BudgetLayers);
            if (v == 5 && !posed) layers.Add("deckfog");
            layers.AddRange(BaseLayers);
            layers.AddRange(FoliageLayers);
            layers.AddRange(FoliagePixelLayers);
            layers.AddRange(System.Array.FindAll(TerrainLayers, l => l.Length > 0));
            layers.AddRange(ShadowLayers);
            string only = System.Environment.GetEnvironmentVariable("STABBY_BUDGET_LAYERS");
            if (string.IsNullOrEmpty(only)) return layers;
            layers.AddRange(AskedLayers);
            layers.RemoveAll(l => System.Array.IndexOf(only.Split(','), l) < 0);
            return layers;
        }

        static bool BudgetCases(string text, List<(float quads, int lines)> into)
        {
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            foreach (var word in text.Split(','))
            {
                var p = word.Split('@');
                int rows = BudgetH;
                if (p.Length > 2 || !float.TryParse(p[0], System.Globalization.NumberStyles.Float, culture, out float quads) || !(quads >= 1 && quads <= 100)) return false;
                if (p.Length == 2 && (!int.TryParse(p[1], System.Globalization.NumberStyles.Integer, culture, out rows) || rows < 360)) return false;
                into.Add((quads, rows));
            }
            return true;
        }

        static System.Collections.IEnumerator BudgetMesh(Camera cam, TerrainViewDef mesh, (float quads, int lines) at)
        {
            mesh.QuadPixels = at.quads;
            BudgetH = at.lines;
            DetailView.ToolLines = BudgetH;
            cam.fieldOfView = BudgetFov + BudgetFovNudge;
            for (var w = Settle(8); w.MoveNext();) yield return null;
            cam.fieldOfView = BudgetFov;
        }

        static string BudgetHead(string name, List<double> baseMs, List<string> parts, double sum)
        {
            var all = new List<double>(baseMs);
            if (all.Count == 0) all.Add(0);
            all.Sort();
            double med = all[all.Count / 2];
            return $"budget {name} {BudgetH}p: base {med:F2} ms ({all[0]:F2}-{all[all.Count - 1]:F2}), deltas {string.Join(", ", parts)}, sum {sum:F2} ({100 * sum / System.Math.Max(med, 0.01):F0}% of base)";
        }

        static string BudgetMissing()
        {
            int rows = 0;
            var who = new List<string>();
            int first = budgetDone;
            if (budgetView >= 0)
            {
                var left = budgetLayersNow.FindAll(l => !budgetParts.Exists(x => x.StartsWith(l + " ")));
                rows += left.Count + 1;
                who.Add($"{budgetName}: {(left.Count > 0 ? string.Join("/", left) + " and " : "")}extras");
                first = budgetView + 1;
            }
            for (int v = first; budgetViews != null && v < budgetViews.Length; v++)
            {
                int n = BudgetLayerNames(v, budgetPoses).Count + 1;
                rows += n;
                who.Add($"{budgetViews[v]}: all {n}");
            }
            return rows == 0 ? "budget not measured: 0 rows" : $"budget not measured: {rows} rows ({string.Join("; ", who)})";
        }

        public static void BudgetPartial()
        {
            if (budgetLines == null) return;
            if (budgetView >= 0 && budgetParts.Count > 0) budgetLines.Add(BudgetHead(budgetName, budgetBase, budgetParts, budgetSum) + $", partial: timed out, eye {budgetEyeNow.x:F0},{budgetEyeNow.y:F0},{budgetEyeNow.z:F0}");
            budgetLines.Add(BudgetMissing());
            GameStatus.Lines["~budget"] = string.Join("\n", budgetLines);
        }

        static int? budgetMask;
        static LightShadows? budgetShadows;
        static int? budgetCascades, budgetShadowRes;
        static CameraClearFlags? budgetClear;
        static bool? budgetPost, budgetHdr;
        static DepthPrimingMode? budgetPriming;
        static (CameraOverrideOption, CameraOverrideOption)? budgetCopies;

        static System.Collections.IEnumerator GpuPasses(Camera cam, string[] into)
        {
            var ms = new List<(string name, double ms, int n)>();
            for (var w = GpuMarkers(cam, 40, ms); w.MoveNext();) yield return w.Current;
            into[0] = !SystemInfo.supportsGpuRecorder ? "no gpu recorder" : $"{budgetMarkers} gpu markers, " + string.Join(", ", ms.FindAll(m => m.ms >= 0.05).ConvertAll(m => $"{m.name} {m.ms:F2} ({m.n})"));
        }

        static System.Collections.IEnumerator GpuRow(Camera cam, string layer, string[] into)
        {
            var ms = new List<(string name, double ms, int n)>();
            var sum = new double[GpuRowPasses.Length, 2];
            foreach (bool off in new[] { false, true, true, false })
            {
                BudgetLayer(cam, layer, off);
                for (var w = GpuMarkers(cam, 24, ms); w.MoveNext();) yield return w.Current;
                for (int p = 0; p < GpuRowPasses.Length; p++) sum[p, off ? 1 : 0] += 0.5 * ms.Find(m => m.name == GpuRowPasses[p]).ms;
            }
            BudgetLayer(cam, layer, false);
            double saves = 0;
            var rows = new List<string>();
            for (int p = 0; p < GpuRowPasses.Length; p++)
            {
                if (p < GpuRowPasses.Length - 1) saves += sum[p, 0] - sum[p, 1];
                if (sum[p, 0] + sum[p, 1] > 0) rows.Add($"{GpuRowNames[p]} on {sum[p, 0]:F3} off {sum[p, 1]:F3}");
            }
            into[0] = $", gpu saves {saves:F3}: {string.Join(", ", rows)}";
        }

        static readonly string[] GpuRowPasses = { "DrawOpaqueObjects", "DepthPrepass", GroundOnce.TargetPass, GroundOnce.ShadePass, "UniversalRenderPipeline.RenderSingleCameraInternal: Camera" };
        static readonly string[] GpuRowNames = { "opaque", "prepass", "ground targets", "ground shade", "whole camera" };
        static int budgetMarkers;

        static System.Collections.IEnumerator GpuMarkers(Camera cam, int frames, List<(string name, double ms, int n)> into) => Markers(cam, frames, into);

        static System.Collections.IEnumerator Markers(Camera cam, int frames, List<(string name, double ms, int n)> into, params string[] jobs)
        {
            into.Clear();
            bool gpu = jobs.Length == 0;
            if (gpu && !SystemInfo.supportsGpuRecorder) yield break;
            bool prof = UnityEngine.Profiling.Profiler.enabled;
            UnityEngine.Profiling.Profiler.enabled = true;
            var rt = new RenderTexture(BudgetW, BudgetH, 24);
            cam.targetTexture = rt;
            cam.Render();
            cam.targetTexture = null;
            yield return null;
            var handles = new List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle>();
            Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetAvailable(handles);
            var recs = new List<(string name, ProfilerRecorder rec)>();
            foreach (var hd in handles)
            {
                var d = Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(hd);
                if (gpu ? (d.Flags & Unity.Profiling.LowLevel.MarkerFlags.SampleGPU) == 0 : !System.Array.Exists(jobs, j => d.Name.Contains(j))) continue;
                recs.Add((d.Name, ProfilerRecorder.StartNew(d.Category, d.Name, 64, (gpu ? ProfilerRecorderOptions.GpuRecorder : ProfilerRecorderOptions.Default) | ProfilerRecorderOptions.SumAllSamplesInFrame)));
            }
            for (int k = 0; k < frames + 8; k++)
            {
                if (k < frames) { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
                yield return null;
            }
            foreach (var (name, rec) in recs)
            {
                var v = new List<double>();
                for (int i = 0; i < rec.Count; i++) { long x = rec.GetSample(i).Value; if (x > 0) v.Add(x / 1e6); }
                rec.Dispose();
                if (v.Count == 0) continue;
                v.Sort();
                into.Add((name, v[v.Count / 2], v.Count));
            }
            UnityEngine.Profiling.Profiler.enabled = prof;
            Object.DestroyImmediate(rt);
            into.Sort((a, b) => b.ms.CompareTo(a.ms));
            if (gpu) budgetMarkers = recs.Count;
        }

        static Light BudgetSun() => RenderSettings.sun != null ? RenderSettings.sun : System.Array.Find(Object.FindObjectsByType<Light>(), l => l.type == LightType.Directional);

        static double BudgetBench(Camera cam, string layer, bool off) => layer == "scale75" && off ? BenchAt(cam, BudgetW * 3 / 4, BudgetH * 3 / 4) : BenchAt(cam, BudgetW, BudgetH);

        static (double total, double render, double read) BenchSplit(Camera cam, int w, int h)
        {
            RequirePinnedTime("bench");
            GameStatus.ToolFrame = Time.frameCount;
            var rt = new RenderTexture(w, h, 24);
            var px = new Texture2D(1, 1, TextureFormat.RGB24, false);
            cam.targetTexture = rt;
            RenderTexture.active = rt;
            for (int k = 0; k < 5; k++) cam.Render();
            px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0);
            const int frames = 60;
            var render = new System.Diagnostics.Stopwatch();
            var read = new System.Diagnostics.Stopwatch();
            var all = System.Diagnostics.Stopwatch.StartNew();
            for (int k = 0; k < frames; k++)
            {
                render.Start(); cam.Render(); render.Stop();
                read.Start(); px.ReadPixels(new Rect(0, 0, 1, 1), 0, 0); read.Stop();
            }
            var r = (all.Elapsed.TotalMilliseconds / frames, render.Elapsed.TotalMilliseconds / frames, read.Elapsed.TotalMilliseconds / frames);
            RenderTexture.active = null;
            cam.targetTexture = null;
            Object.DestroyImmediate(rt);
            Object.DestroyImmediate(px);
            return r;
        }

        static System.Collections.IEnumerator BudgetExtras(Camera cam, string[] into)
        {
            var asset = UniversalRenderPipeline.asset;
            var data = cam.GetUniversalAdditionalCameraData();
            var sun = BudgetSun();
            var full = new List<(double, double, double)>();
            var empty = new List<(double, double, double)>();
            int mask = cam.cullingMask;
            var clear = cam.clearFlags;
            bool post = data.renderPostProcessing;
            for (int k = 0; k < BudgetPairs; k++)
            {
                full.Add(BenchSplit(cam, BudgetW, BudgetH));
                cam.cullingMask = 0;
                cam.clearFlags = CameraClearFlags.SolidColor;
                data.renderPostProcessing = false;
                empty.Add(BenchSplit(cam, BudgetW, BudgetH));
                cam.cullingMask = mask;
                cam.clearFlags = clear;
                data.renderPostProcessing = post;
                yield return null;
            }
            full.Sort();
            empty.Sort();
            var f = full[BudgetPairs / 2];
            var e = empty[BudgetPairs / 2];
            into[0] = $"split total {f.Item1:F2} = render call {f.Item2:F2} + readback wait {f.Item3:F2}; empty frame {e.Item1:F2} (render {e.Item2:F2}, readback {e.Item3:F2}); shadows {(sun != null ? sun.shadows.ToString() : "no sun")} dist {asset.shadowDistance:F0} m cascades {asset.shadowCascadeCount} res {asset.mainLightShadowmapResolution} soft {asset.supportsSoftShadows}, msaa {asset.msaaSampleCount}, scale {asset.renderScale:F2}, hdr {cam.allowHDR && asset.supportsHDR}, post {data.renderPostProcessing}, depth tex {data.requiresDepthTexture}, opaque tex {data.requiresColorTexture}";
        }

        static void BudgetLayer(Camera cam, string layer, bool off)
        {
            float f = off ? 1 : 0;
            switch (layer)
            {
                case "strata": Shader.SetGlobalFloat("_StabbyWallStrataOff", f); break;
                case "clouds": Shader.SetGlobalFloat(CloudsOffId, f); break;
                case "impostors": Shader.SetGlobalFloat("_StabbyImpostorOff", f); break;
                case "grass": GrassViewSystem.Paused = off; break;
                case "water": Shader.SetGlobalFloat("_StabbyWaterOff", f); break;
                case "deckfog": CloudMap.DeckFogOff = off; break;
                case "wind": Shader.SetGlobalFloat("_StabbyFoliageWindOff", f); break;
                case "limb": Shader.SetGlobalFloat("_StabbyFoliageLimbOff", f); break;
                case "foliageshadow": Shader.SetGlobalFloat("_StabbyFoliageShadowOff", f); break;
                case "shadowclip": Shader.SetGlobalFloat("_StabbyFoliageShadowClipOff", f); break;
                case "bark": Shader.SetGlobalFloat("_StabbyFoliageBarkOff", f); break;
                case "moss": Shader.SetGlobalFloat("_StabbyFoliageMossOff", f); break;
                case "lichen": Shader.SetGlobalFloat("_StabbyFoliageLichenOff", f); break;
                case "leafdetail": Shader.SetGlobalFloat("_StabbyFoliageLeafDetailOff", f); break;
                case "leafcards": Shader.SetGlobalFloat("_StabbyFoliageLeafOff", f); break;
                case "smallshadow": DetailView.SmallShadowRadius = off ? 1f : 0f; break;
                case "castreach": ObjectInstances.CastReach = !off; break;
                case "castmain": BudgetLayer(cam, "castreach", off); BudgetLayer(cam, "casttier", off); break;
                case "casttier": ObjectInstances.CastTiers = !off; break;
                case "impearly": DetailView.ImpostorScale = off ? 2f : 1f; break;
                case "terrain": Shader.SetGlobalFloat("_StabbyTerrainOff", off ? 1 : 0); break;
                case "terrainflat": Shader.SetGlobalFloat("_StabbyTerrainOff", off ? 2 : 0); break;
                case "detail": Shader.SetGlobalFloat("_StabbyDetailOff", f); break;
                case "detailfoliage": BudgetLayer(cam, "detail", off); BudgetLayer(cam, "foliage", off); break;
                case "terraincast": TerrainViewSystem.Casting = !off; break;
                case "castlevel0": case "castlevel1": case "castlevel2": case "castlevel3": case "castlevel4": case "castlevel5": case "castlevel6": case "castlevel7": case "castlevel8":
                    {
                        int bit = 1 << (layer[9] - '0');
                        TerrainViewSystem.CastMask = off ? TerrainViewSystem.CastMask & ~bit : TerrainViewSystem.CastMask | bit;
                        break;
                    }
                case "castall":
                    TerrainViewSystem.Casting = !off;
                    Shader.SetGlobalFloat("_StabbyCastProbe", off ? 15 : budgetCastProbe);
                    Shader.SetGlobalFloat("_StabbyFoliageShadowOff", f);
                    break;
                case "softshadow":
                    {
                        var sun = BudgetSun();
                        if (sun == null) break;
                        if (off && budgetShadows == null) { budgetShadows = sun.shadows; sun.shadows = LightShadows.Hard; }
                        if (!off && budgetShadows != null) { sun.shadows = budgetShadows.Value; budgetShadows = null; }
                        break;
                    }
                case "castterrain": case "castobjects": case "castcreatures": case "castwater":
                case "cascade0": case "cascade1": case "cascade2": case "cascade3":
                    {
                        int bit = 1 << System.Array.IndexOf(ShadowLayers, layer);
                        budgetCastProbe = off ? budgetCastProbe | bit : budgetCastProbe & ~bit;
                        Shader.SetGlobalFloat("_StabbyCastProbe", budgetCastProbe);
                        break;
                    }
                default:
                    {
                        int i = System.Array.IndexOf(TerrainLayers, layer);
                        if (i < 0) break;
                        budgetTmProbe = off ? budgetTmProbe | (1 << i) : budgetTmProbe & ~(1 << i);
                        Shader.SetGlobalFloat("_StabbyTmProbe", budgetTmProbe);
                        break;
                    }
                case "shadows":
                    {
                        var sun = BudgetSun();
                        if (sun == null) break;
                        if (off && budgetShadows == null) { budgetShadows = sun.shadows; sun.shadows = LightShadows.None; }
                        if (!off && budgetShadows != null) { sun.shadows = budgetShadows.Value; budgetShadows = null; }
                        break;
                    }
                case "cascades":
                    {
                        var asset = UniversalRenderPipeline.asset;
                        if (off && budgetCascades == null) { budgetCascades = asset.shadowCascadeCount; asset.shadowCascadeCount = 1; }
                        if (!off && budgetCascades != null) { asset.shadowCascadeCount = budgetCascades.Value; budgetCascades = null; }
                        break;
                    }
                case "shadowres":
                    {
                        var asset = UniversalRenderPipeline.asset;
                        if (off && budgetShadowRes == null) { budgetShadowRes = asset.mainLightShadowmapResolution; asset.mainLightShadowmapResolution = budgetShadowRes.Value / 2; }
                        if (!off && budgetShadowRes != null) { asset.mainLightShadowmapResolution = budgetShadowRes.Value; budgetShadowRes = null; }
                        break;
                    }
                case "sky":
                    if (off && budgetClear == null) { budgetClear = cam.clearFlags; cam.clearFlags = CameraClearFlags.SolidColor; }
                    if (!off && budgetClear != null) { cam.clearFlags = budgetClear.Value; budgetClear = null; }
                    break;
                case "post":
                    {
                        var data = cam.GetUniversalAdditionalCameraData();
                        if (off && budgetPost == null) { budgetPost = data.renderPostProcessing; data.renderPostProcessing = false; }
                        if (!off && budgetPost != null) { data.renderPostProcessing = budgetPost.Value; budgetPost = null; }
                        break;
                    }
                case "hdr":
                    if (off && budgetHdr == null) { budgetHdr = cam.allowHDR; cam.allowHDR = false; }
                    if (!off && budgetHdr != null) { cam.allowHDR = budgetHdr.Value; budgetHdr = null; }
                    break;
                case "copies":
                    {
                        var data = cam.GetUniversalAdditionalCameraData();
                        if (off && budgetCopies == null) { budgetCopies = (data.requiresDepthOption, data.requiresColorOption); data.requiresDepthOption = CameraOverrideOption.Off; data.requiresColorOption = CameraOverrideOption.Off; }
                        if (!off && budgetCopies != null) { (data.requiresDepthOption, data.requiresColorOption) = budgetCopies.Value; budgetCopies = null; }
                        break;
                    }
                case "once": GroundOnce.On = off; break;
                case "priming":
                    {
                        if (!(cam.GetUniversalAdditionalCameraData().scriptableRenderer is UniversalRenderer renderer)) break;
                        if (off && budgetPriming == null) { budgetPriming = renderer.depthPrimingMode; renderer.depthPrimingMode = DepthPrimingMode.Disabled; }
                        if (!off && budgetPriming != null) { renderer.depthPrimingMode = budgetPriming.Value; budgetPriming = null; }
                        break;
                    }
                case "foliage":
                    if (off && budgetMask == null) { budgetMask = cam.cullingMask; cam.cullingMask = cam.cullingMask & ~(1 << ObjectViewSystem.FoliageLayer); }
                    if (!off && budgetMask != null) { cam.cullingMask = budgetMask.Value; budgetMask = null; }
                    Shader.SetGlobalFloat("_StabbyFoliageOff", f);
                    break;
            }
        }
    }
}
