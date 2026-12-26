using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class PeopleDef
    {
        public const string Surface = "surface", Cave = "cave", Underwater = "underwater";
        public static readonly string[] Habitats = { Surface, Cave, Underwater };
        public string Id, Name, About = "", Habitat = Surface, Family;
        public Dictionary<string, float> Biomes = new Dictionary<string, float>();
        public List<string> Families = new List<string>();
        public const int HouseholdCap = 12;
        public int HouseholdMin = 2, HouseholdMax = 5;
        public float Partnered = 0.8f, Elders = 0.2f;
        public List<string> GivenNames = new List<string>(), FamilyNames = new List<string>();
        public float KeepOwnName;

        public float Affinity(string biome) => biome != null && Biomes.TryGetValue(biome, out var a) ? a : 0f;

        public bool Allows(string family) => family == Family || Families.Contains(family);

        public static List<string> Validate(IReadOnlyList<PeopleDef> defs, IReadOnlyList<string> biomeIds, IReadOnlyList<ArchStyle> styles)
        {
            var errors = new List<string>();
            var ids = new HashSet<string>();
            var families = new HashSet<string>();
            var kit = new HashSet<string>();
            foreach (var s in styles)
            {
                if (s.Family == null) continue;
                families.Add(s.Family);
                if (Array.IndexOf(Structures.StyleIds, s.Id) >= 0) kit.Add(s.Family);
            }
            int surface = 0;
            foreach (var d in defs)
            {
                if (string.IsNullOrEmpty(d.Id)) { errors.Add("people without id"); continue; }
                if (!ids.Add(d.Id)) errors.Add("duplicate people id " + d.Id);
                if (Array.IndexOf(Habitats, d.Habitat) < 0) errors.Add(d.Id + ": habitat '" + d.Habitat + "' is not surface, cave or underwater");
                if (d.Habitat == Surface) surface++;
                float sum = 0;
                foreach (var kv in d.Biomes)
                {
                    if (biomeIds != null && !Contains(biomeIds, kv.Key)) errors.Add(d.Id + ": unknown biome " + kv.Key);
                    if (!(kv.Value >= 0)) errors.Add(d.Id + ": biome weight for " + kv.Key + " below 0");
                    sum += kv.Value;
                }
                if (!(sum > 0)) errors.Add(d.Id + ": no biome weight above 0");
                if (!families.Contains(d.Family ?? "")) errors.Add(d.Id + ": family '" + d.Family + "' has no style");
                else if (d.Habitat == Surface && !kit.Contains(d.Family)) errors.Add(d.Id + ": surface family '" + d.Family + "' has no town kit style");
                foreach (var f in d.Families) if (!families.Contains(f)) errors.Add(d.Id + ": allowed family '" + f + "' has no style");
                if (d.HouseholdMin < 1 || d.HouseholdMax < d.HouseholdMin || d.HouseholdMax > HouseholdCap) errors.Add(d.Id + ": household size " + d.HouseholdMin + ".." + d.HouseholdMax + " is not within 1.." + HouseholdCap);
                if (!(d.Partnered >= 0 && d.Partnered <= 1) || !(d.Elders >= 0 && d.Elders <= 1)) errors.Add(d.Id + ": household chances must be within 0..1");
                if (d.GivenNames.Count == 0 || d.FamilyNames.Count == 0) errors.Add(d.Id + ": needs given and family names");
                else if (d.GivenNames.Count < d.HouseholdMax || d.GivenNames.Count > 64) errors.Add(d.Id + ": given names must number from the largest household to 64");
                if (!(d.KeepOwnName >= 0 && d.KeepOwnName <= 1)) errors.Add(d.Id + ": keepOwn must be within 0..1");
                if (new HashSet<string>(d.GivenNames).Count != d.GivenNames.Count || new HashSet<string>(d.FamilyNames).Count != d.FamilyNames.Count) errors.Add(d.Id + ": duplicate name");
            }
            if (defs.Count > 0 && surface == 0) errors.Add("no surface people");
            return errors;
        }

        static bool Contains(IReadOnlyList<string> list, string id)
        {
            foreach (var s in list) if (s == id) return true;
            return false;
        }
    }

    public sealed partial class ObjectField
    {
        public const float MixFloor = 0.25f, MixLead = 1f, MixPrimaryLead = 2f;

        int TownPeople(int landmark, float x, float z)
        {
            var peoples = lib.Peoples;
            if (peoples.Count == 0) return -1;
            string biome = BiomeAt(x, z);
            float total = 0;
            int fallback = -1;
            for (int k = 0; k < peoples.Count; k++)
            {
                if (peoples[k].Habitat != PeopleDef.Surface) continue;
                if (fallback < 0) fallback = k;
                total += peoples[k].Affinity(biome);
            }
            if (!(total > 0)) return fallback;
            var rng = new Rng(Rng.Mix(Rng.Stream(w.Config.Seed, "peoples").NextU64() ^ ((ulong)(landmark + 1) * 0x9E3779B97F4A7C15UL)));
            float pick = rng.Range(0f, total);
            int last = fallback;
            for (int k = 0; k < peoples.Count; k++)
            {
                if (peoples[k].Habitat != PeopleDef.Surface) continue;
                float a = peoples[k].Affinity(biome);
                if (a <= 0) continue;
                last = k;
                if (pick < a) return k;
                pick -= a;
            }
            return last;
        }

        public void RankPeoples(List<TownPlan> plans)
        {
            var peoples = lib.Peoples;
            if (peoples.Count == 0 || plans.Count == 0) return;
            int capital = 0;
            for (int i = 1; i < plans.Count; i++) if (plans[i].Tier > plans[capital].Tier) capital = i;
            plans[capital].Rank = TownPlan.Capital;
            var primary = new int[peoples.Count];
            for (int k = 0; k < primary.Length; k++) primary[k] = -1;
            for (int i = 0; i < plans.Count; i++)
            {
                int pp = plans[i].People;
                if (i == capital || pp < 0) continue;
                if (primary[pp] < 0 || plans[i].Tier > plans[primary[pp]].Tier) primary[pp] = i;
            }
            foreach (int i in primary) if (i >= 0) plans[i].Rank = TownPlan.Primary;
            foreach (var p in plans) p.Mix = TownMix(p);
        }

        float[] TownMix(TownPlan p)
        {
            var peoples = lib.Peoples;
            var mix = new float[peoples.Count];
            if (p.People < 0) return mix;
            if (p.Rank == TownPlan.Ordinary) { mix[p.People] = 1; return mix; }
            string biome = BiomeAt(p.X, p.Z);
            float sum = 0;
            for (int k = 0; k < peoples.Count; k++)
            {
                if (peoples[k].Habitat != PeopleDef.Surface) continue;
                mix[k] = MixFloor + peoples[k].Affinity(biome) + (k == p.People ? (p.Rank == TownPlan.Primary ? MixPrimaryLead : MixLead) : 0);
                sum += mix[k];
            }
            for (int k = 0; k < mix.Length; k++) mix[k] /= sum;
            return mix;
        }

        string BiomeAt(float x, float z)
        {
            if (w.Biome == null || w.BiomeIds == null) return "";
            int b = w.Biome[Cell(z) * n + Cell(x)];
            return b >= 0 && b < w.BiomeIds.Length ? w.BiomeIds[b] : "";
        }

        public static string PeopleRankFault(IReadOnlyList<TownPlan> plans, int peoples)
        {
            int capitals = 0;
            var primary = new int[Math.Max(0, peoples)];
            foreach (var p in plans)
            {
                if (p.Rank == TownPlan.Capital) capitals++;
                if (p.Rank != TownPlan.Primary) continue;
                if (p.People < 0 || p.People >= primary.Length) return $"primary town at {p.X:F0},{p.Z:F0} has no people";
                if (++primary[p.People] > 1) return $"people {p.People} has {primary[p.People]} primary towns";
            }
            return capitals > 1 ? $"{capitals} capitals" : null;
        }
    }
}
