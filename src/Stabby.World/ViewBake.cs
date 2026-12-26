using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class ViewBake
    {
        public const int FieldTexelsPerCell = 4, FieldMax = 2048;

        public ulong Key;
        public float[] Nodes, CanopyTable, PlumeTable, WaterTable, FieldTable, Water, Field;
        public byte[] Canopy, Plume;

        public static ulong KeyOf(ulong ground, IEnumerable<(string name, byte[] data)> sources) => BakeFile.CodeKey($"view of ground {ground:x16}", sources);

        public static ViewBake Of(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, bool heights = true)
        {
            GenerationOnly.Ran("ViewBake.Of");
            var v = Look(w);
            v.Nodes = Ranges(w.Config, detail, edits);
            if (heights) v.FieldTable = Heights(w.Config, detail, out v.Field);
            return v;
        }

        public static ViewBake Look(GeneratedWorld w)
        {
            GenerationOnly.Ran("ViewBake.Look");
            var v = new ViewBake();
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            float[] level = null, beach = null;
            Workers.Invoke(
                () => v.CanopyTable = Tiled(w.Config.ReferenceLayout.M, w.Config.ReferenceCellMeters, SurfaceDetail.ForestWeights(w, w.Objects, w.Biomes, w.Config.ReferenceStride), SurfaceDetail.CanopyTile, out v.Canopy),
                () => v.PlumeTable = Tiled(n, cm, WaterQuery.Plume(w, WaterQuery.Mouths(w)), WaterQuery.PlumeTile, out v.Plume),
                () => level = WaterQuery.LevelGrid(w),
                () => beach = WaterQuery.BeachGrid(w));
            var water = new TileAtlas(n, cm, i => WaterQuery.ShoreTile(level[i], beach[i]));
            v.WaterTable = water.Table;
            v.Water = new float[2 * water.Side * water.Side];
            water.Fill((at, i) => (v.Water[2 * at], v.Water[2 * at + 1]) = (level[i], beach[i]));
            return v;
        }

        public static TileAtlas CanopyTiles(WorldConfig c, float[] table) => new TileAtlas(c.ReferenceLayout.M, c.ReferenceCellMeters, table);

        static float[] Tiled(int n, float cm, byte[] px, Func<byte[], int, int> code, out byte[] atlas)
        {
            var tiles = new TileAtlas(n, cm, i => code(px, i));
            var all = atlas = new byte[4 * tiles.Side * tiles.Side];
            tiles.Fill((at, i) => Buffer.BlockCopy(px, 4 * i, all, 4 * at, 4));
            return tiles.Table;
        }

        public static TileAtlas Beach(TileAtlas water, float[] levels, out float[] beach)
        {
            var tiles = new TileAtlas(water, at => WaterQuery.ShoreTile(0, levels[2 * at + 1]));
            var all = beach = new float[tiles.Side * tiles.Side];
            tiles.Fill((at, from) => all[at] = levels[2 * from + 1], water);
            return tiles;
        }

        public static TileAtlas Bare(TileAtlas water, float[] levels, float[] height, byte[] bare, out byte[] cover)
        {
            bool full = bare?.Length == height.Length;
            return new TileAtlas(water, (q, j, to) =>
            {
                int slot = water.Slot(q), at = slot + j * water.Side, cell = water.Cell(q, 0, j), last = (cell / water.N + 1) * water.N - 1;
                for (int i = 0; i < to.Length; i++, cell = Math.Min(cell + 1, last))
                    to[i] = (slot < 0 ? 0 : levels[2 * (at + i)]) > height[cell] ? (byte)0 : full ? bare[cell] : (byte)255;
            }, out cover);
        }

        public static ViewBake Held(ViewBake stored, ulong? key) => stored != null && (key == null || stored.Key == key) ? stored : null;

        public static ViewBake Rebuilt(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits)
        {
            GenerationOnly.Ran("ViewBake.Rebuilt");
            Fallbacks.Add(Fallbacks.ViewRebuilt);
            return Of(w, detail, edits, false);
        }

        public bool Fits(WorldConfig c)
        {
            NodeLayout(c, out var offset, out _);
            TileAtlas On(float[] table) => new TileAtlas(c.Size, c.CellMeters, table);
            return Nodes?.Length == 2 * offset[1] && Fits(CanopyTiles(c, CanopyTable), Canopy, 4) && Fits(On(PlumeTable), Plume, 4) && Fits(On(WaterTable), Water, 2) && Fits(FieldTiles(c, FieldTable), Field, 1);
        }

        static bool Fits(TileAtlas tiles, Array atlas, int channels) => atlas?.Length == channels * tiles.Side * tiles.Side;

        public static int FieldRes(int n) => Math.Min(FieldMax, (n - 1) * FieldTexelsPerCell + 1);

        public static float FieldCells(int n) => (n - 1f) / (FieldRes(n) - 1);

        public static TileAtlas FieldTiles(WorldConfig c, float[] table) => new TileAtlas(FieldRes(c.Size), FieldCells(c.Size) * c.CellMeters, table);

        public static float FieldHeight<T>(T cells, int i, int k, float tc, bool near) where T : struct, INearCells
        {
            float cm = cells.CellMeters, x = i * tc * cm, z = k * tc * cm;
            return near ? NearField.Sample(cells, x, z) : NearField.Base(cells, x / cm, z / cm);
        }

        static float[] Heights(WorldConfig c, TerrainDetail detail, out float[] atlas)
        {
            int res = FieldRes(c.Size);
            float tc = FieldCells(c.Size);
            var cells = detail.Cells;
            var h = new float[res * res];
            Workers.For(0, res, k =>
            {
                for (int i = 0; i < res; i++) h[k * res + i] = FieldHeight(cells, i, k, tc, true);
            });
            var tiles = new TileAtlas(res, tc * c.CellMeters, i => BitConverter.SingleToInt32Bits(h[i]) == BitConverter.SingleToInt32Bits(FieldHeight(cells, i % res, i / res, tc, false)) ? 0 : 1);
            var all = atlas = new float[tiles.Side * tiles.Side];
            tiles.Fill((at, i) => all[at] = h[i]);
            return tiles.Table;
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
