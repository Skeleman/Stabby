using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class MemberDef
    {
        public string Stratum;
        public float ThicknessM;
        public float Strength;
        public float Continuity = 1;
    }

    public sealed class FractureDef
    {
        public float SpacingM, StrikeDeg, DipDeg, Spread;

        public const float GentleDeg = 45f;

        public bool Gentle => DipDeg < GentleDeg;
    }

    public sealed class FormationDef
    {
        public string Id;
        public string Name;
        public List<MemberDef> Members = new List<MemberDef>();
        public int Cycles;
        public float CycleVary;
        public float Layering, SheetM;
        public List<FractureDef> Fractures = new List<FractureDef>();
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
        public int Formation, Member, Stratum, Cycle;
        public float BottomM, TopM, Strength, Continuity;
    }

    public sealed class GeologyLibrary
    {
        public const float MaxSpanM = 16000f;

        public List<FormationDef> Formations = new List<FormationDef>();
        public List<ColumnDef> Columns = new List<ColumnDef>();
        public string[] Bodies = new string[5];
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
                if (f.Members.Count > 12) errors.Add($"formation {f.Id}: members {f.Members.Count} over 12");
                var strata = new HashSet<string>();
                foreach (var m in f.Members)
                {
                    if (string.IsNullOrEmpty(m.Stratum) || !strata.Add(m.Stratum)) errors.Add($"formation {f.Id}: stratum '{m.Stratum}' missing or repeated");
                    if (!(m.ThicknessM >= 0.5f && m.ThicknessM <= 3000f)) errors.Add($"formation {f.Id} member {m.Stratum}: thicknessM {m.ThicknessM} outside 0.5..3000");
                    if (!(m.Strength >= 0 && m.Strength <= 0.99f)) errors.Add($"formation {f.Id} member {m.Stratum}: strength {m.Strength} outside 0..0.99");
                    if (!(m.Continuity >= 0 && m.Continuity <= 1)) errors.Add($"formation {f.Id} member {m.Stratum}: continuity {m.Continuity} outside 0..1");
                }
                if (f.Cycles < 0 || f.Cycles > 60) errors.Add($"formation {f.Id}: cycles {f.Cycles} outside 0..60");
                if (!(f.CycleVary >= 0 && f.CycleVary <= 1)) errors.Add($"formation {f.Id}: cycleVary {f.CycleVary} outside 0..1");
                if (!(f.Layering >= 0 && f.Layering <= 1)) errors.Add($"formation {f.Id}: layering {f.Layering} outside 0..1");
                if (f.Fractures.Count < 2 || f.Fractures.Count > 3) errors.Add($"formation {f.Id}: fracture sets {f.Fractures.Count} outside 2..3");
                int gentle = 0;
                foreach (var x in f.Fractures)
                {
                    if (!(x.SpacingM >= 2 && x.SpacingM <= 150)) errors.Add($"formation {f.Id}: fracture spacingM {x.SpacingM} outside 2..150");
                    if (!(x.StrikeDeg >= 0 && x.StrikeDeg < 180)) errors.Add($"formation {f.Id}: fracture strikeDeg {x.StrikeDeg} outside 0..180");
                    if (!(x.DipDeg >= 0 && x.DipDeg <= 90)) errors.Add($"formation {f.Id}: fracture dipDeg {x.DipDeg} outside 0..90");
                    if (!(x.Spread >= 0 && x.Spread <= 1)) errors.Add($"formation {f.Id}: fracture spread {x.Spread} outside 0..1");
                    if (x.Gentle) gentle++;
                }
                if (gentle != 1) errors.Add($"formation {f.Id}: {gentle} gentle fracture sets (dip under {FractureDef.GentleDeg}), exactly one required");
                if (!(f.Weathering >= 0.2f && f.Weathering <= 3)) errors.Add($"formation {f.Id}: weathering {f.Weathering} outside 0.2..3");
                if (!(f.SheetM == 0 || f.SheetM >= 0.5f && f.SheetM <= 3)) errors.Add($"formation {f.Id}: sheetM {f.SheetM} is neither 0 nor 0.5..3");
                if (f.SheetM > 0 && f.Cycles > 0) errors.Add($"formation {f.Id}: layered rock has no sheets");
                if (!(f.Permeability >= 0 && f.Permeability <= 1)) errors.Add($"formation {f.Id}: permeability {f.Permeability} outside 0..1");
            }
            for (int k = 0; k < g.Bodies.Length; k++)
                if (g.Bodies[k] == null || g.Find(g.Bodies[k]) == null) errors.Add($"bodies {(RockKind)k}: unknown formation '{g.Bodies[k]}'");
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
                    else if (f.Members.Count == 0) errors.Add($"column {c.Id}: formation {id} has no members");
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
                {
                    int first = Beds.Count;
                    for (int mi = 0; mi < f.Members.Count; mi++)
                    {
                        var m = f.Members[mi];
                        var s = lib.Strata.Find(x => x.Id == m.Stratum);
                        if (s == null) { errors.Add($"formation {f.Id}: unknown stratum '{m.Stratum}'"); continue; }
                        if (!ordered.Contains(s)) ordered.Add(s);
                        float t = m.ThicknessM * (1 + 0.5f * f.CycleVary * Vary(fi, cy, mi));
                        float str = Math.Min(0.99f, Math.Max(0f, m.Strength * (1 + 0.25f * f.CycleVary * Vary(fi, cy, mi + 32))));
                        Beds.Add(new BedDef { Formation = fi, Member = mi, Cycle = first, BottomM = y, TopM = y + t, Strength = str, Continuity = m.Continuity });
                        at.Add(s);
                        y += t;
                    }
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

        float Thick(int k) => Beds[k].TopM - Beds[k].BottomM;

        public int Owns(int k) => (k > 0 && Geology.Owner(Thick(k - 1), Thick(k)) == 1 ? 1 : 0) | (k + 1 < Beds.Count && Geology.Owner(Thick(k), Thick(k + 1)) == 1 ? 0 : 2);

        public float[] Pinched()
        {
            var top = new float[Beds.Count];
            for (int a = 0, b; a < Beds.Count; a = b)
            {
                float kept = 0, lost = 0;
                for (b = a; b < Beds.Count && Beds[b].Cycle == Beds[a].Cycle; b++)
                {
                    float t = Beds[b].TopM - Beds[b].BottomM;
                    kept += t * Beds[b].Continuity;
                    lost += t * (1 - Beds[b].Continuity);
                }
                float y = Beds[a].BottomM;
                for (int k = a; k < b; k++)
                {
                    float t = Beds[k].TopM - Beds[k].BottomM;
                    y += kept > 0 ? t * Beds[k].Continuity * (1 + lost / kept) : t;
                    top[k] = y;
                }
            }
            return top;
        }

        public float[] Shift(float stepM)
        {
            int count = Math.Max(1, (int)Math.Ceiling(SpanM / stepM));
            var shift = new float[count + 1];
            var top = Pinched();
            for (int i = 0, k = 0; i <= count; i++)
            {
                float z = Math.Min(SpanM, i * stepM);
                while (k < Beds.Count - 1 && z >= top[k]) k++;
                float lo = k == 0 ? 0 : top[k - 1], hi = top[k], t = Beds[k].TopM - Beds[k].BottomM;
                shift[i] = hi > lo ? Beds[k].BottomM + (z - lo) * t / (hi - lo) - z : 0;
            }
            return shift;
        }

        public int[] Cycles(float stepM)
        {
            int count = Math.Max(1, (int)Math.Ceiling(SpanM / stepM));
            var r = new int[count];
            for (int i = 0, k = 0; i < count; i++)
            {
                float z = i * stepM;
                while (k < Beds.Count - 1 && z >= Beds[k].TopM) k++;
                r[i] = Beds[k].Cycle;
            }
            return r;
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
        public float Strength, Layering, Weathering, Permeability;
        public float BedBelowM, BedAboveM;
        public int WeathersTo;
    }

    public sealed class Geology
    {
        public const float BandStepM = 0.5f, BandBlendM = 4f, FaciesM = 1400f, FaciesLo = 0.3f, FaciesHi = 0.7f, RunM = 36f, RunLo = 0.35f, RunHi = 0.65f;
        public const uint FaciesKey = 0x632BE5ABu, RunKey = 0x9E3779B1u;

        readonly List<FormationDef> formations;
        readonly FormationDef[] body;
        readonly List<BedDef> beds;
        readonly int[] weathersTo;
        readonly int[] bed;
        readonly RockKind[] rock;
        readonly float[] band, shift;
        readonly int[] cycle;
        readonly uint facies;
        readonly int n;
        readonly float cm;
        public readonly float Norm, BaseM, SpanM;

        public Geology(WorldConfig c, MaterialLibrary lib)
        {
            var g = lib.Geology ?? throw new InvalidOperationException("material library has no geology");
            if (g.Beds.Count == 0) throw new InvalidOperationException("geology column has no beds");
            formations = g.Formations;
            body = Array.ConvertAll(g.Bodies, id => g.Find(id) ?? throw new InvalidOperationException($"geology body formation '{id}' missing"));
            beds = g.Beds;
            BaseM = g.BaseM;
            SpanM = g.SpanM;
            weathersTo = formations.ConvertAll(f => f.WeathersTo == null ? -1 : lib.Materials.FindIndex(m => m.Id == f.WeathersTo)).ToArray();
            bed = g.BedBands(BandStepM);
            shift = g.Shift(BandStepM);
            cycle = g.Cycles(BandStepM);
            facies = FaciesSeed(c.Seed);
            n = c.Size;
            cm = c.CellMeters;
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

        public FormationDef Formation(int index) => formations[index];

        public FormationDef Body(RockKind rock) => body[(int)rock];

        public static uint FaciesSeed(ulong worldSeed) => Rng.Stream(worldSeed, "facies").NextU32();

        public static float Facies(uint seed, int cycle, float x, float z) => Patch(seed + (uint)cycle * FaciesKey, FaciesM, FaciesLo, FaciesHi, x, z);

        public static float Run(uint seed, int bed, float x, float z) => Patch((seed ^ RunKey) + (uint)bed * FaciesKey, RunM, RunLo, RunHi, x, z);

        public static int Owner(float under, float over) => under <= over ? 0 : 1;

        static float Patch(uint key, float sizeM, float lo, float hi, float x, float z)
        {
            x = x / sizeM + Noise.Hash(key, 0, 1) * (1f / uint.MaxValue);
            z = z / sizeM + Noise.Hash(key, 1, 0) * (1f / uint.MaxValue);
            int x0 = (int)Math.Floor(x), z0 = (int)Math.Floor(z);
            float fx = x - x0, fz = z - z0;
            fx = fx * fx * (3 - 2 * fx);
            fz = fz * fz * (3 - 2 * fz);
            const float unit = 1f / uint.MaxValue;
            float a = Noise.Hash(key, x0, z0) * unit, b = Noise.Hash(key, x0 + 1, z0) * unit, c = Noise.Hash(key, x0, z0 + 1) * unit, d = Noise.Hash(key, x0 + 1, z0 + 1) * unit;
            float ab = a + (b - a) * fx, cd = c + (d - c) * fx, v = ab + (cd - ab) * fz;
            float t = Math.Min(1f, Math.Max(0f, (v - lo) / (hi - lo)));
            return t * t * (3 - 2 * t);
        }

        public float Shifted(int i, float z)
        {
            float u = z / BandStepM;
            if (!(u >= 0) || u >= cycle.Length) return z;
            int k = (int)u;
            float p = shift[k] + (shift[k + 1] - shift[k]) * (u - k);
            return p == 0 ? z : z + p * Facies(facies, cycle[k], i % n * cm, i / n * cm);
        }

        public void At(int i, float z, ref GeoSample s)
        {
            z = Shifted(i, z);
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
            s.Weathering = f.Weathering;
            s.Permeability = f.Permeability;
            s.WeathersTo = weathersTo[b.Formation];
        }
    }
}
