using System.Collections.Generic;
using Stabby.World;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static partial class GameCapture
    {
        const int PoseForestChunks = 24;
        const float PoseForestBackM = 48f, PoseForestUpM = 11f, PoseForestCellM = 40f, PoseForestClearM = 80f, PoseForestViewM = 200f;
        const float PoseCanyonRimM = 120f, PoseCanyonMinDepthM = 20f, PoseCanyonUpM = 8f, PoseCanyonLookM = 160f, PoseCanyonPitch = 4f;
        const float PoseFarNearM = 2000f, PoseFarReachM = 8000f, PoseFarStepM = 40f, PoseFarPitch = 9f;
        const float PoseWallReachM = 2000f, PoseWallHalfM = 12f, PoseWallMinRiseM = 8f;
        const float PoseCliffRiseM = 40f, PoseCliffBackM = 50f, PoseCliffPitch = 12f;

        static readonly Vector2Int[] CanyonAxes = { new Vector2Int(0, 1), new Vector2Int(1, 0), new Vector2Int(1, 1), new Vector2Int(1, -1) };

        static readonly HashSet<int> NaturalShapes = new HashSet<int>
        {
            ObjectPart.Rock, ObjectPart.RockSlab, ObjectPart.Log, ObjectPart.Stump, ObjectPart.Shrub, ObjectPart.Broadleaf, ObjectPart.Conifer, ObjectPart.Reed,
            ObjectPart.Mushroom, ObjectPart.Fern, ObjectPart.Wildflowers, ObjectPart.FallenTree, ObjectPart.DatePalm, ObjectPart.AncientTree, ObjectPart.GreatMushroom
        };

        static string PoseFault(Ground ground, GeneratedWorld map, Vector3 eye)
        {
            if (ViewPose.Blocked(ground, eye) is string inside) return inside;
            int n = map.Config.Size, x = Mathf.Clamp(Mathf.RoundToInt(eye.x / map.Config.CellMeters), 0, n - 1), z = Mathf.Clamp(Mathf.RoundToInt(eye.z / map.Config.CellMeters), 0, n - 1), i = z * n + x;
            float water = CreaturePlan.Wet(map, i) ? map.Water.Surface(i, map.Sea[i], map.HeightOf(i)) : float.MinValue;
            return eye.y > water ? null : $"the eye at {eye.x:F1},{eye.y:F1},{eye.z:F1} is under water; the water there stands at {water:F1} m";
        }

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
                float cm = map.Config.CellMeters, span = field.ChunkMeters;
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
            int n = map.Config.Size, r = Mathf.RoundToInt(PoseCanyonRimM / map.Config.CellMeters), cell = 0;
            float cm = map.Config.CellMeters, longest = 0f;
            var along = Vector2Int.zero;
            float Rim(int i, int side, int reach)
            {
                float a = 0f, b = 0f;
                for (int k = 1; k <= reach; k++) { a = Mathf.Max(a, map.HeightOf(i - side * k)); b = Mathf.Max(b, map.HeightOf(i + side * k)); }
                return Mathf.Min(a, b);
            }
            foreach (var axis in CanyonAxes)
            {
                float cellM = axis.magnitude * cm;
                int reach = (int)(PoseCanyonRimM / cellM), side = axis.x * n - axis.y;
                for (int z = r + 1; z < n - r - 1; z += 2)
                    for (int x = r + 1; x < n - r - 1; x += 2)
                    {
                        int i = z * n + x;
                        float floor = map.HeightOf(i);
                        if (map.Sea[i] || Rim(i, side, reach) < floor + PoseCanyonMinDepthM || map.Water.Lake(i) >= 0) continue;
                        for (int sign = -1; sign <= 1; sign += 2)
                        {
                            int k = 1;
                            for (; ; k++)
                            {
                                int px = x + sign * k * axis.x, pz = z + sign * k * axis.y;
                                if (px <= r || pz <= r || px >= n - r - 1 || pz >= n - r - 1) break;
                                int j = pz * n + px;
                                if (map.Sea[j] || map.Water.Lake(j) >= 0) break;
                                float h = map.HeightOf(j), rim = Rim(j, side, reach);
                                if (h > floor + PoseCanyonUpM - 1f || rim < floor + PoseCanyonMinDepthM || rim <= h) break;
                            }
                            if (k * cellM <= longest) continue;
                            longest = k * cellM;
                            cell = i;
                            along = axis * sign;
                        }
                    }
            }
            if (longest < PoseCanyonLookM) return false;
            float eyeX = cell % n * cm, eyeZ = cell / n * cm;
            cam.transform.SetPositionAndRotation(new Vector3(eyeX, ground.HeightAt(eyeX, eyeZ) + PoseCanyonUpM, eyeZ), Quaternion.LookRotation(new Vector3(along.x, 0, along.y)) * Quaternion.Euler(PoseCanyonPitch, 0, 0));
            GameStatus.Lines["~aim valley canyon"] = $"{longest:F0} m of straight valley floor with walls at least {PoseCanyonMinDepthM:F0} m high on both sides, from {eyeX:F0},{eyeZ:F0}";
            return true;
        }

        static bool AimFar(Camera cam, GeneratedWorld map)
        {
            int n = map.Config.Size, most = 0;
            float cm = map.Config.CellMeters, heading = 0f;
            var eye = PeakEye();
            for (int a = 0; a < 16; a++)
            {
                int seen = 0;
                for (int r = -2; r <= 2; r++)
                {
                    var d = Quaternion.Euler(0, a * 22.5f + r * 9f, 0) * Vector3.forward;
                    float top = float.MinValue;
                    for (float m = PoseFarStepM; m <= PoseFarReachM; m += PoseFarStepM)
                    {
                        int x = Mathf.RoundToInt((eye.x + d.x * m) / cm), z = Mathf.RoundToInt((eye.z + d.z * m) / cm);
                        if (x < 0 || z < 0 || x >= n || z >= n) break;
                        int i = z * n + x;
                        float slope = (Mathf.Max(0f, map.HeightOf(i)) - eye.y) / m;
                        if (slope < top) continue;
                        top = slope;
                        if (m >= PoseFarNearM && !CreaturePlan.Wet(map, i)) seen++;
                    }
                }
                if (seen > most) { most = seen; heading = a * 22.5f; }
            }
            if (most == 0) return false;
            cam.transform.SetPositionAndRotation(eye, Quaternion.Euler(PoseFarPitch, heading, 0f));
            GameStatus.Lines["~aim far"] = $"heading {heading:F0}, {most} points of land seen between {PoseFarNearM / 1000f:F0} and {PoseFarReachM / 1000f:F0} km";
            return true;
        }

        static bool AimNearCliff(Camera cam, Ground ground, GeneratedWorld map)
        {
            if (!FindWall(ground, map, PoseCliffRiseM, out var wall, out var down, out float rise)) return false;
            var eye = wall + down * PoseCliffBackM;
            cam.transform.SetPositionAndRotation(new Vector3(eye.x, ground.HeightAt(eye.x, eye.y) + DensityStreetEyeM, eye.y), Quaternion.LookRotation(new Vector3(-down.x, 0, -down.y)) * Quaternion.Euler(-PoseCliffPitch, 0, 0));
            GameStatus.Lines["~aim near cliff"] = $"{rise:F0} m rise over {2f * PoseWallHalfM:F0} m at {wall.x:F0},{wall.y:F0}, {(wall - new Vector2(home.x, home.z)).magnitude:F0} m from home";
            return true;
        }

        static bool FindWall(Ground ground, GeneratedWorld map, float enough, out Vector2 wall, out Vector2 down, out float rise)
        {
            int n = map.Config.Size;
            float cm = map.Config.CellMeters, nearest = float.MaxValue;
            wall = down = default;
            rise = 0f;
            for (int z = 8; z < n - 8; z += 2)
                for (int x = 8; x < n - 8; x += 2)
                {
                    int i = z * n + x;
                    if (map.Sea[i]) continue;
                    var p = new Vector2(x * cm, z * cm);
                    float away = (p - new Vector2(home.x, home.z)).magnitude;
                    if (away > PoseWallReachM) continue;
                    float gx = map.HeightOf(i + 1) - map.HeightOf(i - 1), gz = map.HeightOf(i + n) - map.HeightOf(i - n);
                    if (gx * gx + gz * gz < 4f * cm * cm) continue;
                    var d = -new Vector2(gx, gz).normalized;
                    float r = ground.HeightAt(p.x - d.x * PoseWallHalfM, p.y - d.y * PoseWallHalfM) - ground.HeightAt(p.x + d.x * PoseWallHalfM, p.y + d.y * PoseWallHalfM);
                    if (r < enough ? rise >= enough || r <= rise : away >= nearest) continue;
                    if (r >= enough) nearest = away;
                    wall = p;
                    down = d;
                    rise = r;
                }
            return rise >= PoseWallMinRiseM;
        }
    }
}
