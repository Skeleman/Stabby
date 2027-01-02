using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        const float RunOutShare = 0.8f, RunOutStepM = 0.8f, RunOutLeadM = 4f, RunOutClearM = 2f, RunOutProbeM = 0.25f, RunOutEdgeM = 0.01f, RunOutWallM = 1f, RunOutPastM = 1f, RunOutGainM = 0.05f, RunOutAsideM = 0.3f, RunOutTilt = 0.98f * BedClimbMost, RunOutMostM = 0.995f * BedStepMost;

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

        bool OnRunOut(RoadSegment[] segs, float x, float z, float clear)
        {
            if (benches.Length == 0) return false;
            foreach (int q in BenchesNear(x, z, 0f))
                if (AcrossRoad(benches[q], segs[(int)benches[q].P - 1]) && benches[q].PadGap(x, z, out _) <= clear) return true;
            return false;
        }

        bool InOneRow(in FeatureEdit e, in FeatureEdit f) => e.PadRoad && e.P == f.P && (RunOutStrip(e) || RunOutStrip(f));

        bool RunOutStrip(in FeatureEdit e) => e.W == 0.5f * EdgeStepM && AcrossRoad(e, builder.Roads()[(int)e.P - 1]);

        public float RunOutFall(in FeatureEdit e, in PadSide s, float t) =>
            t - s.Lo < RunOutWallM && RunsOutAt(e, s, false) || s.Hi - t < RunOutWallM && RunsOutAt(e, s, true) ? EdgeRule.WorkM : 0f;

        bool RunsOutAt(in FeatureEdit e, in PadSide s, bool far)
        {
            if (!e.PadRoad || s.Side > 1 || benches.Length == 0) return false;
            (float x, float z) = far ? (e.Bx, e.Bz) : (e.Ax, e.Az);
            var road = builder.Roads()[(int)e.P - 1];
            if (AcrossRoad(e, road)) return false;
            foreach (int q in BenchesNear(x, z, 0f))
                if (benches[q].P == e.P && (!benches[q].PadSeam || benches[q].W == 0.5f * EdgeStepM) && AcrossRoad(benches[q], road) && benches[q].PadGap(x, z, out _) <= RunOutEdgeM) return true;
            return false;
        }

        bool RunsOut(RoadSegment[] segs, BenchPiece p, bool far, List<BenchNode> nodes, List<BenchPiece> pieces)
        {
            var v = nodes[far ? p.B : p.A];
            if (v.Carried) return false;
            if (v.Arms.Count == 1 && !v.Landing && !v.Fixed)
            {
                var bed = p.Pad.Plot;
                float side = far ? WorldChecks.WalkStride : -WorldChecks.WalkStride, x = (far ? bed.Bx : bed.Ax) + side * p.Dx, z = (far ? bed.Bz : bed.Az) + side * p.Dz;
                return OnTread(segs, x, z) && !pieces.Exists(q => q.Want && q != p && Array.Exists(q.Pad.Edits, e => e.PadGap(x, z, out _) <= 0f));
            }
            int wanted = 0;
            foreach (var a in v.Arms) if (pieces[a.piece].Want) wanted++;
            return wanted == 1 && v.Arms.Count > 1 && !v.Landing && !v.Fixed;
        }

        FeatureEdit[] WornAt(RoadSegment[] segs, int own, float x, float z)
        {
            var worn = new List<FeatureEdit>();
            void Add(int k)
            {
                foreach (var e in TrailPiecesOf(segs, k) ?? Array.Empty<FeatureEdit>())
                    if (k == own || e.MinX < x + RunOutLeadM && e.MaxX > x - RunOutLeadM && e.MinZ < z + RunOutLeadM && e.MaxZ > z - RunOutLeadM) worn.Add(e);
            }
            Add(own);
            foreach (int k in RoadsNear(x, z, RunOutLeadM)) if (k != own) Add(k);
            return worn.Count > 0 ? worn.ToArray() : null;
        }

        static int Beyond(BenchPiece p, bool far, List<BenchNode> nodes, List<BenchPiece> pieces)
        {
            var v = nodes[far ? p.B : p.A];
            if (v.Arms.Count != 2) return 0;
            var (k, end) = pieces[v.Arms[0].piece] == p ? v.Arms[1] : v.Arms[0];
            var q = pieces[k];
            float cos = (p.Dx * q.Dx + p.Dz * q.Dz) * (far == end ? -1f : 1f), sin = Math.Abs(p.Dx * q.Dz - p.Dz * q.Dx), room = 0.5f * RunOutShare * q.Len;
            return q.Fell && cos > 0f ? (int)(Math.Min(room, RunOutAsideM / Math.Max(sin, 1e-3f)) / EdgeStepM) : 0;
        }

        void RunOut(RoadSegment[] segs, BenchPiece p, bool far, FeatureEdit bed, FeatureEdit[] near, float share, int beyond, List<FeatureEdit> strips, out float cut, out float best)
        {
            float dx = bed.Bx - bed.Ax, dz = bed.Bz - bed.Az, len = (float)Math.Sqrt(dx * dx + dz * dz), ux = dx / len, uz = dz / len, ox = uz * bed.W, oz = -ux * bed.W, wide = segs[p.Seg].HalfWidth / bed.W;
            cut = 0f;
            float Out(float back) => far ? len - back : back;
            var worn = WornAt(segs, p.Seg, far ? bed.Bx : bed.Ax, far ? bed.Bz : bed.Az);
            float Side(float t, float side) => PathGround(worn, bed.Ax + ux * t + side * wide * ox, bed.Az + uz * t + side * wide * oz, false);
            float Bed(float t) => bed.Ay + (bed.By - bed.Ay) * t / len;
            float most = RunOutTilt * bed.W * wide;
            best = float.MaxValue;
            var into = new List<FeatureEdit>();
            int banks = RunOutBanks.Length, tries = RunOutShares * banks;
            foreach (int room in beyond > 0 ? new[] { beyond, 0 } : new[] { 0 })
            {
                if (best <= RunOutMostM) break;
                for (int c = tries - 1; c < tries * (room + (int)(share * len / EdgeStepM) + 1) && best > (c / tries > room ? RunOutMostM : RunOutStepM); c++)
                {
                    int n = c / tries, past = Math.Min(n, room), flat = past == n ? 1 : 0, parts = Math.Max(1, n - flat + (c / banks + 1) % RunOutShares);
                    float bank = RunOutBanks[c % banks];
                    var row = new List<FeatureEdit>();
                    bool fits = true;
                    for (int i = 0; i < n && fits; i++)
                    {
                        float t = Out((i - past + 0.5f) * EdgeStepM), hi = float.MinValue, lo = float.MaxValue;
                        float Ground(int back, float side) => (n - flat - i) / (float)parts * (Side(Out((i - past - 0.5f * back) * EdgeStepM), side) - Bed(t));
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
                    float rest = (n - past) * EdgeStepM, worst;
                    if (!fits || !FitInto(segs, Shorten(bed, far ? 0f : rest, far ? rest : 0f), near, BenchBank, row)) continue;
                    if (Rise(row, past, rest, false) > best - RunOutGainM) continue;
                    worst = Rise(row, past, rest, true);
                    if (worst > best - RunOutGainM) continue;
                    (best, cut) = (worst, rest);
                    into = row.FindAll(e => AcrossRoad(e, segs[p.Seg]));
                }
            }
            strips.AddRange(into);

            float Rise(List<FeatureEdit> row, int past, float rest, bool walked)
            {
                int from = -(int)((RunOutLeadM + past * EdgeStepM) / RunOutProbeM), stride = (int)(EdgeStepM / RunOutProbeM), count = (int)(Math.Min(rest + RunOutPastM, len) / RunOutProbeM) - from + 1;
                float worst = 0f;
                var h = new float[count];
                var bare = new float[count];
                var ground = new DetailGround { Detail = detail };
                var grooves = new EditArray { Items = worn };
                var laid = new List<FeatureEdit>(row);
                if (worn != null) laid.AddRange(worn);
                var over = new EditArray { Items = laid.ToArray() };
                for (int q = 0; q < 5; q++)
                {
                    float side = 0.5f * (q - 2);
                    for (int j = 0; j < count; j++)
                    {
                        float t = Out((from + j) * RunOutProbeM), x = bed.Ax + ux * t + side * wide * ox, z = bed.Az + uz * t + side * wide * oz;
                        h[j] = bare[j] = !OnTread(segs, x, z) ? float.NaN : walked ? WorldChecks.SurfaceAt(this, ground, grooves, x, z) : Side(t, side);
                        if (walked && h[j] == h[j]) h[j] = WorldChecks.SurfaceAt(this, ground, over, x, z);
                        else foreach (var e in row) h[j] = e.Lay(x, z, h[j]);
                    }
                    for (int j = stride; j < count; j++)
                    {
                        if (h[j] == bare[j] && h[j - stride] == bare[j - stride]) continue;
                        float step = Math.Abs(h[j] - h[j - stride]), natural = BedStepMost;
                        for (int k = Math.Max(stride, j - stride); k <= Math.Min(count - 1, j + stride); k++) if (Math.Abs(bare[k] - bare[k - stride]) > natural) natural = Math.Abs(bare[k] - bare[k - stride]);
                        if (step + BedStepMost - natural > worst) worst = step + BedStepMost - natural;
                    }
                }
                return worst;
            }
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
            var open = new bool[2 * pieces.Count];
            for (int i = 0; i < open.Length; i++) open[i] = pieces[i / 2].Want && RunsOut(segs, pieces[i / 2], i % 2 == 1, nodes, pieces);
            Workers.For(0, pieces.Count, i =>
            {
                var p = pieces[i];
                if (!p.Want) return;
                var bed = PiecePlot(p, nodes, segs);
                float a = 0f, b = 0f, first = 0f, last = 0f;
                var strips = new List<FeatureEdit>();
                bool from = open[2 * i], to = open[2 * i + 1];
                float share = from && to ? 0.5f * RunOutShare : RunOutShare;
                if (from) RunOut(segs, p, false, bed, near, share, Beyond(p, false, nodes, pieces), strips, out a, out first);
                if (to) RunOut(segs, p, true, bed, near, share, Beyond(p, true, nodes, pieces), strips, out b, out last);
                stepped[i] = Math.Max(first, last) > RunOutMostM;
                if (stepped[i] || strips.Count == 0) return;
                BenchPad pad = null;
                Fit(segs, Shorten(bed, a, b), ref pad, near, BenchBank, p.Pad.Hold);
                if (pad.Why != null) return;
                strips.AddRange(pad.Edits);
                p.Pad = pad;
                p.Pad.Edits = strips.ToArray();
            });
            for (int i = 0; i < pieces.Count; i++)
            {
                if (!stepped[i]) continue;
                pieces[i].Want = false;
                pieces[i].Lost = true;
                gaps.Add(new BenchGap { Seg = pieces[i].Seg, From = pieces[i].From, To = pieces[i].To, Why = "ends in a step" });
            }
            return Array.IndexOf(stepped, true) >= 0;
        }
    }
}
