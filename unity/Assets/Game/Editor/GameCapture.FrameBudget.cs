using System.Collections.Generic;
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
        static readonly int BudgetH = int.TryParse(System.Environment.GetEnvironmentVariable("STABBY_BUDGET_LINES"), out int lines) && lines >= 360 ? lines : 2160, BudgetW = BudgetH * 16 / 9;

        static readonly string[] BudgetLayers = { "strata", "clouds", "foliage", "impostors", "grass", "water" };
        static readonly string[] FoliageLayers = { "wind", "limb", "foliageshadow", "shadowclip", "smallshadow", "impearly" };
        static readonly string[] FoliagePixelLayers = { "bark", "moss", "lichen", "leafdetail", "a2m", "leafcards" };
        static readonly string[] BaseLayers = { "shadows", "cascades", "shadowres", "terrain", "terrainflat", "detail", "detailfoliage", "post", "sky", "copies", "hdr", "scale75" };
        static readonly string[] TerrainLayers = { "walldetail", "parallax", "relief", "wallbeds", "rocknoise", "coats", "litter", "micro", "floorcover", "prelude", "earth", "wet", "blade", "lookup", "coatbump", "parallax2", "", "", "", "rock", "patterns", "stones" };
        static int budgetTmProbe;
        static readonly string[] ShadowLayers = { "castterrain", "castobjects", "castcreatures", "castwater", "cascade0", "cascade1", "cascade2", "cascade3", "terraincast", "castall", "softshadow", "castlevel0", "castlevel1", "castlevel2", "castlevel3", "castlevel4", "castlevel5", "castlevel6", "castlevel7", "castlevel8" };
        static readonly string[] FrameLayers = { "terraincast", "smallshadow", "castall", "castlevel0", "castlevel1", "castlevel2", "castlevel3", "castlevel4", "castlevel5", "castlevel6", "castlevel7", "castlevel8" };
        static int budgetCastProbe;

        static System.Collections.IEnumerator FrameBudgetTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            Ground ground = default;
            GeneratedWorld map = null;
            ObjectField field = null;
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                map = w.GetExistingSystemManaged<ClientMapSystem>()?.Map;
                field = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field;
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() == 1) ground = q.GetSingleton<Ground>();
            }
            if (map == null || field == null || !ground.Blob.IsCreated) { GameStatus.Lines["~budget"] = GameStatus.Failure = "budget: no map, field or ground"; yield break; }
            cam.fieldOfView = 60f;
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
            budgetViews = views;
            budgetPoses = poses.Count > 0;
            for (int v = 0; v < views.Length; v++)
            {
                string name = views[v];
                for (var w = ShowHour(SlotHour, SlotMoon); w.MoveNext();) yield return null;
                bool aimed = true;
                bool rule = poses.Count > 0 && poses[v].Rule;
                if (rule) aimed = DensityAim(cam, name, ground, map, plans);
                else if (poses.Count > 0) cam.transform.SetPositionAndRotation(poses[v].Eye(ground), poses[v].Rotation);
                else if (v == 0) aimed = AimMeadow(cam);
                else if (v == 1) { aimed = AimBiome(cam, "temperate-forest") && AimForest(cam, "temperate-forest", 2); cam.transform.rotation = Quaternion.Euler(4f, cam.transform.eulerAngles.y, 0f); }
                else if (v == 2) aimed = AimValleyCanyon(cam, ground, map);
                else if (v == 3) aimed = AimLake(cam);
                else if (v == 4) { for (var w = SkyView(cam, null, lines, peak, PinnedMidday, SkyDef.FullMoon, name, false, 90f, 0.12f); w.MoveNext();) yield return null; }
                else { PrecipSystem.PinnedCover = 0.9f; for (var w = DeckView(cam, null, lines, name); w.MoveNext();) yield return null; }
                if (!aimed) { lines.Add($"budget {name}: no view"); continue; }
                lines.Add($"budget pose {ViewPose.Of(name, rule, ground, cam.transform)}");
                for (var w = Settle(v < 4 || poses.Count > 0 ? 240 : 0); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, $"budget-{name}");
                Shot(cam, dir, $"budget-{name}-1080", 1920, 1080);
                var passes = new string[1];
                for (var w = GpuPasses(cam, passes); w.MoveNext();) yield return w.Current;
                Vector4 farTier = Shader.GetGlobalVector("_StabbyFarTier"), surface = Shader.GetGlobalVector("_StabbySurface");
                lines.Add($"budget {name} gpu passes: {passes[0]}; far tier {farTier}, surface {surface}");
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
                    parts.Add($"{layer} {d:F2} (on {on[BudgetPairs / 2]:F2}, off {off[BudgetPairs / 2]:F2})");
                    budgetSum = sum;
                    Progress();
                }
                var split = new string[1];
                for (var w = BudgetExtras(cam, split); w.MoveNext();) yield return w.Current;
                lines.Add(BudgetHead(name, baseMs, parts, sum) + $", {split[0]}, eye {p.x:F0},{p.y:F0},{p.z:F0}, objects pending {ObjectViewSystem.Pending}, {GrassViewSystem.Counts()}, {(GameStatus.Live.TryGetValue("terrain", out var terrain) ? terrain() : "no terrain")}");
                budgetView = -1;
                budgetDone = v + 1;
                GameStatus.Lines["~budget"] = string.Join("\n", lines);
                Progress();
                if (v == 5 && poses.Count == 0) PrecipSystem.PinnedCover = 0.45f;
            }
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
            if (!string.IsNullOrEmpty(only)) layers.RemoveAll(l => System.Array.IndexOf(only.Split(','), l) < 0);
            return layers;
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
        static (CameraOverrideOption, CameraOverrideOption)? budgetCopies;

        static System.Collections.IEnumerator GpuPasses(Camera cam, string[] into)
        {
            if (!SystemInfo.supportsGpuRecorder) { into[0] = "no gpu recorder"; yield break; }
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
                if ((d.Flags & Unity.Profiling.LowLevel.MarkerFlags.SampleGPU) == 0) continue;
                recs.Add((d.Name, ProfilerRecorder.StartNew(d.Category, d.Name, 64, ProfilerRecorderOptions.GpuRecorder | ProfilerRecorderOptions.SumAllSamplesInFrame)));
            }
            const int frames = 40;
            for (int k = 0; k < frames + 8; k++)
            {
                if (k < frames) { cam.targetTexture = rt; cam.Render(); cam.targetTexture = null; }
                yield return null;
            }
            var ms = new List<(string name, double ms, int n)>();
            foreach (var (name, rec) in recs)
            {
                var v = new List<double>();
                for (int i = 0; i < rec.Count; i++) { long x = rec.GetSample(i).Value; if (x > 0) v.Add(x / 1e6); }
                rec.Dispose();
                if (v.Count == 0) continue;
                v.Sort();
                ms.Add((name, v[v.Count / 2], v.Count));
            }
            UnityEngine.Profiling.Profiler.enabled = prof;
            Object.DestroyImmediate(rt);
            ms.Sort((a, b) => b.ms.CompareTo(a.ms));
            into[0] = $"{recs.Count} gpu markers, " + string.Join(", ", ms.FindAll(m => m.ms >= 0.05).ConvertAll(m => $"{m.name} {m.ms:F2} ({m.n})"));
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
                case "a2m":
                    foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                        if (m.shader != null && m.shader.name == "Stabby/Foliage") m.SetFloat("_A2M", off ? 0 : 1);
                    break;
                case "smallshadow": DetailView.SmallShadowRadius = off ? 1f : 0f; break;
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
                case "foliage":
                    if (off && budgetMask == null) { budgetMask = cam.cullingMask; cam.cullingMask = cam.cullingMask & ~(1 << ObjectViewSystem.FoliageLayer); }
                    if (!off && budgetMask != null) { cam.cullingMask = budgetMask.Value; budgetMask = null; }
                    Shader.SetGlobalFloat("_StabbyFoliageOff", f);
                    break;
            }
        }
    }
}
