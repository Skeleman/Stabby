using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static class Cliffs
    {
        public const float StepM = 16f, MarchM = 4f, MinWidthM = 20f, WidthCells = 0.6f, WidthShare = 0.4f, MinCapM = 6f, CapShrink = 0.7f, MinDropM = 8f, TaperRing = 3f, EndRing = 6f, RadiusM = 2f, MinSpanShare = 0.3f, CoastMidShare = 0.5f, CoastMinSlope = 0.6f, CoastMask = 0.5f, GradM = 3f;
        public const float FaceMinSlope = 1.2f, FaceKeepSlope = 0.6f, FaceRunM = 40f, FaceMinDropM = 45f, FaceMinHard = 0.315f, FaceKeepHard = 0.255f, FaceHardStepM = 2f, FaceClaimM = 240f, FaceMaxM = 1280f, FaceMinM = 128f;

        public static void Place(GeneratedWorld w, TerrainDetail detail, StrataField strata, List<FeatureEdit> list)
        {
            if (detail == null || w.Height == null || w.Sketch == null) return;
            var r = Rng.Stream(w.Config.Seed, "cliffs");
            foreach (var b in w.Sketch.Mesas)
            {
                float s = r.NextFloat();
                if (!b.Butte) Wall(w, detail, strata, b, s, list);
            }
            foreach (var sh in w.Sketch.Shores)
            {
                float s = r.NextFloat();
                if (sh.Cliff) Coast(w, detail, strata, sh, s, list);
            }
            Faces(w, detail, strata, list);
        }

        static void Coast(GeneratedWorld w, TerrainDetail detail, StrataField strata, ShoreSketch sh, float s, List<FeatureEdit> list)
        {
            if (w.Sketch.Cliff == null) return;
            int n = w.Config.Size, r = (int)Math.Ceiling(sh.Radius), start = -1, sea = -1;
            float cm = w.Config.CellMeters, mid = CoastMidShare * w.Config.PlateauHeight, best = float.MaxValue;
            for (int y = Math.Max(1, (int)sh.Y - r); y <= Math.Min(n - 2, (int)sh.Y + r); y++)
                for (int x = Math.Max(1, (int)sh.X - r); x <= Math.Min(n - 2, (int)sh.X + r); x++)
                {
                    int i = y * n + x;
                    float d = (x - sh.X) * (x - sh.X) + (y - sh.Y) * (y - sh.Y);
                    if (d >= best || w.Sea[i] || w.Sketch.Cliff[i] < CoastMask) continue;
                    int k = w.Sea[i - 1] ? i - 1 : w.Sea[i + 1] ? i + 1 : w.Sea[i - n] ? i - n : w.Sea[i + n] ? i + n : -1;
                    if (k < 0) continue;
                    best = d; start = i; sea = k;
                }
            if (start < 0) return;
            float px = 0.5f * ((start % n) + (sea % n)) * cm, pz = 0.5f * ((start / n) + (sea / n)) * cm;
            float sx = (sea % n) - (start % n), sz = (sea / n) - (start / n);
            int most = (int)Math.Ceiling(4f * Math.PI * sh.Radius * cm / StepM);
            if (!Line(w, detail, mid, px, pz, sx, sz, CoastMinSlope, most, i => w.Sketch.Cliff[i] >= CoastMask, out var vx, out var vz)) return;
            float hard = strata != null ? strata.Hardness(start, mid) : 0.5f, bed = strata != null ? strata.Offset(start) : 0f;
            Build(w, detail, vx, vz, false, true, Math.Max(MinWidthM, WidthCells * cm), hard, bed, s, list);
        }

        static bool Line(GeneratedWorld w, TerrainDetail detail, float mid, float px, float pz, float ux, float uz, float slope, int most, Func<int, bool> keep, out float[] vx, out float[] vz)
        {
            vx = vz = null;
            if (!OnContour(detail, mid, ref px, ref pz, ux, uz, slope)) return false;
            var back = Trace(w, detail, mid, px, pz, -1f, most, slope, keep);
            var fore = Trace(w, detail, mid, px, pz, 1f, most, slope, keep);
            int count = back.Count / 2 + 1 + fore.Count / 2;
            if (count < 4) return false;
            vx = new float[count];
            vz = new float[count];
            for (int k = 0; k < back.Count / 2; k++) { vx[k] = back[back.Count - 2 - 2 * k]; vz[k] = back[back.Count - 1 - 2 * k]; }
            int o = back.Count / 2;
            vx[o] = px; vz[o] = pz;
            for (int k = 0; k < fore.Count / 2; k++) { vx[o + 1 + k] = fore[2 * k]; vz[o + 1 + k] = fore[2 * k + 1]; }
            for (int pass = 0; pass < 2; pass++)
            {
                var nx = (float[])vx.Clone();
                var nz = (float[])vz.Clone();
                for (int i = 1; i < count - 1; i++) { nx[i] = 0.25f * vx[i - 1] + 0.5f * vx[i] + 0.25f * vx[i + 1]; nz[i] = 0.25f * vz[i - 1] + 0.5f * vz[i] + 0.25f * vz[i + 1]; }
                vx = nx; vz = nz;
            }
            return true;
        }

        static void Faces(GeneratedWorld w, TerrainDetail detail, StrataField strata, List<FeatureEdit> list)
        {
            if (strata == null || w.Sketch.Cliff == null) return;
            var r = Rng.Stream(w.Config.Seed, "stone-faces");
            int n = w.Config.Size, m = Features.MarginCells + 1, most = (int)Math.Ceiling(FaceMaxM / StepM);
            float cm = w.Config.CellMeters, full = Math.Max(MinWidthM, WidthCells * cm), run = Math.Max(FaceRunM, cm);
            var keep = new bool[n * n];
            var seeds = new List<(float score, int i, float lo, float hi)>();
            for (int y = m; y < n - m; y++)
                for (int x = m; x < n - m; x++)
                {
                    int i = y * n + x;
                    if (!Features.Dry(w, i) || w.Sketch.Cliff[i] >= CoastMask || (w.Sketch.Landmark != null && w.Sketch.Landmark[i]) || w.Sea[i - 1] || w.Sea[i + 1] || w.Sea[i - n] || w.Sea[i + n]) continue;
                    float gx = (w.Height[i + 1] - w.Height[i - 1]) / (2f * cm), gz = (w.Height[i + n] - w.Height[i - n]) / (2f * cm), g = (float)Math.Sqrt(gx * gx + gz * gz);
                    if (g < FaceKeepSlope) continue;
                    float hi = detail.HeightAt(x + run * gx / (g * cm), y + run * gz / (g * cm)), lo = detail.HeightAt(x - run * gx / (g * cm), y - run * gz / (g * cm));
                    float hard = Hardness(strata, i, lo, hi);
                    if (hard < FaceKeepHard) continue;
                    keep[i] = true;
                    if (g >= FaceMinSlope && hi - lo >= FaceMinDropM && hard >= FaceMinHard) seeds.Add(((hi - lo) * hard, i, lo, hi));
                }
            seeds.Sort((a, b) => a.score != b.score ? b.score.CompareTo(a.score) : a.i.CompareTo(b.i));
            var claimed = new bool[n * n];
            int claim = (int)Math.Ceiling(FaceClaimM / cm);
            foreach (var sd in seeds)
            {
                int i = sd.i;
                if (claimed[i]) continue;
                float s = r.NextFloat(), px = (i % n) * cm, pz = (i / n) * cm, mid = detail.Sample(px, pz);
                Slope(detail, px, pz, out float ux, out float uz);
                bool ok = Line(w, detail, mid, px, pz, ux, uz, FaceKeepSlope, most, j => keep[j], out var vx, out var vz);
                Claim(claimed, n, i % n, i / n, claim);
                if (!ok || (vx.Length - 1) * StepM < FaceMinM) continue;
                for (int k = 0; k < vx.Length; k++) Claim(claimed, n, (int)Math.Round(vx[k] / cm), (int)Math.Round(vz[k] / cm), claim);
                int c = (int)Math.Round(vz[vx.Length / 2] / cm) * n + (int)Math.Round(vx[vx.Length / 2] / cm);
                Build(w, detail, vx, vz, false, false, full, Hardness(strata, c, sd.lo, sd.hi), strata.Offset(c), s, list);
            }
        }

        static float Hardness(StrataField strata, int i, float lo, float hi)
        {
            float sum = 0f;
            int k = 0;
            for (float h = lo; h <= hi || k == 0; h += FaceHardStepM, k++) sum += strata.Hardness(i, h);
            return sum / k;
        }

        static void Claim(bool[] claimed, int n, int cx, int cy, int r)
        {
            for (int y = Math.Max(0, cy - r); y <= Math.Min(n - 1, cy + r); y++)
                for (int x = Math.Max(0, cx - r); x <= Math.Min(n - 1, cx + r); x++)
                    if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r) claimed[y * n + x] = true;
        }

        static bool OnContour(TerrainDetail detail, float mid, ref float x, ref float z, float ux, float uz, float slope)
        {
            float prev = detail.Sample(x, z) - mid, best = float.MaxValue, bx = x, bz = z;
            for (int side = -1; side <= 1; side += 2)
            {
                float a = 0f, ha = prev;
                for (float t = MarchM * 0.5f; t <= 2f * StepM; t += MarchM * 0.5f)
                {
                    float hb = detail.Sample(x + side * t * ux, z + side * t * uz) - mid;
                    if ((ha <= 0f) != (hb <= 0f))
                    {
                        float lo = a, hi = t;
                        for (int k = 0; k < 6; k++)
                        {
                            float m = 0.5f * (lo + hi);
                            if ((detail.Sample(x + side * m * ux, z + side * m * uz) - mid <= 0f) == (ha <= 0f)) lo = m; else hi = m;
                        }
                        float d = 0.5f * (lo + hi);
                        if (d < best) { best = d; bx = x + side * d * ux; bz = z + side * d * uz; }
                        break;
                    }
                    a = t; ha = hb;
                }
            }
            if (best == float.MaxValue) return false;
            x = bx; z = bz;
            return Slope(detail, x, z, out _, out _) >= slope;
        }

        static float Slope(TerrainDetail detail, float x, float z, out float gx, out float gz)
        {
            gx = (detail.Sample(x + GradM, z) - detail.Sample(x - GradM, z)) / (2f * GradM);
            gz = (detail.Sample(x, z + GradM) - detail.Sample(x, z - GradM)) / (2f * GradM);
            return (float)Math.Sqrt(gx * gx + gz * gz);
        }

        static List<float> Trace(GeneratedWorld w, TerrainDetail detail, float mid, float x, float z, float dir, int most, float slope, Func<int, bool> keep)
        {
            var pts = new List<float>();
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, x0 = x, z0 = z;
            for (int k = 0; k < most; k++)
            {
                float gl = Slope(detail, x, z, out float gx, out float gz);
                if (gl <= 0f) break;
                gx /= gl; gz /= gl;
                float nx = x + dir * StepM * gz, nz = z - dir * StepM * gx;
                if (!OnContour(detail, mid, ref nx, ref nz, gx, gz, slope)) break;
                float sx = nx - x, sz = nz - z;
                if (sx * sx + sz * sz < 0.25f * StepM * StepM) break;
                int ix = (int)Math.Round(nx / cm), iz = (int)Math.Round(nz / cm);
                if (ix < 0 || iz < 0 || ix >= n || iz >= n || !keep(iz * n + ix)) break;
                if (k > 2 && (nx - x0) * (nx - x0) + (nz - z0) * (nz - z0) < StepM * StepM) break;
                pts.Add(nx);
                pts.Add(nz);
                x = nx; z = nz;
            }
            return pts;
        }

        static void Wall(GeneratedWorld w, TerrainDetail detail, StrataField strata, MesaSketch b, float s, List<FeatureEdit> list)
        {
            float cm = w.Config.CellMeters, ext = Mesas.Extent(b), d0 = b.Cap / (2f * Mesas.CliffGrade);
            int n = w.Config.Size, per = Math.Max(3, (int)Math.Ceiling(1.6f * ext / StepM)), count = 4 * per, before = list.Count;
            if (Mesas.Dist(b, b.X, b.Z) >= d0) return;
            var rad = new float[count];
            var dx = new float[count];
            var dz = new float[count];
            for (int i = 0; i < count; i++)
            {
                int edge = i / per;
                float u = -1f + 2f * (i % per) / per, ax = edge == 0 ? 1f : edge == 1 ? -u : edge == 2 ? -1f : u, az = edge == 0 ? u : edge == 1 ? 1f : edge == 2 ? -u : -1f;
                float len = (float)Math.Sqrt(ax * ax + az * az), hi = ext + 2f * StepM, lo = 0f;
                dx[i] = ax / len;
                dz[i] = az / len;
                while (hi > MarchM && Mesas.Dist(b, b.X + dx[i] * (hi - MarchM), b.Z + dz[i] * (hi - MarchM)) >= d0) hi -= MarchM;
                lo = Math.Max(0f, hi - MarchM);
                for (int k = 0; k < 6; k++)
                {
                    float mid = 0.5f * (lo + hi);
                    if (Mesas.Dist(b, b.X + dx[i] * mid, b.Z + dz[i] * mid) < d0) lo = mid; else hi = mid;
                }
                rad[i] = 0.5f * (lo + hi);
            }
            for (int pass = 0; pass < 2; pass++)
            {
                var next = new float[count];
                for (int i = 0; i < count; i++) next[i] = 0.25f * rad[(i + count - 1) % count] + 0.5f * rad[i] + 0.25f * rad[(i + 1) % count];
                rad = next;
            }
            var vx = new float[count];
            var vz = new float[count];
            for (int i = 0; i < count; i++) { vx[i] = b.X + dx[i] * rad[i]; vz[i] = b.Z + dz[i] * rad[i]; }
            float full = Math.Min(Math.Max(MinWidthM, WidthCells * cm), WidthShare * b.Half);
            if (full < MinCapM) return;
            int ci = Math.Max(0, Math.Min(n - 1, (int)Math.Round(b.X / cm))), cj = Math.Max(0, Math.Min(n - 1, (int)Math.Round(b.Z / cm)));
            float hard = strata != null ? strata.Hardness(cj * n + ci, b.Top - 0.5f * b.Cap) : 0.5f, bed = strata != null ? strata.Offset(cj * n + ci) : 0f;
            Build(w, detail, vx, vz, true, false, full, hard, bed, s, list);
        }

        static void Build(GeneratedWorld w, TerrainDetail detail, float[] vx, float[] vz, bool closed, bool sea, float full, float hard, float bed, float s, List<FeatureEdit> list)
        {
            int count = vx.Length, before = list.Count;
            float cm = w.Config.CellMeters;
            var ux = new float[count];
            var uz = new float[count];
            var mx = new float[count];
            var mz = new float[count];
            var mitre = new float[count];
            var cap = new float[count];
            var wide = new float[count];
            var rim = new float[count];
            var foot = new float[count];
            var lip = new float[count];
            var sink = new float[count];
            var blocked = new bool[count];
            for (int i = 0; i < count; i++)
            {
                int j = closed || i < count - 1 ? (i + 1) % count : i - 1;
                float ex = vx[j] - vx[i], ez = vz[j] - vz[i], len = (float)Math.Sqrt(ex * ex + ez * ez);
                if (len < 1f) return;
                ux[i] = closed || i < count - 1 ? ex / len : -ex / len;
                uz[i] = closed || i < count - 1 ? ez / len : -ez / len;
            }
            for (int i = 0; i < count; i++)
            {
                int p = closed || i > 0 ? (i + count - 1) % count : 0;
                float dot = uz[p] * uz[i] + ux[p] * ux[i], den = 1f + dot;
                cap[i] = full;
                if (den < 0.5f) { blocked[i] = true; continue; }
                mx[i] = (uz[p] + uz[i]) / den;
                mz[i] = -(ux[p] + ux[i]) / den;
                mitre[i] = (uz[p] * ux[i] - ux[p] * uz[i]) / den;
                if (Math.Abs(mitre[i]) > FeatureEdit.CliffMaxMitre || !Open(w, vx[i], vz[i], sea, -1f)) blocked[i] = true;
                mitre[i] = Math.Max(-FeatureEdit.CliffMaxMitre, Math.Min(FeatureEdit.CliffMaxMitre, mitre[i]));
            }
            if (!closed) blocked[0] = blocked[count - 1] = true;
            var segs = new List<FeatureEdit>();
            float Sunk(int k, float[] h) => 0.5f * (rim[k] + foot[k]) + sink[k] * (h[k] - 0.5f * (rim[k] + foot[k]));
            for (bool changed = true; changed;)
            {
                changed = false;
                segs.Clear();
                for (int i = 0; i < count; i++)
                {
                    float near = float.MaxValue;
                    for (int k = 0; k < count && k <= Math.Max(2 * (int)TaperRing, (int)EndRing); k++)
                        if (blocked[(i + k) % count] || blocked[(i + count - k) % count]) { near = k; break; }
                    wide[i] = blocked[i] ? 0f : Math.Min(cap[i], full * FeatureEdit.Smooth(0f, TaperRing, near));
                    float o = FeatureEdit.CliffRimShare * wide[i];
                    rim[i] = detail.Sample(vx[i] - o * mx[i], vz[i] - o * mz[i]);
                    foot[i] = detail.Sample(vx[i] + o * mx[i], vz[i] + o * mz[i]);
                    lip[i] = Math.Max(0f, detail.Sample(vx[i] - (o + FeatureEdit.CliffLipRunM) * mx[i], vz[i] - (o + FeatureEdit.CliffLipRunM) * mz[i]) - rim[i]) / FeatureEdit.CliffLipRunM;
                    sink[i] = FeatureEdit.Smooth(0f, EndRing, near);
                    if (blocked[i]) continue;
                    if (rim[i] - foot[i] < MinDropM * wide[i] / full || !Features.DryAt(w, (vx[i] - o * mx[i]) / cm, (vz[i] - o * mz[i]) / cm) || !Open(w, vx[i] + o * mx[i], vz[i] + o * mz[i], sea, foot[i]))
                    { blocked[i] = true; changed = true; }
                }
                if (changed) continue;
                for (int i = 0; i < count; i++)
                {
                    int j = (i + 1) % count;
                    float wa = wide[i], wb = wide[j];
                    if (wa <= 0f && wb <= 0f) continue;
                    float ex = vx[j] - vx[i], ez = vz[j] - vz[i], len = (float)Math.Sqrt(ex * ex + ez * ez), d = mitre[i], f = -mitre[j];
                    if (len + (f - d) * Math.Max(wa, wb) < MinSpanShare * len || len - (f - d) * Math.Max(wa, wb) < MinSpanShare * len)
                    {
                        Shrink(i, cap, wide, blocked);
                        Shrink(j, cap, wide, blocked);
                        changed = true;
                        continue;
                    }
                    var e = new FeatureEdit
                    {
                        Kind = FeatureEdit.Add, Shape = FeatureEdit.Cliff, R = RadiusM, W = Math.Max(wa, wb), N = wa >= wb ? 1f - wb / wa : wa / wb - 1f, H = hard, S = s, Bed = bed,
                        Ax = vx[i], Ay = Sunk(i, rim), Az = vz[i], Bx = vx[j], By = Sunk(j, rim), Bz = vz[j], P = Sunk(i, foot), T = Sunk(j, foot), D = d, F = f, Above = 0.5f * (lip[i] + lip[j])
                    };
                    if (!Fits(w, detail, e, list, before)) { blocked[i] = blocked[j] = true; changed = true; continue; }
                    segs.Add(e);
                }
            }
            list.AddRange(segs);
            foreach (var e in segs)
            {
                var c = e;
                c.Kind = FeatureEdit.Carve;
                list.Add(c);
            }
        }

        static bool Open(GeneratedWorld w, float x, float z, bool sea, float h)
        {
            float cm = w.Config.CellMeters;
            if (Features.DryAt(w, x / cm, z / cm)) return true;
            int n = w.Config.Size, ix = (int)Math.Round(x / cm), iz = (int)Math.Round(z / cm);
            return sea && h < WaterQuery.SeaLevel && ix >= 0 && iz >= 0 && ix < n && iz < n && w.Sea[iz * n + ix];
        }

        public static bool Wet(GeneratedWorld w, FeatureEdit c, int i) => !Features.Dry(w, i) && !(w.Sea[i] && Math.Min(c.P, c.T) < WaterQuery.SeaLevel);

        static void Shrink(int i, float[] cap, float[] wide, bool[] blocked)
        {
            cap[i] = CapShrink * Math.Min(cap[i], Math.Max(wide[i], MinCapM));
            if (cap[i] < MinCapM) blocked[i] = true;
        }

        static bool Fits(GeneratedWorld w, TerrainDetail detail, FeatureEdit e, List<FeatureEdit> list, int before)
        {
            float edge = Features.MarginCells * w.Config.CellMeters, far = (w.Config.Size - 1) * w.Config.CellMeters - edge;
            if (e.MinX < edge || e.MinZ < edge || e.MaxX > far || e.MaxZ > far) return false;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            for (int j = Math.Max(0, (int)Math.Floor(e.MinZ / cm)); j <= Math.Min(n - 1, (int)Math.Ceiling(e.MaxZ / cm)); j++)
                for (int i = Math.Max(0, (int)Math.Floor(e.MinX / cm)); i <= Math.Min(n - 1, (int)Math.Ceiling(e.MaxX / cm)); i++)
                    if (e.CliffFrame(i * cm, j * cm, out _, out _, out _) && Wet(w, e, j * n + i)) return false;
            for (int q = 0; q < before; q++)
            {
                var o = list[q];
                if (e.MinX >= o.MaxX || e.MaxX <= o.MinX || e.MinZ >= o.MaxZ || e.MaxZ <= o.MinZ) continue;
                if (o.Shape != FeatureEdit.Cave && o.Shape != FeatureEdit.CaveRoom) return false;
                if (e.MinY < o.MaxY && e.MaxY > o.MinY) return false;
            }
            var c = e;
            c.Kind = FeatureEdit.Carve;
            for (int m = 1; m < 4; m++)
                for (int side = -1; side <= 1; side += 2)
                {
                    e.CliffPoint(0.25f * m, side, out float x, out float z);
                    float y = detail.Sample(x, z);
                    if (WorldChecks.CliffMoves(e, c, x, y - 1f, z, 1f) || WorldChecks.CliffMoves(e, c, x, y + 1f, z, -1f)) return false;
                }
            return true;
        }
    }
}
