using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class HouseholdMember
    {
        public const int Adult = 0, Child = 1, Elder = 2;
        public int Age, Partner = -1, Given = -1, Family = -1, Job;
        public readonly List<int> Parents = new List<int>(), Children = new List<int>(), Siblings = new List<int>();
    }

    public sealed class Household
    {
        public int Town, People, Family = -1;
        public ulong Home;
        public readonly List<ulong> Owned = new List<ulong>();
        public readonly List<HouseholdMember> Members = new List<HouseholdMember>();
    }

    public static class HouseholdJob
    {
        public const int None = 0, Labourer = 1, Farmer = 2, Herder = 3, Fisher = 4, Miner = 5, Miller = 6, Innkeeper = 7, StallTrader = 8, Smith = 9, GranaryKeeper = 10, Priest = 11, Artisan = 12, Merchant = 13, Keeper = 14, Guard = 15, Count = 16;
        public static readonly string[] Names = { "none", "labourer", "farmer", "herder", "fisher", "miner", "miller", "innkeeper", "stall trader", "smith", "granary keeper", "priest", "artisan", "merchant", "lighthouse keeper", "guard" };
        static readonly int[] ByRole = { Smith, GranaryKeeper, Priest, Artisan, None, Merchant };
        static readonly int[] ByResource = { Farmer, Miner, Fisher, Farmer, Labourer, Guard, Guard };

        public static int OfShape(int shape, int variant)
        {
            switch (shape)
            {
                case ObjectPart.Inn: return Innkeeper;
                case ObjectPart.Stall: return StallTrader;
                case ObjectPart.WaterMill: case ObjectPart.Windmill: case ObjectPart.AnimalGin: return Miller;
                case ObjectPart.Quay: return Fisher;
                case ObjectPart.TownLandmark: return Keeper;
                case ObjectPart.TownBuilding: int role = variant / Structures.Styles; return role >= 0 && role < ByRole.Length ? ByRole[role] : None;
                default: return None;
            }
        }

        public static int OfResource(int resource) => resource >= 0 && resource < ByResource.Length ? ByResource[resource] : Labourer;
    }

    public sealed partial class ObjectField
    {
        public const float OwnMatchM = 1f;

        readonly object householdLock = new object();
        Household[] households;

        public Household[] Households()
        {
            var found = households;
            if (found != null) return found;
            lock (householdLock)
            {
                if (households != null) return households;
                var plans = TownPlans();
                var list = new List<Household>();
                ulong root = Rng.Stream(w.Config.Seed, "households").NextU64();
                ulong nameRoot = Rng.Stream(w.Config.Seed, "household-names").NextU64();
                var chunkDefs = new Dictionary<long, ObjectInstance[]>();
                for (int k = 0; k < plans.Length; k++)
                {
                    var p = plans[k];
                    var rng = new Rng(Rng.Mix(root ^ ((ulong)(k + 1) * 0x9E3779B97F4A7C15UL)));
                    var homes = new List<(ulong id, float x, float z)>();
                    var others = new List<(ulong id, float x, float z, int job)>();
                    for (int j = 0; j < p.Members.Count + p.Works.Count; j++)
                    {
                        bool work = j >= p.Members.Count;
                        var o = work ? p.Works[j - p.Members.Count] : p.Members[j];
                        if (!work && !IsHouse(o.Def) && !Ownable(p.Town, o.Def)) continue;
                        ulong id = EmittedId(o, chunkDefs);
                        if (id == 0) continue;
                        if (!work && IsHouse(o.Def)) homes.Add((id, o.X, o.Z));
                        else others.Add((id, o.X, o.Z, JobOf(o.Def, o.Variant)));
                    }
                    int first = list.Count;
                    var seats = new List<(float x, float z)>();
                    foreach (var h in homes)
                    {
                        int people = DrawPeople(p, ref rng);
                        if (people < 0) continue;
                        var hh = new Household { Town = k, People = people, Home = h.id };
                        hh.Owned.Add(h.id);
                        Family(hh, lib.Peoples[people], ref rng);
                        list.Add(hh);
                        seats.Add((h.x, h.z));
                    }
                    if (list.Count == first) continue;
                    int Nearest(float x, float z)
                    {
                        int best = -1;
                        float bestD = float.MaxValue;
                        for (int i = 0; i < seats.Count; i++)
                        {
                            float dx = seats[i].x - x, dz = seats[i].z - z, d = dx * dx + dz * dz;
                            if (d < bestD) { bestD = d; best = first + i; }
                        }
                        return best;
                    }
                    var jobs = new List<int>[list.Count - first];
                    foreach (var o in others)
                    {
                        int best = Nearest(o.x, o.z);
                        if (o.job != HouseholdJob.None && !Staffs(list[best], jobs[best - first], o.job))
                        {
                            best = -1;
                            float bestD = float.MaxValue;
                            for (int i = 0; i < seats.Count; i++)
                            {
                                float dx = seats[i].x - o.x, dz = seats[i].z - o.z, d = dx * dx + dz * dz;
                                if (d < bestD && Staffs(list[first + i], jobs[i], o.job)) { bestD = d; best = first + i; }
                            }
                        }
                        if (best < 0) continue;
                        list[best].Owned.Add(o.id);
                        if (o.job == HouseholdJob.None) continue;
                        var js = jobs[best - first] ?? (jobs[best - first] = new List<int>());
                        if (!js.Contains(o.job)) js.Add(o.job);
                    }
                    var herds = new bool[list.Count - first];
                    var districts = lib.Towns[p.Town].Districts;
                    for (int j = 0; j < p.Members.Count && j < p.MemberDistricts.Length; j++)
                        if (p.MemberDistricts[j] >= 0 && districts[p.MemberDistricts[j]].Role == TownDistrict.Farm) herds[Nearest(p.Members[j].X, p.Members[j].Z) - first] = true;
                    var nrng = new Rng(Rng.Mix(nameRoot ^ ((ulong)(k + 1) * 0x9E3779B97F4A7C15UL)));
                    for (int i = first; i < list.Count; i++)
                    {
                        Name(list[i], lib.Peoples[list[i].People], ref nrng);
                        Work(list[i], jobs[i - first], herds[i - first], p.Resource);
                    }
                }
                return households = list.ToArray();
            }
        }

        bool Ownable(int town, int def)
        {
            foreach (var s in lib.Towns[town].Sites)
                if (s.Place != TownSite.Centre && s.Place != TownSite.Landmark && lib.Objects[def].Id == s.ObjectId) return true;
            return false;
        }

        ulong EmittedId(ObjectInstance o, Dictionary<long, ObjectInstance[]> cache)
        {
            float span = ChunkMeters;
            int cx = Math.Min(across - 1, (int)(o.X / span)), cz = Math.Min(across - 1, (int)(o.Z / span));
            long key = ((long)(cz * across + cx) << 16) | (uint)o.Def;
            if (!cache.TryGetValue(key, out var got)) cache[key] = got = ChunkOf(cx, cz, o.Def);
            ulong id = 0;
            float best = OwnMatchM * OwnMatchM;
            foreach (var g in got)
            {
                float dx = g.X - o.X, dz = g.Z - o.Z, d = dx * dx + dz * dz;
                if (d <= best) { best = d; id = g.Id; }
            }
            return id;
        }

        static int DrawPeople(TownPlan p, ref Rng rng)
        {
            float total = 0;
            foreach (var m in p.Mix) total += m;
            if (!(total > 0)) return p.People;
            float r = rng.NextFloat() * total;
            for (int i = 0; i < p.Mix.Length; i++)
            {
                r -= p.Mix[i];
                if (r < 0 && p.Mix[i] > 0) return i;
            }
            for (int i = p.Mix.Length - 1; i >= 0; i--) if (p.Mix[i] > 0) return i;
            return p.People;
        }

        static void Family(Household h, PeopleDef d, ref Rng rng)
        {
            int size = rng.Range(d.HouseholdMin, d.HouseholdMax + 1);
            var m = h.Members;
            m.Add(new HouseholdMember { Age = HouseholdMember.Adult });
            if (m.Count < size && rng.NextFloat() < d.Partnered)
            {
                m.Add(new HouseholdMember { Age = HouseholdMember.Adult, Partner = 0 });
                m[0].Partner = 1;
            }
            if (m.Count < size && rng.NextFloat() < d.Elders)
            {
                int e = m.Count;
                m.Add(new HouseholdMember { Age = HouseholdMember.Elder });
                m[e].Children.Add(0);
                m[0].Parents.Add(e);
            }
            int firstChild = m.Count;
            while (m.Count < size)
            {
                int c = m.Count;
                var kid = new HouseholdMember { Age = HouseholdMember.Child };
                m.Add(kid);
                for (int a = 0; a < 2; a++)
                {
                    if (a == 1 && m[0].Partner < 0) break;
                    int parent = a == 0 ? 0 : m[0].Partner;
                    kid.Parents.Add(parent);
                    m[parent].Children.Add(c);
                }
                for (int s = firstChild; s < c; s++) { kid.Siblings.Add(s); m[s].Siblings.Add(c); }
            }
        }

        public int JobOf(int def, int variant) => lib.Objects[def].Parts.Count > 0 ? HouseholdJob.OfShape(lib.Objects[def].Parts[0].Shape, variant) : HouseholdJob.None;

        static bool Staffs(Household h, List<int> jobs, int job)
        {
            if (jobs == null || jobs.Contains(job)) return true;
            int workers = 0;
            foreach (var a in h.Members) if (a.Age != HouseholdMember.Child) workers++;
            return jobs.Count < workers;
        }

                static void Name(Household h, PeopleDef d, ref Rng rng)
        {
            var m = h.Members;
            int families = d.FamilyNames.Count, given = d.GivenNames.Count;
            h.Family = rng.Range(0, families);
            ulong used = 0;
            for (int i = 0; i < m.Count; i++)
            {
                int g = rng.Range(0, given);
                for (int t = 0; t < given && (used >> g & 1) != 0; t++) g = (g + 1) % given;
                used |= 1UL << g;
                m[i].Given = g;
                m[i].Family = h.Family;
            }
            int partner = m[0].Partner;
            if (partner >= 0 && families > 1 && rng.NextFloat() < d.KeepOwnName) m[partner].Family = (h.Family + 1 + rng.Range(0, families - 1)) % families;
        }

        static void Work(Household h, List<int> jobs, bool herds, int resource)
        {
            int next = 0;
            for (int pass = 0; pass < 2; pass++)
                foreach (var a in h.Members)
                {
                    if (a.Age != (pass == 0 ? HouseholdMember.Adult : HouseholdMember.Elder)) continue;
                    if (jobs != null && next < jobs.Count) a.Job = jobs[next++];
                    else if (a.Age == HouseholdMember.Adult) { a.Job = herds ? HouseholdJob.Herder : HouseholdJob.OfResource(resource); herds = false; }
                }
        }

        public static string NameJobFault(IReadOnlyList<Household> hs, IReadOnlyList<PeopleDef> peoples, IReadOnlyDictionary<ulong, int> jobOf)
        {
            for (int i = 0; i < hs.Count; i++)
            {
                var h = hs[i];
                var d = peoples[h.People];
                string at = "household " + i;
                if (h.Family < 0 || h.Family >= d.FamilyNames.Count) return at + " has family name " + h.Family;
                var names = new HashSet<int>();
                int partner = h.Members[0].Partner;
                for (int j = 0; j < h.Members.Count; j++)
                {
                    var a = h.Members[j];
                    string who = at + " member " + j;
                    if (a.Given < 0 || a.Given >= d.GivenNames.Count) return who + " has no given name";
                    if (!names.Add(a.Given)) return who + " repeats given name " + d.GivenNames[a.Given];
                    if (a.Family < 0 || a.Family >= d.FamilyNames.Count) return who + " has no family name";
                    if (a.Family != h.Family && !(j == partner && d.KeepOwnName > 0)) return who + " does not carry the family name";
                    if (a.Job < 0 || a.Job >= HouseholdJob.Count) return who + " has job " + a.Job;
                    if (a.Age == HouseholdMember.Child && a.Job != HouseholdJob.None) return who + " is a child with a job";
                    if (a.Age == HouseholdMember.Adult && a.Job == HouseholdJob.None) return who + " is an adult without a job";
                }
                foreach (var id in h.Owned)
                {
                    if (!jobOf.TryGetValue(id, out int job) || job == HouseholdJob.None) continue;
                    bool held = false;
                    foreach (var a in h.Members) if (a.Job == job) held = true;
                    if (!held) return at + " owns a " + HouseholdJob.Names[job] + "'s building " + id.ToString("x", System.Globalization.CultureInfo.InvariantCulture) + " nobody works";
                }
            }
            return null;
        }

        public static string HouseholdFault(IReadOnlyList<Household> hs, int towns, int peoples, IReadOnlyDictionary<ulong, (float X, float Z)> placed, ICollection<ulong> homes, IReadOnlyDictionary<ulong, int> jobOf)
        {
            var owner = new Dictionary<ulong, int>();
            var homed = new HashSet<ulong>();
            for (int i = 0; i < hs.Count; i++)
            {
                var h = hs[i];
                string at = "household " + i;
                if (h.Town < 0 || h.Town >= towns) return at + " has town " + h.Town;
                if (h.People < 0 || h.People >= peoples) return at + " has people " + h.People;
                if (!homes.Contains(h.Home)) return at + " home " + h.Home.ToString("x", System.Globalization.CultureInfo.InvariantCulture) + " is not a home building";
                if (!homed.Add(h.Home)) return at + " shares home " + h.Home.ToString("x", System.Globalization.CultureInfo.InvariantCulture);
                if (!h.Owned.Contains(h.Home)) return at + " does not own its home";
                foreach (var id in h.Owned)
                {
                    if (!placed.ContainsKey(id)) return at + " owns missing object " + id.ToString("x", System.Globalization.CultureInfo.InvariantCulture);
                    if (owner.TryGetValue(id, out int other)) return at + " and household " + other + " both own " + id.ToString("x", System.Globalization.CultureInfo.InvariantCulture);
                    owner[id] = i;
                }
                if (h.Members.Count == 0) return at + " has no members";
                string ties = TieFault(h.Members);
                if (ties != null) return at + ": " + ties;
            }
            foreach (var home in homes) if (!homed.Contains(home)) return "home " + home.ToString("x", System.Globalization.CultureInfo.InvariantCulture) + " has no household";
            return OwnerFault(hs, placed, jobOf);
        }

        static string OwnerFault(IReadOnlyList<Household> hs, IReadOnlyDictionary<ulong, (float X, float Z)> placed, IReadOnlyDictionary<ulong, int> jobOf)
        {
            var idle = new bool[hs.Count];
            for (int i = 0; i < hs.Count; i++)
            {
                idle[i] = true;
                foreach (var id in hs[i].Owned) if (jobOf.ContainsKey(id)) idle[i] = false;
            }
            for (int i = 0; i < hs.Count; i++)
            {
                var h = hs[i];
                var home = placed[h.Home];
                foreach (var id in h.Owned)
                {
                    if (id == h.Home) continue;
                    bool job = jobOf.ContainsKey(id);
                    var o = placed[id];
                    float own = Dist(o, home);
                    for (int j = 0; j < hs.Count; j++)
                        if (j != i && hs[j].Town == h.Town && (!job || idle[j]) && Dist(o, placed[hs[j].Home]) < own - 2 * OwnMatchM)
                            return "household " + i + " owns " + id.ToString("x", System.Globalization.CultureInfo.InvariantCulture) + " nearer household " + j + "'s home";
                }
            }
            return null;
        }

        static float Dist((float X, float Z) a, (float X, float Z) b)
        {
            float dx = a.X - b.X, dz = a.Z - b.Z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        static string TieFault(List<HouseholdMember> m)
        {
            bool In(int k) => k >= 0 && k < m.Count;
            for (int i = 0; i < m.Count; i++)
            {
                var a = m[i];
                if (a.Partner >= 0 && (!In(a.Partner) || a.Partner == i || m[a.Partner].Partner != i)) return "member " + i + " partner tie is not mutual";
                if (a.Parents.Count > 2) return "member " + i + " has " + a.Parents.Count + " parents";
                foreach (var p in a.Parents)
                    if (!In(p) || p == i || !m[p].Children.Contains(i)) return "member " + i + " parent " + p + " does not list the child";
                foreach (var c in a.Children)
                    if (!In(c) || c == i || !m[c].Parents.Contains(i)) return "member " + i + " child " + c + " does not list the parent";
                foreach (var s in a.Siblings)
                {
                    if (!In(s) || s == i || !m[s].Siblings.Contains(i)) return "member " + i + " sibling " + s + " is not mutual";
                    bool shared = false;
                    foreach (var p in a.Parents) if (m[s].Parents.Contains(p)) shared = true;
                    if (!shared) return "members " + i + " and " + s + " are siblings without a shared parent";
                }
                if (a.Partner >= 0 && (a.Parents.Contains(a.Partner) || a.Children.Contains(a.Partner) || a.Siblings.Contains(a.Partner))) return "member " + i + " partner is also a blood relative";
            }
            return null;
        }
    }
}
