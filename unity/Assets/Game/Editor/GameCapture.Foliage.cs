using System.Collections.Generic;
using System.IO;
using System.Linq;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        static System.Collections.IEnumerator FoliageTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            cam.fieldOfView = 60f;
            for (var w = ShowHour(SlotHour, SlotMoon); w.MoveNext();) yield return null;
            if (variantOnly == "switch") { for (var w = FoliageSwitch(cam, dir); w.MoveNext();) yield return null; yield break; }
            string tag = string.IsNullOrEmpty(variantOnly) ? "after" : variantOnly;
            string[] names = { "forest-near", "meadow-near", "forest-mid", "meadow-mid" };
            string viewsPath = Path.Combine(dir, "foliage-views.txt");
            var saved = File.Exists(viewsPath) ? File.ReadAllLines(viewsPath) : null;
            var lines = new List<string>();
            for (int v = 0; v < names.Length; v++)
            {
                bool forest = v % 2 == 0, mid = v >= 2;
                Vector3 eye, target;
                if (saved != null && saved.Length > v)
                {
                    var f = saved[v].Split(' ').Select(s => float.Parse(s, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
                    eye = new Vector3(f[0], f[1], f[2]);
                    target = new Vector3(f[3], f[4], f[5]);
                }
                else
                {
                    bool aimed = forest ? (AimBiome(cam, "temperate-rain") && AimForest(cam, "temperate-rain", 1)) || (AimBiome(cam, "temperate-forest") && AimForest(cam, "temperate-forest", 1)) : AimBiome(cam, "steppe") || AimBiome(cam, "shrubland");
                    if (!aimed || !FoliageSubject(cam.transform.position, forest ? new[] { "fern" } : new[] { "wildflowers-yellow", "wildflowers-white", "wildflowers-violet" }, mid ? 12f : 3f, forest, out target))
                    {
                        GameStatus.Lines["~foliage " + names[v]] = $"foliage {names[v]}: no view";
                        lines.Add("0 0 0 0 0 1");
                        continue;
                    }
                    eye = target + new Vector3(-0.77f, mid ? 0.25f : 0.2f, -0.64f) * (mid ? 28f : 6f);
                    float open = float.MinValue;
                    for (int a = 0; a < 16; a++)
                    {
                        var d = Quaternion.Euler(0, a * 22.5f, 0) * new Vector3(-0.77f, 0f, -0.64f);
                        var e = target + d * (mid ? 28f : 6f);
                        e.y = Mathf.Max(target.y + (mid ? 7f : 1.3f), GroundHeight(e.x, e.z) + (mid ? 5f : 1.2f));
                        if (!FoliageClear(e, target)) continue;
                        float score = mid ? FoliageOpen(e, target) : 0f;
                        if (score > open) { open = score; eye = e; }
                        if (!mid) break;
                    }
                }
                lines.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} {1} {2} {3} {4} {5}", eye.x, eye.y, eye.z, target.x, target.y, target.z));
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                for (var w = Settle(240); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, $"foliage-{names[v]}-{tag}");
                var gpu = new List<double>();
                for (int k = 0; k < 3; k++) gpu.Add(BenchAt(cam, 3840, 2160));
                gpu.Sort();
                GameStatus.Lines["~foliage " + names[v]] = $"foliage {names[v]}: eye {eye.x:F0},{eye.y:F0},{eye.z:F0}; 4k render {gpu[1]:F2} ms (min {gpu[0]:F2}); {FoliageAround(target, 15f)}";
            }
            if (saved == null) File.WriteAllLines(viewsPath, lines);
        }

        static System.Collections.IEnumerator FoliageSwitch(Camera cam, string dir)
        {
            string[] ids = { "wildflowers-yellow", "wildflowers-white", "wildflowers-violet" };
            if (!(AimBiome(cam, "steppe") || AimBiome(cam, "shrubland")) || !FoliageSubject(cam.transform.position, ids, 3f, false, out var target)) throw new System.InvalidOperationException("foliage switch: no flowers");
            var field = FoliageField(out float span);
            var root = target - new Vector3(0, 0.3f, 0);
            float size = 0f;
            foreach (var o in field.ChunkWithFine((int)(root.x / span), (int)(root.z / span)))
                if (new Vector3(o.X - root.x, o.Y - root.y, o.Z - root.z).sqrMagnitude < 1e-4f && ids.Contains(field.Library.Objects[o.Def].Id)) size = field.Library.Objects[o.Def].Parts[0].Longest * o.Size;
            var kind = field.Library.Kinds.Find(k => k.Id == "undergrowth");
            var defs = Enumerable.Range(0, field.Library.Objects.Count).Where(i => field.Library.Objects[i].Kind == kind.Id).ToArray();
            float ppm = Detail.PixelsPerMetreAt(cam.fieldOfView);
            var toEye = new Vector3(-0.77f, 0.35f, -0.64f).normalized;
            Vector3 Eye(float px) => root + toEye * (size * ppm / px);
            Shader.SetGlobalFloat("_StabbyFoliageWindOff", 1f);
            foreach (bool blend in new[] { false, true })
            {
                Shot(cam, null, "drain");
                SetThin(defs, blend ? new Unity.Mathematics.float2(kind.ThinPixels[0], kind.ThinPixels[1]) : 0);
                for (int tier = 0; tier < 2; tier++)
                {
                    float at = kind.LodPixels[tier], from = kind.ThinPixels[tier];
                    var steps = new (string Name, float Start, float Px)[] { ("1-before", from * 1.6f, from * 1.05f), ("2-during", from * 1.6f, (from + at) * 0.5f), ("3-last", from * 1.6f, at * 0.92f), ("4-first", at * 0.5f, at * 0.92f) };
                    foreach (var step in steps)
                    {
                        foreach (float px in new[] { 6f, step.Start, step.Px })
                        {
                            var eye = Eye(px);
                            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(target - eye));
                            for (var w = Settle(px == step.Px ? 120 : 40); w.MoveNext();) yield return null;
                        }
                        Shot(cam, null, "warmup");
                        Shot(cam, dir, $"flower-{(blend ? "new" : "main")}-tier{tier}-{step.Name}", ShotLines * 32 / 9, ShotLines * 2);
                    }
                }
            }
            Shader.SetGlobalFloat("_StabbyFoliageWindOff", 0f);
            GameStatus.Lines["~foliage switch"] = $"foliage switch: flower {root.x:F1},{root.y:F1},{root.z:F1} size {size:F2} m, {kind.LodPixels[0]} px at {size * ppm / kind.LodPixels[0]:F1} m, {kind.LodPixels[1]} px at {size * ppm / kind.LodPixels[1]:F1} m; {FoliageAround(target, 3f)}";
        }

        static unsafe void SetThin(int[] defs, Unity.Mathematics.float2 thin)
        {
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                w.EntityManager.CompleteAllTrackedJobs();
                using var query = w.EntityManager.CreateEntityQuery(typeof(ObjectLodTables));
                var at = (ObjectDefLod*)Unity.Collections.LowLevel.Unsafe.NativeArrayUnsafeUtility.GetUnsafeBufferPointerWithoutChecks(query.GetSingleton<ObjectLodTables>().Defs);
                foreach (int d in defs) at[d].Thin = thin;
            }
        }

        static bool FoliageClear(Vector3 eye, Vector3 target)
        {
            for (int k = 1; k < 16; k++)
            {
                var p = Vector3.Lerp(eye, target, k / 16f);
                if (GroundHeight(p.x, p.z) > p.y - 0.2f) return false;
            }
            return eye.y - target.y < 12f;
        }

        static float FoliageOpen(Vector3 eye, Vector3 target)
        {
            var dir = target - eye;
            float worst = float.MaxValue;
            for (int k = 2; k <= 8; k++)
            {
                var p = eye + dir * k;
                worst = Mathf.Min(worst, p.y - GroundHeight(p.x, p.z));
            }
            return worst;
        }

        static ObjectField FoliageField(out float span)
        {
            span = 0f;
            foreach (var w in Unity.Entities.World.All)
            {
                var field = w.Name == GameSettings.ViewClient ? w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field : null;
                if (field == null) continue;
                span = field.ChunkMeters;
                return field;
            }
            return null;
        }

        static bool FoliageSubject(Vector3 home, string[] ids, float flatM, bool shaded, out Vector3 target)
        {
            target = default;
            var field = FoliageField(out float span);
            if (field == null) return false;
            var defs = new HashSet<int>(ids.Select(id => field.Library.Objects.FindIndex(o => o.Id == id)).Where(i => i >= 0));
            var trees = new HashSet<int>(Enumerable.Range(0, field.Library.Objects.Count).Where(i => field.Library.Objects[i].Parts.Exists(p => p.Shape == ObjectPart.Broadleaf || p.Shape == ObjectPart.Conifer)));
            var near = new List<ObjectInstance>();
            var shade = new List<ObjectInstance>();
            int n = field.ChunksAcross;
            for (int cz = 0; cz < n; cz++)
                for (int cx = 0; cx < n; cx++)
                {
                    if (Mathf.Abs((cx + 0.5f) * span - home.x) > span * 2.5f || Mathf.Abs((cz + 0.5f) * span - home.z) > span * 2.5f) continue;
                    foreach (var o in field.ChunkWithFine(cx, cz)) { if (defs.Contains(o.Def)) near.Add(o); else if (shaded && trees.Contains(o.Def)) shade.Add(o); }
                }
            if (near.Count == 0) return false;
            var cells = new Dictionary<long, int>();
            long Cell(float x, float z) => ((long)Mathf.FloorToInt(x / 5f) << 32) ^ (uint)Mathf.FloorToInt(z / 5f);
            foreach (var o in near) { long c = Cell(o.X, o.Z); cells.TryGetValue(c, out int k); cells[c] = k + 1; }
            float best = float.MaxValue;
            bool found = false;
            foreach (var o in near)
            {
                int canopy = 0;
                if (shaded) foreach (var t in shade) if ((t.X - o.X) * (t.X - o.X) + (t.Z - o.Z) * (t.Z - o.Z) < 144f) canopy++;
                if (shaded && canopy < 3) continue;
                if (Mathf.Abs(GroundHeight(o.X + flatM, o.Z) - GroundHeight(o.X - flatM, o.Z)) + Mathf.Abs(GroundHeight(o.X, o.Z + flatM) - GroundHeight(o.X, o.Z - flatM)) > 0.5f * flatM) continue;
                float score = new Vector2(o.X - home.x, o.Z - home.z).magnitude * 0.02f - Mathf.Min(cells[Cell(o.X, o.Z)], 30) - Mathf.Min(canopy, 8);
                if (score < best) { best = score; found = true; target = new Vector3(o.X, o.Y + 0.3f, o.Z); }
            }
            return found;
        }

        static string FoliageAround(Vector3 p, float radius)
        {
            var field = FoliageField(out float span);
            if (field == null) return "no field";
            var counts = new Dictionary<string, int>();
            int n = field.ChunksAcross;
            for (int cz = 0; cz < n; cz++)
                for (int cx = 0; cx < n; cx++)
                {
                    if (Mathf.Abs((cx + 0.5f) * span - p.x) > span || Mathf.Abs((cz + 0.5f) * span - p.z) > span) continue;
                    foreach (var o in field.ChunkWithFine(cx, cz))
                    {
                        if (new Vector2(o.X - p.x, o.Z - p.z).magnitude > radius) continue;
                        string id = field.Library.Objects[o.Def].Id;
                        counts.TryGetValue(id, out int k);
                        counts[id] = k + 1;
                    }
                }
            return string.Join(", ", counts.OrderByDescending(kv => kv.Value).Select(kv => kv.Key + " " + kv.Value));
        }
    }
}
