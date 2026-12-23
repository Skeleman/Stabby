using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct EditIds : IEditList
    {
        public FeatureEdit[] Items;
        public int[] Ids;
        public int Start, N;

        public int Count => N;
        public FeatureEdit At(int k) => Items[Ids[Start + k]];
    }

    public sealed class EditGrid : IEditCells<EditIds>
    {
        public const float CellM = 64f, PadM = 4f;

        public readonly FeatureEdit[] Edits;
        public readonly int Across;
        public readonly int[] Start, Items;

        public EditGrid(FeatureEdit[] edits, float worldM)
        {
            Edits = edits;
            Build(edits, worldM, out Across, out Start, out Items);
        }

        public static int CellsAcross(float worldM) => Math.Max(1, (int)Math.Ceiling(worldM / CellM));

        public static int CellOf(float v, int across)
        {
            int c = (int)Math.Floor(v / CellM);
            return c < 0 ? 0 : c >= across ? across - 1 : c;
        }

        public static void Build(FeatureEdit[] edits, float worldM, out int across, out int[] start, out int[] items)
        {
            across = CellsAcross(worldM);
            MetreBins.Build(edits.Length, q => Reach(edits[q]), across, out start, out items);
        }

        static MetreBox Reach(FeatureEdit f)
        {
            float ext = f.Crusts ? f.CrustExtent : 0f;
            return new MetreBox { X0 = Math.Min(f.MinX, f.Ax - ext) - PadM, Z0 = Math.Min(f.MinZ, f.Az - ext) - PadM, X1 = Math.Max(f.MaxX, f.Ax + ext) + PadM, Z1 = Math.Max(f.MaxZ, f.Az + ext) + PadM };
        }

        public BinIds Ids(float x0, float z0, float x1, float z1) => new BinIds(Start, Items, Across, x0, z0, x1, z1);

        public EditIds Cell(float x, float z)
        {
            int c = CellOf(z, Across) * Across + CellOf(x, Across);
            return new EditIds { Items = Edits, Ids = Items, Start = Start[c], N = Start[c + 1] - Start[c] };
        }

        public void Near(float x0, float z0, float x1, float z1, List<int> ids)
        {
            ids.Clear();
            int cx0 = CellOf(x0, Across), cx1 = CellOf(x1, Across), cz0 = CellOf(z0, Across), cz1 = CellOf(z1, Across);
            for (int z = cz0; z <= cz1; z++)
                for (int x = cx0; x <= cx1; x++)
                    for (int k = Start[z * Across + x], end = Start[z * Across + x + 1]; k < end; k++)
                    {
                        var f = Edits[Items[k]];
                        if (f.MaxX > x0 && f.MinX < x1 && f.MaxZ > z0 && f.MinZ < z1) ids.Add(Items[k]);
                    }
            if (cx0 == cx1 && cz0 == cz1) return;
            ids.Sort();
            int n = 0;
            for (int k = 0; k < ids.Count; k++) if (n == 0 || ids[n - 1] != ids[k]) ids[n++] = ids[k];
            ids.RemoveRange(n, ids.Count - n);
        }
    }
}
