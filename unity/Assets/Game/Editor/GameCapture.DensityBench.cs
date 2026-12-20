using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using Stabby.World;
using Unity.Profiling;
using Unity.Profiling.LowLevel.Unsafe;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const int DensityW = 1920, DensityH = 1080, DensityFrames = 120, DensityRounds = 100;
        static readonly string[] DensityViews = { "forest", "settlement", "town", "canyon", "nearcliff", "mixed", "far", "foresthigh", "cityhigh", "river", "landscape", "landscapehigh", "sea" };
        static readonly string[] DensityNightViews = { "settlement", "town" };
        const float DensityNightHour = 23f, DensityStreetEyeM = 2.2f, DensitySeaUpM = 30f;
        const string DensityHeader = "seed,density,view,quality,width,height,aimed,eye_x,eye_y,eye_z,yaw,pitch,frame_ms,cpu_main_ms,gpu_frame_ms,ftm_cpu_ms,ftm_gpu_ms,render_ms,render_submit_ms,render_gpu_wait_ms,draw_calls,batches,setpass,triangles,shadow_draws,shadow_triangles,shadow_casters,eg_instances,eg_draw_commands,eg_batches,frustum_objects,resident_objects,object_entities,object_chunks,placed_objects,ecs_entities,managed_mb,native_mb,gfx_mb,system_mb,working_set_mb,playable_s,spawn_ready_s,eg_chunks,eg_gpu_mb,eg_upload_kb,eg_upload_max_kb,object_recollects,objsys_lod_ms,objsys_load_ms,eg_shadow_instances,eg_shadow_draw_commands,object_instances,instance_draws,instances_visible,instance_upload_max_kb,light_emitters,light_shadowed,light_unshadowed,light_glow,light_emissive,light_real,light_cores,light_job_ms,light_present_ms,travel_m,travel_frame_p50_ms,travel_frame_p99_ms,travel_frame_max_ms,travel_load_p99_ms,travel_load_max_ms,travel_hitches,travel_native_rise_mb,travel_cache_mb,travel_cache_rise_mb,frame_p99_ms,frame_max_ms,cpu_main_p99_ms,cpu_main_max_ms,render_p99_ms,render_max_ms,render_submit_p99_ms,render_submit_max_ms,render_gpu_wait_p99_ms,render_gpu_wait_max_ms,travel_unload_p99_ms,travel_unload_max_ms,travel_released_max,travel_chunks_unloaded,leave_m,leave_frame_p99_ms,leave_frame_max_ms,leave_load_max_ms,leave_unload_p99_ms,leave_unload_max_ms,leave_released_max,leave_released,leave_chunks_unloaded";

        static System.Collections.IEnumerator DensityBenchTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            Application.targetFrameRate = -1;
            QualitySettings.vSyncCount = 0;
            Ground ground = default;
            GeneratedWorld map = null;
            ObjectField field = null;
            Unity.Entities.World view = null;
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                view = w;
                map = w.GetExistingSystemManaged<ClientMapSystem>()?.Map;
                field = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field;
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() == 1) ground = q.GetSingleton<Ground>();
            }
            if (map == null || field == null || !ground.Blob.IsCreated) { GameStatus.Lines["~density"] = GameStatus.Failure = "density: no map, field or ground"; yield break; }
            var inv = CultureInfo.InvariantCulture;
            string seed = System.Environment.GetEnvironmentVariable("STABBY_SEED") ?? "0";
            string density = Stabby.Viewer.ContentFiles.ObjectDensity.ToString("0.###", inv);
            string root = Path.GetFullPath(Path.Combine(Application.dataPath, "..", ".."));
            string perf = System.Environment.GetEnvironmentVariable("STABBY_DENSITY_DIR");
            if (string.IsNullOrEmpty(perf)) perf = Path.Combine(root, "out", "perf");
            Directory.CreateDirectory(perf);
            string posesPath = Path.Combine(perf, $"density-poses-seed{seed}.txt");
            var poses = new Dictionary<string, float[]>();
            if (File.Exists(posesPath))
                foreach (var line in File.ReadAllLines(posesPath))
                {
                    var parts = line.Split(' ');
                    if (parts.Length == 9) poses[parts[0]] = parts.Skip(1).Select(s => float.Parse(s, inv)).ToArray();
                }
            bool pinned = poses.Count > 0;
            cam.fieldOfView = 60f;
            PrecipSystem.PinnedPrecip = 0f;
            PrecipSystem.PinnedCover = 0.45f;
            var plans = System.Threading.Tasks.Task.Run(() => field.TownPlans());
            while (!plans.IsCompleted) yield return null;
            string playable = StartupSeconds("~startup"), ready = StartupSeconds("~startup regions");
            var rows = new List<string>();
            var lines = new List<string>();
            Vector3 baseEye = default, baseFwd = Vector3.forward;
            bool haveBase = false;
            for (int v = 0; v < DensityViews.Length; v++)
            {
                string name = DensityViews[v];
                if (!DensityViewWanted(name)) continue;
                for (var w = ShowHour(SlotHour, SlotMoon); w.MoveNext();) yield return null;
                bool aimed;
                if (pinned && !TerrainPickedViews.Contains(name))
                {
                    if (poses.TryGetValue(name, out var p))
                    {
                        aimed = p[0] > 0;
                        if (aimed) cam.transform.SetPositionAndRotation(new Vector3(p[1], p[2], p[3]), new Quaternion(p[4], p[5], p[6], p[7]));
                    }
                    else aimed = DensityAim(cam, name, ground, map, plans, ref baseEye, ref baseFwd, ref haveBase);
                }
                else aimed = DensityAim(cam, name, ground, map, plans, ref baseEye, ref baseFwd, ref haveBase);
                var at = cam.transform;
                poses[name] = new[] { aimed ? 1f : 0f, at.position.x, at.position.y, at.position.z, at.rotation.x, at.rotation.y, at.rotation.z, at.rotation.w };
                if (TerrainPickedViews.Contains(name)) lines.Add($"density pose {name} " + string.Join(" ", poses[name].Select(f => f.ToString("R", inv))));
                if (!aimed) { rows.Add($"{seed},{density},{name},{GameSettings.GraphicsLevel},{DensityW},{DensityH},0" + new string(',', DensityHeader.Count(c => c == ',') - 6)); lines.Add($"density {name}: no view"); continue; }
                for (var w = WarpProbe(cam, name, poses.TryGetValue("town", out var warpFrom) && name != "town" ? warpFrom : null); w.MoveNext();) yield return null;
                int recollects0 = ObjectViewSystem.Recollects;
                for (var w = Settle(240); w.MoveNext();) yield return null;
                for (int k = 0; k < 1800 && ObjectViewSystem.Pending > 0; k++) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, $"density-{name}", 1280, 720);
                var frame = new double[DensityFrames];
                var cpuMain = new double[DensityFrames];
                var gpu = new double[DensityFrames];
                var ftmCpu = new List<double>();
                var ftmGpu = new List<double>();
                var timings = new FrameTiming[1];
                var loadRecs = ObjectMarkers(n => n == "ObjectView.LoadChunks");
                double loadSum = 0;
                using (var rc = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "CPU Main Thread Frame Time"))
                using (var rg = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "GPU Frame Time"))
                {
                    for (int k = 0; k < 10; k++) yield return null;
                    for (int k = 0; k < DensityFrames; k++)
                    {
                        FrameTimingManager.CaptureFrameTimings();
                        yield return null;
                        frame[k] = Time.unscaledDeltaTime * 1000.0;
                        cpuMain[k] = rc.LastValue / 1e6;
                        gpu[k] = rg.LastValue / 1e6;
                        foreach (var r in loadRecs) loadSum += r.LastValue / 1e6;
                        if (FrameTimingManager.GetLatestTimings(1, timings) == 1) { ftmCpu.Add(timings[0].cpuMainThreadFrameTime); ftmGpu.Add(timings[0].gpuFrameTime); }
                    }
                }
                double lodMs = TimeSystem<ObjectLodSystem>(view, 30);
                Debug.Log($"[density] {name} lod move ms {TimeLod(view, 30, false):F3} lod full ms {TimeLod(view, 30, true):F3}");
                foreach (var r in loadRecs) r.Dispose();
                var split = new (double total, double render, double read)[DensityRounds];
                for (int k = 0; k < DensityRounds; k++) { split[k] = BenchSplit(cam, DensityW, DensityH); yield return null; }
                var mid = split.OrderBy(s => s.total).ElementAt(DensityRounds / 2);
                var stats = new long[3, 5];
                var sun = BudgetSun();
                var eg = view.GetExistingSystemManaged<Unity.Rendering.EntitiesGraphicsSystem>();
                var egs = default(Unity.Rendering.EntitiesGraphicsStats);
                var egs1 = egs;
                int instDraws = 0, instVis = 0;
                bool prof = UnityEngine.Profiling.Profiler.enabled;
                UnityEngine.Profiling.Profiler.enabled = true;
                var rt = new RenderTexture(DensityW, DensityH, 24);
                var counters = new[] { "Draw Calls Count", "Batches Count", "SetPass Calls Count", "Triangles Count", "Shadow Casters Count" }.Select(cn => ProfilerRecorder.StartNew(ProfilerCategory.Render, cn)).ToArray();
                int mask = cam.cullingMask;
                var shadows = sun != null ? sun.shadows : LightShadows.None;
                for (int mode = 0; mode < 3; mode++)
                {
                    if (mode == 1 && sun != null) sun.shadows = LightShadows.None;
                    for (int k = 0; k < 6; k++)
                    {
                        if (mode == 2) cam.cullingMask = 0;
                        cam.targetTexture = rt;
                        cam.Render();
                        if (k >= 3)
                        {
                            if (mode == 0 && eg != null) egs = eg.Stats;
                            if (mode == 0) { instDraws = ObjectViewSystem.InstanceDraws; instVis = ObjectViewSystem.InstancesVisible; }
                            if (mode == 1 && eg != null) egs1 = eg.Stats;
                        }
                        cam.targetTexture = null;
                        cam.cullingMask = mask;
                        yield return null;
                        if (k >= 3) for (int i = 0; i < counters.Length; i++) stats[mode, i] = counters[i].LastValue;
                    }
                    if (sun != null) sun.shadows = shadows;
                }
                foreach (var r in counters) r.Dispose();
                UnityEngine.Profiling.Profiler.enabled = prof;
                Object.DestroyImmediate(rt);
                long Net(int mode, int i) => stats[mode, i] - stats[2, i];
                int frustum = FrustumObjects(view, cam);
                int entities = view.EntityManager.UniversalQuery.CalculateEntityCount();
                string Med(IEnumerable<double> xs) { var a = xs.OrderBy(x => x).ToArray(); return a.Length == 0 ? "" : a[a.Length / 2].ToString("F3", inv); }
                const double mb = 1024.0 * 1024.0;
                double managed = UnityEngine.Profiling.Profiler.GetMonoUsedSizeLong() / mb;
                double native = RecorderMb("Total Used Memory"), gfx = RecorderMb("Gfx Used Memory"), system = RecorderMb("System Used Memory");
                double working = System.Diagnostics.Process.GetCurrentProcess().WorkingSet64 / mb;
                var night = Enumerable.Repeat("", 9).ToArray();
                if (System.Array.IndexOf(DensityNightViews, name) >= 0)
                {
                    for (var w = ShowHour(DensityNightHour, SlotMoon); w.MoveNext();) yield return null;
                    var presenter = view.GetExistingSystemManaged<LightPresenterSystem>();
                    for (var w = Settle(90); w.MoveNext();) yield return null;
                    for (int k = 0; k < 600 && presenter.Fading; k++) yield return null;
                    Shot(cam, null, "warmup");
                    Shot(cam, dir, $"density-{name}-night", 1280, 720);
                    using var eq = view.EntityManager.CreateEntityQuery(typeof(LightEmitter));
                    using var bq = view.EntityManager.CreateEntityQuery(typeof(LightBudgetState));
                    var c = bq.CalculateEntityCount() == 1 ? bq.GetSingleton<LightBudgetState>().Counts : default;
                    int emitters = eq.CalculateEntityCount(), real = presenter.Real, cores = presenter.Cores;
                    double jobMs = TimeLights(view, 30), presentMs = TimePresenter(presenter, 30);
                    night = new[] { emitters.ToString(), c.Shadowed.ToString(), c.Unshadowed.ToString(), c.Glow.ToString(), c.Emissive.ToString(), real.ToString(), cores.ToString(), jobMs.ToString("F3", inv), presentMs.ToString("F3", inv) };
                    lines.Add($"density {name} x{density} night: emitters {emitters}, shadowed {c.Shadowed}, unshadowed {c.Unshadowed}, glow {c.Glow}, emissive {c.Emissive}, real {real}, cores {cores}, light jobs {jobMs:F3} ms, presenter {presentMs:F3} ms");
                }
                var e = at.eulerAngles;
                string Tail(IEnumerable<double> xs, double p) { var a = xs.OrderBy(x => x).ToArray(); return a.Length == 0 ? "" : a[System.Math.Min(a.Length - 1, (int)System.Math.Ceiling(p * a.Length) - 1)].ToString("F3", inv); }
                var cells = new[]
                {
                    seed, density, name, GameSettings.GraphicsLevel, DensityW.ToString(), DensityH.ToString(), "1",
                    at.position.x.ToString("F1", inv), at.position.y.ToString("F1", inv), at.position.z.ToString("F1", inv), e.y.ToString("F1", inv), e.x.ToString("F1", inv),
                    Med(frame), Med(cpuMain), Med(gpu), Med(ftmCpu), Med(ftmGpu),
                    mid.total.ToString("F3", inv), mid.render.ToString("F3", inv), mid.read.ToString("F3", inv),
                    Net(0, 0).ToString(), Net(0, 1).ToString(), Net(0, 2).ToString(), Net(0, 3).ToString(),
                    (stats[0, 0] - stats[1, 0]).ToString(), (stats[0, 3] - stats[1, 3]).ToString(), stats[0, 4].ToString(),
                    egs.RenderedInstanceCount.ToString(), egs.DrawCommandCount.ToString(), egs.BatchCount.ToString(),
                    frustum.ToString(), ObjectViewSystem.ObjectsHeld.ToString(), ObjectViewSystem.LiveEntities.ToString(), ObjectViewSystem.ChunksHeld.ToString(), "PLACED",
                    entities.ToString(), managed.ToString("F0", inv), native.ToString("F0", inv), gfx.ToString("F0", inv), system.ToString("F0", inv), working.ToString("F0", inv),
                    playable, ready,
                    egs.ChunkTotal.ToString(), (egs.BytesGPUMemoryUsed / mb).ToString("F1", inv), (egs.BytesGPUMemoryUploadedCurr / 1024.0).ToString("F1", inv), (egs.BytesGPUMemoryUploadedMax / 1024.0).ToString("F1", inv),
                    (ObjectViewSystem.Recollects - recollects0).ToString(), lodMs.ToString("F3", inv), (loadSum / DensityFrames).ToString("F3", inv),
                    (egs.RenderedInstanceCount - egs1.RenderedInstanceCount).ToString(), (egs.DrawCommandCount - egs1.DrawCommandCount).ToString(),
                    ObjectViewSystem.LiveInstances.ToString(), instDraws.ToString(), instVis.ToString(), (ObjectViewSystem.InstanceUploadPeak / 1024.0).ToString("F1", inv)
                }.Concat(night).ToList();
                var heads = DensityHeader.Split(',');
                while (cells.Count < System.Array.IndexOf(heads, "frame_p99_ms")) cells.Add("");
                cells.AddRange(new[]
                {
                    Tail(frame, 0.99), Tail(frame, 1), Tail(cpuMain, 0.99), Tail(cpuMain, 1),
                    Tail(split.Select(s => s.total), 0.99), Tail(split.Select(s => s.total), 1), Tail(split.Select(s => s.render), 0.99), Tail(split.Select(s => s.render), 1), Tail(split.Select(s => s.read), 0.99), Tail(split.Select(s => s.read), 1)
                });
                rows.Add(string.Join(",", cells));
                lines.Add($"density {name} x{density} tails: frame p99 {Tail(frame, 0.99)} max {Tail(frame, 1)} ms, submit p99 {Tail(split.Select(s => s.render), 0.99)} max {Tail(split.Select(s => s.render), 1)} ms, gpu wait p99 {Tail(split.Select(s => s.read), 0.99)} max {Tail(split.Select(s => s.read), 1)} ms over {DensityRounds} rounds");
                lines.Add($"density {name} x{density}: render {mid.total:F2} ms (submit {mid.render:F2}, gpu wait {mid.read:F2}), frame {Med(frame)} ms, eg instances {egs.RenderedInstanceCount}, eg draws {egs.DrawCommandCount}, eg shadow instances {egs.RenderedInstanceCount - egs1.RenderedInstanceCount}, eg shadow draws {egs.DrawCommandCount - egs1.DrawCommandCount}, frustum {frustum}, resident {ObjectViewSystem.ObjectsHeld}, object entities {ObjectViewSystem.LiveEntities}, instances {ObjectViewSystem.LiveInstances} ({instVis} visible in {instDraws} draws, upload peak {ObjectViewSystem.InstanceUploadPeak / 1024} KB), chunks {ObjectViewSystem.ChunksHeld}, recollects {ObjectViewSystem.Recollects - recollects0}, eg chunks {egs.ChunkTotal}, lod {lodMs:F3} ms, load {loadSum / DensityFrames:F3} ms, entities {entities}, native {native:F0} MB, gfx {gfx:F0} MB");
                GameStatus.Lines["~density"] = string.Join("\n", lines);
                if (StallProbeList() != null) for (var w = StallProbe(cam, view, name, density, lines); w.MoveNext();) yield return null;
            }
            if (DensityViewWanted("travel"))
            {
                var trow = new Dictionary<string, string> { ["seed"] = seed, ["density"] = density, ["view"] = "travel", ["quality"] = GameSettings.GraphicsLevel.ToString(), ["width"] = DensityW.ToString(), ["height"] = DensityH.ToString(), ["aimed"] = "1" };
                for (var w = DensityTravel(cam, trow, lines, DensityCity(plans) is TownPlan tp ? new Vector2(tp.X, tp.Z) : (Vector2?)null); w.MoveNext();) yield return null;
                rows.Add(string.Join(",", DensityHeader.Split(',').Select(h => trow.TryGetValue(h, out var tv) ? tv : "")));
                GameStatus.Lines["~density"] = string.Join("\n", lines);
            }
            PrecipSystem.PinnedPrecip = null;
            PrecipSystem.PinnedCover = null;
            bool wrote = !pinned && string.IsNullOrEmpty(System.Environment.GetEnvironmentVariable("STABBY_DENSITY_VIEWS"));
            if (wrote) File.WriteAllLines(posesPath, poses.Select(p => p.Key + " " + string.Join(" ", p.Value.Select(f => f.ToString("R", inv)))));
            var placed = System.Threading.Tasks.Task.Run(() => PlacedTotal(field));
            while (!placed.IsCompleted) yield return null;
            string total = placed.IsFaulted ? "" : placed.Result.ToString();
            string csv = Path.Combine(perf, "density.csv");
            if (File.Exists(csv) && File.ReadLines(csv).FirstOrDefault() != DensityHeader) File.Move(csv, Path.ChangeExtension(csv, $".old-{System.DateTime.Now:yyyyMMddHHmmss}.csv"));
            if (!File.Exists(csv)) File.WriteAllText(csv, DensityHeader + "\n");
            File.AppendAllLines(csv, rows.Select(r => r.Replace("PLACED", total)));
            lines.Add($"density seed {seed} x{density}: placed {total}, playable {playable} s, spawn ready {ready} s, rows appended to {csv}{(pinned ? ", poses pinned" : wrote ? ", poses written" : ", poses not written")}");
            GameStatus.Lines["~density"] = string.Join("\n", lines);
        }

        static bool DensityAim(Camera cam, string name, Ground ground, GeneratedWorld map, System.Threading.Tasks.Task<TownPlan[]> plans, ref Vector3 baseEye, ref Vector3 baseFwd, ref bool haveBase)
        {
            bool aimed;
            switch (name)
            {
                case "forest":
                    aimed = AimDenseForest(cam, "temperate-forest");
                    cam.transform.rotation = Quaternion.Euler(4f, cam.transform.eulerAngles.y, 0f);
                    break;
                case "settlement":
                    var town = plans.IsFaulted ? null : plans.Result.OrderBy(p => new Vector2(p.X - home.x, p.Z - home.z).sqrMagnitude).FirstOrDefault();
                    aimed = town != null;
                    if (aimed)
                    {
                        var u = new Vector3(town.Ux, 0, town.Uz).normalized;
                        var centre = new Vector3(town.X, ground.HeightAt(town.X, town.Z), town.Z);
                        var eye = centre - u * (town.LaneM + TownEyeBack) + new Vector3(-u.z, 0, u.x) * 6f;
                        eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z), centre.y) + TownEyeUp;
                        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre + Vector3.up * 2f - eye));
                    }
                    break;
                case "town":
                    var dense = DensityCity(plans);
                    aimed = dense != null;
                    if (aimed)
                    {
                        var tu = new Vector3(dense.Ux, 0, dense.Uz).normalized;
                        var tc = new Vector3(dense.X, ground.HeightAt(dense.X, dense.Z), dense.Z);
                        var te = tc + tu * (0.8f * dense.LaneM);
                        te.y = ground.HeightAt(te.x, te.z) + DensityStreetEyeM;
                        cam.transform.SetPositionAndRotation(te, Quaternion.LookRotation(tc + Vector3.up * DensityStreetEyeM - te));
                    }
                    break;
                case "foresthigh":
                    aimed = AimBiome(cam, "temperate-forest") && AimForest(cam, "temperate-forest", 2);
                    if (aimed) DensityHigh(cam, ground, cam.transform.position, cam.transform.forward, 60f, 10f);
                    break;
                case "cityhigh":
                    var city = DensityCity(plans);
                    aimed = city != null;
                    if (aimed)
                    {
                        var cu = new Vector3(city.Ux, 0, city.Uz).normalized;
                        DensityHigh(cam, ground, new Vector3(city.X, 0, city.Z) - cu * (city.Radius + 60f), cu, 70f, 12f);
                    }
                    break;
                case "river":
                    aimed = River(cam);
                    break;
                case "landscape":
                case "landscapehigh":
                    aimed = DensityLandscape(map, plans, out var lt, out var ld);
                    if (aimed)
                    {
                        var behind = new Vector3(lt.X, 0, lt.Z) - ld * (lt.Radius + 50f);
                        if (name == "landscapehigh") DensityHigh(cam, ground, behind, ld, 85f, 10f);
                        else DensityHigh(cam, ground, behind, ld, TownEyeUp, 3f);
                    }
                    break;
                case "sea":
                    aimed = AimBeach(cam, 0, false);
                    if (aimed) DensityHigh(cam, ground, cam.transform.position, cam.transform.forward, DensitySeaUpM, 6f);
                    break;
                case "canyon":
                    aimed = AimValleyCanyon(cam, ground, map);
                    if (aimed) { baseEye = cam.transform.position; baseFwd = cam.transform.forward; haveBase = true; }
                    break;
                case "nearcliff":
                    aimed = AimDenCliff(cam);
                    break;
                case "mixed":
                    aimed = AimMeadow(cam) || AimLake(cam);
                    break;
                default:
                    if (!haveBase) { baseEye = home + Vector3.up * 2f; baseFwd = Vector3.forward; }
                    var f = new Vector3(baseFwd.x, 0, baseFwd.z).normalized;
                    var high = baseEye + Vector3.up * 90f;
                    high.y = Mathf.Max(high.y, ground.HeightAt(high.x, high.z) + 90f);
                    cam.transform.SetPositionAndRotation(high, Quaternion.LookRotation(f) * Quaternion.Euler(9f, 0, 0));
                    aimed = true;
                    break;
            }
            return aimed;
        }

        static TownPlan DensityCity(System.Threading.Tasks.Task<TownPlan[]> plans)
        {
            var city = plans.IsFaulted ? null : plans.Result.OrderByDescending(p => p.Tier).ThenByDescending(p => p.Members.Count).ThenBy(p => p.Town).FirstOrDefault();
            if (city != null) Debug.Log($"[density] top settlement town {city.Town} tier {TownDef.TierNames[city.Tier]} ({city.Members.Count} members, radius {city.Radius:F0} m) at {city.X:F0},{city.Z:F0}; tiers present: {string.Join(", ", plans.Result.GroupBy(p => p.Tier).OrderBy(g => g.Key).Select(g => $"{TownDef.TierNames[g.Key]} {g.Count()}"))}");
            return city;
        }

        static void DensityHigh(Camera cam, Ground ground, Vector3 from, Vector3 forward, float up, float pitch)
        {
            var f = new Vector3(forward.x, 0, forward.z).normalized;
            var eye = new Vector3(from.x, ground.HeightAt(from.x, from.z) + up, from.z);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(f) * Quaternion.Euler(pitch, 0, 0));
        }

        static bool DensityLandscape(GeneratedWorld map, System.Threading.Tasks.Task<TownPlan[]> plans, out TownPlan town, out Vector3 dir)
        {
            town = null;
            dir = Vector3.forward;
            if (plans.IsFaulted || map.Biome == null) return false;
            int n = map.Config.Size, best = 0;
            float cm = map.Config.CellMeters;
            var forest = map.BiomeIds.Select(id => id.Contains("forest")).ToArray();
            foreach (var p in plans.Result.OrderBy(q => q.Town))
                for (int a = 0; a < 16; a++)
                {
                    int water = 0, trees = 0;
                    for (int s = -2; s <= 2; s++)
                    {
                        var d = Quaternion.Euler(0, a * 22.5f + s * 11f, 0) * Vector3.forward;
                        for (float r = p.Radius + 50f; r <= p.Radius + 1250f; r += 50f)
                        {
                            int x = Mathf.RoundToInt((p.X + d.x * r) / cm), z = Mathf.RoundToInt((p.Z + d.z * r) / cm);
                            if (x < 0 || z < 0 || x >= n || z >= n) continue;
                            int i = z * n + x;
                            if (map.Sea[i] || map.Water.Lake(i) >= 0 || map.Water.River(i)) water++;
                            else if (forest[map.Biome[i]]) trees++;
                        }
                    }
                    int score = Mathf.Min(water, 30) * Mathf.Min(trees, 60) * (p.Tier + 1);
                    if (score <= best) continue;
                    best = score;
                    town = p;
                    dir = Quaternion.Euler(0, a * 22.5f, 0) * Vector3.forward;
                    Debug.Log($"[density] landscape candidate town {p.Town} tier {TownDef.TierNames[p.Tier]} heading {a * 22.5f:F1}: water {water}, forest {trees} of 125 samples");
                }
            return town != null;
        }

        static string StartupSeconds(string key)
        {
            if (!GameStatus.Lines.TryGetValue(key, out var s)) return "";
            var m = System.Text.RegularExpressions.Regex.Match(s, @"(\d+(\.\d+)?) s after");
            return m.Success ? m.Groups[1].Value : "";
        }

        static List<ProfilerRecorder> ObjectMarkers(System.Func<string, bool> match)
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            var recs = new List<ProfilerRecorder>();
            var names = new List<string>();
            foreach (var h in handles)
            {
                var d = ProfilerRecorderHandle.GetDescription(h);
                if (d.Category == ProfilerCategory.Memory || !match(d.Name)) continue;
                var r = new ProfilerRecorder(h, 1, ProfilerRecorderOptions.Default | ProfilerRecorderOptions.SumAllSamplesInFrame);
                r.Start();
                recs.Add(r);
                names.Add(d.Name);
            }
            GameStatus.Lines["~density markers " + string.Join("|", names)] = "density object markers: " + string.Join(", ", names);
            return recs;
        }

        static double TimeSystem<T>(Unity.Entities.World w, int n) where T : unmanaged, Unity.Entities.ISystem
        {
            var h = w.GetExistingSystem(typeof(T));
            if (h == Unity.Entities.SystemHandle.Null) return -1;
            w.EntityManager.CompleteAllTrackedJobs();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < n; i++) { h.Update(w.Unmanaged); w.EntityManager.CompleteAllTrackedJobs(); }
            return sw.Elapsed.TotalMilliseconds / n;
        }

        static double TimeLights(Unity.Entities.World w, int n)
        {
            var h = w.GetExistingSystem(typeof(LightBudgetSystem));
            if (h == Unity.Entities.SystemHandle.Null) return -1;
            w.EntityManager.CompleteAllTrackedJobs();
            w.Unmanaged.GetUnsafeSystemRef<LightBudgetSystem>(h).Running.Complete();
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < n; i++)
            {
                h.Update(w.Unmanaged);
                w.Unmanaged.GetUnsafeSystemRef<LightBudgetSystem>(h).Running.Complete();
                w.EntityManager.CompleteAllTrackedJobs();
            }
            return sw.Elapsed.TotalMilliseconds / n;
        }

        static double TimePresenter(LightPresenterSystem presenter, int n)
        {
            if (presenter == null) return -1;
            var sw = System.Diagnostics.Stopwatch.StartNew();
            for (int i = 0; i < n; i++) presenter.Update();
            return sw.Elapsed.TotalMilliseconds / n;
        }

        static double TimeLod(Unity.Entities.World w, int n, bool full)
        {
            var h = w.GetExistingSystem(typeof(ObjectLodSystem));
            if (h == Unity.Entities.SystemHandle.Null) return -1;
            var v0 = DetailView.Current;
            w.EntityManager.CompleteAllTrackedJobs();
            double ms = 0;
            for (int i = 0; i < n; i++)
            {
                var v = v0;
                if (full) v.Quality *= 1f + 1e-4f * (1 - (i & 1));
                else v.Camera += new Unity.Mathematics.float3(0.1f * (i + 1), 0, 0);
                DetailView.Set(v);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                h.Update(w.Unmanaged);
                w.EntityManager.CompleteAllTrackedJobs();
                ms += sw.Elapsed.TotalMilliseconds;
            }
            DetailView.Set(v0);
            h.Update(w.Unmanaged);
            w.EntityManager.CompleteAllTrackedJobs();
            return ms / n;
        }

        static double RecorderMb(string counter)
        {
            using var r = ProfilerRecorder.StartNew(ProfilerCategory.Memory, counter);
            return r.CurrentValue / (1024.0 * 1024.0);
        }

        static int FrustumObjects(Unity.Entities.World view, Camera cam)
        {
            var planes = GeometryUtility.CalculateFrustumPlanes(cam);
            var q = view.EntityManager.CreateEntityQuery(typeof(Unity.Rendering.WorldRenderBounds), typeof(Unity.Rendering.MaterialMeshInfo));
            using var bounds = q.ToComponentDataArray<Unity.Rendering.WorldRenderBounds>(Unity.Collections.Allocator.Temp);
            int n = 0;
            foreach (var b in bounds)
                if (GeometryUtility.TestPlanesAABB(planes, new Bounds(b.Value.Center, b.Value.Extents * 2f))) n++;
            return n;
        }

        static long PlacedTotal(ObjectField field)
        {
            int across = field.ChunksAcross;
            long total = 0;
            for (int cz = 0; cz < across; cz++)
                for (int cx = 0; cx < across; cx++)
                    total += field.Chunk(cx, cz).Length;
            return total;
        }
    }
}
