#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Linq;
using Stabby.Viewer;
using Stabby.World;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using Unity.Rendering;

namespace Stabby.Game
{
    public partial class TerrainViewSystem
    {
        static readonly bool VerifyNodes = Environment.GetEnvironmentVariable("STABBY_LOD_VERIFY") == "1";
        readonly Dictionary<int, (int drawn, int cast, int stitch, float end, int once)> verifyNodes = new Dictionary<int, (int, int, int, float, int)>();
        readonly HashSet<int> verifyEvicts = new HashSet<int>();
        readonly HashSet<int> verifyDrawn = new HashSet<int>();
        readonly List<string> verifyWrites = new List<string>();
        readonly int[] verifyStats = new int[TerrainNodesJob.StatCount];
        long verifyFrames, verifyKeys, verifyWriteCount, verifyMismatches;
        string verifyFirst = "";
        readonly Dictionary<int, int> verifyCounts = new Dictionary<int, int>();
        long verifyRefills;

        static string WriteKey(TerrainWrite w) => $"{w.Entity.Index}:{w.Entity.Version}:{w.Kind}:{w.Value}:{(w.Kind == 3 ? w.Mesh.Material : 0)}";

        partial void Expect(TerrainDrawJob walk)
        {
            if (!VerifyNodes) return;
            verifyDrawn.Clear();
            using var drawn = new NativeHashSet<int>(walk.Drawn.Capacity, Allocator.Temp);
            using var wants = new NativeList<int>(16, Allocator.Temp);
            using var stats = new NativeArray<int>(TerrainDrawJob.StatCount, Allocator.Temp);
            (walk.Drawn, walk.Wants, walk.Stats) = (drawn, wants, stats);
            walk.Execute();
            foreach (int key in drawn) verifyDrawn.Add(key);
        }

        partial void Expect(TerrainNodesJob job)
        {
            if (!VerifyNodes) return;
            verifyNodes.Clear();
            verifyEvicts.Clear();
            verifyWrites.Clear();
            Array.Clear(verifyStats, 0, verifyStats.Length);
            float3 eye = job.Eye;
            float floor = float.MaxValue;
            if (job.Reach > 0)
                foreach (int key in meshes.Keys)
                {
                    MinMaxAABB fb = tree.Box(key);
                    if (fb.Min.y < floor && math.length(math.max(0, math.max(fb.Min - eye, eye - fb.Max))) < job.Reach) floor = fb.Min.y;
                }
            foreach (int key in meshes.Keys)
            {
                var nd = nodes[key];
                bool want = verifyDrawn.Contains(key);
                if (!want && !InTree(key))
                {
                    verifyEvicts.Add(key);
                    continue;
                }
                bool show = want && !(HideSunk && tree.Sunk(key));
                verifyStats[TerrainNodesJob.Sunk] += want && !show ? 1 : 0;
                for (int k = 0; k < nd.PartCount && show != (nd.Drawn != 0); k++) verifyWrites.Add(WriteKey(new TerrainWrite { Entity = nd.Part(k), Kind = 0, Value = show ? 1 : 0 }));
                int wet = want && nd.HasWater ? 1 : 0;
                for (int k = 0; k < TerrainNode.Waters && wet != nd.Wet; k++)
                    if (nd.Water(k) != Entity.Null) verifyWrites.Add(WriteKey(new TerrainWrite { Entity = nd.Water(k), Kind = 0, Value = wet }));
                MinMaxAABB nb = tree.Box(key);
                int cast = show && CastsNear(nb, eye, job.Reach, floor, job.Upsun, job.TanE) && Resolved(nb, eye, nd.Cast != 0) ? 1 : 0;
                if (cast != nd.Cast)
                {
                    verifyWrites.Add(WriteKey(new TerrainWrite { Entity = nd.Caster, Kind = 0, Value = cast != 0 ? 1 : 0 }));
                    verifyStats[TerrainNodesJob.Shadows]++;
                }
                verifyStats[TerrainNodesJob.Casting] += cast;
                verifyStats[TerrainNodesJob.CastVertices] += cast * nd.Vertices;
                int stitch = nd.Stitch, once = nd.Once;
                float end = nd.MorphEnd;
                if (show)
                {
                    int l = tree.Level(key);
                    verifyStats[TerrainNodesJob.Levels + l]++;
                    verifyStats[TerrainNodesJob.Vertices] += nd.Vertices;
                    int mask = StitchMask(key, l);
                    float e = l < TerrainTree.Root ? TerrainTree.Step(l + 1) / job.Allowed : 0;
                    if (mask != nd.Stitch || e != nd.MorphEnd)
                    {
                        var value = new float4(mask, TerrainNodesJob.MorphStart * e, e, TerrainTree.Step(l));
                        for (int k = 0; k < nd.PartCount; k++) verifyWrites.Add(WriteKey(new TerrainWrite { Entity = nd.Part(k), Kind = 1, Value = value }));
                        verifyWrites.Add(WriteKey(new TerrainWrite { Entity = nd.Caster, Kind = 1, Value = value }));
                        (stitch, end) = (mask, e);
                    }
                    once = job.OncePixels > 0 && Detail.Once(TerrainTree.Step(l), tree.Distance(key, eye), job.PixelsPerMetre, job.OncePixels, nd.Once != 0) ? 1 : 0;
                    for (int k = 0; k < nd.PartCount && once != nd.Once && l < job.FarLevel; k++) verifyWrites.Add(WriteKey(new TerrainWrite { Entity = nd.Part(k), Kind = 3, Value = once, Mesh = nd.Dress(k, looks.Pick(false, once != 0, nd.Kind(k))) }));
                }
                verifyNodes[key] = (show ? 1 : 0, cast, stitch, end, once);
            }
        }

        partial void Refilled(int key, UnityEngine.Mesh mesh, int indices)
        {
            if (!VerifyNodes) return;
            uint was = mesh.GetIndexCount(0);
            if (was != 0 && was != indices) verifyRefills++;
            verifyCounts[key] = indices;
        }

        partial void Compare()
        {
            if (!VerifyNodes) return;
            int bad = 0;
            void Miss(string what)
            {
                bad++;
                if (verifyFirst.Length == 0) verifyFirst = $" first: frame {verifyFrames} {what}";
            }
            foreach (var kv in verifyNodes)
            {
                var nd = nodes[kv.Key];
                var x = kv.Value;
                if (nd.Drawn != x.drawn || nd.Cast != x.cast || nd.Stitch != x.stitch || nd.MorphEnd != x.end || nd.Once != x.once)
                    Miss($"node {kv.Key} job {nd.Drawn}/{nd.Cast}/{nd.Stitch}/{nd.MorphEnd}/{nd.Once} old {x.drawn}/{x.cast}/{x.stitch}/{x.end}/{x.once}");
            }
            foreach (var kv in meshes)
                if (verifyCounts.TryGetValue(kv.Key, out int want) && kv.Value.GetIndexCount(0) != want) Miss($"node {kv.Key} draws {kv.Value.GetIndexCount(0)} indices of {want}");
            foreach (var kv in meshes)
            {
                uint sum = 0;
                for (int k = 0; k < TerrainNode.MaxParts; k++)
                {
                    uint count = kv.Value.GetIndexCount(k + 1);
                    sum += count;
                    if (count > 0 != ((nodes[kv.Key].Parts >> k & 1) != 0)) Miss($"node {kv.Key} part {k} holds {count} indices, parts {nodes[kv.Key].Parts}");
                }
                if (sum != kv.Value.GetIndexCount(0)) Miss($"node {kv.Key} parts hold {sum} indices of {kv.Value.GetIndexCount(0)}");
            }
            int walked = 0;
            foreach (int key in drawn)
                if (verifyDrawn.Contains(key)) walked++;
            if (walked != verifyDrawn.Count || drawn.Count != verifyDrawn.Count) Miss($"drawn job {drawn.Count} old {verifyDrawn.Count} shared {walked}");
            var evicts = new HashSet<int>();
            for (int i = 0; i < nodeEvicts.Length; i++) evicts.Add(nodeEvicts[i]);
            if (!evicts.SetEquals(verifyEvicts)) Miss($"evicts job {evicts.Count} old {verifyEvicts.Count}");
            foreach (int s in new[] { TerrainNodesJob.Sunk, TerrainNodesJob.Vertices, TerrainNodesJob.Casting, TerrainNodesJob.CastVertices, TerrainNodesJob.Shadows })
                if (nodeStats[s] != verifyStats[s]) Miss($"stat {s} job {nodeStats[s]} old {verifyStats[s]}");
            for (int l = -1; l < TerrainTree.Levels; l++)
                if (nodeStats[TerrainNodesJob.Levels + l] != verifyStats[TerrainNodesJob.Levels + l]) Miss($"level {l}");
            var hidden = new HashSet<Entity>();
            foreach (int key in verifyEvicts) { var nd = nodes[key]; for (int k = 0; k < nd.PartCount; k++) hidden.Add(nd.Part(k)); hidden.Add(nd.Caster); for (int k = 0; k < TerrainNode.Waters; k++) hidden.Add(nd.Water(k)); }
            var got = new List<string>();
            int hides = 0;
            for (int i = 0; i < nodeWrites.Length; i++)
            {
                var w = nodeWrites[i];
                if (w.Kind == 0 && w.Value.x == 0 && hidden.Contains(w.Entity)) { hides++; continue; }
                got.Add(WriteKey(w));
            }
            if (hides != nodeStats[TerrainNodesJob.Hidden]) Miss($"hidden job {nodeStats[TerrainNodesJob.Hidden]} writes {hides}");
            if (!got.OrderBy(s => s, StringComparer.Ordinal).SequenceEqual(verifyWrites.OrderBy(s => s, StringComparer.Ordinal)))
            {
                string extra = string.Join(" ", got.Except(verifyWrites)), lost = string.Join(" ", verifyWrites.Except(got));
                Miss($"writes job {got.Count} old {verifyWrites.Count} job-only [{extra}] old-only [{lost}]");
            }
            verifyFrames++;
            verifyKeys += verifyNodes.Count + verifyEvicts.Count + verifyDrawn.Count;
            verifyWriteCount += verifyWrites.Count;
            verifyMismatches += bad;
            GameStatus.Lines["terrain~verify"] = $"terrain nodes job verify: {verifyFrames} frames, {verifyKeys} node checks, {verifyWriteCount} writes, {verifyRefills} refills to another index count, {verifyMismatches} mismatches{verifyFirst}";
        }

        bool InTree(int key)
        {
            int parent = tree.Parent(key);
            return parent < 0 || split.Contains(parent);
        }

        int DrawnLevel(float x, float z, int none)
        {
            for (int l = TerrainTree.Root; l >= -1; l--)
            {
                int key = tree.At(x, z, l);
                if (key < 0) return none;
                if (verifyDrawn.Contains(key)) return l;
            }
            return none;
        }

        int StitchMask(int key, int l)
        {
            var c = tree.Cell(key, l);
            float s = TerrainTree.Size(l), x0 = c.x * s, z0 = c.y * s, x1 = x0 + s, z1 = z0 + s, o = 0.5f;
            float xa = x0 + 0.25f * s, xb = x0 + 0.75f * s, za = z0 + 0.25f * s, zb = z0 + 0.75f * s;
            int mask = 0;
            mask |= Edge(x0 - o, za, x0 - o, zb, l, 1);
            mask |= Edge(x1 + o, za, x1 + o, zb, l, 2);
            mask |= Edge(xa, z0 - o, xb, z0 - o, l, 4);
            mask |= Edge(xa, z1 + o, xb, z1 + o, l, 8);
            for (int q = 0; q < 4; q++)
            {
                float xo = (q & 1) == 0 ? x0 - o : x1 + o, xi = (q & 1) == 0 ? x0 + o : x1 - o;
                float zo = (q & 2) == 0 ? z0 - o : z1 + o, zi = (q & 2) == 0 ? z0 + o : z1 - o;
                mask |= Edge(xo, zi, xi, zo, l, 16 << q) | Edge(xo, zo, xo, zo, l, 16 << q);
            }
            return mask;
        }

        int Edge(float xa, float za, float xb, float zb, int l, int bit)
        {
            int a = DrawnLevel(xa, za, l), b = DrawnLevel(xb, zb, l);
            return (a > l || b > l ? bit : 0) | (a < l || b < l ? bit << 8 : 0);
        }

        bool Resolved(MinMaxAABB nb, float3 eye, bool was)
        {
            float dist = math.length(math.max(0, math.max(nb.Min - eye, eye - nb.Max)));
            return ShadowViewSystem.Map.Holds(math.cmax(nb.Max - nb.Min), dist, viewQuality, was);
        }

        static bool CastsNear(MinMaxAABB nb, float3 eye, float reach, float floor, float2 upsun, float tanE)
        {
            float run = (nb.Max.y - math.min(floor, nb.Min.y)) / tanE;
            int steps = (int)math.clamp(math.ceil(run / math.max(math.cmin((nb.Max - nb.Min).xz), 1e-3f)), 1, 16);
            for (int k = 0; k <= steps; k++)
            {
                float2 o = -upsun * run * k / steps;
                float3 shift = new float3(o.x, 0, o.y);
                if (math.length(math.max(0, math.max(nb.Min + shift - eye, eye - nb.Max - shift))) < reach) return true;
            }
            return false;
        }

        static string CheckRockNeed()
        {
            for (int rest = 120; rest <= 200; rest += 10)
                for (float lie = -0.4f; lie <= 0.4f; lie += 0.05f)
                {
                    float need = TerrainMeshJob.RockNeed(1, lie, rest, false), rep = rest * 0.005f;
                    if (lie >= 0 && need > rep + 0.07f) return $"covered ground at rest {rep} and curve {lie} needs up {need} to drop rock";
                    for (float up = need; up <= 1; up += 0.002f)
                        for (float thin = 0.75f; thin <= 1; thin += 0.05f)
                            for (float noise = -1.5f; noise <= 1; noise += 0.25f)
                            {
                                float rests = TerrainLook.CoverSlope * (up - rep) + TerrainLook.CoverLie * lie, held = math.saturate((rests - TerrainLook.CoverHeld) / TerrainLook.CoverFade + 1);
                                float rock = 1 - math.lerp(thin * math.saturate((rests + noise) / 0.6f + 0.5f), 1, held);
                                if (rock > 0.01f) return $"rockless ground at rest {rep}, curve {lie}, up {up}, cover {thin} still draws rock {rock}";
                            }
                }
            return null;
        }

        public static string CheckParts()
        {
            if (CheckRockNeed() is string rock) return rock;
            const int count = 240;
            int size = UnsafeUtility.SizeOf<TerrainPacked>();
            var verts = new NativeList<TerrainVertex>(3 * count, Allocator.TempJob);
            var tris = new NativeList<int>(3 * count, Allocator.TempJob);
            var bounds = new NativeArray<float3>(3, Allocator.TempJob);
            verts.Resize(3 * count, NativeArrayOptions.ClearMemory);
            var raw = verts.AsArray().Reinterpret<byte>(UnsafeUtility.SizeOf<TerrainVertex>());
            var want = new int[count];
            for (int t = 0; t < count; t++)
            {
                bool clear = t % 3 == 0, road = t % 5 < 2;
                want[t] = clear ? 2 : road ? 0 : 1;
                for (int k = 0; k < 3; k++)
                {
                    raw.ReinterpretStore((3 * t + k) * size, new TerrainPacked { Cover = new half4(new float4(0, road && k == t % 3 ? -1.5f : 0, 0, 0)) });
                    tris.Add(3 * t + k | (clear && k == 0 ? TerrainPartJob.NoRock : 0));
                }
            }
            new TerrainPartJob { Verts = verts, Tris = tris, Bounds = bounds }.Run();
            var seen = new int[count];
            string fault = tris.Length != 3 * count || math.csum(bounds[2]) != 3 * count ? $"parts hold {bounds[2]} of {tris.Length} indices, {3 * count} expected" : null;
            for (int at = 0; fault == null && at < tris.Length; at += 3)
            {
                int t = tris[at] / 3, part = at < bounds[2].x ? 0 : at < bounds[2].x + bounds[2].y ? 1 : 2;
                if (t < 0 || t >= count || tris[at] != 3 * t || tris[at + 1] != 3 * t + 1 || tris[at + 2] != 3 * t + 2) fault = $"indices {tris[at]} {tris[at + 1]} {tris[at + 2]} are no triangle";
                else if (seen[t]++ != 0 || part != want[t]) fault = $"triangle {t} in part {part}, {want[t]} expected, drawn {seen[t]} times";
            }
            verts.Dispose();
            tris.Dispose();
            bounds.Dispose();
            return fault;
        }

        public static string CheckLevels()
        {
            const int side = 1 << TerrainTree.Root, from = 116, to = 140;
            var dim = new NativeArray<int>(TerrainTree.Levels, Allocator.Temp);
            var offset = new NativeArray<int>(TerrainTree.Levels + 1, Allocator.Temp);
            for (int l = 0; l < TerrainTree.Levels; l++)
            {
                dim[l] = side >> l;
                offset[l + 1] = offset[l] + dim[l] * dim[l];
            }
            var marks = new NativeHashSet<int>(1024, Allocator.Temp);
            var planes = new NativeArray<float4>(1, Allocator.Temp);
            var flat = new TerrainTree { Offset = offset, Dim = dim, Range = new NativeArray<float2>(offset[TerrainTree.Levels], Allocator.Temp), Fine = marks, Top = side * TerrainTree.Size(0), Deep = -1 };
            float allowed = new TerrainViewDef().Allowed(Detail.ReferencePixelsPerMetre, 1), reach = TerrainTree.Step(0) / allowed, size = TerrainTree.Size(0), mid = side / 2 * size;
            float3 far = new float3(from * size - 1.2f * reach, 2, mid), near = new float3(mid + 8, 2, mid - 16);
            int[] Levels(float3 eye)
            {
                planes[0] = new float4(1, 0, 0, -eye.x);
                var leaves = new NativeList<TerrainLeaf>(4096, Allocator.Temp);
                new TerrainSelectJob { Tree = flat, Split = new NativeHashSet<int>(4096, Allocator.Temp), Leaves = leaves, Eye = eye, Allowed = allowed, Planes = planes }.Execute();
                var map = new int[side * side];
                foreach (var leaf in leaves)
                {
                    int l = flat.Level(leaf.Key), n = 1 << math.max(l, 0);
                    var c = flat.Cell(leaf.Key, l) * n;
                    for (int k = 0; k < n * n; k++) map[(c.y + k / n) * side + c.x + k % n] = l;
                }
                return map;
            }
            var unmarked = Levels(far);
            for (int z = from; z < to; z++)
                for (int x = from; x < to; x++) marks.Add(flat.Key(0, x, z));
            foreach (var eye in new[] { far, near })
            {
                var map = Levels(eye);
                string at = eye.x == far.x ? "far eye" : "near eye";
                for (int k = 0; k < map.Length; k++)
                {
                    int x = k % side, z = k / side;
                    bool fine = marks.Contains(k) && flat.Distance(k, eye) < reach;
                    if (fine != map[k] < 0) return $"{at}: node {x},{z} at level {map[k]}";
                    if (eye.x == far.x && map[k] != unmarked[k]) return $"{at}: a mark moves node {x},{z} from level {unmarked[k]} to {map[k]}";
                    for (int q = 0; q < 4; q++)
                    {
                        int nx = x + (q < 3 ? q - 1 : 1), nz = z + (q < 3 ? 1 : 0);
                        if (nx < 0 || nx >= side || nz >= side) continue;
                        if (math.abs(map[k] - map[nz * side + nx]) > 1) return $"{at}: node {x},{z} at level {map[k]} beside {nx},{nz} at level {map[nz * side + nx]}";
                    }
                }
            }
            return null;
        }
    }
}
#endif
