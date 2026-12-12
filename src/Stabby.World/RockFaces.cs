using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace Stabby.World
{
    public static class RockFaces
    {
        public const float SharpM = 1f, HotShare = 0.5f, ProbeM = 4f, EdgeM = 0.01f;

        static float Inset => NearField.NodeStep(0) + EdgeM;

        public static FeatureEdit[] Place(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits)
        {
            var c = detail.Cells;
            float tile = NearField.FineTileSize, s = NearField.NodeStep(0);
            int tiles = (int)Math.Floor(w.Config.Size * w.Config.CellMeters / tile);
            var solid = new bool[tiles * tiles];
            foreach (var e in edits)
            {
                if (e.Fine || e.Shape == FeatureEdit.Boulder || e.Shape == FeatureEdit.Pad || e.Shape == FeatureEdit.Trail || e.Shape == FeatureEdit.Spring || e.Shape == FeatureEdit.Speleothem) continue;
                var r = e.AtStep(s);
                for (int j = Math.Max(0, (int)Math.Floor((r.MinZ - s) / tile)); j <= Math.Min(tiles - 1, (int)Math.Floor((r.MaxZ + s) / tile)); j++)
                    for (int i = Math.Max(0, (int)Math.Floor((r.MinX - s) / tile)); i <= Math.Min(tiles - 1, (int)Math.Floor((r.MaxX + s) / tile)); i++)
                        if (!solid[j * tiles + i] && e.MeshedIn(s, i * tile, j * tile, (i + 1) * tile, (j + 1) * tile)) solid[j * tiles + i] = true;
            }
            var marked = new bool[tiles * tiles];
            Parallel.For(0, tiles, j =>
            {
                for (int i = 0; i < tiles; i++) marked[j * tiles + i] = !solid[j * tiles + i] && Marked(c, i, j);
            });
            var list = new List<FeatureEdit>();
            var open = new Dictionary<(int, int), int>();
            for (int j = 0; j < tiles; j++)
            {
                var next = new Dictionary<(int, int), int>();
                for (int i = 0; i < tiles; i++)
                {
                    if (!marked[j * tiles + i]) continue;
                    int i0 = i;
                    while (i + 1 < tiles && marked[j * tiles + i + 1]) i++;
                    if (open.TryGetValue((i0, i), out int q))
                    {
                        var e = list[q];
                        e.Bz = (j + 1) * tile - Inset;
                        list[q] = e;
                        next[(i0, i)] = q;
                    }
                    else
                    {
                        next[(i0, i)] = list.Count;
                        list.Add(new FeatureEdit { Kind = FeatureEdit.Add, Shape = FeatureEdit.Scarp, Fine = true, Ax = i0 * tile + Inset, Az = j * tile + Inset, Bx = (i + 1) * tile - Inset, Bz = (j + 1) * tile - Inset });
                    }
                }
                open = next;
            }
            var none = new EditArray { Items = Array.Empty<FeatureEdit>() };
            for (int q = 0; q < list.Count; q++)
            {
                var e = list[q];
                detail.ChunkRange(none, e.Ax, e.Az, Math.Max(e.Bx - e.Ax, e.Bz - e.Az), 0f, out float lo, out float hi);
                e.Ay = lo;
                e.By = hi;
                list[q] = e;
            }
            return list.ToArray();
        }

        public static bool Marked<T>(T c, int i, int j) where T : struct, INearCells
        {
            float tile = NearField.FineTileSize, cm = c.CellMeters, x0 = i * tile, z0 = j * tile;
            bool hot = false;
            for (int cz = (int)Math.Floor(z0 / cm); cz <= (int)Math.Floor((z0 + tile) / cm) && !hot; cz++)
                for (int cx = (int)Math.Floor(x0 / cm); cx <= (int)Math.Floor((x0 + tile) / cm) && !hot; cx++)
                    hot = Hot(c, cx, cz, cm);
            if (!hot) return false;
            int k = (int)Math.Ceiling(tile / ProbeM);
            for (int b = 0; b <= k; b++)
                for (int a = 0; a <= k; a++)
                    if (NearField.SharpOutcropAt(c, x0 + a * tile / k, z0 + b * tile / k) > SharpM) return true;
            return false;
        }

        public static bool MarkedAt<T>(T c, float x, float z) where T : struct, INearCells
        {
            float tile = NearField.FineTileSize;
            return Marked(c, (int)Math.Floor(x / tile), (int)Math.Floor(z / tile));
        }

        static bool Hot<T>(T c, int cx, int cz, float cm) where T : struct, INearCells
        {
            float lim = HotShare * SharpM;
            return NearField.SharpOutcropAt(c, cx * cm, cz * cm) > lim || NearField.SharpOutcropAt(c, (cx + 1) * cm, cz * cm) > lim
                || NearField.SharpOutcropAt(c, cx * cm, (cz + 1) * cm) > lim || NearField.SharpOutcropAt(c, (cx + 1) * cm, (cz + 1) * cm) > lim
                || NearField.SharpOutcropAt(c, (cx + 0.5f) * cm, (cz + 0.5f) * cm) > lim;
        }
    }
}
