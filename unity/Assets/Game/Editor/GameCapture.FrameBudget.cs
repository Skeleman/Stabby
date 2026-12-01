using System.Collections.Generic;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const int BudgetW = 3840, BudgetH = 2160, BudgetPairs = 3;

        static readonly string[] BudgetLayers = { "strata", "clouds", "foliage", "impostors", "grass", "water" };
        static readonly string budgetOnly = System.Environment.GetEnvironmentVariable("STABBY_BUDGET_LAYERS");

        static System.Collections.IEnumerator FrameBudgetTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            Ground ground = default;
            GeneratedWorld map = null;
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                map = w.GetExistingSystemManaged<ClientMapSystem>()?.Map;
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() == 1) ground = q.GetSingleton<Ground>();
            }
            if (map == null || !ground.Blob.IsCreated) { GameStatus.Lines["~budget"] = GameStatus.Failure = "budget: no map or ground"; yield break; }
            cam.fieldOfView = 60f;
            PrecipSystem.PinnedPrecip = 0f;
            PrecipSystem.PinnedCover = 0.45f;
            var lines = new List<string>();
            var peak = PeakEye();
            string[] views = { "meadow", "forest", "canyon", "lake", "vista", "overcast" };
            for (int v = 0; v < views.Length; v++)
            {
                string name = views[v];
                for (var w = ShowHour(SlotHour, SlotMoon); w.MoveNext();) yield return null;
                bool aimed = true;
                if (v == 0) aimed = AimMeadow(cam);
                else if (v == 1) { aimed = AimBiome(cam, "temperate-forest") && AimForest(cam, "temperate-forest", 2); cam.transform.rotation = Quaternion.Euler(4f, cam.transform.eulerAngles.y, 0f); }
                else if (v == 2) aimed = AimSpikeCanyon(cam, ground, map, new List<Vector4>());
                else if (v == 3) aimed = AimLake(cam);
                else if (v == 4) { for (var w = SkyView(cam, null, lines, peak, PinnedMidday, SkyDef.FullMoon, name, false, 90f, 0.12f); w.MoveNext();) yield return null; }
                else { PrecipSystem.PinnedCover = 0.9f; for (var w = DeckView(cam, null, lines, name); w.MoveNext();) yield return null; }
                if (!aimed) { lines.Add($"budget {name}: no view"); continue; }
                if (v < 4) for (var w = Settle(240); w.MoveNext();) yield return null;
                for (int k = 0; k < 1800 && ObjectViewSystem.Pending > 0; k++) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, $"budget-{name}");
                var p = cam.transform.position;
                var baseMs = new List<double>();
                var parts = new List<string>();
                double sum = 0;
                var layers = new List<string>(string.IsNullOrEmpty(budgetOnly) ? BudgetLayers : budgetOnly.Split(','));
                if (v == 5) layers.Add("deckfog");
                foreach (var layer in layers)
                {
                    var on = new double[BudgetPairs];
                    var off = new double[BudgetPairs];
                    for (int k = 0; k < BudgetPairs; k++)
                    {
                        bool offFirst = (k & 1) == 1;
                        BudgetLayer(cam, layer, offFirst);
                        yield return null;
                        yield return null;
                        double a = BenchAt(cam, BudgetW, BudgetH);
                        BudgetLayer(cam, layer, !offFirst);
                        yield return null;
                        yield return null;
                        double b = BenchAt(cam, BudgetW, BudgetH);
                        BudgetLayer(cam, layer, false);
                        on[k] = offFirst ? b : a;
                        off[k] = offFirst ? a : b;
                        yield return null;
                    }
                    baseMs.AddRange(on);
                    System.Array.Sort(on);
                    System.Array.Sort(off);
                    double d = on[BudgetPairs / 2] - off[BudgetPairs / 2];
                    if (System.Array.IndexOf(BudgetLayers, layer) >= 0 && layer != "impostors") sum += d;
                    parts.Add($"{layer} {d:F2} (on {on[BudgetPairs / 2]:F2}, off {off[BudgetPairs / 2]:F2})");
                }
                baseMs.Sort();
                double med = baseMs[baseMs.Count / 2];
                lines.Add($"budget {name} {BudgetH}p: base {med:F2} ms ({baseMs[0]:F2}-{baseMs[baseMs.Count - 1]:F2}), deltas {string.Join(", ", parts)}, sum {sum:F2} ({100 * sum / med:F0}% of base), eye {p.x:F0},{p.y:F0},{p.z:F0}, objects pending {ObjectViewSystem.Pending}, {GrassViewSystem.Counts()}");
                GameStatus.Lines["~budget"] = string.Join("\n", lines);
                if (v == 5) PrecipSystem.PinnedCover = 0.45f;
            }
            for (var w = ShowHour(PinnedMidday); w.MoveNext();) yield return null;
            PrecipSystem.PinnedPrecip = null;
            PrecipSystem.PinnedCover = null;
            GameStatus.Lines["~budget"] = string.Join("\n", lines);
        }

        static int? budgetMask;

        static void BudgetLayer(Camera cam, string layer, bool off)
        {
            float f = off ? 1 : 0;
            switch (layer)
            {
                case "strata": Shader.SetGlobalFloat("_StabbyWallStrataOff", f); break;
                case "clouds": Shader.SetGlobalFloat(CloudsOffId, f); break;
                case "impostors": Shader.SetGlobalFloat("_StabbyImpostorOff", f); break;
                case "grass": GrassViewSystem.Paused = off; break;
                case "water": Shader.SetGlobalFloat("_StabbyWaterOff", f); break;
                case "deckfog": CloudMap.DeckFogOff = off; break;
                case "wind": Shader.SetGlobalFloat("_StabbyFoliageWindOff", f); break;
                case "limb": Shader.SetGlobalFloat("_StabbyFoliageLimbOff", f); break;
                case "foliageshadow": Shader.SetGlobalFloat("_StabbyFoliageShadowOff", f); break;
                case "shadowclip": Shader.SetGlobalFloat("_StabbyFoliageShadowClipOff", f); break;
                case "smallshadow": DetailView.SmallShadowRadius = off ? 1f : 0f; break;
                case "impearly": DetailView.ImpostorScale = off ? 2f : 1f; break;
                case "foliage":
                    if (off && budgetMask == null) { budgetMask = cam.cullingMask; cam.cullingMask = cam.cullingMask & ~(1 << ObjectViewSystem.FoliageLayer); }
                    if (!off && budgetMask != null) { cam.cullingMask = budgetMask.Value; budgetMask = null; }
                    Shader.SetGlobalFloat("_StabbyFoliageOff", f);
                    break;
            }
        }
    }
}
