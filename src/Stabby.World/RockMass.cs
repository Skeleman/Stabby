using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Stabby.World
{
    public sealed class RockBody
    {
        public const byte Intrusion = 0, Dike = 1, Sheets = 2, Basin = 3, Clear = 4;
        public static readonly string[] KindNames = { "intrusion", "dike", "sheets", "basin", "clear" };
        public byte Kind;
        public RockKind Rock;
        public float X, Y, X2, Y2, R, Lo = float.MinValue, Hi = float.MaxValue, Hard, Ragged, Inner, Z0, Dip, Span, Flare;
        public uint Seed;

        public void MinMax(float cm, out float x0, out float y0, out float x1, out float y1)
        {
            float pad = R * RockMass.Reach(this, cm) + RockMass.WarpM / cm;
            x0 = Math.Min(X, X2) - pad; x1 = Math.Max(X, X2) + pad;
            y0 = Math.Min(Y, Y2) - pad; y1 = Math.Max(Y, Y2) + pad;
        }
    }

    public static class Partings
    {
        public const float SpacingM = 12f, Jitter = 0.8f, ThinM = 0.8f, ThickM = 3.2f, EdgeM = 1.5f, FadeM = 240f, FadeShare = 0.7f, BareLo = -0.25f, BareHi = 0.05f;
        public const float StepLoM = 5f, StepHiM = 14f, StepShare = 0.3f, LipShare = 0.5f, TreadShare = 0.6f, RecessShare = 1.2f, PlainShare = 0.7f, BeddedShare = 1f;

        public static uint Seed(ulong worldSeed) => Rng.Stream(worldSeed, "rock-partings").NextU32();

        public static float Share(float sedimentary) => PlainShare + (BeddedShare - PlainShare) * sedimentary;

        static float Unit(uint h) => h * (1f / uint.MaxValue);

        static float Find(uint seed, int k, float x, float z, float share, out float at)
        {
            at = (k + 0.5f + Jitter * (Unit(Noise.Hash(seed, k, 1)) - 0.5f)) * SpacingM;
            return Grid.Smoothstep(BareLo, BareHi, 1.5f * Unit(Noise.Hash(seed, k, 2)) - 0.75f + FadeShare * Noise.Gradient(seed ^ ((uint)k * 0x9E3779B9u), x / FadeM, z / FadeM) + share - 1);
        }

        public static float Weak(uint seed, float x, float z, float layer, float share)
        {
            int mid = (int)Math.Floor(layer / SpacingM);
            float weak = 0;
            for (int k = mid - 1; k <= mid + 1; k++)
            {
                float v = Find(seed, k, x, z, share, out float at), u = Unit(Noise.Hash(seed, k, 3)), half = 0.5f * (ThinM + ThickM * u * u), off = Math.Abs(layer - at);
                if (v > 0 && off < half + EdgeM) weak = Math.Max(weak, v * (1 - Grid.Smoothstep(half, half + EdgeM, off)));
            }
            return weak;
        }

        public static float Step(uint seed, float x, float z, float layer, float share)
        {
            int mid = (int)Math.Floor(layer / SpacingM);
            float sum = 0;
            for (int k = mid - 2; k <= mid + 2; k++)
            {
                float high = StepLoM + (StepHiM - StepLoM) * Unit(Noise.Hash(seed, k, 4)), v = Find(seed, k, x, z, share, out float at), u = (layer - at) / high;
                if (v <= 0 || u <= -LipShare || u >= TreadShare + RecessShare) continue;
                sum += v * StepShare * high * (u < 0 ? Grid.Smoothstep(-LipShare, 0, u) : u < TreadShare ? 1 - 2 * u / TreadShare : Grid.Smoothstep(TreadShare, TreadShare + RecessShare, u) - 1);
            }
            return sum;
        }
    }

    public sealed class RockMass
    {
        public const float StockRadiusM = 700f, StockHardness = 0.92f, DikeLengthM = 2600f, DikeWidthM = 110f, DikeHardness = 0.87f, BasinHardness = 0.05f;
        public const float LimestoneHardness = 0.72f, SandstoneHardness = 0.6f, BasaltHardness = 0.819f, CycleVary = 0.4f, PartingHardness = 0.18f;
        public const float SheetSpacingLoM = 40f, SheetSpacingHiM = 80f, FlowPileM = 260f, BasaltFloorM = 15f, PlumeRadiusM = 1500f;
        public const float SheetPresent = 0.7f, SheetCrossPresent = 0.35f, SheetShareLo = 0.12f, SheetShareHi = 0.75f, SheetHalfMax = 0.6f, SheetSwell = 1.1f, SheetJitter = 0.5f, SheetShift = 0.3f, SheetPinch = 0.45f;
        public const float SheetHardLo = 0.75f, SheetHardHi = 1.1f, SheetHardVary = 0.3f, SheetWeakMax = 0.35f, SheetMinM = 4f, SheetFadeM = 3f, SheetTiltMax = 0.3f, SheetStretch = 0.6f;
        public const float HardVary = 0.124f, SheetDipShare = 0.04f, ExposeBlurM = 1200f, SheetFaultShare = 0.5f, SheetWarpM = 70f, PileWarpM = 80f;
        public const float WarpM = 350f, NoiseWavelengthM = 1500f, GrainWavelengthM = 420f, GrainLevelM = 90f, GrainGain = 2.2f, EdgeM = 45f, EdgeMax = 0.5f;
        public const float ShoreStockLo = 0.4f, ShoreStockHi = 0.7f, StockRagged = 0.6f, DikeRagged = 0.7f, SheetRagged = 0.7f, BasinRagged = 0.8f;
        public const float DomeTopLoM = 400f, DomeTopHiM = 1300f, DomeSpanLoM = 150f, DomeSpanHiM = 700f, DomeRoughM = 200f, FlarePerKm = 0.6f, FlareMax = 1.6f;
        public const float DipMax = 1.2f, DipBaseLoM = 200f, DipBaseHiM = 900f, ShiftMaxM = 500f;
        public const float JointContrast = 0.18f;
        public const float StocksPerAge = 3f, AgeStrength = 0.4f, CoreShare = 0.25f, DikesNearHotspot = 4f, DikeChance = 0.6f, DikeReachM = 9000f, SwarmReach = 1.2f;
        public const int SwarmMin = 2, SwarmMax = 6, SeaTries = 5;
        public const int MaxBodies = 512;
        const int GrainFields = 4, GrainLevels = 32, SheetSets = 2, SheetTraits = 4;
        const float StrataParted = 0.8f;
        static readonly float[] KindParted = { 0.3f, 1f, 0.9f, 0.6f, 0.7f };
        readonly uint partings;
        const float BandStepM = 0.5f, BandBlendM = 4f, GrainScale = 32767f;
        static readonly string[] AridBiomes = { "reg", "hamada", "cold-desert", "shrubland", "steppe", "savanna" };
        static readonly string[] MountainBiomes = { "alpine", "scree", "tundra" };
        static readonly string[] BasinBiomes = { "wetland", "bog", "mangrove", "meadow" };

        readonly int n, f;
        readonly float fineCm, period;
        readonly float[] joint;
        readonly int[] block;
        public readonly Blocks Blocks;
        readonly List<RockBody> bodies;
        readonly float[] off, band;
        readonly RockKind[] bandRock;
        readonly float norm;
        readonly uint cycles;
        readonly int[] start;
        readonly short[] which;
        readonly float[] part;
        readonly short[] grain;
        readonly float[] mix, warp, trait, tilt;
        readonly float[] lift, fold, pluton;
        float[] expose;
        readonly float rate, plutonHard, plutonFade;

        public float Years { get; set; }
        public Eruptions Eruptions { get; set; }
        public List<EruptionLayers> Erupted { get; set; }

        public float Raised(int i) => lift == null ? 0 : lift[i] * rate * Years;

        byte EruptedAt(int i, float h)
        {
            if (Eruptions != null) return Eruptions.KindAt(i, h);
            return f == 1 ? EruptionLayers.At(Erupted, i % n, i / n, h) : EruptionLayers.None;
        }

        public static List<RockBody> Place(WorldConfig c, MaterialLibrary lib, WorldSketch s, float[] h)
        {
            int n = c.Size;
            float cm = c.CellMeters;
            var list = new List<RockBody>();
            foreach (var sh in s.Shores)
                if (!sh.Cliff)
                    list.Add(new RockBody { Kind = RockBody.Clear, X = sh.X, Y = sh.Y, X2 = sh.X, Y2 = sh.Y, R = sh.Radius, Inner = 0.6f });

            var rl = Rng.Stream(c.Seed, "rock-sheets");
            foreach (var m in s.Landmasses)
            {
                list.Add(Pile(RockKind.Sandstone, m.X + m.Radius * rl.Range(-0.5f, 0.5f), m.Y + m.Radius * rl.Range(-0.5f, 0.5f), m.Radius * rl.Range(0.6f, 0.9f), ref rl));
                float sx = m.X, sy = m.Y, low = float.MaxValue;
                for (int t = 0; t < SeaTries; t++)
                {
                    float x = m.X + m.Radius * rl.Range(-0.7f, 0.7f), y = m.Y + m.Radius * rl.Range(-0.7f, 0.7f), at = At(n, h, x, y);
                    if (at > 0 && at < low) { low = at; sx = x; sy = y; }
                }
                list.Add(Pile(RockKind.Limestone, sx, sy, m.Radius * rl.Range(0.6f, 0.9f), ref rl));
            }
            foreach (var hl in s.Highlands)
                if (hl.Plateau) list.Add(Pile(RockKind.Sandstone, hl.X, hl.Y, hl.Radius * 1.3f, ref rl));
            foreach (var g in s.Regions)
                if (Array.IndexOf(AridBiomes, g.Biome) >= 0) list.Add(Pile(RockKind.Sandstone, g.X, g.Y, g.Radius, ref rl));
            foreach (var sh in s.Shores)
                if (sh.Cliff) list.Add(Pile(RockKind.Limestone, sh.X, sh.Y, sh.Radius, ref rl));
            foreach (var hs in s.Hotspots)
            {
                var b = Pile(RockKind.Basalt, hs.X, hs.Y, hs.Kind == HotspotSketch.Ocean ? hs.Radius : PlumeRadiusM / cm * rl.Range(0.8f, 1.2f), ref rl);
                b.Lo = Math.Max(BasaltFloorM, At(n, h, hs.X, hs.Y) - FlowPileM * rl.Range(0.2f, 0.5f));
                b.Hi = b.Lo + FlowPileM * rl.Range(0.7f, 1.3f);
                list.Add(b);
            }

            foreach (var hl in s.Highlands)
                if (!hl.Plateau && !c.PlateUplift)
                    list.Add(new RockBody { Kind = RockBody.Intrusion, Rock = RockKind.Granite, X = hl.X, Y = hl.Y, X2 = hl.X, Y2 = hl.Y, R = hl.Radius, Hard = c.SummitHardness });
            var ri = Rng.Stream(c.Seed, "rock-intrusion");
            foreach (var r in s.Ranges)
            {
                if (r.X.Length == 0) continue;
                float age = Math.Max(0f, Math.Min(1f, (1f - r.Strength) / AgeStrength));
                int mid = r.X.Length / 2, core = (int)(CoreShare * r.X.Length);
                for (int k = (int)(StocksPerAge * age + ri.Range(0f, 1f)); k > 0; k--)
                {
                    int p = Math.Max(0, Math.Min(r.X.Length - 1, mid + ri.Range(-core, core + 1)));
                    list.Add(Stock(r.X[p], r.Y[p], StockRadiusM / cm * ri.Range(0.6f, 1.2f), ref ri));
                }
            }
            foreach (var g in s.Regions)
                if (Array.IndexOf(MountainBiomes, g.Biome) >= 0) list.Add(Stock(g.X, g.Y, g.Radius * ri.Range(0.3f, 0.5f), ref ri));

            var rh = Rng.Stream(c.Seed, "rock-shore");
            foreach (var sh in s.Shores)
                if (sh.Cliff) list.Add(Stock(sh.X, sh.Y, sh.Radius * rh.Range(ShoreStockLo, ShoreStockHi), ref rh));

            var rd = Rng.Stream(c.Seed, "rock-dike");
            foreach (var r in s.Ranges)
            {
                if (r.X.Length == 0) continue;
                float near = 0;
                int p = rd.Range(0, r.X.Length);
                for (int q = 0; q < r.X.Length; q++)
                    foreach (var hs in s.Hotspots)
                    {
                        float ex = r.X[q] - hs.X, ey = r.Y[q] - hs.Y, v = 1f - (float)Math.Sqrt(ex * ex + ey * ey) * cm / DikeReachM;
                        if (v > near) { near = v; p = q; }
                    }
                int count = (int)(DikesNearHotspot * near + rd.Range(0f, DikeChance));
                for (int k = 0; k < count; k++)
                {
                    int at = k == 0 ? p : rd.Range(0, r.X.Length);
                    list.Add(Dike(r.X[at], r.Y[at], rd.Range(-1f, 1f), rd.Range(-1f, 1f), cm, ref rd));
                }
            }
            foreach (var hs in s.Hotspots)
            {
                float reach = SwarmReach * (hs.Kind == HotspotSketch.Ocean ? hs.Radius : PlumeRadiusM / cm);
                for (int k = rd.Range(SwarmMin, SwarmMax + 1); k > 0; k--)
                {
                    float dx = rd.Range(-1f, 1f), dy = rd.Range(-1f, 1f), len = (float)Math.Sqrt(dx * dx + dy * dy) + 1e-6f, d = reach * rd.Range(0.2f, 1f) / len;
                    list.Add(Dike(hs.X + dx * d, hs.Y + dy * d, dx, dy, cm, ref rd));
                }
            }

            var rs = Rng.Stream(c.Seed, "rock-basin");
            foreach (var cor in s.Corridors)
                for (int k = 1; k <= 2 && cor.X.Length > 2; k++)
                {
                    int p = cor.X.Length * k / 3;
                    list.Add(Basin(cor.X[p], cor.Y[p], Math.Max(4f, cor.Width * rs.Range(1.5f, 2.5f)), ref rs));
                }
            foreach (var l in s.Lakes) list.Add(Basin(l.X, l.Y, l.Radius * rs.Range(1.4f, 2f), ref rs));
            foreach (var g in s.Regions)
                if (Array.IndexOf(BasinBiomes, g.Biome) >= 0) list.Add(Basin(g.X, g.Y, g.Radius, ref rs));

            if (list.Count > MaxBodies) list.RemoveRange(MaxBodies, list.Count - MaxBodies);
            return list;
        }

        static RockBody Pile(RockKind rock, float x, float y, float r, ref Rng g)
        {
            float span = g.Range(SheetSpacingLoM, SheetSpacingHiM), dx = g.Range(-1f, 1f), dy = g.Range(-1f, 1f), half = SheetStretch * r * g.Range(0.3f, 1f) / ((float)Math.Sqrt(dx * dx + dy * dy) + 1e-6f);
            return new RockBody { Kind = RockBody.Sheets, Rock = rock, X = x - dx * half, Y = y - dy * half, X2 = x + dx * half, Y2 = y + dy * half, R = r * g.Range(0.6f, 0.85f), Span = span, Z0 = g.Range(0f, span), Hard = rock == RockKind.Basalt ? BasaltHardness : rock == RockKind.Limestone ? LimestoneHardness : SandstoneHardness, Ragged = SheetRagged, Seed = g.NextU32() };
        }

        static RockBody Stock(float x, float y, float r, ref Rng g) =>
            new RockBody { Kind = RockBody.Intrusion, Rock = RockKind.Granite, X = x, Y = y, X2 = x, Y2 = y, R = r, Z0 = g.Range(DomeTopLoM, DomeTopHiM), Span = g.Range(DomeSpanLoM, DomeSpanHiM), Flare = g.Range(0f, FlarePerKm), Hard = StockHardness, Ragged = StockRagged, Seed = g.NextU32() };

        static RockBody Dike(float x, float y, float dx, float dy, float cm, ref Rng g)
        {
            float len = (float)Math.Sqrt(dx * dx + dy * dy) + 1e-6f, half = 0.5f * DikeLengthM / cm * g.Range(0.6f, 1.4f) / len, t = g.Range(-1f, 1f);
            return new RockBody { Kind = RockBody.Dike, Rock = RockKind.Basalt, X = x - dx * half, Y = y - dy * half, X2 = x + dx * half, Y2 = y + dy * half, R = 0.5f * DikeWidthM / cm * g.Range(0.7f, 1.3f), Hard = DikeHardness, Ragged = DikeRagged, Dip = DipMax * t * Math.Abs(t), Z0 = g.Range(DipBaseLoM, DipBaseHiM), Seed = g.NextU32() };
        }

        static RockBody Basin(float x, float y, float r, ref Rng g) =>
            new RockBody { Kind = RockBody.Basin, Rock = RockKind.Shale, X = x, Y = y, X2 = x, Y2 = y, R = r, Hard = BasinHardness, Ragged = BasinRagged, Seed = g.NextU32() };

        static float At(int n, float[] h, float x, float y)
        {
            int xi = Math.Max(0, Math.Min(n - 1, (int)x)), yi = Math.Max(0, Math.Min(n - 1, (int)y));
            return h[yi * n + xi];
        }

        public RockMass(WorldConfig grid, int factor, List<RockBody> list, MaterialLibrary lib, Blocks shared = null)
        {
            n = grid.Size; f = factor; bodies = list;
            fineCm = grid.CellMeters / f;
            period = lib.PeriodM;
            cycles = Rng.Stream(grid.Seed, "rock-cycles").NextU32();
            off = lib.Offsets(grid);
            partings = Partings.Seed(grid.Seed);
            band = Bands(grid, lib, out norm);
            bandRock = Array.ConvertAll(lib.Bands(BandStepM), k => MaterialLibrary.RockOf(lib.Strata[k]));
            var rows = new List<(int x, short b, float w)>[n];
            float half = (f - 1) * 0.5f;
            Blocks = shared ?? new Blocks(grid.Seed, n * grid.CellMeters, fineCm, list);
            var own = new float[Blocks.Count(false)];
            Parallel.For(0, own.Length, k => own[k] = Blocks.Hard(k));
            joint = new float[n * n];
            block = new int[n * n];
            Parallel.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    block[i] = Blocks.At((x * f + half + 0.5f) * fineCm, (y * f + half + 0.5f) * fineCm);
                    joint[i] = own[block[i]];
                }
            });
            var rg = Rng.Stream(grid.Seed, "rock-noise");
            uint warpX = rg.NextU32(), warpY = rg.NextU32(), lay = rg.NextU32(), field = rg.NextU32();
            mix = new float[list.Count * GrainLevels * GrainFields];
            for (int b = 0; b < list.Count; b++)
            {
                var r = new Rng(Rng.Mix(list[b].Seed));
                for (int k = b * GrainLevels * GrainFields, e = k + GrainLevels * GrainFields; k < e; k++) mix[k] = r.Range(-1f, 1f);
            }
            trait = new float[list.Count * SheetSets * GrainLevels * SheetTraits];
            tilt = new float[list.Count * SheetSets * 2];
            for (int b = 0; b < list.Count; b++)
            {
                var r = new Rng(Rng.Mix(list[b].Seed ^ 0x5BD1E995u));
                for (int k = b * SheetSets * GrainLevels * SheetTraits, e = k + SheetSets * GrainLevels * SheetTraits; k < e; k++) trait[k] = r.NextFloat();
                for (int k = b * SheetSets * 2, e = k + SheetSets * 2; k < e; k += 2)
                {
                    float dx = r.Range(-1f, 1f), dy = r.Range(-1f, 1f), t = r.NextFloat(), l = SheetTiltMax * t * t / ((float)Math.Sqrt(dx * dx + dy * dy) + 1e-6f);
                    tilt[k] = dx * l; tilt[k + 1] = dy * l;
                }
            }
            warp = new float[n * n];
            grain = new short[n * n * GrainFields];
            Parallel.For(0, n, y =>
            {
                var wx = new float[n]; var wy = new float[n];
                float fy = y * f + half;
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    float px = (x * f + half) * fineCm, py = fy * fineCm, u = px / NoiseWavelengthM, v = py / NoiseWavelengthM;
                    wx[x] = x * f + half + WarpM / fineCm * Noise.Fbm(warpX, u, v, 4);
                    wy[x] = fy + WarpM / fineCm * Noise.Fbm(warpY, u, v, 4);
                    warp[i] = SheetFaultShare * off[i] + SheetWarpM * Noise.Fbm(lay, u, v, 4);
                    for (int k = 0; k < GrainFields; k++)
                    {
                        float l = k < 2 ? NoiseWavelengthM : GrainWavelengthM;
                        grain[i * GrainFields + k] = (short)(GrainScale * Math.Max(-1, Math.Min(1, Noise.Fbm(field + (uint)k * 7919u, px / l, py / l, 4 - k / 2))));
                    }
                }
                var row = new List<(int, short, float)>();
                for (int b = 0; b < list.Count; b++)
                {
                    var body = list[b];
                    if (body.Kind == RockBody.Clear) continue;
                    body.MinMax(fineCm, out float x0, out float y0, out float x1, out float y1);
                    if (fy < y0 || fy > y1) continue;
                    int a = Math.Max(0, (int)Math.Floor((x0 - half) / f)), e = Math.Min(n - 1, (int)Math.Ceiling((x1 - half) / f));
                    for (int x = a; x <= e; x++)
                    {
                        if (Part(body, wx[x], wy[x], out float w)) row.Add((x, (short)b, w));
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
            var ex = new float[n * n];
            for (int i = 0; i < ex.Length; i++) ex[i] = SheetDipShare * (fold[i] - lift[i] * rate * Years);
            int br = Math.Max(1, (int)Math.Round(ExposeBlurM / grid.CellMeters));
            expose = ClimateField.Blur(ClimateField.Blur(ex, n, br), n, br);
        }

        public static float Reach(RockBody b, float cm) =>
            (1 + b.Ragged) * (b.Kind == RockBody.Intrusion && b.Span > 0 ? FlareMax : 1) + (b.Kind == RockBody.Dike ? ShiftMaxM / (b.R * cm) : 0);

        bool Part(RockBody b, float x, float y, out float d)
        {
            float vx = b.X2 - b.X, vy = b.Y2 - b.Y, ll = vx * vx + vy * vy;
            float t = ll > 0 ? Math.Max(0, Math.Min(1, ((x - b.X) * vx + (y - b.Y) * vy) / ll)) : 0;
            float px = x - b.X - vx * t, py = y - b.Y - vy * t;
            d = (float)Math.Sqrt(px * px + py * py) / b.R;
            if (b.Kind == RockBody.Dike && t > 0 && t < 1 && px * vy - py * vx < 0) d = -d;
            if (b.Kind == RockBody.Sheets) d = 1 + b.Ragged - (1 + b.Ragged - d) * Cleared(x, y);
            return Math.Abs(d) < Reach(b, fineCm);
        }

        float Cleared(float x, float y)
        {
            float v = 1;
            foreach (var c in bodies)
                if (c.Kind == RockBody.Clear)
                {
                    float d = (float)Math.Sqrt((x - c.X) * (x - c.X) + (y - c.Y) * (y - c.Y)) / c.R;
                    if (d < 1) v *= Grid.Smoothstep(c.Inner, 1f, d);
                }
            return v;
        }

        float Grain(int b, int i, int level)
        {
            int m = (b * GrainLevels + (level & (GrainLevels - 1))) * GrainFields, g = i * GrainFields;
            float v = (mix[m] * grain[g] + mix[m + 1] * grain[g + 1] + mix[m + 2] * grain[g + 2] + mix[m + 3] * grain[g + 3]) * (GrainGain / GrainScale);
            return Math.Max(-1, Math.Min(1, v));
        }

        float Grain(int b, int i, float z)
        {
            float u = z / GrainLevelM;
            int k = (int)Math.Floor(u);
            float lo = Grain(b, i, k);
            return lo + (Grain(b, i, k + 1) - lo) * Grid.Smoothstep(0, 1, u - k);
        }

        float Layer(int i, float h) => h + warp[i] + (expose == null ? 0 : expose[i]);

        float Weight(int k, int i, float h, out float hard)
        {
            int at = which[k];
            var b = bodies[at];
            bool sheets = b.Kind == RockBody.Sheets;
            float d = part[k], z = sheets ? Layer(i, h) : h, g = Grain(at, i, z), v = 1;
            hard = b.Hard;
            if (b.Kind == RockBody.Intrusion && b.Span > 0)
            {
                float below = b.Z0 + DomeRoughM * g - h;
                if (below <= 0) return 0;
                d /= below < b.Span ? (float)Math.Sqrt(below / b.Span) : Math.Min(FlareMax, 1 + b.Flare * (below - b.Span) / 1000f);
            }
            else if (b.Kind == RockBody.Dike) d = Math.Abs(d - Math.Max(-ShiftMaxM, Math.Min(ShiftMaxM, b.Dip * (h - b.Z0))) / (b.R * fineCm));
            float p = 1 - d + b.Ragged * g;
            if (p <= 0) return 0;
            if (b.Hi < float.MaxValue)
            {
                float e = h + PileWarpM * g;
                v = Grid.Smoothstep(b.Lo - SheetFadeM, b.Lo + SheetFadeM, e) * (1 - Grid.Smoothstep(b.Hi - SheetFadeM, b.Hi + SheetFadeM, e));
                if (v <= 0) return 0;
            }
            if (sheets) return v * Beds(b, at, i, z, Grid.Smoothstep(0, SheetPinch, p), out hard);
            hard *= 1 - HardVary * Math.Abs(g);
            return v * Grid.Smoothstep(0, Math.Min(EdgeMax, EdgeM / (b.R * fineCm)), p);
        }

        float Beds(RockBody b, int at, int i, float z, float pinch, out float hard)
        {
            float half = (f - 1) * 0.5f, dx = (i % n * f + half - 0.5f * (b.X + b.X2)) * fineCm, dy = (i / n * f + half - 0.5f * (b.Y + b.Y2)) * fineCm, firm = 0, weak = 0;
            hard = 0;
            for (int s = 0; s < SheetSets; s++)
            {
                int lean = (at * SheetSets + s) * 2;
                float at0 = z + b.Z0 + dx * tilt[lean] + dy * tilt[lean + 1], present = s == 0 ? SheetPresent : SheetCrossPresent;
                int mid = (int)Math.Floor(at0 / b.Span);
                for (int k = mid - 1; k <= mid + 1; k++)
                {
                    int t = ((at * SheetSets + s) * GrainLevels + (k & (GrainLevels - 1))) * SheetTraits, g = k + s * 13;
                    if (trait[t] >= present) continue;
                    float share = SheetShareLo + (SheetShareHi - SheetShareLo) * trait[t + 1] * trait[t + 1];
                    float thick = b.Span * pinch * Math.Min(SheetHalfMax, 0.5f * share * (1 + SheetSwell * Grain(at, i, g)));
                    if (2 * thick < SheetMinM) continue;
                    float from = at0 - (k + 0.5f + SheetJitter * (trait[t + 2] - 0.5f) + SheetShift * Grain(at, i, g + 7)) * b.Span;
                    if (from > thick + SheetFadeM) continue;
                    float under = Math.Min(SheetWeakMax * b.Span, 2 * thick), up = Grid.Smoothstep(-thick - SheetFadeM, -thick + SheetFadeM, from);
                    if (from > -thick - SheetFadeM)
                    {
                        float v = up * (1 - Grid.Smoothstep(thick - SheetFadeM, thick + SheetFadeM, from));
                        float own = Math.Min(1, b.Hard * (SheetHardLo + (SheetHardHi - SheetHardLo) * trait[t + 3]) * (1 - SheetHardVary * Math.Max(0, Grain(at, i, g + 19))));
                        if (v * own > firm * hard) { firm = v; hard = own; }
                    }
                    weak = Math.Max(weak, (1 - up) * Grid.Smoothstep(-thick - under - SheetFadeM, -thick - 0.5f * under, from));
                }
            }
            weak *= 1 - firm;
            float w = firm + weak;
            if (w > 0) hard = (hard * firm + PartingHardness * weak) / w;
            return w;
        }

        public static RockMass Of(GeneratedWorld w)
        {
            var r = System.Threading.Volatile.Read(ref w.Rock);
            if (r != null) return r;
            lock (w.FieldGate) return w.Rock ?? (w.Rock = new RockMass(w.Config, 1, w.RockBodies ?? new List<RockBody>(), w.Materials) { Erupted = w.Erupted });
        }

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
            int cycle = (int)Math.Floor(u);
            u = (u - cycle) * band.Length;
            int k = Math.Min(band.Length - 1, (int)u);
            float t = u - k;
            return (band[k] + (band[(k + 1) % band.Length] - band[k]) * t) * (1 + CycleVary * (Noise.Hash(cycles, cycle, 0) * (2f / uint.MaxValue) - 1));
        }

        public float Offset(int i) => expose == null ? off[i] : off[i] + expose[i];

        public float[] BandOffsets(float[] baseOff = null)
        {
            var o = (float[])(baseOff ?? off).Clone();
            if (expose != null) for (int i = 0; i < o.Length; i++) o[i] += expose[i];
            return o;
        }

        public int MassRock(int i, float h)
        {
            if (EruptedAt(i, h) == EruptionLayers.Lava) return (int)RockKind.Basalt;
            int b = Strongest(i, h);
            if (b >= 0) return (int)bodies[b].Rock;
            if (lift != null && lift[i] * rate * Years - h > pluton[i]) return (int)RockKind.Granite;
            return -1;
        }

        public RockKind RockAt(int i, float h)
        {
            int m = MassRock(i, h);
            if (m >= 0) return (RockKind)m;
            float u = (h + Offset(i)) / period;
            u -= (float)Math.Floor(u);
            return bandRock[Math.Min(bandRock.Length - 1, (int)(u * bandRock.Length))];
        }

        float Parted(int i, float h, float hard, float share)
        {
            if (hard <= PartingHardness) return hard;
            float half = (f - 1) * 0.5f, layer = Layer(i, h);
            return hard + (PartingHardness - hard) * Partings.Weak(partings, (i % n * f + half) * fineCm, (i / n * f + half) * fineCm, layer, share);
        }

        public int Block(int i) => block[i];

        public byte KindAt(int i, float h)
        {
            if (EruptedAt(i, h) != EruptionLayers.None) return (byte)RockKind.Basalt;
            int b = Strongest(i, h);
            return b < 0 ? Fall.Strata : (byte)bodies[b].Rock;
        }

        public float Jointing(int i) => joint[i];

        public float Hardness(int x, int y, float h) => Hardness(y * n + x, h);

        public float Hardness(int i, float h) => Jointed(i, Massive(i, h, true));

        public float Bulk(int i, float h) => Jointed(i, Massive(i, h, false));

        float Jointed(int i, float hard) => Math.Min(1, Math.Max(0, hard + JointContrast * joint[i] * 4 * hard * (1 - hard)));

        float Massive(int i, float h, bool parted)
        {
            byte erupted = EruptedAt(i, h);
            if (erupted == EruptionLayers.Ash) return Eruptions.AshHardness;
            if (erupted == EruptionLayers.Lava) return parted ? Parted(i, h, Eruptions.LavaHardness, KindParted[(int)RockKind.Basalt]) : Eruptions.LavaHardness;
            float bed = lift == null ? Bed(i, h) : Lithology(i, h);
            int a = start[i], e = start[i + 1];
            float share = StrataParted;
            for (int k = a; k < e; k++)
            {
                float w = Weight(k, i, h, out float hard);
                if (w <= 0) continue;
                byte kind = bodies[which[k]].Kind;
                share += (KindParted[(int)bodies[which[k]].Rock] - share) * Math.Min(1, w);
                if (kind == RockBody.Sheets || (kind == RockBody.Basin) == (hard < bed)) bed += (hard - bed) * w;
            }
            return parted ? Parted(i, h, bed, share) : bed;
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
                float v = Weight(k, i, h, out _);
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

        public static float SlopeFactor(WorldConfig c, float hard) => c.SoftRockSlope + (c.HardRockSlope - c.SoftRockSlope) * Hold(c, hard);

        public float SoftTop(WorldConfig c, int i, float bottom, float top, float run, float slope)
        {
            if (top - bottom <= slope * c.SoftRockSlope * run) return top;
            float dz = (top - bottom) / c.FaceSamples, z = bottom, line = top;
            for (int k = 0; k < c.FaceSamples; k++, z += dz)
            {
                float hard = Hardness(i, z + 0.5f * dz), rise = slope * SlopeFactor(c, hard), need = dz / rise;
                if (run >= 0 && need >= run) { line = z + rise * run; run = -1; }
                else if (run >= 0) run -= need;
                if (run < 0 && Hold(c, hard) >= c.StandHold) line = Math.Max(line, Math.Min(top, z + dz));
            }
            return line;
        }
    }

    public static class WallDetail
    {
        public const int Texels = 512;
        public const float HaloShare = 0.3f, EdgeVein = 0.4f, VeinFloor = 0.15f, SwarmWaveM = 900f, SwarmLo = -0.25f, SwarmHi = 0.35f;
        public const float WetLoMm = 400f, WetHiMm = 1600f, RainShare = 0.7f, WaterReachM = 350f, SeepFloor = 0.3f, EdgeCrack = 0.6f, WeakCrack = 0.8f;
        public const int BlurPasses = 3;
        static readonly float[] Soluble = { 0f, 1f, 0.25f, 0f, 0.15f };
        static readonly float[] Crumble = { 0.5f, 0.6f, 0.8f, 0.7f, 1f };

        public static int Side(int size) => size / Math.Max(1, size / Texels);

        public static byte[] Field(GeneratedWorld w, out int m)
        {
            var c = w.Config;
            int n = c.Size, f = Math.Max(1, n / Texels), side = m = n / f;
            float cm = c.CellMeters, tm = f * cm;
            var geo = GeoFields.Of(w);
            var bodies = w.RockBodies ?? new List<RockBody>();
            var blocks = w.Rock?.Blocks ?? new Blocks(c.Seed, n * cm, cm, bodies);
            uint swarm = Rng.Stream(c.Seed, "rock-veins").NextU32();
            var rain = w.Climate?.PrecipitationMm;
            var id = new int[side * side];
            Parallel.For(0, side, z => { for (int x = 0; x < side; x++) id[z * side + x] = blocks.At((x + 0.5f) * tm, (z + 0.5f) * tm); });
            var px = new byte[side * side * 4];
            Parallel.For(0, side, z =>
            {
                for (int x = 0; x < side; x++)
                {
                    int k = z * side + x, b = id[k], ci = Math.Min(n - 1, z * f + f / 2) * n + Math.Min(n - 1, x * f + f / 2), kind = geo.Rock[ci];
                    bool edge = (x > 0 && id[k - 1] != b) || (x < side - 1 && id[k + 1] != b) || (z > 0 && id[k - side] != b) || (z < side - 1 && id[k + side] != b);
                    float e = edge ? 1f : 0f, weak = Math.Max(0f, -blocks.Hard(b));
                    float halo = Halo(bodies, (x + 0.5f) * f, (z + 0.5f) * f);
                    float sw = Grid.Smoothstep(SwarmLo, SwarmHi, Noise.Fbm(swarm, (x + 0.5f) * tm / SwarmWaveM, (z + 0.5f) * tm / SwarmWaveM, 2));
                    float vein = geo.Ore(ci) * sw * Math.Max(VeinFloor, Math.Max(halo, EdgeVein * e));
                    float wet = Math.Max(RainShare * Grid.Smoothstep(WetLoMm, WetHiMm, rain != null ? rain[ci] : 600f), 1f - Grid.Smoothstep(0f, WaterReachM, geo.WaterDistanceM(ci)));
                    float seep = wet * (SeepFloor + (1f - SeepFloor) * Math.Max(e, Math.Min(1f, 2f * weak)));
                    float crack = Math.Min(1f, EdgeCrack * e + WeakCrack * weak) * Crumble[kind];
                    int o = 4 * k;
                    px[o] = Byte(vein); px[o + 1] = Byte(seep); px[o + 2] = Byte(Soluble[kind]); px[o + 3] = Byte(crack);
                }
            });
            for (int pass = 0; pass < BlurPasses; pass++) { Blur(px, side, 1); Blur(px, side, side); }
            return px;
        }

        static void Blur(byte[] px, int side, int step)
        {
            var src = (byte[])px.Clone();
            int along = step == 1 ? 1 : side;
            Parallel.For(0, side, r =>
            {
                for (int i = 0; i < side; i++)
                {
                    int k = step == 1 ? r * side + i : i * side + r, lo = i > 0 ? k - along : k, hi = i < side - 1 ? k + along : k;
                    foreach (int ch in Blurred) px[4 * k + ch] = (byte)((src[4 * lo + ch] + 2 * src[4 * k + ch] + src[4 * hi + ch] + 2) / 4);
                }
            });
        }

        static readonly int[] Blurred = { 0, 1, 3 };

        static byte Byte(float v) => (byte)Math.Round(Math.Max(0f, Math.Min(1f, v)) * 255f);

        static float Halo(List<RockBody> bodies, float x, float y)
        {
            float best = 0f;
            foreach (var b in bodies)
            {
                if (b.Kind != RockBody.Intrusion && b.Kind != RockBody.Dike) continue;
                float vx = b.X2 - b.X, vy = b.Y2 - b.Y, ll = vx * vx + vy * vy, t = ll > 0 ? Math.Max(0, Math.Min(1, ((x - b.X) * vx + (y - b.Y) * vy) / ll)) : 0;
                float ax = x - b.X - vx * t, ay = y - b.Y - vy * t, d = (float)Math.Sqrt(ax * ax + ay * ay) / Math.Max(1e-3f, b.R);
                best = Math.Max(best, 1f - Grid.Smoothstep(0f, HaloShare, Math.Abs(d - 1f)));
            }
            return best;
        }
    }
}
