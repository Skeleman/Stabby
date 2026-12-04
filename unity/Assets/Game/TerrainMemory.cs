using System.Collections.Generic;
using Unity.Collections.LowLevel.Unsafe;
using UnityEngine;

namespace Stabby.Game
{
    public partial class TerrainViewSystem
    {
        static long MeshGpuBytes(Mesh m, Dictionary<Mesh, MeshGpu> known)
        {
            if (m == null) return 0;
            long b = (long)m.vertexCount * m.GetVertexBufferStride(0);
            if (known.TryGetValue(m, out var g) && g.Indices != null) return b + (long)g.Indices.count * g.Indices.stride;
            using var ib = m.GetIndexBuffer();
            return b + (ib != null ? (long)ib.count * ib.stride : 0);
        }

        public long GpuBytes(out long poolBytes, out int built, out int pooled)
        {
            long b = 0;
            poolBytes = 0;
            built = meshes.Count;
            pooled = 0;
            foreach (var m in meshes.Values) b += MeshGpuBytes(m, gpu);
            foreach (var list in pool)
                foreach (var m in list) { pooled++; poolBytes += MeshGpuBytes(m, gpu); }
            foreach (var m in statics) b += MeshGpuBytes(m, gpu);
            foreach (var m in pumped) b += MeshGpuBytes(m, gpu);
            return b + poolBytes;
        }

        public long CpuBytes(out long pendingBytes, out long packBytes)
        {
            long v = UnsafeUtility.SizeOf<TerrainVertex>();
            pendingBytes = 0;
            foreach (var list in new[] { pending, buffers })
                foreach (var p in list)
                    pendingBytes += p.VertCap * v + p.TriCap * 4L + p.BuildBytes;
            packBytes = 0;
            foreach (var s in new[] { water, springs })
                if (s?.Pack != null && s.Pack.Vertices.IsCreated)
                    packBytes += s.Pack.Vertices.Capacity * 4L + s.Pack.Narrow.Capacity * 2L + s.Pack.Wide.Capacity * 4L;
            lodHandle.Complete();
            nodesHandle.Complete();
            long sets = 0;
            if (nodes.IsCreated) sets += nodes.Capacity * (4L + UnsafeUtility.SizeOf<TerrainNode>());
            foreach (var h in new[] { split, drawn, drawNext, fine }) if (h.IsCreated) sets += h.Capacity * 8L;
            if (leaves.IsCreated) sets += leaves.Capacity * (long)UnsafeUtility.SizeOf<TerrainLeaf>();
            return pendingBytes + packBytes + sets;
        }
    }
}
