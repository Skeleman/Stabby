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
        NativeArray<int> starts;
        System.Threading.Tasks.Task<RoofTemplate[]> build;
        int[] buildStarts;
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

        void Near(Unity.Entities.World world, float2 min, float2 max)
        {
            near.Clear();
            objects ??= world.GetExistingSystemManaged<ObjectColumnsSystem>();
            var field = objects?.Field;
            if (field == null) return;
            if (!templates.IsCreated)
            {
                if (build == null)
                {
                    var defs = objects.Library.Objects;
                    build = System.Threading.Tasks.Task.Run(() => Shelter.Templates(defs, out buildStarts));
                }
                else if (build.IsCompletedSuccessfully)
                {
                    templates = new NativeArray<RoofTemplate>(build.Result, Allocator.Persistent);
                    starts = new NativeArray<int>(buildStarts, Allocator.Persistent);
                }
            }
            int across = field.ChunksAcross;
            float size = field.ChunkMeters;
            int2 lo = (int2)math.floor(min / size), hi = (int2)math.floor(max / size);
            for (int cz = math.max(0, lo.y); cz <= math.min(across - 1, hi.y); cz++)
                for (int cx = math.max(0, lo.x); cx <= math.min(across - 1, hi.x); cx++)
                    if (objects.Objects(cx + cz * across, out var list)) near.Add(list);
        }

        public void Dispose()
        {
            Owned.Release(build, _ => { });
            if (templates.IsCreated) templates.Dispose();
            if (starts.IsCreated) starts.Dispose();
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

    struct RoofSpan : IRoofList
    {
        public NativeArray<Roof> Items;
        public int Count => Items.Length;
        public Roof this[int k] => Items[k];
    }
}
