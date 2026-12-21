using System.Collections.Generic;
using System.IO;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const int BlendReach = 500;

        static System.Collections.IEnumerator SurfaceBlendTour(Camera cam, string dir)
        {
            string path = Path.GetFullPath(Path.Combine(Application.dataPath, "../../out/sb-poses-seed" + GameSettings.ActiveSeed + ".txt"));
            var have = File.Exists(path) ? File.ReadAllText(path) : "";
            if (!have.Contains("sb-stone-flat "))
            {
                Ground ground = default;
                GeneratedWorld map = null;
                MaterialLibrary lib = null;
                foreach (var w in Unity.Entities.World.All)
                {
                    var s = w.GetExistingSystemManaged<ClientMapSystem>();
                    var q = w.EntityManager.CreateEntityQuery(typeof(Ground));
                    if (s?.Map == null || s.Materials?.Surface == null || q.CalculateEntityCount() != 1) continue;
                    map = s.Map;
                    lib = s.Materials;
                    ground = q.GetSingleton<Ground>();
                    break;
                }
                if (map == null || map.Ground == null) { GameStatus.Lines["~surfaceblend"] = GameStatus.Failure = "surfaceblend: no map"; yield break; }
                foreach (var l in BlendPoses(ground, map, lib)) if (!have.Contains(l.Split(' ')[0] + " ")) have += l + "\n";
                File.WriteAllText(path, have);
            }
            GameStatus.Lines["~surfaceblend"] = "surfaceblend: GV " + WorldConfig.GeneratorVersion + ", poses " + path + "\n" + File.ReadAllText(path);
            for (var w = PoseReplay(cam, dir, path, FarStrataHour); w.MoveNext();) yield return null;
            foreach (var line in File.ReadAllLines(path))
            {
                var p = line.Split(' ');
                if (p.Length != 8 || p[0] != "sb-mountain-far") continue;
                float F(int i) => float.Parse(p[i], System.Globalization.CultureInfo.InvariantCulture);
                cam.transform.SetPositionAndRotation(new Vector3(F(1), F(2), F(3)), new Quaternion(F(4), F(5), F(6), F(7)));
                Shader.EnableKeyword(Stabby.Viewer.Editor.TerrainColour.Keyword);
                foreach (var (tag, mode, probe) in new[] { ("albedo", 13, 0), ("grey", 62, 0), ("nobeds", 0, 4 | 8), ("grey-nobeds", 62, 4 | 8) })
                {
                    Shader.SetGlobalFloat("_StabbyTerrainDebug", mode);
                    Shader.SetGlobalFloat("_StabbyTmProbe", probe);
                    for (var w = Settle(30); w.MoveNext();) yield return null;
                    Shot(cam, dir, p[0] + "-" + tag);
                }
                Shader.SetGlobalFloat("_StabbyTerrainDebug", 0);
                Shader.SetGlobalFloat("_StabbyTmProbe", 0);
                Shader.DisableKeyword(Stabby.Viewer.Editor.TerrainColour.Keyword);
            }
        }

        static List<string> BlendPoses(Ground ground, GeneratedWorld map, MaterialLibrary lib)
        {
            var lines = new List<string>();
            int n = map.Config.Size;
            float cm = map.Config.CellMeters;
            var table = lib.GroundTable();
            var rock = RockMass.Of(map);
            int hx = (int)(home.x / cm), hz = (int)(home.z / cm);
            bool Pebbly(int g) => g < table.Count && table[g].Ground != null && table[g].Ground.Grain == 1;
            bool Grassy(int g) => g < table.Count && table[g].Ground != null && table[g].Ground.Coat == 0;
            bool Bare(int g) => g < table.Count && table[g].Ground != null && table[g].Ground.Coat != 0 && table[g].Ground.Grain != 1;
            bool Wet(int i) => map.Sea[i] || map.Surface(i) > map.HeightOf(i) + 0.05f;
            float Slope(int i) => new Vector2((map.HeightOf(i + 1) - map.HeightOf(i - 1)) / (2 * cm), (map.HeightOf(i + n) - map.HeightOf(i - n)) / (2 * cm)).magnitude;
            var found = new Dictionary<string, (int i, int j)>();
            var best = new Dictionary<string, int>();
            for (int z = 4; z < n - 4; z++)
                for (int x = 4; x < n - 4; x++)
                {
                    int i = z * n + x, d = Mathf.Max(Mathf.Abs(x - hx), Mathf.Abs(z - hz));
                    if (Wet(i)) continue;
                    bool near = d < BlendReach;
                    int gi = map.Ground[i];
                    for (int k = 0; k < 2; k++)
                    {
                        int j = i + (k == 0 ? 1 : n), gj = map.Ground[j];
                        if (Wet(j) || gj == gi) continue;
                        bool flat = Slope(i) < 0.25f && Slope(j) < 0.25f;
                        string kind = !flat ? null : Pebbly(gi) && Pebbly(gj) ? "sb-two-gravels" : near && ((Pebbly(gi) && Grassy(gj)) || (Pebbly(gj) && Grassy(gi))) ? "sb-gravel-grass" : (Pebbly(gi) && Bare(gj)) || (Pebbly(gj) && Bare(gi)) ? "sb-gravel-bare" : null;
                        if (kind != null && (!best.TryGetValue(kind, out int b) || d < b)) { best[kind] = d; found[kind] = (i, j); }
                    }
                    int wn = -1;
                    for (int k = 0; k < 4 && wn < 0; k++)
                    {
                        int j = i + (k == 0 ? 1 : k == 1 ? -1 : k == 2 ? n : -n);
                        if (map.Surface(j) > map.HeightOf(i) + 0.3f && !map.Sea[j]) wn = j;
                    }
                    if (near && wn >= 0 && Slope(i) < 0.3f && map.Ground[wn] != gi && (!best.TryGetValue("sb-riverbed", out int rb) || d < rb)) { best["sb-riverbed"] = d; found["sb-riverbed"] = (i, wn); }
                    float s = Slope(i);
                    if (near && s > 1.6f && d > 6)
                    {
                        float h = map.HeightOf(i);
                        if (rock.RockAt(i, h - 2) != rock.RockAt(i, h + 2) && (!best.TryGetValue("sb-cliff", out int b) || d < b)) { best["sb-cliff"] = d; found["sb-cliff"] = (i, i); }
                    }
                }
            foreach (var kv in found)
            {
                int i = kv.Value.i, j = kv.Value.j;
                var a = new Vector3(i % n * cm, 0, i / n * cm);
                var b = new Vector3(j % n * cm, 0, j / n * cm);
                var mid = (a + b) * 0.5f;
                mid.y = ground.HeightAt(mid.x, mid.z);
                if (kv.Key == "sb-cliff")
                {
                    float gx = (map.HeightOf(i + 1) - map.HeightOf(i - 1)) / (2 * cm), gz = (map.HeightOf(i + n) - map.HeightOf(i - n)) / (2 * cm);
                    var nrm = new Vector3(-gx, 0, -gz).normalized;
                    var ce = mid + nrm * 14f;
                    ce.y = Mathf.Max(mid.y, ground.HeightAt(ce.x, ce.z) + 1.7f);
                    lines.Add(PoseLine(kv.Key, ce, Quaternion.LookRotation(mid - ce)));
                    continue;
                }
                var side = Vector3.Cross(b - a, Vector3.up).normalized;
                var eye = kv.Key == "sb-riverbed" ? a + (a - b).normalized * 10f : mid + side * 4f;
                eye.y = ground.HeightAt(eye.x, eye.z) + (kv.Key == "sb-riverbed" ? 3f : 4.5f);
                var look = kv.Key == "sb-riverbed" ? b : mid;
                look.y = ground.HeightAt(look.x, look.z);
                lines.Add(PoseLine(kv.Key, eye, Quaternion.LookRotation(look - eye)));
            }
            int sf = -1, ss = -1, sfd = int.MaxValue, ssd = int.MaxValue;
            for (int z = 8; z < n - 8; z++)
                for (int x = 8; x < n - 8; x++)
                {
                    int i = z * n + x, gi = map.Ground[i], d = Mathf.Max(Mathf.Abs(x - hx), Mathf.Abs(z - hz));
                    if (d >= BlendReach || Wet(i) || gi >= table.Count || table[gi].Ground?.Stones == null) continue;
                    bool ring = true;
                    for (int k = -2; k <= 2 && ring; k++) ring = map.Ground[i + k] == gi && map.Ground[i + k * n] == gi && !Wet(i + 3 * k) && !Wet(i + 3 * k * n);
                    if (!ring) continue;
                    float sl = Slope(i);
                    if (sl < 0.15f && d < sfd) { sfd = d; sf = i; }
                    if (sl > 0.7f && sl < 1.1f && d < ssd) { ssd = d; ss = i; }
                }
            if (sf >= 0)
            {
                var c = new Vector3(sf % n * cm + 0.5f * cm, 0, sf / n * cm + 0.5f * cm);
                c.y = ground.HeightAt(c.x, c.z);
                foreach (var (nm, back) in new[] { ("sb-stone-flat", 3f), ("sb-stone-graze", 14f) })
                {
                    var e = c + new Vector3(0.6f, 0, -0.8f) * back;
                    e.y = ground.HeightAt(e.x, e.z) + 1.7f;
                    lines.Add(PoseLine(nm, e, Quaternion.LookRotation(c - e)));
                }
            }
            if (ss >= 0)
            {
                var c = new Vector3(ss % n * cm + 0.5f * cm, 0, ss / n * cm + 0.5f * cm);
                c.y = ground.HeightAt(c.x, c.z);
                var dn = new Vector3(-(map.HeightOf(ss + 1) - map.HeightOf(ss - 1)), 0, -(map.HeightOf(ss + n) - map.HeightOf(ss - n))).normalized;
                var e = c + dn * 5f;
                e.y = ground.HeightAt(e.x, e.z) + 1.7f;
                lines.Add(PoseLine("sb-stone-slope", e, Quaternion.LookRotation(c - e)));
            }
            ref var g = ref ground.Blob.Value;
            int pick = -1;
            float pickD = float.MaxValue;
            for (int k = 0; k < g.Edits.Length; k++)
            {
                var e = g.Edits[k];
                if (e.Shape != FeatureEdit.Hoodoo) continue;
                int c = Mathf.Clamp((int)(e.Az / cm), 0, n - 1) * n + Mathf.Clamp((int)(e.Ax / cm), 0, n - 1);
                if (rock.RockAt(c, e.Ay) == rock.RockAt(c, e.MaxY)) continue;
                float cy = e.Ay;
                for (var k0 = rock.RockAt(c, cy); cy < e.MaxY && rock.RockAt(c, cy) == k0; cy += 0.25f) { }
                if (cy < ground.HeightAt(e.Ax, e.Az) + 2.5f) continue;
                float d = new Vector2(e.Ax - home.x, e.Az - home.z).sqrMagnitude;
                if (d < pickD) { pickD = d; pick = k; }
            }
            if (pick >= 0)
            {
                var e = g.Edits[pick];
                int c = Mathf.Clamp((int)(e.Az / cm), 0, n - 1) * n + Mathf.Clamp((int)(e.Ax / cm), 0, n - 1);
                float lo = e.Ay, hi = e.MaxY, at = lo;
                var k0 = rock.RockAt(c, lo);
                for (float y = lo; y < hi; y += 0.25f) if (rock.RockAt(c, y) != k0) { at = y; break; }
                var t = new Vector3(e.Ax, at, e.Az);
                Vector3 eye = default;
                float low = float.MaxValue;
                for (int s = 0; s < 8; s++)
                {
                    var d = Quaternion.Euler(0, s * 45f, 0) * Vector3.forward;
                    var p = t + d * 14f;
                    float h = ground.HeightAt(p.x, p.z);
                    if (h < low) { low = h; eye = p; }
                }
                eye.y = Mathf.Max(at, low + 1.7f);
                lines.Add(PoseLine("sb-hoodoo", eye, Quaternion.LookRotation(t - eye)));
            }
            float bestPeak = 0;
            var peak = Vector3.zero;
            for (int z = 4; z < n - 4; z += 2)
                for (int x = 4; x < n - 4; x += 2)
                {
                    float h = map.HeightOf(z * n + x);
                    if (h > bestPeak) { bestPeak = h; peak = new Vector3(x * cm, h, z * cm); }
                }
            var toHome = new Vector3(home.x - peak.x, 0, home.z - peak.z).normalized;
            float size = n * cm;
            var me = peak + toHome * 3500f;
            me = new Vector3(Mathf.Clamp(me.x, 50, size - 50), 0, Mathf.Clamp(me.z, 50, size - 50));
            me.y = ground.HeightAt(me.x, me.z) + 120f;
            lines.Add(PoseLine("sb-mountain-far", me, Quaternion.LookRotation(new Vector3(peak.x, peak.y * 0.6f, peak.z) - me)));
            var mouths = WaterQuery.Mouths(map);
            if (mouths.Count > 0)
            {
                var m = mouths[0];
                foreach (var o in mouths) if (o.HalfW > m.HalfW) m = o;
                var at = new Vector3(m.X, 0, m.Z);
                var side = new Vector3(-m.DirZ, 0, m.DirX);
                var eye = at + side * (m.HalfW + 30f) - new Vector3(m.DirX, 0, m.DirZ) * 6f;
                eye.y = ground.HeightAt(eye.x, eye.z) + 3f;
                at.y = ground.HeightAt(at.x, at.z);
                lines.Add(PoseLine("sb-river-mouth", eye, Quaternion.LookRotation(at - eye)));
            }
            return lines;
        }
    }
}
