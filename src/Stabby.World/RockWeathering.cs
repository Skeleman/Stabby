using System;

namespace Stabby.World
{
    public static class RockWeathering
    {
        public const float SpacingLoM = 9f, SpacingHiM = 24f, Jitter = 0.7f, OpenLo = 0.3f, OpenHi = 0.75f, OpenWaveM = 50f, OpenVary = 0.5f;
        public const float GrooveHardM = 1.5f, GrooveSoftM = 4f, StepSoftM = 0.6f, DepthFrac = 0.08f, DepthMaxM = 3f, Cross = 0.5f, BedBlendM = 6f, Flare = 1.5f;
        public const float WobbleM = 1.6f, WobbleWaveM = 36f, RoundHardM = 0.8f, RoundSoftM = 2.5f, RoundFrac = 0.1f, RoundShare = 0.5f, CreaseM = 0.5f;
        public const float RoughFloorM = 0.25f, RoughHardM = 0.5f, RoughFrac = 0.1f, RoughSoil = 0.3f, SlopeLo = 0.05f, SlopeHi = 0.6f, FlatShare = 0.3f;
        public const float DownFrac = DepthFrac * (1 + Cross) + RoughFrac + 2 * RoundShare * RoundFrac, UpFrac = RoughFrac;

        public static float At(uint seed, float jax, float jaz, float jbx, float jbz, float x, float z, float layer, float hard, float bare, float slope, float a)
        {
            float sf = Grid.Smoothstep(SlopeLo, SlopeHi, slope), expose = FlatShare + (1 - FlatShare) * sf;
            float rough = Math.Min(RoughFloorM + RoughHardM * hard * sf, RoughFrac * a) * (RoughSoil + (1 - RoughSoil) * bare);
            float depth = Math.Min(DepthMaxM, DepthFrac * a) * bare * expose * (0.6f + 0.4f * hard);
            if (rough <= 0 && depth <= 0) return 0;
            float width = Math.Max(GrooveHardM + (GrooveSoftM - GrooveHardM) * (1 - hard), Flare * depth);
            Bed(layer, out int b0, out float bt);
            float round = Math.Min(RoundFrac * a, (RoundHardM + RoundSoftM * (1 - hard)) * expose) * bare;
            Set(seed, 0, jax, jaz, x, z, b0, bt, width, round, out float ga, out float sa, out float qa);
            Set(seed + 0x632BE5ABu, 1, jbx, jbz, x, z, b0, bt, width, round, out float gb, out float sb, out float qb);
            float bevel = round > 0 ? RoundShare * (qa * qa + qb * qb) / round : 0;
            return rough * (sa + sb) - depth * Math.Min(1 + Cross, ga + gb + Cross * ga * gb) - bevel;
        }

        public static float Joints(uint seed, float jax, float jaz, float jbx, float jbz, float x, float z, float layer, float width)
        {
            Bed(layer, out int b0, out float bt);
            Set(seed, 0, jax, jaz, x, z, b0, bt, width, 0, out float ga, out _, out _);
            Set(seed + 0x632BE5ABu, 1, jbx, jbz, x, z, b0, bt, width, 0, out float gb, out _, out _);
            return Math.Min(1 + Cross, ga + gb + Cross * ga * gb) / (1 + Cross);
        }

        static void Bed(float layer, out int b0, out float bt)
        {
            float bed = layer / Partings.SpacingM - 0.5f, e = BedBlendM / Partings.SpacingM;
            b0 = (int)Math.Floor(bed);
            bt = Grid.Smoothstep(0.5f - e, 0.5f + e, bed - b0);
        }

        static void Set(uint seed, int set, float ux, float uz, float x, float z, int b0, float bt, float width, float round, out float groove, out float step, out float edgeIn)
        {
            float spacing = SpacingLoM + (SpacingHiM - SpacingLoM) * Unit(Noise.Hash(seed, set, 9));
            float across = x * ux + z * uz, along = z * ux - x * uz;
            int k = (int)Math.Floor(across / spacing);
            if (across < Line(seed, k, spacing, along)) k--;
            else if (across >= Line(seed, k + 1, spacing, along)) k++;
            float left = across - Line(seed, k, spacing, along), right = Line(seed, k + 1, spacing, along) - across;
            int edge = left < right ? k : k + 1;
            float d = left < right ? left : -right, half = 0.5f * (left + right);
            float o0 = bt < 1 ? Open(seed, edge, b0, along) : 0, o1 = bt > 0 ? Open(seed, edge, b0 + 1, along) : 0;
            float open = o0 + (o1 - o0) * bt;
            float soft = Math.Min(half, Math.Max(round, StepSoftM + width * (1 - open)));
            float reach = Math.Min(half, round);
            edgeIn = Math.Abs(d) < reach ? Bow(reach) - Bow(d) : 0;
            float lo = Unit(Noise.Hash(seed, edge - 1, 4)) - 0.5f, hi = Unit(Noise.Hash(seed, edge, 4)) - 0.5f;
            step = lo + (hi - lo) * Grid.Smoothstep(-soft, soft, d);
            float t = Math.Min(1, Math.Abs(d) / Math.Min(half, width)), g = 1 - t * t;
            groove = open * open * g * g;
        }

        static float Line(uint seed, int k, float spacing, float along) => (k + 0.5f + Jitter * (Unit(Noise.Hash(seed, k, 1)) - 0.5f)) * spacing + WobbleM * Noise.Gradient(seed + 5u, along / WobbleWaveM, k * 1.37f);

        static float Open(uint seed, int edge, int bed, float along) =>
            Grid.Smoothstep(OpenLo, OpenHi, Unit(Noise.Hash(seed ^ (uint)bed * 0x9E3779B9u, edge, 2)) + OpenVary * Noise.Gradient(seed + 3u, along / OpenWaveM, edge * 7.31f + bed * 3.17f));

        static float Bow(float d) => (float)Math.Sqrt(d * d + CreaseM * CreaseM);

        static float Unit(uint h) => h * (1f / uint.MaxValue);
    }
}
