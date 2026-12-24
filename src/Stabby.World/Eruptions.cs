using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class EruptionLayers
    {
        public const byte Ash = 0, Lava = 1, None = 2;
        public const float StepM = 0.125f, ThinM = 0.5f;
        public const int MaxLayers = 12;
        public int X0, Y0, W, H;
        public bool Fresh;
        public int[] Start;
        public short[] Tops;
        public byte[] Kinds;

        public const float LavaBare = 0.1f, AshBare = 0.2f, LavaAged = 0.72f, AshAged = 0.95f;
        public const float DustM = 0.4f, BuryM = 2.5f, StandM = 170f, StandVary = 0.45f, StandFrom = 0.34f, StandFull = 0.44f;

        public float BaseM(int x, int y) => Tops[Start[(y - Y0) * W + x - X0]] * StepM;

        public float CoverM(int x, int y, float h) => h - BaseM(x, y);

        public static float Settled(GeneratedWorld w, float xm, float zm)
        {
            if (w.Erupted == null) return 1f;
            int n = w.Config.Size, x = Math.Max(0, Math.Min(n - 1, (int)(xm / w.Config.CellMeters + 0.5f))), y = Math.Max(0, Math.Min(n - 1, (int)(zm / w.Config.CellMeters + 0.5f)));
            float h = w.HeightOf(y * n + x);
            foreach (var e in w.Erupted)
            {
                if (!e.Inside(x, y)) continue;
                byte k = e.KindAt(x, y, h);
                if (k == None) continue;
                uint salt = (uint)w.Config.Seed * 0x9E3779B9u ^ (uint)(e.Y0 * n + e.X0);
                float noise = Noise.Fbm(salt, xm / StandM, zm / StandM, 4);
                float bare = k == Lava ? e.Fresh ? LavaBare : LavaAged : e.Fresh ? AshBare : AshAged;
                float own = Math.Max(0f, Math.Min(1f, Math.Max(bare + StandVary * noise, Grid.Smoothstep(StandFrom, StandFull, noise))));
                return 1f + (own - 1f) * Grid.Smoothstep(DustM, BuryM, e.CoverM(x, y, h));
            }
            return 1f;
        }

        public bool Inside(int x, int y) => x >= X0 && y >= Y0 && x < X0 + W && y < Y0 + H;

        public byte KindAt(int x, int y, float h)
        {
            int j = (y - Y0) * W + x - X0, a = Start[j], e = Start[j + 1];
            if (e == a || h <= Tops[a] * StepM) return None;
            for (int k = a + 1; k < e; k++) if (h <= Tops[k] * StepM) return Kinds[k];
            return Kinds[e - 1];
        }

        public static byte At(List<EruptionLayers> all, int x, int y, float h) => At(all, x, y, h, out _);

        public static byte At(List<EruptionLayers> all, int x, int y, float h, out bool fresh)
        {
            fresh = false;
            if (all == null) return None;
            foreach (var e in all)
            {
                if (!e.Inside(x, y)) continue;
                byte k = e.KindAt(x, y, h);
                if (k == None) continue;
                fresh = e.Fresh;
                return k;
            }
            return None;
        }

        public static float Under(List<EruptionLayers> all, int x, int y, float h)
        {
            if (all == null) return h;
            foreach (var e in all)
                if (e.Inside(x, y) && e.KindAt(x, y, h) != None) h = e.BaseM(x, y);
            return h;
        }
    }

    public sealed class Eruptions
    {
        public const float LavaHardness = RockMass.BasaltHardness, AshHardness = 0.1f;
        public const float Repose = 0.62f, ReachShare = 1.9f, MinReachM = 900f, SkinM = 0.3f, LevelM = 0.02f, FlowCellM = 11.25f;
        public const int BigStepsLo = 1, BigStepsHi = 4, OldLo = 1, OldHi = 3, SmallOldHi = 2, SmallStepsHi = 3;
        public const float BigVolume = 1.5f, SmallVolume = 1.15f, BigAshLo = 0.4f, BigAshHi = 0.62f, SmallAshLo = 0.82f, SmallAshHi = 0.95f;
        public const float YieldM = 10f, YieldVary = 0.7f, HotDrop = 0.82f, HotCells = 60f, RateLo = 14f, RateHi = 60f, FlankShare = 0.35f;
        public const float WidthLo = 0.38f, WidthHi = 0.9f, PitShare = 0.8f, SpreadM = 210f, Waver = 0.9f, BowlDepth = 0.42f, BowlRagged = 0.32f, VentWander = 0.3f, AshFall = 0.75f, AshRagged = 0.85f, WindShare = 0.55f, NoiseM = 260f;
        public const float FrayM = 70f, FrayDepthM = 6f, FrayFadeM = 12f;
        const int SlidePasses = 160, RestPasses = 260;

        sealed class Vent
        {
            public VolcanoSketch V;
            public ulong Seed;
            public int From, To, X0, Y0, W, H;
            public float Volume, Ash, Width, Wx, Wz, Weights;
            public float[] Floor;
            public readonly List<float[]> Tops = new List<float[]>();
            public readonly List<byte> Kinds = new List<byte>();
            public bool Big => Volcanoes.Big(V);
        }

        sealed class Bed
        {
            public int W, H;
            public float Cell;
            public float[] Top;
            public bool[] Land;
        }

        readonly WorldConfig c;
        readonly RockMass rock;
        readonly bool[] sea;
        readonly List<Vent> vents = new List<Vent>();
        float[] lava, loose, sum, flux, yield;
        bool[] listed, rim;
        int[] due;
        readonly List<int> live = new List<int>();

        public Eruptions(WorldConfig c, int factor, List<VolcanoSketch> cones, RockMass rock, bool[] sea)
        {
            this.c = c; this.rock = rock; this.sea = sea;
            int n = c.Size, last = c.ErosionSteps - 1;
            float cm = c.CellMeters, half = (factor - 1) * 0.5f / factor;
            ulong seed = Rng.Stream(c.Seed, "volcano-activity").NextU64();
            for (int k = 0; k < cones.Count; k++)
            {
                var v = cones[k];
                var r = new Rng(Rng.Mix(seed + (ulong)k));
                bool big = Volcanoes.Big(v);
                int to = v.Active ? last : last - r.Range(OldLo, (big ? OldHi : SmallOldHi) + 1);
                int from = to - (big ? r.Range(BigStepsLo, BigStepsHi + 1) : r.Range(0, SmallStepsHi));
                float wx = r.Range(-1f, 1f), wz = r.Range(-1f, 1f), reach = Math.Max(MinReachM, ReachShare * v.Ro);
                var e = new Vent { V = v, Seed = r.NextU64(), From = Math.Max(0, from), To = Math.Max(0, to), Wx = wx, Wz = wz };
                e.Ash = big ? r.Range(BigAshLo, BigAshHi) : r.Range(SmallAshLo, SmallAshHi);
                e.Width = big ? r.Range(WidthLo, WidthHi) : 1f;
                e.Volume = (big ? BigVolume : SmallVolume) * 1.047f * v.Ro * v.Ro * v.H * r.Range(0.8f, 1.2f);
                e.X0 = Math.Max(0, (int)Math.Floor((v.X - reach) / cm - half)); e.Y0 = Math.Max(0, (int)Math.Floor((v.Z - reach) / cm - half));
                e.W = Math.Min(n - 1, (int)Math.Ceiling((v.X + reach) / cm - half)) - e.X0 + 1; e.H = Math.Min(n - 1, (int)Math.Ceiling((v.Z + reach) / cm - half)) - e.Y0 + 1;
                for (int s = e.From; s <= e.To; s++) e.Weights += Pulse(e, s);
                vents.Add(e);
            }
            shift = half;
            var w = new Rng(Rng.Mix(seed ^ 0x5DEECE66DUL));
            for (int k = 0; k < waver.Length; k++) waver[k] = w.Range(1f - Waver, 1f + Waver);
            rock.Eruptions = this;
        }

        readonly float shift;
        readonly float[] waver = new float[1024];

        static float Pulse(Vent e, int step)
        {
            float u = new Rng(Rng.Mix(e.Seed + (ulong)step)).NextFloat();
            return 0.25f + 2f * u * u;
        }

        public byte KindAt(int i, float h)
        {
            if (vents.Count == 0) return EruptionLayers.None;
            int x = i % c.Size, y = i / c.Size;
            foreach (var e in vents)
            {
                int j = (y - e.Y0) * e.W + x - e.X0;
                if (e.Tops.Count == 0 || x < e.X0 || y < e.Y0 || x >= e.X0 + e.W || y >= e.Y0 + e.H) continue;
                float z = h - rock.Raised(i);
                if (z <= e.Floor[j]) continue;
                float under = e.Floor[j];
                byte kind = EruptionLayers.None;
                for (int k = 0; k < e.Tops.Count; k++)
                {
                    float top = e.Tops[k][j];
                    if (top <= under + 0.01f) continue;
                    kind = e.Kinds[k]; under = top;
                    if (z <= top) break;
                }
                if (kind != EruptionLayers.None) return kind;
            }
            return EruptionLayers.None;
        }

        public void Enter(Eruptions coarse, float[] coarseH, float[] h, int f)
        {
            int n = c.Size, m = coarse.c.Size;
            for (int q = 0; q < vents.Count; q++)
            {
                Vent to = vents[q], from = coarse.vents[q];
                if (from.Tops.Count == 0) continue;
                to.Floor = Lower(to, from, from.Floor);
                for (int k = 0; k < from.Tops.Count; k++) { to.Tops.Add(Lower(to, from, from.Tops[k])); to.Kinds.Add(from.Kinds[k]); }
                Fray(to);
            }

            float[] Lower(Vent to, Vent from, float[] tops)
            {
                var r = new float[to.W * to.H];
                float half = (f - 1) * 0.5f;
                for (int y = 0; y < to.H; y++)
                    for (int x = 0; x < to.W; x++)
                    {
                        int i = (to.Y0 + y) * n + to.X0 + x;
                        float u = Math.Max(0f, Math.Min(from.W - 1.001f, (to.X0 + x - half) / f - from.X0)), v = Math.Max(0f, Math.Min(from.H - 1.001f, (to.Y0 + y - half) / f - from.Y0));
                        int x0 = (int)u, y0 = (int)v;
                        float tx = u - x0, ty = v - y0;
                        float a = Depth(x0, y0) * (1 - tx) + Depth(x0 + 1, y0) * tx, b = Depth(x0, y0 + 1) * (1 - tx) + Depth(x0 + 1, y0 + 1) * tx;
                        r[y * to.W + x] = h[i] - rock.Raised(i) - (a + (b - a) * ty);
                    }
                return r;

                float Depth(int x, int y)
                {
                    int i = (from.Y0 + y) * m + from.X0 + x;
                    return Math.Max(0f, coarseH[i] - coarse.rock.Raised(i) - tops[y * from.W + x]);
                }
            }
        }

        void Fray(Vent e)
        {
            float u = c.CellMeters / FrayM;
            uint salt = (uint)e.Seed ^ 0x68e31da4u;
            for (int j = 0; j < e.W * e.H; j++)
            {
                float n = Math.Max(0f, Math.Min(1f, 0.5f + Noise.Fbm(salt, (e.X0 + j % e.W) * u, (e.Y0 + j / e.W) * u, 3))), under = e.Floor[j];
                foreach (var t in e.Tops)
                {
                    float d = t[j] - under;
                    if (d > 0 && d < FrayFadeM) t[j] = under + Math.Max(0f, d - FrayDepthM * n * (1f - d / FrayFadeM));
                    under = Math.Max(under, t[j]);
                }
            }
        }

        public void Erupt(int step, float[] h)
        {
            foreach (var e in vents)
                if (step >= e.From && step <= e.To) Erupt(e, step, h);
        }

        void Erupt(Vent e, int step, float[] h)
        {
            int n = c.Size, w = e.W, cells = w * e.H;
            float cm = c.CellMeters, area = cm * cm;
            if (lava == null || lava.Length < cells) { lava = new float[cells]; loose = new float[cells]; sum = new float[cells]; flux = new float[cells]; yield = new float[cells]; listed = new bool[cells]; rim = new bool[cells]; due = new int[cells]; }
            var g = new float[cells];
            var ground = new float[cells];
            for (int j = 0; j < cells; j++) ground[j] = g[j] = h[At(e, j)];
            float before = 0, now = Pulse(e, step);
            for (int s = e.From; s < step; s++) before += Pulse(e, s);
            float grown = (before + now) / e.Weights, volume = e.Volume * now / e.Weights;
            var r = new Rng(Rng.Mix(e.Seed ^ (ulong)(step + 1) * 0x9E3779B97F4A7C15UL));
            var v = e.V;
            float rc = v.Rc * e.Width * (0.45f + 0.55f * (float)Math.Sqrt(grown)), wander = VentWander * rc;
            float px = (v.X + r.Range(-wander, wander)) / cm - shift - e.X0, py = (v.Z + r.Range(-wander, wander)) / cm - shift - e.Y0;
            if (v.Breached) { px += 0.4f * rc / cm * v.Lx; py += 0.4f * rc / cm * v.Lz; }
            uint ragged = r.NextU32();
            float thrown = Blast(e, g, px, py, rc / cm, ragged);
            Clamp(e, g);
            var afterBlast = (float[])g.Clone();
            ErosionCost.Lap(ErosionCost.Lava);
            Fall(e, g, px, py, rc / cm, volume * e.Ash / area + thrown, ragged + 77u, r.Range(0.5f, 1.4f));
            ErosionCost.Lap(ErosionCost.Ash);
            Record(e, afterBlast, g, EruptionLayers.Ash);
            var afterAsh = (float[])g.Clone();
            Pour(e, g, px, py, rc, volume * (1f - e.Ash), ref r);
            ErosionCost.Lap(ErosionCost.Flows);
            Record(e, afterAsh, g, EruptionLayers.Lava);
            Blast(e, g, px, py, PitShare * rc / cm, ragged + 5u);
            Clamp(e, g);
            for (int j = 0; j < cells; j++)
            {
                int i = At(e, j);
                if (!sea[i]) h[i] = g[j];
            }
        }

        int At(Vent e, int j) => (e.Y0 + j / e.W) * c.Size + e.X0 + j % e.W;

        void Clamp(Vent e, float[] g)
        {
            if (e.Floor == null) { e.Floor = new float[g.Length]; for (int j = 0; j < g.Length; j++) e.Floor[j] = float.MaxValue; }
            for (int j = 0; j < g.Length; j++)
            {
                float z = g[j] - rock.Raised(At(e, j));
                e.Floor[j] = Math.Min(e.Floor[j], z);
                foreach (var t in e.Tops) t[j] = Math.Min(t[j], z);
            }
        }

        void Record(Vent e, float[] below, float[] above, byte kind)
        {
            var t = new float[above.Length];
            for (int j = 0; j < t.Length; j++) t[j] = (above[j] > below[j] + 0.01f ? above[j] : below[j]) - rock.Raised(At(e, j));
            e.Tops.Add(t); e.Kinds.Add(kind);
        }

        float Ragged(uint seed, float dx, float dy) => Noise.Fbm(seed, dx * c.CellMeters / NoiseM + 31.7f, dy * c.CellMeters / NoiseM + 17.3f, 3);

        float Blast(Vent e, float[] g, float px, float py, float rc, uint seed)
        {
            float rim = 0;
            for (int k = 0; k < 32; k++)
            {
                Volcanoes.Ring(k, 32, out float ux, out float uy);
                rim += Read(e, g, px + ux * rc, py + uy * rc) / 32f;
            }
            float depth = BowlDepth * rc * c.CellMeters, thrown = 0;
            int reach = (int)Math.Ceiling(rc * (1f + BowlRagged)) + 1;
            for (int y = Math.Max(0, (int)py - reach); y <= Math.Min(e.H - 1, (int)py + reach); y++)
                for (int x = Math.Max(0, (int)px - reach); x <= Math.Min(e.W - 1, (int)px + reach); x++)
                {
                    float dx = x - px, dy = y - py, d = (float)Math.Sqrt(dx * dx + dy * dy) / (rc * (1f + BowlRagged * 1.6f * Ragged(seed, dx, dy)));
                    if (d >= 1f) continue;
                    int j = y * e.W + x;
                    float bowl = rim - depth * (1f - d * d) * (1f + 0.5f * Ragged(seed + 9u, dx * 2f, dy * 2f));
                    if (g[j] <= bowl || sea[At(e, j)]) continue;
                    thrown += g[j] - bowl;
                    g[j] = bowl;
                }
            return thrown;
        }

        static float Read(Vent e, float[] g, float x, float y)
        {
            int ix = Math.Max(0, Math.Min(e.W - 1, (int)(x + 0.5f))), iy = Math.Max(0, Math.Min(e.H - 1, (int)(y + 0.5f)));
            return g[iy * e.W + ix];
        }

        void Fall(Vent e, float[] g, float px, float py, float rc, float amount, uint seed, float spread)
        {
            int w = e.W, cells = g.Length;
            float length = (e.Big ? 0.2f : 0.16f) * spread * e.V.Ro / c.CellMeters, total = 0;
            for (int j = 0; j < cells; j++)
            {
                float dx = j % w - px, dy = j / w - py, d = (float)Math.Sqrt(dx * dx + dy * dy), away = (d - rc) / length;
                float near = away < 0 ? 0.12f * (float)FMath.Exp(3f * away) : 0;
                float fall = away < 0 ? near : (float)FMath.Exp(-AshFall * away * (1f - WindShare * 0.7f * (d > 0 ? (dx * e.Wx + dy * e.Wz) / d : 0)));
                fall *= Math.Max(0.05f, 1f + 2f * AshRagged * Ragged(seed, dx, dy));
                loose[j] = sea[At(e, j)] || fall < 1e-3f ? 0 : fall;
                total += loose[j];
            }
            for (int j = 0; j < cells; j++) { loose[j] *= amount / total; g[j] += loose[j]; sum[j] = 0; due[j] = 0; }
            float rest = Repose * c.CellMeters;
            int x0 = 1, x1 = w - 2, y0 = 1, y1 = e.H - 2;
            Span<int> off = stackalloc int[8];
            Span<float> lip = stackalloc float[8], lean = stackalloc float[8];
            for (int k = 0; k < 8; k++) { off[k] = Grid.DY[k] * w + Grid.DX[k]; lip[k] = rest * Grid.Dist[k]; }
            for (int pass = 0; pass < SlidePasses; pass++)
            {
                float most = 0;
                int next = pass + 1, nx0 = w, nx1 = 0, ny0 = e.H, ny1 = 0;
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int j = y * w + x;
                        if (due[j] != pass || loose[j] <= LevelM) continue;
                        float over = 0, big = 0;
                        for (int k = 0; k < 8; k++)
                        {
                            float d = g[j] - g[j + off[k]] - lip[k];
                            lean[k] = d;
                            if (d > 0) { over += d; big = Math.Max(big, d); }
                        }
                        if (big <= LevelM) continue;
                        float slide = Math.Min(loose[j], 0.45f * big);
                        most = Math.Max(most, slide);
                        sum[j] -= slide;
                        due[j] = next;
                        nx0 = Math.Min(nx0, x); nx1 = Math.Max(nx1, x); ny0 = Math.Min(ny0, y); ny1 = Math.Max(ny1, y);
                        for (int k = 0; k < 8; k++)
                            if (lean[k] > 0) sum[j + off[k]] += slide * lean[k] / over;
                    }
                for (int y = y0 - 1; y <= y1 + 1; y++)
                    for (int x = x0 - 1; x <= x1 + 1; x++)
                    {
                        int j = y * w + x;
                        if (sum[j] == 0) continue;
                        g[j] += sum[j]; loose[j] = Math.Max(0, loose[j] + sum[j]); sum[j] = 0;
                        int ax = Math.Max(1, x - 1), bx = Math.Min(w - 2, x + 1), ay = Math.Max(1, y - 1), by = Math.Min(e.H - 2, y + 1);
                        for (int v = ay; v <= by; v++)
                            for (int u = ax; u <= bx; u++) due[v * w + u] = next;
                        nx0 = Math.Min(nx0, ax); nx1 = Math.Max(nx1, bx); ny0 = Math.Min(ny0, ay); ny1 = Math.Max(ny1, by);
                    }
                if (most < 0.1f) break;
                x0 = nx0; x1 = nx1; y0 = ny0; y1 = ny1;
            }
        }

        void Pour(Vent e, float[] g, float px, float py, float rc, float volume, ref Rng r)
        {
            int f = Math.Max(1, (int)Math.Ceiling(FlowCellM / c.CellMeters - 0.01f));
            var land = new bool[g.Length];
            for (int j = 0; j < land.Length; j++) land[j] = !sea[At(e, j)];
            var b = new Bed { W = e.W / f, H = e.H / f, Cell = c.CellMeters * f, Top = g, Land = land };
            if (f > 1) b.Top = Erosion.Fold(g, land, e.W, e.H, f, out b.Land);
            var bare = f > 1 ? (float[])b.Top.Clone() : null;
            float half = (f - 1) * 0.5f, area = b.Cell * b.Cell, left = volume / area, mean = e.Big ? 6e6f / area : 2.2e5f / area, turn = 0;
            for (int q = 0; left > 0.1f * mean && q < 90; q++)
            {
                float u = r.NextFloat(), amount = Math.Min(left, mean * (0.15f + 2.6f * u * u));
                left -= amount;
                turn = Flow(e, b, (px - half) / f, (py - half) / f, rc / b.Cell, amount, ref r, turn);
            }
            if (f > 1) Lay(g, land, e.W, b, bare, f);
        }

        static void Lay(float[] g, bool[] land, int w, Bed b, float[] bare, int f)
        {
            var lain = b.Top;
            for (int j = 0; j < lain.Length; j++) lain[j] -= bare[j];
            float half = (f - 1) * 0.5f;
            for (int j = 0; j < g.Length; j++)
            {
                if (!land[j]) continue;
                float x = Math.Max(0.5f, Math.Min(b.W - 1.5f, (j % w - half) / f)), y = Math.Max(0.5f, Math.Min(b.H - 1.5f, (j / w - half) / f));
                float thick = Erosion.Spline(lain, b.W, b.H, x, y);
                if (thick < 0.5f * SkinM) continue;
                float d = thick + Math.Max(-thick, Math.Min(thick, Erosion.Spline(bare, b.W, b.H, x, y) - g[j]));
                if (d >= SkinM) g[j] += d;
            }
        }

        float Flow(Vent e, Bed b, float px, float py, float rc, float amount, ref Rng r, float turn)
        {
            var g = b.Top;
            int w = b.W;
            bool flank = e.Big && r.NextFloat() < FlankShare;
            float side = turn + r.Range(-9f, 9f);
            side -= 64f * (float)Math.Floor(side / 64f);
            if (r.NextFloat() < 0.3f) side = r.Range(0f, 64f);
            Volcanoes.Ring((int)side, 64, out float ux, out float uy);
            float at = rc * (flank ? r.Range(1.2f, 2.2f) : 1.08f), best = float.MaxValue;
            if (e.V.Breached && !flank) { ux = e.V.Lx; uy = e.V.Lz; }
            int sx = (int)(px + ux * at), sy = (int)(py + uy * at), src = -1;
            for (int dy = -2; dy <= 2; dy++)
                for (int dx = -2; dx <= 2; dx++)
                {
                    int x = Math.Max(2, Math.Min(w - 3, sx + dx)), y = Math.Max(2, Math.Min(b.H - 3, sy + dy)), j = y * w + x;
                    if (g[j] < best) { best = g[j]; src = j; }
                }
            uint rough = r.NextU32();
            float rate = Math.Min(r.Range(RateLo, RateHi), amount / 20f) * (e.Big ? 1f : 0.35f), thick = YieldM * (e.Big ? r.Range(0.6f, 1.7f) : r.Range(0.5f, 0.9f)), cm = b.Cell;
            live.Clear();
            Wake(b, src, rough, thick);
            for (int k = 0; k < 8; k++) Wake(b, src + Grid.DY[k] * w + Grid.DX[k], rough, thick);
            Span<int> off = stackalloc int[8];
            Span<float> run = stackalloc float[8], pull = stackalloc float[8];
            for (int k = 0; k < 8; k++) { off[k] = Grid.DY[k] * w + Grid.DX[k]; run[k] = cm * Grid.Dist[k]; }
            int supply = (int)(amount / rate), limit = supply + RestPasses;
            for (int t = 0; t < limit; t++)
            {
                if (t < supply) for (int q = 0; q < 9; q++) lava[live[q]] += rate / 9f;
                int count = live.Count;
                float moved = 0;
                for (int q = 0; q < count; q++)
                {
                    int j = live[q];
                    float a = lava[j];
                    if (a < 0.05f || rim[j]) continue;
                    float s = g[j] + a, down = 0, steep = 0, drop = 0;
                    int phase = j * 7 + t * 13;
                    for (int k = 0; k < 8; k++)
                    {
                        int o = j + off[k];
                        float d = s - g[o] - lava[o], gr = d / run[k] * waver[(phase + k * 31) & 1023];
                        pull[k] = gr;
                        down += Math.Max(gr, 0f);
                        if (gr > steep) { steep = gr; drop = d; }
                    }
                    float hold = yield[j] * (1f - HotDrop * flux[j] / (flux[j] + HotCells)), stress = a * steep;
                    if (stress <= hold) continue;
                    float go = Math.Min(0.5f * a, 0.3f * drop) * (1f - hold / stress);
                    if (go < 1e-3f) continue;
                    moved += go; sum[j] -= go; flux[j] += go;
                    for (int k = 0; k < 8; k++)
                    {
                        float gr = pull[k];
                        if (gr <= 0) continue;
                        int o = j + off[k];
                        if (!listed[o]) Wake(b, o, rough, thick);
                        sum[o] += go * gr / down;
                    }
                }
                for (int q = 0; q < live.Count; q++)
                {
                    int j = live[q];
                    lava[j] += sum[j]; sum[j] = 0;
                    if (!b.Land[j]) lava[j] = 0;
                }
                if (t >= supply && moved < 0.02f * rate) break;
            }
            foreach (int j in live)
            {
                if (lava[j] >= SkinM) g[j] += lava[j];
                lava[j] = 0; flux[j] = 0; sum[j] = 0; listed[j] = false;
            }
            return side;
        }

        void Wake(Bed b, int j, uint rough, float thick)
        {
            if (listed[j]) return;
            listed[j] = true;
            lava[j] = 0; flux[j] = 0; sum[j] = 0;
            int col = j % b.W, row = j / b.W;
            float x = col, y = row, u = b.Cell / SpreadM;
            rim[j] = col < 1 || row < 1 || col >= b.W - 1 || row >= b.H - 1;
            yield[j] = thick * Math.Max(0.2f, 1f + 2f * YieldVary * Noise.Fbm(rough, x * u + 5.1f, y * u + 9.4f, 4));
            live.Add(j);
        }

        public List<EruptionLayers> Pack(float[] h)
        {
            var all = new List<EruptionLayers>();
            var tops = new List<float>();
            var kinds = new List<byte>();
            foreach (var e in vents)
            {
                if (e.Tops.Count == 0) continue;
                var p = new EruptionLayers { X0 = e.X0, Y0 = e.Y0, W = e.W, H = e.H, Fresh = e.V.Active, Start = new int[e.W * e.H + 1] };
                var t = new List<short>();
                var d = new List<byte>();
                for (int j = 0; j < e.W * e.H; j++)
                {
                    p.Start[j] = t.Count;
                    int i = At(e, j);
                    float up = rock.Raised(i), top = h[i] - up, at = Math.Min(top, e.Floor[j]);
                    tops.Clear(); kinds.Clear();
                    tops.Add(at); kinds.Add(EruptionLayers.None);
                    for (int k = 0; k < e.Tops.Count; k++)
                    {
                        float z = Math.Min(top, e.Tops[k][j]);
                        if (z - at < EruptionLayers.ThinM) continue;
                        if (kinds[kinds.Count - 1] == e.Kinds[k]) tops[tops.Count - 1] = z;
                        else { tops.Add(z); kinds.Add(e.Kinds[k]); }
                        at = z;
                    }
                    if (tops.Count < 2 || sea[i]) continue;
                    int skip = Math.Max(0, tops.Count - EruptionLayers.MaxLayers);
                    if (skip > 0) Fallbacks.Add(Fallbacks.EruptionLayersDropped, skip);
                    for (int k = skip; k < tops.Count; k++)
                    {
                        t.Add((short)Math.Round(Math.Max(-4000f, Math.Min(4000f, tops[k] + up)) / EruptionLayers.StepM));
                        d.Add(k == skip ? EruptionLayers.None : kinds[k]);
                    }
                }
                p.Start[e.W * e.H] = t.Count;
                p.Tops = t.ToArray(); p.Kinds = d.ToArray();
                all.Add(p);
            }
            return all;
        }
    }
}
