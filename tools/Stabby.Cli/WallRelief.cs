using System;
using System.Collections.Generic;
using System.Linq;
using Stabby.World;

static class WallRelief
{
    struct SmoothGround : IGroundHeight
    {
        public TerrainDetail Detail;
        public float HeightAt(float x, float z) => Detail.Smooth(x, z);
    }

    internal const float HalfM = 60f, OutM = 80f, Coarse = 1f, Fine = 0.05f;

    public static void Print(GeneratedWorld w, string pose, Action<string> say)
    {
        var p = pose.Replace(',', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        float qx = p[3], qy = p[4], qz = p[5], qw = p[6];
        float fx = 2f * (qx * qz + qw * qy), fy = 2f * (qy * qz - qw * qx), fz = 1f - 2f * (qx * qx + qy * qy);
        var detail = new TerrainDetail(w);
        float worldM = w.Config.Size * w.Config.CellMeters;
        var edits = w.Bake.Ground.Edits;
        var grid = new EditGrid(edits, worldM);
        var full = new DetailGround { Detail = detail };
        var smooth = new SmoothGround { Detail = detail };
        float step = Features.LatticeStepM;
        float hx = 0f, hy = 0f, hz = 0f;
        bool hit = false;
        for (float d = 1f; d < 3000f && !hit; d += 0.5f)
        {
            float x = p[0] + fx * d, y = p[1] + fy * d, z = p[2] + fz * d;
            if (Walk.Solid(full, grid.Cell(x, z), step, x, y, z) > 0f) { hit = true; hx = x; hy = y; hz = z; }
        }
        if (!hit) { say("wall: ray hits nothing"); return; }
        float hl = (float)Math.Sqrt(fx * fx + fz * fz), nx = -fx / hl, nz = -fz / hl, tx = -nz, tz = nx;
        say($"wall hit {hx:F0},{hy:F0},{hz:F0} facing {nx:F2},{nz:F2} at {Math.Sqrt((hx - p[0]) * (hx - p[0]) + (hy - p[1]) * (hy - p[1]) + (hz - p[2]) * (hz - p[2])):F0} m");
        int n = 2 * (int)HalfM + 1;
        var dEdit = new float[n * n];
        var dNear = new float[n * n];
        var dGrid = new float[n * n];
        System.Threading.Tasks.Parallel.For(0, n, j =>
        {
            for (int i = 0; i < n; i++)
            {
                float u = i - HalfM, y = hy + j - HalfM, bx = hx + u * tx, bz = hz + u * tz;
                dEdit[j * n + i] = Depth(bx, y, bz, nx, nz, (x, yy, z) => Walk.Solid(full, grid.Cell(x, z), step, x, yy, z));
                dNear[j * n + i] = Depth(bx, y, bz, nx, nz, (x, yy, z) => Walk.Solid(full, new NoEdits(), step, x, yy, z));
                dGrid[j * n + i] = Depth(bx, y, bz, nx, nz, (x, yy, z) => Walk.Solid(smooth, new NoEdits(), step, x, yy, z));
            }
        });
        Report("grid only", dGrid, n, say);
        Report("grid+near", dNear, n, say);
        Report("full", dEdit, n, say);
        int touched = 0, valid = 0;
        for (int k = 0; k < n * n; k++)
        {
            if (float.IsNaN(dEdit[k]) || float.IsNaN(dNear[k])) continue;
            valid++;
            if (Math.Abs(dEdit[k] - dNear[k]) > 0.25f) touched++;
        }
        say($"edits move {touched}/{valid} wall points ({100f * touched / Math.Max(1, valid):F1}%)");
        float x0 = Math.Min(hx - HalfM, hx + nx * OutM) - HalfM, x1 = Math.Max(hx + HalfM, hx - nx * OutM) + HalfM;
        float z0 = Math.Min(hz - HalfM, hz + nz * OutM) - HalfM, z1 = Math.Max(hz + HalfM, hz - nz * OutM) + HalfM;
        var near = edits.Where(e => e.MaxX >= x0 && e.MinX <= x1 && e.MaxZ >= z0 && e.MinZ <= z1 && Math.Max(e.Ay, e.By) + e.R >= hy - HalfM && Math.Min(e.Ay, e.By) - e.R <= hy + HalfM).ToList();
        say($"edits in window: {near.Count}; by kind/shape: " + string.Join(" ", near.GroupBy(e => (e.Kind, e.Shape)).OrderBy(g => g.Key.Shape).Select(g => $"{g.Key.Kind}/{g.Key.Shape}:{g.Count()}")));
    }

    public static void Clusters(GeneratedWorld w, string at, Action<string> say)
    {
        var a = at.Split(',').Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        float r = a.Length > 2 ? a[2] : 400f, bin = 40f;
        var scars = w.Bake.Ground.Edits.Where(e => e.Kind == FeatureEdit.Carve && (e.Shape == FeatureEdit.Slabs || e.Shape == FeatureEdit.Block) && Math.Abs(0.5f * (e.Ax + e.Bx) - a[0]) <= r && Math.Abs(0.5f * (e.Az + e.Bz) - a[1]) <= r).ToList();
        say($"carves within {r:F0} m: {scars.Count}; shapes " + string.Join(" ", scars.GroupBy(e => e.Shape).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}")));
        foreach (var g in scars.GroupBy(e => ((int)(0.5f * (e.Ax + e.Bx) / bin), (int)(0.5f * (e.Az + e.Bz) / bin))).OrderByDescending(g => g.Count()).Take(6))
        {
            var sizes = g.Select(e => Math.Max(e.Bx - e.Ax, Math.Max(e.By - e.Ay, e.Bz - e.Az))).OrderBy(v => v).ToList();
            var thins = g.Select(e => e.W).OrderBy(v => v).ToList();
            say($"  bin {g.Key.Item1 * bin + bin / 2},{g.Key.Item2 * bin + bin / 2}: {g.Count()} carves, shapes {string.Join("/", g.Select(e => e.Shape).Distinct())}, y {g.Min(e => e.Ay):F0}..{g.Max(e => e.By):F0}, size min/med/max {sizes[0]:F1}/{sizes[sizes.Count / 2]:F1}/{sizes[^1]:F1}, thin med {thins[thins.Count / 2]:F1}, round F/W {string.Join(",", g.Where(e => e.Shape == FeatureEdit.Block).Take(8).Select(e => (e.F / Math.Max(0.01f, e.W)).ToString("F2", System.Globalization.CultureInfo.InvariantCulture)))}, planes {string.Join(",", g.Where(e => e.Shape == FeatureEdit.Block).Take(8).Select(e => e.N))}");
        }
    }

    internal static float Depth(float bx, float y, float bz, float nx, float nz, Func<float, float, float, float> solid)
    {
        if (solid(bx + nx * OutM, y, bz + nz * OutM) > 0f) return float.NaN;
        float prev = OutM;
        for (float s = OutM - Coarse; s >= -OutM; s -= Coarse)
        {
            if (solid(bx + nx * s, y, bz + nz * s) > 0f)
            {
                float lo = s, hi = prev;
                while (hi - lo > Fine)
                {
                    float m = 0.5f * (lo + hi);
                    if (solid(bx + nx * m, y, bz + nz * m) > 0f) lo = m; else hi = m;
                }
                return 0.5f * (lo + hi);
            }
            prev = s;
        }
        return float.NaN;
    }

    static float[] Box(float[] d, int n, int r)
    {
        var o = new float[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                double sum = 0;
                int c = 0;
                for (int b = Math.Max(0, j - r); b <= Math.Min(n - 1, j + r); b++)
                    for (int a = Math.Max(0, i - r); a <= Math.Min(n - 1, i + r); a++)
                    {
                        float v = d[b * n + a];
                        if (float.IsNaN(v)) continue;
                        sum += v;
                        c++;
                    }
                o[j * n + i] = c == 0 || float.IsNaN(d[j * n + i]) ? float.NaN : (float)(sum / c);
            }
        return o;
    }

    internal static void Report(string name, float[] d, int n, Action<string> say)
    {
        var b1 = Box(d, n, 1);
        var b15 = Box(d, n, 15);
        double fine = 0, mid = 0;
        int c = 0, steps = 0, pairs = 0;
        var depths = new List<float>();
        for (int k = 0; k < n * n; k++)
        {
            if (float.IsNaN(d[k])) continue;
            fine += (d[k] - b1[k]) * (d[k] - b1[k]);
            mid += (b1[k] - b15[k]) * (b1[k] - b15[k]);
            depths.Add(d[k]);
            c++;
            int i = k % n;
            if (i + 1 < n && !float.IsNaN(d[k + 1])) { pairs++; if (Math.Abs(d[k + 1] - d[k]) > 1f) steps++; }
            if (k + n < n * n && !float.IsNaN(d[k + n])) { pairs++; if (Math.Abs(d[k + n] - d[k]) > 1f) steps++; }
        }
        depths.Sort();
        float span = depths.Count == 0 ? 0f : depths[(int)(0.95f * (depths.Count - 1))] - depths[(int)(0.05f * (depths.Count - 1))];
        say($"  {name}: {c} points, relief <3 m rms {Math.Sqrt(fine / Math.Max(1, c)):F2} m, 3-30 m rms {Math.Sqrt(mid / Math.Max(1, c)):F2} m, depth span p5-p95 {span:F1} m, edges >1 m per 1 m step {100f * steps / Math.Max(1, pairs):F1}%");
    }

    public static void Find(GeneratedWorld w, string avoid, Action<string> say)
    {
        var a = avoid.Replace(',', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        var detail = new TerrainDetail(w);
        var mass = RockMass.Of(w);
        int n = w.Config.Size;
        float cm = w.Config.CellMeters;
        var found = new List<(float Drop, float X, float Z, float Ox, float Oz, float Rim, float Foot, string Id, bool Bedded)>();
        for (int j = 8; j < n - 8; j += 3)
            for (int i = 8; i < n - 8; i += 3)
            {
                float x = i * cm, z = j * cm, h = detail.Smooth(x, z), gx = detail.Smooth(x + 2 * cm, z) - detail.Smooth(x - 2 * cm, z), gz = detail.Smooth(x, z + 2 * cm) - detail.Smooth(x, z - 2 * cm), g = (float)Math.Sqrt(gx * gx + gz * gz);
                if (g < 4 * cm * 3f || w.Height[j * n + i] <= 0) continue;
                float ox = -gx / g, oz = -gz / g, rim = detail.Smooth(x - ox * 3 * cm, z - oz * 3 * cm), foot = detail.Smooth(x + ox * 3 * cm, z + oz * 3 * cm);
                if (rim - foot < 120f) continue;
                bool far = true;
                for (int k = 0; k + 1 < a.Length; k += 2) far &= (x - a[k]) * (x - a[k]) + (z - a[k + 1]) * (z - a[k + 1]) > 1500f * 1500f;
                if (!far) continue;
                var f = mass.FormationAt(j * n + i, h);
                if (f != null) found.Add((rim - foot, x, z, ox, oz, rim, foot, f.Id, f.Cycles > 0));
            }
        foreach (bool bed in new[] { false, true })
        {
            var picked = new List<(float X, float Z)>();
            foreach (var c in found.Where(c => c.Bedded == bed).OrderByDescending(c => c.Drop))
            {
                if (picked.Any(q => (q.X - c.X) * (q.X - c.X) + (q.Z - c.Z) * (q.Z - c.Z) < 2000f * 2000f)) continue;
                picked.Add((c.X, c.Z));
                float ex = c.X + c.Ox * 140f, ez = c.Z + c.Oz * 140f, ey = Math.Max(detail.Smooth(ex, ez), 0f) + 20f, ty = c.Foot + 0.45f * (c.Rim - c.Foot);
                float dx = c.X - ex, dy = ty - ey, dz = c.Z - ez, yaw = (float)Math.Atan2(dx, dz), pitch = -(float)Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz));
                float cy = (float)Math.Cos(yaw / 2), sy = (float)Math.Sin(yaw / 2), cp = (float)Math.Cos(pitch / 2), sp = (float)Math.Sin(pitch / 2);
                say(FormattableString.Invariant($"{(bed ? "bedded" : "massive")} {c.Id} drop {c.Drop:F0} pose {ex:F1} {ey:F1} {ez:F1} {sp * cy:F6} {cp * sy:F6} {-sp * sy:F6} {cp * cy:F6}"));
                if (picked.Count == 4) break;
            }
        }
    }

    public static void Steep(GeneratedWorld w, string arg, Action<string> say)
    {
        float steep = float.Parse(arg, System.Globalization.CultureInfo.InvariantCulture), chunk = NearField.NodeSize(0), step = 2f;
        var detail = new TerrainDetail(w);
        float worldM = w.Config.Size * w.Config.CellMeters;
        int n = (int)(worldM / chunk), per = (int)(chunk / step);
        var edits = w.Bake.Ground.Edits;
        var hasEdit = new bool[n * n];
        foreach (var e in edits)
        {
            int i0 = Math.Max(0, (int)(e.MinX / chunk)), i1 = Math.Min(n - 1, (int)(e.MaxX / chunk)), k0 = Math.Max(0, (int)(e.MinZ / chunk)), k1 = Math.Min(n - 1, (int)(e.MaxZ / chunk));
            for (int k = k0; k <= k1; k++) for (int i = i0; i <= i1; i++) hasEdit[k * n + i] = true;
        }
        var steepAt = new int[n * n];
        System.Threading.Tasks.Parallel.For(0, n, k =>
        {
            for (int i = 0; i < n; i++)
            {
                int c = 0;
                for (int b = 0; b < per; b++)
                    for (int a = 0; a < per; a++)
                    {
                        float x = i * chunk + (a + 0.5f) * step, z = k * chunk + (b + 0.5f) * step;
                        float gx = (detail.Sample(x + 1f, z) - detail.Sample(x - 1f, z)) * 0.5f, gz = (detail.Sample(x, z + 1f) - detail.Sample(x, z - 1f)) * 0.5f;
                        if (gx * gx + gz * gz >= steep * steep) c++;
                    }
                steepAt[k * n + i] = c;
            }
        });
        int land = n * n, any = 0, edited = 0, steepEdited = 0, steepFresh = 0;
        for (int q = 0; q < n * n; q++)
        {
            if (hasEdit[q]) edited++;
            if (steepAt[q] == 0) continue;
            any++;
            if (hasEdit[q]) steepEdited++; else steepFresh++;
        }
        say("edits by shape: " + string.Join(" ", edits.GroupBy(e => e.Shape).OrderBy(g => g.Key).Select(g => $"{g.Key}:{g.Count()}")));
        say($"level-0 chunks {land} ({chunk:F0} m), with edits {edited}, with slope >= {steep:F2} {any}: already general {steepEdited}, would leave the fast path {steepFresh}");
    }
}

