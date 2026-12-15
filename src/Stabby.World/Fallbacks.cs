using System.Diagnostics;
using System.Threading;

namespace Stabby.World
{
    public static class Fallbacks
    {
        public const int CellEditsEvery = 0, EditRowFull = 1, Kinds = 2;
        static readonly long[] runs = new long[Kinds];

        public static readonly string[] Names = { "cell-edits-every", "edit-row-full" };

        [Conditional("STABBY_COUNTERS")]
        public static void Add(int kind) => Interlocked.Increment(ref runs[kind]);

        public static long Get(int kind) => Interlocked.Read(ref runs[kind]);

        [Conditional("STABBY_COUNTERS")]
        public static void Clear()
        {
            for (int k = 0; k < Kinds; k++) Interlocked.Exchange(ref runs[k], 0);
        }
    }
}
