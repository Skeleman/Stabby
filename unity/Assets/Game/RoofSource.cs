using Stabby.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Unity.Mathematics;

namespace Stabby.Game
{
    public sealed class RoofSource : System.IDisposable
    {
        NativeArray<RoofTemplate> templates;
        NativeArray<int> starts, roomStarts;
        NativeArray<RoomLight> rooms;
        NativeArray<RoomOpening> openings;
        NativeList<UnsafeList<ObjectInstance>> near = new NativeList<UnsafeList<ObjectInstance>>(4, Allocator.Persistent);
        ObjectColumnsSystem objects;
        public NativeList<Roof> Roofs = new NativeList<Roof>(256, Allocator.Persistent);

        public JobHandle Gather(Unity.Entities.World world, float2 min, float2 max, JobHandle dep)
        {
            Near(world, min, max);
            if (!templates.IsCreated)
            {
                Roofs.Clear();
                return dep;
            }
            return new RoofGatherJob { Lists = near, Templates = templates, Starts = starts, Min = min, Max = max, Roofs = Roofs }.Schedule(dep);
        }

        public JobHandle Light(float3 min, NativeArray<CaveVoxel> voxels, JobHandle dep)
        {
            if (!templates.IsCreated) return dep;
            if (!rooms.IsCreated)
            {
                rooms = new NativeArray<RoomLight>(Daylight.Templates(objects.Library.Objects, objects.Field.Shapes, out var first, out var open), Allocator.Persistent);
                openings = new NativeArray<RoomOpening>(open, Allocator.Persistent);
                roomStarts = new NativeArray<int>(first, Allocator.Persistent);
            }
            return new RoomLightJob { Lists = near, Starts = starts, RoomStarts = roomStarts, Rooms = rooms, Openings = openings, Min = min, Voxels = voxels }.Schedule(dep);
        }

        public int Held => near.Length;

        public int Near(Unity.Entities.World world, float2 min, float2 max)
        {
            near.Clear();
            objects ??= world.GetExistingSystemManaged<ObjectColumnsSystem>();
            var field = objects?.Field;
            if (field == null) return 0;
            if (!templates.IsCreated)
            {
                templates = new NativeArray<RoofTemplate>(Shelter.Templates(objects.Library.Objects, field.Shapes.Roofs, out var first), Allocator.Persistent);
                starts = new NativeArray<int>(first, Allocator.Persistent);
            }
            int across = field.ChunksAcross;
            float size = field.ChunkMeters;
            int2 lo = (int2)math.floor(min / size), hi = (int2)math.floor(max / size);
            for (int cz = math.max(0, lo.y); cz <= math.min(across - 1, hi.y); cz++)
                for (int cx = math.max(0, lo.x); cx <= math.min(across - 1, hi.x); cx++)
                    if (objects.Objects(cx + cz * across, out var list)) near.Add(list);
            return near.Length;
        }

        public void Dispose()
        {
            if (templates.IsCreated) templates.Dispose();
            if (starts.IsCreated) starts.Dispose();
            if (roomStarts.IsCreated) roomStarts.Dispose();
            if (rooms.IsCreated) rooms.Dispose();
            if (openings.IsCreated) openings.Dispose();
            if (Roofs.IsCreated) Roofs.Dispose();
            if (near.IsCreated) near.Dispose();
        }
    }

    [BurstCompile]
    struct RoofGatherJob : IJob
    {
        [ReadOnly] public NativeList<UnsafeList<ObjectInstance>> Lists;
        [ReadOnly] public NativeArray<RoofTemplate> Templates;
        [ReadOnly] public NativeArray<int> Starts;
        public float2 Min, Max;
        public NativeList<Roof> Roofs;

        public void Execute()
        {
            Roofs.Clear();
            for (int l = 0; l < Lists.Length; l++)
            {
                var list = Lists[l];
                for (int k = 0; k < list.Length; k++)
                {
                    var o = list[k];
                    if (o.Def < 0 || o.Def >= Starts.Length - 1 || o.X < Min.x || o.X > Max.x || o.Z < Min.y || o.Z > Max.y) continue;
                    int a = Starts[o.Def], n = Starts[o.Def + 1] - a;
                    var t = Templates[a + math.clamp(o.Variant, 0, n - 1)];
                    if (t.Valid) Roofs.Add(Shelter.Place(t, o));
                }
            }
        }
    }

    [BurstCompile]
    struct RoomLightJob : IJob
    {
        [ReadOnly] public NativeList<UnsafeList<ObjectInstance>> Lists;
        [ReadOnly] public NativeArray<int> Starts, RoomStarts;
        [ReadOnly] public NativeArray<RoomLight> Rooms;
        [ReadOnly] public NativeArray<RoomOpening> Openings;
        public float3 Min;
        public NativeArray<CaveVoxel> Voxels;

        public void Execute()
        {
            for (int l = 0; l < Lists.Length; l++)
            {
                var list = Lists[l];
                for (int k = 0; k < list.Length; k++)
                {
                    var o = list[k];
                    if (o.Def < 0 || o.Def >= Starts.Length - 1) continue;
                    int a = Starts[o.Def], at = a + math.clamp(o.Variant, 0, Starts[o.Def + 1] - a - 1);
                    for (int r = RoomStarts[at]; r < RoomStarts[at + 1]; r++) Fill(Daylight.Place(Rooms[r], o));
                }
            }
        }

        void Fill(in RoomLight r)
        {
            const float texel = CaveDarkSystem.TexelM;
            int3 size = new int3(CaveDarkSystem.Across, CaveDarkSystem.Tall, CaveDarkSystem.Across);
            float hx = r.Scale * (r.Hx * math.abs(r.Cos) + r.Hz * math.abs(r.Sin)), hz = r.Scale * (r.Hx * math.abs(r.Sin) + r.Hz * math.abs(r.Cos));
            float3 c = new float3(r.X, r.Y, r.Z) - Min, h = new float3(hx, r.Scale * r.Hy, hz) + new float3(0, Daylight.UpM, 0);
            int3 lo = math.max(0, (int3)math.ceil((c - h) / texel - 0.5f)), hi = math.min(size - 1, (int3)math.floor((c + h) / texel - 0.5f));
            for (int k = lo.z; k <= hi.z; k++)
                for (int j = lo.y; j <= hi.y; j++)
                    for (int i = lo.x; i <= hi.x; i++)
                    {
                        float3 p = Min + (new float3(i, j, k) + 0.5f) * texel;
                        r.Into(p.x, p.y, p.z, out float u, out float v, out float w);
                        if (math.abs(u) > r.Hx || math.abs(w) > r.Hz) continue;
                        u = math.clamp(u, -r.Hx, r.Hx);
                        v = math.clamp(v, -r.Hy, r.Hy);
                        w = math.clamp(w, -r.Hz, r.Hz);
                        float day = Daylight.Base(r);
                        for (int q = r.First; q < r.First + r.Count; q++) day += Daylight.From(Openings[q], u, v, w);
                        byte b = (byte)math.round(255f * math.min(1f, day));
                        int at = i + size.x * (j + size.y * k);
                        var voxel = Voxels[at];
                        if (b <= voxel.Day) continue;
                        voxel.Day = b;
                        Voxels[at] = voxel;
                    }
        }
    }

    struct RoofSpan : IRoofList
    {
        public NativeArray<Roof> Items;
        public int Count => Items.Length;
        public Roof this[int k] => Items[k];
    }
}
