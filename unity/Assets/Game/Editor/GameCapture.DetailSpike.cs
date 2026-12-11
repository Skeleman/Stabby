using System.Collections.Generic;
using Stabby.Viewer;
using Stabby.World;
using Unity.Mathematics;
using Unity.Profiling;
using UnityEngine;
using UnityEngine.Rendering;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const int SpikeW = 3840, SpikeH = 2160, SpikeSlabCount = 30, SpikeChain = 8;

        static System.Collections.IEnumerator DetailSpikeTour(Camera cam, string dir)
        {
            GameStatus.HoldCamera = true;
            ObjectLibrary lib = null;
            GeneratedWorld map = null;
            Ground ground = default;
            foreach (var w in Unity.Entities.World.All)
            {
                if (w.Name != GameSettings.ViewClient) continue;
                lib = w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Library;
                map = w.GetExistingSystemManaged<ClientMapSystem>()?.Map;
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (q.CalculateEntityCount() == 1) ground = q.GetSingleton<Ground>();
            }
            if (lib == null || map == null || !ground.Blob.IsCreated) { GameStatus.Lines["~spike"] = GameStatus.Failure = "spike: no library, map or ground"; yield break; }
            cam.fieldOfView = 60f;
            for (var w = ShowHour(SlotHour, SlotMoon); w.MoveNext();) yield return null;
            var recs = new List<ProfilerRecorder>
            {
                ProfilerRecorder.StartNew(ProfilerCategory.Memory, "Gfx Used Memory"),
                ProfilerRecorder.StartNew(ProfilerCategory.Memory, "System Used Memory")
            };
            string tag = "base";
            var grass = lib.Foliage.Grass;
            var line = new string[1];
            if (variantOnly == "grass")
            {
                for (var g = GrassBench(cam, dir, grass, recs, line); g.MoveNext();) yield return null;
                foreach (var r in recs) r.Dispose();
                yield break;
            }
            for (int v = 0; v < 3; v++)
            {
                string name = v == 0 ? "meadow" : v == 1 ? "forest" : "canyon";
                var spots = new List<Vector4>();
                bool aimed = v == 0 ? AimMeadow(cam) : v == 1 ? AimBiome(cam, "temperate-forest") && AimForest(cam, "temperate-forest", 1) : AimSpikeCanyon(cam, ground, map, spots);
                if (!aimed) { GameStatus.Lines[$"~spike {name}"] = $"spike {name}: no view"; continue; }
                for (var w = Settle(240); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, dir, $"spike-{name}-{tag}");
                for (var m = SpikeMeasure(cam, recs, tag, line); m.MoveNext();) yield return null;
                string report = line[0];
                int mask = cam.cullingMask;
                cam.cullingMask = mask & ~(1 << ObjectViewSystem.FoliageLayer);
                Shader.SetGlobalFloat("_StabbyFoliageOff", 1);
                for (var m = SpikeMeasure(cam, recs, "foliage culled", line); m.MoveNext();) yield return null;
                cam.cullingMask = mask;
                Shader.SetGlobalFloat("_StabbyFoliageOff", 0);
                report += " | " + line[0];
                float perM2 = grass.PerM2;
                grass.PerM2 = 2f * perM2;
                GrassViewSystem.Rescatter = true;
                Shot(cam, null, "warmup");
                GrassViewSystem.Rescatter = false;
                for (var m = SpikeMeasure(cam, recs, "grass2x", line); m.MoveNext();) yield return null;
                report += " | " + line[0];
                grass.PerM2 = perM2;
                GrassViewSystem.Rescatter = true;
                Shot(cam, null, "warmup");
                GrassViewSystem.Rescatter = false;
                if (v == 2)
                {
                    var root = SpikeSlabs(lib, spots, out int tris);
                    for (var w = Settle(30); w.MoveNext();) yield return null;
                    Shot(cam, null, "warmup");
                    Shot(cam, dir, $"spike-canyon-slabs-{tag}");
                    for (var m = SpikeMeasure(cam, recs, $"slabs ({tris} tris each)", line); m.MoveNext();) yield return null;
                    report += " | " + line[0];
                    Object.DestroyImmediate(root);
                }
                GameStatus.Lines[$"~spike {name}"] = $"spike {name}: " + report;
            }
            foreach (var r in recs) r.Dispose();
        }

        static System.Collections.IEnumerator SpikeMeasure(Camera cam, List<ProfilerRecorder> recs, string label, string[] into)
        {
            var ms = new double[3];
            for (int k = 0; k < 3; k++) ms[k] = BenchAt(cam, SpikeW, SpikeH);
            System.Array.Sort(ms);
            string blades = GrassViewSystem.Counts();
            yield return null;
            into[0] = $"{label} {SpikeH}p {ms[1]:F2} ms ({ms[0]:F2}-{ms[2]:F2}), gfx {recs[0].LastValue >> 20} MB, sys {recs[1].LastValue >> 20} MB, {blades}";
        }

        static System.Collections.IEnumerator GrassBench(Camera cam, string dir, GrassDef grass, List<ProfilerRecorder> recs, string[] line)
        {
            for (int k = -2; k < 8; k++)
            {
                bool aimed = k == -2 ? AimMeadow(cam) : k == -1 ? CloseUp(cam, 1) : AimGrass(cam, k);
                if (!aimed) { GameStatus.Lines[$"~grass probe {k}"] = $"grass probe {k}: no view"; if (k >= 0) break; continue; }
                for (var w = Settle(120); w.MoveNext();) yield return null;
                Shot(cam, null, "warmup");
                Shot(cam, null, "warmup");
                var p = cam.transform.position;
                int blades = BladeTotal();
                GameStatus.Lines[$"~grass probe {k}"] = $"grass probe {(k == -2 ? "old meadow aim" : k == -1 ? "grass close-up" : "flat grass " + k)}: eye {p.x:F0},{p.y:F0},{p.z:F0}, {p.y - GroundHeight(p.x, p.z):F1} m above ground, coat tex {(Shader.GetGlobalTexture("_StabbyCoat") != null ? "set" : "missing")}, {GrassViewSystem.Counts()}";
                if (k >= 0 && blades > 20000) break;
            }
            if (BladeTotal() == 0) { GameStatus.Lines["~grass bench"] = GameStatus.Failure = "grass bench: no view drew blades"; yield break; }
            for (var w = Settle(120); w.MoveNext();) yield return null;
            float perM2 = grass.PerM2, clump = grass.Clump;
            string[] names = { "base", "2x", "clumps", "2x-clumps" };
            for (int v = 0; v < names.Length; v++)
            {
                grass.PerM2 = v % 2 == 1 ? 2f * perM2 : perM2;
                grass.Clump = v >= 2 ? 1f : 0f;
                GrassViewSystem.Rescatter = true;
                Shot(cam, null, "warmup");
                GrassViewSystem.Rescatter = false;
                Shot(cam, null, "warmup");
                Shot(cam, dir, $"grass-{names[v]}");
                for (var m = SpikeMeasure(cam, recs, names[v], line); m.MoveNext();) yield return null;
                GameStatus.Lines[$"~grass bench {v}"] = $"grass bench {line[0]}";
            }
            grass.PerM2 = perM2;
            grass.Clump = clump;
            GrassViewSystem.Rescatter = true;
            Shot(cam, null, "warmup");
            GrassViewSystem.Rescatter = false;
        }

        static int BladeTotal()
        {
            var s = GrassViewSystem.Counts();
            const string at = "grass blades ";
            if (!s.StartsWith(at)) return 0;
            int e = s.IndexOf(' ', at.Length);
            return int.TryParse(s.Substring(at.Length, e - at.Length), out int t) ? t : 0;
        }

        static bool AimGrass(Camera cam, int k)
        {
            foreach (var w in Unity.Entities.World.All)
            {
                var sys = w.GetExistingSystemManaged<ClientMapSystem>();
                var map = sys?.Map;
                var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                if (map == null || map.Biome == null || sys.Materials?.Surface == null || q.CalculateEntityCount() != 1) continue;
                var ground = q.GetSingleton<Ground>();
                int n = map.Config.Size;
                float cm = map.Config.CellMeters;
                var cands = new List<(float d, int i)>();
                for (int z = 8; z < n - 8; z += 4)
                    for (int x = 8; x < n - 8; x += 4)
                    {
                        int i = z * n + x;
                        if (map.Sea[i] || map.Water.LakeId[i] >= 0 || map.Biome[i] < 0 || map.HeightOf(i) < 3 || sys.Materials.Surface.CoatOf(map.BiomeIds[map.Biome[i]]) != 0) continue;
                        if (Mathf.Abs(map.HeightOf(i + 4) - map.HeightOf(i - 4)) > 0.4f * cm || Mathf.Abs(map.HeightOf(i + 4 * n) - map.HeightOf(i - 4 * n)) > 0.4f * cm) continue;
                        cands.Add(((new Vector2(x * cm, z * cm) - new Vector2(home.x, home.z)).sqrMagnitude, i));
                    }
                cands.Sort((a, b) => a.d.CompareTo(b.d));
                var picks = new List<Vector2>();
                foreach (var c in cands)
                {
                    var p = new Vector2(c.i % n * cm, c.i / n * cm);
                    bool near = false;
                    foreach (var o in picks) near |= (o - p).sqrMagnitude < 150f * 150f;
                    if (near) continue;
                    picks.Add(p);
                    if (picks.Count <= k) continue;
                    float h0 = ground.HeightAt(p.x, p.y), bestRough = float.MaxValue;
                    Vector2 dir = Vector2.right;
                    for (int a = 0; a < 8; a++)
                    {
                        var d = new Vector2(Mathf.Cos(a * Mathf.PI / 4), Mathf.Sin(a * Mathf.PI / 4));
                        float rough = 0;
                        for (int r = 10; r <= 40; r += 10) rough = Mathf.Max(rough, Mathf.Abs(ground.HeightAt(p.x + d.x * r, p.y + d.y * r) - h0));
                        if (rough < bestRough) { bestRough = rough; dir = d; }
                    }
                    var eye = new Vector3(p.x, h0 + 1.7f, p.y);
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(new Vector3(dir.x, -0.15f, dir.y)));
                    GameStatus.Lines[$"~aim grass {k}"] = $"flat grass {k} at {p.x:F0},{h0:F0},{p.y:F0}, {Mathf.Sqrt(c.d):F0} m from the player, {bestRough:F1} m rise over 40 m, biome {map.BiomeIds[map.Biome[c.i]]}";
                    return true;
                }
                return false;
            }
            return false;
        }

        static bool AimMeadow(Camera cam)
        {
            if (!CloseUp(cam, 1)) return false;
            var f = Vector3.ProjectOnPlane(cam.transform.forward, Vector3.up).normalized;
            var eye = cam.transform.position - f * 18f;
            eye.y = GroundHeight(eye.x, eye.z) + 4.5f;
            cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(f - new Vector3(0, 0.2f, 0)));
            return true;
        }

        static bool AimSpikeCanyon(Camera cam, Ground ground, GeneratedWorld map, List<Vector4> spots)
        {
            int at = DeepestSlot(ground, out var e, out _);
            if (at >= 0)
            {
                ref var g = ref ground.Blob.Value;
                var chain = new List<FeatureEdit>();
                for (int k = at; k < g.Edits.Length && k - at <= SpikeChain; k++)
                {
                    var c = g.Edits[k];
                    if (c.Shape != FeatureEdit.SlotCanyon || c.S != e.S) break;
                    chain.Add(c);
                }
                float total = 0;
                foreach (var q in chain) total += Mathf.Sqrt((q.Bx - q.Ax) * (q.Bx - q.Ax) + (q.Bz - q.Az) * (q.Bz - q.Az));
                for (int i = 0; i < SpikeSlabCount; i++)
                {
                    float along = (i + 0.5f) / SpikeSlabCount * total, seg = 0;
                    int si = 0;
                    for (; si < chain.Count - 1; si++, along -= seg)
                    {
                        var q = chain[si];
                        seg = Mathf.Sqrt((q.Bx - q.Ax) * (q.Bx - q.Ax) + (q.Bz - q.Az) * (q.Bz - q.Az));
                        if (along <= seg) break;
                    }
                    var c = chain[si];
                    float cx = c.Bx - c.Ax, cz = c.Bz - c.Az, cl = Mathf.Sqrt(cx * cx + cz * cz), t = Mathf.Clamp01(along / cl);
                    float px = c.Ax + t * cx, pz = c.Az + t * cz, nx = -cz / cl, nz = cx / cl, off = c.SlotSway(px, pz) + c.W;
                    float floor = Mathf.Lerp(c.Ay, c.By, t), depth = Mathf.Max(4f, 0.5f * (c.P + c.T) - floor);
                    spots.Add(new Vector4(px + nx * off, floor + (0.15f + 0.6f * ((i * 3) % 4) / 3f) * depth, pz + nz * off, Mathf.Atan2(-nx, -nz)));
                }
                float ex = e.Bx - e.Ax, ez = e.Bz - e.Az, len = Mathf.Sqrt(ex * ex + ez * ez), ux = ex / len, uz = ez / len;
                var down = chain[chain.Count / 2];
                float back = 0.5f * len + SlotRimBackM, bx = e.Ax + 0.5f * ex - ux * back, bz = e.Az + 0.5f * ez - uz * back;
                var eye = new Vector3(bx, Mathf.Max(e.P, e.T) + SlotRimUpM, bz);
                var look = new Vector3(0.5f * (down.Ax + down.Bx), down.P - 2f * SlotRimDropM, 0.5f * (down.Az + down.Bz));
                cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(look - eye));
                GameStatus.Lines["~spike canyon aim"] = $"slot edit {at}, {chain.Count} segments, eye {eye.x:F0},{eye.y:F0},{eye.z:F0}";
                return true;
            }
            int n = map.Config.Size;
            float cm = map.Config.CellMeters, bestRise = 0;
            Vector2 pick = default, dn = default;
            for (int z = 8; z < n - 8; z += 2)
                for (int x = 8; x < n - 8; x += 2)
                {
                    int i = z * n + x;
                    if (map.Sea[i]) continue;
                    var p = new Vector2(x * cm, z * cm);
                    if ((p - new Vector2(home.x, home.z)).sqrMagnitude > 2000f * 2000f) continue;
                    float gx = map.HeightOf(i + 1) - map.HeightOf(i - 1), gz = map.HeightOf(i + n) - map.HeightOf(i - n);
                    if (gx * gx + gz * gz < 4f * cm * cm) continue;
                    var d = -new Vector2(gx, gz).normalized;
                    float rise = ground.HeightAt(p.x - d.x * 12f, p.y - d.y * 12f) - ground.HeightAt(p.x + d.x * 12f, p.y + d.y * 12f);
                    if (rise > bestRise) { bestRise = rise; pick = p; dn = d; }
                }
            if (bestRise < 8f) return false;
            var side = new Vector2(-dn.y, dn.x);
            for (int i = 0; i < SpikeSlabCount; i++)
            {
                var p = pick + side * (((i + 0.5f) / SpikeSlabCount - 0.5f) * 90f);
                float lo = ground.HeightAt(p.x + dn.x * 12f, p.y + dn.y * 12f), hi = ground.HeightAt(p.x - dn.x * 12f, p.y - dn.y * 12f);
                float s = 0.15f + 0.6f * ((i * 3) % 4) / 3f;
                var q = p + dn * (13.5f - 24f * s);
                spots.Add(new Vector4(q.x, Mathf.Lerp(lo, hi, s), q.y, Mathf.Atan2(dn.x, dn.y)));
            }
            var target = new Vector3(pick.x, ground.HeightAt(pick.x, pick.y), pick.y);
            var eye2 = target + new Vector3(dn.x, 0, dn.y) * 70f;
            eye2.y = Mathf.Max(target.y + 8f, ground.HeightAt(eye2.x, eye2.z) + 2f);
            cam.transform.SetPositionAndRotation(eye2, Quaternion.LookRotation(target - eye2));
            GameStatus.Lines["~spike canyon aim"] = $"no slot canyon; steepest wall at {target.x:F0},{target.y:F0},{target.z:F0}, {bestRise:F0} m rise over 24 m";
            return true;
        }

        static GameObject SpikeSlabs(ObjectLibrary lib, List<Vector4> spots, out int tris)
        {
            int di = lib.Objects.FindIndex(d => d.Id == "large-boulder");
            var def = lib.Objects[di];
            var part = def.Parts[0];
            var colorOf = typeof(ObjectViewSystem).GetMethod("ColorBase", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static);
            var c = (float4)colorOf.Invoke(null, new object[] { part });
            var mat = new Material(Shader.Find("Stabby/Object")) { enableInstancing = true };
            mat.SetColor("_BaseColor", new Color(c.x, c.y, c.z, c.w));
            mat.SetVector("_Fade", new Vector4(1, 1, -1000f, 8f));
            var meshes = new Mesh[3];
            tris = 0;
            for (int k = 0; k < meshes.Length; k++)
            {
                var m = ObjectMeshes.Build(part, ObjectMeshes.Key(def.Id, 0, k), 0);
                tris = m.TriangleCount;
                meshes[k] = DungeonMesh(m);
            }
            var root = new GameObject("spike-slabs");
            for (int i = 0; i < spots.Count; i++)
            {
                float h = 0.5f + 0.37f * ((i * 7) % 5);
                var go = new GameObject("slab", typeof(MeshFilter), typeof(MeshRenderer));
                go.transform.SetParent(root.transform, false);
                go.transform.SetPositionAndRotation(spots[i], Quaternion.Euler(0, spots[i].w * Mathf.Rad2Deg, 13f * (i % 7) - 39f));
                go.transform.localScale = new Vector3(5f * h + 3f, 7f * h + 4f, 2f * h);
                go.GetComponent<MeshFilter>().sharedMesh = meshes[i % meshes.Length];
                var r = go.GetComponent<MeshRenderer>();
                r.sharedMaterial = mat;
                r.shadowCastingMode = ShadowCastingMode.On;
            }
            return root;
        }
    }
}
