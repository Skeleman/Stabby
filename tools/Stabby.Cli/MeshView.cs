using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Stabby.World;

static partial class ReliefBench
{
    static NetsBuffers Mesh(Setup u, float s, float x0, float z0, int cells, bool relief, bool edits, List<int> ids)
    {
        var c = new NetsChunk { X0 = (int)Math.Round(x0 / s), Z0 = (int)Math.Round(z0 / s), Cells = cells, StepM = s };
        float size = cells * s, m = FeatureEdit.NearSteps * s;
        var items = new List<FeatureEdit>();
        var cols = Cache.Over(new DetailColumns { Detail = u.Detail, StepM = s }, c.X0 - 8, c.Z0 - 8, c.Cells + 17);
        if (relief)
            items.AddRange(Relief(u, cols, s, c.X0 - 1, c.Z0 - 1, c.Cells + 2));
        if (edits)
        {
            u.Grid.Near(x0 - m, z0 - m, x0 + size + m, z0 + size + m, ids);
            foreach (int q in ids) if (u.Grid.Edits[q].MeshedIn(s, x0, z0, x0 + size, z0 + size)) items.Add(u.Grid.Edits[q].AtStep(s));
        }
        var b = new NetsBuffers();
        if (items.Count > 0) SurfaceNets.Edited(cols, new EditArray { Items = items.ToArray() }, c, ref b);
        else SurfaceNets.Heightfield(cols, c, ref b);
        return b;
    }

    static (bool down, bool against) Folded(NetsBuffers b, int t)
    {
        int i = 6 * b.Tris[t], j = 6 * b.Tris[t + 1], k = 6 * b.Tris[t + 2];
        float ax = b.Verts[j] - b.Verts[i], ay = b.Verts[j + 1] - b.Verts[i + 1], az = b.Verts[j + 2] - b.Verts[i + 2];
        float bx = b.Verts[k] - b.Verts[i], by = b.Verts[k + 1] - b.Verts[i + 1], bz = b.Verts[k + 2] - b.Verts[i + 2];
        float nx = ay * bz - az * by, ny = az * bx - ax * bz, nz = ax * by - ay * bx, l = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
        float to = nx * (b.Verts[i + 3] + b.Verts[j + 3] + b.Verts[k + 3]) + ny * (b.Verts[i + 4] + b.Verts[j + 4] + b.Verts[k + 4]) + nz * (b.Verts[i + 5] + b.Verts[j + 5] + b.Verts[k + 5]);
        return (l >= 0.02f && (to < 0f ? -ny : ny) < -0.1f * l, l >= 0.02f && to < -0.3f * l);
    }

    public static void View(GeneratedWorld w, string pose, string png, float s, bool relief, bool edits, float radius, float fov, float aim, string? picks, Action<string> say)
    {
        var u = Make(w);
        u.Rw.TileM = w.Config.CellMeters;
        var p = pose.Replace(',', ' ').Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        float hx, hz;
        if (aim > 0f)
        {
            float ax = 2f * (p[3] * p[5] + p[6] * p[4]), az = 1f - 2f * (p[3] * p[3] + p[4] * p[4]), al = (float)Math.Sqrt(ax * ax + az * az);
            hx = p[0] + ax / al * aim; hz = p[2] + az / al * aim;
        }
        else if (!Hit(w, u, pose, out hx, out float hy, out hz, out _, out _, out _, out _)) { say("pose ray hits nothing"); return; }
        else say(FormattableString.Invariant($"hit {hx:F0},{hy:F0},{hz:F0}, {Math.Sqrt((hx - p[0]) * (hx - p[0]) + (hy - p[1]) * (hy - p[1]) + (hz - p[2]) * (hz - p[2])):F0} m away"));
        const int cells = 32;
        float size = cells * s;
        var at = new List<(float x, float z)>();
        for (float z = (float)Math.Floor((hz - radius) / size) * size; z < hz + radius; z += size)
            for (float x = (float)Math.Floor((hx - radius) / size) * size; x < hx + radius; x += size) at.Add((x, z));
        float rx0 = at.Min(a => a.x), rz0 = at.Min(a => a.z), rx1 = at.Max(a => a.x) + size, rz1 = at.Max(a => a.z) + size;
        var made = new NetsBuffers[at.Count];
        var watch = System.Diagnostics.Stopwatch.StartNew();
        Parallel.For(0, at.Count, () => new List<int>(), (q, _, ids) => { made[q] = Mesh(u, s, at[q].x, at[q].z, cells, relief, edits, ids); return ids; }, _ => { });
        watch.Stop();

        var edges = new Dictionary<(long, long), int>();
        var ends = new Dictionary<long, (float x, float y, float z)>();
        long Key(NetsBuffers b, int v)
        {
            float x = b.Verts[6 * v], y = b.Verts[6 * v + 1], z = b.Verts[6 * v + 2];
            long k = HashCode.Combine(BitConverter.SingleToInt32Bits(x), BitConverter.SingleToInt32Bits(z)) * 4294967296L ^ (uint)HashCode.Combine(BitConverter.SingleToInt32Bits(y), BitConverter.SingleToInt32Bits(x));
            ends[k] = (x, y, z);
            return k;
        }
        long tris = 0, bad = 0;
        foreach (var b in made)
        {
            int count = b.Verts.Count / 6, keep = 0;
            for (int t = 0; t < b.Tris.Count; t += 3)
            {
                if ((uint)b.Tris[t] >= count || (uint)b.Tris[t + 1] >= count || (uint)b.Tris[t + 2] >= count) { bad++; continue; }
                for (int q = 0; q < 3; q++) b.Tris[keep++] = b.Tris[t + q];
            }
            b.Tris.RemoveRange(keep, b.Tris.Count - keep);
        }
        foreach (var b in made)
            for (int t = 0; t < b.Tris.Count; t += 3)
            {
                tris++;
                long a = Key(b, b.Tris[t]), c = Key(b, b.Tris[t + 1]), d = Key(b, b.Tris[t + 2]);
                foreach (var (m, n) in new[] { (a, c), (c, d), (d, a) })
                {
                    var k = m < n ? (m, n) : (n, m);
                    edges[k] = edges.TryGetValue(k, out int had) ? had + 1 : 1;
                }
            }
        var open = edges.Where(e => e.Value == 1).Select(e => (a: ends[e.Key.Item1], b: ends[e.Key.Item2]))
            .Where(e => Math.Min(e.a.x, e.b.x) > rx0 + 2 * s && Math.Max(e.a.x, e.b.x) < rx1 - 2 * s && Math.Min(e.a.z, e.b.z) > rz0 + 2 * s && Math.Max(e.a.z, e.b.z) < rz1 - 2 * s).ToList();
        long down = 0, against = 0;
        foreach (var b in made)
            for (int t = 0; t < b.Tris.Count; t += 3)
            {
                var fold = Folded(b, t);
                if (fold.down) down++;
                if (fold.against) against++;
            }
        say($"{made.Sum(b => (long)b.Verts.Count / 6)} vertices, {down} triangles facing down, {against} facing against their normals, mesh {watch.Elapsed.TotalMilliseconds / at.Count:F2} ms per chunk on all cores");
        say($"{at.Count} chunks, {tris} triangles, {bad} with a missing vertex, open edges inside {open.Count}");
        float Off(float v, float m) => Math.Abs(v - m * (float)Math.Round(v / m));
        bool By(float x, float z, float m, float d) => Off(x, m) <= d || Off(z, m) <= d;
        int chunk = 0, tile = 0;
        foreach (var e in open)
        {
            float mx = 0.5f * (e.a.x + e.b.x), mz = 0.5f * (e.a.z + e.b.z);
            if (By(mx, mz, size, s)) chunk++;
            else if (By(mx, mz, u.Rw.TileM, s)) tile++;
        }
        say($"  open edges by a chunk border {chunk}, else by a relief tile border {tile}, elsewhere {open.Count - chunk - tile}");
        foreach (var e in open.Take(12)) say(FormattableString.Invariant($"  open {e.a.x:F2},{e.a.y:F2},{e.a.z:F2} - {e.b.x:F2},{e.b.y:F2},{e.b.z:F2}"));

        const int W = 1600, H = 900;
        float qx = p[3], qy = p[4], qz = p[5], qw = p[6], f = 0.5f * H / (float)Math.Tan(0.5 * fov * Math.PI / 180);
        var right = (x: 1 - 2 * (qy * qy + qz * qz), y: 2 * (qx * qy + qw * qz), z: 2 * (qx * qz - qw * qy));
        var up = (x: 2 * (qx * qy - qw * qz), y: 1 - 2 * (qx * qx + qz * qz), z: 2 * (qy * qz + qw * qx));
        var fwd = (x: 2 * (qx * qz + qw * qy), y: 2 * (qy * qz - qw * qx), z: 1 - 2 * (qx * qx + qy * qy));
        var depth = new float[W * H];
        var rgb = new uint[W * H];
        Array.Fill(rgb, 0x3060FFu);
        int back = 0;
        float[] sx = new float[3], sy = new float[3], iz = new float[3], wx = new float[3], wy = new float[3], wz = new float[3];
        foreach (var b in made)
            for (int t = 0; t < b.Tris.Count; t += 3)
            {
                bool ok = true;
                for (int q = 0; q < 3; q++)
                {
                    int o = 6 * b.Tris[t + q];
                    wx[q] = b.Verts[o]; wy[q] = b.Verts[o + 1]; wz[q] = b.Verts[o + 2];
                    float dx = wx[q] - p[0], dy = wy[q] - p[1], dz = wz[q] - p[2];
                    float cz = dx * fwd.x + dy * fwd.y + dz * fwd.z;
                    if (cz < 0.3f) { ok = false; break; }
                    sx[q] = 0.5f * W + f * (dx * right.x + dy * right.y + dz * right.z) / cz;
                    sy[q] = 0.5f * H - f * (dx * up.x + dy * up.y + dz * up.z) / cz;
                    iz[q] = 1f / cz;
                }
                if (!ok) continue;
                float nx = (wy[1] - wy[0]) * (wz[2] - wz[0]) - (wz[1] - wz[0]) * (wy[2] - wy[0]);
                float ny = (wz[1] - wz[0]) * (wx[2] - wx[0]) - (wx[1] - wx[0]) * (wz[2] - wz[0]);
                float nz = (wx[1] - wx[0]) * (wy[2] - wy[0]) - (wy[1] - wy[0]) * (wx[2] - wx[0]);
                float nl = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
                if (nl < 1e-9f) continue;
                float area = (sx[1] - sx[0]) * (sy[2] - sy[0]) - (sy[1] - sy[0]) * (sx[2] - sx[0]);
                if (Math.Abs(area) < 1e-9f) continue;
                bool front = nx * (p[0] - wx[0]) + ny * (p[1] - wy[0]) + nz * (p[2] - wz[0]) > 0;
                float lit = 0.25f + 0.75f * Math.Max(0f, (nx * 0.5f + ny * 0.6f + nz * 0.62f) / nl);
                float lit2 = 0.25f + 0.35f * (nx * right.x + ny * right.y + nz * right.z) / nl;
                uint g = (uint)Math.Clamp(255f * (0.6f * lit + 0.4f * Math.Max(0f, lit2 + 0.2f)), 0f, 255f);
                uint col = front ? g << 16 | g << 8 | g : 0xFF2020u;
                int x0 = Math.Max(0, (int)Math.Min(sx[0], Math.Min(sx[1], sx[2]))), x1 = Math.Min(W - 1, (int)Math.Max(sx[0], Math.Max(sx[1], sx[2])) + 1);
                int y0 = Math.Max(0, (int)Math.Min(sy[0], Math.Min(sy[1], sy[2]))), y1 = Math.Min(H - 1, (int)Math.Max(sy[0], Math.Max(sy[1], sy[2])) + 1);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float px = x + 0.5f, py = y + 0.5f;
                        float w0 = ((sx[1] - px) * (sy[2] - py) - (sy[1] - py) * (sx[2] - px)) / area;
                        float w1 = ((sx[2] - px) * (sy[0] - py) - (sy[2] - py) * (sx[0] - px)) / area;
                        float w2 = 1f - w0 - w1;
                        if (w0 < 0 || w1 < 0 || w2 < 0) continue;
                        float d = w0 * iz[0] + w1 * iz[1] + w2 * iz[2];
                        if (d <= depth[y * W + x]) continue;
                        depth[y * W + x] = d;
                        rgb[y * W + x] = col;
                    }
            }
        for (int q = 0; q < rgb.Length; q++) if (rgb[q] == 0xFF2020u) back++;
        foreach (var at2 in (picks ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var q = at2.Split(',').Select(v => int.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            if (depth[q[1] * W + q[0]] <= 0f) { say($"pixel {at2}: nothing"); continue; }
            float d = 1f / depth[q[1] * W + q[0]], a = (q[0] + 0.5f - 0.5f * W) / f, b2 = (0.5f * H - q[1] - 0.5f) / f;
            float x = p[0] + d * (fwd.x + a * right.x + b2 * up.x), y = p[1] + d * (fwd.y + a * right.y + b2 * up.y), z = p[2] + d * (fwd.z + a * right.z + b2 * up.z);
            int tiles = w.Config.Size, tx = (int)(x / u.Rw.TileM), tz = (int)(z / u.Rw.TileM), rx = Math.Min(u.Rw.Side - 1, (int)(x / u.Rw.TexelM)), rz = Math.Min(u.Rw.Side - 1, (int)(z / u.Rw.TexelM)), id = RockFalls.At(u.Rock.FallTiles, tz * tiles + tx);
            say(FormattableString.Invariant($"pixel {at2}: {d:F0} m, at {x:F1},{y:F1},{z:F1}, tile {tx},{tz} in-tile {x / u.Rw.TileM - tx:F2},{z / u.Rw.TileM - tz:F2}, texel part {x / u.Rw.TexelM - rx:F3},{z / u.Rw.TexelM - rz:F3}, formation {u.Formation[rz * u.Rw.Side + rx]} body {u.Body[rz * u.Rw.Side + rx]}, fall {id}, height {u.Detail.HeightAt(x, z):F1}"));
            if (id >= 0) say("  " + string.Join(" ", u.Rock.Falls.Slice(id * RockFalls.Floats, RockFalls.Floats).ToArray().Select(v => v.ToString("F2", CultureInfo.InvariantCulture))));
        }
        Stabby.Cli.Png.Write(png, W, H, rgb);
        say($"backface pixels {back} -> {png}");
    }
}
