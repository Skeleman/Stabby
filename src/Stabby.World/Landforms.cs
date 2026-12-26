using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static class Landforms
    {
        public const float TorDropM = 10.8f, ButteApron = 0.9f, ButteSink = 4f, ButteGrooveGap = 8f, ButteClearM = 600f;
        public const int SeatLevel = 3;

        public static bool Of(int shape) => shape == FeatureEdit.Tor || shape == FeatureEdit.Hoodoo || shape == FeatureEdit.Butte || shape == FeatureEdit.Arch || shape == FeatureEdit.Cenote;

        public const int TileBudget = 12;

        public static string Name(int shape) => shape == FeatureEdit.Tor ? "tor" : shape == FeatureEdit.Butte ? "butte" : shape == FeatureEdit.Arch ? "arch" : shape == FeatureEdit.Cenote ? "cenote" : "hoodoo";

        public static bool TileFull(List<FeatureEdit> list, FeatureEdit e, float cm)
        {
            int tile = Features.TileOf(e, cm), used = 0;
            foreach (var x in list) if (Of(x.Shape) && Features.TileOf(x, cm) == tile) used++;
            if (used >= TileBudget) Fallbacks.Add(Fallbacks.TileBudgetFull);
            return used >= TileBudget;
        }

        public static int Pad(GeneratedWorld w, float reachM) => Features.MarginCells(w.Config.CellMeters) + (int)Math.Ceiling(reachM / w.Config.CellMeters);

        internal static bool DryAround(GeneratedWorld w, int x, int y, int reach)
        {
            int n = w.Config.Size;
            for (int dy = -reach; dy <= reach; dy++)
                for (int dx = -reach; dx <= reach; dx++)
                {
                    int px = x + dx, py = y + dy;
                    if (px < 0 || py < 0 || px >= n || py >= n || !Features.Dry(w, py * n + px)) return false;
                }
            return true;
        }

        public static float ButteWall(float cap) => cap * (1f + FeatureEdit.ButteLobe + FeatureEdit.ButteBay) + FeatureEdit.ButteSwellM + 0.5f * FeatureEdit.ButteLeanM + FeatureEdit.ButteBlockOutM;

        public static float ButteFoot(float cap, float apron) => cap * (1f + FeatureEdit.ButteLobe) + apron + FeatureEdit.ButteLumpM + FeatureEdit.ButteBand + 1f;

        public static float ButteReach(float cap, float apron) => ButteWall(cap) + apron + FeatureEdit.ButteLumpM + FeatureEdit.ButteBand + 1f;

        internal static bool Crowded(GeneratedWorld w, float x, float z, float reachM)
        {
            var sketch = w.Sketch;
            if (sketch == null) return false;
            float cm = w.Config.CellMeters;
            foreach (var l in sketch.Landmarks)
            {
                float dx = l.X * cm - x, dz = l.Y * cm - z;
                if (dx * dx + dz * dz < ButteClearM * ButteClearM) return true;
            }
            foreach (var m in sketch.Mesas) if (Mesas.Dist(m, x, z) - reachM < Mesas.Toe(m, 0.8f)) return true;
            return Volcanoes.Near(sketch, x, z) < reachM;
        }
    }
}
