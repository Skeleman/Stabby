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
        public bool Relief(float x, float z, ref ReliefTile tile) => false;
        public bool Rock(float x, float z, ref ReliefTile tile) => false;
    }

    internal const float HalfM = 60f, OutM = 80f, Coarse = 1f, Fine = 0.05f;

    public static void Print(GeneratedWorld w, string pose, Action<string> say, string? png = null)
    {
        var p = pose.Replace(',', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => float.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToArray();
        float qx = p[3], qy = p[4], qz = p[5], qw = p[6];
        float fx = 2f * (qx * qz + qw * qy), fy = 2f * (qy * qz - qw * qx), fz = 1f - 2f * (qx * qx + qy * qy);
        var detail = new TerrainDetail(w);
        float worldM = w.Config.Size * w.Config.CellMeters;
        var edits = w.Bake.Ground.Edits;
        var grid = new EditGrid(edits, worldM);
        var full = new DetailGround { Detail = detail, Walls = true };
        var bare = new DetailGround { Detail = detail };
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
                dNear[j * n + i] = Depth(bx, y, bz, nx, nz, (x, yy, z) => Walk.Solid(bare, grid.Cell(x, z), step, x, yy, z));
                dGrid[j * n + i] = Depth(bx, y, bz, nx, nz, (x, yy, z) => Walk.Solid(smooth, new NoEdits(), step, x, yy, z));
            }
        });
        Report("grid only", dGrid, n, say);
        Report("grid+near", dNear, n, say);
        Report("full", dEdit, n, say);
        var dRel = new float[n * n];
        var dNf = new float[n * n];
        for (int k = 0; k < n * n; k++) { dRel[k] = dEdit[k] - dNear[k]; dNf[k] = dNear[k] - dGrid[k]; }
        Pattern("grid", dGrid, n, say, png == null ? null : png + "-grid.png");
        Pattern("near-grid", dNf, n, say, png == null ? null : png + "-near.png");
        Pattern("edits", dRel, n, say, png == null ? null : png + "-edits.png");
        Pattern("full", dEdit, n, say, png == null ? null : png + "-full.png");
        if (png != null) { var raw = new byte[n * n * 4]; Buffer.BlockCopy(dRel, 0, raw, 0, raw.Length); System.IO.File.WriteAllBytes(png + "-edits.f32", raw); }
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

    static void Pattern(string name, float[] raw, int n, Action<string> say, string? png)
    {
        var box = Box(raw, n, 15);
        var d = new float[n * n];
        double sum = 0;
        int c = 0;
        for (int k = 0; k < n * n; k++) { d[k] = raw[k] - box[k]; if (!float.IsNaN(d[k])) { sum += d[k] * d[k]; c++; } }
        float pv = (float)(sum / Math.Max(1, c));
        if (c == 0 || pv < 1e-6f) { say($"  {name}: flat"); return; }
        float best = 0f, bestT = 0f, med;
        var all = new List<float>();
        for (int t = 0; t < 180; t += 5)
        {
            float r = Straight(d, n, t, 30, pv);
            all.Add(r);
            if (r > best) { best = r; bestT = t; }
        }
        all.Sort();
        med = all[all.Count / 2];
        float r15 = Straight(d, n, (int)bestT, 15, pv), r60 = Straight(d, n, (int)bestT, 60, pv);
        double a = (bestT + 90f) * Math.PI / 180.0;
        say($"  {name}: rms {Math.Sqrt(pv):F2} m, straight at {bestT:F0} deg (0 level, 90 up): 15 m {r15:F2}, 30 m {best:F2}, 60 m {r60:F2}, median 30 m {med:F2}; repeat across it {Repeat(d, n, (float)Math.Cos(a), (float)Math.Sin(a))}, level {Repeat(d, n, 1f, 0f)}, up {Repeat(d, n, 0f, 1f)}");
        if (png == null) return;
        float sd = (float)Math.Sqrt(pv);
        var rgb = new uint[n * n];
        for (int j = 0; j < n; j++)
            for (int i = 0; i < n; i++)
            {
                float v = d[j * n + i];
                uint g = float.IsNaN(v) ? 0u : (uint)Math.Max(0, Math.Min(255, 128 + 50 * v / sd));
                rgb[(n - 1 - j) * n + i] = float.IsNaN(v) ? 0x400000u : g << 16 | g << 8 | g;
            }
        Stabby.Cli.Png.Write(png, n, n, rgb);
    }

    static float Straight(float[] d, int n, int deg, int len, float pv)
    {
        double a = deg * Math.PI / 180.0, cx = Math.Cos(a), cy = Math.Sin(a), sum = 0;
        int c = 0;
        for (int j = 0; j < n; j += 2)
            for (int i = 0; i < n; i += 2)
            {
                double m = 0;
                bool ok = true;
                for (int s = 0; s < len && ok; s++)
                {
                    int x = (int)Math.Round(i + (s - len / 2) * cx), y = (int)Math.Round(j + (s - len / 2) * cy);
                    if (x < 0 || y < 0 || x >= n || y >= n || float.IsNaN(d[y * n + x])) ok = false; else m += d[y * n + x];
                }
                if (!ok) continue;
                m /= len;
                sum += m * m;
                c++;
            }
        return c < 20 ? 0f : (float)(sum / c / pv);
    }

    static string Repeat(float[] d, int n, float cx, float cy)
    {
        var ac = new float[41];
        for (int lag = 0; lag <= 40; lag++)
        {
            double s = 0, a = 0, b = 0;
            for (int j = 0; j < n; j++)
                for (int i = 0; i < n; i++)
                {
                    int x = (int)Math.Round(i + lag * cx), y = (int)Math.Round(j + lag * cy);
                    if (x < 0 || y < 0 || x >= n || y >= n) continue;
                    float p = d[j * n + i], q = d[y * n + x];
                    if (float.IsNaN(p) || float.IsNaN(q)) continue;
                    s += p * q; a += p * p; b += q * q;
                }
            ac[lag] = a * b <= 0 ? 0f : (float)(s / Math.Sqrt(a * b));
        }
        int half = 1;
        while (half < 40 && ac[half] > 0.5f) half++;
        for (int lag = 2; lag < 40; lag++)
            if (ac[lag] > ac[lag - 1] && ac[lag] >= ac[lag + 1] && ac[lag] > 0.15f && ac[lag - 1] < ac[lag] - 0.02f)
                return $"half {half} m, peak {lag} m ({ac[lag]:F2})";
        return $"half {half} m, no peak";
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
        var found = new List<(float Drop, float X, float Z, float Ox, float Oz, float Rim, float Foot, string Id)>();
        for (int j = 8; j < n - 8; j += 3)
            for (int i = 8; i < n - 8; i += 3)
            {
                float x = i * cm, z = j * cm, h = detail.Smooth(x, z), gx = detail.Smooth(x + 2 * cm, z) - detail.Smooth(x - 2 * cm, z), gz = detail.Smooth(x, z + 2 * cm) - detail.Smooth(x, z - 2 * cm), g = (float)Math.Sqrt(gx * gx + gz * gz);
                if (g < 4 * cm * 1.5f || w.Height[j * n + i] <= 0) continue;
                float ox = -gx / g, oz = -gz / g, rim = detail.Smooth(x - ox * 3 * cm, z - oz * 3 * cm), foot = detail.Smooth(x + ox * 3 * cm, z + oz * 3 * cm);
                if (rim - foot < 40f) continue;
                bool far = true;
                for (int k = 0; k + 1 < a.Length; k += 2) far &= (x - a[k]) * (x - a[k]) + (z - a[k + 1]) * (z - a[k + 1]) > 1500f * 1500f;
                if (!far) continue;
                var f = mass.FormationAt(j * n + i, h);
                if (f != null) found.Add((rim - foot, x, z, ox, oz, rim, foot, f.Id));
            }
        float Share(string id, float x, float z)
        {
            int own = 0, all = 0, r = (int)Math.Ceiling(HalfM / cm), ci = (int)(x / cm), cj = (int)(z / cm);
            for (int b = Math.Max(1, cj - r); b <= Math.Min(n - 2, cj + r); b++)
                for (int a = Math.Max(1, ci - r); a <= Math.Min(n - 2, ci + r); a++)
                {
                    int k = b * n + a;
                    if (Features.Slope(w.Height[k + 1], w.Height[k - 1], w.Height[k + n], w.Height[k - n], cm) < RockRelief.GateLo) continue;
                    all++;
                    if (mass.FormationAt(k, w.Height[k])?.Id == id) own++;
                }
            return own / (float)Math.Max(1, all);
        }
        foreach (var rock in found.GroupBy(c => c.Id))
        {
            var picked = new List<(float X, float Z)>();
            foreach (var c in rock.OrderByDescending(c => c.Drop))
            {
                if (picked.Any(q => (q.X - c.X) * (q.X - c.X) + (q.Z - c.Z) * (q.Z - c.Z) < 1000f * 1000f)) continue;
                float share = Share(c.Id, c.X, c.Z);
                if (share < 0.8f) continue;
                picked.Add((c.X, c.Z));
                float ex = c.X + c.Ox * 140f, ez = c.Z + c.Oz * 140f, ey = Math.Max(detail.Smooth(ex, ez), 0f) + 20f, ty = c.Foot + 0.45f * (c.Rim - c.Foot);
                float dx = c.X - ex, dy = ty - ey, dz = c.Z - ez, yaw = (float)Math.Atan2(dx, dz), pitch = -(float)Math.Atan2(dy, Math.Sqrt(dx * dx + dz * dz));
                float cy = (float)Math.Cos(yaw / 2), sy = (float)Math.Sin(yaw / 2), cp = (float)Math.Cos(pitch / 2), sp = (float)Math.Sin(pitch / 2);
                say(FormattableString.Invariant($"{c.Id} share {share:P0} drop {c.Drop:F0} pose {ex:F1} {ey:F1} {ez:F1} {sp * cy:F6} {cp * sy:F6} {-sp * sy:F6} {cp * cy:F6}"));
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

