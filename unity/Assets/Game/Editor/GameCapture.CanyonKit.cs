using System.Collections.Generic;
using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const int CanyonKitRing = 6;
        const float CanyonKitHour = 10f, CanyonKitMoon = 0.5f, CanyonKitMinSize = 8f;
        static readonly float[] CanyonKitBackM = { 14f, 70f, 260f }, CanyonKitUpM = { 3f, 18f, 70f };
        static readonly string[] CanyonKitNames = { "canyonkit-wall", "canyonkit-mid", "canyonkit-far" };

        static System.Collections.IEnumerator CanyonKitTour(Camera cam, string dir)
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
            if (field == null) { GameStatus.Lines["~canyonkit"] = GameStatus.Failure = "canyonkit: no object field"; yield break; }
            int def = field.Library.Objects.FindIndex(o => o.Id == "cliff-slab");
            int hx = (int)(home.x / field.ChunkMeters), hz = (int)(home.z / field.ChunkMeters);
            var job = System.Threading.Tasks.Task.Run(() =>
            {
                var found = new List<ObjectInstance>();
                for (int cz = hz - CanyonKitRing; cz <= hz + CanyonKitRing; cz++)
                    for (int cx = hx - CanyonKitRing; cx <= hx + CanyonKitRing; cx++)
                        if (cx >= 0 && cz >= 0 && cx < field.ChunksAcross && cz < field.ChunksAcross)
                            found.AddRange(field.Chunk(cx, cz).Where(o => o.Def == def));
                return found;
            });
            while (!job.IsCompleted) yield return null;
            if (job.IsFaulted) { GameStatus.Lines["~canyonkit"] = GameStatus.Failure = "canyonkit: " + job.Exception; yield break; }
            var all = job.Result;
            if (all.Count == 0) { GameStatus.Lines["~canyonkit"] = GameStatus.Failure = "canyonkit: no slabs near home"; yield break; }
            var s = all.Where(o => o.Size >= CanyonKitMinSize).DefaultIfEmpty(all[0]).OrderBy(o => new Vector2(o.X - home.x, o.Z - home.z).sqrMagnitude).First();
            ObjectField.Rotate(s, 0, 1, 0, out float nx, out _, out float nz);
            var out2 = new Vector3(nx, 0, nz);
            if (out2.sqrMagnitude < 1e-4f) out2 = Vector3.forward;
            out2.Normalize();
            var centre = new Vector3(s.X, s.Y, s.Z);
            cam.fieldOfView = 60f;
            for (var w = ShowHour(CanyonKitHour, CanyonKitMoon); w.MoveNext();) yield return null;
            int near = all.Count(o => new Vector2(o.X - s.X, o.Z - s.Z).sqrMagnitude < CanyonKitBackM[1] * CanyonKitBackM[1]);
            GameStatus.Lines["~canyonkit"] = $"canyonkit: {all.Count} slabs in {2 * CanyonKitRing + 1}^2 chunks, {near} within {CanyonKitBackM[1]:F0} m of shown {s.X:F0},{s.Y:F0},{s.Z:F0} size {s.Size:F1} variant {s.Variant}, GV {WorldConfig.GeneratorVersion}";
            for (int k = 0; k < CanyonKitNames.Length; k++)
            {
                var eye = centre + out2 * CanyonKitBackM[k];
                eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z) + 2f, centre.y + CanyonKitUpM[k]);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre - eye));
                for (var w = Settle(k == 0 ? 180 : 90); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, CanyonKitNames[k]);
            }
        }
    }
}
