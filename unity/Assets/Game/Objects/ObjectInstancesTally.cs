#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections.Generic;
using System.Linq;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine.Rendering;

namespace Stabby.Game
{
    public sealed unsafe partial class ObjectInstances
    {
        public static bool Tallying;
        public const int TallySplits = 4;
        NativeArray<int> tally;
        NativeArray<float> tallyLeast, tallyDisc;
        NativeArray<int> tallyRuns;

        partial void Tally(ref JobHandle h, NativeArray<byte> vis, NativeArray<byte> any, uint layers, bool light, in LODParameters lod)
        {
            if (!Tallying) return;
            if (!tally.IsCreated)
            {
                tally = new NativeArray<int>(2 * spans * Masks, Allocator.Persistent);
                tallyLeast = new NativeArray<float>(2 * spans, Allocator.Persistent);
                tallyDisc = new NativeArray<float>(spans, Allocator.Persistent);
                tallyRuns = new NativeArray<int>(2, Allocator.Persistent);
            }
            h = new TallyJob
            {
                Vis = vis, Any = any, PubCmd = pubCmd, SpanGroup = spanGroup, Sphere = pubSphere, Spans = spans, Pass = light ? 1 : 0, Own = light && CastTiers,
                AllowFlat = (layers & 1u) != 0, AllowFoliage = (layers & (1u << ObjectViewSystem.FoliageLayer)) != 0, Tally = tally, Least = tallyLeast, Runs = tallyRuns, Disc = tallyDisc,
                Eye = lod.cameraPosition, Ppm = 0.5f * lod.cameraPixelHeight / math.tan(math.radians(0.5f * lod.fieldOfView)),
            }.Schedule(JobHandle.CombineDependencies(h, cullDeps));
        }

        partial void DropTally()
        {
            if (!tally.IsCreated) return;
            tally.Dispose();
            tallyLeast.Dispose();
            tallyDisc.Dispose();
            tallyRuns.Dispose();
        }

        public void TakeTally(List<(int span, bool light, int mask, int count, float least, float disc)> into)
        {
            into.Clear();
            if (!tally.IsCreated) return;
            JobPoll.Teardown(cullDeps);
            for (int i = 0; i < tally.Length; i++)
                if (tally[i] > 0)
                    into.Add((i / Masks % spans, i / Masks >= spans, i % Masks, tally[i] / Math.Max(tallyRuns[i / Masks / spans], 1), tallyLeast[i / Masks], i / Masks < spans ? tallyDisc[i / Masks] / Math.Max(tallyRuns[0], 1) : 0));
            UnsafeUtility.MemClear(tally.GetUnsafePtr(), (long)tally.Length * sizeof(int));
            UnsafeUtility.MemClear(tallyLeast.GetUnsafePtr(), (long)tallyLeast.Length * sizeof(float));
            UnsafeUtility.MemClear(tallyDisc.GetUnsafePtr(), (long)tallyDisc.Length * sizeof(float));
            UnsafeUtility.MemClear(tallyRuns.GetUnsafePtr(), (long)tallyRuns.Length * sizeof(int));
        }

        public struct Part
        {
            public int Slot, Def, Span;
            public byte Group, Mat;
            public float3 Pos;
            public float4 Sphere, Fade;
        }

        public void TakeParts(UnityEngine.Plane[] planes, bool foliage, List<Part> into)
        {
            into.Clear();
            JobPoll.Teardown(JobHandle.CombineDependencies(cullDeps, chain));
            for (int s = 0; s < pubPages * Page; s++)
            {
                if ((pubCmd[s] & SpanMask) == 0) continue;
                Drawn(pubCmd[s], 1, false, out int span, out _);
                if (!foliage && (spanGroup[span] & 2) != 0) continue;
                var at = pubSphere[s];
                bool inside = true;
                foreach (var p in planes) inside &= math.dot(p.normal, at.xyz) + p.distance >= -at.w;
                if (inside) into.Add(new Part { Slot = s, Def = slots[s].Def, Span = span, Group = spanGroup[span], Mat = spanMat[span], Pos = new float3(o2w[s * 12 + 9], o2w[s * 12 + 10], o2w[s * 12 + 11]), Sphere = at, Fade = new float4(fade[4 * s], fade[4 * s + 1], fade[4 * s + 2], fade[4 * s + 3]) });
            }
        }

        [BurstCompile]
        struct TallyJob : IJob
        {
            [ReadOnly] public NativeArray<byte> Vis, Any, SpanGroup;
            [ReadOnly] public NativeArray<int> PubCmd;
            [ReadOnly] public NativeArray<float4> Sphere;
            public int Spans, Pass;
            public bool AllowFlat, AllowFoliage, Own;
            public NativeArray<int> Tally, Runs;
            public NativeArray<float> Least, Disc;
            public float3 Eye;
            public float Ppm;

            public void Execute()
            {
                Runs[Pass]++;
                for (int s = 0; s < Vis.Length; s++)
                {
                    if (Any[s / Page] == 0 || Vis[s] == 0) continue;
                    for (int left = Vis[s]; left != 0;)
                    {
                        int mask = Drawn(PubCmd[s], left, Own, out int span, out _);
                        left &= ~mask;
                        if ((SpanGroup[span] & 2) != 0 ? !AllowFoliage : !AllowFlat) break;
                        Tally[(Pass * Spans + span) * Masks + mask]++;
                        float least = Least[Pass * Spans + span], size = 2 * Sphere[s].w;
                        Least[Pass * Spans + span] = least == 0 ? size : Math.Min(least, size);
                        float px = size * Ppm / math.max(math.distance(Eye, Sphere[s].xyz), 1f);
                        if (Pass == 0) Disc[span] += 0.25f * math.PI * px * px;
                    }
                }
            }
        }
    }

    public partial class ObjectViewSystem
    {
        static readonly string[] TierNames = { "near", "mid", "far", "impostor", "blend" };

        struct TallyRow
        {
            public string Kind;
            public int Tier, Count;
            public long Vertices, Triangles;
            public float Least, Disc;
        }

        static string Sum(IEnumerable<TallyRow> rows) => $"{rows.Sum(r => (long)r.Count)} parts {rows.Sum(r => r.Vertices) / 1000} kv {rows.Sum(r => r.Triangles) / 1000} kt";

        string[] MeshNames()
        {
            var names = new string[meshes.Length / Stride];
            for (int d = 0; d < lib.Objects.Count; d++)
                for (int p = 0; p < lib.Objects[d].Meshes; p++)
                    for (int v = 0; v < lib.Objects[d].Variants; v++) names[meshBase[d][p] + v] = lib.Objects[d].Id + (p < lib.Objects[d].Parts.Count ? "/" + p : "/lining");
            return names;
        }

        public List<(string name, UnityEngine.Mesh mesh, ObjectInstances.Part part)> DrawnParts(UnityEngine.Plane[] planes, bool foliage)
        {
            var parts = new List<ObjectInstances.Part>();
            instances?.TakeParts(planes, foliage, parts);
            var names = MeshNames();
            return parts.ConvertAll(p => (names[p.Span / Stride] + " " + TierNames[p.Span % Stride], meshes[p.Span], p));
        }

        public void DrawTally(string head, List<string> lines)
        {
            if (instances == null) return;
            var drawn = new List<(int span, bool light, int mask, int count, float least, float disc)>();
            instances.TakeTally(drawn);
            var names = MeshNames();
            List<TallyRow> Rows(Func<(int span, bool light, int mask, int count, float least, float disc), bool> keep) =>
                drawn.Where(keep).Select(t => new TallyRow
                {
                    Kind = names[t.span / Stride], Tier = t.span % Stride, Count = t.count, Vertices = (long)t.count * meshes[t.span].vertexCount,
                    Triangles = t.count * (long)meshes[t.span].GetIndexCount(0) / 3, Least = t.least, Disc = t.disc,
                }).ToList();
            void Pass(string name, List<TallyRow> rows)
            {
                if (rows.Count == 0) { lines.Add($"tally {head} {name}: nothing"); return; }
                lines.Add($"tally {head} {name}: {rows.Count} draws, {Sum(rows)}, smallest {rows.Min(r => r.Least):F2} m; " + string.Join(", ", rows.GroupBy(r => r.Tier).OrderBy(g => g.Key).Select(g => TierNames[g.Key] + " " + Sum(g))));
                double all = Math.Max(rows.Sum(r => r.Vertices), 1);
                var top = rows.GroupBy(r => (r.Kind, r.Tier)).OrderByDescending(g => g.Sum(r => r.Vertices)).Take(10).ToList();
                lines.Add($"tally {head} {name} top 10 hold {top.Sum(g => g.Sum(r => r.Vertices)) / all:P0}: " + string.Join("; ", top.Select(g =>
                    $"{g.Key.Kind} {TierNames[g.Key.Tier]} {g.Sum(r => r.Count)} x {g.Sum(r => r.Vertices) / Math.Max(g.Sum(r => r.Count), 1)} v = {g.Sum(r => r.Vertices) / all:P0}" + (g.Sum(r => r.Disc) > 0 ? $" over {g.Sum(r => r.Disc) / g.Sum(r => r.Count):F0} px" : ""))));
            }
            var map = ShadowViewSystem.Map;
            lines.Add($"tally {head} map: cascade ends {map.Far0:F0} {map.Far1:F0} m, texels {map.Texel0:F3} {map.Texel1:F3} m");
            Pass("camera", Rows(t => !t.light));
            for (int k = 0; k < ObjectInstances.TallySplits; k++) Pass("cascade" + k, Rows(t => t.light && (t.mask >> k & 1) != 0));
            lines.Add($"tally {head} in two or more cascades: {Sum(Rows(t => t.light && (t.mask & (t.mask - 1)) != 0))}");
        }
    }
}
#endif
