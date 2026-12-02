using System.Collections.Generic;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator RunoffTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            PrecipSystem.PinnedPrecip = 0f;
            PrecipSystem.PinnedCover = 0.2f;
            ObjectField field = null;
            foreach (var w in Unity.Entities.World.All)
                if (w.Name == GameSettings.ViewClient) field = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field;
            if (field == null) { GameStatus.Lines["~runoff"] = GameStatus.Failure = "runoff: no object field"; yield break; }
            var stains = field.Stains();
            var picks = new List<(ObjectInstance o, float d, int kind, Vector3 c, float rout, Vector2 outlet)>();
            var pools = new List<float>();
            foreach (var o in field.Discoveries())
            {
                if (!field.IsVent(o)) continue;
                int kind = field.VentKind(o);
                if (kind == ObjectField.MudPot) continue;
                field.SpringPoolsAt(o, pools);
                for (int k = 0; k < pools.Count; k += ObjectField.SpringStride)
                {
                    int hit = -1;
                    for (int j = 0; j < stains.Length; j += ObjectField.StainStride)
                        if (Mathf.Abs(stains[j] - stains[j + 2] * stains[j + 5] - pools[k]) < 0.05f && Mathf.Abs(stains[j + 1] - stains[j + 3] * stains[j + 5] - pools[k + 1]) < 0.05f) hit = j;
                    if (hit < 0) continue;
                    picks.Add((o, new Vector2(o.X - home.x, o.Z - home.z).magnitude, kind, new Vector3(pools[k], pools[k + 4], pools[k + 1]), pools[k + 3], new Vector2(stains[hit], stains[hit + 1])));
                    break;
                }
            }
            picks.Sort((a, b) => a.d.CompareTo(b.d));
            var chosen = new List<int>();
            int geyser = picks.FindIndex(p => p.kind == ObjectField.Geyser), spring = picks.FindIndex(p => p.kind == ObjectField.Spring);
            if (geyser >= 0) chosen.Add(geyser);
            if (spring >= 0) chosen.Add(spring);
            for (int i = 0; i < picks.Count && chosen.Count < 3; i++) if (!chosen.Contains(i)) chosen.Add(i);
            var ground = default(Ground);
            foreach (var w in Unity.Entities.World.All)
                if (w.Name == GameSettings.ViewClient) ground = w.EntityManager.CreateEntityQuery(typeof(Ground)).GetSingleton<Ground>();
            for (int n = 0; n < chosen.Count; n++)
            {
                var p = picks[chosen[n]];
                var o3 = new Vector3(p.outlet.x, ground.HeightAt(p.outlet.x, p.outlet.y), p.outlet.y);
                var d = new Vector3(p.outlet.x - p.c.x, 0, p.outlet.y - p.c.z).normalized;
                var side = new Vector3(-d.z, 0, d.x);
                if (p.kind == ObjectField.Geyser)
                {
                    Structures.GeyserCycle(field.VentSeed(p.o), out float interval, out float duration, out float offset);
                    TerrainViewSystem.ClockOverride = offset + duration + 0.5 * (interval - duration);
                }
                else TerrainViewSystem.ClockOverride = null;
                for (int v = 0; v < 2; v++)
                {
                    float reach = v == 0 ? Mathf.Max(3.5f, 1.4f * p.rout) : Mathf.Max(12f, 4f * p.rout);
                    var target = v == 0 ? o3 + d * 0.6f * reach : (o3 + p.c) * 0.5f;
                    var eye = (v == 0 ? o3 : p.c) + (0.75f * side + 0.65f * d) * reach + Vector3.up * (v == 0 ? 0.7f : 0.55f) * reach;
                    eye.y = Mathf.Max(eye.y, ground.HeightAt(eye.x, eye.z) + 1.6f);
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                    for (var w = Settle(200); w.MoveNext();) yield return null;
                    for (int k = 0; k < 1800 && ObjectViewSystem.Pending > 0; k++) yield return null;
                    string name = $"runoff-{n}-{(p.kind == ObjectField.Geyser ? "geyser" : "spring")}-{(v == 0 ? "close" : "mid")}";
                    Shot(cam, null, "warmup");
                    Shot(cam, dir, name, 1920, 1080);
                    GameStatus.Lines["~aim " + name] = $"pool {p.c.x:F1},{p.c.y:F1},{p.c.z:F1} rout {p.rout:F2} outlet {p.outlet.x:F1},{p.outlet.y:F1} eye {eye.x:F1},{eye.y:F1},{eye.z:F1}";
                    if (n == 0 && v == 0)
                    {
                        var ms = new List<double>();
                        for (int r = 0; r < 5; r++) { for (int f = 0; f < 8; f++) yield return null; ms.Add(BenchAt(cam, 1920, 1080)); }
                        ms.Sort();
                        GameStatus.Lines["~bench runoff close"] = $"min {ms[0]:F2} ms median {ms[2]:F2} ms (1080p)";
                    }
                }
            }
            TerrainViewSystem.ClockOverride = null;
            if (chosen.Count == 0) GameStatus.Lines["~runoff"] = "no crusting vent with an outlet";
        }
    }
}
