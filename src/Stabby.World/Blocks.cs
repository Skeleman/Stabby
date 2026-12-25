using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct Fall
    {
        public const byte Strata = 5;
        public int Cell;
        public float VolumeM3, BoulderM3, SourceY;
        public byte Rock, Direction;
        public ushort Age;
    }

    public sealed class Blocks
    {
        public const float SpacingM = 100f; public const float ParentScale = 4f, CoarsestCellM = 30f, WarpShare = 0.3f, WarpWave = 0.8f, PlaceWaveM = 1700f, TurnWaveM = 2600f;
        public const float SlabM = 32f, SlabApartM = 22f, ZoneWaveM = 420f;
        public const float PresentLo = 0.4f, PresentHi = 0.95f, StretchMax = 2.1f, WeightLo = 0.6f, WeightHi = 1.8f;
        static readonly float[] KindPresent = { 0.55f, 0.9f, 0.8f, 1.15f, 1.2f, 1f };
        const int SlabLevel = 2;
        readonly uint seed, slabs, zone, warpX, warpY, place, turnX, turnY;
        readonly float mapM, fineCm;
        readonly int[] side = new int[3], owner;
        readonly float[][] px = new float[3][], py = new float[3][], ux = new float[3][], uy = new float[3][], stretch = new float[3][], weight = new float[3][];

        public Blocks(ulong worldSeed, float mapMeters, float fineCellM, List<RockBody> bodies)
        {
            var r = Rng.Stream(worldSeed, "rock-blocks");
            seed = r.NextU32(); warpX = r.NextU32(); warpY = r.NextU32(); place = r.NextU32(); turnX = r.NextU32(); turnY = r.NextU32();
            var cracks = Rng.Stream(worldSeed, "rock-slabs");
            slabs = cracks.NextU32(); zone = cracks.NextU32();
            mapM = mapMeters; fineCm = fineCellM;
            for (int level = 0; level < 3; level++) Sites(level, bodies);
            Thin();
            owner = new int[SlabCount];
            Workers.For(0, owner.Length, k => owner[k] = Nearest(0, px[SlabLevel][k], py[SlabLevel][k]));
        }

        static float Spacing(int level) => level == 0 ? SpacingM : level == SlabLevel ? SlabM : SpacingM * ParentScale;

        void Sites(int level, List<RockBody> bodies)
        {
            float s = Spacing(level);
            int m = side[level] = (int)Math.Ceiling(mapM / s) + 4;
            var x = px[level] = new float[m * m]; var y = py[level] = new float[m * m];
            var dx = ux[level] = new float[m * m]; var dy = uy[level] = new float[m * m];
            var st = stretch[level] = new float[m * m]; var wt = weight[level] = new float[m * m];
            Workers.For(0, m, iy =>
            {
                for (int ix = 0; ix < m; ix++)
                {
                    int k = iy * m + ix;
                    var r = new Rng(Rng.Mix(((ulong)(level == SlabLevel ? slabs : seed) << 32) ^ (ulong)(uint)k ^ ((ulong)level << 62)));
                    float a = (ix - 2 + r.NextFloat()) * s, b = (iy - 2 + r.NextFloat()) * s;
                    var body = Strongest(bodies, a / fineCm, b / fineCm);
                    uint own = body == null ? 0u : body.Seed;
                    int kind = body == null ? 5 : (int)body.Rock;
                    float dense = PresentLo + (PresentHi - PresentLo) * Grid.Smoothstep(-0.45f, 0.45f, Noise.Fbm(place, a / PlaceWaveM, b / PlaceWaveM, 3));
                    x[k] = a; y[k] = b;
                    wt[k] = r.NextFloat() < dense * KindPresent[kind] ? r.Range(WeightLo, WeightHi) : 0;
                    float tx = Noise.Gradient(turnX ^ own, a / TurnWaveM + 0.37f, b / TurnWaveM) + 0.25f * r.Range(-1f, 1f), ty = Noise.Gradient(turnY ^ own, a / TurnWaveM, b / TurnWaveM + 0.61f) + 0.25f * r.Range(-1f, 1f), tl = (float)Math.Sqrt(tx * tx + ty * ty) + 1e-6f;
                    dx[k] = tx / tl; dy[k] = ty / tl;
                    st[k] = r.Range(1f, StretchMax);
                }
            });
        }

        void Thin()
        {
            int m = side[SlabLevel];
            float[] x = px[SlabLevel], y = py[SlabLevel], own = weight[SlabLevel], kept = (float[])own.Clone();
            Workers.For(0, m * m, k =>
            {
                for (int iy = Math.Max(0, k / m - 1); iy <= Math.Min(m - 1, k / m + 1); iy++)
                    for (int ix = Math.Max(0, k % m - 1); ix <= Math.Min(m - 1, k % m + 1); ix++)
                    {
                        int j = iy * m + ix;
                        float dx = x[j] - x[k], dy = y[j] - y[k];
                        if (own[j] > own[k] && dx * dx + dy * dy < SlabApartM * SlabApartM) kept[k] = 0;
                    }
            });
            weight[SlabLevel] = kept;
        }

        static RockBody Strongest(List<RockBody> bodies, float x, float y)
        {
            RockBody best = null;
            float top = 1;
            foreach (var b in bodies)
            {
                if (b.Kind == RockBody.Clear || b.Kind == RockBody.Basin) continue;
                float vx = b.X2 - b.X, vy = b.Y2 - b.Y, ll = vx * vx + vy * vy, t = ll > 0 ? Math.Max(0, Math.Min(1, ((x - b.X) * vx + (y - b.Y) * vy) / ll)) : 0;
                float ax = x - b.X - vx * t, ay = y - b.Y - vy * t, d = (float)Math.Sqrt(ax * ax + ay * ay) / b.R;
                if (d < top) { top = d; best = b; }
            }
            return best;
        }

        int Nearest(int level, float x, float y)
        {
            float s = Spacing(level), l = WarpWave * s, a = x + WarpShare * s * Noise.Fbm(warpX + (uint)level, x / l, y / l, 3), b = y + WarpShare * s * Noise.Fbm(warpY + (uint)level, x / l, y / l, 3);
            int m = side[level], cx = (int)Math.Floor(a / s) + 2, cy = (int)Math.Floor(b / s) + 2, best = Math.Max(0, Math.Min(m - 1, cy)) * m + Math.Max(0, Math.Min(m - 1, cx));
            float least = float.MaxValue;
            for (int iy = Math.Max(0, cy - 2); iy <= Math.Min(m - 1, cy + 2); iy++)
                for (int ix = Math.Max(0, cx - 2); ix <= Math.Min(m - 1, cx + 2); ix++)
                {
                    int k = iy * m + ix;
                    float w = weight[level][k];
                    if (w <= 0) continue;
                    float dx = a - px[level][k], dy = b - py[level][k], u = dx * ux[level][k] + dy * uy[level][k], v = dy * ux[level][k] - dx * uy[level][k], q = stretch[level][k];
                    float d = (u * u / q + v * v * q) / (w * w);
                    if (d < least) { least = d; best = k; }
                }
            return best;
        }

        public int Slab(float xm, float ym) => Nearest(SlabLevel, xm, ym);

        public int Block(int slab) => owner[slab];

        public int At(float xm, float ym) => owner[Slab(xm, ym)];

        public int SlabCount => side[SlabLevel] * side[SlabLevel];

        public int Parent(int block) => Nearest(1, px[0][block], py[0][block]);

        public int Count(bool parents) => side[parents ? 1 : 0] * side[parents ? 1 : 0];

        public float Hard(int slab)
        {
            float own = Noise.Hash(slabs, slab, 11) * (2f / uint.MaxValue) - 1, group = Noise.Hash(seed, owner[slab], 11) * (2f / uint.MaxValue) - 1;
            float broad = Noise.Fbm(zone, px[SlabLevel][slab] / ZoneWaveM, py[SlabLevel][slab] / ZoneWaveM, 3);
            return Math.Max(-1f, Math.Min(1f, 0.35f * own + 0.3f * group + 1.2f * broad));
        }

        public float Draw(int block, int step, int use) => Noise.Hash(seed ^ (uint)use * 0x9E3779B1u, block, step) * (1f / uint.MaxValue);
    }
}
