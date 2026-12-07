using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static class Cliffs
    {
        public const float StepM = 16f, MarchM = 4f, MinWidthM = 20f, WidthCells = 0.6f, WidthShare = 0.4f, MinCapM = 6f, CapShrink = 0.7f, MinDropM = 8f, TaperRing = 3f, RadiusM = 2f, MinSpanShare = 0.3f;

        public static void Place(GeneratedWorld w, TerrainDetail detail, StrataField strata, List<FeatureEdit> list)
        {
            if (detail == null || w.Height == null || w.Sketch == null) return;
            var r = Rng.Stream(w.Config.Seed, "cliffs");
            foreach (var b in w.Sketch.Mesas)
            {
                float s = r.NextFloat();
                if (!b.Butte) Wall(w, detail, strata, b, s, list);
            }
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
            var ux = new float[count];
            var uz = new float[count];
            var mx = new float[count];
            var mz = new float[count];
            var mitre = new float[count];
            var cap = new float[count];
            var wide = new float[count];
            var rim = new float[count];
            var foot = new float[count];
            var scree = new float[count];
            var blocked = new bool[count];
            for (int i = 0; i < count; i++) { vx[i] = b.X + dx[i] * rad[i]; vz[i] = b.Z + dz[i] * rad[i]; }
            for (int i = 0; i < count; i++)
            {
                int j = (i + 1) % count;
                float ex = vx[j] - vx[i], ez = vz[j] - vz[i], len = (float)Math.Sqrt(ex * ex + ez * ez);
                if (len < 1f) return;
                ux[i] = ex / len;
                uz[i] = ez / len;
            }
            float full = Math.Min(Math.Max(MinWidthM, WidthCells * cm), WidthShare * b.Half);
            if (full < MinCapM) return;
            for (int i = 0; i < count; i++)
            {
                int p = (i + count - 1) % count;
                float dot = uz[p] * uz[i] + ux[p] * ux[i], den = 1f + dot;
                cap[i] = full;
                if (den < 0.5f) { blocked[i] = true; continue; }
                mx[i] = (uz[p] + uz[i]) / den;
                mz[i] = -(ux[p] + ux[i]) / den;
                mitre[i] = (uz[p] * ux[i] - ux[p] * uz[i]) / den;
                if (Math.Abs(mitre[i]) > FeatureEdit.CliffMaxMitre || !Features.DryAt(w, vx[i] / cm, vz[i] / cm)) blocked[i] = true;
            }
            int ci = Math.Max(0, Math.Min(n - 1, (int)Math.Round(b.X / cm))), cj = Math.Max(0, Math.Min(n - 1, (int)Math.Round(b.Z / cm)));
            float hard = strata != null ? strata.Hardness(cj * n + ci, b.Top - 0.5f * b.Cap) : 0.5f, bed = strata != null ? strata.Offset(cj * n + ci) : 0f;
            var segs = new List<FeatureEdit>();
            for (bool changed = true; changed;)
            {
                changed = false;
                segs.Clear();
                for (int i = 0; i < count; i++)
                {
                    float near = float.MaxValue;
                    for (int k = 0; k < count && k <= 2 * (int)TaperRing; k++)
                        if (blocked[(i + k) % count] || blocked[(i + count - k) % count]) { near = k; break; }
                    wide[i] = blocked[i] ? 0f : Math.Min(cap[i], full * FeatureEdit.Smooth(0f, TaperRing, near));
                    float o = FeatureEdit.CliffRimShare * wide[i];
                    rim[i] = detail.Sample(vx[i] - o * mx[i], vz[i] - o * mz[i]);
                    foot[i] = detail.Sample(vx[i] + o * mx[i], vz[i] + o * mz[i]);
                    scree[i] = Talus.Head(w, vx[i] - o * mx[i], vz[i] - o * mz[i], vx[i] + o * mx[i], vz[i] + o * mz[i], rim[i] - foot[i], o);
                    if (blocked[i]) continue;
                    if (rim[i] - foot[i] < MinDropM * wide[i] / full || !Features.DryAt(w, (vx[i] - o * mx[i]) / cm, (vz[i] - o * mz[i]) / cm) || !Features.DryAt(w, (vx[i] + o * mx[i]) / cm, (vz[i] + o * mz[i]) / cm))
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
                        Ax = vx[i], Ay = rim[i], Az = vz[i], Bx = vx[j], By = rim[j], Bz = vz[j], P = foot[i], T = foot[j], D = d, F = f, ScreeA = scree[i], ScreeB = scree[j]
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

        static void Shrink(int i, float[] cap, float[] wide, bool[] blocked)
        {
            cap[i] = CapShrink * Math.Min(cap[i], Math.Max(wide[i], MinCapM));
            if (cap[i] < MinCapM) blocked[i] = true;
        }

        static bool Fits(GeneratedWorld w, TerrainDetail detail, FeatureEdit e, List<FeatureEdit> list, int before)
        {
            float edge = Features.MarginCells * w.Config.CellMeters, far = (w.Config.Size - 1) * w.Config.CellMeters - edge;
            if (e.MinX < edge || e.MinZ < edge || e.MaxX > far || e.MaxZ > far) return false;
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
            return WorldChecks.CliffTalusFault(w, new DetailGround { Detail = detail }, e, c) == null;
        }
    }
}
