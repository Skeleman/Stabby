using System;
using System.Diagnostics;
using System.Threading;

namespace Stabby.World
{
    public static class Fallbacks
    {
        public const int CellEditsEvery = 0, EditRowFull = 1, HoldFull = 2, SimplifyLinkFull = 3, PieceCacheFull = 4, BodiesDropped = 5, CaveSampleStep = 6, SeaStackGiveUp = 7, DuneRegionsDropped = 8, EruptionLayersDropped = 9, TileBudgetFull = 10, BlocksLoose = 11, BlocksPerched = 12, BlocksFull = 13, BedContactsFull = 14, FallbackKinds = 15, MeshFallbackKinds = 5;
        public const int MeshPoints = 15, EditChecks = 16, Kinds = 17;
        static readonly long[] runs = new long[Kinds];
        static readonly AsyncLocal<long[]> scope = new AsyncLocal<long[]>();

        public static readonly string[] Names = { "cell-edits-every", "edit-row-full", "hold-full", "simplify-link-full", "piece-cache-full", "bodies-dropped", "cave-sample-step", "sea-stack-give-up", "dune-regions-dropped", "eruption-layers-dropped", "tile-budget-full", "blocks-loose", "blocks-perched", "blocks-full", "bed-contacts-full", "mesh-points", "edit-checks" };

        [Conditional("STABBY_COUNTERS")]
        public static void Add(int kind) => Add(kind, 1);

        [Conditional("STABBY_COUNTERS")]
        public static void Add(int kind, int count)
        {
            if (kind < FallbackKinds) Interlocked.Add(ref runs[kind], count);
            var mine = scope.Value;
            if (mine != null) Interlocked.Add(ref mine[kind], count);
        }

        public static long Get(int kind) => Interlocked.Read(ref runs[kind]);

        public static long[] Measure(Action run)
        {
            var tally = new long[Kinds];
            var outer = scope.Value;
            scope.Value = tally;
            try { run(); }
            finally { scope.Value = outer; }
            return tally;
        }

        [Conditional("STABBY_COUNTERS")]
        public static void Clear()
        {
            for (int k = 0; k < Kinds; k++) Interlocked.Exchange(ref runs[k], 0);
        }
    }
}
