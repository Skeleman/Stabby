using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using Stabby.World;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static readonly int[] BenchCounts = { 10, 50, 100, 250, 500 };
        static readonly string[] BenchTiers = { "close", "mid", "far", "still", "hidden" };
        const int BenchSamples = 30, BenchFrames = 120;

        static float BenchPixels(BlobAssetReference<CreatureRig> rigRef, int tier, float q)
        {
            ref var rig = ref rigRef.Value;
            float px = tier switch
            {
                0 => math.max(rig.IkPx, rig.LowPx) * 1.5f * 1.25f,
                1 => (rig.AnimPx * 1.5f + rig.LowPx) * 0.5f,
                2 => rig.AnimPx * 1.25f,
                3 => rig.FadePx * 1.2f,
                _ => rig.FadePx * 0.6f,
            };
            return px / q;
        }

        static double Median(List<double> xs)
        {
            if (xs.Count == 0) return 0;
            xs.Sort();
            return xs[xs.Count / 2];
        }

        static double TimeSystems(Unity.Entities.World w, SystemHandle[] systems, int samples)
        {
            var list = new List<double>(samples);
            for (int k = 0; k < samples + 5; k++)
            {
                w.EntityManager.CompleteAllTrackedJobs();
                long t0 = Stopwatch.GetTimestamp();
                foreach (var h in systems) h.Update(w.Unmanaged);
                w.EntityManager.CompleteAllTrackedJobs();
                long t1 = Stopwatch.GetTimestamp();
                if (k >= 5) list.Add((t1 - t0) * 1000.0 / Stopwatch.Frequency);
            }
            return Median(list);
        }

        static (double Par, double Single) TimeBoth(Unity.Entities.World w, SystemHandle[] systems)
        {
            double par = TimeSystems(w, systems, BenchSamples), single = -1;
            int workers = JobsUtility.JobWorkerCount;
            try
            {
                JobsUtility.JobWorkerCount = 0;
                single = TimeSystems(w, systems, BenchSamples);
            }
            catch (System.Exception e) { UnityEngine.Debug.LogWarning("creature bench: single-thread timing unavailable: " + e.Message); }
            finally { JobsUtility.JobWorkerCount = workers; }
            return (par, single);
        }

        static SystemHandle[] BenchSystems(Unity.Entities.World w, params System.Type[] types) =>
            types.Select(t => w.GetExistingSystem(t)).Where(h => h != SystemHandle.Null).ToArray();

        static (BlobAssetReference<CreatureRig> Rig, float Length, float Stand, int Segs, int Parts, int Bytes) BenchRig(EntityManager em)
        {
            using var rq = em.CreateEntityQuery(typeof(CreatureRoot));
            using var roots = rq.ToComponentDataArray<CreatureRoot>(Allocator.Temp);
            foreach (var c in roots)
            {
                if (!em.HasComponent<CreatureState>(c.Ghost) || em.GetComponentData<CreatureState>(c.Ghost).Id >= 0) continue;
                ref var rig = ref c.Rig.Value;
                return (c.Rig, c.Scale.Length, c.Scale.Stand, rig.Segments.Length, rig.Parts.Length, FitBytes(c.Fit));
            }
            return (default, 1.6f, 0.9f, 0, 0, 0);
        }

        static int RigBytes(BlobAssetReference<CreatureRig> r)
        {
            ref var rig = ref r.Value;
            return 32 + UnsafeUtility.SizeOf<CreatureRig>() + rig.Segments.Length * UnsafeUtility.SizeOf<CreatureSegmentRig>() + rig.Parts.Length * UnsafeUtility.SizeOf<CreaturePartRig>() + rig.RestRot.Length * 16;
        }

        static int FitBytes(BlobAssetReference<CreatureFit> f)
        {
            if (!f.IsCreated) return 0;
            ref var fit = ref f.Value;
            return 32 + UnsafeUtility.SizeOf<CreatureFit>() + fit.Lengths.Length * 4 + fit.Sockets.Length * 16 + fit.RestPos.Length * 12;
        }

        static string BenchMemory(EntityManager em, int n)
        {
            using var rq = em.CreateEntityQuery(typeof(CreatureRoot));
            using var roots = rq.ToComponentDataArray<CreatureRoot>(Allocator.Temp);
            using var rootEntities = rq.ToEntityArray(Allocator.Temp);
            var rigs = new HashSet<BlobAssetReference<CreatureRig>>();
            long blob = 0, shared = 0, rootBytes = 0, renderBytes = 0;
            int count = 0, render = 0;
            for (int i = 0; i < roots.Length; i++)
            {
                var c = roots[i];
                if (!em.HasComponent<CreatureState>(c.Ghost) || em.GetComponentData<CreatureState>(c.Ghost).Id >= 0) continue;
                count++;
                rootBytes += 16384 / em.GetChunk(rootEntities[i]).Capacity;
                if (c.Rig.IsCreated && rigs.Add(c.Rig)) shared += RigBytes(c.Rig);
                blob += FitBytes(c.Fit);
                if (!em.HasBuffer<CreatureLink>(rootEntities[i])) continue;
                var links = em.GetBuffer<CreatureLink>(rootEntities[i]);
                rootBytes += links.Length > TypeManager.GetTypeInfo<CreatureLink>().BufferCapacity ? links.Capacity * UnsafeUtility.SizeOf<CreatureLink>() : 0;
                foreach (var l in links)
                {
                    if (l.Value == Entity.Null || !em.Exists(l.Value)) continue;
                    render++;
                    renderBytes += 16384 / em.GetChunk(l.Value).Capacity;
                }
            }
            if (count == 0) return "no bench roots";
            return $"bench roots {count}/{n}: 1 root + {render / (float)count:F1} render entities per creature, root chunk {rootBytes / (float)count:F0} B, render chunk {renderBytes / (float)count:F0} B, fit blob {blob / (float)count:F0} B per creature incl. header, {rigs.Count} distinct shared rig blobs totalling {shared} B ({(rigs.Count == count ? "one per creature" : rigs.Count == 1 ? "shared" : "per body")})";
        }

        static void AddBrainHerds(Unity.Entities.World server, SystemHandle host, int n, int r, float2 at, float reach)
        {
            var sem = server.EntityManager;
            sem.CompleteAllTrackedJobs();
            using var es = sem.CreateEntity(sem.CreateArchetype(typeof(CreatureState), typeof(CreatureBrain)), n, Allocator.Temp);
            ref var sys = ref server.Unmanaged.GetUnsafeSystemRef<CreatureHostSystem>(host);
            int bodies = 1;
            BlobAssetReference<CreaturePlanData> plan = default;
            using (var pq = sem.CreateEntityQuery(typeof(CreaturePlanBlob)))
                if (pq.CalculateEntityCount() > 0) { plan = pq.GetSingleton<CreaturePlanBlob>().Value; bodies = math.max(1, plan.Value.Reach.Length); }
            for (int i = 0; i < n; i++)
            {
                uint h = math.hash(new uint2((uint)i, (uint)r + 991u));
                int herd = -1 - i / 10 - 1000 * r;
                float ang = (i / 10) * 2.39996f, rad = math.lerp(20f, reach, ((i / 10) * 0.618034f) % 1f);
                float2 centre = at + new float2(math.sin(ang), math.cos(ang)) * rad;
                float2 p = centre + new float2((h & 0xFF) / 255f - 0.5f, (h >> 8 & 0xFF) / 255f - 0.5f) * 8f;
                int body = (i / 10) % bodies;
                sem.SetComponentData(es[i], new CreatureState { Id = -1 - i - 100000 * (r + 1), Body = body, Seed = h, WalkSpeed = 1.2f, Position = p, Heading = ang, Age = CreatureBody.AdultAge });
                var needs = new HerdNeeds { GrazeX = centre.x + 15, GrazeZ = centre.y, DrinkX = centre.x, DrinkZ = centre.y + 25, WaterZ = 1, BedX = centre.x - 10, BedZ = centre.y - 10, Has = HerdNeeds.HasGraze | HerdNeeds.HasDrink | HerdNeeds.HasBed };
                var drives = plan.IsCreated ? plan.Value.Drives[body] : new CreatureDef().Drives;
                byte want = Drives.Wake(drives, needs, server.Time.ElapsedTime, (ulong)(herd * 2654435761L), h, out var levels);
                sem.SetComponentData(es[i], new CreatureBrain { Home = p, Offset = p - centre, Herd = herd, Random = new Unity.Mathematics.Random(h | 1), Timer = 0.5f + (h % 997) / 997f * 3, Levels = levels, Want = want });
                if (!sys.Herds.ContainsKey(herd)) sys.Herds.Add(herd, new CreatureHerd { Mind = HerdMind.Start(h), Body = body, Route = new HerdRoute { X0 = centre.x, Z0 = centre.y }, Centre = centre, Needs = needs });
            }
        }

        static string MarkerName(Unity.Entities.World w, System.Type t) => $"{w.Name} {TypeManager.GetSystemName(t)}";

        sealed class SystemMarker : System.IDisposable
        {
            readonly List<ProfilerRecorder> recs = new List<ProfilerRecorder>();

            public SystemMarker(string name, int capacity)
            {
                recs.Add(ProfilerRecorder.StartNew(ProfilerCategory.Scripts, name, capacity));
                var handles = new List<Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle>();
                Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetAvailable(handles);
                foreach (var h in handles)
                {
                    var d = Unity.Profiling.LowLevel.Unsafe.ProfilerRecorderHandle.GetDescription(h);
                    if (d.Name != name || d.Category.Name == ProfilerCategory.Scripts.Name || d.UnitType != ProfilerMarkerDataUnit.TimeNanoseconds) continue;
                    var rec = new ProfilerRecorder(h, capacity, ProfilerRecorderOptions.Default);
                    rec.Start();
                    recs.Add(rec);
                }
            }

            public long LastValue
            {
                get
                {
                    long sum = 0;
                    foreach (var r in recs) sum += r.LastValue;
                    return sum;
                }
            }

            public void Dispose()
            {
                foreach (var r in recs) r.Dispose();
                recs.Clear();
            }
        }

        static void PlaceBench(Unity.Entities.World w, NativeArray<Entity> bench, Camera cam, float length, float stand, float px, in Ground ground)
        {
            var em = w.EntityManager;
            float ppm = DetailView.Current.PixelsPerMetre;
            Vector3 eye = cam.transform.position;
            float baseYaw = math.atan2(cam.transform.forward.x, cam.transform.forward.z);
            for (int i = 0; i < bench.Length; i++)
            {
                uint h = math.hash(new uint2((uint)i, 0x51A7u));
                float jitter = 1 + 0.06f * ((h & 0xFFFF) / 65535f - 0.5f);
                float d3 = Detail.Reach(length, px * jitter, ppm);
                float yaw = baseYaw + math.radians(25f) * (bench.Length == 1 ? 0 : 2f * i / (bench.Length - 1) - 1);
                float2 dir = new float2(math.sin(yaw), math.cos(yaw));
                float flat = d3;
                for (int k = 0; k < 3; k++)
                {
                    float2 at = new float2(eye.x, eye.z) + dir * flat;
                    float dy = eye.y - (ground.HeightAt(at.x, at.y) + stand);
                    flat = math.sqrt(math.max(0.25f, d3 * d3 - dy * dy));
                }
                float2 p = new float2(eye.x, eye.z) + dir * flat;
                var s = em.GetComponentData<CreatureState>(bench[i]);
                s.Position = p;
                s.Heading = yaw + math.PI * 0.5f;
                em.SetComponentData(bench[i], s);
            }
        }

        static string TierCounts(Unity.Entities.World w, in Ground ground)
        {
            var em = w.EntityManager;
            using var q = em.CreateEntityQuery(typeof(CreatureRoot));
            using var roots = q.ToComponentDataArray<CreatureRoot>(Allocator.Temp);
            var view = DetailView.Current;
            float qual = math.max(view.Quality, 0.1f);
            int visible = 0, high = 0, low = 0, anim = 0, ik = 0, shadow = 0;
            foreach (var c in roots)
            {
                if (!em.HasComponent<CreatureState>(c.Ghost) || em.GetComponentData<CreatureState>(c.Ghost).Id >= 0) continue;
                ref var rig = ref c.Rig.Value;
                float px = view.ScreenSize(c.Scale.Length, new float3(c.Position.x, ground.HeightAt(c.Position.x, c.Position.z) + c.Scale.Stand, c.Position.z));
                if (c.Visible) visible++;
                if (c.HighOn) high++;
                if (c.LowOn) low++;
                if (c.Visible && c.Shadow) shadow++;
                if (c.Visible && px > rig.AnimPx / qual) anim++;
                if (c.Visible && px > rig.IkPx / qual) ik++;
            }
            return $"visible {visible}, high {high}, low {low}, animated {anim}, ik {ik}, shadow {shadow}";
        }

        static NativeArray<Entity> SpawnBench(Unity.Entities.World w, int n, int round)
        {
            var em = w.EntityManager;
            var bench = em.CreateEntity(em.CreateArchetype(typeof(CreatureState)), n, Allocator.Persistent);
            for (int i = 0; i < n; i++)
            {
                uint h = math.hash(new uint2((uint)i, (uint)round + 77u));
                em.SetComponentData(bench[i], new CreatureState
                {
                    Id = -1 - i - 100000 * round, Body = 0, BodySeed = ((ulong)h << 32) | math.hash(new uint2(h, 3u)), Seed = h, WalkSpeed = 1.2f, Age = CreatureBody.AdultAge,
                });
            }
            return bench;
        }

        static System.Collections.IEnumerator CreatureBench(Camera cam, string dir)
        {
            string path = CreaturePath.Instanced ? "instanced" : "entity";
            var view = ViewWorld();
            var server = ServerWorld();
            if (view == null || server == null) { GameStatus.Lines["~creature bench"] = "creature bench: no worlds"; yield break; }
            var vem = view.EntityManager;
            Ground ground = default;
            bool hasGround = false;
            foreach (var gw in Unity.Entities.World.All)
            {
                using var gq = gw.EntityManager.CreateEntityQuery(typeof(Ground));
                if (gq.CalculateEntityCount() == 1) { ground = gq.GetSingleton<Ground>(); hasGround = true; break; }
            }
            if (!hasGround) { GameStatus.Lines["~creature bench"] = "creature bench: no ground"; yield break; }

            GameStatus.HoldCamera = true;
            var eye = cam.transform.position;
            var flatFwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            eye.y = GroundHeight(eye.x, eye.z) + 1.7f;
            cam.fieldOfView = 60f;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(flatFwd) * Quaternion.Euler(6f, 0, 0));
            FreezeCreatures(true);
            CreatureView.Current = new CreatureView { Override = 1, Move = 1, Phase = 0.3f };
            var settle = Settle(120);
            while (settle.MoveNext()) yield return null;

            var animTypes = CreaturePath.Instanced ? new[] { typeof(CreatureDrawSystem), typeof(CreatureAnimSystem) } : new[] { typeof(CreatureAnimSystem) };
            var draw = view.GetExistingSystemManaged<CreatureDrawSystem>();
            var anim = BenchSystems(view, animTypes);
            var build = BenchSystems(view, typeof(CreatureBuildSystem));
            int baseCount = CreatureBuildSystem.Count;
            var baseline = TimeBoth(view, anim);
            var baseBuild = TimeSystems(view, build, BenchSamples);
            var lines = new List<string>
            {
                $"creature bench path {path}, quality {DetailView.Current.Quality:F2}, {JobsUtility.JobWorkerCount} job workers, {baseCount} plan creatures shown",
                $"baseline (plan creatures only): anim {baseline.Par:F3} ms parallel / {baseline.Single:F3} ms one thread, build steady {baseBuild:F3} ms",
            };

            using var mainRec = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 4);
            using var buildRec = new SystemMarker(MarkerName(view, typeof(CreatureBuildSystem)), 4);
            using var animRec = new SystemMarker(MarkerName(view, typeof(CreatureAnimSystem)), 4);
            using var drawRec = new SystemMarker(MarkerName(view, typeof(CreatureDrawSystem)), 4);
            using var submitRec = new SystemMarker($"{view.Name} Stabby.Game.DrawSubmitSystem", 4);
            using var lightRec = new SystemMarker(MarkerName(view, typeof(LightPresenterSystem)), 4);
            using var terrainRec = new SystemMarker(MarkerName(view, typeof(TerrainViewSystem)), 4);
            using var objectRec = new SystemMarker(MarkerName(view, typeof(ObjectViewSystem)), 4);
            using var allocRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 4);
            using var allocCountRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocation In Frame Count", 4);

            for (int r = 0; r < BenchCounts.Length; r++)
            {
                int n = BenchCounts[r];
                int entities0 = vem.UniversalQuery.CalculateEntityCount(), chunks0 = vem.UniversalQuery.CalculateChunkCount();
                var bench = SpawnBench(view, n, r + 1);
                float placeholderPx = 40f;
                PlaceBench(view, bench, cam, 1.6f, 0.9f, placeholderPx, ground);
                int frames = 0;
                double worstMain = 0, worstBuild = 0, worstDt = 0;
                while (CreatureBuildSystem.Count < baseCount + n && frames < 1800)
                {
                    yield return null;
                    frames++;
                    worstMain = math.max(worstMain, mainRec.LastValue / 1e6);
                    worstBuild = math.max(worstBuild, buildRec.LastValue / 1e6);
                    worstDt = math.max(worstDt, Time.unscaledDeltaTime * 1000.0);
                }
                for (int k = 0; k < 3; k++)
                {
                    yield return null;
                    worstMain = math.max(worstMain, mainRec.LastValue / 1e6);
                    worstBuild = math.max(worstBuild, buildRec.LastValue / 1e6);
                }
                int entities1 = vem.UniversalQuery.CalculateEntityCount(), chunks1 = vem.UniversalQuery.CalculateChunkCount();

                var (rigRef, length, stand, segs, parts, blobBytes) = BenchRig(vem);
                float perEntities = (entities1 - entities0) / (float)n;
                float perKiB = (chunks1 - chunks0) * 16f / n;
                lines.Add($"N {n}: built in {frames} frames, worst main thread {worstMain:F2} ms, worst build system {worstBuild:F2} ms, worst frame dt {worstDt:F1} ms; " +
                          $"{perEntities:F1} client entities per creature (ghost included), chunk memory {perKiB:F2} KiB per creature, fit blob {blobBytes} B; " +
                          $"anim temp {segs * 32 + parts * 28} B per visible creature in 5 allocations");
                lines.Add($"  N {n} memory: " + BenchMemory(vem, n));

                float q = math.max(DetailView.Current.Quality, 0.1f);
                for (int t = 0; t < BenchTiers.Length; t++)
                {
                    float px = rigRef.IsCreated ? BenchPixels(rigRef, t, q) : 20f;
                    PlaceBench(view, bench, cam, length, stand, px, ground);
                    for (int k = 0; k < 4; k++) yield return null;
                    var counts = TierCounts(view, ground);
                    var times = TimeBoth(view, anim);
                    double steadyBuild = TimeSystems(view, build, BenchSamples);
                    double per = n > 0 ? (times.Par - baseline.Par) * 1000.0 / n : 0;
                    lines.Add($"  N {n} {BenchTiers[t]} ({px:F1} px): anim {times.Par:F3} ms parallel ({per:F2} us per creature over baseline) / {times.Single:F3} ms one thread; build steady {steadyBuild:F3} ms; frame anim marker {animRec.LastValue / 1e6:F3} ms; {counts}{(CreaturePath.Instanced && draw != null ? $", instances drawn {draw.Drawn}, deferred flushes {draw.Deferred}" : "")}");
                    if (n >= 100 && t < 3)
                    {
                        var hd = new RenderTexture(1920, 1080, 24);
                        var main = new List<double>(BenchFrames);
                        var drawMs = new List<double>(BenchFrames);
                        var lightMs = new List<double>(BenchFrames);
                        var renderMs = new List<double>(BenchFrames);
                        var animMs = new List<double>(BenchFrames);
                        var terrainMs = new List<double>(BenchFrames);
                        var objectMs = new List<double>(BenchFrames);
                        var allocKb = new List<float>(BenchFrames);
                        var allocCount = new List<float>(BenchFrames);
                        bool profile = n == BenchCounts[BenchCounts.Length - 1] && t == 0 && System.Environment.GetEnvironmentVariable("STABBY_BENCH_PROFILE") == "1";
                        for (int k = 0; k < BenchFrames + 5; k++)
                        {
                            yield return null;
                            cam.targetTexture = hd;
                            long r0 = Stopwatch.GetTimestamp();
                            cam.Render();
                            long r1 = Stopwatch.GetTimestamp();
                            cam.targetTexture = null;
                            if (k < 5) continue;
                            if (k == 5 && profile) WalkProfile(0);
                            allocKb.Add(allocRec.LastValue / 1024f);
                            allocCount.Add(allocCountRec.LastValue);
                            main.Add(mainRec.LastValue / 1e6);
                            drawMs.Add(drawRec.LastValue / 1e6 + submitRec.LastValue / 1e6);
                            lightMs.Add(lightRec.LastValue / 1e6);
                            animMs.Add(animRec.LastValue / 1e6);
                            terrainMs.Add(terrainRec.LastValue / 1e6);
                            objectMs.Add(objectRec.LastValue / 1e6);
                            renderMs.Add((r1 - r0) * 1000.0 / Stopwatch.Frequency);
                        }
                        lines.Add($"  N {n} {BenchTiers[t]} 1080p frames: main thread median {Pct(main, 0.5):F2} ms, p99 {Pct(main, 0.99):F2} ms; creature draw markers median {Pct(drawMs, 0.5):F3} ms, p99 {Pct(drawMs, 0.99):F3} ms; light presenter marker median {Pct(lightMs, 0.5):F3} ms, p99 {Pct(lightMs, 0.99):F3} ms; 1080p camera render median {Pct(renderMs, 0.5):F2} ms over {BenchFrames} frames");
                        if (profile) UnityEngine.Profiling.Profiler.enabled = false;
                        lines.Add($"  N {n} {BenchTiers[t]} 1080p frames: {GcStats(allocKb, allocCount)}");
                        lines.Add($"  N {n} {BenchTiers[t]} 1080p markers: creature anim median {Pct(animMs, 0.5):F3} ms, p99 {Pct(animMs, 0.99):F3} ms; terrain view median {Pct(terrainMs, 0.5):F3} ms, p99 {Pct(terrainMs, 0.99):F3} ms; object view median {Pct(objectMs, 0.5):F3} ms, p99 {Pct(objectMs, 0.99):F3} ms");
                        if (n == BenchCounts[BenchCounts.Length - 1] && t == 0)
                        {
                            cam.targetTexture = hd;
                            cam.Render();
                            RenderTexture.active = hd;
                            var tex = new Texture2D(1920, 1080, TextureFormat.RGB24, false);
                            tex.ReadPixels(new Rect(0, 0, 1920, 1080), 0, 0);
                            System.IO.File.WriteAllBytes(System.IO.Path.Combine(dir, $"creature-bench-{path}-{n}-close.png"), tex.EncodeToPNG());
                            RenderTexture.active = null;
                            cam.targetTexture = null;
                            Object.DestroyImmediate(tex);
                        }
                        Object.DestroyImmediate(hd);
                    }
                }

                int left = CreatureBuildSystem.Count - n;
                vem.DestroyEntity(bench);
                bench.Dispose();
                int gone = 0;
                double worstGone = 0;
                while (CreatureBuildSystem.Count > left && gone < 600)
                {
                    yield return null;
                    gone++;
                    worstGone = math.max(worstGone, buildRec.LastValue / 1e6);
                }
                lines.Add($"  N {n} removal: {gone} frames, worst build system {worstGone:F2} ms");
            }

            var brain = BrainBench(server);
            while (brain.MoveNext()) yield return null;
            lines.AddRange(brainLines);

            CreatureView.Current = default;
            FreezeCreatures(false);
            for (int i = 0; i < lines.Count; i++) GameStatus.Lines[$"~creature bench {i:D2}"] = lines[i];
            System.IO.File.WriteAllLines(System.IO.Path.Combine(dir, $"creature-bench-{path}.txt"), lines);
        }

        static readonly (string Shot, string[] Bodies, int Close, int Move)[] SpeciesLineups =
        {
            ("creature-species", new[] { "wolf", "fox", "ibex", "gazelle", "deer", "boar" }, 4, 0),
            ("creature-species-walk", new[] { "wolf", "fox", "ibex", "gazelle", "deer", "boar" }, 3, 1),
            ("creature-herd-gazelle", new[] { "gazelle", "gazelle", "gazelle", "gazelle", "gazelle", "gazelle", "gazelle" }, 0, 0),
            ("creature-herd-ibex", new[] { "ibex", "ibex", "ibex", "ibex", "ibex", "ibex", "ibex" }, 0, 0),
            ("creature-slots", new[] { "sixleg", "centaur" }, 2, 0),
            ("creature-slots-walk", new[] { "sixleg", "centaur" }, 2, 1),
            ("creature-fantasy", new[] { "trundler", "highneck", "jackalope", "fenwader", "centaur" }, -1, 0),
            ("creature-fantasy-walk", new[] { "trundler", "highneck", "jackalope", "fenwader" }, -1, 1),
            ("creature-wing", new[] { "pheasant", "flying-squirrel", "jackalope" }, -1, 0),
            ("creature-wing-walk", new[] { "pheasant", "flying-squirrel", "jackalope" }, -1, 1),
        };

        static float BodyLength(CreatureLibrary lib, string id)
        {
            var def = lib.Body(id);
            return def == null ? 1f : def.Length * def.SizeMax;
        }

        static float StandTop(CreatureLibrary lib, int body)
        {
            if (body < 0) return 1f;
            var b = CreatureBody.Assemble(lib.Bodies[body], lib, 1);
            float leg = 0, torso = 0;
            int legPart = b.Parts.FindIndex(p => p.Role == CreaturePartDef.Leg);
            if (legPart >= 0) for (int j = 0; j < b.Parts[legPart].SegmentCount; j++) leg += b.Segments[b.Parts[legPart].FirstSegment + j].Length;
            foreach (var p in b.Parts)
                if (p.Role == CreaturePartDef.Torso) for (int j = 0; j < p.SegmentCount; j++) torso += b.Segments[p.FirstSegment + j].Length + 0.3f;
            return torso > 0 ? leg + torso + 0.35f : leg + b.FrontRadius * 2 + 0.3f;
        }

        static readonly float[] CloseSwings = { 0f, 25f, -25f, 45f, -45f };

        static float[] LineupOffsets(CreatureLibrary lib, string[] lineup)
        {
            var offsets = new float[lineup.Length];
            for (int i = 1; i < lineup.Length; i++)
                offsets[i] = offsets[i - 1] + 0.75f * (BodyLength(lib, lineup[i - 1]) + BodyLength(lib, lineup[i])) + 0.8f;
            return offsets;
        }

        static ClientMapSystem CoatMap(out GeneratedWorld map)
        {
            map = null;
            foreach (var w in Unity.Entities.World.All)
            {
                var sys = w.GetExistingSystemManaged<ClientMapSystem>();
                if (sys?.Map == null || sys.Map.Biome == null || sys.Materials?.Surface == null) continue;
                map = sys.Map;
                return sys;
            }
            return null;
        }

        static float GrassShare(ClientMapSystem sys, GeneratedWorld map, float2 c, Vector3 fwd, Vector3 side, float halfBand, float back)
        {
            if (sys == null) return 0;
            int n = map.Config.Size, grass = 0, total = 0;
            float cm = map.Config.CellMeters;
            for (float l = -halfBand; l <= halfBand; l += 3f)
                for (float d = -back; d <= 3f; d += 3f)
                {
                    float2 q = c + new float2(side.x, side.z) * l + new float2(fwd.x, fwd.z) * d;
                    int i = NearField.CellOf(q.x, q.y, cm, n);
                    total++;
                    if (map.Biome[i] >= 0 && sys.Materials.Surface.CoatOf(map.BiomeIds[map.Biome[i]]) == 0) grass++;
                }
            return total > 0 ? grass / (float)total : 0;
        }

        static int BandObjects(ObjectField field, Dictionary<int, ObjectInstance[]> cache, float2 c, Vector3 fwd, Vector3 side, float halfBand, float back)
        {
            if (field == null) return 0;
            float span = field.ChunkMeters, reach = math.sqrt(halfBand * halfBand + back * back) + 8f;
            int across = field.ChunksAcross, count = 0;
            int cx0 = math.max(0, (int)math.floor((c.x - reach) / span)), cx1 = math.min(across - 1, (int)math.floor((c.x + reach) / span));
            int cz0 = math.max(0, (int)math.floor((c.y - reach) / span)), cz1 = math.min(across - 1, (int)math.floor((c.y + reach) / span));
            for (int cz = cz0; cz <= cz1; cz++)
                for (int cx = cx0; cx <= cx1; cx++)
                {
                    int key = cz * across + cx;
                    if (!cache.TryGetValue(key, out var objs)) cache[key] = objs = field.Chunk(cx, cz);
                    foreach (var o in objs)
                    {
                        float2 rel = new float2(o.X, o.Z) - c;
                        float r = field.Footprint(o.Def) * o.Size + 1f;
                        float l = math.dot(rel, new float2(side.x, side.z)), d = math.dot(rel, new float2(fwd.x, fwd.z));
                        if (math.abs(l) < halfBand + r && d > -back - r && d < 3f + r) count++;
                    }
                }
            return count;
        }

        static System.Collections.IEnumerator SpeciesShot(Camera cam, string dir)
        {
            var view = ViewWorld();
            if (view == null) { GameStatus.Lines["~species"] = "species shot: no view world"; yield break; }
            var em = view.EntityManager;
            var lib = Stabby.Viewer.ContentFiles.Creatures(Stabby.Viewer.ContentFiles.Biomes());
            GameStatus.HoldCamera = true;
            Ground ground = default;
            foreach (var gw in Unity.Entities.World.All)
            {
                using var gq = gw.EntityManager.CreateEntityQuery(typeof(Ground));
                if (gq.CalculateEntityCount() == 1) { ground = gq.GetSingleton<Ground>(); break; }
            }
            var fwd = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            var side = new Vector3(fwd.z, 0, -fwd.x);
            var start = cam.transform.position;
            float halfBand = 0, maxBack = 10f;
            foreach (var l in SpeciesLineups)
            {
                var o = LineupOffsets(lib, l.Bodies);
                float sp = o.Length > 0 ? o[o.Length - 1] : 0;
                halfBand = math.max(halfBand, sp * 0.5f + 2f);
                maxBack = math.max(maxBack, sp * 0.85f + 2f);
            }
            var field = ViewField();
            var coats = CoatMap(out var coatMap);
            var cands = new List<(float Score, float2 At, float Grass)>();
            for (int ring = 0; ring <= 30; ring++)
                for (int k = 0; k < math.max(1, ring * 6); k++)
                {
                    float a = k * 2f * math.PI / math.max(1, ring * 6), r = ring * 12f;
                    float2 c = new float2(start.x, start.z) + r * new float2(math.cos(a), math.sin(a));
                    float lo = float.MaxValue, hi = float.MinValue;
                    bool dry = true;
                    for (int gx = -3; gx <= 3; gx++)
                        for (int gz = -3; gz <= 3; gz++)
                        {
                            float2 q = c + new float2(gx, gz) * 3f + new float2(fwd.x, fwd.z) * (gz < 0 ? 3f : 0f);
                            float s = ground.Surface(q.x, q.y);
                            dry &= s > 1.5f;
                            lo = math.min(lo, s);
                            hi = math.max(hi, s);
                        }
                    if (!dry) continue;
                    float grass = GrassShare(coats, coatMap, c, fwd, side, halfBand, maxBack);
                    cands.Add(((hi - lo) + r * 0.004f + 4f * grass, c, grass));
                }
            cands.Sort((x, y) => x.Score.CompareTo(y.Score));
            float2 mid = new float2(start.x, start.z);
            float best = float.MaxValue, midGrass = 1;
            int midObjects = -1;
            var chunkCache = new Dictionary<int, ObjectInstance[]>();
            foreach (var cand in cands)
            {
                if (cand.Score >= best) break;
                int objects = BandObjects(field, chunkCache, cand.At, fwd, side, halfBand, maxBack);
                float score = cand.Score + 2f * objects;
                if (score < best) { best = score; mid = cand.At; midGrass = cand.Grass; midObjects = objects; }
            }
            var eye = new Vector3(mid.x - fwd.x * 10f, 0, mid.y - fwd.z * 10f);
            eye.y = math.max(GroundHeight(eye.x, eye.z), GroundHeight(mid.x, mid.y)) + 2.2f;
            cam.fieldOfView = 40f;
            var target = new Vector3(mid.x, GroundHeight(mid.x, mid.y) + 0.4f, mid.y);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
            FreezeCreatures(true);
            var report = new List<string> { $"spot {mid.x:F0},{mid.y:F0} grass {midGrass:F2} band objects {midObjects}" };
            var shotNames = new HashSet<string>();
            foreach (var (shotName, lineup, closeCount, move) in SpeciesLineups)
            {
                CreatureView.Current = new CreatureView { Override = 1, Move = move, Phase = 0.3f * move };
                int baseCount = CreatureBuildSystem.Count, n = lineup.Length;
                var bench = em.CreateEntity(em.CreateArchetype(typeof(CreatureState)), n, Allocator.Persistent);
                float yaw = math.atan2(fwd.x, fwd.z);
                var names = new List<string>();
                var offsets = LineupOffsets(lib, lineup);
                float span = n > 0 ? offsets[n - 1] : 0, lineBack = math.max(10f, span * 0.85f + 2f);
                var lineEye = new Vector3(mid.x - fwd.x * lineBack, 0, mid.y - fwd.z * lineBack);
                lineEye.y = math.max(GroundHeight(lineEye.x, lineEye.z), GroundHeight(mid.x, mid.y)) + 2.2f * lineBack / 10f;
                for (int i = 0; i < n; i++)
                {
                    int body = lib.Bodies.FindIndex(b => b.Id == lineup[i]);
                    uint h = math.hash(new uint3((uint)i, 0x5BEC1u, (uint)shotName.Length));
                    float lateral = offsets[i] - span * 0.5f, depth = (i % 2) * 1.6f - 0.8f;
                    float2 p = mid + new float2(side.x, side.z) * lateral + new float2(fwd.x, fwd.z) * depth;
                    em.SetComponentData(bench[i], new CreatureState
                    {
                        Id = -1 - i - 900000, Body = math.max(0, body), BodySeed = ((ulong)h << 32) | math.hash(new uint2(h, 5u)), Seed = h, WalkSpeed = 1f, Age = CreatureBody.AdultAge,
                        Position = p, Heading = yaw + math.PI * (i % 2 == 0 ? 0.5f : -0.5f) + 0.25f * ((h & 0xFF) / 255f - 0.5f),
                    });
                    names.Add(body < 0 ? lineup[i] + " missing" : lineup[i]);
                }
                for (int f = 0; f < 1800 && CreatureBuildSystem.Count < baseCount + n; f++) yield return null;
                var settle = Settle(150);
                while (settle.MoveNext()) yield return null;
                cam.transform.SetPositionAndRotation(lineEye, Quaternion.LookRotation(target - lineEye));
                Shot(cam, null, "warmup");
                Shot(cam, dir, shotName);
                var notes = new List<string> { $"view {Blockers(field, lineEye, target, cam.fieldOfView)}" };
                for (int i = 0; i < (closeCount < 0 ? n : closeCount); i++)
                {
                    string closeName = $"creature-{lineup[i]}-side{(move == 1 ? "-walk" : "")}";
                    if (!shotNames.Add(closeName)) continue;
                    var at = em.GetComponentData<CreatureState>(bench[i]).Position;
                    float top = StandTop(lib, lib.Bodies.FindIndex(b => b.Id == lineup[i])), length = BodyLength(lib, lineup[i]);
                    float tanHalf = math.tan(math.radians(cam.fieldOfView * 0.5f));
                    float back = math.max(1.4f, math.max(top / (1.2f * tanHalf), length / (1.2f * tanHalf * cam.aspect)));
                    float atY = GroundHeight(at.x, at.y);
                    var look = new Vector3(at.x, atY + top * 0.5f, at.y);
                    Vector3 close = default;
                    int blocked = int.MaxValue;
                    foreach (float swing in CloseSwings)
                    {
                        float c = math.cos(math.radians(swing)), sn = math.sin(math.radians(swing));
                        var dirBack = new Vector3(fwd.x * c - fwd.z * sn, 0, fwd.z * c + fwd.x * sn);
                        var e = new Vector3(at.x - dirBack.x * back, 0, at.y - dirBack.z * back);
                        e.y = math.max(atY, GroundHeight(e.x, e.z)) + math.max(0.3f, top * 0.6f);
                        int b = Blockers(field, e, look, cam.fieldOfView);
                        if (b < blocked) { blocked = b; close = e; }
                        if (b == 0) break;
                    }
                    cam.transform.SetPositionAndRotation(close, Quaternion.LookRotation(look - close));
                    notes.Add($"{lineup[i]} {back:F1}m b{blocked}");
                    yield return null;
                    Shot(cam, dir, closeName);
                }
                report.Add($"{shotName} {string.Join(", ", names)}: {CreatureBuildSystem.Count - baseCount} built, {string.Join(" ", notes)}");
                em.DestroyEntity(bench);
                bench.Dispose();
                for (int f = 0; f < 30; f++) yield return null;
            }
            GameStatus.Lines["~species"] = string.Join("; ", report);
            CreatureView.Current = default;
            FreezeCreatures(false);
        }

        static readonly List<string> brainLines = new List<string>();

        static bool FirstPlayer(EntityManager em, out float2 at)
        {
            using var pq = em.CreateEntityQuery(typeof(Player), typeof(Unity.Transforms.LocalTransform));
            using var players = pq.ToComponentDataArray<Unity.Transforms.LocalTransform>(Allocator.Temp);
            at = players.Length > 0 ? players[0].Position.xz : default;
            return players.Length > 0;
        }

        static void DestroyBrainBench(EntityManager em)
        {
            using var bq = em.CreateEntityQuery(typeof(CreatureState), typeof(CreatureBrain));
            using var all = bq.ToEntityArray(Allocator.Temp);
            foreach (var e in all) if (em.GetComponentData<CreatureState>(e).Id < 0) em.DestroyEntity(e);
        }

        static System.Collections.IEnumerator BrainOnly(string dir)
        {
            var server = ServerWorld();
            for (int k = 0; k < 600 && (server == null || CreaturePlanSystem.Planned == 0); k++)
            {
                yield return null;
                server = ServerWorld();
            }
            if (server == null) { System.IO.File.WriteAllText(System.IO.Path.Combine(dir, "brain-bench.txt"), "no server world"); yield break; }
            for (int k = 0; k < 120; k++) yield return null;
            var brain = BrainBench(server);
            while (brain.MoveNext()) yield return null;
            for (int i = 0; i < brainLines.Count; i++) GameStatus.Lines[$"~brain bench {i:D2}"] = brainLines[i];
            System.IO.File.WriteAllLines(System.IO.Path.Combine(dir, "brain-bench.txt"), brainLines);
        }

        static System.Collections.IEnumerator BrainBench(Unity.Entities.World server)
        {
            brainLines.Clear();
            var sem = server.EntityManager;
            var host = server.GetExistingSystem<CreatureHostSystem>();
            if (host == SystemHandle.Null) { brainLines.Add("brain bench: no host system"); yield break; }
            if (!FirstPlayer(sem, out float2 at)) { brainLines.Add("brain bench: no players"); yield break; }
            float reach = CreaturePlanSystem.DespawnReach > 0 ? CreaturePlanSystem.DespawnReach * 0.7f : 150f;
            var systems = new[] { host };
            FreezeCreatures(false);
            yield return null;
            double baseMs = TimeSystems(server, systems, BenchSamples);
            brainLines.Add($"brain baseline (plan creatures only): host {baseMs:F3} ms");
            using var brainRec = new SystemMarker(MarkerName(server, typeof(CreatureHostSystem)), 4);
            int[] counts = { 10, 50, 100, 250, 500, 2000, 5000 };
            for (int r = 0; r < counts.Length; r++)
            {
                int n = counts[r];
                AddBrainHerds(server, host, n, r, at, reach);
                yield return null;
                yield return null;
                var (ms, single) = TimeBoth(server, systems);
                yield return null;
                double frame = 0;
                for (int k = 0; k < 30; k++) { yield return null; frame = math.max(frame, brainRec.LastValue / 1e6); }
                brainLines.Add($"brain N {n}: host {ms:F3} ms ({(ms - baseMs) * 1000.0 / n:F2} us per creature over baseline) / {single:F3} ms one thread, worst in-frame marker {frame:F3} ms");
                DestroyBrainBench(sem);
                yield return null;
            }
            FreezeCreatures(true);
        }
    }
}
