using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const float LakeWallDeepM = 8f, LakeWallTopM = 15f;
        public const int LakeWallCells = 4;

        static void CheckLakeWalls(GeneratedWorld w, List<string> e)
        {
            int n = w.Config.Size;
            foreach (var wall in LakeWalls(w))
            {
                int a = wall[0];
                e.Add($"lake {BesideLake(w, a)} holds a dry wall one cell wide and {wall.Count} cells long in deep water at ({a % n},{a / n})");
            }
        }

        public static List<List<int>> LakeWalls(GeneratedWorld w)
        {
            int n = w.Config.Size;
            var walls = new List<List<int>>();
            var wall = new HashSet<int>();
            var order = new List<int>();
            for (int y = 1; y < n - 1; y++)
                for (int x = 1; x < n - 1; x++)
                {
                    int i = y * n + x;
                    if (BesideLake(w, i) < 0) continue;
                    wall.Add(i);
                    order.Add(i);
                }
            foreach (int start in order)
            {
                if (!wall.Remove(start)) continue;
                var run = new List<int> { start };
                for (int k = 0; k < run.Count; k++)
                    for (int d = 0; d < 8; d++)
                    {
                        int j = run[k] + Grid.DY[d] * n + Grid.DX[d];
                        if (wall.Remove(j)) run.Add(j);
                    }
                if (run.Count >= LakeWallCells) walls.Add(run);
            }
            return walls;
        }

        static int BesideLake(GeneratedWorld w, int i)
        {
            var water = w.Water;
            if (w.Sea[i] || water.Lake(i) >= 0) return -1;
            int n = w.Config.Size;
            for (int d = 0; d < 8; d++)
            {
                int o = Grid.DY[d] * n + Grid.DX[d];
                if (o < 0) continue;
                int a = i + o, b = i - o, lake = water.Lake(a);
                if (lake < 0 || water.Lake(b) != lake) continue;
                float level = water.Lakes[lake].Level;
                if (w.Height[i] > level && w.Height[i] - level <= LakeWallTopM && level - w.Height[a] >= LakeWallDeepM && level - w.Height[b] >= LakeWallDeepM) return lake;
            }
            return -1;
        }
    }
}
