using System.Collections.Generic;
using Stabby.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Entities;
using Unity.Jobs;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using Stopwatch = System.Diagnostics.Stopwatch;

namespace Stabby.Game
{
    public struct CaveVoxel
    {
        public byte Dark, Day;
    }

    public static class CaveDark
    {
        public const float SkyReach = 1.4f, RoofDark = 0.8f, RoofDepthM = 16f;

        public static void Add(in FeatureEdit e, float2 light, float3 p, ref float inside, ref float lit)
        {
            float3 a = new float3(e.Ax, e.Ay, e.Az), ab = new float3(e.Bx, e.By, e.Bz) - a, ap = p - a;
            float ll = math.dot(ab, ab), t = ll > 0 ? math.saturate(math.dot(ap, ab) / ll) : 0;
            float d = (e.VaultCarve ? e.SlabGap(p.x, p.y, p.z) : math.length(ap - t * ab)) / e.R;
            if (d >= SkyReach) return;
            inside = math.max(inside, 1 - math.smoothstep(1f, SkyReach, d));
            lit = math.max(lit, math.exp(-math.lerp(light.x, light.y, t) / CaveLight.Fall(e)));
        }

        public static float Of(float inside, float lit, float cover) => inside * math.smoothstep(0.5f, 3f, cover) * (1 - lit);

        public static float Under(in Roof r, float x, float z)
        {
            if (r.Round) return 0;
            float dx = x - r.X, dz = z - r.Z, e = math.min(r.Hx - math.abs(dx * r.Cos + dz * r.Sin), r.Hz - math.abs(dz * r.Cos - dx * r.Sin));
            return RoofDark * math.smoothstep(0.3f, 1.1f, e) * math.smoothstep(1f, 2f, math.min(r.Hx, r.Hz));
        }

        public static float Below(in Roof r, float y) => y < r.Y - RoofDepthM ? 0 : 1 - math.smoothstep(r.Y + 0.4f, r.Y + 1.4f, y);

        public static float At(EditGrid edits, BlobAssetReference<GroundData> light, float ground, List<Roof> roofs, float3 p)
        {
            ref var reach = ref light.Value.CaveLight;
            var cell = edits.Cell(p.x, p.z);
            float dark = 0, cover = ground - p.y, inside = 0, sky = 0;
            bool covered = false, lit = false;
            for (int k = 0; k < cell.N; k++)
            {
                ref var e = ref cell.Items[cell.Ids[cell.Start + k]];
                lit |= CaveLight.Lit(e);
                covered |= p.x >= e.MinX && p.x <= e.MaxX && p.z >= e.MinZ && p.z <= e.MaxZ;
            }
            if (covered && lit && cover > 0.5f)
            {
                for (int k = 0; k < cell.N; k++)
                {
                    int f = cell.Ids[cell.Start + k];
                    if (CaveLight.Lit(cell.Items[f])) Add(cell.Items[f], reach[f], p, ref inside, ref sky);
                }
                dark = Of(inside, sky, cover);
            }
            for (int k = 0; k < roofs.Count; k++) dark = math.max(dark, Under(roofs[k], p.x, p.z) * Below(roofs[k], p.y));
            return dark;
        }
    }

    [WorldSystemFilter(WorldSystemFilterFlags.ClientSimulation)]
    [UpdateInGroup(typeof(PresentationSystemGroup))]
    public partial class CaveDarkSystem : SystemBase
    {
        public const int Across = 128, Tall = 64;
        public const float TexelM = 1f, MoveM = 16f;
        static readonly int VolumeId = Shader.PropertyToID("_StabbyCaveDark"), MinId = Shader.PropertyToID("_StabbyCaveDarkMin"), InvId = Shader.PropertyToID("_StabbyCaveDarkInv");

        Texture3D texture;
        NativeArray<CaveVoxel> voxels;
        RoofSource roofs;
        JobHandle job;
        bool running;
        int builds, held;
        readonly Stopwatch clock = new Stopwatch();
        float3 pending, center = float.MaxValue;

        protected override void OnCreate() => RequireForUpdate<Ground>();

        protected override void OnDestroy()
        {
            job.Complete();
            Shader.SetGlobalVector(MinId, Vector4.zero);
            if (voxels.IsCreated) voxels.Dispose();
            roofs?.Dispose();
            if (texture != null) Object.Destroy(texture);
        }

        protected override void OnUpdate()
        {
            if (running)
            {
                if (!job.IsCompleted) return;
                job.Complete();
                running = false;
                if (texture == null)
                {
                    texture = new Texture3D(Across, Tall, Across, GraphicsFormat.R8G8_UNorm, TextureCreationFlags.None) { name = "CaveDark", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                    Shader.SetGlobalTexture(VolumeId, texture);
                }
                texture.SetPixelData(voxels, 0);
                texture.Apply(false, false);
                Shader.SetGlobalVector(MinId, new Vector4(pending.x, pending.y, pending.z, 1));
                Shader.SetGlobalVector(InvId, new Vector4(1f / (Across * TexelM), 1f / (Tall * TexelM), 1f / (Across * TexelM), 0));
                GameStatus.Lines[World.Name + "~cavedark"] = $"{World.Name}: cave dark build {++builds}: {Across}x{Tall}x{Across} m around {center.x:F0},{center.y:F0},{center.z:F0} in {clock.Elapsed.TotalMilliseconds:F1} ms";
                return;
            }
            var cam = Camera.main;
            if (cam == null) return;
            float3 p = cam.transform.position, d = math.abs(p - center);
            if (builds > 0 && SystemAPI.TryGetSingletonRW<LightBudgetState>(out var budget)) budget.ValueRW.ViewerDark = DarkAt(p);
            bool moved = d.x >= MoveM || d.z >= MoveM || d.y >= 0.5f * MoveM;
            if (!moved && roofs.Near(World, pending.xz - ShelterSystem.RoofReachM, pending.xz + Across * TexelM + ShelterSystem.RoofReachM) == held) return;
            if (moved) center = p;
            if (!voxels.IsCreated)
            {
                voxels = new NativeArray<CaveVoxel>(Across * Tall * Across, Allocator.Persistent);
                roofs = new RoofSource();
            }
            pending = math.floor((center - 0.5f * TexelM * new float3(Across, Tall, Across)) / TexelM) * TexelM;
            var gather = roofs.Gather(World, pending.xz - ShelterSystem.RoofReachM, pending.xz + Across * TexelM + ShelterSystem.RoofReachM, default);
            held = roofs.Held;
            job = new CaveDarkJob { Ground = SystemAPI.GetSingleton<Ground>(), Min = pending, Roofs = roofs.Roofs.AsDeferredJobArray(), Voxels = voxels }.Schedule(Across * Across, 16, gather);
            job = roofs.Light(pending, voxels, job);
            clock.Restart();
            running = true;
        }

        float DarkAt(float3 p)
        {
            var lo = (int3)math.floor((p - pending) / TexelM - 0.5f);
            int dark = 0;
            for (int k = 0; k < 8; k++)
            {
                var v = lo + new int3(k & 1, k >> 1 & 1, k >> 2);
                if (math.all(v >= 0) && math.all(v < new int3(Across, Tall, Across))) dark = math.max(dark, voxels[v.x + Across * (v.y + Tall * v.z)].Dark);
            }
            return dark / 255f;
        }
    }

    [BurstCompile]
    struct CaveDarkJob : IJobParallelFor
    {
        public Ground Ground;
        public float3 Min;
        [ReadOnly] public NativeArray<Roof> Roofs;
        [NativeDisableParallelForRestriction] public NativeArray<CaveVoxel> Voxels;

        public void Execute(int c)
        {
            const int n = CaveDarkSystem.Across, tall = CaveDarkSystem.Tall;
            const float texel = CaveDarkSystem.TexelM;
            int i = c % n, k = c / n, at = i + n * tall * k;
            for (int j = 0; j < tall; j++) Voxels[at + n * j] = default;
            ref var g = ref Ground.Blob.Value;
            float x = Min.x + (i + 0.5f) * texel, z = Min.z + (k + 0.5f) * texel;
            int cell = EditGrid.CellOf(z, g.EditAcross) * g.EditAcross + EditGrid.CellOf(x, g.EditAcross);
            int s0 = g.EditStart[cell], s1 = g.EditStart[cell + 1];
            bool covered = false, lit = false;
            for (int s = s0; s < s1; s++)
            {
                var e = g.Edits[g.EditItems[s]];
                lit |= CaveLight.Lit(e);
                covered |= x >= e.MinX && x <= e.MaxX && z >= e.MinZ && z <= e.MaxZ;
            }
            if (covered && lit)
            {
                float h = Ground.Surface(math.clamp(x, 0, g.Top), math.clamp(z, 0, g.Top));
                for (int j = 0; j < tall; j++)
                {
                    float y = Min.y + (j + 0.5f) * texel, cover = h - y;
                    if (cover <= 0.5f) break;
                    float inside = 0, sky = 0;
                    var p = new float3(x, y, z);
                    for (int s = s0; s < s1; s++)
                    {
                        int f = g.EditItems[s];
                        var e = g.Edits[f];
                        if (CaveLight.Lit(e)) CaveDark.Add(e, g.CaveLight[f], p, ref inside, ref sky);
                    }
                    Voxels[at + n * j] = new CaveVoxel { Dark = (byte)math.round(255f * CaveDark.Of(inside, sky, cover)) };
                }
            }
            for (int r = 0; r < Roofs.Length; r++)
            {
                var roof = Roofs[r];
                float under = CaveDark.Under(roof, x, z);
                if (under <= 0) continue;
                int j0 = math.max(0, (int)math.floor((roof.Y - CaveDark.RoofDepthM - Min.y) / texel)), j1 = math.min(tall - 1, (int)math.ceil((roof.Y + 1.4f - Min.y) / texel));
                for (int j = j0; j <= j1; j++)
                {
                    float y = Min.y + (j + 0.5f) * texel;
                    byte v = (byte)math.round(255f * under * CaveDark.Below(roof, y));
                    if (v > Voxels[at + n * j].Dark) Voxels[at + n * j] = new CaveVoxel { Dark = v };
                }
            }
        }
    }
}
