using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float BlendRoadClearM = 10f;

        static System.Collections.IEnumerator HeightBlendTour(Camera cam, string dir)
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
            if (field == null) { GameStatus.Lines["~heightblend"] = GameStatus.Failure = "heightblend: no object field or map"; yield break; }
            var job = System.Threading.Tasks.Task.Run(() => field.Roads());
            while (!job.IsCompleted) yield return null;
            if (job.IsFaulted) { GameStatus.Lines["~heightblend"] = GameStatus.Failure = "heightblend: " + job.Exception; yield break; }
            var roads = job.Result;
            cam.fieldOfView = 60f;
            for (var w = ShowHour(RoadShotHour, RoadShotMoon); w.MoveNext();) yield return null;
            var lines = new System.Collections.Generic.List<string> { $"heightblend: {roads.Length} segments, GV {WorldConfig.GeneratorVersion}" };
            bool warm = false;

            var lanes = roads.Where(s => s.Kind == RoadSegment.Lane && new Vector2(s.X1 - s.X0, s.Z1 - s.Z0).magnitude >= 16f).ToArray();
            if (lanes.Length == 0) lanes = roads.Where(s => s.Kind == RoadSegment.Dirt && !ObjectField.IsTrail(s) && new Vector2(s.X1 - s.X0, s.Z1 - s.Z0).magnitude >= 16f).ToArray();
            var road = lanes.OrderBy(s => CrossSlope(ground, s)).Take(12).OrderBy(s => new Vector2(s.X0 - home.x, s.Z0 - home.z).sqrMagnitude).FirstOrDefault();
            if (lanes.Length > 0)
            {
                var u = new Vector3(road.X1 - road.X0, 0, road.Z1 - road.Z0).normalized;
                var mid = new Vector3((road.X0 + road.X1) * 0.5f, 0, (road.Z0 + road.Z1) * 0.5f);
                var side = new Vector3(-u.z, 0, u.x);
                var edge = mid + side * road.HalfWidth;
                var eye = edge - u * 3.2f + side * 1.4f;
                eye.y = ground.HeightAt(eye.x, eye.z) + 1.5f;
                var look = edge + u * 1.5f;
                look.y = ground.HeightAt(look.x, look.z);
                for (var w = BlendFrame(cam, eye, look); w.MoveNext();) yield return null;
                lines.Add($"heightblend-road: kind {road.Kind} segment {road.X0:F0},{road.Z0:F0} to {road.X1:F0},{road.Z1:F0}, half width {road.HalfWidth:F2}");
                if (!warm) { Shot(cam, null, "warmup"); warm = true; }
                Shot(cam, dir, "heightblend-road");
            }
            else lines.Add("heightblend-road: no road");

            Vector3 best = default, bestDir = default;
            float bestScore = float.MaxValue;
            float cm = map.Config.CellMeters;
            int n = map.Config.Size;
            for (int cz = 3; cz < n - 3; cz++)
            for (int cx = 3; cx < n - 3; cx++)
            {
                float x = (cx + 0.5f) * cm, z = (cz + 0.5f) * cm;
                int a = TrailCoat(map, surface, x, z);
                if (a < 0) continue;
                int c = TrailCoat(map, surface, x + cm, z);
                if (c < 0 || c == a) continue;
                int ci = cz * n + cx;
                if (map.Sea[ci] || map.Water.WaterSurface[ci] > map.Height[ci] + 0.05f) continue;
                float h0 = map.Height[ci], rise = 0;
                for (int oz = -3; oz <= 3; oz++)
                for (int ox = -3; ox <= 3; ox++) rise = Mathf.Max(rise, Mathf.Abs(map.Height[(cz + oz) * n + cx + ox] - h0));
                if (rise > 3f) continue;
                float near = float.MaxValue;
                foreach (var sg in roads) near = Mathf.Min(near, SegDist(sg, x, z) - sg.HalfWidth);
                if (near < BlendRoadClearM) continue;
                float dx = x - home.x, dz = z - home.z;
                float score = (a == 0 && c == 1 ? 0f : 400f) + rise * 100f + (dx * dx + dz * dz) * 0.0001f;
                if (score < bestScore) { bestScore = score; best = new Vector3(x, 0, z); bestDir = Vector3.right; }
            }
            if (bestScore < float.MaxValue)
            {
                var b = best + bestDir * (cm * 0.5f);
                var eye = b - bestDir * 14f;
                eye.y = ground.HeightAt(eye.x, eye.z) + 4.5f;
                var look = b + bestDir * 6f;
                look.y = ground.HeightAt(look.x, look.z);
                for (var w = BlendFrame(cam, eye, look); w.MoveNext();) yield return null;
                lines.Add($"heightblend-coat: coat {TrailCoat(map, surface, best.x, best.z)} to {TrailCoat(map, surface, best.x + cm, best.z)} at {b.x:F0},{b.z:F0}, toward {bestDir}");
                if (!warm) { Shot(cam, null, "warmup"); warm = true; }
                Shot(cam, dir, "heightblend-coat");
            }
            else lines.Add("heightblend-coat: no flat coat border near home");

            var grassTrail = roads.Where(s => s.Kind == RoadSegment.Dirt && ObjectField.IsTrail(s) && new Vector2(s.X1 - s.X0, s.Z1 - s.Z0).magnitude >= 16f
                && TrailCoat(map, surface, s.X0, s.Z0) == 0 && TrailCoat(map, surface, s.X1, s.Z1) == 0)
                .OrderBy(s => CrossSlope(ground, s)).Take(8).OrderBy(s => new Vector2(s.X0 - home.x, s.Z0 - home.z).sqrMagnitude).ToArray();
            if (grassTrail.Length > 0)
            {
                var seg = grassTrail[0];
                var u = new Vector3(seg.X1 - seg.X0, 0, seg.Z1 - seg.Z0).normalized;
                var mid = new Vector3((seg.X0 + seg.X1) * 0.5f, 0, (seg.Z0 + seg.Z1) * 0.5f);
                var side = new Vector3(-u.z, 0, u.x);
                var eye = mid + side * (seg.HalfWidth + 2.5f) - u * 2f;
                eye.y = ground.HeightAt(eye.x, eye.z) + 0.9f;
                var look = mid - side * 0.5f + u * 2.5f;
                look.y = ground.HeightAt(look.x, look.z);
                for (var w = BlendFrame(cam, eye, look); w.MoveNext();) yield return null;
                lines.Add($"heightblend-grass: trail {seg.X0:F0},{seg.Z0:F0} to {seg.X1:F0},{seg.Z1:F0}, half width {seg.HalfWidth:F2}");
                if (!warm) { Shot(cam, null, "warmup"); warm = true; }
                Shot(cam, dir, "heightblend-grass");
            }
            else lines.Add("heightblend-grass: no grass trail");
            GameStatus.Lines["~heightblend"] = string.Join("\n", lines);
        }

        static float SegDist(RoadSegment s, float x, float z)
        {
            float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, l2 = Mathf.Max(1e-6f, dx * dx + dz * dz);
            float t = Mathf.Clamp01(((x - s.X0) * dx + (z - s.Z0) * dz) / l2);
            float px = s.X0 + dx * t - x, pz = s.Z0 + dz * t - z;
            return Mathf.Sqrt(px * px + pz * pz);
        }

        static System.Collections.IEnumerator BlendFrame(Camera cam, Vector3 eye, Vector3 look)
        {
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
            for (var w = Settle(180); w.MoveNext();) yield return null;
        }
    }
}
