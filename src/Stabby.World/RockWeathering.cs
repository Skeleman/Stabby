using System;

namespace Stabby.World
{
    public static class RockWeathering
    {
        public const float SpacingLoM = 9f, SpacingHiM = 24f, Jitter = 0.7f, OpenLo = 0.3f, OpenHi = 0.75f, OpenWaveM = 50f, OpenVary = 0.5f;
        public const float GrooveHardM = 1.5f, GrooveSoftM = 4f, StepSoftM = 0.6f, DepthFrac = 0.08f, DepthMaxM = 3f, Cross = 0.5f, BedBlendM = 1f;
        public const float RoughFloorM = 0.25f, RoughHardM = 0.5f, RoughFrac = 0.1f, RoughSoil = 0.3f, SlopeLo = 0.05f, SlopeHi = 0.6f, FlatShare = 0.3f;
        public const float DownFrac = DepthFrac * (1 + Cross) + RoughFrac, UpFrac = RoughFrac;

        public static float At(uint seed, float jax, float jaz, float jbx, float jbz, float x, float z, float layer, float hard, float bare, float slope, float a)
        {
            float sf = Grid.Smoothstep(SlopeLo, SlopeHi, slope), expose = FlatShare + (1 - FlatShare) * sf;
            float rough = Math.Min(RoughFloorM + RoughHardM * hard * sf, RoughFrac * a) * (RoughSoil + (1 - RoughSoil) * bare);
            float depth = Math.Min(DepthMaxM, DepthFrac * a) * bare * expose * (0.6f + 0.4f * hard);
            if (rough <= 0 && depth <= 0) return 0;
            float width = GrooveHardM + (GrooveSoftM - GrooveHardM) * (1 - hard);
            float bed = layer / Partings.SpacingM - 0.5f, e = BedBlendM / Partings.SpacingM;
            int b0 = (int)Math.Floor(bed);
            float bt = Grid.Smoothstep(0.5f - e, 0.5f + e, bed - b0);
            Set(seed, 0, jax, jaz, x, z, b0, bt, width, out float ga, out float sa);
            Set(seed + 0x632BE5ABu, 1, jbx, jbz, x, z, b0, bt, width, out float gb, out float sb);
            return rough * (sa + sb) - depth * Math.Min(1 + Cross, ga + gb + Cross * ga * gb);
        }

        static void Set(uint seed, int set, float ux, float uz, float x, float z, int b0, float bt, float width, out float groove, out float step)
        {
            float spacing = SpacingLoM + (SpacingHiM - SpacingLoM) * Unit(Noise.Hash(seed, set, 9));
            float across = x * ux + z * uz, along = z * ux - x * uz;
            int k = (int)Math.Floor(across / spacing);
            if (across < Line(seed, k, spacing)) k--;
            else if (across >= Line(seed, k + 1, spacing)) k++;
            float left = across - Line(seed, k, spacing), right = Line(seed, k + 1, spacing) - across;
            int edge = left < right ? k : k + 1;
            float d = left < right ? left : -right, half = 0.5f * (left + right);
            float o0 = bt < 1 ? Open(seed, edge, b0, along) : 0, o1 = bt > 0 ? Open(seed, edge, b0 + 1, along) : 0;
            float open = o0 + (o1 - o0) * bt;
            float soft = Math.Min(half, StepSoftM + width * (1 - open));
            float lo = Unit(Noise.Hash(seed, edge - 1, 4)) - 0.5f, hi = Unit(Noise.Hash(seed, edge, 4)) - 0.5f;
            step = lo + (hi - lo) * Grid.Smoothstep(-soft, soft, d);
            float g = 1 - Grid.Smoothstep(0, Math.Min(half, width), Math.Abs(d));
            groove = open * g * g;
        }

        static float Line(uint seed, int k, float spacing) => (k + 0.5f + Jitter * (Unit(Noise.Hash(seed, k, 1)) - 0.5f)) * spacing;

        static float Open(uint seed, int edge, int bed, float along) =>
            Grid.Smoothstep(OpenLo, OpenHi, Unit(Noise.Hash(seed ^ (uint)bed * 0x9E3779B9u, edge, 2)) + OpenVary * Noise.Gradient(seed + 3u, along / OpenWaveM, edge * 7.31f + bed * 3.17f));

        static float Unit(uint h) => h * (1f / uint.MaxValue);
    }
}
