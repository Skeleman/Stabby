using System;
using System.Diagnostics;
using System.Threading;

namespace Stabby.World
{
    public static class Fallbacks
    {
        public const int CellEditsEvery = 0, EditRowFull = 1, HoldFull = 2, SimplifyLinkFull = 3, PieceCacheFull = 4, BodiesDropped = 5, CaveSampleStep = 6, SeaStackGiveUp = 7, DuneRegionsDropped = 8, EruptionLayersDropped = 9, TileBudgetFull = 10, ViewRebuilt = 11, TextureComputed = 12, MeshRebuilt = 13, ShapeRebuilt = 14, FallbackKinds = 15, MeshFallbackKinds = 5;
        public const int MeshPoints = 15, EditChecks = 16, CoastTransforms = 17, WorldKinds = 18;
        public const int DrinkCells = 18, BankEdges = 19, BankSamples = 20, HomeTries = 21, RouteTries = 22, RouteWetCells = 23, NeedCells = 24, NeedChecks = 25, NeedWetCells = 26, DrinkLookups = 27, DrinkWetCells = 28, Kinds = 29;
        static readonly long[] runs = new long[Kinds];
        static readonly AsyncLocal<long[]> scope = new AsyncLocal<long[]>();

        public static readonly string[] Names = { "cell-edits-every", "edit-row-full", "hold-full", "simplify-link-full", "piece-cache-full", "bodies-dropped", "cave-sample-step", "sea-stack-give-up", "dune-regions-dropped", "eruption-layers-dropped", "tile-budget-full", "view-rebuilt", "texture-computed", "mesh-rebuilt", "shape-rebuilt", "mesh-points", "edit-checks", "coast-transforms", "drink-cells", "bank-edges", "bank-samples", "home-tries", "route-tries", "route-wet-cells", "need-cells", "need-checks", "need-wet-cells", "drink-lookups", "drink-wet-cells" };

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
            var tally = new long[BakeKinds];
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

        public const int TownTries = Kinds, TownSpots = Kinds + 1, RowDraws = Kinds + 2, TunnelTries = Kinds + 3, TrailMineTargets = Kinds + 4, BridgeTries = Kinds + 5, DungeonTries = Kinds + 6, LimitKinds = 7;
        public const int TownScored = Kinds + 7, TownLaid = Kinds + 8, RoadSearches = Kinds + 9, RoadCells = Kinds + 10, MineHeads = Kinds + 11, MineSearches = Kinds + 12, DungeonDraws = Kinds + 13, DungeonRooms = Kinds + 14;
        public const int CaveEmits = Kinds + 15, CaveScanned = Kinds + 16, CaveKept = Kinds + 17, CaveTicks = Kinds + 18, FindEmits = Kinds + 19, FindScanned = Kinds + 20, FindKept = Kinds + 21, FindTicks = Kinds + 22;
        public const int CenoteEmits = Kinds + 23, CenoteScanned = Kinds + 24, CenoteKept = Kinds + 25, CenoteTicks = Kinds + 26, PlaceTicks = Kinds + 27, PackTicks = Kinds + 28, EdgeTicks = Kinds + 29;
        public const int EdgeBuilds = Kinds + 30, PlanWaitTicks = Kinds + 31, StairTicks = Kinds + 32, StepTicks = Kinds + 33, BridgeTicks = Kinds + 34, FootTicks = Kinds + 35, SiteWaitTicks = Kinds + 36, LongestTicks = Kinds + 37, BakeKinds = Kinds + 38;

        public static readonly string[] BakeNames = { "town-tries", "town-spots", "row-draws", "tunnel-tries", "trail-mine-targets", "bridge-tries", "dungeon-tries", "town-scored", "town-laid", "road-searches", "road-cells", "mine-heads", "mine-searches", "dungeon-draws", "dungeon-rooms", "cave-emits", "cave-scanned", "cave-kept", "cave-ticks", "find-emits", "find-scanned", "find-kept", "find-ticks", "cenote-emits", "cenote-scanned", "cenote-kept", "cenote-ticks", "place-ticks", "pack-ticks", "edge-works-ticks", "edge-works-builds", "plan-wait-ticks", "stair-plan-ticks", "step-plan-ticks", "bridge-plan-ticks", "foot-plan-ticks", "site-wait-ticks", "place-longest-ticks" };

        public abstract class Parts
        {
            public readonly long[] Counts;

            protected Parts(int more) { Counts = new long[BakeKinds + more]; }

            public abstract void Enter(string part, long level);

            public abstract void Leave(string part, long level);

            public abstract void Stage(string name);
        }

        static readonly AsyncLocal<Parts> parts = new AsyncLocal<Parts>();
        [ThreadStatic] static long[] began;

        public static void Watch(Parts by)
        {
            parts.Value = by;
            scope.Value = by?.Counts;
        }

        [Conditional("STABBY_COUNTERS")]
        public static void Enter(string part) => parts.Value?.Enter(part, 0);

        [Conditional("STABBY_COUNTERS")]
        public static void Enter(string part, long level) => parts.Value?.Enter(part, level);

        [Conditional("STABBY_COUNTERS")]
        public static void Leave(string part) => parts.Value?.Leave(part, 0);

        [Conditional("STABBY_COUNTERS")]
        public static void Leave(string part, long level) => parts.Value?.Leave(part, level);

        [Conditional("STABBY_COUNTERS")]
        public static void Add(int kind, bool hit)
        {
            if (hit) Add(kind, 1);
        }

        [Conditional("STABBY_COUNTERS")]
        public static void Begin(int kind)
        {
            var mine = scope.Value;
            if (mine == null || kind >= mine.Length) return;
            if (began == null || began.Length < mine.Length) Array.Resize(ref began, mine.Length);
            began[kind] = Stopwatch.GetTimestamp();
        }

        [Conditional("STABBY_COUNTERS")]
        public static void End(int kind)
        {
            var mine = scope.Value;
            if (mine != null && began != null && kind < mine.Length && kind < began.Length) Interlocked.Add(ref mine[kind], Stopwatch.GetTimestamp() - began[kind]);
        }

        [Conditional("STABBY_COUNTERS")]
        public static void End(int kind, int longest)
        {
            var mine = scope.Value;
            if (mine == null || began == null || kind >= mine.Length || kind >= began.Length) return;
            long took = Stopwatch.GetTimestamp() - began[kind], seen;
            Interlocked.Add(ref mine[kind], took);
            while (took > (seen = Interlocked.Read(ref mine[longest])) && Interlocked.CompareExchange(ref mine[longest], took, seen) != seen) { }
        }

        [Conditional("STABBY_COUNTERS")]
        public static void Staged(ref Action<string> stage)
        {
            var by = parts.Value;
            if (by == null) return;
            var inner = stage;
            stage = name =>
            {
                by.Stage(name);
                inner?.Invoke(name);
            };
        }
    }
}
