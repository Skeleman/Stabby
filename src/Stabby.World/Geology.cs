using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class MemberDef
    {
        public string Stratum;
        public float ThicknessM;
        public float Strength;
    }

    public sealed class FormationDef
    {
        public string Id;
        public string Name;
        public List<MemberDef> Members = new List<MemberDef>();
        public int Cycles;
        public float CycleVary;
        public float Layering;
        public float FractureSpacingM;
        public float FractureStrikeDeg;
        public float FractureSpread;
        public float Weathering;
        public float Permeability;
        public string WeathersTo;

        public float ThicknessM
        {
            get
            {
                float t = 0;
                foreach (var m in Members) t += m.ThicknessM;
                return t;
            }
        }
    }

    public sealed class ColumnDef
    {
        public string Id;
        public List<string> Formations = new List<string>();
    }

    public sealed class GeologyLibrary
    {
        public List<FormationDef> Formations = new List<FormationDef>();
        public List<ColumnDef> Columns = new List<ColumnDef>();

        public FormationDef Find(string id) => Formations.Find(f => f.Id == id);

        public FormationDef Layered => Columns.Count == 0 || Columns[0].Formations.Count == 0 ? null : Find(Columns[0].Formations[0]);

        public static List<string> Validate(GeologyLibrary g)
        {
            var errors = new List<string>();
            if (g.Formations.Count == 0) errors.Add("formations: at least one formation required");
            var ids = new HashSet<string>();
            foreach (var f in g.Formations)
            {
                if (string.IsNullOrEmpty(f.Id) || !ids.Add(f.Id)) errors.Add($"formations: id '{f.Id}' missing or repeated");
                if (f.Members.Count == 0 || f.Members.Count > 12) errors.Add($"formation {f.Id}: members {f.Members.Count} outside 1..12");
                var strata = new HashSet<string>();
                foreach (var m in f.Members)
                {
                    if (string.IsNullOrEmpty(m.Stratum) || !strata.Add(m.Stratum)) errors.Add($"formation {f.Id}: stratum '{m.Stratum}' missing or repeated");
                    if (!(m.ThicknessM >= 0.5f && m.ThicknessM <= 500f)) errors.Add($"formation {f.Id} member {m.Stratum}: thicknessM {m.ThicknessM} outside 0.5..500");
                    if (!(m.Strength >= 0 && m.Strength <= 0.99f)) errors.Add($"formation {f.Id} member {m.Stratum}: strength {m.Strength} outside 0..0.99");
                }
                if (f.Cycles < 0 || f.Cycles > 6) errors.Add($"formation {f.Id}: cycles {f.Cycles} outside 0..6");
                if (!(f.CycleVary >= 0 && f.CycleVary <= 1)) errors.Add($"formation {f.Id}: cycleVary {f.CycleVary} outside 0..1");
                if (!(f.Layering >= 0 && f.Layering <= 1)) errors.Add($"formation {f.Id}: layering {f.Layering} outside 0..1");
                if (!(f.FractureSpacingM >= 3 && f.FractureSpacingM <= 150)) errors.Add($"formation {f.Id}: fractureSpacingM {f.FractureSpacingM} outside 3..150");
                if (!(f.FractureStrikeDeg >= 0 && f.FractureStrikeDeg < 180)) errors.Add($"formation {f.Id}: fractureStrikeDeg {f.FractureStrikeDeg} outside 0..180");
                if (!(f.FractureSpread >= 0 && f.FractureSpread <= 1)) errors.Add($"formation {f.Id}: fractureSpread {f.FractureSpread} outside 0..1");
                if (!(f.Weathering >= 0.2f && f.Weathering <= 3)) errors.Add($"formation {f.Id}: weathering {f.Weathering} outside 0.2..3");
                if (!(f.Permeability >= 0 && f.Permeability <= 1)) errors.Add($"formation {f.Id}: permeability {f.Permeability} outside 0..1");
            }
            if (g.Columns.Count != 1) errors.Add($"columns: {g.Columns.Count}, exactly one until regional columns land");
            foreach (var c in g.Columns)
            {
                if (c.Formations.Count != 1) errors.Add($"column {c.Id}: {c.Formations.Count} formations, exactly one until regional columns land");
                foreach (var id in c.Formations)
                    if (g.Find(id) == null) errors.Add($"column {c.Id}: unknown formation '{id}'");
            }
            if (g.Layered != null && g.Layered.Cycles != 0) errors.Add($"formation {g.Layered.Id}: cycles must be 0 (unbounded) while it is the only formation");
            return errors;
        }

        public void ApplyTo(MaterialLibrary lib, List<string> errors)
        {
            lib.Geology = this;
            var f = Layered;
            if (f == null) return;
            var ordered = new List<StratumDef>();
            foreach (var m in f.Members)
            {
                var s = lib.Strata.Find(x => x.Id == m.Stratum);
                if (s == null) { errors.Add($"formation {f.Id}: unknown stratum '{m.Stratum}'"); continue; }
                s.ThicknessM = m.ThicknessM;
                s.Hardness = m.Strength;
                ordered.Add(s);
            }
            foreach (var s in lib.Strata)
                if (!ordered.Contains(s)) errors.Add($"strata {s.Id}: in no formation");
            lib.Strata = ordered;
            if (f.WeathersTo != null && lib.Find(f.WeathersTo)?.Ground == null) errors.Add($"formation {f.Id}: weathersTo '{f.WeathersTo}' is not a ground material");
        }
    }

    public struct GeoSample
    {
        public int Formation, Member;
        public RockKind Rock;
        public float Strength, Layering, FractureSpacingM, FractureStrikeDeg, FractureSpread, Weathering, Permeability;
        public float BedBelowM, BedAboveM;
        public int WeathersTo;
    }

    public sealed class Geology
    {
        public const float BandStepM = 0.5f, BandBlendM = 4f;

        readonly FormationDef formation;
        readonly int weathersTo;
        readonly float period;
        readonly int[] member;
        readonly RockKind[] rock;
        readonly float[] band, bottom, top;
        readonly uint cycles;
        public readonly float Norm;

        public float PeriodM => period;

        public Geology(WorldConfig c, MaterialLibrary lib)
        {
            formation = lib.Geology?.Layered ?? throw new InvalidOperationException("material library has no geology");
            weathersTo = formation.WeathersTo == null ? -1 : lib.Materials.FindIndex(m => m.Id == formation.WeathersTo);
            period = lib.PeriodM;
            cycles = Rng.Stream(c.Seed, "rock-cycles").NextU32();
            member = lib.Bands(BandStepM);
            rock = Array.ConvertAll(member, k => MaterialLibrary.RockOf(lib.Strata[k]));
            int count = member.Length, reach = (int)(BandBlendM / BandStepM);
            band = new float[count];
            for (int k = 0; k < count; k++)
            {
                float sum = 0;
                for (int d = -reach; d <= reach; d++) sum += lib.Strata[member[((k + d) % count + count) % count]].Hardness;
                band[k] = sum / (2 * reach + 1) * c.StrataContrast;
            }
            double soft = 0, total = 0;
            foreach (var st in lib.Strata) { soft += (1 - st.Hardness * c.StrataContrast) * st.ThicknessM; total += st.ThicknessM; }
            Norm = (float)(total / soft);
            bottom = new float[lib.Strata.Count];
            top = new float[lib.Strata.Count];
            float y = 0;
            for (int s = 0; s < lib.Strata.Count; s++) { bottom[s] = y; y += lib.Strata[s].ThicknessM; top[s] = y; }
        }

        public void At(int i, float z, ref GeoSample s)
        {
            float u = z / period;
            int cycle = (int)Math.Floor(u);
            u = (u - cycle) * band.Length;
            int k = Math.Min(band.Length - 1, (int)u);
            float t = u - k;
            int m = member[k];
            s.Formation = 0;
            s.Member = m;
            s.Rock = rock[k];
            s.Strength = (band[k] + (band[(k + 1) % band.Length] - band[k]) * t) * (1 + formation.CycleVary * (Noise.Hash(cycles, cycle, 0) * (2f / uint.MaxValue) - 1));
            float p = (u / band.Length) * period;
            s.BedBelowM = Math.Max(0, p - bottom[m]);
            s.BedAboveM = Math.Max(0, top[m] - p);
            s.Layering = formation.Layering;
            s.FractureSpacingM = formation.FractureSpacingM;
            s.FractureStrikeDeg = formation.FractureStrikeDeg;
            s.FractureSpread = formation.FractureSpread;
            s.Weathering = formation.Weathering;
            s.Permeability = formation.Permeability;
            s.WeathersTo = weathersTo;
        }
    }
}
