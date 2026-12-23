using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class RockSlabs
    {
        public const float SheetThin = 0.5f, SheetThick = 2f, SheetWideLo = 5f, SheetWideHi = 25f, SheetTail = 1.1f, SheetTallLo = 0.6f, SheetTallHi = 1.3f, SheetFaceShare = 0.6f, SheetArchLo = 0.25f, SheetArchHi = 0.6f, SheetSideLean = 0.25f, SheetTopLean = 0.8f, SheetFlareLo = 0.2f, SheetFlareHi = 1.5f, SheetOpenLo = 1.5f, SheetOpenHi = 3f, SheetFitShare = 0.7f, SheetBareShare = 0.35f, SheetBulgeM = 1.5f, SheetBulgeShare = 0.06f, SheetReachM = 6f;
        public const int SheetTries = 6, SheetGrid = 7, UnhungRounds = 3;

        static float Bulge(TerrainDetail d, FallSpot p)
        {
            float x = SheetReachM * p.Hx, z = SheetReachM * p.Hz, h = High(d, p.X, p.Z), slope = Slope(d, p.X, p.Z, BlockTangentM, out _, out _);
            float down = h - 0.5f * (High(d, p.X + 0.5f * x, p.Z + 0.5f * z) + High(d, p.X - 0.5f * x, p.Z - 0.5f * z)), side = h - 0.5f * (High(d, p.X - z, p.Z + x) + High(d, p.X + z, p.Z - x));
            return (down + side) / (float)Math.Sqrt(1f + slope * slope);
        }

        static bool Quadric(TerrainDetail d, float cx, float cy, float cz, in Plane o, in Plane a, in Plane up, float wide, float tall, float[] off, double[] fit)
        {
            float reach = 0.35f * Math.Max(wide, tall) + 2f;
            var m = new double[6, 7];
            for (int j = 0; j < SheetGrid; j++)
                for (int i = 0; i < SheetGrid; i++)
                {
                    float u = (i / (SheetGrid - 1f) - 0.5f) * wide, v = (j / (SheetGrid - 1f) - 0.5f) * tall;
                    float x = cx + u * a.X + v * up.X, y = cy + u * a.Y + v * up.Y, z = cz + u * a.Z + v * up.Z, lo = -reach, hi = reach;
                    if (High(d, x + lo * o.X, z + lo * o.Z) < y + lo * o.Y || High(d, x + hi * o.X, z + hi * o.Z) > y + hi * o.Y) return false;
                    for (int t = 0; t < 7; t++)
                    {
                        float at = 0.5f * (lo + hi);
                        if (High(d, x + at * o.X, z + at * o.Z) > y + at * o.Y) lo = at; else hi = at;
                    }
                    float s = off[j * SheetGrid + i] = 0.5f * (lo + hi);
                    var row = new double[] { 1, u, v, u * u, u * v, v * v, s };
                    for (int p = 0; p < 6; p++) for (int q = 0; q < 7; q++) m[p, q] += row[p] * row[q];
                }
            for (int p = 0; p < 6; p++)
            {
                if (Math.Abs(m[p, p]) < 1e-9) return false;
                for (int q = p + 1; q < 6; q++)
                {
                    double k = m[q, p] / m[p, p];
                    for (int c = p; c < 7; c++) m[q, c] -= k * m[p, c];
                }
            }
            for (int p = 5; p >= 0; p--)
            {
                double s = m[p, 6];
                for (int q = p + 1; q < 6; q++) s -= m[p, q] * fit[q];
                fit[p] = s / m[p, p];
            }
            return true;
        }

        static void Frame3(ref Plane o, out int code, out Plane a, out Plane up)
        {
            code = FeatureEdit.OctCode(-o.X, -o.Y, -o.Z);
            FeatureEdit.OctNormal(code, out float nx, out float ny, out float nz);
            o = new Plane { X = -nx, Y = -ny, Z = -nz };
            FeatureEdit.Along(o.X, o.Z, out float ax, out float az);
            a = new Plane { X = ax, Z = az };
            up = new Plane { X = -az * o.Y, Y = az * o.X - ax * o.Z, Z = ax * o.Y };
        }

        static Bite Sheeted(GeneratedWorld w, TerrainDetail d, RockMass mass, List<Bite> bites, List<FallSpot> spots, FallSpot at, FormationDef formation, float pad, float volumeMost, float rough, ref Rng r)
        {
            float[] vx = new float[CornerMost], vy = new float[CornerMost], vz = new float[CornerMost], off = new float[SheetGrid * SheetGrid];
            var fit = new double[6];
            for (int t = 0; t < SheetTries; t++)
            {
                float wide = Math.Min(SheetWideHi, SheetWideLo * (float)FMath.Pow(Math.Max(1e-3f, r.NextFloat()), -1f / SheetTail)), tall = wide * r.Range(SheetTallLo, SheetTallHi), most = SheetFaceShare * (at.Top - at.Foot);
                if (tall > most) { wide *= most / tall; tall = most; }
                float thick = Math.Max(SheetThin, Math.Min(SheetThick, r.Range(0.5f, 1.1f) * (float)Math.Sqrt(wide / 10f))) * formation.SheetM, over0 = (float)Math.Sqrt(Math.Max(1f, 0.8f * wide * tall * thick / volumeMost));
                wide /= over0;
                tall /= over0;
                if (wide < SheetWideLo) continue;
                float slope = Slope(d, at.X, at.Z, 0.4f * wide, out float gx, out float gz), l = (float)Math.Sqrt(1f + slope * slope);
                if (slope < 1f) return null;
                var o = new Plane { X = -gx / l, Y = 1f / l, Z = -gz / l };
                Frame3(ref o, out int code, out var a, out var up);
                float lift = 0.5f * tall - 1f, across = r.Range(-0.3f, 0.3f) * wide;
                float cx = at.X + lift * up.X + across * a.X, cy = at.Y + lift * up.Y + across * a.Y, cz = at.Z + lift * up.Z + across * a.Z;
                if (!Quadric(d, cx, cy, cz, o, a, up, wide, tall, off, fit)) continue;
                o = CrackSets.Unit(o, a, up, -(float)fit[1], -(float)fit[2]);
                Frame3(ref o, out code, out a, out up);
                if (!Quadric(d, cx, cy, cz, o, a, up, wide, tall, off, fit)) continue;
                float base0 = (float)fit[0], uu = (float)fit[3], uv = (float)fit[4], vv = (float)fit[5], rise = Math.Min(0.6f * tall, r.Range(SheetArchLo, SheetArchHi) * wide), arch = 4f * rise / (wide * wide), front = 0f, dip = 0f, missed = 0f, depth = 0f;
                int bare = 0;
                for (int j = 0; j < SheetGrid; j++)
                    for (int i = 0; i < SheetGrid; i++)
                    {
                        float u = (i / (SheetGrid - 1f) - 0.5f) * wide, v = (j / (SheetGrid - 1f) - 0.5f) * tall, curve = uu * u * u + uv * u * v + vv * v * v, over = off[j * SheetGrid + i] - base0;
                        front = Math.Max(front, over);
                        dip = Math.Max(dip, -curve);
                        missed = Math.Max(missed, over - curve);
                        float deep = Math.Max(0f, over - curve + thick);
                        depth += deep / off.Length;
                        if (deep < SheetBareShare * thick) bare++;
                    }
                if (missed > SheetFitShare * thick + 0.6f || bare > off.Length / 4) continue;
                float x0 = cx + base0 * o.X, y0 = cy + base0 * o.Y, z0 = cz + base0 * o.Z;
                var p = new Poly { Cx = x0, Cy = y0, Cz = z0 };
                void Edge(in Plane e, in Plane side, float far, float leans, float flareLo, float flareHi, ref Rng rr)
                {
                    float lean = rr.Range(-leans, leans), roll = rr.NextFloat(), flare = flareLo + (flareHi - flareLo) * roll * roll, x = e.X + lean * side.X - flare * o.X, y = e.Y + lean * side.Y - flare * o.Y, z = e.Z + lean * side.Z - flare * o.Z, m = (float)Math.Sqrt(x * x + y * y + z * z);
                    p.Raw(x / m, y / m, z / m, far / m);
                }
                p.Raw(-o.X, -o.Y, -o.Z, thick);
                Edge(up, a, 0.5f * tall, SheetTopLean, SheetFlareLo, SheetFlareHi, ref r);
                p.Raw(o.X, o.Y, o.Z, front + pad);
                Edge(new Plane { X = -a.X, Y = -a.Y, Z = -a.Z }, up, 0.5f * wide, SheetSideLean, SheetFlareLo, SheetFlareHi, ref r);
                Edge(a, up, 0.5f * wide, SheetSideLean, SheetFlareLo, SheetFlareHi, ref r);
                Edge(new Plane { X = -up.X, Y = -up.Y, Z = -up.Z }, a, 0.5f * tall, SheetSideLean, SheetOpenLo, SheetOpenHi, ref r);
                var whole = p.Copy();
                whole.P[0].O += dip;
                int n = Corners(whole.P, whole.N, vx, vy, vz);
                if (n < 4) continue;
                Box(vx, vy, vz, n, out float bx0, out float by0, out float bz0, out float bx1, out float by1, out float bz1);
                if (Math.Max(bx1 - bx0, Math.Max(by1 - by0, bz1 - bz0)) > BlockLoose * (wide + BlockCapM)) continue;
                float far0 = 0f;
                for (int k = 0; k < p.N; k++) far0 = Math.Max(far0, Math.Abs(p.P[k].O));
                var e = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Block, R = 0.5f, Above = rough, P = x0, T = y0, D = z0, S = far0 / FeatureEdit.BlockOffsetMost, Coarse = wide, W = thick, H = thick, Ax = x0 + bx0, Ay = y0 + by0, Az = z0 + bz0, Bx = x0 + bx1, By = y0 + by1, Bz = z0 + bz1 };
                for (int k = 0; k < p.N; k++) e.SetBlockPlane(k, FeatureEdit.OctCode(p.P[k].X, p.P[k].Y, p.P[k].Z), (int)Math.Round(p.P[k].O / e.S));
                e.SetCurve(uu, uv, vv, arch);
                var bite = new Bite { Poly = p, Scar = e, Out = o, At = at, Volume = 0.8f * wide * tall * depth };
                var near = new List<FallSpot>();
                int held = 0, gone = 0;
                foreach (var q in spots)
                {
                    if (Math.Abs(q.X - x0) > wide + FallFinM || Math.Abs(q.Y - y0) > tall + FallFinM || Math.Abs(q.Z - z0) > wide + FallFinM) continue;
                    near.Add(q);
                    if (!bite.Holds(q.X, q.Y, q.Z, 0f)) continue;
                    held++;
                    if (q.Gone) gone++;
                }
                if (held < 3 || gone > SheetBareShare * held || Fins(bite, p, near)) continue;
                float lx = x0 - 0.5f * tall * up.X, ly = y0 - 0.5f * tall * up.Y, lz = z0 - 0.5f * tall * up.Z, hx = x0 + 0.5f * tall * up.X, hy = y0 + 0.5f * tall * up.Y, hz = z0 + 0.5f * tall * up.Z;
                bite.Cause = Why(w, d, mass, bites, at, lx, ly, lz, hx, hy, hz) & ~(FallCause.Lip | FallCause.Corner);
                if (ly - at.Foot < FallLipM) bite.Cause |= FallCause.Foot;
                if (-(uu * wide * wide + vv * tall * tall) / 4f > SheetBulgeShare * wide) bite.Cause |= FallCause.Bulge;
                if (bite.Cause != FallCause.None) return bite;
            }
            return null;
        }

        static int Unhung(GeneratedWorld w, TerrainDetail d, CrackSets net, Bite b, FeatureEdit scar, List<FeatureEdit> scars, float round, ref Rng r, RockPile laid, List<FeatureEdit> into)
        {
            float sm = NearField.NodeStep(0);
            int count = 0;
            for (int t = 0; t < UnhungRounds; t++)
            {
                FeatureEdit.FloatBox(scar, sm, out float x0, out float z0, out float x1, out float z1);
                var near = new List<FeatureEdit>();
                foreach (var e in scars) if (e.MaxX > x0 && e.MinX < x1 && e.MaxZ > z0 && e.MinZ < z1) near.Add(e);
                if (!FeatureEdit.Floats(d, near, scar, sm, out float ax, out float ay, out float az, out float bx, out float by, out float bz, out int nodes)) return count;
                var p = new Poly { Cx = 0.5f * (ax + bx), Cy = 0.5f * (ay + by), Cz = 0.5f * (az + bz) };
                float hx = 0.5f * (bx - ax) + 0.7f * sm, hy = 0.5f * (by - ay) + 0.7f * sm, hz = 0.5f * (bz - az) + 0.7f * sm;
                p.Raw(1f, 0f, 0f, hx);
                p.Raw(-1f, 0f, 0f, hx);
                p.Raw(0f, 1f, 0f, hy);
                p.Raw(0f, -1f, 0f, hy);
                p.Raw(0f, 0f, 1f, hz);
                p.Raw(0f, 0f, -1f, hz);
                if (!Emit(p.Copy(), FeatureEdit.Carve, 0f, float.MaxValue, out var cut)) return count;
                cut.R = scar.R;
                cut.Coarse = cut.By - cut.Ay;
                scars.Add(cut);
                into.Add(cut);
                count++;
                Shed(w, d, net, new Bite { Poly = p, Out = b.Out, At = b.At, Volume = nodes * sm * sm * sm }, round, ref r, laid, into);
            }
            return count;
        }
    }
}
