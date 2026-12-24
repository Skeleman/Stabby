using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct FractureZone
    {
        public float Density, Mean, X, Z;
    }

    public sealed class FractureZones
    {
        public const int Levels = 2;
        public const float WarpShare = 0.35f, WarpWave = 3f, RunWave = 2.5f, RunLo = -0.35f, RunHi = 0.15f, HalfLo = 0.07f, HalfHi = 0.24f, StrengthLo = 0.25f, CellsLeast = 3f, HalfCells = 0.7f, MeanSpacings = 40f, DipMostDeg = 88f, SlideDeg = 30f;
        const int MeanSide = 48;
        static readonly float[] Joints = { 30f, 8f }, SpacingLoM = { 220f, 75f }, SpacingHiM = { 520f, 190f };
        static readonly float SlideCos = FMath.Cos(FMath.Radians(SlideDeg));

        struct Lane
        {
            public float X, Z, SpacingM;
            public uint Key;
        }

        readonly Dictionary<FormationDef, Lane[]> lanes = new Dictionary<FormationDef, Lane[]>();
        readonly Dictionary<FormationDef, float> means = new Dictionary<FormationDef, float>(), leans = new Dictionary<FormationDef, float>();
        readonly float cell;
        readonly Joints joints;

        public FractureZones(ulong worldSeed, GeologyLibrary library, float cellM)
        {
            cell = cellM;
            uint seed = Rng.Stream(worldSeed, "rock-fracture-zones").NextU32();
            joints = new Joints(worldSeed);
            var list = new List<Lane>();
            for (int f = 0; f < library.Formations.Count; f++)
            {
                var form = library.Formations[f];
                list.Clear();
                float lean = 0f;
                for (int k = 0; k < form.Fractures.Count; k++)
                {
                    var set = form.Fractures[k];
                    if (set.Gentle) continue;
                    float dip = FMath.Radians(Math.Max(FractureDef.GentleDeg, Math.Min(DipMostDeg, set.DipDeg - set.Spread * Stabby.World.Joints.DipSpreadDeg))), grade = FMath.Sin(dip) / FMath.Cos(dip);
                    lean = lean > 0f ? Math.Min(lean, grade) : grade;
                    joints.Strike(set.StrikeDeg, out float x, out float z);
                    for (int level = 0; level < Levels; level++)
                    {
                        float s = Math.Max(SpacingLoM[level], Math.Min(SpacingHiM[level], Joints[level] * set.SpacingM));
                        if (s < CellsLeast * cell) continue;
                        list.Add(new Lane { X = x, Z = z, SpacingM = s, Key = (uint)Rng.Mix(((ulong)seed << 32) | (uint)((f * 16 + k) * Levels + level)) });
                    }
                }
                lanes[form] = list.ToArray();
                leans[form] = lean;
                means[form] = Mean(lanes[form], seed);
            }
        }

        float Mean(Lane[] own, uint seed)
        {
            if (own.Length == 0) return 0f;
            float span = 0f, sum = 0f;
            foreach (var l in own) span = Math.Max(span, MeanSpacings * l.SpacingM);
            for (int j = 0; j < MeanSide; j++)
            for (int i = 0; i < MeanSide; i++)
                sum += Open(own, (i + Noise.Hash(seed, i, j) * (1f / uint.MaxValue)) / MeanSide * span, (j + Noise.Hash(seed, j + MeanSide, i) * (1f / uint.MaxValue)) / MeanSide * span).Density;
            return sum / (MeanSide * MeanSide);
        }

        static float Draw(uint key, int lane, int use) => Noise.Hash(key, lane, use) * (1f / uint.MaxValue);

        public FractureZone At(FormationDef form, float x, float z)
        {
            if (!lanes.TryGetValue(form, out var own)) return new FractureZone { X = 1f };
            var zone = Open(own, x, z);
            zone.Mean = means[form];
            return zone;
        }

        FractureZone Open(Lane[] own, float x, float z)
        {
            var zone = new FractureZone { X = 1f };
            float open = 1f;
            foreach (var l in own)
            {
                float s = l.SpacingM, wave = WarpWave * s;
                float across = (x * l.X + z * l.Z) / s + WarpShare * Noise.Fbm(l.Key, x / wave, z / wave, 2), along = (z * l.X - x * l.Z) / (RunWave * s);
                int c = (int)Math.Floor(across);
                float most = 0f;
                for (int k = c - 1; k <= c + 1; k++)
                {
                    float d = Math.Abs(across - k - 0.15f - 0.7f * Draw(l.Key, k, 1)), half = HalfLo + (HalfHi - HalfLo) * Draw(l.Key, k, 2), wide = Math.Max(half, HalfCells * cell / s);
                    if (d >= wide) continue;
                    float run = Grid.Smoothstep(RunLo, RunHi, Noise.Gradient(l.Key + 1u, along, k * 7.31f));
                    float v = (StrengthLo + (1f - StrengthLo) * Draw(l.Key, k, 3)) * run * half / wide * (1f - Grid.Smoothstep(0f, wide, d));
                    if (v > most) most = v;
                }
                if (most <= 0f) continue;
                if (most > zone.Density) { zone.X = l.X; zone.Z = l.Z; zone.Density = most; }
                open *= 1f - most;
            }
            zone.Density = 1f - open;
            return zone;
        }

        public float Lean(FormationDef form) => leans.TryGetValue(form, out float lean) ? lean : 0f;

        public float Slide(FormationDef form, int body, float fallX, float fallZ, out float dipX, out float dipZ)
        {
            float reach = SlideCos * (float)Math.Sqrt(fallX * fallX + fallZ * fallZ), flattest = 0f;
            dipX = dipZ = 0f;
            if (reach <= 0f) return 0f;
            int sets = Math.Min(RockRelief.MostSets, form.Fractures.Count);
            for (int k = 0; k < sets; k++)
            {
                if (form.Fractures[k].Gentle) continue;
                var set = joints.Set(body, form.Fractures[k], k);
                float lean = Math.Abs(set.Lean), side = set.Lean < 0f ? 1f : -1f;
                if (lean <= flattest || side * (fallX * set.Z - fallZ * set.X) < reach) continue;
                flattest = lean;
                dipX = side * set.Z;
                dipZ = -side * set.X;
            }
            return flattest > 0f ? 1f / flattest : 0f;
        }

        public static float Spacing(FormationDef form)
        {
            float sum = 0f;
            int count = 0;
            foreach (var set in form.Fractures)
                if (!set.Gentle) { sum += set.SpacingM; count++; }
            return count > 0 ? sum / count : Blocks.SpacingM;
        }

        public bool Nearest(FormationDef form, float ux, float uz, out float x, out float z)
        {
            x = ux; z = uz;
            if (!lanes.TryGetValue(form, out var own) || own.Length == 0) return false;
            float best = 0f;
            foreach (var l in own)
            {
                float along = l.X * ux + l.Z * uz;
                if (Math.Abs(along) <= Math.Abs(best)) continue;
                best = along;
                x = along < 0 ? -l.X : l.X;
                z = along < 0 ? -l.Z : l.Z;
            }
            return true;
        }
    }
}
