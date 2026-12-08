using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator BladeToneTour(Camera cam, string dir)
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
            if (field == null) { GameStatus.Lines["~bladetone"] = GameStatus.Failure = "bladetone: no object field or map"; yield break; }
            var job = System.Threading.Tasks.Task.Run(() => (field.Roads(), field.TownPlans()));
            while (!job.IsCompleted) yield return null;
            if (job.IsFaulted) { GameStatus.Lines["~bladetone"] = GameStatus.Failure = "bladetone: " + job.Exception; yield break; }
            var (roads, plans) = job.Result;
            float TownGap(RoadSegment s)
            {
                float mx = (s.X0 + s.X1) * 0.5f, mz = (s.Z0 + s.Z1) * 0.5f, best = float.MaxValue;
                foreach (var p in plans) best = Mathf.Min(best, new Vector2(mx - p.X, mz - p.Z).magnitude - p.Radius);
                return best;
            }
            bool Meadow(RoadSegment s) => TrailCoat(map, surface, s.X0, s.Z0) == 0 && TrailCoat(map, surface, s.X1, s.Z1) == 0 && TrailCoat(map, surface, (s.X0 + s.X1) * 0.5f, (s.Z0 + s.Z1) * 0.5f) == 0;
            var pick = roads.Where(s => s.Kind == RoadSegment.Dirt && new Vector2(s.X1 - s.X0, s.Z1 - s.Z0).magnitude >= TrailGroundMinM && ObjectField.IsTrail(s) && TownGap(s) > 400f && Meadow(s))
                .OrderBy(s => CrossSlope(ground, s)).Take(8).OrderBy(s => new Vector2(s.X0 - home.x, s.Z0 - home.z).sqrMagnitude).ToArray();
            if (pick.Length == 0) { GameStatus.Lines["~bladetone"] = GameStatus.Failure = "bladetone: no meadow segment"; yield break; }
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
            var edgeEye = eye + Vector3.up * 3f;
            var edgeAt = eye + u * 60f;
            edgeAt.y = ground.HeightAt(edgeAt.x, edgeAt.z);
            cam.fieldOfView = 60f;
            for (var w = ShowHour(PinnedMidday); w.MoveNext();) yield return null;
            string tag = "bladetone-" + (string.IsNullOrEmpty(variantOnly) ? "after" : variantOnly) + "-";
            var lines = new System.Collections.Generic.List<string> { $"bladetone: meadow segment {seg.X0:F0},{seg.Z0:F0} to {seg.X1:F0},{seg.Z1:F0}" };
            cam.transform.SetPositionAndRotation(eye + Vector3.up * 30f, Quaternion.LookRotation(look - eye));
            for (var w = Settle(180); w.MoveNext();) yield return null;
            Shot(cam, null, "warmup");
            foreach (var (name, e, at) in new[] { ("meadow", eye, look), ("edge", edgeEye, edgeAt) })
            {
                cam.transform.SetPositionAndRotation(e, Quaternion.LookRotation(at - e));
                for (var w = Settle(300); w.MoveNext();) yield return null;
                Shot(cam, dir, tag + name);
                lines.Add($"{tag}{name}: eye {e.x:F0},{e.y:F1},{e.z:F0} at {at.x:F0},{at.y:F1},{at.z:F0}; {GrassViewSystem.Counts()}");
            }
            GameStatus.Lines["~bladetone"] = string.Join("\n", lines);
        }
    }
}
