using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float TrailGroundMinM = 24f, TrailGroundBackM = 9f, TrailGroundUp = 2.4f, TrailGroundLookM = 14f;
        static readonly (string name, int coat)[] TrailGroundShots = { ("trailground-sand", SurfaceDetail.Sand), ("trailground-soil", 1), ("trailground-grass", 0) };

        static int TrailCoat(GeneratedWorld map, SurfaceDetail surface, float x, float z)
        {
            float cm = map.Config.CellMeters;
            int n = map.Config.Size, cx = (int)(x / cm), cz = (int)(z / cm);
            if (cx < 0 || cz < 0 || cx >= n || cz >= n) return -1;
            int i = cz * n + cx;
            if (map.Sea[i] || map.Biome == null || map.Biome[i] < 0 || map.Water.WaterSurface[i] > map.HeightOf(i) + 0.05f) return -1;
            var zone = map.Zones[BiomeBorder.ZoneAt(map, i)];
            int k = surface.CoatOf(zone);
            return k >= 0 ? k : surface.CoatOf(Biomes.BiomeOf(zone));
        }

        static System.Collections.IEnumerator TrailGroundTour(Camera cam, string dir)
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
            if (field == null) { GameStatus.Lines["~trailground"] = GameStatus.Failure = "trailground: no object field or map"; yield break; }
            var job = System.Threading.Tasks.Task.Run(() => field.Roads());
            while (!job.IsCompleted) yield return null;
            if (job.IsFaulted) { GameStatus.Lines["~trailground"] = GameStatus.Failure = "trailground: " + job.Exception; yield break; }
            var trails = job.Result.Where(s => s.Kind == RoadSegment.Dirt && ObjectField.IsTrail(s) && new Vector2(s.X1 - s.X0, s.Z1 - s.Z0).magnitude >= TrailGroundMinM).ToArray();
            cam.fieldOfView = 60f;
            for (var w = ShowHour(RoadShotHour, RoadShotMoon); w.MoveNext();) yield return null;
            var lines = new System.Collections.Generic.List<string> { $"trailground: {trails.Length} trail segments >= {TrailGroundMinM:F0} m, GV {WorldConfig.GeneratorVersion}" };
            bool warm = false;
            foreach (var (name, coat) in TrailGroundShots)
            {
                var pick = trails.Where(s => TrailCoat(map, surface, s.X0, s.Z0) == coat && TrailCoat(map, surface, s.X1, s.Z1) == coat && TrailCoat(map, surface, (s.X0 + s.X1) * 0.5f, (s.Z0 + s.Z1) * 0.5f) == coat)
                    .OrderBy(s => CrossSlope(ground, s)).Take(8).OrderBy(s => new Vector2(s.X0 - home.x, s.Z0 - home.z).sqrMagnitude).ToArray();
                if (pick.Length == 0) { lines.Add($"{name}: no trail on coat {SurfaceDetail.CoatKinds[coat]}"); continue; }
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
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                for (var w = Settle(180); w.MoveNext();) yield return null;
                float depth = ground.HeightAt(mid.x + side.x * (seg.HalfWidth + 1.5f), mid.z + side.z * (seg.HalfWidth + 1.5f)) - ground.HeightAt(mid.x, mid.z);
                lines.Add($"{name}: segment {seg.X0:F0},{seg.Z0:F0} to {seg.X1:F0},{seg.Z1:F0}, half width {seg.HalfWidth:F2} m, verge rise {depth:F2} m, eye {eye.x:F0},{eye.y:F1},{eye.z:F0}, zone {map.Zones[BiomeBorder.ZoneAt(map, (int)(mid.z / map.Config.CellMeters) * map.Config.Size + (int)(mid.x / map.Config.CellMeters))]}");
                if (!warm) { Shot(cam, null, "warmup"); warm = true; }
                Shot(cam, dir, name);
            }
            GameStatus.Lines["~trailground"] = string.Join("\n", lines);
        }
    }
}
