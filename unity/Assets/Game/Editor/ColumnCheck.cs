using System;
using System.Collections.Generic;
using Stabby.World;
using Unity.Burst;
using Unity.Collections;
using Unity.Collections.LowLevel.Unsafe;
using Unity.Jobs;
using Debug = UnityEngine.Debug;

namespace Stabby.Game.Editor
{
    static class ColumnCheck
    {
        const int Variants = 4;

        [BurstCompile(FloatMode = FloatMode.Strict, CompileSynchronously = true)]
        struct Job : IJob
        {
            public RegionBakeJob Bake;
            public NativeReference<bool> Burst;

            public void Execute()
            {
                bool burst = true;
                Managed(ref burst);
                Burst.Value = burst;
                Bake.Execute();
            }

            [BurstDiscard]
            static void Managed(ref bool burst) => burst = false;
        }

        static ObjectLibrary EveryShape()
        {
            var lib = new ObjectLibrary();
            for (int shape = 0; shape < ObjectPart.Shapes; shape++) Add(ObjectPart.ShapeNames[shape], shape, ObjectPart.EndsAuto);
            Add("rooted-log", ObjectPart.Log, ObjectPart.EndsRooted);
            return lib;

            void Add(string id, int shape, int ends) => lib.Objects.Add(new ObjectDef
            {
                Id = id, Kind = ObjectLibrary.Structure, Variants = Variants,
                Parts = { new ObjectPart { Id = "body", Shape = shape, Ends = ends, Solid = 1, OffsetX = 0.3f, OffsetY = 0.2f, OffsetZ = -0.4f, ScaleX = 2.3f, ScaleY = 1.4f, ScaleZ = 0.9f } },
            });
        }

        static List<ObjectInstance> Poses(int def)
        {
            var list = new List<ObjectInstance>();
            for (int v = 0; v < Variants; v++)
                for (int pose = 0; pose < 3; pose++)
                {
                    var o = new ObjectInstance { Def = def, Variant = v, Id = (ulong)(v * 3 + pose + 1), X = 100.7f + 23.1f * v, Y = 12.3f + pose, Z = 210.9f + 31.7f * pose, Size = 1.1f + 0.3f * v };
                    if (pose == 0) { o.Qy = 0.6f; o.Qw = 0.8f; }
                    else if (pose == 1) { o.Qx = 0.2f; o.Qy = 0.4f; o.Qz = 0.4f; o.Qw = 0.8f; }
                    else { o.Qx = 0.96f; o.Qz = 0.28f; }
                    list.Add(o);
                }
            return list;
        }

        public static void Run()
        {
            var lib = EveryShape();
            var shapes = PartShapes.Of(lib);
            var table = ColumnShapes.Of(lib, shapes);
            var wrong = new List<string>();
            int total = 0;
            bool burst = true;
            try
            {
                for (int d = 0; d < lib.Objects.Count; d++)
                {
                    var poses = Poses(d);
                    var columns = new List<ObjectColumn>();
                    var owners = new List<ulong>();
                    foreach (var o in poses)
                    {
                        ObjectField.AddColumns(lib, shapes, o, columns);
                        while (owners.Count < columns.Count) owners.Add(o.Id);
                    }
                    total += columns.Count;
                    bool same = Baked(table, poses, ColumnRegion.Of(0, columns, owners), ref burst);
                    if (!same || columns.Count == 0 && shapes.Columns[d][0] == null) wrong.Add(lib.Objects[d].Id);
                }
            }
            finally { table.Dispose(); }
            if (!burst) Debug.LogError("Stabby column error the comparison did not run in Burst");
            if (wrong.Count > 0) Debug.LogError($"Stabby column error Burst and managed columns differ or are missing: {string.Join(", ", wrong)}");
            Debug.Log($"Stabby check: columns of {lib.Objects.Count} shapes compared, {total} columns, {wrong.Count} wrong");
        }

        static bool Baked(ColumnShapes table, List<ObjectInstance> poses, ColumnRegion managed, ref bool burst)
        {
            var objects = new UnsafeList<ObjectInstance>(poses.Count, Allocator.TempJob);
            foreach (var o in poses) objects.Add(o);
            using var ran = new NativeReference<bool>(Allocator.TempJob);
            using var made = new NativeReference<RegionColumns>(Allocator.TempJob);
            new Job { Bake = new RegionBakeJob { Shapes = table, Objects = objects, Out = made }, Burst = ran }.Schedule().Complete();
            burst &= ran.Value;
            var baked = made.Value;
            bool same = baked.Same(managed);
            baked.Dispose();
            objects.Dispose();
            return same;
        }
    }
}
