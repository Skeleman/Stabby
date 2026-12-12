using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Stabby.World
{
    public sealed class RockBody
    {
        public const byte Intrusion = 0, Dike = 1, Caprock = 2, Tilted = 3, Basin = 4, Clear = 5;
        public static readonly string[] KindNames = { "intrusion", "dike", "caprock", "tilted", "basin", "clear" };
        public byte Kind;
        public RockKind Rock;
        public float X, Y, X2, Y2, R, Lo = float.MinValue, Hi = float.MaxValue, Hard, Ragged, Inner, Z0, Dip, Span, Flare;
        public int Bx, By;
        public uint Seed;

        public void MinMax(float cm, out float x0, out float y0, out float x1, out float y1)
        {
            float reach = Kind == Intrusion && Span > 0 ? R * RockMass.FlareMax : Kind == Dike && Dip != 0 ? R + RockMass.ShiftMaxM / cm : R;
            float pad = reach * (1 + Ragged) + RockMass.EdgeNoiseM / cm;
            x0 = Math.Min(X, X2) - pad; x1 = Math.Max(X, X2) + pad;
            y0 = Math.Min(Y, Y2) - pad; y1 = Math.Max(Y, Y2) + pad;
        }
    }

    public sealed class RockMass
    {
        public const float StockRadiusM = 700f, StockHardness = 0.78f, DikeLengthM = 2600f, DikeWidthM = 110f, DikeHardness = 0.8f;
        public const float SheetThicknessM = 40f, SheetHardness = 0.75f, BasaltFloorM = 15f, BasaltSheetM = 80f, BasaltHardness = 0.78f, PlumeRadiusM = 1500f;
        public const float BedThicknessM = 8f, BedHardness = 0.7f, BasinHardness = 0.05f, FadeM = 3f, BedFadeM = 2f, RaggedWavelengthM = 1600f;
        public const float EdgeNoiseM = 60f, EdgeWavelengthM = 160f, StockEdge = 0.8f, DikeEdge = 0.7f, CapEdge = 0.6f;
        public const float DomeTopLoM = 400f, DomeTopHiM = 1300f, DomeSpanLoM = 150f, DomeSpanHiM = 700f, FlarePerKm = 0.6f, FlareMax = 1.6f;
        public const float DipMax = 1.2f, DipBaseLoM = 200f, DipBaseHiM = 900f, ShiftMaxM = 500f;
        public const float CoastCapFloor = 0.5f, JointContrast = 0.18f;
        public const int MaxBodies = 512;
        const float BandStepM = 0.5f, BandBlendM = 4f;
        static readonly string[] AridBiomes = { "reg", "hamada", "cold-desert", "shrubland", "steppe", "savanna" };
        static readonly string[] MountainBiomes = { "alpine", "scree", "tundra" };
        static readonly string[] BasinBiomes = { "wetland", "bog", "mangrove", "meadow" };

        readonly int n, f;
        readonly float fineCm, period, edgeCells;
        readonly uint edgeSeed;
        readonly float[] joint;
        public readonly Joints Joints;
        readonly List<RockBody> bodies;
        readonly float[] off, band;
        readonly float norm;
        readonly int[] start;
        readonly short[] which;
        readonly float[] part;
        readonly float[] lift, fold, pluton;
        readonly float rate, plutonHard, plutonFade;

        public float Years { get; set; }

        public static List<RockBody> Place(WorldConfig c, MaterialLibrary lib, WorldSketch s, float[] h)
        {
            int n = c.Size;
            float cm = c.CellMeters;
            var list = new List<RockBody>();
            foreach (var sh in s.Shores)
                if (sh.Cliff)
                    list.Add(new RockBody { Kind = RockBody.Caprock, Rock = RockKind.Limestone, X = sh.X, Y = sh.Y, X2 = sh.X, Y2 = sh.Y, R = sh.Radius, Lo = CoastCapFloor * c.PlateauHeight, Hard = c.CaprockHardness });
            foreach (var sh in s.Shores)
                if (!sh.Cliff)
                    list.Add(new RockBody { Kind = RockBody.Clear, Rock = RockKind.Limestone, X = sh.X, Y = sh.Y, X2 = sh.X, Y2 = sh.Y, R = sh.Radius, Inner = 0.6f });
            foreach (var hl in s.Highlands)
            {
                float clear = hl.Plateau ? 1.4f : 1.6f;
                list.Add(new RockBody { Kind = RockBody.Clear, Rock = RockKind.Limestone, X = hl.X, Y = hl.Y, X2 = hl.X, Y2 = hl.Y, R = hl.Radius * (clear + 0.4f), Inner = clear / (clear + 0.4f) });
            }
            foreach (var hl in s.Highlands)
                if (!hl.Plateau && !c.PlateUplift)
                    list.Add(new RockBody { Kind = RockBody.Intrusion, Rock = RockKind.Granite, X = hl.X, Y = hl.Y, X2 = hl.X, Y2 = hl.Y, R = hl.Radius, Hard = c.SummitHardness });

            var ri = Rng.Stream(c.Seed, "rock-intrusion");
            foreach (var r in s.Ranges)
            {
                if (r.X.Length == 0) continue;
                for (int k = ri.Range(0, 3); k > 0; k--)
                {
                    int p = ri.Range(0, r.X.Length);
                    float rad = StockRadiusM / cm * ri.Range(0.6f, 1.2f);
                    list.Add(new RockBody { Kind = RockBody.Intrusion, Rock = RockKind.Granite, X = r.X[p], Y = r.Y[p], X2 = r.X[p], Y2 = r.Y[p], R = rad, Hard = StockHardness, Ragged = 0.35f, Seed = ri.NextU32() });
                }
            }
            foreach (var g in s.Regions)
                if (Array.IndexOf(MountainBiomes, g.Biome) >= 0)
                    list.Add(new RockBody { Kind = RockBody.Intrusion, Rock = RockKind.Granite, X = g.X, Y = g.Y, X2 = g.X, Y2 = g.Y, R = g.Radius * ri.Range(0.3f, 0.5f), Hard = StockHardness, Ragged = 0.35f, Seed = ri.NextU32() });

            var rd = Rng.Stream(c.Seed, "rock-dike");
            foreach (var r in s.Ranges)
            {
                if (r.X.Length == 0) continue;
                for (int k = rd.Range(0, 3); k > 0; k--)
                {
                    int p = rd.Range(0, r.X.Length);
                    float dx = rd.Range(-1f, 1f), dy = rd.Range(-1f, 1f), len = (float)Math.Sqrt(dx * dx + dy * dy) + 1e-6f;
                    float half = 0.5f * DikeLengthM / cm * rd.Range(0.6f, 1.4f) / len;
                    list.Add(new RockBody { Kind = RockBody.Dike, Rock = RockKind.Basalt, X = r.X[p] - dx * half, Y = r.Y[p] - dy * half, X2 = r.X[p] + dx * half, Y2 = r.Y[p] + dy * half, R = 0.5f * DikeWidthM / cm * rd.Range(0.7f, 1.3f), Hard = DikeHardness, Ragged = 0.2f, Seed = rd.NextU32() });
                }
            }

            var rc = Rng.Stream(c.Seed, "rock-caprock");
            foreach (var hl in s.Highlands)
                if (hl.Plateau)
                    list.Add(new RockBody { Kind = RockBody.Caprock, Rock = RockKind.Sandstone, X = hl.X, Y = hl.Y, X2 = hl.X, Y2 = hl.Y, R = hl.Radius * 1.3f, Lo = At(n, h, hl.X, hl.Y) - SheetThicknessM * rc.Range(0.8f, 1.2f), Hard = SheetHardness, Ragged = 0.4f, Seed = rc.NextU32() });
            foreach (var g in s.Regions)
                if (Array.IndexOf(AridBiomes, g.Biome) >= 0)
                    list.Add(new RockBody { Kind = RockBody.Caprock, Rock = RockKind.Sandstone, X = g.X, Y = g.Y, X2 = g.X, Y2 = g.Y, R = g.Radius, Lo = At(n, h, g.X, g.Y) - SheetThicknessM * rc.Range(0.8f, 1.2f), Hard = SheetHardness, Ragged = 0.4f, Seed = rc.NextU32() });

            var rb = Rng.Stream(c.Seed, "rock-basalt");
            foreach (var hs in s.Hotspots)
            {
                float rad = hs.Kind == HotspotSketch.Ocean ? hs.Radius : PlumeRadiusM / cm * rb.Range(0.8f, 1.2f);
                float lo = Math.Max(BasaltFloorM, At(n, h, hs.X, hs.Y) - BasaltSheetM * rb.Range(0.6f, 0.9f));
                list.Add(new RockBody { Kind = RockBody.Caprock, Rock = RockKind.Basalt, X = hs.X, Y = hs.Y, X2 = hs.X, Y2 = hs.Y, R = rad, Lo = lo, Hi = lo + BasaltSheetM, Hard = BasaltHardness, Ragged = 0.3f, Seed = rb.NextU32() });
            }

            var rt = Rng.Stream(c.Seed, "rock-tilted");
            var faults = lib.Faults(c);
            float period = lib.PeriodM, reach = (1.6f * lib.FaultSpacingM + lib.FaultWanderM) / cm;
            foreach (var r in s.Ranges)
            {
                if (r.X.Length == 0) continue;
                for (int k = rt.Range(0, 3); k > 0; k--)
                {
                    int p = rt.Range(0, r.X.Length);
                    faults.Offset(r.X[p], r.Y[p], out int bx, out int by);
                    float lo = rt.Range(0f, period);
                    list.Add(new RockBody { Kind = RockBody.Tilted, Rock = RockKind.Limestone, X = r.X[p], Y = r.Y[p], X2 = r.X[p], Y2 = r.Y[p], R = reach, Bx = bx, By = by, Lo = lo, Hi = lo + BedThicknessM * rt.Range(0.8f, 1.3f), Hard = BedHardness, Seed = rt.NextU32() });
                }
            }

            var rs = Rng.Stream(c.Seed, "rock-basin");
            foreach (var cor in s.Corridors)
                for (int k = 1; k <= 2 && cor.X.Length > 2; k++)
                {
                    int p = cor.X.Length * k / 3;
                    list.Add(new RockBody { Kind = RockBody.Basin, Rock = RockKind.Shale, X = cor.X[p], Y = cor.Y[p], X2 = cor.X[p], Y2 = cor.Y[p], R = Math.Max(4f, cor.Width * rs.Range(1.5f, 2.5f)), Hard = BasinHardness, Ragged = 0.3f, Seed = rs.NextU32() });
                }
            foreach (var l in s.Lakes)
                list.Add(new RockBody { Kind = RockBody.Basin, Rock = RockKind.Shale, X = l.X, Y = l.Y, X2 = l.X, Y2 = l.Y, R = l.Radius * rs.Range(1.4f, 2f), Hard = BasinHardness, Ragged = 0.3f, Seed = rs.NextU32() });
            foreach (var g in s.Regions)
                if (Array.IndexOf(BasinBiomes, g.Biome) >= 0)
                    list.Add(new RockBody { Kind = RockBody.Basin, Rock = RockKind.Shale, X = g.X, Y = g.Y, X2 = g.X, Y2 = g.Y, R = g.Radius, Hard = BasinHardness, Ragged = 0.3f, Seed = rs.NextU32() });

            if (list.Count > MaxBodies) list.RemoveRange(MaxBodies, list.Count - MaxBodies);
            var rm = Rng.Stream(c.Seed, "rock-dome");
            var rp = Rng.Stream(c.Seed, "rock-dip");
            foreach (var b in list)
                if (b.Kind == RockBody.Intrusion && b.Ragged > 0)
                {
                    b.Z0 = rm.Range(DomeTopLoM, DomeTopHiM);
                    b.Span = rm.Range(DomeSpanLoM, DomeSpanHiM);
                    b.Flare = rm.Range(0f, FlarePerKm);
                }
                else if (b.Kind == RockBody.Dike)
                {
                    float t = rp.Range(-1f, 1f);
                    b.Dip = DipMax * t * Math.Abs(t);
                    b.Z0 = rp.Range(DipBaseLoM, DipBaseHiM);
                }
            return list;
        }

        static float At(int n, float[] h, float x, float y)
        {
            int xi = Math.Max(0, Math.Min(n - 1, (int)x)), yi = Math.Max(0, Math.Min(n - 1, (int)y));
            return h[yi * n + xi];
        }

        public RockMass(WorldConfig grid, int factor, List<RockBody> list, MaterialLibrary lib)
        {
            n = grid.Size; f = factor; bodies = list;
            fineCm = grid.CellMeters / f;
            period = lib.PeriodM;
            off = lib.Offsets(grid);
            band = Bands(grid, lib, out norm);
            var faults = lib.Faults(grid);
            edgeSeed = Rng.Stream(grid.Seed, "rock-edge").NextU32();
            edgeCells = EdgeNoiseM / fineCm * (1 - Grid.Smoothstep(0.25f * EdgeWavelengthM, 0.5f * EdgeWavelengthM, fineCm));
            var rows = new List<(int x, short b, float w)>[n];
            float half = (f - 1) * 0.5f;
            Joints = new Joints(grid.Seed);
            joint = new float[n * n];
            float cellM = grid.CellMeters;
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++) joint[y * n + x] = Joints.Block((x * f + half + 0.5f) * fineCm, (y * f + half + 0.5f) * fineCm, cellM);
            });
            Parallel.For(0, n, y =>
            {
                var row = new List<(int, short, float)>();
                float fy = y * f + half;
                for (int b = 0; b < list.Count; b++)
                {
                    var body = list[b];
                    if (body.Kind == RockBody.Clear) continue;
                    body.MinMax(fineCm, out float x0, out float y0, out float x1, out float y1);
                    if (fy < y0 || fy > y1) continue;
                    int a = Math.Max(0, (int)Math.Floor((x0 - half) / f)), e = Math.Min(n - 1, (int)Math.Ceiling((x1 - half) / f));
                    for (int x = a; x <= e; x++)
                    {
                        if (Part(body, x * f + half, fy, faults, x, y, out float w)) row.Add((x, (short)b, w));
                    }
                }
                row.Sort((p, q) => p.Item1 != q.Item1 ? p.Item1.CompareTo(q.Item1) : p.Item2.CompareTo(q.Item2));
                rows[y] = row;
            });
            start = new int[n * n + 1];
            int total = 0;
            foreach (var r in rows) total += r.Count;
            which = new short[total];
            part = new float[total];
            int at = 0;
            for (int y = 0; y < n; y++)
            {
                int k = 0;
                var row = rows[y];
                for (int x = 0; x < n; x++)
                {
                    start[y * n + x] = at;
                    while (k < row.Count && row[k].x == x) { which[at] = row[k].b; part[at] = row[k].w; at++; k++; }
                }
            }
            start[n * n] = at;
            Years = grid.ErosionSteps * grid.TimeStepYears;
            if (!grid.PlateUplift) return;
            var plates = Plates.Generate(grid);
            uint deep = Rng.Stream(grid.Seed, "geology-pluton").NextU32(), wobble = Rng.Stream(grid.Seed, "geology-fold").NextU32();
            rate = grid.PlateUpliftRate; plutonHard = grid.PlutonHardness; plutonFade = grid.PlutonFadeM;
            lift = new float[n * n]; fold = new float[n * n]; pluton = new float[n * n];
            float span = n * f;
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    float u = (x * f + half + 0.5f) / span, v = (y * f + half + 0.5f) / span;
                    plates.Sample(u, v, out float up, out float squeeze, out float across);
                    lift[i] = up;
                    float s = across / grid.FoldWavelength + 0.3f * Noise.Fbm(wobble, u * 10f, v * 10f, 3);
                    float tri = 1 - Math.Abs(2 * (s - (float)Math.Floor(s)) - 1);
                    fold[i] = squeeze * (grid.FoldAmplitudeM * (2 * Grid.Smoothstep(0, 1, tri) - 1) + grid.ThrustThrowM * (float)Math.Floor(across / grid.ThrustSpacing));
                    pluton[i] = grid.PlutonDepthM * (1 + 0.5f * Noise.Fbm(deep, u * 6f, v * 6f, 4)) * (1 - 0.4f * squeeze);
                }
            });
        }

        bool Part(RockBody b, float x, float y, FaultBlocks faults, int gx, int gy, out float v)
        {
            float d, r = b.R, noise = edgeCells > 0 ? edgeCells * Noise.Fbm(edgeSeed, x * fineCm / EdgeWavelengthM, y * fineCm / EdgeWavelengthM, 2) : 0;
            if (b.Kind == RockBody.Dike)
            {
                float vx = b.X2 - b.X, vy = b.Y2 - b.Y, ll = vx * vx + vy * vy;
                float t = ll > 0 ? Math.Max(0, Math.Min(1, ((x - b.X) * vx + (y - b.Y) * vy) / ll)) : 0;
                float px = x - b.X - vx * t, py = y - b.Y - vy * t;
                d = (float)Math.Sqrt(px * px + py * py);
                if (b.Dip != 0 && ll > 0 && t > 0 && t < 1 && px * vy - py * vx < 0) d = -d;
                d /= Math.Max(0.3f * r, r + noise);
            }
            else d = ((float)Math.Sqrt((x - b.X) * (x - b.X) + (y - b.Y) * (y - b.Y)) + noise) / r;
            if (b.Ragged > 0)
            {
                float k = fineCm / RaggedWavelengthM;
                d /= Math.Max(0.2f, 1 + b.Ragged * Noise.Fbm(b.Seed, x * k, y * k, 3));
            }
            switch (b.Kind)
            {
                case RockBody.Intrusion: v = d; return d < (b.Span > 0 ? FlareMax : 1f);
                case RockBody.Dike: v = d; return Math.Abs(d) < 1 + (b.Dip != 0 ? ShiftMaxM / (r * fineCm) : 0);
                case RockBody.Caprock: v = Grid.Smoothstep(0.6f, 1f, (1 - Grid.Smoothstep(CapEdge, 1f, d)) * Cleared(b.Rock, x, y)); break;
                case RockBody.Tilted:
                    v = 0;
                    if (d >= 1) return false;
                    faults.Offset(gx, gy, out int bx, out int by);
                    if (bx == b.Bx && by == b.By) v = 1 - Grid.Smoothstep(0.7f, 1f, d);
                    break;
                default: v = 1 - Grid.Smoothstep(0.4f, 1f, d); break;
            }
            return v > 1e-4f;
        }

        float Weight(RockBody b, int k, float h)
        {
            float d = part[k];
            if (b.Kind == RockBody.Intrusion)
            {
                if (b.Span <= 0) return 1 - Grid.Smoothstep(StockEdge, 1f, d);
                float below = b.Z0 - h;
                if (below <= 0) return 0;
                float rf = below < b.Span ? (float)Math.Sqrt(below / b.Span) : Math.Min(FlareMax, 1 + b.Flare * (below - b.Span) / 1000f);
                return d >= rf ? 0 : 1 - Grid.Smoothstep(StockEdge, 1f, d / rf);
            }
            if (b.Kind == RockBody.Dike)
            {
                float shift = b.Dip == 0 ? 0 : Math.Max(-ShiftMaxM, Math.Min(ShiftMaxM, b.Dip * (h - b.Z0))) / (b.R * fineCm);
                return 1 - Grid.Smoothstep(DikeEdge, 1f, Math.Abs(d - shift));
            }
            return d;
        }

        float Cleared(RockKind rock, float x, float y)
        {
            float v = 1;
            foreach (var c in bodies)
                if (c.Kind == RockBody.Clear && c.Rock == rock)
                {
                    float d = (float)Math.Sqrt((x - c.X) * (x - c.X) + (y - c.Y) * (y - c.Y)) / c.R;
                    if (d < 1) v *= Grid.Smoothstep(c.Inner, 1f, d);
                }
            return v;
        }

        float Vertical(RockBody b, int i, float h)
        {
            if (b.Kind == RockBody.Tilted)
            {
                float u = (h + off[i] - b.Lo) / period;
                u = (u - (float)Math.Floor(u)) * period;
                return Grid.Smoothstep(0, BedFadeM, u) * (1 - Grid.Smoothstep(b.Hi - b.Lo - BedFadeM, b.Hi - b.Lo, u));
            }
            float v = 1;
            if (b.Lo > float.MinValue) v *= Grid.Smoothstep(b.Lo - FadeM, b.Lo + FadeM, h);
            if (b.Hi < float.MaxValue) v *= 1 - Grid.Smoothstep(b.Hi - FadeM, b.Hi + FadeM, h);
            return v;
        }

        public static RockMass Of(GeneratedWorld w) => w.Rock ?? (w.Rock = new RockMass(w.Config, 1, w.RockBodies ?? new List<RockBody>(), w.Materials));

        static float[] Bands(WorldConfig c, MaterialLibrary lib, out float norm)
        {
            var ids = lib.Bands(BandStepM);
            int count = ids.Length, reach = (int)(BandBlendM / BandStepM);
            var band = new float[count];
            for (int k = 0; k < count; k++)
            {
                float sum = 0;
                for (int d = -reach; d <= reach; d++) sum += lib.Strata[ids[((k + d) % count + count) % count]].Hardness;
                band[k] = sum / (2 * reach + 1) * c.StrataContrast;
            }
            double soft = 0, total = 0;
            foreach (var st in lib.Strata) { soft += (1 - st.Hardness * c.StrataContrast) * st.ThicknessM; total += st.ThicknessM; }
            norm = (float)(total / soft);
            return band;
        }

        float Bed(int i, float h)
        {
            float u = (h + off[i]) / period;
            u = (u - (float)Math.Floor(u)) * band.Length;
            int k = Math.Min(band.Length - 1, (int)u);
            float t = u - k;
            return band[k] + (band[(k + 1) % band.Length] - band[k]) * t;
        }

        public float Offset(int i) => off[i];

        public float Hardness(int x, int y, float h) => Hardness(y * n + x, h);

        public float Hardness(int i, float h)
        {
            float hard = Massive(i, h);
            return Math.Min(1, Math.Max(0, hard + JointContrast * joint[i] * 4 * hard * (1 - hard)));
        }

        public float Mass(int i, float h)
        {
            Massive(i, h, out float mass);
            return mass;
        }

        float Massive(int i, float h) => Massive(i, h, out _);

        float Massive(int i, float h, out float mass)
        {
            float bed = lift == null ? Bed(i, h) : Lithology(i, h);
            int a = start[i], e = start[i + 1];
            mass = 0;
            if (a == e) return bed;
            float soft = 1 - bed;
            for (int k = a; k < e; k++)
            {
                var b = bodies[which[k]];
                if (b.Kind == RockBody.Basin) continue;
                float v = Vertical(b, i, h);
                if (v > 0) soft *= 1 - b.Hard * Weight(b, k, h) * v;
            }
            float hard = 1 - soft;
            mass = bed < 1 ? Math.Min(1, Math.Max(0, (hard - bed) / (1 - bed))) : 0;
            for (int k = a; k < e; k++)
            {
                var b = bodies[which[k]];
                if (b.Kind != RockBody.Basin || hard <= b.Hard) continue;
                hard += (b.Hard - hard) * Weight(b, k, h) * Vertical(b, i, h);
            }
            return hard;
        }

        float Lithology(int i, float h)
        {
            float z = h - lift[i] * rate * Years;
            float bed = Bed(i, z + fold[i]);
            float p = Grid.Smoothstep(pluton[i] - plutonFade, pluton[i] + plutonFade, -z);
            return bed + Math.Max(0, plutonHard - bed) * p;
        }

        public int Strongest(int i, float h)
        {
            int best = -1;
            float top = 0;
            for (int k = start[i]; k < start[i + 1]; k++)
            {
                var b = bodies[which[k]];
                float v = Weight(b, k, h) * Vertical(b, i, h);
                if (v > top) { top = v; best = which[k]; }
            }
            return best;
        }

        public float Softness(float hard) => Erodible(hard) * norm;

        public static float Erodible(float hard) => 1 - hard;

        public static float Hold(WorldConfig c, float hard)
        {
            float t = Math.Min(1f, Math.Max(0f, (hard - c.HoldSoft) / (c.HoldHardness - c.HoldSoft)));
            return t * t;
        }

        public static float SlopeFactor(WorldConfig c, float hard) => SlopeFactor(c, hard, 1);

        public static float SlopeFactor(WorldConfig c, float hard, float mass)
        {
            float lo = c.BedHoldSoft + (c.HoldSoft - c.BedHoldSoft) * mass, hi = c.BedHoldHardness + (c.HoldHardness - c.BedHoldHardness) * mass;
            float t = Math.Min(1f, Math.Max(0f, (hard - lo) / (hi - lo)));
            return c.SoftRockSlope + (c.HardRockSlope - c.SoftRockSlope) * t * t;
        }

        public float MaxTop(WorldConfig c, int i, float bottom, float top, float run, float slope)
        {
            if (top - bottom <= slope * c.SoftRockSlope * run) return top;
            float dz = (top - bottom) / c.FaceSamples, z = bottom;
            for (int k = 0; k < c.FaceSamples; k++, z += dz)
            {
                float rise = slope * SlopeFactor(c, Hardness(i, z + 0.5f * dz), Mass(i, z + 0.5f * dz)), need = dz / rise;
                if (need >= run) return z + rise * run;
                run -= need;
            }
            return top;
        }
    }
}
