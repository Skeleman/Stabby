using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct WaterSample
    {
        public int Kind, Liquid;
        public float Surface, Depth, FlowX, FlowZ, Swell;

        public bool Wet => Kind != WaterQuery.None;
    }

    public sealed class WaterQuery
    {
        public const int None = 0, Sea = 1, Lake = 2, River = 3, Pool = 4, Brook = 5;
        public const float RiverLift = 0.1f, LakeLift = 0.5f, SeaLevel = 0f, LevelReachM = 6f, GrowStartM = 0.2f, GrowFullM = 0.7f, GrowJitterM = 0.2f, StillWash = 0.25f, TideTopM = 2f, SandTopM = 3.4f, SandFloorM = 0.9f, BeachNearM = 60f, BeachFarM = 180f, SandLoGrade = 0.68f, SandHiGrade = 0.87f;
        public const int SlopeReach = 8;
        public const int LakeSwellSplit = 8, LakeSwellCells = 150;
        public const float LakeSwellFullCells = 600f;
        public const float CurrentPerManning = 28f, CurrentMinSlope = 0.0005f, CurrentMax = 6f;
        public const float SeaStep = 2f, SwellLo = 4f, WayFloor = 0.002f, ViscousTime = 0.7f;
        public const int FieldTexelsPerCell = 4, WayTexels = 16;
        const float BucketM = 16f;

        readonly GeneratedWorld w;
        readonly TerrainDetail detail;
        readonly List<RiverLine> rivers;
        readonly CaveBrook[] brooks;
        readonly LiquidPool[] pools;
        readonly float[][] riverCurrent, brookCurrent;
        readonly int brookLiquid, side;
        readonly List<Mouth> mouths;
        readonly Dictionary<int, List<int>> riverCells = new Dictionary<int, List<int>>(), brookCells = new Dictionary<int, List<int>>(), poolCells = new Dictionary<int, List<int>>();

        public WaterQuery(GeneratedWorld world, TerrainDetail detail, List<RiverLine> rivers, CaveBrook[] brooks, LiquidPool[] pools)
        {
            w = world;
            this.detail = detail;
            this.rivers = rivers;
            this.brooks = brooks;
            this.pools = pools;
            mouths = Mouths(world);
            side = (int)Math.Ceiling(world.Config.Size * world.Config.CellMeters / BucketM) + 2;
            brookLiquid = world.Materials == null ? 0 : Math.Max(0, world.Materials.Liquid("water"));
            if (rivers != null)
            {
                riverCurrent = new float[rivers.Count][];
                for (int r = 0; r < rivers.Count; r++)
                {
                    var l = rivers[r];
                    int last = l.X.Length - 1;
                    var cur = riverCurrent[r] = new float[l.X.Length];
                    for (int k = 0; k <= last; k++)
                    {
                        int u = Math.Max(k - SlopeReach, 0), d = Math.Min(k + SlopeReach, last);
                        float run = Len(l.X[d] - l.X[u], l.Z[d] - l.Z[u]);
                        cur[k] = Current(l.D[k], run > 0 ? (l.S[u] - l.S[d]) / run : 0);
                    }
                    for (int k = 0; k < last; k++)
                    {
                        float pad = Math.Max(l.W[k], l.W[k + 1]);
                        Index(riverCells, Math.Min(l.X[k], l.X[k + 1]) - pad, Math.Min(l.Z[k], l.Z[k + 1]) - pad, Math.Max(l.X[k], l.X[k + 1]) + pad, Math.Max(l.Z[k], l.Z[k + 1]) + pad, r << 16 | k);
                    }
                }
            }
            if (brooks != null)
            {
                brookCurrent = new float[brooks.Length][];
                for (int b = 0; b < brooks.Length; b++)
                {
                    var q = brooks[b].Points;
                    int rows = brooks[b].Rows, st = CaveBrook.Stride, cut = brooks[b].Fall > 0 ? brooks[b].Fall : rows, end = Drawn(brooks[b]);
                    var cur = brookCurrent[b] = new float[rows];
                    for (int k = 0; k < end; k++)
                    {
                        int a = Math.Max(k - 1, k < cut ? 0 : cut) * st, z = Math.Min(k + 1, (k < cut ? cut : rows) - 1) * st;
                        float run = Len(q[z] - q[a], q[z + 2] - q[a + 2]);
                        cur[k] = Current(CaveBrooks.DepthM, run > 0 ? (q[a + 1] - q[z + 1]) / run : 0);
                    }
                    for (int k = 0; k + 1 < end; k++)
                    {
                        int o = k * st, p = o + st;
                        float pad = Math.Max(q[o + 3], q[p + 3]);
                        Index(brookCells, Math.Min(q[o], q[p]) - pad, Math.Min(q[o + 2], q[p + 2]) - pad, Math.Max(q[o], q[p]) + pad, Math.Max(q[o + 2], q[p + 2]) + pad, b << 16 | k);
                    }
                }
            }
            if (pools != null)
                for (int i = 0; i < pools.Length; i++)
                {
                    var p = pools[i];
                    Index(poolCells, p.NodeX(0), p.NodeZ(0), p.NodeX(p.Nx - 1), p.NodeZ(p.Nz - 1), i);
                }
        }

        public static int Drawn(CaveBrook b) => b.Fall >= 0 ? Math.Min(b.Fall, b.Rows) : b.Rows;

        public WaterSample Sample(float x, float z, float t) => Sample(x, z, t, float.PositiveInfinity);

        public WaterSample Sample(float x, float z, float t, float y)
        {
            var best = default(WaterSample);
            float score = float.MaxValue;
            void Offer(in WaterSample s)
            {
                if (s.Depth <= 0) return;
                float v = float.IsPositiveInfinity(y) ? -s.Surface : Math.Abs(s.Surface - y);
                if (v < score) { score = v; best = s; }
            }
            Offer(SurfaceSheet(x, z, t));
            int key = Key(x, z);
            if (rivers != null && riverCells.TryGetValue(key, out var rs))
                foreach (int id in rs) Offer(RiverAt(id >> 16, id & 0xffff, x, z));
            if (brooks != null && brookCells.TryGetValue(key, out var bs))
                foreach (int id in bs) Offer(BrookAt(id >> 16, id & 0xffff, x, z));
            if (pools != null && poolCells.TryGetValue(key, out var ps))
                foreach (int id in ps) Offer(PoolAt(pools[id], x, z));
            return best;
        }

        public const float WakeSkinM = 0.02f, WakeOverM = 0.8f;

        static bool Stands(float level, float swell, float foot, float tall) => level + swell > foot + WakeSkinM && level - swell < foot + tall + WakeOverM;

        static float SwellRise(in SwellParams p, float depth) => p.Height * WaterSwell.OpenPeak * WaterSwell.OpenScale(p, depth) + WaterSwell.ShoreAmplitude(p, depth);

        public static bool Touches(in PoolRecord p, float x, float z, float foot, float tall) => p.Edge > 0 && Len(x - p.X, z - p.Z) <= p.Edge && Stands(p.Level, 0, foot, tall);

        public static bool Touches<T, TWater>(in T g, in TWater w, float x, float z, float bed, float foot, float tall) where T : struct, ICountedCells where TWater : struct, IWaterCells
        {
            int n = g.N, ix = (int)Math.Floor(x / g.CellMeters + 0.5f), iz = (int)Math.Floor(z / g.CellMeters + 0.5f);
            var lakes = new GroundLakes<T, TWater>(g, w);
            bool lake = false;
            if (ix >= 0 && iz >= 0 && ix < n && iz < n && LakeSheet.Height(lakes, ix, iz) != float.MinValue)
            {
                lake = true;
                float lo = float.MaxValue, hi = float.MinValue;
                for (int k = Math.Max(iz - 1, 0); k <= Math.Min(iz + 1, n - 1); k++)
                    for (int i = Math.Max(ix - 1, 0); i <= Math.Min(ix + 1, n - 1); i++)
                    {
                        float h = LakeSheet.Height(lakes, i, k);
                        if (h == float.MinValue) continue;
                        lo = Math.Min(lo, h);
                        hi = Math.Max(hi, h);
                    }
                if (Stands(0.5f * (lo + hi), 0.5f * (hi - lo) + SwellRise(WaterSwell.Lake, hi - bed), foot, tall)) return true;
            }
            NearField.PieceRange(g, x, z, out int s0, out int s1);
            float edge = s1 > s0 ? WaterSwell.PlumeLift : WaterSwell.RunMax * Math.Max(0, Math.Min(1, 1 + (SeaLevel - bed) / WaterSwell.RunLand));
            if (!lake && Stands(SeaLevel, SwellRise(WaterSwell.Sea, SeaLevel - bed) + edge, foot, tall)) return true;
            for (int s = s0; s < s1; s++)
            {
                var q = g.Piece(g.PieceAt(s));
                if (NearField.InPoolWater(q, x, z) && Stands(q.Fy + RiverLift, 0, foot, tall)) return true;
                NearField.Project(q, x, z, out float d, out float t);
                float ya = RiverTop(q.Sa), yb = RiverTop(q.Sb);
                if (d <= Lerp(q.Wa, q.Wb, t) && Stands(0.5f * (ya + yb), 0.5f * Math.Abs(ya - yb), foot, tall)) return true;
            }
            for (int b = 0; b < w.BrookCount; b++)
            {
                var k = w.Brook(b);
                for (int i = 0; i < k.Count;)
                {
                    var r = w.BrookRow(k.First + i);
                    float off = Len(x - r.X, z - r.Z) - k.Half - CaveBrooks.RowM;
                    if (off <= 0 && Stands(r.Y, CaveBrooks.DepthM, foot, tall)) return true;
                    i += Math.Max(1, (int)(off / (2 * CaveBrooks.RowM)));
                }
            }
            return false;
        }

        WaterSample SurfaceSheet(float x, float z, float t)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, fx = x / cm, fz = z / cm;
            int ix = (int)Math.Floor(fx + 0.5f), iz = (int)Math.Floor(fz + 0.5f);
            bool inside = ix >= 0 && iz >= 0 && ix < n && iz < n;
            var s = default(WaterSample);
            float factor, spacing;
            if (inside && LakeHeight(w, ix, iz) != float.MinValue)
            {
                float u = fx + 0.5f - ix, v = fz + 0.5f - iz;
                var lakes = new WorldLakes(w);
                LakeCorner c00 = LakeSheet.Corner(lakes, ix, iz), c10 = LakeSheet.Corner(lakes, ix + 1, iz), c01 = LakeSheet.Corner(lakes, ix, iz + 1), c11 = LakeSheet.Corner(lakes, ix + 1, iz + 1);
                s.Kind = Lake;
                s.Liquid = Math.Max(c00.Liquid, 0);
                s.Surface = Bilinear(c00.Height, c10.Height, c01.Height, c11.Height, u, v);
                factor = Bilinear(c00.Swell, c10.Swell, c01.Swell, c11.Swell, u, v);
                spacing = cm / LakeSwellSplit;
            }
            else if (!inside || w.Sea[iz * n + ix])
            {
                s.Kind = Sea;
                s.Liquid = 0;
                s.Surface = SeaLevel + WaterSwell.PlumeLift * PlumeAt(x, z);
                factor = 1;
                spacing = SeaStep;
            }
            else return s;
            float bed = Bed(x, z);
            s.Depth = s.Surface - bed;
            if (s.Depth <= 0 || factor <= 0 || spacing <= 0) return s;
            float visc = w.Materials != null && s.Liquid < w.Materials.Liquids.Count ? w.Materials.Liquids[s.Liquid].Viscosity : 0;
            var p = s.Kind == Sea ? WaterSwell.Sea : WaterSwell.Lake;
            p.Height *= factor * (1 - visc);
            float tm = cm / FieldTexelsPerCell, wm = tm * WayTexels;
            float gx = (Bed(x + tm, z) - Bed(x - tm, z)) / (2 * tm), gz = (Bed(x, z + tm) - Bed(x, z - tm)) / (2 * tm);
            float gl = Math.Max(Len(gx, gz), 1e-4f);
            float ax = (Bed(x + wm, z) - Bed(x - wm, z)) / (2 * wm) + WaterSwell.GroupX * WayFloor, az = (Bed(x, z + wm) - Bed(x, z - wm)) / (2 * wm) + WaterSwell.GroupZ * WayFloor;
            float al = Math.Max(Len(ax, az), 1e-8f);
            s.Swell = WaterSwell.Sample(p, x, z, t * (1 - ViscousTime * visc), s.Depth, s.Depth / WaterSwell.ShaderShoreSlope, gx / gl, gz / gl, ax / al, az / al, spacing, SwellLo, out _, out _, out _);
            s.Surface += s.Swell;
            s.Depth += s.Swell;
            return s;
        }

        WaterSample RiverAt(int r, int k, float x, float z)
        {
            var l = rivers[r];
            float f = Project(l.X[k], l.Z[k], l.X[k + 1], l.Z[k + 1], x, z, out float dist, out float dx, out float dz);
            var s = default(WaterSample);
            if (dist > Lerp(l.W[k], l.W[k + 1], f)) return s;
            float c = Lerp(riverCurrent[r][k], riverCurrent[r][k + 1], f);
            s.Kind = River;
            s.Liquid = l.Liquid;
            s.Surface = Lerp(RiverTop(l.S[k]), RiverTop(l.S[k + 1]), f);
            s.Depth = s.Surface - Bed(x, z);
            s.FlowX = dx * c;
            s.FlowZ = dz * c;
            return s;
        }

        WaterSample BrookAt(int b, int k, float x, float z)
        {
            var q = brooks[b].Points;
            int o = k * CaveBrook.Stride, p = o + CaveBrook.Stride;
            float f = Project(q[o], q[o + 2], q[p], q[p + 2], x, z, out float dist, out float dx, out float dz);
            var s = default(WaterSample);
            if (dist > Lerp(q[o + 3], q[p + 3], f)) return s;
            float c = Lerp(brookCurrent[b][k], brookCurrent[b][k + 1], f);
            s.Kind = Brook;
            s.Liquid = brookLiquid;
            s.Surface = Lerp(q[o + 1], q[p + 1], f);
            s.Depth = CaveBrooks.DepthM;
            s.FlowX = dx * c;
            s.FlowZ = dz * c;
            return s;
        }

        static WaterSample PoolAt(LiquidPool p, float x, float z)
        {
            var s = default(WaterSample);
            int i = (int)Math.Round(x / ObjectField.PoolStepM) - p.I0, j = (int)Math.Round(z / ObjectField.PoolStepM) - p.J0;
            if (i < 0 || j < 0 || i >= p.Nx || j >= p.Nz) return s;
            int m = j * p.Nx + i;
            if (!p.Wet[m]) return s;
            s.Kind = Pool;
            s.Liquid = p.Liquid;
            s.Surface = p.Level;
            s.Depth = p.Level - p.Ground[m];
            return s;
        }

        float Bed(float x, float z)
        {
            if (detail != null) return detail.Sample(x, z);
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            int i = Math.Max(0, Math.Min(n - 1, (int)Math.Round(x / cm))), j = Math.Max(0, Math.Min(n - 1, (int)Math.Round(z / cm)));
            return w.HeightOf(j * n + i);
        }

        int Key(float x, float z)
        {
            int i = Math.Max(0, Math.Min(side - 1, (int)Math.Floor(x / BucketM) + 1)), j = Math.Max(0, Math.Min(side - 1, (int)Math.Floor(z / BucketM) + 1));
            return j * side + i;
        }

        void Index(Dictionary<int, List<int>> cells, float x0, float z0, float x1, float z1, int id)
        {
            int a = Key(x0, z0), b = Key(x1, z1);
            for (int j = a / side; j <= b / side; j++)
                for (int i = a % side; i <= b % side; i++)
                {
                    if (!cells.TryGetValue(j * side + i, out var list)) cells[j * side + i] = list = new List<int>();
                    list.Add(id);
                }
        }

        static float Project(float ax, float az, float bx, float bz, float x, float z, out float dist, out float dx, out float dz)
        {
            float ex = bx - ax, ez = bz - az, ll = ex * ex + ez * ez;
            float f = ll > 0 ? Math.Max(0, Math.Min(1, ((x - ax) * ex + (z - az) * ez) / ll)) : 0;
            dist = Len(ax + ex * f - x, az + ez * f - z);
            float l = (float)Math.Sqrt(ll);
            dx = l > 0 ? ex / l : 0;
            dz = l > 0 ? ez / l : 0;
            return f;
        }

        static float Len(float x, float z) => (float)Math.Sqrt(x * x + z * z);
        static float Lerp(float a, float b, float f) => a + (b - a) * f;
        static float Bilinear(float a00, float a10, float a01, float a11, float u, float v) => Lerp(Lerp(a00, a10, u), Lerp(a01, a11, u), v);

        public static float Current(float depth, float slope) => Math.Min(CurrentPerManning * (float)FMath.Pow(Math.Max(depth, 0.05f), 2.0 / 3.0) * (float)Math.Sqrt(Math.Max(slope, CurrentMinSlope)), CurrentMax);

        public const float PlumeMinM = 90f, PlumeWidths = 6f, PlumeInlandWidths = 3f, PlumeEntry = 1.2f, PlumeFlare = 1.5f, PlumeTail = 0.25f, PlumeSpeedMax = 3f, PlumeRibbonMinHalfM = 6f;
        public const int PlumeDirCells = 4;

        public struct Mouth
        {
            public float X, Z, DirX, DirZ, HalfW, Speed;
            public int River, Knot;

            public float Rib => Math.Max(HalfW, PlumeRibbonMinHalfM);
            public float Reach => Math.Max(PlumeMinM, PlumeWidths * 2 * Rib);
            public float Inland(float cm) => CoverInland(Rib, cm);
            public float Radius(float cm) => Math.Max(Reach, Inland(cm)) + Rib * (PlumeEntry + PlumeFlare) + cm;

            public float Weight(float x, float z, float cm, out float t)
            {
                float rib = Rib, ox = x - X, oz = z - Z, a = ox * DirX + oz * DirZ, c = Math.Abs(oz * DirX - ox * DirZ), reach = Reach;
                t = Math.Max(a, 0) / reach;
                if (a < -Inland(cm) || a > reach) return 0;
                return (1 - Grid.Smoothstep(0.6f, 1f, c / (rib * (PlumeEntry + PlumeFlare * t) + cm))) * (1 - Grid.Smoothstep(0.4f, 1f, t));
            }
        }

        public static float CoverInland(float rib, float cm) => PlumeInlandWidths * 2 * rib + 2 * cm;
        public static float CoverPad(float cm) => 2 * cm;
        public static float RiverTop(float stage) => Math.Max(stage + RiverLift, SeaLevel + WaterSwell.PlumeLift);

        float PlumeAt(float x, float z)
        {
            float cm = w.Config.CellMeters;
            int i = (int)Math.Floor(x / cm), k = (int)Math.Floor(z / cm);
            float a = 0, b = 0, c = 0, d = 0;
            foreach (var m in mouths)
            {
                if (Len(x - m.X, z - m.Z) > m.Radius(cm) + 2 * cm) continue;
                a = Math.Max(a, m.Weight(i * cm, k * cm, cm, out _));
                b = Math.Max(b, m.Weight((i + 1) * cm, k * cm, cm, out _));
                c = Math.Max(c, m.Weight(i * cm, (k + 1) * cm, cm, out _));
                d = Math.Max(d, m.Weight((i + 1) * cm, (k + 1) * cm, cm, out _));
            }
            return Bilinear(a, b, c, d, x / cm - i, z / cm - k);
        }

        public static List<Mouth> Mouths(GeneratedWorld w)
        {
            var list = new List<Mouth>();
            if (w.Water == null || w.Sea == null) return list;
            float cm = w.Config.CellMeters;
            for (int river = 0; river < w.Water.Rivers.Count; river++)
            {
                var r = w.Water.Rivers[river];
                if (r.End != RiverEnd.Sea || r.Cells.Count < 2) continue;
                int k = 0;
                while (k < r.Cells.Count - 1 && !w.Sea[r.Cells[k]]) k++;
                if (k == 0) continue;
                int j = Math.Max(0, k - PlumeDirCells * w.Config.ReferenceStride), u = k - 1;
                float dx = (r.X[k] - r.X[j]) * cm, dz = (r.Y[k] - r.Y[j]) * cm, len = Len(dx, dz);
                if (len < 1e-3f) continue;
                float slope = Math.Max(0, r.Surface[j] - r.Surface[k]) / len;
                list.Add(new Mouth { X = r.X[k] * cm, Z = r.Y[k] * cm, DirX = dx / len, DirZ = dz / len, HalfW = 0.5f * r.Width[u], Speed = Current(r.Depth[u], slope), River = river, Knot = k });
            }
            return list;
        }

        public static byte[] Plume(GeneratedWorld w, List<Mouth> mouths)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var px = new byte[n * n * 4];
            for (int q = 0; q < n * n; q++) { px[4 * q] = 128; px[4 * q + 1] = 128; }
            foreach (var m in mouths)
            {
                float r = m.Radius(cm);
                int x0 = Math.Max(0, (int)((m.X - r) / cm)), x1 = Math.Min(n - 1, (int)((m.X + r) / cm) + 1);
                int z0 = Math.Max(0, (int)((m.Z - r) / cm)), z1 = Math.Min(n - 1, (int)((m.Z + r) / cm) + 1);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int q = z * n + x;
                        byte b = ToByte(m.Weight(x * cm, z * cm, cm, out float t));
                        if (b <= px[4 * q + 2]) continue;
                        float sp = m.Speed * Lerp(1, PlumeTail, t) / PlumeSpeedMax;
                        px[4 * q] = ToByte(0.5f + 0.5f * Math.Max(-1, Math.Min(1, m.DirX * sp)));
                        px[4 * q + 1] = ToByte(0.5f + 0.5f * Math.Max(-1, Math.Min(1, m.DirZ * sp)));
                        px[4 * q + 2] = b;
                    }
                Cover(w, m, px);
            }
            return px;
        }

        static void Cover(GeneratedWorld w, in Mouth m, byte[] px)
        {
            var r = w.Water.Rivers[m.River];
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, rib = m.Rib, pad = rib + 1.5f * cm, left = m.Inland(cm);
            for (int k = m.Knot; k > 0 && left > 0; k--)
            {
                float ax = r.X[k - 1] * cm, az = r.Y[k - 1] * cm, bx = r.X[k] * cm, bz = r.Y[k] * cm;
                int x0 = Math.Max(0, (int)((Math.Min(ax, bx) - pad) / cm)), x1 = Math.Min(n - 1, (int)((Math.Max(ax, bx) + pad) / cm) + 1);
                int z0 = Math.Max(0, (int)((Math.Min(az, bz) - pad) / cm)), z1 = Math.Min(n - 1, (int)((Math.Max(az, bz) + pad) / cm) + 1);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int q = z * n + x;
                        if (w.Sea[q]) continue;
                        Project(ax, az, bx, bz, x * cm, z * cm, out float d, out _, out _);
                        px[4 * q + 3] = Math.Max(px[4 * q + 3], ToByte(1 - Grid.Smoothstep(rib + 0.5f * cm, pad, d)));
                    }
                left -= Len(bx - ax, bz - az);
            }
        }

        public static int PlumeTile(byte[] px, int i) => px[4 * i] == 128 && px[4 * i + 1] == 128 && px[4 * i + 2] == 0 && px[4 * i + 3] == 0 ? 0 : 1;

        static byte ToByte(float v) => (byte)Math.Max(0, Math.Min(255, (int)(v * 255 + 0.5f)));

        public static int LakeOf(Hydrology hy, int i) => hy.Lake(i) >= 0 ? hy.Lake(i) : hy.Cover(i);

        public static float LakeReferenceCells(WorldConfig c, Lake l) => l.Cells.Count / (float)(c.ReferenceStride * c.ReferenceStride);

        public static float LakeSwell(WorldConfig c, Lake l)
        {
            float size = LakeReferenceCells(c, l);
            return size < LakeSwellCells ? 0 : Math.Min(1, (float)Math.Sqrt(size / LakeSwellFullCells));
        }

        public static float LakeHeight(GeneratedWorld world, int x, int y) => LakeSheet.Height(new WorldLakes(world), x, y);

        public static float Growth(float aboveWater, float jitter)
        {
            float t = Math.Min(1, Math.Max(0, (aboveWater + GrowJitterM * Math.Min(1, Math.Max(-1, jitter)) - GrowStartM) / (GrowFullM - GrowStartM)));
            return t * t * (3 - 2 * t);
        }

        public static float Tide(float level) => StillWash + (1 - StillWash) * Math.Min(1, Math.Max(0, 1 - level / TideTopM));

        public static float Beach(float seaDistanceM) => Grid.Smoothstep(BeachFarM, BeachNearM, seaDistanceM);

        public static float[] BeachGrid(GeneratedWorld w)
        {
            var b = new float[w.Sea.Length];
            for (int i = 0; i < b.Length; i++) b[i] = Beach(w.ShoreM(i)) * Sand(w, i);
            return b;
        }

        public static int ShoreTile(float level, float beach) => level != 0 ? 1 : beach == 0 ? 0 : beach == 1 ? -1 : 1;

        public static float Sand(GeneratedWorld w, int i)
        {
            return w.Sea[i] ? 1 : Grid.Smoothstep(Sediment.GravelGrade, SandLoGrade, Grade(w, i)) * Washed(Grade(w, i));
        }

        static float Washed(float grade) => Grid.Smoothstep(Sediment.SiltGrade, SandHiGrade, grade);

        public static float Wash(float height, float seaDistanceM, float grade) => Grid.Smoothstep(SandTopM, SandFloorM, height) * Beach(seaDistanceM) * Washed(grade);

        static float Grade(GeneratedWorld w, int i) => w.Rest == null ? 0 : w.Rest[i] / 255f;

        public static bool Grows(GeneratedWorld w, int x, int y, float height)
        {
            float level = Math.Max(SeaLevel, LakeHeight(w, x, y));
            return Growth((height - level) / Tide(level), 0) * (1f - Wash(w, x, y, height)) >= 0.5f;
        }

        public static float Wash(GeneratedWorld w, int x, int y, float height)
        {
            int i = y * w.Config.Size + x;
            float wash = height < SandTopM ? Wash(height, w.ShoreM(i), Grade(w, i)) : 0;
            return wash > 0 && LakeHeight(w, x, y) <= SeaLevel ? wash : 0;
        }

        public static float[] LevelGrid(GeneratedWorld w)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var level = new float[n * n];
            Workers.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                    level[y * n + x] = Math.Max(0, LakeHeight(w, x, y));
            });
            float[] still = (float[])level.Clone(), near = new float[n * n];
            Array.Fill(near, float.MaxValue);
            foreach (var r in w.Water.Rivers)
                for (int k = 0; k < r.Cells.Count; k++)
                {
                    float s = Hydrology.Stage(w.Config, r, k) + RiverLift;
                    int reach = (int)Math.Ceiling(Math.Max(r.Width[k] * 0.5f, LevelReachM) / cm);
                    int cx = (int)Math.Round(r.X[k]), cy = (int)Math.Round(r.Y[k]);
                    for (int y = Math.Max(cy - reach, 0); y <= Math.Min(cy + reach, n - 1); y++)
                        for (int x = Math.Max(cx - reach, 0); x <= Math.Min(cx + reach, n - 1); x++)
                        {
                            float d = (x - r.X[k]) * (x - r.X[k]) + (y - r.Y[k]) * (y - r.Y[k]);
                            if (d >= near[y * n + x]) continue;
                            near[y * n + x] = d;
                            level[y * n + x] = Math.Max(still[y * n + x], s);
                        }
                }
            return level;
        }
    }
}
