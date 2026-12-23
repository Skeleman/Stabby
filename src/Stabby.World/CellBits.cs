using System;
using System.Threading.Tasks;

namespace Stabby.World
{
    public sealed class CellBits
    {
        const int BlockWords = 1024;

        readonly ulong[] words;

        public readonly int Length;

        public CellBits(int length)
        {
            Length = length;
            words = new ulong[(length + 63) >> 6];
        }

        public static CellBits Of(int length, Func<int, bool> at)
        {
            var b = new CellBits(length);
            var words = b.words;
            Parallel.For(0, (words.Length + BlockWords - 1) / BlockWords, k =>
            {
                for (int w = k * BlockWords, we = Math.Min(w + BlockWords, words.Length); w < we; w++)
                {
                    ulong v = 0;
                    for (int i = w << 6, e = Math.Min(i + 64, length); i < e; i++) if (at(i)) v |= 1UL << (i & 63);
                    words[w] = v;
                }
            });
            return b;
        }

        public static CellBits Of(bool[] dense) => Of(dense.Length, i => dense[i]);

        public bool this[int i] => (words[i >> 6] >> (i & 63) & 1) != 0;

        public bool[] Dense()
        {
            var d = new bool[Length];
            for (int i = 0; i < d.Length; i++) d[i] = this[i];
            return d;
        }
    }
}
