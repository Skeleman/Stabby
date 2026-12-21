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
        public float BaseM;
        public List<string> Formations = new List<string>();
    }

    public sealed class BedDef
    {
        public int Formation, Member, Stratum;
        public float BottomM, TopM, Strength;
    }

    public sealed class GeologyLibrary
    {
        public const float MaxSpanM = 16000f;

        public List<FormationDef> Formations = new List<FormationDef>();
        public List<ColumnDef> Columns = new List<ColumnDef>();
        public List<BedDef> Beds = new List<BedDef>();

        public FormationDef Find(string id) => Formations.Find(f => f.Id == id);

        public ColumnDef Column => Columns.Count == 0 ? null : Columns[0];

        public float BaseM => Column?.BaseM ?? 0;

        public float SpanM => Beds.Count == 0 ? 0 : Beds[Beds.Count - 1].TopM;

        public float Layering
        {
            get
            {
                float most = 0;
                foreach (var f in Formations) most = Math.Max(most, f.Layering);
                return most;
            }
        }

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
                    if (!(m.ThicknessM >= 0.5f && m.ThicknessM <= 3000f)) errors.Add($"formation {f.Id} member {m.Stratum}: thicknessM {m.ThicknessM} outside 0.5..3000");
                    if (!(m.Strength >= 0 && m.Strength <= 0.99f)) errors.Add($"formation {f.Id} member {m.Stratum}: strength {m.Strength} outside 0..0.99");
                }
                if (f.Cycles < 0 || f.Cycles > 60) errors.Add($"formation {f.Id}: cycles {f.Cycles} outside 0..60");
                if (!(f.CycleVary >= 0 && f.CycleVary <= 1)) errors.Add($"formation {f.Id}: cycleVary {f.CycleVary} outside 0..1");
                if (!(f.Layering >= 0 && f.Layering <= 1)) errors.Add($"formation {f.Id}: layering {f.Layering} outside 0..1");
                if (!(f.FractureSpacingM >= 3 && f.FractureSpacingM <= 150)) errors.Add($"formation {f.Id}: fractureSpacingM {f.FractureSpacingM} outside 3..150");
                if (!(f.FractureStrikeDeg >= 0 && f.FractureStrikeDeg < 180)) errors.Add($"formation {f.Id}: fractureStrikeDeg {f.FractureStrikeDeg} outside 0..180");
                if (!(f.FractureSpread >= 0 && f.FractureSpread <= 1)) errors.Add($"formation {f.Id}: fractureSpread {f.FractureSpread} outside 0..1");
                if (!(f.Weathering >= 0.2f && f.Weathering <= 3)) errors.Add($"formation {f.Id}: weathering {f.Weathering} outside 0.2..3");
                if (!(f.Permeability >= 0 && f.Permeability <= 1)) errors.Add($"formation {f.Id}: permeability {f.Permeability} outside 0..1");
            }
            if (g.Columns.Count != 1) errors.Add($"columns: {g.Columns.Count}, exactly one until the terrain shader reads a column id");
            foreach (var c in g.Columns)
            {
                if (c.Formations.Count == 0) errors.Add($"column {c.Id}: no formations");
                if (!(c.BaseM >= -12000f && c.BaseM <= 0)) errors.Add($"column {c.Id}: baseM {c.BaseM} outside -12000..0");
                float span = 0;
                foreach (var id in c.Formations)
                {
                    var f = g.Find(id);
                    if (f == null) errors.Add($"column {c.Id}: unknown formation '{id}'");
                    else span += f.ThicknessM * Math.Max(1, f.Cycles) * (1 + 0.5f * f.CycleVary);
                }
                if (span > MaxSpanM) errors.Add($"column {c.Id}: up to {span:F0} m thick, over {MaxSpanM} m");
            }
            return errors;
        }

        static float Vary(int formation, int cycle, int member) => Noise.Hash(0x5eed6e01u + (uint)formation, cycle, member) * (2f / uint.MaxValue) - 1;

        public void ApplyTo(MaterialLibrary lib, List<string> errors)
        {
            lib.Geology = this;
            Beds.Clear();
            var col = Column;
            if (col == null) return;
            var ordered = new List<StratumDef>();
            var at = new List<StratumDef>();
            float y = 0;
            foreach (var id in col.Formations)
            {
                var f = Find(id);
                if (f == null) continue;
                int fi = Formations.IndexOf(f);
                if (f.WeathersTo != null && lib.Find(f.WeathersTo)?.Ground == null) errors.Add($"formation {f.Id}: weathersTo '{f.WeathersTo}' is not a ground material");
                for (int cy = 0; cy < Math.Max(1, f.Cycles); cy++)
                    for (int mi = 0; mi < f.Members.Count; mi++)
                    {
                        var m = f.Members[mi];
                        var s = lib.Strata.Find(x => x.Id == m.Stratum);
                        if (s == null) { errors.Add($"formation {f.Id}: unknown stratum '{m.Stratum}'"); continue; }
                        if (!ordered.Contains(s)) ordered.Add(s);
                        float t = m.ThicknessM * (1 + 0.5f * f.CycleVary * Vary(fi, cy, mi));
                        float str = Math.Min(0.99f, Math.Max(0f, m.Strength * (1 + 0.25f * f.CycleVary * Vary(fi, cy, mi + 32))));
                        Beds.Add(new BedDef { Formation = fi, Member = mi, BottomM = y, TopM = y + t, Strength = str });
                        at.Add(s);
                        y += t;
                    }
            }
            foreach (var s in lib.Strata)
                if (!ordered.Contains(s)) errors.Add($"strata {s.Id}: in no formation of column {col.Id}");
            for (int k = 0; k < Beds.Count; k++) Beds[k].Stratum = ordered.IndexOf(at[k]);
            for (int si = 0; si < ordered.Count; si++)
            {
                float sum = 0, total = 0;
                foreach (var b in Beds)
                {
                    if (b.Stratum != si) continue;
                    sum += b.Strength * (b.TopM - b.BottomM);
                    total += b.TopM - b.BottomM;
                }
                ordered[si].ThicknessM = total;
                ordered[si].Hardness = total > 0 ? sum / total : 0;
            }
            lib.Strata = ordered;
        }

        public int[] BedBands(float stepM)
        {
            var bands = new int[Math.Max(1, (int)Math.Ceiling(SpanM / stepM))];
            int b = 0;
            for (int k = 0; k < bands.Length; k++)
            {
                float y = (k + 0.5f) * stepM;
                while (b < Beds.Count - 1 && y >= Beds[b].TopM) b++;
                bands[k] = b;
            }
            return bands;
        }

        public float[] LayeringBands(float stepM)
        {
            var bands = BedBands(stepM);
            var r = new float[bands.Length];
            for (int k = 0; k < bands.Length; k++) r[k] = Beds.Count == 0 ? 0 : Formations[Beds[bands[k]].Formation].Layering;
            return r;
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

        readonly List<FormationDef> formations;
        readonly List<BedDef> beds;
        readonly int[] weathersTo;
        readonly int[] bed;
        readonly RockKind[] rock;
        readonly float[] band;
        public readonly float Norm, BaseM, SpanM;

        public Geology(WorldConfig c, MaterialLibrary lib)
        {
            var g = lib.Geology ?? throw new InvalidOperationException("material library has no geology");
            if (g.Beds.Count == 0) throw new InvalidOperationException("geology column has no beds");
            formations = g.Formations;
            beds = g.Beds;
            BaseM = g.BaseM;
            SpanM = g.SpanM;
            weathersTo = formations.ConvertAll(f => f.WeathersTo == null ? -1 : lib.Materials.FindIndex(m => m.Id == f.WeathersTo)).ToArray();
            bed = g.BedBands(BandStepM);
            rock = Array.ConvertAll(bed, k => MaterialLibrary.RockOf(lib.Strata[beds[k].Stratum]));
            int count = bed.Length, reach = (int)(BandBlendM / BandStepM);
            band = new float[count];
            for (int k = 0; k < count; k++)
            {
                float sum = 0;
                for (int d = -reach; d <= reach; d++) sum += beds[bed[Math.Min(count - 1, Math.Max(0, k + d))]].Strength;
                band[k] = sum / (2 * reach + 1) * c.StrataContrast;
            }
            double soft = 0, total = 0;
            foreach (var b in beds) { soft += (1 - b.Strength * c.StrataContrast) * (b.TopM - b.BottomM); total += b.TopM - b.BottomM; }
            Norm = (float)(total / soft);
        }

        public void At(int i, float z, ref GeoSample s)
        {
            float u = z / BandStepM;
            int k = Math.Min(band.Length - 1, Math.Max(0, (int)Math.Floor(u)));
            float t = Math.Min(1f, Math.Max(0f, u - k));
            var b = beds[bed[k]];
            var f = formations[b.Formation];
            s.Formation = b.Formation;
            s.Member = b.Member;
            s.Rock = rock[k];
            s.Strength = band[k] + (band[Math.Min(band.Length - 1, k + 1)] - band[k]) * t;
            float zc = Math.Min(b.TopM, Math.Max(b.BottomM, z));
            s.BedBelowM = zc - b.BottomM;
            s.BedAboveM = b.TopM - zc;
            s.Layering = f.Layering;
            s.FractureSpacingM = f.FractureSpacingM;
            s.FractureStrikeDeg = f.FractureStrikeDeg;
            s.FractureSpread = f.FractureSpread;
            s.Weathering = f.Weathering;
            s.Permeability = f.Permeability;
            s.WeathersTo = weathersTo[b.Formation];
        }
    }
}
