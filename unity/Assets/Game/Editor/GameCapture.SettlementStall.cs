using System.Collections.Generic;
using System.Linq;
using Unity.Collections;
using Unity.Entities;
using Unity.Rendering;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static readonly string[] StallProbes = { "objects", "foliage", "terrain", "grass", "water", "clouds", "impostors", "lightbudget", "lights", "lightshadows", "shadows", "castall", "post", "sky", "copies", "hdr" };
        static readonly string[] StallFrameProbes = { "objects", "lightbudget", "castall", "grass" };
        static NativeArray<Entity> stallHidden;

        static string[] StallProbeList()
        {
            string s = System.Environment.GetEnvironmentVariable("STABBY_STALL_PROBES");
            if (string.IsNullOrEmpty(s)) return null;
            return s == "all" ? StallProbes : s.Split(',');
        }

        static bool DensityViewWanted(string name)
        {
            string s = System.Environment.GetEnvironmentVariable("STABBY_DENSITY_VIEWS");
            return string.IsNullOrEmpty(s) || System.Array.IndexOf(s.Split(','), name) >= 0;
        }

        static string StallLights()
        {
            int on = 0, shadowed = 0;
            foreach (var l in Object.FindObjectsByType<Light>())
            {
                if (!l.enabled || l.type == LightType.Directional) continue;
                on++;
                if (l.shadows != LightShadows.None) shadowed++;
            }
            return $"lights {on} (shadowed {shadowed})";
        }

        static void StallLayer(Unity.Entities.World view, Camera cam, string layer, bool off)
        {
            switch (layer)
            {
                case "objects":
                    {
                        var em = view.EntityManager;
                        if (off && !stallHidden.IsCreated)
                        {
                            var q = em.CreateEntityQuery(new EntityQueryDesc { All = new[] { ComponentType.ReadOnly<MaterialMeshInfo>() }, None = new[] { ComponentType.ReadOnly<DisableRendering>() } });
                            stallHidden = q.ToEntityArray(Allocator.Persistent);
                            em.AddComponent<DisableRendering>(stallHidden);
                        }
                        if (!off && stallHidden.IsCreated)
                        {
                            em.RemoveComponent<DisableRendering>(stallHidden);
                            stallHidden.Dispose();
                        }
                        break;
                    }
                case "lightbudget":
                    {
                        var q = view.EntityManager.CreateEntityQuery(typeof(LightBudgetState));
                        if (q.CalculateEntityCount() != 1) break;
                        var s = q.GetSingleton<LightBudgetState>();
                        s.Hidden = off;
                        q.SetSingleton(s);
                        break;
                    }
                case "lightshadows":
                case "lights":
                    if (!off) break;
                    foreach (var l in Object.FindObjectsByType<Light>())
                    {
                        if (l.type == LightType.Directional) continue;
                        if (layer == "lights") l.enabled = false;
                        else l.shadows = LightShadows.None;
                    }
                    break;
                default:
                    BudgetLayer(cam, layer, off);
                    break;
            }
        }

        static System.Collections.IEnumerator StallProbe(Camera cam, Unity.Entities.World view, string name, string density, List<string> lines)
        {
            var probes = StallProbeList();
            var rounds = new List<(double total, double render, double read)>();
            for (int k = 0; k < 7; k++) { rounds.Add(BenchSplit(cam, DensityW, DensityH)); yield return null; }
            var lp = view.GetExistingSystemManaged<LightPresenterSystem>();
            lines.Add($"stall {name} x{density}: base gpu wait {string.Join(" ", rounds.Select(r => r.read.ToString("F1")))} ms, submit {rounds.Select(r => r.render).OrderBy(x => x).ElementAt(3):F2} ms, {StallLights()}, presenter real {lp?.Real} shadowed {lp?.Shadowed} glows {lp?.Glows}");
            GameStatus.Lines["~stall"] = string.Join("\n", lines);
            foreach (var layer in probes)
            {
                bool frames = System.Array.IndexOf(StallFrameProbes, layer) >= 0;
                var on = new List<double>();
                var off = new List<double>();
                var onW = new List<double>();
                var offW = new List<double>();
                string extra = "";
                for (int k = 0; k < 3; k++)
                {
                    for (int pass = 0; pass < 2; pass++)
                    {
                        bool isOff = (pass == 0) == ((k & 1) == 1);
                        StallLayer(view, cam, layer, isOff);
                        if (frames) for (int f = 0; f < 10; f++) yield return null;
                        if (isOff && k == 0) extra = StallLights();
                        var r = BenchSplit(cam, DensityW, DensityH);
                        (isOff ? off : on).Add(r.total);
                        (isOff ? offW : onW).Add(r.read);
                        yield return null;
                    }
                    StallLayer(view, cam, layer, false);
                    if (frames) for (int f = 0; f < 10; f++) yield return null;
                }
                double Med(List<double> xs) => xs.OrderBy(x => x).ElementAt(xs.Count / 2);
                lines.Add($"stall {name} x{density} {layer}: render on {Med(on):F2} off {Med(off):F2} delta {Med(on) - Med(off):F2} ms; gpu wait on {Med(onW):F2} off {Med(offW):F2} (off runs {string.Join(" ", offW.Select(x => x.ToString("F1")))}, on runs {string.Join(" ", onW.Select(x => x.ToString("F1")))}){(layer.StartsWith("light") ? ", off state " + extra : "")}");
                GameStatus.Lines["~stall"] = string.Join("\n", lines);
            }
        }
    }
}
