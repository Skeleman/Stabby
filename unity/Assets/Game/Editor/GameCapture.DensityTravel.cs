using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float TravelMps = 60f, TravelHalfX = 1500f, TravelHalfZ = 750f, LeaveM = 1500f;
        const double TravelHitchMs = 50.0;

        static double ResidentCacheMb(out string detail)
        {
            const double mb = 1024.0 * 1024.0;
            long field = 0, columns = 0;
            int chunks = 0, fine = 0, regions = 0, reach = 0;
            var seen = new HashSet<Stabby.World.ObjectField>();
            foreach (var w in Unity.Entities.World.All)
            {
                var cols = w.GetExistingSystemManaged<ObjectColumnsSystem>();
                if (cols != null)
                {
                    columns += cols.InstanceBytes(out int r);
                    regions += r;
                    if (cols.Field != null && seen.Add(cols.Field)) { field += cols.Field.CacheBytes(out int c, out int f); chunks += c; fine += f; }
                }
                var server = w.GetExistingSystemManaged<ServerObjectDeltaSystem>();
                if (server?.Tables != null && server.Tables.Chunks.IsCreated) reach += server.Tables.Chunks.Count;
                var client = w.GetExistingSystemManaged<ClientObjectDeltaSystem>();
                if (client?.Tables != null && client.Tables.Chunks.IsCreated) reach += client.Tables.Chunks.Count;
            }
            detail = $"field cache {field / mb:F1} MB ({chunks} chunks, {fine} fine tiles), column instances {columns / mb:F1} MB ({regions} regions), reach tables {reach} chunks";
            return (field + columns) / mb;
        }

        static List<Vector2> TravelRoute(float size)
        {
            float c = size * 0.5f;
            return new List<Vector2> { new Vector2(c - TravelHalfX, c - TravelHalfZ), new Vector2(c + TravelHalfX, c - TravelHalfZ), new Vector2(c + TravelHalfX, c + TravelHalfZ), new Vector2(c - TravelHalfX, c + TravelHalfZ) };
        }

        static void TravelPose(Camera cam, Unity.Entities.World server, List<Vector2> route, float along)
        {
            int leg = 1;
            float left = along;
            while (leg < route.Count - 1 && left > Vector2.Distance(route[leg - 1], route[leg])) { left -= Vector2.Distance(route[leg - 1], route[leg]); leg++; }
            var d = (route[leg] - route[leg - 1]).normalized;
            var at = route[leg - 1] + d * Mathf.Min(left, Vector2.Distance(route[leg - 1], route[leg]));
            PlaceServerPlayers(server, at);
            var foot = new Vector3(at.x, GroundHeight(at.x, at.y), at.y);
            var fwd = new Vector3(d.x, 0, d.y);
            var eye = foot - fwd * 6f + Vector3.up * 3f;
            eye.y = Mathf.Max(eye.y, GroundHeight(eye.x, eye.z) + 1.5f);
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(foot + fwd * 20f + Vector3.up * 1.2f - eye));
        }

        static System.Collections.IEnumerator DensityLeave(Camera cam, Unity.Entities.World server, Vector2 from, Dictionary<string, string> row, List<string> lines)
        {
            var inv = CultureInfo.InvariantCulture;
            float c = Stabby.World.WorldConfig.MapMeters * 0.5f;
            var out2 = new Vector2(c, c) - from;
            var dir = out2.magnitude < 1f ? Vector2.right : out2.normalized;
            var route = new List<Vector2> { from, from + dir * LeaveM };
            TravelPose(cam, server, route, 0);
            for (var w = Settle(120); w.MoveNext();) yield return null;
            for (int k = 0; k < 1800 && ObjectViewSystem.Pending > 0; k++) yield return null;
            for (var w = Settle(60); w.MoveNext();) yield return null;
            var frames = new List<double>();
            var loads = new List<double>();
            var unloads = new List<double>();
            var loadRecs = ObjectMarkers(n => n == "ObjectView.LoadChunks");
            int live0 = ObjectViewSystem.LiveObjects, chunks0 = ObjectViewSystem.ChunksUnloaded, released = 0, releasedMax = 0;
            float along = 0, worstAt = 0;
            double worst = 0, worstLoad = 0, worstUnload = 0;
            int worstReleased = 0;
            while (along < LeaveM)
            {
                along = Mathf.Min(LeaveM, along + TravelMps * Mathf.Min(Time.deltaTime, 0.1f));
                TravelPose(cam, server, route, along);
                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000.0);
                double load = 0;
                foreach (var r in loadRecs) load += r.LastValue / 1e6;
                loads.Add(load);
                unloads.Add(ObjectViewSystem.LastDespawnMs);
                released += ObjectViewSystem.LastDespawned;
                releasedMax = Mathf.Max(releasedMax, ObjectViewSystem.LastDespawned);
                if (frames[frames.Count - 1] > worst) { worst = frames[frames.Count - 1]; worstAt = along; worstLoad = load; worstUnload = ObjectViewSystem.LastDespawnMs; worstReleased = ObjectViewSystem.LastDespawned; }
            }
            foreach (var r in loadRecs) r.Dispose();
            double Pct(List<double> xs, double p) { var a = xs.OrderBy(x => x).ToArray(); return a.Length == 0 ? 0 : a[System.Math.Min(a.Length - 1, (int)System.Math.Ceiling(p * a.Length) - 1)]; }
            row["leave_m"] = LeaveM.ToString("F0", inv);
            row["leave_frame_p99_ms"] = Pct(frames, 0.99).ToString("F2", inv);
            row["leave_frame_max_ms"] = frames.Max().ToString("F2", inv);
            row["leave_load_max_ms"] = loads.Max().ToString("F3", inv);
            row["leave_unload_p99_ms"] = Pct(unloads, 0.99).ToString("F3", inv);
            row["leave_unload_max_ms"] = unloads.Max().ToString("F3", inv);
            row["leave_released_max"] = releasedMax.ToString();
            row["leave_released"] = released.ToString();
            row["leave_chunks_unloaded"] = (ObjectViewSystem.ChunksUnloaded - chunks0).ToString();
            lines.Add($"density leave {LeaveM:F0} m from {from.x:F0},{from.y:F0} at {TravelMps:F0} m/s, {frames.Count} frames: frame p50 {Pct(frames, 0.5):F2} p99 {row["leave_frame_p99_ms"]} max {row["leave_frame_max_ms"]} ms, worst at {worstAt:F0} m (load {worstLoad:F3} ms, release {worstUnload:F3} ms, {worstReleased} entities released); load p99 {Pct(loads, 0.99):F3} max {row["leave_load_max_ms"]} ms; release p99 {row["leave_unload_p99_ms"]} max {row["leave_unload_max_ms"]} ms, {released} entities released (most in one frame {releasedMax}), {row["leave_chunks_unloaded"]} chunks unloaded, live objects {live0} -> {ObjectViewSystem.LiveObjects}");
        }

        static System.Collections.IEnumerator DensityTravel(Camera cam, Dictionary<string, string> row, List<string> lines, Vector2? dense)
        {
            var inv = CultureInfo.InvariantCulture;
            var server = ServerWorld();
            if (server == null) { lines.Add("density travel: no server world"); yield break; }
            float size = Stabby.World.WorldConfig.MapMeters;
            var route = TravelRoute(size);
            float length = 0;
            for (int i = 1; i < route.Count; i++) length += Vector2.Distance(route[i - 1], route[i]);
            TravelPose(cam, server, route, 0);
            for (var w = Settle(120); w.MoveNext();) yield return null;
            for (int k = 0; k < 1800 && ObjectViewSystem.Pending > 0; k++) yield return null;
            for (var w = Settle(60); w.MoveNext();) yield return null;
            var frames = new List<double>();
            var loads = new List<double>();
            var unloads = new List<double>();
            int releasedMax = 0, chunks0 = ObjectViewSystem.ChunksUnloaded;
            double worstUnload = 0;
            var loadRecs = ObjectMarkers(n => n == "ObjectView.LoadChunks");
            int recollects0 = ObjectViewSystem.Recollects;
            double native0 = RecorderMb("Total Used Memory"), cache0 = ResidentCacheMb(out _);
            double nativeLeg = native0, cacheLeg = cache0, cacheMax = cache0;
            float firstLeg = Vector2.Distance(route[0], route[1]);
            bool legDone = false;
            float along = 0;
            var samples = new List<string>();
            float worstAt = 0;
            double worst = 0;
            double worstLoad = 0;
            int gc0 = System.GC.CollectionCount(2);
            int nextSample = 0;
            while (along < length)
            {
                along = Mathf.Min(length, along + TravelMps * Mathf.Min(Time.deltaTime, 0.1f));
                TravelPose(cam, server, route, along);
                yield return null;
                frames.Add(Time.unscaledDeltaTime * 1000.0);
                double load = 0;
                foreach (var r in loadRecs) load += r.LastValue / 1e6;
                loads.Add(load);
                unloads.Add(ObjectViewSystem.LastDespawnMs);
                releasedMax = Mathf.Max(releasedMax, ObjectViewSystem.LastDespawned);
                if (frames[frames.Count - 1] > worst) { worst = frames[frames.Count - 1]; worstAt = along; worstLoad = load; worstUnload = ObjectViewSystem.LastDespawnMs; }
                if (frames.Count >= nextSample)
                {
                    nextSample += 600;
                    double c = ResidentCacheMb(out _);
                    cacheMax = System.Math.Max(cacheMax, c);
                    samples.Add($"{along:F0} m native {RecorderMb("Total Used Memory"):F0} MB cache {c:F1} MB");
                }
                if (!legDone && along >= firstLeg)
                {
                    legDone = true;
                    nativeLeg = RecorderMb("Total Used Memory");
                    cacheLeg = ResidentCacheMb(out _);
                }
            }
            foreach (var r in loadRecs) r.Dispose();
            for (var w = Settle(30); w.MoveNext();) yield return null;
            double nativeEnd = RecorderMb("Total Used Memory"), cacheEnd = ResidentCacheMb(out string detail);
            cacheMax = System.Math.Max(cacheMax, cacheEnd);
            double Pct(List<double> xs, double p) { var a = xs.OrderBy(x => x).ToArray(); return a.Length == 0 ? 0 : a[System.Math.Min(a.Length - 1, (int)System.Math.Ceiling(p * a.Length) - 1)]; }
            int hitches = frames.Count(f => f > TravelHitchMs);
            row["travel_m"] = length.ToString("F0", inv);
            row["travel_frame_p50_ms"] = Pct(frames, 0.5).ToString("F2", inv);
            row["travel_frame_p99_ms"] = Pct(frames, 0.99).ToString("F2", inv);
            row["travel_frame_max_ms"] = frames.Max().ToString("F2", inv);
            row["travel_load_p99_ms"] = Pct(loads, 0.99).ToString("F3", inv);
            row["travel_load_max_ms"] = loads.Max().ToString("F3", inv);
            row["travel_unload_p99_ms"] = Pct(unloads, 0.99).ToString("F3", inv);
            row["travel_unload_max_ms"] = unloads.Max().ToString("F3", inv);
            row["travel_released_max"] = releasedMax.ToString();
            row["travel_chunks_unloaded"] = (ObjectViewSystem.ChunksUnloaded - chunks0).ToString();
            row["travel_hitches"] = hitches.ToString();
            row["travel_native_rise_mb"] = (nativeEnd - nativeLeg).ToString("F0", inv);
            row["travel_cache_mb"] = cacheMax.ToString("F1", inv);
            row["travel_cache_rise_mb"] = (cacheEnd - cacheLeg).ToString("F1", inv);
            row["object_recollects"] = (ObjectViewSystem.Recollects - recollects0).ToString();
            row["native_mb"] = nativeEnd.ToString("F0", inv);
            lines.Add($"density travel {length:F0} m at {TravelMps:F0} m/s, {frames.Count} frames: frame p50 {row["travel_frame_p50_ms"]} p99 {row["travel_frame_p99_ms"]} max {row["travel_frame_max_ms"]} ms, {hitches} over {TravelHitchMs:F0} ms, worst at {worstAt:F0} m (load {worstLoad:F3} ms, release {worstUnload:F3} ms), release p99 {row["travel_unload_p99_ms"]} max {row["travel_unload_max_ms"]} ms with at most {releasedMax} entities in one frame, {row["travel_chunks_unloaded"]} chunks unloaded, gen2 collections {System.GC.CollectionCount(2) - gc0}, load p99 {row["travel_load_p99_ms"]} max {row["travel_load_max_ms"]} ms, recollects {row["object_recollects"]}, native {native0:F0} -> {nativeLeg:F0} (leg 1) -> {nativeEnd:F0} MB, resident caches {cache0:F1} -> {cacheLeg:F1} -> {cacheEnd:F1} MB (max {cacheMax:F1}); {detail}");
            lines.Add("density travel samples: " + string.Join("; ", samples));
            if (dense.HasValue) for (var w = DensityLeave(cam, server, dense.Value, row, lines); w.MoveNext();) yield return null;
        }
    }
}
