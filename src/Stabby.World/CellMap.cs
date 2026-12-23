using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class CellMap
    {
        public const int Shift = 4, Side = 1 << Shift, Mask = Side - 1, Words = Side * Side / 64;

        public readonly int N, Across;
        public readonly int[] Start;
        public readonly byte[] Local;
        public readonly int[] Value;
        public readonly int[] Slot, Base;
        public readonly ulong[] Bits;

        public int Count => Value.Length;

        CellMap(int n, int[] start, byte[] local, int[] value)
        {
            N = n;
            Across = (n + Mask) >> Shift;
            Start = start;
            Local = local;
            Value = value;
            int held = 1;
            Slot = new int[start.Length - 1];
            for (int b = 0; b < Slot.Length; b++) if (start[b + 1] > start[b]) Slot[b] = Words * held++;
            Bits = new ulong[Words * held];
            Base = new int[Words * held];
            for (int b = 0; b < Slot.Length; b++)
            {
                if (Slot[b] == 0) continue;
                for (int k = start[b]; k < start[b + 1]; k++) Bits[Slot[b] + (local[k] >> 6)] |= 1UL << (local[k] & 63);
                for (int q = 0, from = start[b]; q < Words; q++) { Base[Slot[b] + q] = from; from += Ones(Bits[Slot[b] + q]); }
            }
        }

        public static int Ones(ulong v)
        {
            v -= (v >> 1) & 0x5555555555555555UL;
            v = (v & 0x3333333333333333UL) + ((v >> 2) & 0x3333333333333333UL);
            return (int)(((v + (v >> 4)) & 0x0F0F0F0F0F0F0F0FUL) * 0x0101010101010101UL >> 56);
        }

        public static int Rank(ulong bits, int from, int local)
        {
            ulong bit = 1UL << (local & 63);
            return (bits & bit) == 0 ? -1 : from + Ones(bits & (bit - 1));
        }

        public static void Place(int n, int i, out int bin, out int local)
        {
            int z = i / n, x = i - z * n;
            bin = (z >> Shift) * ((n + Mask) >> Shift) + (x >> Shift);
            local = (z & Mask) << Shift | (x & Mask);
        }

        public static bool Fits(int n, int[] start, byte[] local, int[] value)
        {
            if (start == null || local == null || value == null || start.Length != Bins(n) + 1 || local.Length != value.Length || start[0] != 0 || start[start.Length - 1] != value.Length) return false;
            for (int b = 0; b + 1 < start.Length; b++)
            {
                if (start[b + 1] < start[b] || start[b + 1] > local.Length) return false;
                for (int k = start[b] + 1; k < start[b + 1]; k++) if (local[k] <= local[k - 1]) return false;
            }
            return true;
        }

        public static CellMap Of(int n, int[] start, byte[] local, int[] value)
        {
            if (!Fits(n, start, local, value)) throw new System.IO.InvalidDataException($"cell map does not fit a {n}x{n} world");
            return new CellMap(n, start, local, value);
        }

        public static CellMap Empty(int n) => new CellMap(n, new int[Bins(n) + 1], Array.Empty<byte>(), Array.Empty<int>());

        static int Bins(int n) { int a = (n + Mask) >> Shift; return a * a; }

        public static CellMap Build(int n, IReadOnlyList<int> cells, IReadOnlyList<int> values)
        {
            int count = cells.Count, bins = Bins(n);
            var start = new int[bins + 1];
            var bin = new int[count];
            var place = new int[count];
            for (int k = 0; k < count; k++)
            {
                Place(n, cells[k], out bin[k], out place[k]);
                start[bin[k] + 1]++;
            }
            for (int b = 0; b < bins; b++) start[b + 1] += start[b];
            var fill = (int[])start.Clone();
            var order = new int[count];
            for (int k = 0; k < count; k++) order[fill[bin[k]]++] = k;
            var keys = new long[count];
            for (int k = 0; k < count; k++) keys[k] = (long)place[order[k]] << 32 | (uint)order[k];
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
            Place(N, i, out int b, out int l);
            int s = Slot[b];
            return s == 0 ? -1 : Rank(Bits[s + (l >> 6)], Base[s + (l >> 6)], l);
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
