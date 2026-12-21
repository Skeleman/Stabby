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
