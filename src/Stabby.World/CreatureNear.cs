using System;
using System.Collections.Generic;
using System.Diagnostics;

namespace Stabby.World
{
    public interface IHeldSites
    {
        int Count { get; }
        int Site(int slot);
        ulong WetWord(int word);
    }

    public static class HeldSites
    {
        public const byte Ring = 0, Planned = 1, Waits = 2;

        public static int Words(int span) => (span * span + 63) >> 6;

        public static int Slot<T>(ref T held, int site, int hint) where T : struct, IHeldSites
        {
            int n = held.Count;
            if ((uint)hint < (uint)n && held.Site(hint) == site) return hint;
            int lo = 0, hi = n - 1;
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1, at = held.Site(mid);
                if (at == site) return mid;
                if (at < site) lo = mid + 1;
                else hi = mid - 1;
            }
            return -1;
        }

        public static bool Wet<T>(ref T held, int size, int span, int across, int cell, ref int hint) where T : struct, IHeldSites
        {
            int x = cell % size, z = cell / size, slot = Slot(ref held, z / span * across + x / span, hint);
            if (slot < 0) return true;
            hint = slot;
            int bit = z % span * span + x % span;
            return (held.WetWord(slot * Words(span) + (bit >> 6)) >> (bit & 63) & 1UL) != 0;
        }
    }

    public struct CreatureHeld : IHeldSites, IWetCells, IHerdGround, IDrinkSpots
    {
        public int Size, Span, Across;
        public float CellMeters;
        public int[] Sites, RowStart, DrinkStart;
        public byte[] State;
        public CreatureSpawn[] Rows;
        public DrinkSpot[] Drinks;
        public ulong[] Wet;
        int last;

        public int Count => Sites.Length;
        public int Site(int slot) => Sites[slot];
        public ulong WetWord(int word) => Wet[word];

        public int Slot(int site)
        {
            int slot = HeldSites.Slot(ref this, site, last);
            if (slot >= 0) last = slot;
            return slot;
        }

        public bool WetCell(int cell)
        {
            int hint = last;
            bool wet = HeldSites.Wet(ref this, Size, Span, Across, cell, ref hint);
            last = hint;
            return wet;
        }

        public bool Blocked(float x, float z) => HerdMind.OffMap(Size, CellMeters, x, z, out int c) || WetCell(c);

        public bool Crosses(float x0, float z0, float x1, float z1) => HerdMind.CrossesWet(ref this, Size, CellMeters, x0, z0, x1, z1);

        public int Held(int site)
        {
            int slot = Slot(site);
            return slot < 0 ? 0 : DrinkStart[slot + 1] - DrinkStart[slot];
        }

        public DrinkSpot Spot(int site, int k) => Drinks[DrinkStart[Slot(site)] + k];
    }

    public sealed class CreatureSites
    {
        public const float HoldPadM = 1f;
        public readonly int Across, Ring;
        public readonly float SiteMeters;
        readonly GeneratedWorld w;
        readonly CreatureLibrary lib;
        readonly ulong root, key;
        readonly float limit;
        readonly object gate = new object();
        readonly Dictionary<int, DrinkSpot[]> banks = new Dictionary<int, DrinkSpot[]>();
        Dictionary<int, DrinkSpot[]> pooled;
        HashSet<int> marked;
        int strays;

        public CreatureSites(GeneratedWorld w, CreatureLibrary lib)
        {
            this.w = w;
            this.lib = lib;
            float cm = w.Config.CellMeters;
            Across = CreaturePlan.SitesAcross(w.Config.Size, cm);
            SiteMeters = CreaturePlan.SiteCells(cm) * cm;
            Ring = (int)Math.Ceiling(CreaturePlan.DrinkReach(cm) / SiteMeters);
            root = CreaturePlan.Root(w);
            key = CreaturePlan.DrinkKey(w);
            limit = CreaturePlan.DrinkLimit(lib);
        }

        public bool Pooled { get { lock (gate) return pooled != null; } }

        public int Strays { get { lock (gate) return strays; } }

        public void Hold(float[] discs)
        {
            var set = new HashSet<int>();
            for (int k = 0; k + 2 < discs.Length; k += 3)
            {
                float r = discs[k + 2] + HoldPadM;
                CreaturePlan.SiteRange(discs[k], r, SiteMeters, Across, out int x0, out int x1);
                CreaturePlan.SiteRange(discs[k + 1], r, SiteMeters, Across, out int z0, out int z1);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++) set.Add(z * Across + x);
            }
            lock (gate) marked = set;
        }

        public void Pools<T>(T cells, float[] pools) where T : struct, INearCells
        {
            var filed = new Dictionary<int, List<DrinkSpot>>();
            foreach (var s in CreaturePlan.PoolSpots(w, cells, pools ?? Array.Empty<float>(), limit, key))
            {
                int site = CreaturePlan.SiteAt(w, s.X, s.Z);
                if (!filed.TryGetValue(site, out var at)) filed[site] = at = new List<DrinkSpot>();
                at.Add(s);
            }
            var done = new Dictionary<int, DrinkSpot[]>();
            foreach (var kv in filed) done[kv.Key] = kv.Value.ToArray();
            lock (gate)
            {
                pooled = done;
                strays = 0;
                if (marked != null)
                    foreach (var kv in done)
                        if (!marked.Contains(kv.Key)) strays += kv.Value.Length;
            }
        }

        sealed class PoolWork : INearWork<bool>
        {
            public CreatureSites Sites;
            public float[] Pools;

            public bool Run<T>(T cells) where T : struct, INearCells
            {
                Sites.Pools(cells, Pools);
                return true;
            }
        }

        public void Pools(TerrainDetail detail, float[] pools) => detail.View.Run(new PoolWork { Sites = this, Pools = pools });

        public bool Waits(int site)
        {
            lock (gate)
            {
                if (pooled != null) return false;
                if (marked == null) return true;
                int sx = site % Across, sz = site / Across;
                for (int z = Math.Max(0, sz - Ring); z <= Math.Min(Across - 1, sz + Ring); z++)
                    for (int x = Math.Max(0, sx - Ring); x <= Math.Min(Across - 1, sx + Ring); x++)
                        if (marked.Contains(z * Across + x)) return true;
                return false;
            }
        }

        public void Plan<T>(T cells, int site, List<CreatureSpawn> rows) where T : struct, INearCells
        {
            if (Waits(site)) throw new InvalidOperationException("creature site " + site + " waits for the pool list");
            var source = new Source<T> { Owner = this, Cells = cells, At = -1 };
            CreaturePlan.Site(w, cells, lib, root, site, ref source, rows);
        }

        public void Spots<T>(T cells, int site, List<DrinkSpot> into) where T : struct, INearCells
        {
            Read(cells, site, out var pool, out var bank);
            into.AddRange(pool);
            into.AddRange(bank);
        }

        public bool Touch<T>(T cells, int site) where T : struct, INearCells => !Read(cells, site, out _, out _);

        public void Trim(ICollection<int> keep)
        {
            lock (gate)
            {
                List<int> drop = null;
                foreach (var kv in banks)
                    if (!keep.Contains(kv.Key)) (drop ??= new List<int>()).Add(kv.Key);
                if (drop != null)
                    foreach (int site in drop) banks.Remove(site);
            }
        }

        public void Footprint(out int sites, out int spots)
        {
            lock (gate)
            {
                sites = banks.Count;
                spots = 0;
                foreach (var kv in banks) spots += kv.Value.Length;
                if (pooled != null)
                    foreach (var kv in pooled) spots += kv.Value.Length;
            }
        }

        bool Read<T>(T cells, int site, out DrinkSpot[] pool, out DrinkSpot[] bank) where T : struct, INearCells
        {
            lock (gate)
            {
                if (pooled == null || !pooled.TryGetValue(site, out pool)) pool = Array.Empty<DrinkSpot>();
                if (banks.TryGetValue(site, out bank)) return true;
            }
            var found = CreaturePlan.SiteDrinks(w, cells, key, site, limit);
            var made = found.Count == 0 ? Array.Empty<DrinkSpot>() : found.ToArray();
            lock (gate)
            {
                if (!banks.TryGetValue(site, out bank)) banks[site] = bank = made;
            }
            return false;
        }

        struct Source<T> : IDrinkSpots where T : struct, INearCells
        {
            public CreatureSites Owner;
            public T Cells;
            public int At;
            DrinkSpot[] pool, bank;

            void Seek(int site)
            {
                if (site == At) return;
                Owner.Read(Cells, site, out pool, out bank);
                At = site;
            }

            public int Held(int site)
            {
                Seek(site);
                return pool.Length + bank.Length;
            }

            public DrinkSpot Spot(int site, int k)
            {
                Seek(site);
                return k < pool.Length ? pool[k] : bank[k - pool.Length];
            }
        }
    }

    public sealed class CreatureNear
    {
        readonly GeneratedWorld w;
        readonly CreatureSites sites;
        readonly Dictionary<int, CreatureSpawn[]> rows = new Dictionary<int, CreatureSpawn[]>();
        readonly Dictionary<int, ulong[]> tiles = new Dictionary<int, ulong[]>();
        readonly List<CreatureSpawn> scratch = new List<CreatureSpawn>();
        HashSet<int> inner = new HashSet<int>();
        int[] outer = Array.Empty<int>(), queue = Array.Empty<int>(), boxes = Array.Empty<int>();
        int next, read;
        bool pooled;

        public CreatureNear(GeneratedWorld w, CreatureSites sites)
        {
            this.w = w;
            this.sites = sites;
        }

        public const double PieceMs = 20;

        public int Left => queue.Length - next + outer.Length - read;

        public bool Piece<T>(T cells, float[] players, float pad, out CreatureHeld held) where T : struct, INearCells
        {
            long until = Stopwatch.GetTimestamp() + (long)(PieceMs * Stopwatch.Frequency / 1000);
            Want(players, pad);
            while (Left > 0 && Stopwatch.GetTimestamp() < until) Next(cells);
            held = default;
            if (Left > 0) return false;
            held = Take(cells);
            return true;
        }

        sealed class PieceWork : INearWork<bool>
        {
            public CreatureNear Near;
            public float[] Players;
            public float Pad;
            public CreatureHeld Held;

            public bool Run<T>(T cells) where T : struct, INearCells => Near.Piece(cells, Players, Pad, out Held);
        }

        public bool Piece(TerrainDetail detail, float[] players, float pad, out CreatureHeld held)
        {
            var work = new PieceWork { Near = this, Players = players, Pad = pad };
            bool done = detail.View.Run(work);
            held = work.Held;
            return done;
        }

        public void Want(float[] players, float pad)
        {
            int across = sites.Across, ring = sites.Ring, count = players.Length / 2;
            float siteM = sites.SiteMeters;
            var now = new int[count * 4];
            for (int p = 0; p < count; p++)
            {
                CreaturePlan.SiteRange(players[p * 2], pad, siteM, across, out now[p * 4], out now[p * 4 + 1]);
                CreaturePlan.SiteRange(players[p * 2 + 1], pad, siteM, across, out now[p * 4 + 2], out now[p * 4 + 3]);
            }
            bool has = sites.Pooled;
            if (has == pooled && Same(now, boxes)) return;
            boxes = now;
            pooled = has;
            var want = new HashSet<int>();
            var all = new HashSet<int>();
            for (int b = 0; b < now.Length; b += 4)
            {
                for (int z = now[b + 2]; z <= now[b + 3]; z++)
                    for (int x = now[b]; x <= now[b + 1]; x++) want.Add(z * across + x);
                for (int z = Math.Max(0, now[b + 2] - ring); z <= Math.Min(across - 1, now[b + 3] + ring); z++)
                    for (int x = Math.Max(0, now[b] - ring); x <= Math.Min(across - 1, now[b + 1] + ring); x++) all.Add(z * across + x);
            }
            Drop(rows, want);
            Drop(tiles, all);
            sites.Trim(all);
            var keys = new List<ulong>();
            foreach (int site in want)
            {
                if (rows.ContainsKey(site)) continue;
                float cx = (site % across + 0.5f) * siteM, cz = (site / across + 0.5f) * siteM, best = float.MaxValue;
                for (int p = 0; p < count; p++)
                {
                    float dx = players[p * 2] - cx, dz = players[p * 2 + 1] - cz;
                    best = Math.Min(best, dx * dx + dz * dz);
                }
                keys.Add((ulong)(uint)BitConverter.SingleToInt32Bits(best) << 32 | (uint)site);
            }
            keys.Sort();
            inner = want;
            outer = new int[all.Count];
            all.CopyTo(outer);
            Array.Sort(outer);
            queue = new int[keys.Count];
            for (int k = 0; k < queue.Length; k++) queue[k] = (int)(uint)keys[k];
            next = 0;
            read = 0;
        }

        public bool Next<T>(T cells) where T : struct, INearCells
        {
            while (read < outer.Length)
            {
                int site = outer[read++];
                bool work = sites.Touch(cells, site);
                if (!tiles.ContainsKey(site))
                {
                    tiles[site] = Tile(site);
                    work = true;
                }
                if (work) return true;
            }
            while (next < queue.Length)
            {
                int site = queue[next++];
                if (sites.Waits(site)) continue;
                scratch.Clear();
                sites.Plan(cells, site, scratch);
                rows[site] = scratch.ToArray();
                return true;
            }
            return false;
        }

        public CreatureHeld Take<T>(T cells) where T : struct, INearCells
        {
            float cm = w.Config.CellMeters;
            int span = CreaturePlan.SiteCells(cm), words = HeldSites.Words(span), count = outer.Length;
            var held = new CreatureHeld
            {
                Size = w.Config.Size, CellMeters = cm, Span = span, Across = sites.Across, Sites = outer,
                State = new byte[count], RowStart = new int[count + 1], DrinkStart = new int[count + 1], Wet = new ulong[count * words],
            };
            var all = new List<CreatureSpawn>();
            var spots = new List<DrinkSpot>();
            for (int s = 0; s < count; s++)
            {
                int site = outer[s];
                if (rows.TryGetValue(site, out var planned))
                {
                    held.State[s] = HeldSites.Planned;
                    all.AddRange(planned);
                }
                else if (inner.Contains(site) && sites.Waits(site)) held.State[s] = HeldSites.Waits;
                sites.Spots(cells, site, spots);
                if (!tiles.TryGetValue(site, out var tile)) tiles[site] = tile = Tile(site);
                Array.Copy(tile, 0, held.Wet, s * words, words);
                held.RowStart[s + 1] = all.Count;
                held.DrinkStart[s + 1] = spots.Count;
            }
            held.Rows = all.ToArray();
            held.Drinks = spots.ToArray();
            return held;
        }

        ulong[] Tile(int site)
        {
            int n = w.Config.Size, span = CreaturePlan.SiteCells(w.Config.CellMeters), sx = site % sites.Across * span, sz = site / sites.Across * span;
            var tile = new ulong[HeldSites.Words(span)];
            for (int bit = 0; bit < span * span; bit++)
            {
                int x = sx + bit % span, z = sz + bit / span;
                if (x >= n || z >= n || CreaturePlan.Wet(w, z * n + x)) tile[bit >> 6] |= 1UL << (bit & 63);
            }
            return tile;
        }

        static void Drop<TV>(Dictionary<int, TV> held, HashSet<int> keep)
        {
            List<int> gone = null;
            foreach (var kv in held)
                if (!keep.Contains(kv.Key)) (gone ??= new List<int>()).Add(kv.Key);
            if (gone != null)
                foreach (int site in gone) held.Remove(site);
        }

        static bool Same(int[] a, int[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }
    }
}
