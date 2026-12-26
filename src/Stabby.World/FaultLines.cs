using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct FaultSettings
    {
        public float PerKm2, ActiveYears, BackM, WanderM, WanderWavelengthM, SplayShare;
        public float LengthLoM, LengthHiM, ThrowLoM, ThrowHiM;
    }

    public sealed class FaultLines
    {
        public struct Line
        {
            public float X, Y, Dx, Dy, Length, Throw, Side;
            public uint Seed;
        }

        const int Tries = 8, Splays = 2, Octaves = 7;
        const float FadeEnds = 0.35f, OffBelt = 0.1f, StrikeTurn = 0.35f, SplayTurnLo = 0.35f, SplayTurnHi = 0.6f;
        public readonly List<Line> Lines = new List<Line>();
        readonly FaultSettings set;
        readonly float start, reach;

        public FaultLines(WorldConfig c, FaultSettings f)
        {
            set = f;
            reach = f.WanderM + f.BackM;
            start = c.YearsAfter(c.StepCount) - f.ActiveYears;
            float span = c.Size * c.CellMeters;
            var r = Rng.Stream(c.Seed, "strata-faults");
            float want = f.PerKm2 * span * span * 1e-6f;
            int count = (int)want + (r.NextFloat() < want - (int)want ? 1 : 0);
            if (count == 0) return;
            var plates = c.PlateUplift ? Plates.Generate(c) : null;
            for (int k = 0; k < count; k++)
                for (int t = 0; t < Tries; t++)
                {
                    float u = r.NextFloat(), v = r.NextFloat(), dx = 1, dy = 0, belt = 1, keep = r.NextFloat();
                    plates?.Strike(u, v, out dx, out dy, out belt);
                    if (keep > OffBelt + (1 - OffBelt) * belt) continue;
                    Turn(ref dx, ref dy, r.Range(-StrikeTurn, StrikeTurn));
                    float size = r.NextFloat();
                    size *= size;
                    float length = f.LengthLoM + (f.LengthHiM - f.LengthLoM) * size, lift = (f.ThrowLoM + (f.ThrowHiM - f.ThrowLoM) * size) * r.Range(0.7f, 1f);
                    var main = new Line { X = u * span - 0.5f * length * dx, Y = v * span - 0.5f * length * dy, Dx = dx, Dy = dy, Length = length, Throw = lift, Side = r.NextFloat() < 0.5f ? -1 : 1, Seed = r.NextU32() };
                    Lines.Add(main);
                    for (int s = 0; s < Splays; s++)
                    {
                        float at = r.Range(0.25f, 0.75f) * length, turn = r.Range(SplayTurnLo, SplayTurnHi) * (r.NextFloat() < 0.5f ? -1 : 1), part = r.Range(0.15f, 0.35f), share = r.Range(0.3f, 0.6f);
                        uint seed = r.NextU32();
                        if (r.NextFloat() >= f.SplayShare) continue;
                        float bend = Trace(main, at), sx = dx, sy = dy;
                        Turn(ref sx, ref sy, turn);
                        Lines.Add(new Line { X = main.X + at * dx - bend * dy, Y = main.Y + at * dy + bend * dx, Dx = sx, Dy = sy, Length = part * length, Throw = share * lift, Side = main.Side, Seed = seed });
                    }
                    break;
                }
        }

        static void Turn(ref float dx, ref float dy, float turn)
        {
            float tx = dx - turn * dy, ty = dy + turn * dx, len = (float)Math.Sqrt(tx * tx + ty * ty);
            dx = tx / len; dy = ty / len;
        }

        float Trace(in Line l, float along) => set.WanderM * Noise.Fbm(l.Seed, along / set.WanderWavelengthM, 0.37f, Octaves);

        public static float ThrowAt(in Line l, float along)
        {
            float t = along / l.Length;
            return t <= 0 || t >= 1 ? 0 : l.Throw * Grid.Smoothstep(0, FadeEnds, t) * (1 - Grid.Smoothstep(1 - FadeEnds, 1, t));
        }

        public bool Beside(in Line l, float x, float y, out float along, out float away)
        {
            float px = x - l.X, py = y - l.Y;
            along = px * l.Dx + py * l.Dy;
            away = 0;
            if (along <= 0 || along >= l.Length) return false;
            float across = py * l.Dx - px * l.Dy;
            if (Math.Abs(across) > reach) return false;
            away = l.Side * (across - Trace(l, along));
            return true;
        }

        public int[] Row(float y)
        {
            var near = new List<int>();
            for (int k = 0; k < Lines.Count; k++)
            {
                var l = Lines[k];
                float end = l.Y + l.Dy * l.Length;
                if (y > Math.Min(l.Y, end) - reach && y < Math.Max(l.Y, end) + reach) near.Add(k);
            }
            return near.ToArray();
        }

        public float Slip(int[] row, float x, float y)
        {
            float sum = 0;
            foreach (int k in row)
                if (Beside(Lines[k], x, y, out float along, out float away) && away > 0 && away < set.BackM)
                    sum += ThrowAt(Lines[k], along) * (1 - Grid.Smoothstep(0, set.BackM, away));
            return sum;
        }

        public float Slip(float x, float y) => Lines.Count == 0 ? 0 : Slip(Row(y), x, y);

        public float Share(float years) => Math.Max(0, Math.Min(1, (years - start) / set.ActiveYears));

        public static List<string> Validate(FaultSettings f)
        {
            var errors = new List<string>();
            void In(string name, float v, float lo, float hi) { if (!(v >= lo && v <= hi)) errors.Add($"faults.{name} {v} outside {lo}..{hi}"); }
            In("perKm2", f.PerKm2, 0, 2);
            In("activeYears", f.ActiveYears, 1e3f, 1e7f);
            In("backM", f.BackM, 100, 5000);
            In("wanderM", f.WanderM, 0, 1000);
            In("wanderWavelengthM", f.WanderWavelengthM, 200, 20000);
            In("splayShare", f.SplayShare, 0, 1);
            In("lengthM[0]", f.LengthLoM, 200, f.LengthHiM);
            In("lengthM[1]", f.LengthHiM, f.LengthLoM, 40000);
            In("throwM[0]", f.ThrowLoM, 0, f.ThrowHiM);
            In("throwM[1]", f.ThrowHiM, f.ThrowLoM, 300);
            return errors;
        }
    }
}
