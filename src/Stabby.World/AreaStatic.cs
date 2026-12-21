using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class AreaStatic
    {
        public ushort[] Keys;
        public int[] Start;
        public ulong[] Ids;

        public int Cells => Keys.Length;
        public int Entries => Ids.Length;
        public long Bytes => Keys.Length * 2L + Start.Length * 4L + Ids.Length * 8L;

        public static AreaStatic Build(TownPlan[] plans)
        {
            var all = new List<(ushort key, ulong id)>();
            foreach (var p in plans)
            {
                foreach (var o in p.Members) if (ObjectIds.IsAnchor(o.Id)) all.Add((AreaGrid.KeyOf(o.X, o.Z).Value, o.Id));
                foreach (var o in p.Works) if (ObjectIds.IsAnchor(o.Id)) all.Add((AreaGrid.KeyOf(o.X, o.Z).Value, o.Id));
            }
            all.Sort((a, b) => a.key != b.key ? a.key.CompareTo(b.key) : a.id.CompareTo(b.id));
            var keys = new List<ushort>();
            var start = new List<int>();
            var ids = new ulong[all.Count];
            for (int i = 0; i < all.Count; i++)
            {
                if (i == 0 || all[i].key != all[i - 1].key) { keys.Add(all[i].key); start.Add(i); }
                ids[i] = all[i].id;
            }
            start.Add(all.Count);
            return new AreaStatic { Keys = keys.ToArray(), Start = start.ToArray(), Ids = ids };
        }

        public int Find(AreaKey k)
        {
            int i = Array.BinarySearch(Keys, k.Value);
            return i >= 0 ? i : -1;
        }

        public bool Range(AreaKey k, out int from, out int to)
        {
            int i = Find(k);
            from = i >= 0 ? Start[i] : 0;
            to = i >= 0 ? Start[i + 1] : 0;
            return i >= 0;
        }

        public static string Fault(AreaStatic a, TownPlan[] plans)
        {
            if (a.Start.Length != a.Keys.Length + 1 || a.Start[0] != 0 || a.Start[a.Keys.Length] != a.Ids.Length) return "offsets do not fit the keys and entries";
            for (int i = 0; i < a.Keys.Length; i++)
            {
                if (i > 0 && a.Keys[i] <= a.Keys[i - 1]) return $"key {a.Keys[i]} is not after {a.Keys[i - 1]}";
                if (a.Start[i + 1] <= a.Start[i]) return $"key {a.Keys[i]} holds no entries";
            }
            var at = new Dictionary<ulong, ushort>();
            foreach (var p in plans)
            {
                foreach (var o in p.Members) if (ObjectIds.IsAnchor(o.Id)) at[o.Id] = AreaGrid.KeyOf(o.X, o.Z).Value;
                foreach (var o in p.Works) if (ObjectIds.IsAnchor(o.Id)) at[o.Id] = AreaGrid.KeyOf(o.X, o.Z).Value;
            }
            if (at.Count != a.Ids.Length) return $"{a.Ids.Length} entries for {at.Count} anchors";
            for (int i = 0; i < a.Keys.Length; i++)
                for (int j = a.Start[i]; j < a.Start[i + 1]; j++)
                {
                    if (!at.TryGetValue(a.Ids[j], out ushort k)) return $"entry {a.Ids[j]:x} is no town anchor";
                    if (k != a.Keys[i]) return $"anchor {a.Ids[j]:x} is filed under key {a.Keys[i]} but stands in {k}";
                    if (j > a.Start[i] && a.Ids[j] <= a.Ids[j - 1]) return $"entry {a.Ids[j]:x} repeats or is out of order in key {a.Keys[i]}";
                }
            return null;
        }
    }
}
