using System.Collections.Generic;
using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator CaveHeadsTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ClientMapSystem sys = null;
            Ground ground = default;
            foreach (var w in Unity.Entities.World.All)
            {
                var s = w.GetExistingSystemManaged<ClientMapSystem>();
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (s?.Map == null || q.CalculateEntityCount() != 1) continue;
                sys = s;
                ground = q.GetSingleton<Ground>();
                break;
            }
            if (sys == null) { GameStatus.Lines["~caveheads"] = GameStatus.Failure = "caveheads: no map"; yield break; }
            var caves = ContentFiles.Caves();
            var full = System.Threading.Tasks.Task.Run(() =>
            {
                var g = WorldGenerator.Generate(sys.Map.Config, sys.Defs, sys.Materials);
                g.Objects = sys.Objects;
                g.Caves = caves;
                MapGen.RaiseMound(g);
                var detail = new TerrainDetail(g);
                var placed = Features.Place(g, detail, out var gs);
                return CaveBrooks.Build(g, detail, placed, gs);
            });
            while (!full.IsCompleted) yield return null;
            if (full.IsFaulted) { GameStatus.Lines["~caveheads"] = GameStatus.Failure = "caveheads: " + full.Exception; yield break; }
            var brooks = full.Result;
            if (brooks.Length == 0) { GameStatus.Lines["~caveheads"] = GameStatus.Failure = $"caveheads: no cave stream, GV {WorldConfig.GeneratorVersion}"; yield break; }
            var lines = new List<string> { $"caveheads: GV {WorldConfig.GeneratorVersion}, {brooks.Length} streams, {HeadKinds(brooks)}" };
            cam.fieldOfView = 60f;
            var torch = new GameObject("caveheads-torch").AddComponent<Light>();
            torch.type = LightType.Point;
            torch.color = new Color(1f, 0.72f, 0.45f);
            torch.range = 16f;
            torch.intensity = 5f;
            bool hour = false;
            int shot = 0;
            foreach (var b in brooks.OrderBy(b => b.Graph))
            {
                if (shot >= HeadShots) break;
                var look = HeadLook(b);
                if (!HeadEye(ground, b, look, out var eye)) continue;
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                torch.transform.position = eye + Vector3.up * 0.3f + (look - eye).normalized * 1.5f;
                if (!hour) { for (var w = ShowHour(CaveShotHour); w.MoveNext();) yield return null; hour = true; }
                for (var w = Settle(120); w.MoveNext();) yield return null;
                if (shot == 0) Shot(cam, null, "warmup");
                Shot(cam, dir, $"caves-head-{shot}");
                ExposedShot(cam, dir, $"caves-head-{shot}-debug-exposure", CaveDebugExposure);
                lines.Add($"  head {shot}: graph {b.Graph}, {HeadOf(b)}, look {look.x:F0},{look.y:F1},{look.z:F0}, eye {eye.x:F0},{eye.y:F1},{eye.z:F0}");
                shot++;
            }
            Object.Destroy(torch.gameObject);
            if (shot == 0) GameStatus.Failure = "caveheads: no clear eye at any stream head";
            GameStatus.Lines["~caveheads"] = string.Join("\n", lines);
        }

        static bool HeadEye(Ground ground, CaveBrook b, Vector3 look, out Vector3 eye)
        {
            int st = CaveBrook.Stride, end = b.Fall > 0 ? b.Fall - 1 : b.Rows - 1;
            var tries = new List<Vector3>();
            foreach (int i in HeadEyeRows)
                if (i < end)
                    foreach (float lift in HeadEyeLifts) tries.Add(new Vector3(b.Points[i * st], b.Points[i * st + 1] + lift, b.Points[i * st + 2]));
            eye = default;
            foreach (var p in tries)
            {
                bool seen = true;
                for (int k = 0; k <= 7 && seen; k++) seen = OpenAt(ground, Vector3.Lerp(p, look, k / 8f));
                if (!seen) continue;
                int room = 0;
                for (int k = 0; k < 6; k++) if (OpenAt(ground, p + FallEyeRoom[k] * FallEyeClearM)) room++;
                if (room == 6) { eye = p; return true; }
            }
            return false;
        }

        static Vector3 HeadLook(CaveBrook b) => b.Source == CaveBrook.Inflow
            ? new Vector3(b.HeadX, (b.HeadLevel + b.LipY) * 0.5f, b.HeadZ)
            : new Vector3(b.HeadX, b.HeadLevel + 0.3f, b.HeadZ);

        static string HeadKinds(CaveBrook[] brooks)
        {
            int up = 0, inflow = 0, wall = 0, none = 0;
            foreach (var b in brooks)
            {
                if (b.HeadReach <= 0) none++;
                else if (b.Source == CaveBrook.Inflow) inflow++;
                else if (b.Source == CaveBrook.Wall) wall++;
                else up++;
            }
            return $"heads upwell {up}, inflow {inflow}, wall {wall}, none {none}";
        }

        static string HeadOf(CaveBrook b) => $"{(b.Source == CaveBrook.Inflow ? "inflow" : b.Source == CaveBrook.Wall ? "wall" : "upwell")} r {b.HeadReach:F1} level {b.HeadLevel:F1}" + (b.Source == CaveBrook.Inflow ? $" lip {b.LipY:F1}" : "");

        const int HeadShots = 3;
        static readonly int[] HeadEyeRows = { 7, 9, 6, 11, 5, 13 };
        static readonly float[] HeadEyeLifts = { 1.6f, 1.3f };
    }
}
