using System.Collections.Generic;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const int PoseForestChunks = 24;
        const float PoseForestBackM = 48f, PoseForestUpM = 11f, PoseForestCellM = 40f, PoseForestClearM = 80f, PoseForestViewM = 200f;
        const float PoseCanyonRimM = 120f, PoseCanyonFloorM = 6f, PoseCanyonSlopeM = 20f, PoseCanyonMinDepthM = 20f, PoseCanyonUpM = 8f, PoseCanyonLookM = 160f, PoseCanyonStepM = 20f, PoseCanyonPitch = 4f;

        static readonly HashSet<string> TerrainPickedViews = new HashSet<string> { "forest", "canyon" };

        static readonly HashSet<int> NaturalShapes = new HashSet<int>
        {
            ObjectPart.Rock, ObjectPart.RockSlab, ObjectPart.Log, ObjectPart.Stump, ObjectPart.Shrub, ObjectPart.Broadleaf, ObjectPart.Conifer, ObjectPart.Reed,
            ObjectPart.Mushroom, ObjectPart.Fern, ObjectPart.Wildflowers, ObjectPart.FallenTree, ObjectPart.DatePalm, ObjectPart.AncientTree, ObjectPart.GreatMushroom
        };

        static bool AimDenseForest(Camera cam, string id)
        {
            foreach (var w in Unity.Entities.World.All)
            {
                var field = w.Name == GameSettings.ViewClient ? w.GetExistingSystemManaged<ObjectColumnsSystem>()?.Field : null;
                if (field == null) continue;
                var map = w.GetExistingSystemManaged<ClientMapSystem>().Map;
                var ground = w.EntityManager.CreateEntityQuery(typeof(Ground)).GetSingleton<Ground>();
                int b = System.Array.IndexOf(map.BiomeIds, id), n = map.Config.Size, across = field.ChunksAcross;
                if (b < 0) return false;
                var defs = field.Library.Objects;
                var tree = new bool[defs.Count];
                var built = new bool[defs.Count];
                for (int d = 0; d < defs.Count; d++)
                    foreach (var part in defs[d].Parts)
                    {
                        tree[d] |= part.Shape == ObjectPart.Broadleaf || part.Shape == ObjectPart.Conifer;
                        built[d] |= !NaturalShapes.Contains(part.Shape);
                    }
                float cm = map.Config.CellMeters, span = WorldChunks.Size * cm;
                var trees = new int[across * across];
                for (int cz = 0; cz < across; cz++)
                    for (int cx = 0; cx < across; cx++)
                        foreach (var o in field.Chunk(cx, cz))
                        {
                            int gx = Mathf.Clamp((int)(o.X / cm), 0, n - 1), gz = Mathf.Clamp((int)(o.Z / cm), 0, n - 1);
                            if (tree[o.Def] && map.Biome[gz * n + gx] == b) trees[cz * across + cx]++;
                        }
                var order = new List<int>();
                for (int cz = 1; cz < across - 1; cz++)
                    for (int cx = 1; cx < across - 1; cx++) if (trees[cz * across + cx] > 0) order.Add(cz * across + cx);
                order.Sort((x, y) => trees[y].CompareTo(trees[x]));
                Vector2 bestEye = default, bestDir = default;
                int bestAhead = -1, bestChunk = -1;
                foreach (int ci in order.GetRange(0, Mathf.Min(PoseForestChunks, order.Count)))
                {
                    int bx = ci % across, bz = ci / across;
                    var pts = new List<Vector2>();
                    var walls = new List<Vector2>();
                    for (int cz = bz - 1; cz <= bz + 1; cz++)
                        for (int cx = bx - 1; cx <= bx + 1; cx++)
                            foreach (var o in field.Chunk(cx, cz))
                            {
                                int gx = Mathf.Clamp((int)(o.X / cm), 0, n - 1), gz = Mathf.Clamp((int)(o.Z / cm), 0, n - 1);
                                if (built[o.Def]) walls.Add(new Vector2(o.X, o.Z));
                                else if (tree[o.Def] && map.Biome[gz * n + gx] == b) pts.Add(new Vector2(o.X, o.Z));
                            }
                    var grid = new Dictionary<long, int>();
                    foreach (var t in pts)
                    {
                        long key = ((long)Mathf.FloorToInt(t.x / PoseForestCellM) << 32) ^ (uint)Mathf.FloorToInt(t.y / PoseForestCellM);
                        grid[key] = grid.TryGetValue(key, out int g) ? g + 1 : 1;
                    }
                    for (int a = 0; a < 16; a++)
                    {
                        var d3 = Quaternion.Euler(0, a * 22.5f, 0) * Vector3.forward;
                        var d = new Vector2(d3.x, d3.z);
                        foreach (var kv in grid)
                        {
                            var c = new Vector2(((int)(kv.Key >> 32) + 0.5f) * PoseForestCellM, ((int)(uint)kv.Key + 0.5f) * PoseForestCellM);
                            if (c.x < bx * span || c.x >= (bx + 1) * span || c.y < bz * span || c.y >= (bz + 1) * span || kv.Value * 16 < bestAhead) continue;
                            var e = c - d * PoseForestBackM;
                            int gx = Mathf.Clamp((int)(e.x / cm), 0, n - 1), gz = Mathf.Clamp((int)(e.y / cm), 0, n - 1);
                            if (map.Sea[gz * n + gx]) continue;
                            bool clear = true;
                            foreach (var s in walls) clear &= (s - e).sqrMagnitude > PoseForestClearM * PoseForestClearM && (s - (e + d * PoseForestViewM)).sqrMagnitude > PoseForestClearM * PoseForestClearM && (s - (e + d * 0.5f * PoseForestViewM)).sqrMagnitude > PoseForestClearM * PoseForestClearM;
                            if (!clear) continue;
                            int count = 0;
                            foreach (var t in pts)
                            {
                                var v = t - e;
                                float m = v.magnitude;
                                if (m > 10f && m < PoseForestViewM && Vector2.Dot(v, d) > 0.87f * m) count++;
                            }
                            if (count > bestAhead) { bestAhead = count; bestEye = e; bestDir = d; bestChunk = ci; }
                        }
                    }
                }
                if (bestAhead <= 0) return false;
                var at = new Vector3(bestEye.x, ground.HeightAt(bestEye.x, bestEye.y) + PoseForestUpM, bestEye.y);
                cam.transform.SetPositionAndRotation(at, Quaternion.LookRotation(new Vector3(bestDir.x, 0, bestDir.y)));
                GameStatus.Lines["~aim dense forest"] = $"{id}: chunk {bestChunk % across},{bestChunk / across} ({trees[bestChunk]} trees), {bestAhead} trees ahead of the eye, no structure within {PoseForestClearM:F0} m of the view line";
                return true;
            }
            return false;
        }

        static bool AimValleyCanyon(Camera cam, Ground ground, GeneratedWorld map)
        {
            int n = map.Config.Size;
            float cm = map.Config.CellMeters;
            int r = Mathf.Max(3, Mathf.RoundToInt(PoseCanyonRimM / cm)), f = Mathf.Max(1, r / 4);
            var found = new List<(float Depth, int Cell, int Axis)>();
            for (int z = r; z < n - r; z += 2)
                for (int x = r; x < n - r; x += 2)
                {
                    int i = z * n + x;
                    if (map.Sea[i]) continue;
                    float h = map.HeightOf(i);
                    for (int a = 0; a < 2; a++)
                    {
                        int step = a == 0 ? 1 : n, along = a == 0 ? n : 1;
                        float depth = Mathf.Min(map.HeightOf(i + step * r), map.HeightOf(i - step * r)) - h;
                        if (depth < PoseCanyonMinDepthM) continue;
                        float floor = Mathf.Max(Mathf.Abs(map.HeightOf(i + step * f) - h), Mathf.Abs(map.HeightOf(i - step * f) - h));
                        float slope = Mathf.Abs(map.HeightOf(i + along * r) - map.HeightOf(i - along * r));
                        if (floor <= PoseCanyonFloorM && slope <= PoseCanyonSlopeM) found.Add((depth, i, a));
                    }
                }
            found.Sort((x, y) => y.Depth.CompareTo(x.Depth));
            foreach (var c in found)
            {
                var p = new Vector2(c.Cell % n * cm, c.Cell / n * cm);
                var eye = new Vector3(p.x, ground.HeightAt(p.x, p.y) + PoseCanyonUpM, p.y);
                for (int sign = 1; sign >= -1; sign -= 2)
                {
                    var dir = (c.Axis == 0 ? new Vector2(0, 1) : new Vector2(1, 0)) * sign;
                    bool clear = true;
                    for (float m = PoseCanyonStepM; m <= PoseCanyonLookM && clear; m += PoseCanyonStepM)
                        clear = ground.HeightAt(p.x + dir.x * m, p.y + dir.y * m) < eye.y - 1f;
                    if (!clear) continue;
                    cam.transform.SetPositionAndRotation(eye, Quaternion.LookRotation(new Vector3(dir.x, 0, dir.y)) * Quaternion.Euler(PoseCanyonPitch, 0, 0));
                    GameStatus.Lines["~aim valley canyon"] = $"valley {c.Depth:F0} m deep across {2 * r * cm:F0} m at {p.x:F0},{p.y:F0}, {found.Count} candidates";
                    return true;
                }
            }
            return false;
        }
    }
}
