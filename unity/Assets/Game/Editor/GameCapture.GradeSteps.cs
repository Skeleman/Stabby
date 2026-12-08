using System.Globalization;
using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const string StepPosesVariable = "STABBY_STEP_POSES";
        const float StepTrailBackM = 7f, StepRoadBackM = 12f, StepNearBackM = 2.6f, StepNearUp = 1.5f, StepMinM = 5f, StepSunBackM = 8f, StepSunUp = 1.7f;

        static bool Forest(GeneratedWorld map, float x, float z)
        {
            if (map == null || map.Biome == null) return true;
            float cm = map.Config.CellMeters;
            int n = map.Config.Size, cx = Mathf.Clamp((int)(x / cm), 0, n - 1), cz = Mathf.Clamp((int)(z / cm), 0, n - 1), b = map.Biome[cz * n + cx];
            if (b < 0) return false;
            string id = map.BiomeIds[b];
            return id.Contains("forest") || id.Contains("rain") || id.Contains("taiga");
        }

        static (Vector3 eye, Vector3 look) StepPose(Ground ground, in RoadSegment s, float back, float up, float at, ObjectField.GradeStep? row = null)
        {
            var a = new Vector3(s.X0, ground.HeightAt(s.X0, s.Z0), s.Z0);
            var b = new Vector3(s.X1, ground.HeightAt(s.X1, s.Z1), s.Z1);
            var (low, high) = a.y < b.y ? (a, b) : (b, a);
            var run = new Vector3(high.x - low.x, 0, high.z - low.z).normalized;
            var foot = Vector3.Lerp(low, high, at);
            var look = Vector3.Lerp(foot, high, 0.5f) + Vector3.up * 0.3f;
            if (row is ObjectField.GradeStep r) foot = look = new Vector3(r.X, r.Top + 0.3f, r.Z);
            var eye = foot - run * back;
            eye.y = ground.HeightAt(eye.x, eye.z) + up;
            for (int i = 1; i < 16; i++)
            {
                var p = Vector3.Lerp(eye, look, i / 16f);
                float clear = ground.HeightAt(p.x, p.z) + 0.8f - p.y;
                if (clear > 0) eye.y += clear * 16f / (16 - i);
            }
            return (eye, look);
        }

        static float Grade(Ground ground, in RoadSegment s)
        {
            float len = new Vector2(s.X1 - s.X0, s.Z1 - s.Z0).magnitude;
            return len < StepMinM ? 0 : Mathf.Abs(ground.HeightAt(s.X1, s.Z1) - ground.HeightAt(s.X0, s.Z0)) / len;
        }

        static string StepTally(ObjectField field, int count)
        {
            var rows = Enumerable.Range(0, count).Select(k => field.GradeStepsOf(k)).ToArray();
            var all = rows.SelectMany(r => r).ToArray();
            if (all.Length == 0) return "steps tally: none";
            var gaps = all.Where(r => r.Spacing > 0).Select(r => r.Spacing).OrderBy(v => v).ToArray();
            var rises = all.Select(r => r.Rise).OrderBy(v => v).ToArray();
            int tight = all.Count(r => r.Spacing > 0 && r.Spacing < r.Depth + 0.15f);
            string P(float[] v, float q) => v.Length == 0 ? "-" : v[(int)(q * (v.Length - 1))].ToString("F2", CultureInfo.InvariantCulture);
            return $"steps tally: {all.Length} steps on {rows.Count(r => r.Count > 0)} segments; spacing min {P(gaps, 0)} p10 {P(gaps, 0.1f)} median {P(gaps, 0.5f)} p90 {P(gaps, 0.9f)} max {P(gaps, 1)} m; rise min {P(rises, 0)} median {P(rises, 0.5f)} max {P(rises, 1)} m; back-to-back {tight}";
        }

        static System.Collections.IEnumerator GradeStepsTour(Camera cam, string dir)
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
                map = w.GetExistingSystemManaged<ClientMapSystem>()?.Map;
                break;
            }
            if (field == null) { GameStatus.Lines["~steps"] = GameStatus.Failure = "steps: no object field"; yield break; }
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var job = System.Threading.Tasks.Task.Run(() => field.Roads());
            while (!job.IsCompleted) yield return null;
            GameStatus.Lines["~steps-roads"] = $"steps: roads ready after {clock.Elapsed.TotalSeconds:F0} s";
            if (job.IsFaulted) { GameStatus.Lines["~steps"] = GameStatus.Failure = "steps: " + job.Exception; yield break; }
            var segs = job.Result;
            var tally = System.Threading.Tasks.Task.Run(() => StepTally(field, segs.Length));
            while (!tally.IsCompleted) yield return null;
            GameStatus.Lines["~steps-tally"] = tally.IsFaulted ? "steps tally: " + tally.Exception : tally.Result;
            cam.fieldOfView = 55f;
            for (var w = ShowHour(RoadShotHour, RoadShotMoon); w.MoveNext();) yield return null;
            string[] names = { "steps-trail", "steps-trail-near", "steps-road", "steps-trail-sun" };
            var poses = new (Vector3 eye, Vector3 look)[names.Length];
            var given = System.Environment.GetEnvironmentVariable(StepPosesVariable)?.Split(';');
            if (given != null && given.Length == names.Length)
                for (int k = 0; k < names.Length; k++)
                {
                    var v = given[k].Split(',').Select(t => float.Parse(t, CultureInfo.InvariantCulture)).ToArray();
                    poses[k] = (new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5]));
                }
            else
            {
                bool woods = Enumerable.Range(0, segs.Length).Any(k => Trail(k) && Forest(map, 0.5f * (segs[k].X0 + segs[k].X1), 0.5f * (segs[k].Z0 + segs[k].Z1)));
                bool Trail(int k) => segs[k].Kind == RoadSegment.Dirt && segs[k].Steps == 0 && ObjectField.IsTrail(segs[k]);
                bool TrailPick(int k) => Trail(k) && (!woods || Forest(map, 0.5f * (segs[k].X0 + segs[k].X1), 0.5f * (segs[k].Z0 + segs[k].Z1)));
                (int k, System.Collections.Generic.List<ObjectField.GradeStep> rows) Most(System.Func<int, bool> keep) => Enumerable.Range(0, segs.Length).Where(keep).Select(k => (k, rows: field.GradeStepsOf(k))).Where(p => p.rows.Count > 0).OrderByDescending(p => p.rows.Count).FirstOrDefault();
                var stepped = System.Threading.Tasks.Task.Run(() => (trail: Most(TrailPick), road: Most(k => ObjectField.Steppable(segs[k]) && !ObjectField.IsTrail(segs[k])), open: Most(k => Trail(k) && !Forest(map, 0.5f * (segs[k].X0 + segs[k].X1), 0.5f * (segs[k].Z0 + segs[k].Z1)))));
                while (!stepped.IsCompleted) yield return null;
                var ((trailAt, trailRows), (roadAt, roadRows), (openAt, openRows)) = stepped.IsFaulted ? ((0, null), (0, null), (0, null)) : stepped.Result;
                if (trailRows == null) { GameStatus.Lines["~steps"] = GameStatus.Failure = "steps: no stepped trail"; yield break; }
                var trail = segs[trailAt];
                poses[0] = StepPose(ground, trail, StepTrailBackM, 2.2f, 0, trailRows[trailRows.Count / 2]);
                poses[1] = StepPose(ground, trail, StepNearBackM, StepNearUp, 0.35f, trailRows[trailRows.Count / 2]);
                poses[2] = roadRows == null ? default : StepPose(ground, segs[roadAt], StepRoadBackM, 3f, 0, roadRows[roadRows.Count / 2]);
                var (sunAt, sunRows) = openRows == null ? (trailAt, trailRows) : (openAt, openRows);
                poses[3] = StepPose(ground, segs[sunAt], StepSunBackM, StepSunUp, 0, sunRows[sunRows.Count / 2]);
                string roadPick = roadRows == null ? "no stepped road" : $"road grade {Grade(ground, segs[roadAt]):F2} with {roadRows.Count} rows";
                GameStatus.Lines["~steps-pick"] = $"steps: trail grade {Grade(ground, trail):F2} forest {woods} with {trailRows.Count} rows, {roadPick}, sun trail grade {Grade(ground, segs[sunAt]):F2} open {openRows != null} with {sunRows.Count} rows";
            }
            string F(Vector3 p) => string.Join(",", p.x.ToString("F2", CultureInfo.InvariantCulture), p.y.ToString("F2", CultureInfo.InvariantCulture), p.z.ToString("F2", CultureInfo.InvariantCulture));
            GameStatus.Lines["~steps-poses"] = StepPosesVariable + "=" + string.Join(";", poses.Select(p => F(p.eye) + "," + F(p.look)));
            for (int k = 0; k < names.Length; k++)
            {
                var (eye, look) = poses[k];
                if (eye == look) continue;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                for (var w = Settle(240); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                for (var w = Settle(60); w.MoveNext();) yield return null;
                Shot(cam, dir, names[k]);
            }
            GameStatus.Lines["~steps"] = $"steps: GV {WorldConfig.GeneratorVersion}, {segs.Length} segments";
        }
    }
}
