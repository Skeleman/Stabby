using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Stabby.Viewer.Editor;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator CliffGeometryTour(Camera cam, string dir)
        {
            Ground ground = default;
            bool found = false;
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() != 1) continue;
                ground = q.GetSingleton<Ground>();
                found = true;
                break;
            }
            if (!found) { GameStatus.Lines["~cliffgeom"] = GameStatus.Failure = "cliffgeom: no ground"; yield break; }
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            for (var h = ShowHour(11f); h.MoveNext();) yield return null;
            var poses = new List<(string name, Vector3 eye, Vector3 at)>();
            var hours = new List<float>();
            var phases = new List<float>();
            var given = System.Environment.GetEnvironmentVariable("STABBY_CLIFF_POSES");
            if (!string.IsNullOrEmpty(given))
                foreach (var spec in given.Split(';'))
                {
                    var parts = spec.Split(':');
                    var v = parts[1].Split(',');
                    float F(int i) => float.Parse(v[i], CultureInfo.InvariantCulture);
                    poses.Add((parts[0], new Vector3(F(0), F(1), F(2)), new Vector3(F(3), F(4), F(5))));
                    hours.Add(v.Length > 6 ? F(6) : 11f);
                    phases.Add(v.Length > 7 ? F(7) : Stabby.World.SkyDef.FullMoon);
                }
            else
            {
                var segs = CliffSegments(ground);
                GameStatus.Lines["~cliffgeom count"] = $"cliffgeom: {segs.Count} cliff add segments, GV {WorldConfig.GeneratorVersion}";
                if (segs.Count == 0) { GameStatus.Lines["~cliffgeom"] = GameStatus.Failure = "cliffgeom: no cliff edits and no STABBY_CLIFF_POSES"; yield break; }
                var groups = CliffGroups(segs);
                if (System.Environment.GetEnvironmentVariable("STABBY_CLIFF_FACES") == "1") groups = FaceGroups(ground, groups);
                for (int g = 0; g < Mathf.Min(2, groups.Count); g++) AddCliffPoses(ground, groups[g], ((char)('a' + g)).ToString(), poses);
            }
            var sb = new System.Text.StringBuilder();
            foreach (var p in poses)
                sb.Append(sb.Length == 0 ? "" : ";").Append(p.name).Append(':').Append(string.Join(",", new[] { p.eye.x, p.eye.y, p.eye.z, p.at.x, p.at.y, p.at.z }.Select(f => f.ToString("F1", CultureInfo.InvariantCulture))));
            GameStatus.Lines["~cliffgeom poses"] = "STABBY_CLIFF_POSES=" + sb;
            var waits = new List<string>();
            var buried = new List<string>();
            var flips = new List<string>();
            for (int k = 0; k < poses.Count; k++)
            {
                var p = poses[k];
                string blocked = ViewPose.Blocked(ground, p.eye);
                if (blocked != null)
                {
                    buried.Add($"{p.name} {blocked}");
                    continue;
                }
                if (k < hours.Count) for (var h = ShowHour(hours[k], phases[k]); h.MoveNext();) yield return null;
                cam.transform.SetPositionAndRotation(p.eye, Quaternion.LookRotation(p.at - p.eye));
                double waited = LoadWaitTotal();
                for (var w = Settle(240); w.MoveNext();) yield return null;
                waits.Add($"{p.name} {LoadWaitTotal() - waited:F2}");
                GameStatus.Lines["~cliffgeom waits"] = "cliffgeom stream wait past 240 frames (s): " + string.Join(", ", waits);
                flips.Add($"{p.name} {GroundOnce.Flips}");
                GameStatus.Lines["~cliffgeom flips"] = "cliffgeom ground flips so far: " + string.Join(", ", flips);
                Shot(cam, null, "warmup");
                Shot(cam, dir, "cliffgeom-" + p.name);
                foreach (var d in (System.Environment.GetEnvironmentVariable("STABBY_CLIFF_DEBUG") ?? "").Split(new[] { ',' }, System.StringSplitOptions.RemoveEmptyEntries))
                {
                    TerrainColour.SetMode(int.Parse(d, CultureInfo.InvariantCulture));
                    Shot(cam, null, "warmup");
                    Shot(cam, dir, "cliffgeom-" + p.name + "-d" + d);
                }
                TerrainColour.SetMode(0);
            }
            if (buried.Count > 0) GameStatus.Lines["~cliffgeom buried"] = GameStatus.Failure = "cliffgeom: " + string.Join(", ", buried);
        }

        static List<FeatureEdit> CliffSegments(Ground ground)
        {
            ref var g = ref ground.Blob.Value;
            var segs = new List<FeatureEdit>();
            for (int k = 0; k < g.Edits.Length; k++)
                if (g.Edits[k].Shape == FeatureEdit.Cliff && g.Edits[k].Kind == FeatureEdit.Add) segs.Add(g.Edits[k]);
            return segs;
        }

        static List<List<FeatureEdit>> CliffGroups(List<FeatureEdit> segs)
        {
            var group = new int[segs.Count];
            for (int i = 0; i < segs.Count; i++) group[i] = i;
            int Root(int i) { while (group[i] != i) i = group[i] = group[group[i]]; return i; }
            for (int i = 0; i < segs.Count; i++)
                for (int j = i + 1; j < segs.Count; j++)
                {
                    var a = segs[i];
                    var b = segs[j];
                    if (new Vector2(a.Bx - b.Ax, a.Bz - b.Az).magnitude < 1f || new Vector2(a.Ax - b.Bx, a.Az - b.Bz).magnitude < 1f) group[Root(i)] = Root(j);
                }
            return Enumerable.Range(0, segs.Count).GroupBy(Root).Select(g => g.Select(i => segs[i]).ToList()).OrderByDescending(g => g.Count).ToList();
        }

        static List<List<FeatureEdit>> FaceGroups(Ground ground, List<List<FeatureEdit>> groups)
        {
            var sun = RenderSettings.sun != null ? RenderSettings.sun : System.Array.Find(Object.FindObjectsByType<Light>(), l => l.type == LightType.Directional);
            var lit = sun != null ? -sun.transform.forward : Vector3.back;
            var scored = new List<(float score, List<FeatureEdit> g)>();
            foreach (var g in groups)
            {
                bool closed = g.Exists(a => g.Exists(b => new Vector2(a.Bx - b.Ax, a.Bz - b.Az).magnitude < 1f)) && g.TrueForAll(a => g.Exists(b => new Vector2(a.Bx - b.Ax, a.Bz - b.Az).magnitude < 1f));
                if (closed || g.Exists(e => Mathf.Min(e.P, e.T) < WaterQuery.SeaLevel + 2f)) continue;
                float rise = 0f, facing = 0f, len = 0f;
                foreach (var e in g)
                {
                    float l = new Vector2(e.Bx - e.Ax, e.Bz - e.Az).magnitude;
                    rise += l * (0.5f * (e.Ay + e.By) - 0.5f * (e.P + e.T));
                    facing += l * Vector3.Dot(Outward(ground, e), new Vector3(lit.x, 0f, lit.z).normalized);
                    len += l;
                }
                if (facing / len < 0.3f) continue;
                scored.Add((rise, g));
            }
            return scored.OrderByDescending(p => p.score).Select(p => p.g).ToList();
        }

        static void AddCliffPoses(Ground ground, List<FeatureEdit> ring, string tag, List<(string, Vector3, Vector3)> poses)
        {
            Vector2 mid = Vector2.zero;
            float top = float.MinValue, low = float.MaxValue, best = float.MaxValue;
            FeatureEdit pick = ring[0];
            foreach (var e in ring)
            {
                var m = new Vector2(0.5f * (e.Ax + e.Bx), 0.5f * (e.Az + e.Bz));
                mid += m;
                top = Mathf.Max(top, Mathf.Max(e.Ay, e.By));
                low = Mathf.Min(low, Mathf.Min(e.P, e.T));
                float d = -(0.5f * (e.Ay + e.By) - 0.5f * (e.P + e.T)) * e.W;
                if (d < best) { best = d; pick = e; }
            }
            mid /= ring.Count;
            var a = new Vector2(pick.Ax, pick.Az);
            var b = new Vector2(pick.Bx, pick.Bz);
            var c = 0.5f * (a + b);
            var u = (b - a).normalized;
            var n = new Vector2(u.y, -u.x);
            if (System.Environment.GetEnvironmentVariable("STABBY_CLIFF_FACES") == "1") { var o = Outward(ground, pick); n = new Vector2(o.x, o.z); mid = c; }
            else if (Vector2.Dot(n, c - mid) < 0f) n = -n;
            float rim = 0.5f * (pick.Ay + pick.By), foot = 0.5f * (pick.P + pick.T);
            var footXZ = c + n * (FeatureEdit.CliffRimShare * pick.W);
            GameStatus.Lines["~cliffgeom " + tag] = $"cliffgeom {tag}: {ring.Count} segments, centre {mid.x:F0},{mid.y:F0} top {top:F0} low {low:F0}; picked segment {a.x:F0},{a.y:F0}-{b.x:F0},{b.y:F0} rim {rim:F0} foot {foot:F0} W {pick.W:F1} normal {n.x:F2},{n.y:F2}";
            Vector3 At(Vector2 xz, float y) => new Vector3(xz.x, y, xz.y);
            Vector3 Eye(Vector2 xz, float up) => new Vector3(xz.x, Mathf.Max(ground.HeightAt(xz.x, xz.y), foot) + up, xz.y);
            var look = At(footXZ, foot + 0.4f * (rim - foot));
            poses.Add(("near-" + tag, Eye(footXZ + n * 50f + u * 22f, 1.7f), look));
            poses.Add(("mid-" + tag, Eye(footXZ + n * 110f - u * 40f, 6f), At(footXZ, foot + 0.45f * (rim - foot))));
            var far = mid + n * 480f;
            poses.Add(("far-" + tag, Eye(far, 40f), At(mid, 0.5f * (top + low))));
        }
    }
}
