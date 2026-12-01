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
            var tops = new Dictionary<(int, int), float>();
            float Top(ObjectInstance o)
            {
                if (tops.TryGetValue((o.Def, o.Variant), out float t)) return t * o.Size;
                var d = lib[o.Def];
                t = 0;
                for (int p = 0; p < d.Parts.Count; p++)
                {
                    var m = ObjectMeshes.Build(d.Parts[p], ObjectMeshes.Key(d.Id, p, o.Variant), 2);
                    for (int k = 1; k < m.Positions.Length; k += 3) t = Mathf.Max(t, d.Parts[p].OffsetY + d.Parts[p].ScaleY * m.Positions[k]);
                }
                tops[(o.Def, o.Variant)] = t;
                return t * o.Size;
            }
            bool IsTree(int def) => lib[def].Parts.Exists(p => p.Shape == ObjectPart.Broadleaf || p.Shape == ObjectPart.Conifer);
            cam.fieldOfView = 60f;
            for (var w = ShowHour(TreesHour, TreesMoon); w.MoveNext();) yield return null;
            float ppm = Detail.PixelsPerMetreAt(cam.fieldOfView);
            float Dist(float size, float px) => ppm * size / px;
            var poses = new Dictionary<string, (Vector3, Vector3)>();
            var notes = new List<string>();
            float bestCliff = 0, bestSlope = float.MinValue;
            ObjectInstance cliffTree = default, slopeTree = default;
            Vector2 cliffDir = default, slopeDown = default;
            float cliffDistMid = 0, cliffDistFar = 0, slopeGrade = 0;
            int seen = 0;
            for (int cz = 0; cz < across; cz++)
                for (int cx = 0; cx < across; cx++)
                {
                    var here = field.Chunk(cx, cz);
                    for (int i = 0; i < here.Length; i += 3)
                    {
                        var o = here[i];
                        if (!IsTree(o.Def)) continue;
                        float ht = ground.HeightAt(o.X, o.Z);
                        if (ht < 20f) continue;
                        seen++;
                        float size = Top(o);
                        float dMid = Dist(size, 36f), dFar = Dist(size, 22f);
                        for (int a = 0; a < 16; a++)
                        {
                            var dv = (Vector2)(Quaternion.Euler(0, 0, a * 22.5f) * Vector2.right);
                            float hv = ground.HeightAt(o.X + dv.x * dMid, o.Z + dv.y * dMid), hf = ground.HeightAt(o.X + dv.x * dFar, o.Z + dv.y * dFar);
                            if (hv < 3f || hf < 3f) continue;
                            float s = Mathf.Min((ht - hv) / dMid, (ht - hf) / dFar);
                            if (s <= bestCliff) continue;
                            var top = new Vector3(o.X, ht + 0.7f * size, o.Z);
                            if (!Clear(ground, new Vector3(o.X + dv.x * dMid, hv + 1.7f, o.Z + dv.y * dMid), top)) continue;
                            if (!Clear(ground, new Vector3(o.X + dv.x * dFar, hf + 1.7f, o.Z + dv.y * dFar), top)) continue;
                            bestCliff = s; cliffTree = o; cliffDir = dv; cliffDistMid = dMid; cliffDistFar = dFar;
                        }
                        float gx = (ground.HeightAt(o.X + 8, o.Z) - ground.HeightAt(o.X - 8, o.Z)) / 16f, gz = (ground.HeightAt(o.X, o.Z + 8) - ground.HeightAt(o.X, o.Z - 8)) / 16f;
                        float grade = Mathf.Sqrt(gx * gx + gz * gz);
                        if (grade < 0.58f || grade > 1f) continue;
                        var down = -new Vector2(gx, gz) / grade;
                        int stand = 0;
                        foreach (var p in here) if (IsTree(p.Def) && new Vector2(p.X - o.X, p.Z - o.Z).sqrMagnitude < 900f) stand++;
                        float ss = stand - 20f * Mathf.Abs(grade - 0.78f);
                        if (ss <= bestSlope) continue;
                        var mid = new Vector3(o.X, ht + 0.5f * size, o.Z);
                        Vector3 dn = new Vector3(o.X + down.x * dMid, 0, o.Z + down.y * dMid), up = new Vector3(o.X - down.x * dMid, 0, o.Z - down.y * dMid);
                        dn.y = ground.HeightAt(dn.x, dn.z) + 2f;
                        up.y = ground.HeightAt(up.x, up.z) + 2f;
                        if (dn.y < 3f || !Clear(ground, dn, mid) || !Clear(ground, up, mid)) continue;
                        bestSlope = ss; slopeTree = o; slopeDown = down; slopeGrade = grade;
                    }
                }
            if (bestCliff > 0)
            {
                var o = cliffTree;
                float ht = ground.HeightAt(o.X, o.Z), size = Top(o);
                var aim = new Vector3(o.X, ht + 0.5f * size, o.Z);
                foreach (var (name, dist) in new[] { ("impbelow-cliff-mid", cliffDistMid), ("impbelow-cliff-far", cliffDistFar) })
                {
                    var e = new Vector3(o.X + cliffDir.x * dist, 0, o.Z + cliffDir.y * dist);
                    e.y = ground.HeightAt(e.x, e.z) + 1.7f;
                    poses[name] = (e, aim);
                    var v = aim - e;
                    notes.Add(string.Format(CultureInfo.InvariantCulture, "{0}: {1} {2:F0},{3:F0} top {4:F1} m, eye {5:F0} m below, {6:F0} m away, view {7:F1} deg below its horizon, about {8:F0} px", name, lib[o.Def].Id, o.X, o.Z, size, aim.y - e.y, v.magnitude, Mathf.Asin(Mathf.Clamp(v.y / v.magnitude, -1, 1)) * Mathf.Rad2Deg, ppm * size / v.magnitude));
                }
            }
            else notes.Add("cliff: no tree above a valley with a clear view");
            if (bestSlope > float.MinValue)
            {
                var o = slopeTree;
                float ht = ground.HeightAt(o.X, o.Z), size = Top(o), dist = Dist(size, 36f);
                var aim = new Vector3(o.X, ht + 0.5f * size, o.Z);
                foreach (var (name, sign) in new[] { ("impbelow-slope-down", 1f), ("impbelow-slope-up", -1f) })
                {
                    var e = new Vector3(o.X + sign * slopeDown.x * dist, 0, o.Z + sign * slopeDown.y * dist);
                    e.y = ground.HeightAt(e.x, e.z) + 2f;
                    poses[name] = (e, aim);
                    var v = aim - e;
                    notes.Add(string.Format(CultureInfo.InvariantCulture, "{0}: {1} {2:F0},{3:F0} top {4:F1} m on a {5:F0} deg slope, {6:F0} m away, view {7:F1} deg {8} its horizon, about {9:F0} px", name, lib[o.Def].Id, o.X, o.Z, size, Mathf.Atan(slopeGrade) * Mathf.Rad2Deg, v.magnitude, Mathf.Abs(Mathf.Asin(Mathf.Clamp(v.y / v.magnitude, -1, 1)) * Mathf.Rad2Deg), v.y > 0 ? "below" : "above", ppm * size / v.magnitude));
                }
            }
            else notes.Add("slope: no 30-45 deg stand with clear views");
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
            GameStatus.Lines["~impbelow"] = $"impbelow: GV {WorldConfig.GeneratorVersion}, {seen} trees scanned; " + string.Join("; ", notes);
            GameStatus.Lines["~impbelow at"] = "STABBY_IMPBELOW_AT=" + string.Join(";", at);
        }
    }
}
