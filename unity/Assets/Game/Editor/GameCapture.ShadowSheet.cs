using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.Universal;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float SheetHour = 9.5f;
        const int SheetRounds = 3;
        static readonly string[] SheetVariants = { "current", "1cascade", "2cascades", "halfres", "halfres-2cascades", "dist512" };

        struct SheetShadow
        {
            public float Distance, Split2;
            public int Count, Res;
            public Vector2 Split3;
            public Vector3 Split4;
        }

        static SheetShadow ReadSheetShadow(UniversalRenderPipelineAsset a) => new SheetShadow { Distance = a.shadowDistance, Count = a.shadowCascadeCount, Res = a.mainLightShadowmapResolution, Split2 = a.cascade2Split, Split3 = a.cascade3Split, Split4 = a.cascade4Split };

        static void WriteSheetShadow(UniversalRenderPipelineAsset a, SheetShadow s)
        {
            a.shadowDistance = s.Distance;
            a.shadowCascadeCount = s.Count;
            a.mainLightShadowmapResolution = s.Res;
            a.cascade2Split = s.Split2;
            a.cascade3Split = s.Split3;
            a.cascade4Split = s.Split4;
        }

        static void SheetSplits(ref SheetShadow s, float near, int count)
        {
            float ratio = Mathf.Max(s.Distance / Mathf.Max(near, 1e-3f), 4f);
            float a = Mathf.Pow(1f / ratio, 1f / count);
            s.Count = count;
            if (count == 2) s.Split2 = a;
            if (count == 4) s.Split4 = new Vector3(a * a * a, a * a, a);
        }

        static SheetShadow SheetVariant(SheetShadow b, float near, int v)
        {
            var s = b;
            if (v == 1) s.Count = 1;
            if (v == 2 || v == 4) SheetSplits(ref s, near, 2);
            if (v == 3 || v == 4) s.Res = b.Res / 2;
            if (v == 5) { s.Distance = 512f; SheetSplits(ref s, near, 4); }
            return s;
        }

        static System.Collections.IEnumerator ShadowSheetTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ShadowViewSystem shadowView = null;
            foreach (var w in Unity.Entities.World.All)
                if (w.Name == GameSettings.ViewClient) shadowView = w.GetExistingSystemManaged<ShadowViewSystem>();
            if (shadowView == null) { GameStatus.Lines["~shadowsheet"] = GameStatus.Failure = "shadowsheet: no shadow view system"; yield break; }
            cam.fieldOfView = 60f;
            PrecipSystem.PinnedPrecip = 0f;
            PrecipSystem.PinnedCover = 0.45f;
            var asset = UniversalRenderPipeline.asset;
            var lines = new List<string>();
            var peak = PeakEye();
            string[] views = { "meadow", "forest", "near", "vista" };
            for (int v = 0; v < views.Length; v++)
            {
                string name = views[v];
                for (var w = ShowHour(SheetHour, SlotMoon); w.MoveNext();) yield return null;
                bool aimed = true;
                if (v == 0) aimed = AimMeadow(cam);
                else if (v == 1) { aimed = AimBiome(cam, "temperate-forest") && AimForest(cam, "temperate-forest", 2); cam.transform.rotation = Quaternion.Euler(4f, cam.transform.eulerAngles.y, 0f); }
                else if (v == 2) aimed = AimBiome(cam, "temperate-forest") && AimForest(cam, "temperate-forest", 1);
                else { for (var w = SkyView(cam, null, lines, peak, SheetHour, SlotMoon, name, false, 90f, 0.12f); w.MoveNext();) yield return null; }
                if (!aimed) { lines.Add($"shadowsheet {name}: no view"); continue; }
                if (v < 3) for (var w = Settle(240); w.MoveNext();) yield return null;
                for (int k = 0; k < 1800 && ObjectViewSystem.Pending > 0; k++) yield return null;
                var b = ReadSheetShadow(asset);
                float near = shadowView.Near;
                for (int i = 0; i < SheetVariants.Length; i++)
                {
                    WriteSheetShadow(asset, SheetVariant(b, near, i));
                    for (int f = 0; f < 8; f++) yield return null;
                    Shot(cam, null, "warmup");
                    Shot(cam, dir, $"shadowsheet-{name}-{i}-{SheetVariants[i]}", 1920, 1080);
                }
                var ms = new List<double>[SheetVariants.Length];
                for (int i = 0; i < ms.Length; i++) ms[i] = new List<double>();
                for (int r = -1; r < SheetRounds; r++)
                    for (int j = 0; j < SheetVariants.Length; j++)
                    {
                        int i = (r & 1) == 0 ? j : SheetVariants.Length - 1 - j;
                        WriteSheetShadow(asset, SheetVariant(b, near, i));
                        for (int f = 0; f < 8; f++) yield return null;
                        double t = BenchAt(cam, BudgetW, BudgetH);
                        if (r >= 0) ms[i].Add(t);
                    }
                WriteSheetShadow(asset, b);
                for (int f = 0; f < 8; f++) yield return null;
                var parts = new List<string>();
                for (int i = 0; i < ms.Length; i++)
                {
                    ms[i].Sort();
                    parts.Add($"{SheetVariants[i]} {ms[i][ms[i].Count / 2]:F2} ({ms[i][0]:F2}-{ms[i][ms[i].Count - 1]:F2})");
                }
                var p = cam.transform.position;
                lines.Add($"shadowsheet {name} {BudgetH}p median of {SheetRounds} interleaved rounds after a warm-up: {string.Join(", ", parts)}; current dist {b.Distance:F0} m, {b.Count} cascades, splits4 {b.Split4.x:F4},{b.Split4.y:F4},{b.Split4.z:F4}, res {b.Res}, near {near:F1} m, eye {p.x:F0},{p.y:F0},{p.z:F0}");
                GameStatus.Lines["~shadowsheet"] = string.Join("\n", lines);
            }
            PrecipSystem.PinnedPrecip = null;
            PrecipSystem.PinnedCover = null;
            GameStatus.Lines["~shadowsheet"] = string.Join("\n", lines);
        }
    }
}
