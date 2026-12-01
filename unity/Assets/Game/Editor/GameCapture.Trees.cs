using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float TreesHour = 15f, TreesMoon = 0.5f;
        static readonly string[] TreesShots = { "trees-beech-up", "trees-beech-floor", "trees-fir-up", "trees-boreal-fir", "trees-far", "trees-flyout-near", "trees-flyout-far", "trees-summit" };

        static System.Collections.IEnumerator TreesTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ObjectField field = null;
            Ground ground = default;
            GeneratedWorld map = null;
            foreach (var w in Unity.Entities.World.All)
            {
                var f = w.Name == GameSettings.ViewClient ? w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field : null;
                var q = f == null ? default : w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (f == null || q.CalculateEntityCount() != 1) continue;
                field = f;
                ground = q.GetSingleton<Ground>();
                map = w.GetExistingSystemManaged<ClientMapSystem>().Map;
                break;
            }
            if (field == null || map == null) { GameStatus.Lines["~trees"] = GameStatus.Failure = "trees: no object field"; yield break; }
            var given = new Dictionary<string, (Vector3, Vector3)>();
            foreach (var spec in (System.Environment.GetEnvironmentVariable("STABBY_TREES_AT") ?? "").Split(';'))
            {
                var kv = spec.Split(':');
                if (kv.Length != 2) continue;
                var v = kv[1].Split(',').Select(s => float.Parse(s, CultureInfo.InvariantCulture)).ToArray();
                given[kv[0]] = (new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5]));
            }
            var lib = field.Library.Objects;
            int beech = lib.FindIndex(o => o.Id == "beech"), fir = lib.FindIndex(o => o.Id == "fir");
            int n = map.Config.Size, across = field.ChunksAcross;
            float cm = map.Config.CellMeters, span = field.ChunkMeters;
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
            List<ObjectInstance> Near(Vector2 c, float r)
            {
                var list = new List<ObjectInstance>();
                int r0 = Mathf.CeilToInt(r / span), cx = (int)(c.x / span), cz = (int)(c.y / span);
                for (int z = Mathf.Max(0, cz - r0); z <= Mathf.Min(across - 1, cz + r0); z++)
                    for (int x = Mathf.Max(0, cx - r0); x <= Mathf.Min(across - 1, cx + r0); x++)
                        foreach (var o in field.Chunk(x, z))
                            if (new Vector2(o.X - c.x, o.Z - c.y).sqrMagnitude < r * r && lib[o.Def].Parts.Exists(p => p.Shape == ObjectPart.Broadleaf || p.Shape == ObjectPart.Conifer)) list.Add(o);
                return list;
            }
            bool Stand(int def, string biome, out ObjectInstance pick, out int count)
            {
                pick = default;
                count = 0;
                int b = System.Array.IndexOf(map.BiomeIds, biome);
                if (def < 0 || b < 0) return false;
                float best = float.MinValue;
                int hx = (int)(home.x / span), hz = (int)(home.z / span);
                int found = int.MaxValue;
                for (int ring = 0; ring < across && ring <= Mathf.Min(found, across) + 16; ring += 4)
                {
                    if (best > float.MinValue && found == int.MaxValue) found = ring - 4;
                    for (int z = Mathf.Max(0, hz - ring - 3); z <= Mathf.Min(across - 1, hz + ring + 3); z++)
                        for (int x = Mathf.Max(0, hx - ring - 3); x <= Mathf.Min(across - 1, hx + ring + 3); x++)
                        {
                            if (Mathf.Max(Mathf.Abs(x - hx), Mathf.Abs(z - hz)) < ring) continue;
                            var here = field.Chunk(x, z);
                            foreach (var o in here)
                            {
                                if (o.Def != def) continue;
                                int gx = Mathf.Clamp((int)(o.X / cm), 0, n - 1), gz = Mathf.Clamp((int)(o.Z / cm), 0, n - 1);
                                if (map.Biome[gz * n + gx] != b) continue;
                                if (ground.HeightAt(o.X, o.Z) < 12f) continue;
                                int c = 0;
                                foreach (var p in here) if (p.Def == def && new Vector2(p.X - o.X, p.Z - o.Z).sqrMagnitude < 1600f) c++;
                                float hxs = ground.HeightAt(o.X + 8, o.Z) - ground.HeightAt(o.X - 8, o.Z), hzs = ground.HeightAt(o.X, o.Z + 8) - ground.HeightAt(o.X, o.Z - 8);
                                float s = 2f * c - 1.5f * Mathf.Sqrt(hxs * hxs + hzs * hzs) - 0.0005f * new Vector2(o.X - home.x, o.Z - home.z).magnitude;
                                if (s > best) { best = s; pick = o; count = c; }
                            }
                        }
                }
                return best > float.MinValue;
            }
            cam.fieldOfView = 60f;
            for (var w = ShowHour(TreesHour, TreesMoon); w.MoveNext();) yield return null;
            var sky = DayNightSystem.Shown;
            var sun = new Vector3(sky.SunX, 0, sky.SunZ).normalized;
            (Vector3, Vector3) Frame(ObjectInstance s, float dist, float eyeUp, float aimFrac, out string why)
            {
                var centre = new Vector3(s.X, ground.HeightAt(s.X, s.Z), s.Z);
                float h = Top(s), best = float.MaxValue;
                var near = Near(new Vector2(s.X, s.Z), dist + 10f);
                var eye = centre;
                float yawBest = 0;
                for (int a = 0; a < 16; a++)
                {
                    float yaw = a * 22.5f;
                    var e = centre + Quaternion.Euler(0, yaw, 0) * sun * dist;
                    e.y = ground.HeightAt(e.x, e.z) + eyeUp;
                    float score = (Clear(ground, e, centre + Vector3.up * (aimFrac * h)) ? 0 : 1000f) + 0.01f * Mathf.Min(yaw, 360 - yaw);
                    var seg = new Vector2(centre.x - e.x, centre.z - e.z);
                    foreach (var o in near)
                    {
                        if (o.X == s.X && o.Z == s.Z) continue;
                        var q = new Vector2(o.X - e.x, o.Z - e.z);
                        float t = Mathf.Clamp01(Vector2.Dot(q, seg) / seg.sqrMagnitude);
                        if (t > 0.9f) continue;
                        if ((q - seg * t).magnitude < 0.08f * o.Size + 1.2f) score += 2f - t;
                    }
                    if (score < best) { best = score; yawBest = yaw; eye = e; }
                }
                why = $"{lib[s.Def].Id} {s.X:F0},{s.Z:F0} height {h:F1} m, eye yaw {yawBest:F0} from sun at {dist:F0} m, blockers {best:F1}";
                return (eye, centre + Vector3.up * (aimFrac * h));
            }
            var poses = new Dictionary<string, (Vector3, Vector3)>();
            var notes = new List<string>();
            bool haveBeech = Stand(beech, "temperate-forest", out var bs, out int bc);
            if (haveBeech)
            {
                float h = Top(bs);
                poses["trees-beech-up"] = Frame(bs, 1.05f * h, 1.7f, 0.5f, out var why);
                notes.Add($"beech stand {bc} within 40 m: {why}");
                var (fe, _) = Frame(bs, 9f, 1.7f, 0.2f, out var why2);
                var fl = new Vector3(bs.X, ground.HeightAt(bs.X, bs.Z), bs.Z);
                var away = (fl - fe);
                away.y = 0;
                var look = fe + away.normalized * 30f;
                look.y = ground.HeightAt(look.x, look.z) + 1f;
                poses["trees-beech-floor"] = (fe, look);
                notes.Add($"beech floor: {why2}");
            }
            bool haveFir = Stand(fir, "temperate-rain", out var fs, out int fc);
            if (haveFir)
            {
                poses["trees-fir-up"] = Frame(fs, 0.85f * Top(fs), 1.7f, 0.5f, out var why);
                notes.Add($"fir stand {fc} within 40 m (temperate-rain): {why}");
            }
            if (Stand(fir, "boreal", out var bf, out int bfc))
            {
                poses["trees-boreal-fir"] = Frame(bf, 1.8f * Top(bf), 4f, 0.4f, out var why);
                notes.Add($"boreal fir stand {bfc} within 40 m: {why}");
            }
            if (haveFir)
            {
                var c = new Vector3(fs.X, ground.HeightAt(fs.X, fs.Z), fs.Z);
                var (e, _) = Frame(fs, 420f, 140f, 0f, out _);
                e.y = Mathf.Max(ground.HeightAt(e.x, e.z), c.y) + 140f;
                poses["trees-far"] = (e, c + Vector3.up * 10f);
                foreach (var (name, dist, up) in new[] { ("trees-flyout-near", 260f, 50f), ("trees-flyout-far", 520f, 100f), ("trees-summit", 300f, 360f) })
                {
                    var (fe, _) = Frame(fs, dist, up, 0f, out _);
                    fe.y = Mathf.Max(ground.HeightAt(fe.x, fe.z) + 2f, c.y + up);
                    poses[name] = (fe, c + Vector3.up * 10f);
                }
            }
            foreach (var kv in given) poses[kv.Key] = kv.Value;
            var at = new List<string>();
            foreach (var name in TreesShots)
            {
                if (!poses.TryGetValue(name, out var pose)) { notes.Add(name + ": no stand found"); continue; }
                var (eye, aim) = pose;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(aim - eye));
                for (var w = Settle(240); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, name);
                at.Add(string.Format(CultureInfo.InvariantCulture, "{0}:{1:F1},{2:F1},{3:F1},{4:F1},{5:F1},{6:F1}", name, eye.x, eye.y, eye.z, aim.x, aim.y, aim.z));
                if (name == "trees-beech-floor") GameStatus.Lines["~bench trees near"] = Bench(cam, "trees near forest floor");
                if (name == "trees-far") GameStatus.Lines["~bench trees far"] = Bench(cam, "trees far forest");
            }
            GameStatus.Lines["~trees"] = $"trees: GV {WorldConfig.GeneratorVersion}, pinned hour {sky.Hour:F2}; " + string.Join("; ", notes);
            GameStatus.Lines["~trees at"] = "STABBY_TREES_AT=" + string.Join(";", at);
        }
    }
}
