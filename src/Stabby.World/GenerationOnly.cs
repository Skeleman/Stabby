using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;

namespace Stabby.World
{
    public static class GenerationOnly
    {
        public static readonly string[] Types =
        {
            "WorldSketch", "Erosion", "ErosionLedger", "ErosionCost", "Volcanoes", "Eruptions", "SeaStacks",
            "Mines", "Cenotes", "SlotCanyons", "BlockFailure", "RiverDeltas", "Geothermal",
        };

        public static readonly string[] Members =
        {
            "WorldGenerator.Generate",
            "WorldSketch.Generate",
            "WorldSketch.CoastDistance",
            "GeneratedWorld.SketchInBackground",
            "RockMass.Of",
            "GeoFields.RockBlocks",
            "RockDescriptor.Build",
            "RockFalls.Build",
            "WallDetail.Field",
            "Features.Place",
            "GroundBake.Run",
            "ViewBake.Of",
            "ViewBake.Look",
            "ViewBake.Rebuilt",
            "TerrainDetail.new/1",
            "ObjectField.BuildGradeSteps",
            "ObjectField.LiquidPools",
        };

        static readonly AsyncLocal<List<string>> scope = new AsyncLocal<List<string>>();

        [Conditional("STABBY_COUNTERS")]
        public static void Ran(string member)
        {
            var mine = scope.Value;
            if (mine != null) lock (mine) mine.Add(member);
        }

        public static List<string> Measure(Action run)
        {
            var ran = new List<string>();
            var outer = scope.Value;
            scope.Value = ran;
            try { run(); }
            finally { scope.Value = outer; }
            return ran;
        }
    }
}
