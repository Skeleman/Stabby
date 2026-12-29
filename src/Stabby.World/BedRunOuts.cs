using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        const float RunOutShare = 0.8f, RunOutStepM = 0.6f, RunOutLeadM = 4f, RunOutClearM = 2f, RunOutProbeM = 0.25f, RunOutEdgeM = 0.01f, RunOutWallM = 1f, RunOutPastM = 1f, RunOutGainM = 0.05f, RunOutTilt = 0.98f * BedClimbMost, RunOutMostM = 0.98f * BedStepMost;

        const int RunOutShares = 3;

        static readonly float[] RunOutBanks = { BenchBank, 3f, 0.75f };

        public static bool AcrossRoad(in FeatureEdit e, in RoadSegment s)
        {
            float ex = e.Bx - e.Ax, ez = e.Bz - e.Az, sx = s.X1 - s.X0, sz = s.Z1 - s.Z0, along = ex * sx + ez * sz;
            return along * along < 1e-4f * (ex * ex + ez * ez) * (sx * sx + sz * sz);
        }

        public bool OnTread(RoadSegment[] segs, float x, float z)
        {
            foreach (int k in RoadsNear(x, z, 0f))
            {
                var s = segs[k];
                float dx = s.X1 - s.X0, dz = s.Z1 - s.Z0, l2 = dx * dx + dz * dz, t = (x - s.X0) * dx + (z - s.Z0) * dz, off = (x - s.X0) * dz - (z - s.Z0) * dx, wide = s.HalfWidth + RunOutEdgeM;
                if (Trodden(s) && t >= 0f && t <= l2 && off * off <= wide * wide * l2 && l2 > 0f) return true;
            }
            return false;
        }

        bool OnRunOut(RoadSegment[] segs, float x, float z)
        {
            if (benches.Length == 0) return false;
            foreach (int q in BenchesNear(x, z, 0f))
                if (AcrossRoad(benches[q], segs[(int)benches[q].P - 1]) && benches[q].PadGap(x, z, out _) <= RunOutClearM) return true;
            return false;
        }

        public float RunOutFall(in FeatureEdit e, in PadSide s, float t) =>
            t - s.Lo < RunOutWallM && RunsOutAt(e, s, false) || s.Hi - t < RunOutWallM && RunsOutAt(e, s, true) ? EdgeRule.WorkM : 0f;

        bool RunsOutAt(in FeatureEdit e, in PadSide s, bool far)
        {
            if (!e.PadRoad || s.Side > 1 || benches.Length == 0) return false;
            (float x, float z) = far ? (e.Bx, e.Bz) : (e.Ax, e.Az);
            var road = builder.Roads()[(int)e.P - 1];
            foreach (int q in BenchesNear(x, z, 0f))
                if (benches[q].P == e.P && AcrossRoad(benches[q], road) && benches[q].PadGap(x, z, out _) <= RunOutEdgeM) return true;
            return false;
        }

        static bool RunsOut(BenchPiece p, bool far, List<BenchNode> nodes, List<BenchPiece> pieces)
        {
            var v = nodes[far ? p.B : p.A];
            int wanted = 0;
            foreach (var a in v.Arms) if (pieces[a.piece].Want) wanted++;
            return wanted == 1 && v.Arms.Count > 1 && !v.Landing && !v.Fixed;
        }

        void RunOut(RoadSegment[] segs, BenchPiece p, bool far, FeatureEdit bed, FeatureEdit[] near, float share, List<FeatureEdit> strips, out float cut, out float best)
        {
            float dx = bed.Bx - bed.Ax, dz = bed.Bz - bed.Az, len = (float)Math.Sqrt(dx * dx + dz * dz), ux = dx / len, uz = dz / len, ox = uz * bed.W, oz = -ux * bed.W, wide = segs[p.Seg].HalfWidth / bed.W;
            cut = 0f;
            float Out(float back) => far ? len - back : back;
            var worn = IsTrail(segs[p.Seg]) ? TrailPiecesOf(segs, p.Seg) : null;
            float Side(float t, float side) => PathGround(worn, bed.Ax + ux * t + side * wide * ox, bed.Az + uz * t + side * wide * oz, false);
            float Bed(float t) => bed.Ay + (bed.By - bed.Ay) * t / len;
            float Next(int i) => Out((i + 0.5f) * EdgeStepM);
            float most = RunOutTilt * bed.W * wide;
            best = float.MaxValue;
            var into = new List<FeatureEdit>();
            int banks = RunOutBanks.Length, tries = RunOutShares * banks;
            for (int c = tries - 1; c < tries * ((int)(share * len / EdgeStepM) + 1) && best > RunOutStepM; c++)
            {
                int n = c / tries, parts = n + (c / banks + 1) % RunOutShares;
                float bank = RunOutBanks[c % banks];
                var row = new List<FeatureEdit>();
                bool fits = true;
                for (int i = 0; i < n && fits; i++)
                {
                    float t = Next(i), hi = float.MinValue, lo = float.MaxValue;
                    float Ground(int back, float side) => (n - i) / (float)parts * (Side(Out((i - 0.5f * back) * EdgeStepM), side) - Bed(t));
                    float left = Math.Max(-most, Math.Min(most, Ground(1, -1f) - Ground(1, 0f))), right = Math.Max(-most, Math.Min(most, Ground(1, 1f) - Ground(1, 0f)));
                    for (int q = 0; q < 15; q++)
                    {
                        float side = 0.5f * (q % 5 - 2), over = Ground(q / 5, side) - (side < 0f ? -side * left : side * right);
                        hi = Math.Max(hi, over);
                        lo = Math.Min(lo, over);
                    }
                    float mid = Bed(t) + 0.5f * (hi + lo), x = bed.Ax + ux * t, z = bed.Az + uz * t;
                    for (int side = 0; side < 2 && fits; side++)
                    {
                        var plot = new FeatureEdit { Ax = x, Az = z, Bx = x, Bz = z, Ay = mid, By = mid, W = 0.5f * EdgeStepM, T = BenchStartT, P = bed.P, F = 4 << side };
                        if (side == 0) (plot.Ax, plot.Az, plot.Ay) = (x - ox, z - oz, mid + left / wide);
                        else (plot.Bx, plot.Bz, plot.By) = (x + ox, z + oz, mid + right / wide);
                        fits = FitInto(segs, plot, near, bank, row);
                    }
                }
                float rest = n * EdgeStepM, worst = 0f;
                if (!fits || !FitInto(segs, Shorten(bed, far ? 0f : rest, far ? rest : 0f), near, BenchBank, row)) continue;
                int from = -(int)(RunOutLeadM / RunOutProbeM), stride = (int)(EdgeStepM / RunOutProbeM), count = (int)(Math.Min(rest + RunOutPastM, len) / RunOutProbeM) - from + 1;
                var h = new float[count];
                var bare = new float[count];
                for (int q = 0; q < 5; q++)
                {
                    float side = 0.5f * (q - 2);
                    for (int j = 0; j < count; j++)
                    {
                        float t = Out((from + j) * RunOutProbeM), x = bed.Ax + ux * t + side * wide * ox, z = bed.Az + uz * t + side * wide * oz;
                        h[j] = bare[j] = OnTread(segs, x, z) ? Side(t, side) : float.NaN;
                        foreach (var e in row) h[j] = e.Lay(x, z, h[j]);
                    }
                    for (int j = stride; j < count; j++)
                    {
                        if (h[j] == bare[j] && h[j - stride] == bare[j - stride]) continue;
                        float step = Math.Abs(h[j] - h[j - stride]), natural = BedStepMost;
                        for (int k = Math.Max(stride, j - stride); k <= Math.Min(count - 1, j + stride); k++) if (Math.Abs(bare[k] - bare[k - stride]) > natural) natural = Math.Abs(bare[k] - bare[k - stride]);
                        if (step + BedStepMost - natural > worst) worst = step + BedStepMost - natural;
                    }
                }
                if (worst > best - RunOutGainM) continue;
                (best, cut) = (worst, rest);
                into = row.FindAll(e => AcrossRoad(e, segs[p.Seg]));
            }
            strips.AddRange(into);
        }

        bool FitInto(RoadSegment[] segs, FeatureEdit plot, FeatureEdit[] near, float bank, List<FeatureEdit> into)
        {
            BenchPad pad = null;
            Fit(segs, plot, ref pad, near, bank);
            if (pad.Why != null) return false;
            into.AddRange(pad.Edits);
            return true;
        }

        static FeatureEdit Shorten(FeatureEdit bed, float a, float b)
        {
            float dx = bed.Bx - bed.Ax, dy = bed.By - bed.Ay, dz = bed.Bz - bed.Az, len = (float)Math.Sqrt(dx * dx + dz * dz), fa = a / len, fb = 1f - b / len;
            (float ax, float ay, float az) = (bed.Ax, bed.Ay, bed.Az);
            (bed.Ax, bed.Ay, bed.Az) = (ax + fa * dx, ay + fa * dy, az + fa * dz);
            (bed.Bx, bed.By, bed.Bz) = (ax + fb * dx, ay + fb * dy, az + fb * dz);
            return bed;
        }

        bool RunOuts(RoadSegment[] segs, List<BenchPiece> pieces, List<BenchNode> nodes, FeatureEdit[] near, List<BenchGap> gaps)
        {
            var stepped = new bool[pieces.Count];
            Workers.For(0, pieces.Count, i =>
            {
                var p = pieces[i];
                if (!p.Want) return;
                var bed = PiecePlot(p, nodes, segs);
                float a = 0f, b = 0f, first = 0f, last = 0f;
                var strips = new List<FeatureEdit>();
                bool from = RunsOut(p, false, nodes, pieces), to = RunsOut(p, true, nodes, pieces);
                float share = from && to ? 0.5f * RunOutShare : RunOutShare;
                if (from) RunOut(segs, p, false, bed, near, share, strips, out a, out first);
                if (to) RunOut(segs, p, true, bed, near, share, strips, out b, out last);
                stepped[i] = Math.Max(first, last) > RunOutMostM;
                if (stepped[i] || a + b <= 0f) return;
                BenchPad pad = null;
                Fit(segs, Shorten(bed, a, b), ref pad, near);
                if (pad.Why != null) return;
                strips.AddRange(pad.Edits);
                p.Pad = pad;
                p.Pad.Edits = strips.ToArray();
            });
            for (int i = 0; i < pieces.Count; i++)
            {
                if (!stepped[i]) continue;
                pieces[i].Want = false;
                gaps.Add(new BenchGap { Seg = pieces[i].Seg, From = pieces[i].From, To = pieces[i].To, Why = "ends in a step" });
            }
            return Array.IndexOf(stepped, true) >= 0;
        }
    }
}
