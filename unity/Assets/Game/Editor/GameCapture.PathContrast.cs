using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float PathContrastNearM = 150f, PathContrastFarM = 600f, PathContrastWildM = 400f;

        static System.Collections.IEnumerator PathContrastTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ObjectField field = null;
            Ground ground = default;
            GeneratedWorld map = null;
            SurfaceDetail surface = null;
            foreach (var w in Unity.Entities.World.All)
            {
                var f = w.Name == GameSettings.ViewClient ? w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field : null;
                var q = f == null ? default : w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (f == null || q.CalculateEntityCount() != 1) continue;
                var sys = w.GetExistingSystemManaged<ClientMapSystem>();
                if (sys?.Map == null || sys.Materials?.Surface == null) continue;
                field = f;
                ground = q.GetSingleton<Ground>();
                map = sys.Map;
                surface = sys.Materials.Surface;
                break;
            }
            if (field == null) { GameStatus.Lines["~pathcontrast"] = GameStatus.Failure = "pathcontrast: no object field or map"; yield break; }
            var job = System.Threading.Tasks.Task.Run(() => (field.Roads(), field.TownPlans()));
            while (!job.IsCompleted) yield return null;
            if (job.IsFaulted) { GameStatus.Lines["~pathcontrast"] = GameStatus.Failure = "pathcontrast: " + job.Exception; yield break; }
            var (roads, plans) = job.Result;
            float TownGap(RoadSegment s)
            {
                float mx = (s.X0 + s.X1) * 0.5f, mz = (s.Z0 + s.Z1) * 0.5f, best = float.MaxValue;
                foreach (var p in plans) best = Mathf.Min(best, new Vector2(mx - p.X, mz - p.Z).magnitude - p.Radius);
                return best;
            }
            bool OnCoat(RoadSegment s, System.Func<int, bool> ok) => ok(TrailCoat(map, surface, s.X0, s.Z0)) && ok(TrailCoat(map, surface, s.X1, s.Z1)) && ok(TrailCoat(map, surface, (s.X0 + s.X1) * 0.5f, (s.Z0 + s.Z1) * 0.5f));
            string Zone(RoadSegment s) { int z = BiomeBorder.ZoneAt(map, (int)((s.Z0 + s.Z1) * 0.5f / map.Config.CellMeters) * map.Config.Size + (int)((s.X0 + s.X1) * 0.5f / map.Config.CellMeters)); return z < 0 || z >= map.Zones.Length ? "" : map.Zones[z]; }
            bool Lowland(RoadSegment s) { string z = Zone(s); return !z.Contains("tundra") && !z.Contains("alpine") && !z.Contains("snow"); }
            bool Open(RoadSegment s) { string z = Zone(s); return z.Contains("steppe") || z.Contains("shrub") || z.Contains("savanna"); }
            float Len(RoadSegment s) => new Vector2(s.X1 - s.X0, s.Z1 - s.Z0).magnitude;
            var dirt = roads.Where(s => s.Kind == RoadSegment.Dirt && Len(s) >= TrailGroundMinM).ToArray();
            var poses = new (string name, RoadSegment[] pick)[]
            {
                ("pathcontrast-wildtrail", dirt.Where(s => ObjectField.IsTrail(s) && TownGap(s) > PathContrastWildM && Lowland(s) && OnCoat(s, c => c != SurfaceDetail.Sand && c != 3)).ToArray()),
                ("pathcontrast-roadtown", dirt.Where(s => !ObjectField.IsTrail(s) && TownGap(s) > 20f && TownGap(s) < PathContrastNearM && OnCoat(s, c => c >= 0)).ToArray()),
                ("pathcontrast-roadfar", dirt.Where(s => !ObjectField.IsTrail(s) && TownGap(s) > PathContrastFarM && OnCoat(s, c => c >= 0)).ToArray()),
                ("pathcontrast-meadow", dirt.Where(s => ObjectField.IsTrail(s) && TownGap(s) > PathContrastWildM && OnCoat(s, c => c == 0)).ToArray()),
            };
            var open = poses[0].pick.Where(Open).ToArray();
            if (open.Length == 0) open = poses[0].pick.Where(s => !Zone(s).Contains("forest")).ToArray();
            if (open.Length > 0) poses[0].pick = open;
            cam.fieldOfView = 60f;
            for (var w = ShowHour(RoadShotHour, RoadShotMoon); w.MoveNext();) yield return null;
            var lines = new System.Collections.Generic.List<string> { $"pathcontrast: {dirt.Length} dirt segments, {plans.Length} towns, GV {WorldConfig.GeneratorVersion}" };
            bool warm = false;
            foreach (var (name, all) in poses)
            {
                var pick = all.OrderBy(s => CrossSlope(ground, s)).Take(8).OrderBy(s => new Vector2(s.X0 - home.x, s.Z0 - home.z).sqrMagnitude).ToArray();
                if (pick.Length == 0) { lines.Add($"{name}: no segment"); continue; }
                var seg = pick[0];
                var u = new Vector3(seg.X1 - seg.X0, 0, seg.Z1 - seg.Z0).normalized;
                var mid = new Vector3((seg.X0 + seg.X1) * 0.5f, 0, (seg.Z0 + seg.Z1) * 0.5f);
                var side = new Vector3(-u.z, 0, u.x);
                var eye = mid - u * TrailGroundBackM + side * (seg.HalfWidth + 0.6f);
                eye.y = ground.HeightAt(eye.x, eye.z) + TrailGroundUp;
                var look = mid + u * TrailGroundLookM;
                look.y = ground.HeightAt(look.x, look.z);
                for (int i = 1; i < 16; i++)
                {
                    var p = Vector3.Lerp(eye, look, i / 16f);
                    float clear = ground.HeightAt(p.x, p.z) + 0.8f - p.y;
                    if (clear > 0) eye.y += clear * 16f / (16 - i);
                }
                if (!warm)
                {
                    cam.transform.SetPositionAndRotation(eye + Vector3.up * 30f, Quaternion.LookRotation(look - eye));
                    for (var w = Settle(180); w.MoveNext();) yield return null;
                    Shot(cam, null, "warmup");
                    warm = true;
                }
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                for (var w = Settle(180); w.MoveNext();) yield return null;
                lines.Add($"{name}: {all.Length} candidates, segment {seg.X0:F0},{seg.Z0:F0} to {seg.X1:F0},{seg.Z1:F0}, half width {seg.HalfWidth:F2} m, town gap {TownGap(seg):F0} m, eye {eye.x:F0},{eye.y:F1},{eye.z:F0}, zone {map.Zones[BiomeBorder.ZoneAt(map, (int)(mid.z / map.Config.CellMeters) * map.Config.Size + (int)(mid.x / map.Config.CellMeters))]}");
                Shot(cam, dir, name);
                if (name == "pathcontrast-meadow")
                {
                    lines.Add(GrassViewSystem.Counts());
                    lines.Add(MedianBench(cam, "meadow"));
                }
            }
            GameStatus.Lines["~pathcontrast"] = string.Join("\n", lines);
        }
    }
}
