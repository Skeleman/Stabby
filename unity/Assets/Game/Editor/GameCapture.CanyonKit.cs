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
        const float CanyonKitHour = 12f, CanyonKitMoon = 0.5f, CanyonKitRunM = 60f;
        static readonly float[] CanyonKitBackM = { 14f, 70f, 640f }, CanyonKitUpM = { 3f, 18f, 120f };
        static readonly float[] CanyonKitYaws = { 0f, -25f, 25f, -50f, 50f };
        static readonly string[] CanyonKitNames = { "canyonkit-wall", "canyonkit-mid", "canyonkit-far" };

        static Vector3 CanyonKitClear(Ground ground, Vector3 centre, Vector3 out2)
        {
            var best = Vector3.zero;
            float bestY = float.MaxValue;
            foreach (float yaw in CanyonKitYaws)
            {
                var d = Quaternion.Euler(0, yaw, 0) * out2;
                var eye = centre + d * CanyonKitBackM[2];
                float need = Mathf.Max(ground.HeightAt(eye.x, eye.z) + 2f, centre.y + CanyonKitUpM[2]);
                for (float t = 0.1f; t < 1f; t += 0.02f)
                {
                    var q = centre + d * (CanyonKitBackM[2] * t);
                    need = Mathf.Max(need, centre.y + (ground.HeightAt(q.x, q.z) + 6f - centre.y) / t);
                }
                if (need < bestY) { bestY = need; best = eye; }
            }
            best.y = bestY;
            return best;
        }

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
            var pin = (System.Environment.GetEnvironmentVariable("STABBY_CANYONKIT_AT") ?? "").Split(',');
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            float ax = 0, az = 0;
            bool pinned = pin.Length == 2 && float.TryParse(pin[0], System.Globalization.NumberStyles.Float, inv, out ax) && float.TryParse(pin[1], System.Globalization.NumberStyles.Float, inv, out az);
            float pinX = pinned ? ax : home.x, pinZ = pinned ? az : home.z;
            int hx = (int)(pinX / field.ChunkMeters), hz = (int)(pinZ / field.ChunkMeters);
            var job = System.Threading.Tasks.Task.Run(() =>
            {
                var found = new List<ObjectInstance>();
                for (int cz = hz - CanyonKitRing; cz <= hz + CanyonKitRing; cz++)
                    for (int cx = hx - CanyonKitRing; cx <= hx + CanyonKitRing; cx++)
                        if (cx >= 0 && cz >= 0 && cx < field.ChunksAcross && cz < field.ChunksAcross)
                            found.AddRange(field.Chunk(cx, cz).Where(o => o.Def == def));
                var cells = new Dictionary<(int, int), List<int>>();
                for (int k = 0; k < found.Count; k++)
                {
                    var key = ((int)(found[k].X / CanyonKitRunM), (int)(found[k].Z / CanyonKitRunM));
                    if (!cells.TryGetValue(key, out var l)) cells[key] = l = new List<int>();
                    l.Add(k);
                }
                int best = -1, bestRun = -1;
                float bestD = float.MaxValue;
                for (int k = 0; k < found.Count; k++)
                {
                    var a = found[k];
                    int run = 0;
                    for (int dz = -1; dz <= 1; dz++)
                        for (int dx = -1; dx <= 1; dx++)
                            if (cells.TryGetValue(((int)(a.X / CanyonKitRunM) + dx, (int)(a.Z / CanyonKitRunM) + dz), out var l))
                                foreach (int j in l)
                                    if ((found[j].X - a.X) * (found[j].X - a.X) + (found[j].Z - a.Z) * (found[j].Z - a.Z) < CanyonKitRunM * CanyonKitRunM) run++;
                    float d = (a.X - pinX) * (a.X - pinX) + (a.Z - pinZ) * (a.Z - pinZ);
                    if (pinned ? d < bestD : run > bestRun || (run == bestRun && d < bestD)) { best = k; bestRun = run; bestD = d; }
                }
                if (best > 0) { var t = found[0]; found[0] = found[best]; found[best] = t; }
                return found;
            });
            while (!job.IsCompleted) yield return null;
            if (job.IsFaulted) { GameStatus.Lines["~canyonkit"] = GameStatus.Failure = "canyonkit: " + job.Exception; yield break; }
            var all = job.Result;
            if (all.Count == 0) { GameStatus.Lines["~canyonkit"] = GameStatus.Failure = "canyonkit: no slabs near home"; yield break; }
            var s = all[0];
            ObjectField.Rotate(s, 0, 1, 0, out float nx, out _, out float nz);
            var out2 = new Vector3(nx, 0, nz);
            if (out2.sqrMagnitude < 1e-4f) out2 = Vector3.forward;
            out2.Normalize();
            var centre = new Vector3(s.X, s.Y, s.Z);
            cam.fieldOfView = 60f;
            PrecipSystem.PinnedPrecip = 0f;
            PrecipSystem.PinnedCover = 0f;
            for (var w = ShowHour(CanyonKitHour, CanyonKitMoon); w.MoveNext();) yield return null;
            int near = all.Count(o => new Vector2(o.X - s.X, o.Z - s.Z).sqrMagnitude < CanyonKitBackM[1] * CanyonKitBackM[1]);
            GameStatus.Lines["~canyonkit"] = $"canyonkit: {all.Count} slabs in {2 * CanyonKitRing + 1}^2 chunks, {near} within {CanyonKitBackM[1]:F0} m of shown {s.X:F0},{s.Y:F0},{s.Z:F0} size {s.Size:F1} variant {s.Variant}, GV {WorldConfig.GeneratorVersion}";
            for (int k = 0; k < CanyonKitNames.Length; k++)
            {
                var eye = k < 2 ? centre + out2 * CanyonKitBackM[k] : CanyonKitClear(ground, centre, out2);
                if (k < 2) eye.y = Mathf.Max(ground.HeightAt(eye.x, eye.z) + 2f, centre.y + CanyonKitUpM[k]);
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(centre - eye));
                for (var w = Settle(k == 0 ? 180 : 90); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, CanyonKitNames[k]);
            }
            PrecipSystem.PinnedPrecip = null;
            PrecipSystem.PinnedCover = null;
        }
    }
}
