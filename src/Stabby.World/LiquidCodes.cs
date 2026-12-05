using System;

namespace Stabby.World
{
    public static class LiquidCodes
    {
        public const float Sea = 1f, Lake = 0.5f, Pool = 0f;
        public const float SeaGate = 0.99f, LakeGate = 0.25f;
        public const float SlopeRange = 0.1f, DischargeOctaves = 9f;

        public static bool IsSea(float kind) => kind >= SeaGate;
        public static bool IsOpen(float kind) => kind > LakeGate;
        public static float DischargeResponse(float discharge)
        {
            float q = (float)(FMath.Log(1 + Math.Max(discharge, 0)) / FMath.Log(2) / DischargeOctaves);
            return q < 0 ? 0 : q > 1 ? 1 : q;
        }
        public static float FallTime(float drop) => (float)Math.Sqrt(2 * Math.Max(drop, 0) / WaterSwell.Gravity);
    }
}
