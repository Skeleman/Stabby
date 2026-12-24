using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class ViewBake
    {
        public ulong Key;
        public float[] Nodes;

        public static ulong KeyOf(ulong ground, IEnumerable<(string name, byte[] data)> sources) => BakeFile.CodeKey($"view of ground {ground:x16}", sources);

        public static ViewBake Of(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits)
        {
            GenerationOnly.Ran("ViewBake.Of");
            return new ViewBake { Nodes = Ranges(w.Config, detail, edits) };
        }

        public static ViewBake Held(ViewBake stored, ulong? key, GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits)
        {
            if (stored != null && (key == null || stored.Key == key)) return stored;
            Fallbacks.Add(Fallbacks.ViewRebuilt);
            return Of(w, detail, edits);
        }

        public bool Fits(WorldConfig c)
        {
            NodeLayout(c, out var offset, out _);
            return Nodes != null && Nodes.Length == 2 * offset[1];
        }

        public static void NodeLayout(WorldConfig c, out int[] offset, out int[] dim)
        {
            float top = (c.Size - 1) * c.CellMeters;
            dim = new int[NearField.NodeLevels];
            offset = new int[dim.Length + 1];
            for (int l = 0; l < dim.Length; l++)
            {
                dim[l] = Math.Max(1, (int)Math.Ceiling(top / NearField.NodeSize(l)));
                offset[l + 1] = offset[l] + dim[l] * dim[l];
            }
        }

        static float[] Ranges(WorldConfig c, TerrainDetail detail, FeatureEdit[] edits)
        {
            NodeLayout(c, out _, out var dim);
            int d = dim[0];
            float size = NearField.NodeSize(0);
            var cells = detail.Cells;
            var range = new float[2 * d * d];
            Workers.For(0, d, iz =>
            {
                for (int ix = 0; ix < d; ix++)
                {
                    float x0 = ix * size, z0 = iz * size;
                    int k = 2 * (iz * d + ix);
                    NearField.Range(cells, x0, z0, x0 + size, z0 + size, out range[k], out range[k + 1]);
                }
            });
            int At(float m) => Math.Max(0, Math.Min(d - 1, (int)(m / size)));
            foreach (var e in edits)
            {
                int ix0 = At(e.MinX), ix1 = At(e.MaxX), iz0 = At(e.MinZ), iz1 = At(e.MaxZ);
                for (int iz = iz0; iz <= iz1; iz++)
                    for (int ix = ix0; ix <= ix1; ix++) Widen(range, 2 * (iz * d + ix), e.MinY, e.MaxY);
            }
            return range;
        }

        static void Widen(Span<float> range, int k, float lo, float hi)
        {
            if (lo <= range[k]) range[k] = lo;
            if (hi >= range[k + 1]) range[k + 1] = hi;
        }

        public void Tree(int[] offset, int[] dim, Span<float> all)
        {
            Nodes.CopyTo(all);
            for (int l = 1; l < dim.Length; l++)
            {
                int d = dim[l], dc = dim[l - 1];
                for (int iz = 0; iz < d; iz++)
                    for (int ix = 0; ix < d; ix++)
                    {
                        int k = 2 * (offset[l] + iz * d + ix);
                        all[k] = float.MaxValue;
                        all[k + 1] = float.MinValue;
                        for (int cz = 2 * iz; cz <= 2 * iz + 1 && cz < dc; cz++)
                            for (int cx = 2 * ix; cx <= 2 * ix + 1 && cx < dc; cx++)
                            {
                                int from = 2 * (offset[l - 1] + cz * dc + cx);
                                Widen(all, k, all[from], all[from + 1]);
                            }
                    }
            }
        }
    }
}
