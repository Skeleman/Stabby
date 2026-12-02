using System.Collections.Generic;
using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float RockHour = 10f, RockMoon = 0.5f, RockSearchM = 6000f, RockClusterM = 12f, RockFlatM = 3f;

        static System.Collections.IEnumerator RockViewsTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            var field = FoliageField(out float span);
            if (field == null) { GameStatus.Lines["~rockviews"] = GameStatus.Failure = "rockviews: no object field"; yield break; }
            for (var w = ShowHour(RockHour, RockMoon); w.MoveNext();) yield return null;
            var lines = new List<string>();
            foreach (var (id, near, bench) in new[] { ("basalt-columns", 4.5f, true), ("crystal-cluster", 3.2f, false) })
            {
                int def = field.Library.Objects.FindIndex(o => o.Id == id);
                var origin = home;
                var job = System.Threading.Tasks.Task.Run(() => RockPick(field, span, def, origin));
                while (!job.IsCompleted) yield return null;
                if (job.IsFaulted || job.Result.count == 0) { lines.Add($"{id}: none within {RockSearchM:F0} m"); continue; }
                var (o, count) = job.Result;
                float baseY = GroundHeight(o.X, o.Z);
                var centre = new Vector3(o.X, baseY, o.Z);
                var sky = DayNightSystem.Shown;
                var sun = new Vector3(sky.SunX, 0, sky.SunZ);
                if (sun.sqrMagnitude < 1e-6f) sun = Vector3.forward;
                sun.Normalize();
                var side = new Vector3(sun.z, 0, -sun.x);
                float reach = near * Mathf.Max(o.Size, 1f) + 4f;
                var eye = centre + (sun + side * 0.4f).normalized * reach;
                eye.y = Mathf.Max(GroundHeight(eye.x, eye.z) + 1.7f, baseY + 0.3f * o.Size + 1.2f);
                cam.fieldOfView = 55f;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre + Vector3.up * 0.45f * o.Size - eye));
                for (var w = Settle(240); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, id == "basalt-columns" ? "basalt" : "crystal");
                string ms = bench ? $", bench {BenchAt(cam, 3840, 2160):F2} ms at 2160p" : "";
                lines.Add($"{id}: {count} in cluster at {o.X:F0},{o.Z:F0} size {o.Size:F1}, eye {eye.x:F0},{eye.y:F0},{eye.z:F0}{ms}");
            }
            if (AimMesa(cam, 0))
            {
                cam.fieldOfView = 50f;
                for (var w = Settle(300); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, "mesa");
            }
            else lines.Add("mesa: no pose in " + MesaVariable);
            GameStatus.Lines["~rockviews"] = $"rockviews GV {WorldConfig.GeneratorVersion}: " + string.Join("; ", lines);
        }

        static (ObjectInstance pick, int count) RockPick(ObjectField field, float span, int def, Vector3 origin)
        {
            var found = new List<ObjectInstance>();
            int n = field.ChunksAcross, reach = Mathf.CeilToInt(RockSearchM / span);
            int hx = Mathf.FloorToInt(origin.x / span), hz = Mathf.FloorToInt(origin.z / span);
            for (int cz = Mathf.Max(0, hz - reach); cz <= Mathf.Min(n - 1, hz + reach); cz++)
                for (int cx = Mathf.Max(0, hx - reach); cx <= Mathf.Min(n - 1, hx + reach); cx++)
                    foreach (var o in field.Chunk(cx, cz)) if (o.Def == def) found.Add(o);
            ObjectInstance pick = default;
            int count = 0;
            float best = float.MaxValue;
            foreach (var o in found)
            {
                float flat = Mathf.Abs(field.GroundAt(o.X + RockFlatM, o.Z) - field.GroundAt(o.X - RockFlatM, o.Z)) + Mathf.Abs(field.GroundAt(o.X, o.Z + RockFlatM) - field.GroundAt(o.X, o.Z - RockFlatM));
                if (flat > RockFlatM) continue;
                int k = found.Count(p => (p.X - o.X) * (p.X - o.X) + (p.Z - o.Z) * (p.Z - o.Z) < RockClusterM * RockClusterM);
                float score = new Vector2(o.X - origin.x, o.Z - origin.z).magnitude * 0.001f - Mathf.Min(k, 8) - 0.3f * o.Size;
                if (score < best) { best = score; pick = o; count = k; }
            }
            return (pick, count);
        }
    }
}
