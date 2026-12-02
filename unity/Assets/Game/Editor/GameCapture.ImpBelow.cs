using System.Collections.Generic;
using System.Globalization;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static readonly string[] ImpBelowShots = { "impbelow-cliff-mid", "impbelow-cliff-far", "impbelow-slope-down", "impbelow-slope-up" };

        struct ImpTree
        {
            public Vector3 Base, Centre;
            public float Top, Size, Rad;
            public ulong Id;
            public int Def;
        }

        struct ImpPose
        {
            public int Tree;
            public Vector3 Eye;
            public float Px, El, Score;
        }

        static System.Collections.IEnumerator ImpBelowTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ObjectField field = null;
            Ground ground = default;
            foreach (var w in Unity.Entities.World.All)
            {
                var f = w.Name == GameSettings.ViewClient ? w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field : null;
                var q = f == null ? default : w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (f == null || q.CalculateEntityCount() != 1) continue;
                field = f;
                ground = q.GetSingleton<Ground>();
                break;
            }
            if (field == null) { GameStatus.Lines["~impbelow"] = GameStatus.Failure = "impbelow: no object field"; yield break; }
            var lib = field.Library.Objects;
            int across = field.ChunksAcross;
            var shapes = new Dictionary<(int, int), (float top, float lod, float cy, float rad)>();
            (float top, float lod, float cy, float rad) Shape(ObjectInstance o)
            {
                if (!shapes.TryGetValue((o.Def, o.Variant), out var s))
                {
                    var d = lib[o.Def];
                    for (int p = 0; p < d.Parts.Count; p++)
                    {
                        var part = d.Parts[p];
                        var m = ObjectMeshes.Build(part, ObjectMeshes.Key(d.Id, p, o.Variant), 2);
                        for (int k = 1; k < m.Positions.Length; k += 3) s.top = Mathf.Max(s.top, part.OffsetY + part.ScaleY * m.Positions[k]);
                        if (!ObjectPart.IsFoliage(part.Shape)) continue;
                        float c = Mathf.Max(part.ScaleX, Mathf.Max(part.ScaleY, part.ScaleZ));
                        if (c <= s.lod) continue;
                        s.lod = c; s.cy = part.OffsetY; s.rad = 0.5f * Mathf.Max(part.ScaleX, part.ScaleZ);
                    }
                    shapes[(o.Def, o.Variant)] = s;
                }
                return (s.top * o.Size, s.lod * o.Size, s.cy * o.Size, s.rad * o.Size);
            }
            bool IsTree(int def) => lib[def].Parts.Exists(p => p.Shape == ObjectPart.Broadleaf || p.Shape == ObjectPart.Conifer);
            cam.fieldOfView = 60f;
            for (var w = ShowHour(TreesHour, TreesMoon); w.MoveNext();) yield return null;
            float ppm = Detail.PixelsPerMetreAt(cam.fieldOfView);
            float gq = Mathf.Max(GameSettings.GraphicsQuality, 0.1f);
            const float Cell = 32f;
            var trees = new List<ImpTree>();
            var grid = new Dictionary<(int, int), List<int>>();
            for (int cz = 0; cz < across; cz++)
                for (int cx = 0; cx < across; cx++)
                    foreach (var o in field.Chunk(cx, cz))
                    {
                        if (!IsTree(o.Def)) continue;
                        var s = Shape(o);
                        if (s.lod <= 0) continue;
                        var key = (Mathf.FloorToInt(o.X / Cell), Mathf.FloorToInt(o.Z / Cell));
                        if (!grid.TryGetValue(key, out var list)) grid[key] = list = new List<int>();
                        list.Add(trees.Count);
                        trees.Add(new ImpTree { Base = new Vector3(o.X, o.Y, o.Z), Centre = new Vector3(o.X, o.Y + s.cy, o.Z), Top = s.top, Size = s.lod, Rad = s.rad, Id = o.Id, Def = o.Def });
                    }
            float s0 = ground.WalkStep;
            bool Clear(Vector3 a, Vector3 b, float stop)
            {
                float len = Vector3.Distance(a, b);
                int n = Mathf.Max(2, Mathf.CeilToInt(len / 4f));
                for (int k = 1; k < n; k++)
                {
                    var q = Vector3.Lerp(a, b, (float)k / n);
                    if (Vector3.Distance(q, b) < stop) break;
                    if (q.y < ground.HeightAt(q.x, q.z) + 0.5f) return false;
                }
                return true;
            }
            bool Open(Vector3 a, Vector3 b, float stop)
            {
                float len = Vector3.Distance(a, b) - stop;
                var u = (b - a).normalized;
                for (float t = 0.5f; t < len; t += 1f)
                {
                    var p = a + u * t;
                    if (Walk.Solid(ground, ground.EditsNear(p.x, p.z, 1f), s0, p.x, p.y, p.z) >= 0) return false;
                }
                return true;
            }
            bool Unblocked(Vector3 a, Vector3 b, int self)
            {
                var seenCells = new HashSet<(int, int)>();
                float len = Vector3.Distance(a, b);
                for (float t = 0; t <= len; t += 8f)
                {
                    var p = Vector3.Lerp(a, b, t / len);
                    int gx = Mathf.FloorToInt(p.x / Cell), gz = Mathf.FloorToInt(p.z / Cell);
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            if (!seenCells.Add((gx + dx, gz + dz)) || !grid.TryGetValue((gx + dx, gz + dz), out var list)) continue;
                            foreach (int k in list)
                            {
                                if (k == self) continue;
                                var tr = trees[k];
                                var ab = new Vector2(b.x - a.x, b.z - a.z);
                                float h = Mathf.Clamp01(Vector2.Dot(new Vector2(tr.Base.x - a.x, tr.Base.z - a.z), ab) / Mathf.Max(ab.sqrMagnitude, 1e-4f));
                                var q = Vector3.Lerp(a, b, h);
                                if (new Vector2(q.x - tr.Base.x, q.z - tr.Base.z).magnitude > tr.Rad + 0.5f) continue;
                                if (q.y < tr.Base.y + tr.Top + 0.5f && q.y > tr.Base.y - 1f) return false;
                            }
                        }
                }
                return true;
            }
            bool Sky(Vector3 eye, Vector3 c)
            {
                var u = (c - eye).normalized;
                for (float t = 10f; t < 3000f; t += 15f)
                {
                    var p = c + u * t;
                    if (ground.HeightAt(p.x, p.z) > p.y) return false;
                }
                return true;
            }
            var cliffMid = new List<ImpPose>();
            var cliffFar = new List<ImpPose>();
            var slopeDown = new List<ImpPose>();
            var slopeUp = new List<ImpPose>();
            var grades = new Dictionary<int, float>();
            for (int i = 0; i < trees.Count; i += 2)
            {
                var tr = trees[i];
                if (tr.Base.y < 20f) continue;
                float gx = (ground.HeightAt(tr.Base.x + 8, tr.Base.z) - ground.HeightAt(tr.Base.x - 8, tr.Base.z)) / 16f, gz = (ground.HeightAt(tr.Base.x, tr.Base.z + 8) - ground.HeightAt(tr.Base.x, tr.Base.z - 8)) / 16f;
                float grade = Mathf.Sqrt(gx * gx + gz * gz);
                var down = grade > 1e-4f ? -new Vector2(gx, gz) / grade : Vector2.zero;
                bool slope = grade >= 0.58f && grade <= 1f;
                if (slope) grades[i] = grade;
                float dist = ppm * tr.Size * gq / 36f;
                for (int a = 0; a < 16; a++)
                {
                    var dv = (Vector2)(Quaternion.Euler(0, 0, a * 22.5f) * Vector2.right);
                    for (float fr = 0.6f; fr < 1.01f; fr += 0.1f)
                    {
                        float r = dist * fr;
                        float ex = tr.Centre.x + dv.x * r, ez = tr.Centre.z + dv.y * r, gy = ground.HeightAt(ex, ez);
                        if (gy < 3f) continue;
                        foreach (float lift in new[] { 1.7f, 8f })
                        {
                            var eye = new Vector3(ex, gy + lift, ez);
                            var v = tr.Centre - eye;
                            float d3 = v.magnitude, px = ppm * tr.Size / d3, el = Mathf.Asin(Mathf.Clamp(v.y / d3, -1, 1)) * Mathf.Rad2Deg;
                            if (px < 29.5f / gq || px > 42.5f / gq) continue;
                            float lp = lift > 2f ? 1.5f : 0f;
                            if (el >= 15f && el <= 45f)
                            {
                                var pose = new ImpPose { Tree = i, Eye = eye, Px = px, El = el, Score = -Mathf.Abs(el - 30f) - lp };
                                if (px >= 36f / gq) cliffMid.Add(pose); else cliffFar.Add(pose);
                            }
                            if (!slope) continue;
                            float along = Vector2.Dot(dv, down), sc = -20f * Mathf.Abs(grade - 0.78f) + 5f * Mathf.Abs(along);
                            if (along > 0.7f && el >= 8f && el <= 40f) slopeDown.Add(new ImpPose { Tree = i, Eye = eye, Px = px, El = el, Score = sc - 0.1f * Mathf.Abs(el - 20f) - lp });
                            if (along < -0.7f && el <= -5f && el >= -40f) slopeUp.Add(new ImpPose { Tree = i, Eye = eye, Px = px, El = el, Score = sc - 0.1f * Mathf.Abs(el + 20f) - lp });
                        }
                    }
                }
            }
            int tried = 0;
            var fails = new int[4];
            bool Verify(ImpPose p, bool sky, out string why)
            {
                tried++;
                var tr = trees[p.Tree];
                var top = tr.Base + Vector3.up * (tr.Top - 0.3f);
                var foot = tr.Base + Vector3.up * 0.5f;
                why = "";
                if (sky && !Sky(p.Eye, tr.Centre)) { fails[0]++; return false; }
                if (!Open(p.Eye, tr.Centre, tr.Rad + 1f)) { fails[1]++; return false; }
                if (!Open(p.Eye, top, 0.5f)) { fails[2]++; return false; }
                if (!Unblocked(p.Eye, tr.Centre, p.Tree) || !Unblocked(p.Eye, top, p.Tree)) { fails[3]++; return false; }
                why = (Open(p.Eye, foot, 0.5f) && Unblocked(p.Eye, foot, p.Tree) ? "base visible" : "base hidden") + (Sky(p.Eye, tr.Centre) ? ", sky behind" : ", terrain behind");
                return true;
            }
            bool Pick(List<ImpPose> list, bool sky, int prefer, out ImpPose best, out string why)
            {
                list.Sort((x, y) => ((y.Tree == prefer ? 1000f : 0f) + y.Score).CompareTo((x.Tree == prefer ? 1000f : 0f) + x.Score));
                int budget = 4000, hfBudget = 400000;
                var per = new Dictionary<int, int>();
                foreach (var p in list)
                {
                    per.TryGetValue(p.Tree, out int c);
                    if (c >= 2 || hfBudget-- <= 0) continue;
                    per[p.Tree] = c + 1;
                    var tp = trees[p.Tree];
                    if (!Clear(p.Eye, tp.Centre, tp.Rad + 1f) || !Clear(p.Eye, tp.Base + Vector3.up * tp.Top, 1f)) { per[p.Tree] = c; continue; }
                    if (budget-- <= 0) break;
                    if (Verify(p, sky, out why)) { best = p; return true; }
                }
                best = default; why = "";
                return false;
            }
            var poses = new Dictionary<string, (Vector3, Vector3)>();
            var notes = new List<string>();
            void Note(string name, ImpPose p, string why)
            {
                var tr = trees[p.Tree];
                poses[name] = (p.Eye, tr.Centre);
                var v = tr.Centre - p.Eye;
                float lift = p.Eye.y - ground.HeightAt(p.Eye.x, p.Eye.z);
                string g = grades.TryGetValue(p.Tree, out float gr) ? string.Format(CultureInfo.InvariantCulture, " on a {0:F0} deg slope", Mathf.Atan(gr) * Mathf.Rad2Deg) : "";
                notes.Add(string.Format(CultureInfo.InvariantCulture, "{0}: {1} {2:F0},{3:F0} top {4:F1} m{5}, eye {6:F0} m {7}, {8:F0} m away, view {9:F1} deg {10} its horizon, crossfade size {11:F1} px, eye {13:F1} m above ground, {12}", name, lib[tr.Def].Id, tr.Base.x, tr.Base.z, tr.Top, g, Mathf.Abs(v.y), v.y > 0 ? "below" : "above", v.magnitude, Mathf.Abs(p.El), p.El > 0 ? "below" : "above", p.Px, why, lift));
            }
            int prefer = -1;
            if (Pick(cliffMid, true, -1, out var cm, out var w1) || Pick(cliffMid, false, -1, out cm, out w1)) { Note("impbelow-cliff-mid", cm, w1); prefer = cm.Tree; } else notes.Add($"impbelow-cliff-mid: none of {cliffMid.Count} poses verified");
            if (Pick(cliffFar, true, prefer, out var cf, out var w2) || Pick(cliffFar, false, prefer, out cf, out w2)) Note("impbelow-cliff-far", cf, w2); else notes.Add($"impbelow-cliff-far: none of {cliffFar.Count} poses verified");
            prefer = -1;
            if (Pick(slopeDown, false, -1, out var sd, out var w3)) { Note("impbelow-slope-down", sd, w3); prefer = sd.Tree; } else notes.Add($"impbelow-slope-down: none of {slopeDown.Count} poses verified");
            if (Pick(slopeUp, false, prefer, out var su, out var w4)) Note("impbelow-slope-up", su, w4); else notes.Add($"impbelow-slope-up: none of {slopeUp.Count} poses verified");
            foreach (var spec in (System.Environment.GetEnvironmentVariable("STABBY_IMPBELOW_AT") ?? "").Split(';'))
            {
                var kv = spec.Split(':');
                if (kv.Length != 2) continue;
                var v = System.Array.ConvertAll(kv[1].Split(','), s => float.Parse(s, CultureInfo.InvariantCulture));
                poses[kv[0]] = (new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5]));
            }
            var at = new List<string>();
            foreach (var name in ImpBelowShots)
            {
                if (!poses.TryGetValue(name, out var pose)) continue;
                var (eye, aim) = pose;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim - eye));
                for (var w = Settle(240); w.MoveNext();) yield return null;
                foreach (var (tag, scale) in new[] { ("", 1f), ("-mesh", 0.001f), ("-impostor", 1000f) })
                {
                    DetailView.ImpostorScale = scale;
                    for (var w = Settle(30); w.MoveNext();) yield return null;
                    Shot(cam, null, "warmup");
                    Shot(cam, dir, name + tag);
                }
                DetailView.ImpostorScale = 1f;
                at.Add(string.Format(CultureInfo.InvariantCulture, "{0}:{1:F1},{2:F1},{3:F1},{4:F1},{5:F1},{6:F1}", name, eye.x, eye.y, eye.z, aim.x, aim.y, aim.z));
            }
            GameStatus.Lines["~impbelow"] = $"impbelow: GV {WorldConfig.GeneratorVersion}, {trees.Count} trees, {tried} poses verified by solid march (failed: sky {fails[0]}, solid to centre {fails[1]}, solid to top {fails[2]}, trees {fails[3]}); " + string.Join("; ", notes);
            GameStatus.Lines["~impbelow at"] = "STABBY_IMPBELOW_AT=" + string.Join(";", at);
        }
    }
}
