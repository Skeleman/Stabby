using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const float FarTreesStepM = 160f, FarTreesEyeUp = 25f, FarTreesLookM = 1800f, FarTreesCellM = 80f, FarTreesSkylineM = 3500f;

        static System.Collections.IEnumerator FarTreesTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            GeneratedWorld map = null;
            for (int wait = 0; wait < 3600 && (map == null || !FarTreeSystem.Ready); wait++)
            {
                foreach (var w in Unity.Entities.World.All)
                    if (w.Name == GameSettings.ViewClient) map = w.GetExistingSystemManaged<ClientMapSystem>()?.Map;
                yield return null;
            }
            if (map == null || !FarTreeSystem.Ready) { GameStatus.Lines["~fartrees"] = GameStatus.Failure = "fartrees: far tree system never started"; yield break; }
            var field = FarTreeSystem.Field;
            int n = map.Config.Size;
            float cm = map.Config.CellMeters, worldM = n * cm;
            float H(float x, float z)
            {
                int cx = Mathf.Clamp((int)(x / cm), 0, n - 1), cz = Mathf.Clamp((int)(z / cm), 0, n - 1);
                return map.Sea[cz * n + cx] ? -1f : map.Height[cz * n + cx];
            }
            int across = field.ChunksAcross, gridN = Mathf.CeilToInt(worldM / FarTreesCellM);
            var density = new int[gridN * gridN];
            var grid = Task.Run(() =>
            {
                Parallel.For(0, across * across, c =>
                {
                    foreach (var o in field.Stored(c % across, c / across))
                    {
                        if (!FarTreeSystem.IsTree(o.Def)) continue;
                        int gx = Mathf.Clamp((int)(o.X / FarTreesCellM), 0, gridN - 1), gz = Mathf.Clamp((int)(o.Z / FarTreesCellM), 0, gridN - 1);
                        System.Threading.Interlocked.Increment(ref density[gz * gridN + gx]);
                    }
                });
            });
            while (!grid.IsCompleted) yield return null;
            int Dense(float x, float z)
            {
                int gx = (int)(x / FarTreesCellM), gz = (int)(z / FarTreesCellM);
                return gx < 0 || gz < 0 || gx >= gridN || gz >= gridN ? 0 : density[gz * gridN + gx];
            }
            bool Forest(float x, float z) => Dense(x, z) >= 8;
            var poses = new List<(string name, Vector3 eye, Vector3 aim)>();
            var env = Environment.GetEnvironmentVariable("STABBY_FARTREES_POSES");
            if (!string.IsNullOrEmpty(env))
            {
                var names = new[] { "fartrees-summit", "fartrees-forest", "fartrees-skyline" };
                var parts = env.Split(';');
                for (int i = 0; i < parts.Length && i < names.Length; i++)
                {
                    var v = Array.ConvertAll(parts[i].Split(','), s => float.Parse(s, CultureInfo.InvariantCulture));
                    poses.Add((names[i], new Vector3(v[0], v[1], v[2]), new Vector3(v[3], v[4], v[5])));
                }
            }
            else
            {
                (Vector3 eye, Vector3 aim) best = default, wide = default, sky = default;
                float bestScore = 0, wideScore = 0, skyScore = 0;
                for (float z = 2000f; z < worldM - 2000f; z += FarTreesStepM)
                    for (float x = 2000f; x < worldM - 2000f; x += FarTreesStepM)
                    {
                        float h = H(x, z);
                        if (h <= 0) continue;
                        float ring = 0;
                        for (int a = 0; a < 8; a++) ring += Mathf.Max(0, H(x + 1500f * Mathf.Cos(a * 0.785398f), z + 1500f * Mathf.Sin(a * 0.785398f)));
                        float rise = h - ring / 8;
                        for (int a = 0; a < 16; a++)
                        {
                            float ca = Mathf.Cos(a * 0.392699f), sa = Mathf.Sin(a * 0.392699f);
                            int forest = 0, below = 0;
                            for (float r = 500f; r <= 3000f; r += 250f)
                            {
                                float px = x + ca * r, pz = z + sa * r;
                                if (!Forest(px, pz)) continue;
                                forest++;
                                if (H(px, pz) < h - 40f) below++;
                            }
                            var eye = new Vector3(x, h + FarTreesEyeUp, z);
                            var at = new Vector3(x + ca * FarTreesLookM, H(x + ca * FarTreesLookM, z + sa * FarTreesLookM), z + sa * FarTreesLookM);
                            float score = below * Mathf.Clamp(rise, 0, 400f);
                            if (score > bestScore) { bestScore = score; best = (eye, at); }
                            float flat = forest * (Forest(x, z) ? 1 : 0) / (1 + Mathf.Abs(rise) * 0.05f);
                            if (flat > wideScore) { wideScore = flat; wide = (new Vector3(x, h + 60f, z), at + Vector3.up * 20f); }
                            float ex = x - ca * FarTreesSkylineM, ez = z - sa * FarTreesSkylineM, eh = H(ex, ez);
                            float lift = Forest(x, z) && eh > 0 ? Mathf.Min(h - eh, 300f) * Mathf.Clamp(rise, 0, 200f) : 0;
                            if (lift > skyScore) { skyScore = lift; sky = (new Vector3(ex, eh + 2f, ez), new Vector3(x, h, z)); }
                        }
                    }
                if (bestScore <= 0 || wideScore <= 0) { GameStatus.Lines["~fartrees"] = GameStatus.Failure = "fartrees: no forested summit or forest plain"; yield break; }
                poses.Add(("fartrees-summit", best.eye, best.aim));
                poses.Add(("fartrees-forest", wide.eye, wide.aim));
                if (skyScore > 0) poses.Add(("fartrees-skyline", sky.eye, sky.aim));
            }
            (Vector3 edge, Vector3 dir) aerial = default;
            int edgeScore = 0;
            for (int gz = 30; gz < gridN - 30; gz += 3)
                for (int gx = 30; gx < gridN - 30; gx += 3)
                {
                    int here = density[gz * gridN + gx];
                    if (here < 12) continue;
                    for (int a = 0; a < 8; a++)
                    {
                        float ca = Mathf.Cos(a * 0.785398f), sa = Mathf.Sin(a * 0.785398f);
                        int open = 0, wood = 0;
                        for (int r = 2; r <= 6; r++)
                        {
                            if (Dense((gx + 0.5f + ca * r) * FarTreesCellM, (gz + 0.5f + sa * r) * FarTreesCellM) == 0) open++;
                            if (Dense((gx + 0.5f - ca * r) * FarTreesCellM, (gz + 0.5f - sa * r) * FarTreesCellM) >= 8) wood++;
                        }
                        float x = (gx + 0.5f) * FarTreesCellM, z = (gz + 0.5f) * FarTreesCellM;
                        if (H(x, z) <= 0 || open < 4 || wood < 5) continue;
                        int s = here + open * 4 + wood * 4;
                        if (s > edgeScore) { edgeScore = s; aerial = (new Vector3(x, H(x, z), z), new Vector3(-sa, 0, ca)); }
                    }
                }
            if (edgeScore > 0)
            {
                var eye = aerial.edge - aerial.dir * 900f + Vector3.up * 320f;
                eye.y = Mathf.Max(eye.y, H(eye.x, eye.z) + 120f);
                poses.Add(("fartrees-aerial", eye, aerial.edge));
            }
            cam.fieldOfView = 60f;
            for (var w = ShowHour(TreesHour, TreesMoon); w.MoveNext();) yield return null;
            var notes = new List<string>();
            foreach (var (name, eye0, aim) in poses)
            {
                var fwd = (aim - eye0).normalized;
                var warm = eye0 - new Vector3(fwd.x, 0, fwd.z).normalized * 400f + Vector3.right * 150f;
                warm.y = Mathf.Max(eye0.y, H(warm.x, warm.z) + FarTreesEyeUp);
                cam.transform.SetPositionAndRotation(warm, Quaternion.LookRotation(aim - warm));
                for (var w = Settle(120); w.MoveNext();) yield return null;
                cam.transform.SetPositionAndRotation(eye0, Quaternion.LookRotation(aim - eye0));
                int frames = 0;
                for (var w = Settle(300); w.MoveNext();) { frames++; yield return null; }
                for (int wait = 0; wait < 1800 && !FarTreeSystem.Settled; wait++) { frames++; yield return null; }
                var ms = new double[2];
                for (int k = 0; k < 4; k++)
                {
                    FarTreeSystem.Paused = (k & 1) == 0;
                    ms[k & 1] += BenchAt(cam, 3840, 2160) / 2;
                }
                FarTreeSystem.Paused = true;
                Shot(cam, null, "warmup");
                Shot(cam, dir, name + "-before");
                FarTreeSystem.Paused = false;
                Shot(cam, null, "warmup");
                Shot(cam, dir, name + "-after");
                FarTreeSystem.FullGround = true;
                Shot(cam, null, "warmup");
                Shot(cam, dir, name + "-fullground");
                FarTreeSystem.FullGround = false;
                notes.Add(string.Format(CultureInfo.InvariantCulture, "{0} eye {1:F0},{2:F0},{3:F0} aim {4:F0},{5:F0},{6:F0} settled {7} after {8} frames: 2160p {9:F2} ms off, {10:F2} ms on; {11}; {12}",
                    name, eye0.x, eye0.y, eye0.z, aim.x, aim.y, aim.z, FarTreeSystem.Settled, frames, ms[0], ms[1], FarTreeSystem.Counts(), FarTreeSystem.Stats()));
            }
            notes.Add(FarTreesHeightError(field, cm));
            GameStatus.Lines["~fartrees"] = "fartrees: " + string.Join(" | ", notes);
        }

        static string FarTreesHeightError(ObjectField field, float cm)
        {
            var uv = Shader.GetGlobalVector("_StabbyFieldUV");
            if (uv.y <= 0) return "height error: no field";
            float res = 0.5f / uv.y, texel = 1f / (uv.x * res);
            float chunkM = field.ChunkMeters, step = chunkM / FarTreeSystem.Steps, slopeStep = cm * 0.5f;
            int across = field.ChunksAcross;
            var errors = new List<float>();
            for (int c = 0; c < across * across && errors.Count < 600; c += 7)
            {
                int cx = c % across, cz = c / across;
                float x0 = cx * chunkM, z0 = cz * chunkM;
                foreach (var o in field.Stored(cx, cz))
                {
                    if (!FarTreeSystem.IsTree(o.Def)) continue;
                    float gx = field.GroundAt(o.X + slopeStep, o.Z) - field.GroundAt(o.X - slopeStep, o.Z);
                    float gz = field.GroundAt(o.X, o.Z + slopeStep) - field.GroundAt(o.X, o.Z - slopeStep);
                    if (Mathf.Sqrt(gx * gx + gz * gz) / (2 * slopeStep) < 0.25f) continue;
                    float qx = x0 + Mathf.Clamp(Mathf.Round((o.X - x0) / step), 0, FarTreeSystem.Steps - 1) * step;
                    float qz = z0 + Mathf.Clamp(Mathf.Round((o.Z - z0) / step), 0, FarTreeSystem.Steps - 1) * step;
                    float u = qx / texel, v = qz / texel;
                    int i = Mathf.FloorToInt(u), k = Mathf.FloorToInt(v);
                    float fu = u - i, fv = v - k;
                    float b00 = field.GroundAt(i * texel, k * texel), b10 = field.GroundAt((i + 1) * texel, k * texel);
                    float b01 = field.GroundAt(i * texel, (k + 1) * texel), b11 = field.GroundAt((i + 1) * texel, (k + 1) * texel);
                    float bed = Mathf.Lerp(Mathf.Lerp(b00, b10, fu), Mathf.Lerp(b01, b11, fu), fv);
                    errors.Add(Mathf.Abs(bed - field.GroundAt(o.X, o.Z)));
                    if (errors.Count % 8 == 0) break;
                }
            }
            if (errors.Count == 0) return "height error: no sloped trees";
            errors.Sort();
            return string.Format(CultureInfo.InvariantCulture, "trunk base vs ground over {0} sloped trees (texel {1:F2} m): max {2:F3} m, p95 {3:F3} m, median {4:F3} m",
                errors.Count, texel, errors[errors.Count - 1], errors[(int)(errors.Count * 0.95f)], errors[errors.Count / 2]);
        }
    }
}
