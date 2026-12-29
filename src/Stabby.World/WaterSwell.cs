using System;
using System.Globalization;
using System.Text;

namespace Stabby.World
{
    public struct SwellParams
    {
        public float Height, Length, ShorePeriod, ShoreHeight;

        public SwellParams(float height, float length, float shorePeriod, float shoreHeight)
        {
            Height = height; Length = length; ShorePeriod = shorePeriod; ShoreHeight = shoreHeight;
        }

        public float Period => (float)Math.Sqrt(2 * Math.PI * Length / WaterSwell.Gravity);
    }

    public static class WaterSwell
    {
        public const float Gravity = 9.81f;
        public static readonly float[] TrainLength = { 1f, 0.66f, 0.47f, 0.31f, 0.21f, 0.14f, 0.095f };
        const float Part0 = 1f, Part1 = 0.72f, Part2 = 0.55f, Part3 = 0.4f, Part4 = 0.29f, Part5 = 0.2f, Part6 = 0.14f;
        public static readonly float[] TrainPart = { Part0, Part1, Part2, Part3, Part4, Part5, Part6 };
        public static readonly float[] TrainSharp = { 0.6f, 0.6f, 0.65f, 0.7f, 0.8f, 0.85f, 0.9f };
        public static readonly float[] TrainPhase = { 0f, 0.37f, 0.71f, 0.19f, 0.53f, 0.83f, 0.29f };
        public const float GroupDepth = 0.3f, GroupX = 0.8f, GroupZ = 0.6f, GroupLength = 260f, GroupSpeed = 4f;
        public const float WarpGain = 0.25f, WarpAX = 0.6f, WarpAZ = 0.8f, WarpALength = 3100f, WarpBX = -0.8f, WarpBZ = 0.6f, WarpBLength = 2700f;
        public const float ShoreStart = 12f, ShoreFull = 4f, ShoreRef = 8f, Breaking = 0.39f, ShoreEase = 0.125f, TrainCross = 0.41f, RunMax = 0.15f, RunLand = 0.8f, PlumeLift = 0.35f;

        public static readonly SwellParams Sea = new SwellParams(0.5f, 44f, 7f, 0.22f);
        public static readonly SwellParams Lake = new SwellParams(0.07f, 28f, 3f, 0.07f);

        public const float ShoreFade = 0.3f, PeakShare = 0.5f, OpenPeak = (Part0 + Part1 + Part2 + Part3 + Part4 + Part5 + Part6) * (1 + GroupDepth);

        public static float OpenScale(in SwellParams p, float depth)
        {
            if (depth <= 0 || p.Height <= 0) return 0;
            return (1 - ShoreFade * ShoreWeight(depth)) * Math.Min(1, Breaking * depth / Math.Max(p.Height * OpenPeak * PeakShare, 1e-4f));
        }

        public static float ShoreWeight(float depth) => Saturate((ShoreStart - depth) / (ShoreStart - ShoreFull));

        public static float ShoreAmplitude(in SwellParams p, float depth)
        {
            if (depth <= 0) return 0;
            float grown = p.ShoreHeight * (float)FMath.Pow(ShoreRef / depth, 0.25);
            return Math.Min(grown, Breaking * depth) * ShoreWeight(depth);
        }

        public static float PeakAmplitude(in SwellParams p)
        {
            float shore = 0;
            for (int k = 1; k <= (int)(ShoreStart * 100); k++) shore = Math.Max(shore, ShoreAmplitude(p, k * 0.01f));
            return p.Height * OpenPeak + shore;
        }

        public static float ShoreWavelength(in SwellParams p) => p.ShorePeriod * (float)Math.Sqrt(Gravity * ShoreFull);

        public static float Sample(in SwellParams p, float x, float z, float t, float depth, float shoreDist, float dirX, float dirZ, float wayX, float wayZ, float spacing, float lo, out float dhdx, out float dhdz, out float crest)
        {
            dhdx = 0; dhdz = 0; crest = 0;
            if (depth <= 0) return 0;
            float h = 0, open = OpenScale(p, depth);
            if (open > 0)
            {
                float gc = GroupX * wayX + GroupZ * wayZ, gw = GroupDepth * Math.Abs(gc);
                float gdx = gc < 0 ? -GroupX : GroupX, gdz = gc < 0 ? -GroupZ : GroupZ;
                float group = 1 + gw * Wave((x * gdx + z * gdz - t * GroupSpeed) / GroupLength, 0, out float dg);
                float warp = WarpGain * (Wave((x * WarpAX + z * WarpAZ) / WarpALength, 0, out float dwa) + Wave((x * WarpBX + z * WarpBZ) / WarpBLength, 0, out float dwb));
                float wx = WarpGain * (dwa * WarpAX / WarpALength + dwb * WarpBX / WarpBLength);
                float wz = WarpGain * (dwa * WarpAZ / WarpALength + dwb * WarpBZ / WarpBLength);
                float il = 1 / p.Length, tr = t * (float)Math.Sqrt(Gravity * il / (2 * Math.PI)), gate = p.Length / (spacing * lo), oa = p.Height * open;
                float sum = 0, sx = 0, sz = 0;
                for (int k = 0; k < TrainLength.Length; k++)
                {
                    float a = oa * TrainPart[k] * Saturate(gate * TrainLength[k] - 1);
                    float ax = ShaderTrainX[k], az = ShaderTrainZ[k], bx = -az, bz = ax;
                    float ca = ax * wayX + az * wayZ, cb = bx * wayX + bz * wayZ, ik = il / TrainLength[k];
                    float kax = (ca < 0 ? -ax : ax) * ik, kaz = (ca < 0 ? -az : az) * ik, kbx = (cb < 0 ? -bx : bx) * ik, kbz = (cb < 0 ? -bz : bz) * ik;
                    float ph = TrainPhase[k] + warp * (k + 1) - tr * (float)Math.Sqrt(1 / TrainLength[k]);
                    float aa = a * Math.Abs(ca), ab = a * Math.Abs(cb);
                    sum += aa * Wave(x * kax + z * kaz + ph, TrainSharp[k], out float dka) + ab * Wave(x * kbx + z * kbz + ph + TrainCross, TrainSharp[k], out float dkb);
                    sx += aa * dka * (kax + wx * (k + 1)) + ab * dkb * (kbx + wx * (k + 1));
                    sz += aa * dka * (kaz + wz * (k + 1)) + ab * dkb * (kbz + wz * (k + 1));
                }
                h += group * sum;
                dhdx += group * sx + gw * dg * gdx / GroupLength * sum;
                dhdz += group * sz + gw * dg * gdz / GroupLength * sum;
            }
            float amp = ShoreAmplitude(p, depth);
            if (amp > 0)
            {
                float c = ShoreWavelength(p), sharp = Saturate(1 - depth / ShaderSharpDepth), sd = Math.Max(shoreDist, 0), near = Math.Max(0, 1 - sd);
                float on = Saturate((0.5f * c / spacing - lo) / lo);
                float w = Wave(2 * (sd - ShoreEase * near * near) / c + t / p.ShorePeriod, sharp, out float ds);
                h += amp * on * w;
                float g = 2 * amp * on * ds * (1 + 2 * ShoreEase * near) / c;
                dhdx -= g * dirX;
                dhdz -= g * dirZ;
                crest = on * sharp * ShoreWeight(depth) * Smoothstep(0.7f, 0.97f, w);
            }
            return h;
        }

        public static float Wave(float phase, float sharp, out float slope)
        {
            float f = phase - (float)Math.Floor(phase);
            float sign = f < 0.5f ? -1 : 1;
            float tri = Math.Abs(f - 0.5f) * 4 - 1;
            float s = tri * (1.5f - 0.5f * tri * tri);
            float dsdtri = 1.5f - 1.5f * tri * tri;
            slope = (1 + sharp * s) * dsdtri * 4 * sign;
            return s + sharp * ((s + 1) * (s + 1) * 0.5f - 1 - s);
        }

        static float Saturate(float v) => v < 0 ? 0 : v > 1 ? 1 : v;

        static float Smoothstep(float a, float b, float v)
        {
            float u = Saturate((v - a) / (b - a));
            return u * u * (3 - 2 * u);
        }

        public static readonly float[] ShaderTrainX = { 0.799f, 0.156f, 0.966f, 0.515f, 0.999f, 0.669f, 0.899f };
        public static readonly float[] ShaderTrainZ = { 0.602f, 0.988f, 0.259f, 0.857f, 0.052f, 0.743f, 0.438f };
        public const float ShaderSharpDepth = 2.5f, ShaderShoreSlope = 0.05f;

        public static string Hlsl()
        {
            var s = new StringBuilder();
            s.Append("#ifndef STABBY_LIQUID_CONSTS\n#define STABBY_LIQUID_CONSTS\n");
            s.Append("static const int SwTrains = ").Append(TrainLength.Length).Append(";\n");
            Table(s, "SwTrainL", TrainLength, l => l);
            s.Append("static const float2 SwTrainD[").Append(TrainLength.Length).Append("] = { ");
            for (int i = 0; i < ShaderTrainX.Length; i++)
                s.Append(i > 0 ? ", " : "").Append("float2(").Append(F(ShaderTrainX[i])).Append(", ").Append(F(ShaderTrainZ[i])).Append(')');
            s.Append(" };\n");
            Table(s, "SwTrainInvL", TrainLength, l => 1 / l);
            Table(s, "SwTrainRate", TrainLength, l => (float)Math.Sqrt(1 / l));
            Table(s, "SwTrainP", TrainPart, v => v);
            Table(s, "SwTrainS", TrainSharp, v => v);
            Table(s, "SwTrainPh", TrainPhase, v => v);
            Pair(s, "SwGroupDir", GroupX, GroupZ);
            Pair(s, "SwWarpA", WarpAX, WarpAZ);
            Pair(s, "SwWarpB", WarpBX, WarpBZ);
            Value(s, "SwGroupDepth", GroupDepth);
            Value(s, "SwGroupL", GroupLength);
            Value(s, "SwGroupSpeed", GroupSpeed);
            Value(s, "SwWarpGain", WarpGain);
            Value(s, "SwWarpAL", WarpALength);
            Value(s, "SwWarpBL", WarpBLength);
            Value(s, "SwPeak", OpenPeak);
            Value(s, "SwStart", ShoreStart);
            Value(s, "SwFull", ShoreFull);
            Value(s, "SwRef", ShoreRef);
            Value(s, "SwBreaking", Breaking);
            Value(s, "SwSharp", ShaderSharpDepth);
            Value(s, "SwEase", ShoreEase);
            Value(s, "SwShoreSlope", ShaderShoreSlope);
            Value(s, "SwShoreFade", ShoreFade);
            Value(s, "SwPeakShare", PeakShare);
            Value(s, "RunMax", RunMax);
            Value(s, "RunLand", RunLand);
            Value(s, "PlumeLift", PlumeLift);
            Value(s, "Gravity", Gravity);
            Value(s, "SlopeRange", LiquidCodes.SlopeRange);
            Value(s, "LiquidSea", LiquidCodes.Sea);
            Value(s, "LiquidLake", LiquidCodes.Lake);
            Value(s, "LiquidPool", LiquidCodes.Pool);
            Value(s, "SeaGate", LiquidCodes.SeaGate);
            Value(s, "LakeGate", LiquidCodes.LakeGate);
            Value(s, "DischargeOctaves", LiquidCodes.DischargeOctaves);
            s.Append("#endif\n");
            return s.ToString();
        }

        static string F(float v) => v.ToString("0.######", CultureInfo.InvariantCulture);
        static void Value(StringBuilder s, string name, float v) => s.Append("static const float ").Append(name).Append(" = ").Append(F(v)).Append(";\n");
        static void Pair(StringBuilder s, string name, float x, float z) => s.Append("static const float2 ").Append(name).Append(" = float2(").Append(F(x)).Append(", ").Append(F(z)).Append(");\n");
        static void Table(StringBuilder s, string name, float[] src, Func<float, float> f)
        {
            s.Append("static const float ").Append(name).Append('[').Append(src.Length).Append("] = { ");
            for (int i = 0; i < src.Length; i++) s.Append(i > 0 ? ", " : "").Append(F(f(src[i])));
            s.Append(" };\n");
        }
    }
}
