using System.Collections.Generic;
using System.Linq;
using Unity.Entities;
using Unity.Profiling;
using UnityEngine;
using Stabby.World;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static readonly string[] WalkParts = { "terrain", "objects", "collision", "grass", "map", "creatures", "contacts" };

        static readonly (System.Type type, int part)[] WalkSystems =
        {
            (typeof(TerrainViewSystem), 0),
            (typeof(ObjectViewSystem), 1), (typeof(ObjectLodSystem), 1), (typeof(ContactFieldSystem), 6), (typeof(ClientObjectDeltaSystem), 6), (typeof(ServerObjectDeltaSystem), 6),
            (typeof(ObjectColumnsSystem), 2), (typeof(PlayerMoveSystem), 2),
            (typeof(GrassViewSystem), 3),
            (typeof(ClientMapSystem), 4), (typeof(ServerMapSystem), 4), (typeof(ClientChunkReceiveSystem), 4), (typeof(ServerChunkStreamSystem), 4),
            (typeof(CreatureBuildSystem), 5), (typeof(CreatureAnimSystem), 5), (typeof(CreatureDrawSystem), 5), (typeof(CreaturePlanSystem), 5), (typeof(CreatureHostSystem), 5),
        };

        const float FastWalkMps = 30f, FastWalkM = 2000f, NormalWalkM = 360f;

        static int lastLive, lastParts;

        static void ObjectApply(float[] row)
        {
            int at = WalkParts.Length + 6;
            row[at] = ObjectViewSystem.LastMs;
            row[at + 1] = Mathf.Max(0, ObjectViewSystem.LiveObjects - lastLive);
            row[at + 2] = Mathf.Max(0, ObjectViewSystem.PartsHeld - lastParts);
            row[at + 3] = ObjectViewSystem.LastDespawnMs;
            row[at + 4] = ObjectViewSystem.LastSpawnMs;
            row[at + 5] = ObjectViewSystem.LastDespawned;
            lastLive = ObjectViewSystem.LiveObjects;
            lastParts = ObjectViewSystem.PartsHeld;
        }

        static string ColumnsEqual(string label)
        {
            var parts = new List<string>();
            foreach (var w in Unity.Entities.World.All)
            {
                var sys = w.GetExistingSystemManaged<ObjectColumnsSystem>();
                if (sys != null && sys.Field != null) parts.Add(sys.CompareManaged(out _, out _, out _));
            }
            return $"columns {label} equal managed build: {string.Join("; ", parts)}";
        }

        static System.Collections.IEnumerator FastWalkTour(Camera cam)
        {
            var server = ServerWorld();
            var view = ViewWorld();
            Ground ground = default;
            bool hasGround = false;
            foreach (var gw in Unity.Entities.World.All)
            {
                using var gq = gw.EntityManager.CreateEntityQuery(typeof(Ground));
                if (gq.CalculateEntityCount() == 1) { ground = gq.GetSingleton<Ground>(); hasGround = true; break; }
            }
            if (server == null || view == null || !hasGround) { GameStatus.Lines["~walk"] = "walk: no worlds or ground"; yield break; }
            var args = System.Environment.GetCommandLineArgs();
            bool follow = System.Array.IndexOf(args, "-stabbyWalkView") >= 0;
            GameStatus.HoldCamera = !follow;
            int fovAt = System.Array.IndexOf(args, "-stabbyWalkFov");
            cam.fieldOfView = fovAt >= 0 && fovAt + 1 < args.Length && float.TryParse(args[fovAt + 1], out float fov) ? fov : 60f;
            int resAt = System.Array.IndexOf(args, "-stabbyWalkRes");
            int rows = resAt >= 0 && resAt + 1 < args.Length && int.TryParse(args[resAt + 1], out int r) ? r : 1080;
            var target = new RenderTexture(rows * 16 / 9, rows, 24);
            cam.targetTexture = target;
            yield return null;
            var start = new Vector2(home.x, home.z);
            using (var sq = server.EntityManager.CreateEntityQuery(typeof(SpawnPoint)))
                if (sq.CalculateEntityCount() == 1) start = sq.GetSingleton<SpawnPoint>().XZ;
            int fromAt = System.Array.IndexOf(args, "-stabbyWalkFrom");
            if (fromAt >= 0 && fromAt + 2 < args.Length && float.TryParse(args[fromAt + 1], out float fx) && float.TryParse(args[fromAt + 2], out float fz)) start = new Vector2(fx, fz);
            Vector2 d = WalkLine(ground, start, NormalWalkM + FastWalkM, out float land, out float relief);
            int to = System.Array.IndexOf(args, "-stabbyWalkTo");
            if (to >= 0 && to + 2 < args.Length && float.TryParse(args[to + 1], out float tx) && float.TryParse(args[to + 2], out float tz))
            {
                d = (new Vector2(tx, tz) - start).normalized;
                land = relief = -1;
            }
            else if (to >= 0 && to + 1 < args.Length && args[to + 1] == "mountain")
            {
                var peak = NearestRise(ground, start, 200f);
                d = (peak - start).normalized;
                land = -1;
                relief = Vector2.Distance(peak, start);
            }

            var recs = new List<(int part, SystemMarker rec)>();
            foreach (var w in Unity.Entities.World.All)
                foreach (var (type, part) in WalkSystems)
                    if (w.GetExistingSystem(type) != SystemHandle.Null)
                        recs.Add((part, new SystemMarker(MarkerName(w, type), 1)));
            var mainRec = ProfilerRecorder.StartNew(ProfilerCategory.Internal, "Main Thread", 1);
            var allocRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocated In Frame", 1);
            var allocCountRec = ProfilerRecorder.StartNew(ProfilerCategory.Memory, "GC Allocation In Frame Count", 1);
            var gfx = new GfxMemory();
            var lines = new List<string>
            {
                $"walk line from {start.x:F1},{start.y:F1} along {d.x:F2},{d.y:F2}: {land * 100:F0}% land, relief {relief:F0} m, FOV {cam.fieldOfView:F0}, {target.width}x{target.height}, quality {DetailView.Current.Quality:F2}, {recs.Count} system markers over {Unity.Entities.World.All.Count} worlds",
            };
            lines.Add($"load {MeshBudget.Report()}; " + UploadWatch.Cut("pre-walk"));
            SystemCost.Cut("ready to walk");
            try
            {
                if (System.Environment.GetEnvironmentVariable("STABBY_TRAVEL") == "1")
                {
                    for (var m = TravelMatrix(cam, server, view, ground, start, recs, mainRec, allocRec, allocCountRec, lines); m.MoveNext();) yield return null;
                    GameStatus.Lines["~walk"] = string.Join("\n", lines);
                    yield break;
                }
                foreach (var (label, from, length, speed) in new[] { ("normal", 0f, NormalWalkM, GameSettings.WalkSpeed), ("fast", NormalWalkM, FastWalkM, FastWalkMps) })
                {
                    var frames = new List<float[]>();
                    float along = from;
                    bool first = true;
                    int gcRuns = System.GC.CollectionCount(0);
                    string profileAt = System.Environment.GetEnvironmentVariable("STABBY_WALK_PROFILE");
                    bool profile = profileAt == label || label == "fast" && profileAt == "1";
                    MeshBudget.Reset();
                    UploadWatch.Cut("pre");
                    var churn0 = Churn();
                    var gfx0 = gfx.Snap();
                    float churnT0 = Time.realtimeSinceStartup;
                    while (along < from + length)
                    {
                        if (profile && frames.Count % 1000 == 0) WalkProfile(frames.Count / 1000);
                        if (!first)
                        {
                            var row = new float[WalkParts.Length + 12];
                            int runs = System.GC.CollectionCount(0);
                            row[WalkParts.Length + 3] = runs - gcRuns;
                            row[WalkParts.Length + 4] = allocRec.LastValue / 1024f;
                            row[WalkParts.Length + 5] = allocCountRec.LastValue;
                            ObjectApply(row);
                            gcRuns = runs;
                            row[0] = Time.unscaledDeltaTime * 1000f;
                            row[1] = mainRec.LastValue / 1e6f;
                            float sum = 0;
                            foreach (var (part, rec) in recs) { float ms = rec.LastValue / 1e6f; row[3 + part] += ms; sum += ms; }
                            row[2] = Mathf.Max(0, row[1] - sum);
                            frames.Add(row);
                        }
                        first = false;
                        along = Mathf.Min(from + length, along + speed * Mathf.Min(Time.deltaTime, 0.1f));
                        var at = start + d * along;
                        PlaceServerPlayers(server, at);
                        var foot = new Vector3(at.x, GroundHeight(at.x, at.y), at.y);
                        var fwd = new Vector3(d.x, 0, d.y);
                        var eye = foot - fwd * 6f + Vector3.up * 3f;
                        eye.y = Mathf.Max(eye.y, GroundHeight(eye.x, eye.z) + 1.5f);
                        if (!follow) cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(foot + fwd * 20f + Vector3.up * 1.2f - eye));
                        yield return null;
                    }
                    if (profile) UnityEngine.Profiling.Profiler.enabled = false;
                    SystemCost.Cut($"walk {label}");
                    lines.Add(WalkReport(label, speed, length, frames));
                    lines.Add(ChurnReport(label, churn0, Churn(), Time.realtimeSinceStartup - churnT0) + "; " + GfxMemory.Delta(gfx0, gfx.Snap()));
                    lines.Add($"{label} {MeshBudget.Report()}; " + UploadWatch.Cut(label));
                    for (var s = Settle(120); s.MoveNext();) yield return null;
                    lines.Add(Resident(view, label));
                    lines.Add(ColumnsEqual(label));
                    yield return null;
                }
                var end = start + d * (NormalWalkM + FastWalkM);
                var jump = TeleportSpot(ground, end, d);
                SystemCost.Cut("walk settle");
                PlaceServerPlayers(server, jump);
                var jfoot = new Vector3(jump.x, GroundHeight(jump.x, jump.y), jump.y);
                var jfwd = new Vector3(d.x, 0, d.y);
                var jeye = jfoot - jfwd * 6f + Vector3.up * 3f;
                jeye.y = Mathf.Max(jeye.y, GroundHeight(jeye.x, jeye.z) + 1.5f);
                cam.transform.SetPositionAndRotation(jeye, Quaternion.LookRotation(jfoot + jfwd * 20f + Vector3.up * 1.2f - jeye));
                MeshBudget.Reset();
                UploadWatch.Cut("pre");
                float t0 = Time.realtimeSinceStartup;
                var fill = new List<float[]>();
                int settled = 0;
                int fillRuns = System.GC.CollectionCount(0);
                while (settled < 3 && Time.realtimeSinceStartup - t0 < 120f)
                {
                    yield return null;
                    var row = new float[WalkParts.Length + 12];
                    int runs = System.GC.CollectionCount(0);
                    row[WalkParts.Length + 3] = runs - fillRuns;
                    row[WalkParts.Length + 4] = allocRec.LastValue / 1024f;
                    row[WalkParts.Length + 5] = allocCountRec.LastValue;
                    ObjectApply(row);
                    fillRuns = runs;
                    row[0] = Time.unscaledDeltaTime * 1000f;
                    row[1] = mainRec.LastValue / 1e6f;
                    float sum = 0;
                    foreach (var (part, rec) in recs) { float ms = rec.LastValue / 1e6f; row[3 + part] += ms; sum += ms; }
                    row[2] = Mathf.Max(0, row[1] - sum);
                    fill.Add(row);
                    settled = Loading() ? 0 : settled + 1;
                }
                float filled = Time.realtimeSinceStartup - t0;
                SystemCost.Cut("teleport fill");
                lines.Add($"teleport {Vector2.Distance(end, jump):F0} m to {jump.x:F0},{jump.y:F0}: view filled in {filled:F2} s ({fill.Count} frames{(settled < 3 ? ", timed out" : "")})");
                lines.Add(WalkReport("teleport fill", 0, 0, fill));
                lines.Add($"teleport fill {MeshBudget.Report()}; " + UploadWatch.Cut("teleport fill"));
                for (var s = Settle(240); s.MoveNext();) yield return null;
                var still = new List<float[]>();
                bool profileStill = System.Environment.GetEnvironmentVariable("STABBY_WALK_PROFILE") == "still";
                if (profileStill) WalkProfile(0);
                int stillRuns = System.GC.CollectionCount(0);
                for (int k = 0; k < 600; k++)
                {
                    yield return null;
                    var row = new float[WalkParts.Length + 12];
                    int runs = System.GC.CollectionCount(0);
                    row[WalkParts.Length + 3] = runs - stillRuns;
                    row[WalkParts.Length + 4] = allocRec.LastValue / 1024f;
                    row[WalkParts.Length + 5] = allocCountRec.LastValue;
                    ObjectApply(row);
                    stillRuns = runs;
                    row[0] = Time.unscaledDeltaTime * 1000f;
                    row[1] = mainRec.LastValue / 1e6f;
                    float sum = 0;
                    foreach (var (part, rec) in recs) { float ms = rec.LastValue / 1e6f; row[3 + part] += ms; sum += ms; }
                    row[2] = Mathf.Max(0, row[1] - sum);
                    still.Add(row);
                }
                if (profileStill) UnityEngine.Profiling.Profiler.enabled = false;
                lines.Add(WalkReport("standing after teleport", 0, 0, still));
                lines.Add(Resident(view, "after teleport"));
                lines.Add(ColumnsEqual("after teleport"));
                var mem = new MemoryCounters { Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MemoryCounters>() };
                GetProcessMemoryInfo(GetCurrentProcess(), ref mem, mem.Size);
                lines.Add($"memory: process peak working set {(ulong)mem.PeakWorkingSetSize / 1e9:F2} GB, now {(ulong)mem.WorkingSetSize / 1e9:F2} GB, peak commit {(ulong)mem.PeakPagefileUsage / 1e9:F2} GB; Unity reserved {UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / 1e9:F2} GB, allocated {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1e9:F2} GB, {GfxMemory.Report(gfx.Snap())}");
                int.TryParse(System.Environment.GetEnvironmentVariable("STABBY_WALK_SOAK"), out int soakS);
                if (soakS > 0)
                {
                    float soakL = NormalWalkM + FastWalkM, soakAlong = 0, soakT0 = Time.realtimeSinceStartup, nextSample = 0;
                    int leg = 0;
                    while (Time.realtimeSinceStartup - soakT0 < soakS)
                    {
                        float t = Time.realtimeSinceStartup - soakT0;
                        if (t >= nextSample) { lines.Add(SoakSample(server, view, t, gfx)); nextSample += 30f; }
                        soakAlong += FastWalkMps * Mathf.Min(Time.deltaTime, 0.1f);
                        if (soakAlong >= soakL) { soakAlong = 0; leg++; }
                        var sd = leg % 2 == 0 ? d : -d;
                        var at = (leg % 2 == 0 ? start : end) + sd * soakAlong;
                        PlaceServerPlayers(server, at);
                        var foot = new Vector3(at.x, GroundHeight(at.x, at.y), at.y);
                        var fwd = new Vector3(sd.x, 0, sd.y);
                        var eye = foot - fwd * 6f + Vector3.up * 3f;
                        eye.y = Mathf.Max(eye.y, GroundHeight(eye.x, eye.z) + 1.5f);
                        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(foot + fwd * 20f + Vector3.up * 1.2f - eye));
                        yield return null;
                    }
                    for (var s = Settle(240); s.MoveNext();) yield return null;
                    lines.Add(SoakSample(server, view, Time.realtimeSinceStartup - soakT0, gfx) + " (settled)");
                }
            }
            finally
            {
                cam.targetTexture = null;
                Object.DestroyImmediate(target);
                foreach (var (_, rec) in recs) rec.Dispose();
                mainRec.Dispose();
                allocRec.Dispose();
                allocCountRec.Dispose();
                gfx.Dispose();
            }
            GameStatus.Lines["~walk"] = string.Join("\n", lines);
        }

        const float TravelM = 1200f, TravelMargin = 300f;
        static readonly float[] TravelSpeeds = { 12f, 30f, 60f };
        static readonly string[] TravelRoutes = { "plains", "forest", "town", "coast", "mountains" };
        static readonly string[] PlainsBiomes = { "steppe", "savanna", "shrubland", "meadow" };

        static string[] TravelFilter(string env, string[] all)
        {
            var v = System.Environment.GetEnvironmentVariable(env);
            return string.IsNullOrEmpty(v) ? all : v.Split(',');
        }

        static bool FindTravelRoute(GeneratedWorld map, Ground ground, Vector2 spawn, System.Func<Vector2, bool> good, float minRelief, float maxRelief, out Vector2 start, out Vector2 d, out string why)
        {
            int n = map.Config.Size;
            float cm = map.Config.CellMeters, top = n * cm;
            var starts = new List<Vector2>();
            for (float z = TravelMargin; z < top - TravelMargin; z += 80f)
                for (float x = TravelMargin; x < top - TravelMargin; x += 80f) starts.Add(new Vector2(x, z));
            starts.Sort((a, b) => (a - spawn).sqrMagnitude.CompareTo((b - spawn).sqrMagnitude));
            float bestScore = -1;
            start = spawn; d = Vector2.up; why = "none";
            foreach (var s0 in starts)
                for (int k = 0; k < 16; k++)
                {
                    float a = k * Mathf.PI / 8;
                    var dir = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                    var e = s0 + dir * TravelM;
                    if (e.x < TravelMargin || e.y < TravelMargin || e.x > top - TravelMargin || e.y > top - TravelMargin) continue;
                    int on = 0, cnt = 0;
                    float lo = float.MaxValue, hi = float.MinValue;
                    for (float t = 0; t <= TravelM; t += 40f, cnt++)
                    {
                        var p = s0 + dir * t;
                        if (!good(p)) continue;
                        on++;
                        float h = ground.Surface(p.x, p.y);
                        lo = Mathf.Min(lo, h);
                        hi = Mathf.Max(hi, h);
                    }
                    float frac = on / (float)cnt, relief = on > 0 ? hi - lo : 0;
                    bool fits = relief >= minRelief && relief <= maxRelief;
                    float score = frac + (fits ? 1f : 0f);
                    if (score > bestScore) { bestScore = score; start = s0; d = dir; why = $"{frac * 100:F0}% matching, relief {relief:F0} m, {Mathf.Sqrt((s0 - spawn).sqrMagnitude):F0} m from spawn{(fits ? "" : ", relief outside target")}"; }
                    if (frac >= 0.92f && fits) return true;
                }
            return bestScore >= 0;
        }

        static System.Collections.IEnumerator TravelMatrix(Camera cam, Unity.Entities.World server, Unity.Entities.World view, Ground ground, Vector2 spawn, List<(int part, SystemMarker rec)> recs, ProfilerRecorder mainRec, ProfilerRecorder allocRec, ProfilerRecorder allocCountRec, List<string> lines)
        {
            GeneratedWorld map = view.GetExistingSystemManaged<ClientMapSystem>()?.Map;
            var field = view.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field;
            if (map == null || field == null) { lines.Add("travel: no map or object field"); yield break; }
            int n = map.Config.Size;
            float cm = map.Config.CellMeters;
            int Cell(Vector2 p) => Mathf.Clamp((int)(p.y / cm), 0, n - 1) * n + Mathf.Clamp((int)(p.x / cm), 0, n - 1);
            bool Land(Vector2 p) => !map.Sea[Cell(p)];
            bool InSet(Vector2 p, System.Func<string, bool> pick) { int b = map.Biome[Cell(p)]; return b >= 0 && Land(p) && pick(map.BiomeIds[b]); }
            bool SeaNear(Vector2 p, float r)
            {
                for (int k = 0; k < 8; k++)
                {
                    float a = k * Mathf.PI / 4;
                    if (map.Sea[Cell(p + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r)]) return true;
                }
                return false;
            }
            var plans = System.Threading.Tasks.Task.Run(() => field.TownPlans());
            while (!plans.IsCompleted) yield return null;
            var routes = new List<(string name, Vector2 start, Vector2 d, string why)>();
            foreach (var name in TravelFilter("STABBY_TRAVEL_ROUTES", TravelRoutes))
            {
                bool ok;
                Vector2 st, dir;
                string why;
                switch (name)
                {
                    case "plains": ok = FindTravelRoute(map, ground, spawn, p => InSet(p, id => System.Array.IndexOf(PlainsBiomes, id) >= 0), 0, 60f, out st, out dir, out why); break;
                    case "forest": ok = FindTravelRoute(map, ground, spawn, p => InSet(p, id => System.Array.IndexOf(TreeBiomes, id) >= 0), 0, 200f, out st, out dir, out why); break;
                    case "coast": ok = FindTravelRoute(map, ground, spawn, p => Land(p) && SeaNear(p, 100f), 0, 120f, out st, out dir, out why); break;
                    case "mountains": ok = FindTravelRoute(map, ground, spawn, Land, 250f, 2000f, out st, out dir, out why); break;
                    case "town":
                        {
                            var town = plans.Result.OrderBy(p => (new Vector2(p.X, p.Z) - spawn).sqrMagnitude).FirstOrDefault();
                            ok = town != null;
                            st = spawn; dir = Vector2.up; why = "no town";
                            if (!ok) break;
                            var c = new Vector2(town.X, town.Z);
                            float best = -1, top = n * cm;
                            for (int k = 0; k < 16; k++)
                            {
                                float a = k * Mathf.PI / 8;
                                var dd = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                                var s0 = c - dd * TravelM;
                                if (s0.x < 100 || s0.y < 100 || s0.x > top - 100 || s0.y > top - 100) continue;
                                int on = 0, cnt = 0;
                                for (float t = 0; t <= TravelM; t += 40f, cnt++) if (Land(s0 + dd * t)) on++;
                                float score = on / (float)cnt;
                                if (score > best) { best = score; st = s0; dir = dd; why = $"town {town.X:F0},{town.Z:F0} tier {town.Tier}, {score * 100:F0}% land, approach ends at its centre"; }
                            }
                            ok = best >= 0;
                            break;
                        }
                    default: continue;
                }
                if (!ok) { lines.Add($"travel route {name}: none found"); continue; }
                routes.Add((name, st, dir, why));
                lines.Add($"travel route {name}: start {st.x:F0},{st.y:F0} dir {dir.x:F2},{dir.y:F2}, {why}");
            }
            var table = new List<string> { "route\tm/s\tframes\tworst dt ms\t>33 ms %\tp99 dt ms\tworst main ms\tworst at m\tbehind(worst) terrain/near/objpend\tmax terrain behind\tframes behind %\tchunks applied\tmeshes made\tdestroyed" };
            var worstAll = new List<(float ms, string text)>();
            foreach (var (name, st, d, _) in routes)
                foreach (float speed in TravelFilter("STABBY_TRAVEL_SPEEDS", new[] { "12", "30", "60" }).Select(float.Parse))
                {
                    var back = st;
                    PlaceServerPlayers(server, back);
                    var foot0 = new Vector3(back.x, GroundHeight(back.x, back.y), back.y);
                    var fwd = new Vector3(d.x, 0, d.y);
                    var eye0 = foot0 - fwd * 6f + Vector3.up * 3f;
                    eye0.y = Mathf.Max(eye0.y, GroundHeight(eye0.x, eye0.z) + 1.5f);
                    cam.transform.SetPositionAndRotation(eye0, Quaternion.LookRotation(foot0 + fwd * 20f + Vector3.up * 1.2f - eye0));
                    for (var s = Settle(240); s.MoveNext();) yield return null;
                    for (var s = Settle(120); s.MoveNext();) yield return null;
                    var frames = new List<float[]>();
                    var extra = new List<float[]>();
                    float along = 0;
                    bool first = true;
                    var churn0 = Churn();
                    int gcRuns = System.GC.CollectionCount(0);
                    while (along < TravelM)
                    {
                        if (!first)
                        {
                            var row = new float[WalkParts.Length + 12];
                            int runs = System.GC.CollectionCount(0);
                            row[WalkParts.Length + 3] = runs - gcRuns;
                            row[WalkParts.Length + 4] = allocRec.LastValue / 1024f;
                            row[WalkParts.Length + 5] = allocCountRec.LastValue;
                            ObjectApply(row);
                            gcRuns = runs;
                            row[0] = Time.unscaledDeltaTime * 1000f;
                            row[1] = mainRec.LastValue / 1e6f;
                            float sum = 0;
                            foreach (var (part, rec) in recs) { float ms = rec.LastValue / 1e6f; row[3 + part] += ms; sum += ms; }
                            row[2] = Mathf.Max(0, row[1] - sum);
                            frames.Add(row);
                            extra.Add(new[] { along, GameStatus.TerrainBehind, GameStatus.TerrainNearBehind, ObjectViewSystem.Pending, ObjectViewSystem.ReadyAround(cam.transform.position, ReadyWithin) ? 0f : 1f });
                        }
                        first = false;
                        along = Mathf.Min(TravelM, along + speed * Mathf.Min(Time.deltaTime, 0.1f));
                        var at = st + d * along;
                        PlaceServerPlayers(server, at);
                        var foot = new Vector3(at.x, GroundHeight(at.x, at.y), at.y);
                        var eye = foot - fwd * 6f + Vector3.up * 3f;
                        eye.y = Mathf.Max(eye.y, GroundHeight(eye.x, eye.z) + 1.5f);
                        cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(foot + fwd * 20f + Vector3.up * 1.2f - eye));
                        yield return null;
                    }
                    var dts = frames.Select(f => f[0]).OrderBy(x => x).ToList();
                    int wi = 0;
                    for (int i = 1; i < frames.Count; i++) if (frames[i][0] > frames[wi][0]) wi = i;
                    if (frames.Count == 0) continue;
                    var churn1 = Churn();
                    var we = extra[wi];
                    float maxBehind = extra.Max(e => e[1]);
                    float behindShare = extra.Count(e => e[1] > 0 || e[4] > 0) * 100f / extra.Count;
                    float worstMain = frames.Max(f => f[1]);
                    int over = frames.Count(f => f[0] > 33f);
                    table.Add($"{name}\t{speed:F0}\t{frames.Count}\t{frames[wi][0]:F0}\t{over * 100f / frames.Count:F2}\t{Pct(dts, 0.99f):F1}\t{worstMain:F0}\t{we[0]:F0}\t{we[1]:F0}/{we[2]:F0}/{we[3]:F0}\t{maxBehind:F0}\t{behindShare:F1}\t{churn1.chunks - churn0.chunks}\t{churn1.made - churn0.made}\t{churn1.destroyed - churn0.destroyed}");
                    lines.Add(WalkReport($"{name} {speed:F0}", speed, TravelM, frames));
                    var parts = string.Join(", ", Enumerable.Range(2, WalkParts.Length + 1).Where(c => frames[wi][c] >= 0.5f).Select(c => $"{(c == 2 ? "other" : WalkParts[c - 3])} {frames[wi][c]:F1}"));
                    worstAll.Add((frames[wi][0], $"{name} {speed:F0} m/s: dt {frames[wi][0]:F0} ms (main {frames[wi][1]:F0}) at {we[0]:F0} m, {parts}{(frames[wi][WalkParts.Length + 3] > 0 ? ", GC" : "")}, alloc {frames[wi][WalkParts.Length + 4]:F0} KB, behind {we[1]:F0}/{we[2]:F0}/{we[3]:F0}"));
                }
            lines.Add("travel table (frame dt, 1080p, " + TravelM + " m per leg; behind = terrain chunks behind, near ring chunks behind, object chunks pending):\n" + string.Join("\n", table));
            lines.Add("travel worst frames:\n" + string.Join("\n", worstAll.OrderByDescending(w => w.ms).Take(6).Select(w => w.text)));
            var outPath = System.IO.Path.GetFullPath("../out/perf/fast-travel.txt");
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(outPath));
            System.IO.File.WriteAllText(outPath, string.Join("\n", lines));
        }

        static string SoakSample(Unity.Entities.World server, Unity.Entities.World view, float t, GfxMemory gfx)
        {
            var mem = new MemoryCounters { Size = (uint)System.Runtime.InteropServices.Marshal.SizeOf<MemoryCounters>() };
            GetProcessMemoryInfo(GetCurrentProcess(), ref mem, mem.Size);
            using var vq = view.EntityManager.CreateEntityQuery(typeof(CreatureRoot));
            using var sq = server.EntityManager.CreateEntityQuery(typeof(CreatureRoot));
            return $"soak {t:F0} s: working set {(ulong)mem.WorkingSetSize / 1e9:F2} GB, Unity allocated {UnityEngine.Profiling.Profiler.GetTotalAllocatedMemoryLong() / 1e9:F3} GB, reserved {UnityEngine.Profiling.Profiler.GetTotalReservedMemoryLong() / 1e9:F3} GB, mono {System.GC.GetTotalMemory(false) / 1e6:F0} MB, {GfxMemory.Report(gfx.Snap())}; {ObjectViewSystem.LiveObjects} objects ({ObjectViewSystem.LiveInstances} instanced), {ObjectViewSystem.ChunksHeld} object chunks, {view.EntityManager.UniversalQuery.CalculateEntityCount()} view-world entities, {vq.CalculateEntityCount()} view creatures, {sq.CalculateEntityCount()} server creatures, {server.EntityManager.UniversalQuery.CalculateEntityCount()} server entities";
        }

        static (long bytes, long native, int chunks, int allocs, int made, int destroyed) Churn() =>
            (TerrainViewSystem.ChunkBytes, TerrainViewSystem.NativeBytes, TerrainViewSystem.ChunksApplied, TerrainViewSystem.NativeAllocs, TerrainViewSystem.MeshesMade, TerrainViewSystem.MeshesDestroyed);

        static string ChurnReport(string label, (long bytes, long native, int chunks, int allocs, int made, int destroyed) a, (long bytes, long native, int chunks, int allocs, int made, int destroyed) b, float seconds)
        {
            int chunks = Mathf.Max(1, b.chunks - a.chunks);
            float minutes = Mathf.Max(seconds, 1e-3f) / 60f;
            return $"terrain churn {label}: {b.chunks - a.chunks} chunks applied in {seconds:F1} s, managed {(b.bytes - a.bytes) / (double)chunks:F0} B/chunk, native {(b.allocs - a.allocs) / (double)chunks:F2} allocs and {(b.native - a.native) / 1024.0 / chunks:F0} KB/chunk, meshes made {b.made - a.made} ({(b.made - a.made) / minutes:F1}/min), destroyed {b.destroyed - a.destroyed}";
        }

        sealed class GfxMemory : System.IDisposable
        {
            static readonly string[] Names = { "Gfx Used Memory", "Gfx Reserved Memory", "System Used Memory" };
            readonly ProfilerRecorder[] recs = new ProfilerRecorder[Names.Length];

            public GfxMemory()
            {
                for (int i = 0; i < Names.Length; i++) recs[i] = ProfilerRecorder.StartNew(ProfilerCategory.Memory, Names[i]);
            }

            public long[] Snap()
            {
                var v = new long[Names.Length + 1];
                v[0] = UnityEngine.Profiling.Profiler.GetAllocatedMemoryForGraphicsDriver();
                for (int i = 0; i < Names.Length; i++) v[i + 1] = recs[i].Valid ? recs[i].CurrentValue : -1;
                return v;
            }

            static string Mb(long b) => b < 0 ? "n/a" : $"{b / 1e6:F0} MB";

            public static string Report(long[] v) => $"graphics driver {Mb(v[0])}, gfx used {Mb(v[1])}, gfx reserved {Mb(v[2])}, system used {Mb(v[3])}";

            public static string Delta(long[] a, long[] b)
            {
                string D(int i) => a[i] < 0 || b[i] < 0 ? "n/a" : $"{(b[i] - a[i]) / 1e6:+0;-0;0} MB";
                return $"graphics driver {D(0)}, gfx used {D(1)}, gfx reserved {D(2)}, system used {D(3)} (now {Report(b)})";
            }

            public void Dispose()
            {
                for (int i = 0; i < recs.Length; i++) recs[i].Dispose();
            }
        }

        static void WalkProfile(int segment)
        {
            UnityEngine.Profiling.Profiler.enabled = false;
            UnityEngine.Profiling.Profiler.logFile = System.IO.Path.GetFullPath($"../out/unity/spike-walk-{segment:D3}.raw");
            UnityEngine.Profiling.Profiler.enableBinaryLog = true;
            UnityEngine.Profiling.Profiler.enableAllocationCallstacks = true;
            UnityEngine.Profiling.Profiler.enabled = true;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
        struct MemoryCounters
        {
            public uint Size, PageFaultCount;
            public System.UIntPtr PeakWorkingSetSize, WorkingSetSize, QuotaPeakPagedPoolUsage, QuotaPagedPoolUsage, QuotaPeakNonPagedPoolUsage, QuotaNonPagedPoolUsage, PagefileUsage, PeakPagefileUsage;
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern System.IntPtr GetCurrentProcess();

        [System.Runtime.InteropServices.DllImport("psapi.dll")]
        static extern bool GetProcessMemoryInfo(System.IntPtr process, ref MemoryCounters counters, uint size);

        static string Resident(Unity.Entities.World view, string label)
        {
            GameStatus.Line("terrain", out var terrain);
            return $"resident {label}: {ObjectViewSystem.LiveObjects} objects ({ObjectViewSystem.LiveInstances} instanced), {ObjectViewSystem.ChunksHeld} object chunks, {ObjectViewSystem.PartsHeld} parts, {view.EntityManager.UniversalQuery.CalculateEntityCount()} view-world entities; {terrain}; {GrassViewSystem.Counts()}";
        }

        static Vector2 TeleportSpot(Ground ground, Vector2 from, Vector2 d)
        {
            float top = ground.Top, margin = 300f;
            var side = new Vector2(-d.y, d.x);
            foreach (float m in new[] { 1f, -1f })
                for (float dist = 1600f; dist >= 800f; dist -= 200f)
                {
                    var p = from + side * m * dist;
                    if (p.x < margin || p.y < margin || p.x > top - margin || p.y > top - margin) continue;
                    if (ground.Surface(p.x, p.y) > 2f) return p;
                }
            return new Vector2(top - from.x, top - from.y);
        }

        static Vector2 NearestRise(Ground ground, Vector2 start, float rise)
        {
            float h0 = ground.Surface(start.x, start.y), top = ground.Top;
            for (float r = 100f; r < 6000f; r += 25f)
                for (int k = 0; k < 128; k++)
                {
                    float a = k * Mathf.PI / 64;
                    var p = start + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * r;
                    if (p.x < 0 || p.y < 0 || p.x > top || p.y > top) continue;
                    if (ground.Surface(p.x, p.y) - h0 > rise) return p;
                }
            return start + Vector2.up;
        }

        static Vector2 WalkLine(Ground ground, Vector2 start, float length, out float land, out float relief)
        {
            Vector2 best = new Vector2(0, 1);
            float bestScore = float.MinValue, top = ground.Top;
            land = relief = 0;
            for (int k = 0; k < 16; k++)
            {
                float a = k * Mathf.PI / 8;
                var d = new Vector2(Mathf.Sin(a), Mathf.Cos(a));
                int on = 0, n = 0;
                float lo = float.MaxValue, hi = float.MinValue, steps = 0, prev = 0;
                for (float s = 0; s <= length; s += 20f, n++)
                {
                    var p = start + d * s;
                    if (p.x < 0 || p.y < 0 || p.x > top || p.y > top) continue;
                    float h = ground.Surface(p.x, p.y);
                    if (h <= 1f) continue;
                    on++;
                    lo = Mathf.Min(lo, h);
                    hi = Mathf.Max(hi, h);
                    if (s > 0) steps += Mathf.Abs(h - prev);
                    prev = h;
                }
                float fraction = on / (float)n, range = on > 0 ? hi - lo : 0;
                float score = fraction * 1000f + Mathf.Min(range, 300f) + Mathf.Min(steps, 2000f) * 0.05f;
                if (score > bestScore) { bestScore = score; best = d; land = fraction; relief = range; }
            }
            return best;
        }

        static string GcStats(IEnumerable<float> kb, IEnumerable<float> count)
        {
            var k = kb.OrderBy(x => x).ToList();
            var c = count.OrderBy(x => x).ToList();
            return $"GC alloc KB/frame p50 {Pct(k, 0.5f):F1} p99 {Pct(k, 0.99f):F1} max {(k.Count > 0 ? k[k.Count - 1] : 0):F1}, allocs/frame p50 {Pct(c, 0.5f):F0} p99 {Pct(c, 0.99f):F0} max {(c.Count > 0 ? c[c.Count - 1] : 0):F0}, {c.Count(x => x > 0)} of {c.Count} frames allocating";
        }

        static float Pct(List<float> sorted, float p) => sorted.Count == 0 ? 0 : sorted[Mathf.Min(sorted.Count - 1, (int)(sorted.Count * p))];

        static string WalkReport(string label, float speed, float length, List<float[]> frames)
        {
            var names = new[] { "frame dt", "main thread", "other" }.Concat(WalkParts).ToArray();
            int gcAt = names.Length;
            var parts = new List<string>();
            for (int c = 0; c < names.Length; c++)
            {
                var xs = frames.Select(f => f[c]).OrderBy(x => x).ToList();
                parts.Add($"{names[c]} p50 {Pct(xs, 0.5f):F1} p99 {Pct(xs, 0.99f):F1} max {(xs.Count > 0 ? xs[xs.Count - 1] : 0):F1}");
            }
            int over = frames.Count(f => f[1] > 33f), overDt = frames.Count(f => f[0] > 33f);
            int streaming = frames.Count(f => f[3] + f[4] + f[5] + f[6] + f[7] > 33f);
            int collections = frames.Count(f => f[gcAt] > 0), slowCollections = frames.Count(f => f[gcAt] > 0 && f[1] > 15f), slowOthers = frames.Count(f => f[gcAt] == 0 && f[1] > 15f);
            var worst = frames.Select((f, i) => (f, i)).OrderByDescending(x => x.f[1]).Take(8)
                .Select(x => $"#{x.i} {x.f[1]:F0} ms (" + string.Join(", ", Enumerable.Range(2, names.Length - 2).Where(c => x.f[c] >= 0.5f).Select(c => $"{names[c]} {x.f[c]:F1}")) + (x.f[gcAt] > 0 ? ", GC" : "") + $", alloc {x.f[gcAt + 1]:F0} KB)");
            int oc = WalkParts.Length + 6;
            string Col(int c, string n) { var xs = frames.Select(f => f[c]).OrderBy(x => x).ToList(); return $"{n} p50 {Pct(xs, 0.5f):F2} p99 {Pct(xs, 0.99f):F2} max {(xs.Count > 0 ? xs[xs.Count - 1] : 0):F2}"; }
            int withObjects = frames.Count(f => f[oc + 1] > 0 || f[oc + 2] > 0);
            var viewShare = frames.Sum(f => f[oc]) / System.Math.Max(0.001f, frames.Sum(f => f[1]));
            var worstView = frames.Select((f, i) => (f, i)).OrderByDescending(x => x.f[1]).Take(8).Count(x => x.f[4] >= 0.5f);
            return $"walk {label} {speed:F0} m/s over {length:F0} m, {frames.Count} frames: {over} of {frames.Count} main-thread frames over 33 ms ({(frames.Count > 0 ? over * 100f / frames.Count : 0):F2}%; {overDt} by dt, {(frames.Count > 0 ? overDt * 100f / frames.Count : 0):F2}%), {streaming} with streaming systems over 33 ms; {collections} GC frames ({slowCollections} over 15 ms, {slowOthers} non-GC over 15 ms), {GcStats(frames.Select(f => f[gcAt + 1]), frames.Select(f => f[gcAt + 2]))}\n  " +
                   string.Join("\n  ", parts) + $"\n  object view update: {Col(oc, "ms")}, {Col(oc + 1, "entities added")}, {Col(oc + 2, "parts added")}, {withObjects} frames adding, {viewShare * 100:F1}% of main thread, in {worstView} of the 8 worst frames; {Col(oc + 3, "despawn ms")}, {Col(oc + 4, "spawn ms")}, {Col(oc + 5, "entities removed")}" + "\n  worst: " + string.Join("; ", worst);
        }
    }
}
