using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class CellMap
    {
        public const int Shift = 4, Side = 1 << Shift, Mask = Side - 1;

        public readonly int N, Across;
        public readonly int[] Start;
        public readonly byte[] Local;
        public readonly int[] Value;

        public int Count => Value.Length;

        CellMap(int n, int[] start, byte[] local, int[] value)
        {
            N = n;
            Across = (n + Mask) >> Shift;
            Start = start;
            Local = local;
            Value = value;
        }

        public static CellMap Empty(int n) => new CellMap(n, new int[Bins(n) + 1], Array.Empty<byte>(), Array.Empty<int>());

        public static bool Fits(int n, int[] start, byte[] local, int[] value)
        {
            if (start == null || local == null || value == null || start.Length != Bins(n) + 1 || local.Length != value.Length || start[0] != 0 || start[start.Length - 1] != value.Length) return false;
            for (int b = 0; b + 1 < start.Length; b++) if (start[b + 1] < start[b]) return false;
            return true;
        }

        public static CellMap Of(int n, int[] start, byte[] local, int[] value)
        {
            if (!Fits(n, start, local, value)) throw new System.IO.InvalidDataException($"cell map does not fit a {n}x{n} world");
            return new CellMap(n, start, local, value);
        }

        static int Bins(int n) { int a = (n + Mask) >> Shift; return a * a; }

        int Bin(int i) => BinOf(N, i);

        public static int BinOf(int n, int i) => (i / n >> Shift) * ((n + Mask) >> Shift) + (i % n >> Shift);

        public static byte LocalOf(int n, int i) => (byte)(((i / n) & Mask) << Shift | ((i % n) & Mask));

        public static CellMap Build(int n, IReadOnlyList<int> cells, IReadOnlyList<int> values)
        {
            int count = cells.Count, bins = Bins(n), a = (n + Mask) >> Shift;
            var start = new int[bins + 1];
            var bin = new int[count];
            for (int k = 0; k < count; k++)
            {
                int i = cells[k];
                bin[k] = (i / n >> Shift) * a + (i % n >> Shift);
                start[bin[k] + 1]++;
            }
            for (int b = 0; b < bins; b++) start[b + 1] += start[b];
            var fill = (int[])start.Clone();
            var order = new int[count];
            for (int k = 0; k < count; k++) order[fill[bin[k]]++] = k;
            var keys = new long[count];
            for (int k = 0; k < count; k++) keys[k] = (long)LocalOf(n, cells[order[k]]) << 32 | (uint)order[k];
            var local = new List<byte>(count);
            var value = new List<int>(count);
            var outStart = new int[bins + 1];
            for (int b = 0; b < bins; b++)
            {
                int s = start[b], e = start[b + 1];
                Array.Sort(keys, s, e - s);
                for (int k = s; k < e; k++)
                {
                    byte l = (byte)(keys[k] >> 32);
                    int v = values[(int)(uint)keys[k]];
                    if (local.Count > outStart[b] && local[local.Count - 1] == l) value[value.Count - 1] = v;
                    else { local.Add(l); value.Add(v); }
                }
                outStart[b + 1] = local.Count;
            }
            return new CellMap(n, outStart, local.ToArray(), value.ToArray());
        }

        public int Find(int i)
        {
            int b = Bin(i), lo = Start[b], hi = Start[b + 1] - 1;
            byte l = LocalOf(N, i);
            while (lo <= hi)
            {
                int mid = (lo + hi) >> 1, m = Local[mid];
                if (m == l) return mid;
                if (m < l) lo = mid + 1; else hi = mid - 1;
            }
            return -1;
        }

        public bool Has(int i) => Find(i) >= 0;

        public int Get(int i, int missing) { int k = Find(i); return k < 0 ? missing : Value[k]; }

        public bool TryGet(int i, out int value)
        {
            int k = Find(i);
            value = k < 0 ? 0 : Value[k];
            return k >= 0;
        }

        public int CellAt(int bin, int k) => ((bin / Across << Shift) + (Local[k] >> Shift)) * N + (bin % Across << Shift) + (Local[k] & Mask);

        public void Write(List<byte> o)
        {
            WaterBlock.Int(o, Count);
            for (int b = 0; b + 1 < Start.Length; b++) WaterBlock.Short(o, Start[b + 1] - Start[b]);
            o.AddRange(Local);
            foreach (int v in Value) WaterBlock.Int(o, v);
        }

        public static CellMap Read(int n, byte[] d, ref int o)
        {
            int count = WaterBlock.Int(d, ref o), bins = Bins(n);
            if (count < 0 || count > n * n) throw new System.IO.InvalidDataException($"water block map has {count} cells");
            var start = new int[bins + 1];
            for (int b = 0; b < bins; b++) start[b + 1] = start[b] + WaterBlock.Short(d, ref o);
            if (start[bins] != count) throw new System.IO.InvalidDataException("water block map bins do not add up");
            var local = new byte[count];
            Buffer.BlockCopy(d, o, local, 0, count);
            o += count;
            var value = new int[count];
            for (int k = 0; k < count; k++) value[k] = WaterBlock.Int(d, ref o);
            return new CellMap(n, start, local, value);
        }
    }
}
