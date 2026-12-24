using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace Stabby.World
{
    public static class ErosionCost
    {
        public const int Setup = 0, Fill = 1, Receivers = 2, Stack = 3, Rock = 4, River = 5, Waves = 6, Blocks = 7, Heaps = 8, Walls = 9, Faces = 10, Carry = 11, Soil = 12, Book = 13, Lava = 14, Ash = 15, Flows = 16, Drift = 17, Kinds = 18;
        public static readonly string[] Names = { "setup", "fill", "receivers", "stack", "rock", "river cut", "waves", "blocks", "heaps", "walls", "faces", "carry", "soil", "book", "lava", "ash fall", "lava flows", "shore drift" };

        public sealed class Stage
        {
            public string Name;
            public int Size, Steps;
            public float CellM;
            public long PeakBytes;
            public readonly long[] Ticks = new long[Kinds];

            public double Ms(int kind) => Ticks[kind] * 1000.0 / Stopwatch.Frequency;
        }

        sealed class Tally
        {
            public readonly List<Stage> Stages = new List<Stage>();
            public long Mark;
        }

        static readonly AsyncLocal<Tally> scope = new AsyncLocal<Tally>();

        [Conditional("STABBY_COUNTERS")]
        internal static void Open(string name, int size, float cellM)
        {
            var mine = scope.Value;
            if (mine == null) return;
            Lap(Setup);
            mine.Stages.Add(new Stage { Name = name, Size = size, CellM = cellM });
            mine.Mark = Stopwatch.GetTimestamp();
        }

        [Conditional("STABBY_COUNTERS")]
        internal static void Lap(int kind)
        {
            var mine = scope.Value;
            if (mine == null || mine.Stages.Count == 0) return;
            var at = mine.Stages[mine.Stages.Count - 1];
            long now = Stopwatch.GetTimestamp();
            at.Ticks[kind] += now - mine.Mark;
            mine.Mark = now;
            if (kind == Setup) at.PeakBytes = Math.Max(at.PeakBytes, GC.GetTotalMemory(false));
        }

        [Conditional("STABBY_COUNTERS")]
        internal static void Step()
        {
            var mine = scope.Value;
            if (mine == null || mine.Stages.Count == 0) return;
            var at = mine.Stages[mine.Stages.Count - 1];
            at.Steps++;
            at.PeakBytes = Math.Max(at.PeakBytes, GC.GetTotalMemory(false));
        }

        [Conditional("STABBY_COUNTERS")]
        internal static void Move(int from, int to, long ticks)
        {
            var mine = scope.Value;
            if (mine == null || mine.Stages.Count == 0) return;
            var at = mine.Stages[mine.Stages.Count - 1];
            at.Ticks[from] -= ticks;
            at.Ticks[to] += ticks;
        }

        public static List<Stage> Measure(Action run)
        {
            var tally = new Tally();
            var outer = scope.Value;
            scope.Value = tally;
            try { run(); }
            finally { scope.Value = outer; }
            return tally.Stages;
        }
    }
}
