using System.Collections.Generic;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator AirMistTour(Camera cam, string dir)
        {
            for (var e = CaveFallsTour(cam, dir); e.MoveNext();) yield return e.Current;
            var lines = new List<string>();
            ObjectField field = null;
            Ground ground = default;
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                field = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field;
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() == 1) ground = q.GetSingleton<Ground>();
            }
            var pick = default(ObjectInstance);
            float best = float.MaxValue;
            if (field != null)
                foreach (var o in field.Discoveries())
                {
                    if (!field.IsVent(o) || field.VentKind(o) != ObjectField.Geyser) continue;
                    float d = new Vector2(o.X - home.x, o.Z - home.z).magnitude;
                    if (d < best) { best = d; pick = o; }
                }
            if (best < float.MaxValue)
            {
                var pools = new List<float>();
                field.SpringPoolsAt(pick, pools);
                var c = new Vector3(pools[0], pools[4], pools[1]);
                float h = TerrainViewSystem.ColumnPerRadius * pools[2];
                Structures.GeyserCycle(field.VentSeed(pick), out float interval, out float duration, out float offset);
                TerrainViewSystem.ClockOverride = offset + 0.4 * duration;
                for (var e = ShowHour(NightHour); e.MoveNext();) yield return null;
                var target = c + Vector3.up * 0.4f * h;
                var eye = ClearEye(ground, target, 1.6f * h, c.y + 0.5f * h, out float clear);
                cam.fieldOfView = 60f;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                for (var e = Settle(240); e.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, "airmist-geyser-night");
                TerrainViewSystem.ClockOverride = null;
                var shown = DayNightSystem.Shown;
                lines.Add($"airmist: geyser at {c.x:F0},{c.y:F0},{c.z:F0}, column {h:F1} m, eye {eye.x:F0},{eye.y:F0},{eye.z:F0}, clear {clear:F1}, hour {shown.Hour:F2}, moon {shown.Phase:F2}");
            }
            else lines.Add("airmist: no geyser found");
            GameStatus.Lines["~airmist"] = string.Join("\n", lines);
        }
    }
}
