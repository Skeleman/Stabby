using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const int WorkLevel = 1;
        public static readonly string[] WorkKinds = { "plain", "steep", "town", "cave", "cliff" };

        static void TallyWork(GeneratedWorld w, TerrainDetail detail, EditGrid grid, IDictionary<string, int> tally)
        {
            float cm = w.Config.CellMeters, size = NearField.NodeSize(WorkLevel), sm = NearField.NodeStep(WorkLevel);
            int across = (int)Math.Ceiling(w.Config.Size * cm / size);
            var placed = grid.Edits;
            var ids = new List<int>();
            var spots = new (float x, float z)?[WorkKinds.Length];
            tally[$"work {w.Config.Seed} slab falls"] = w.SlabFalls;
            tally[$"work {w.Config.Seed} slab fall m3"] = w.SlabFallM3;
            for (int q = 0; q < placed.Length; q++)
            {
                if (spots[3] == null && placed[q].Shape == FeatureEdit.Cave) spots[3] = (placed[q].Ax, placed[q].Az);
                if (spots[4] == null && RockFace(placed[q].Shape)) spots[4] = (placed[q].Ax, placed[q].Az);
            }
            int best = 0;
            for (int q = 0; q < placed.Length; q++)
            {
                if (placed[q].Shape != FeatureEdit.Pad) continue;
                grid.Near(placed[q].Ax - size, placed[q].Az - size, placed[q].Ax + size, placed[q].Az + size, ids);
                int pads = 0;
                foreach (int i in ids) if (placed[i].Shape == FeatureEdit.Pad) pads++;
                if (pads > best) { best = pads; spots[2] = (placed[q].Ax, placed[q].Az); }
            }
            float flat = float.MaxValue, steep = 0;
            for (int nz = 0; nz < across; nz++)
                for (int nx = 0; nx < across; nx++)
                {
                    float x0 = nx * size, z0 = nz * size;
                    grid.Near(x0 - 1.5f * sm, z0 - 1.5f * sm, x0 + size + 1.5f * sm, z0 + size + 1.5f * sm, ids);
                    if (ids.Count > 0) continue;
                    detail.ChunkRange(default(NoEdits), x0, z0, size, 0, out float lo, out float hi);
                    if (lo < Erosion.MinLandHeight + 5) continue;
                    float relief = hi - lo;
                    if (relief < flat) { flat = relief; spots[0] = (x0 + 0.5f * size, z0 + 0.5f * size); }
                    if (relief > steep) { steep = relief; spots[1] = (x0 + 0.5f * size, z0 + 0.5f * size); }
                }
            for (int k = 0; k < WorkKinds.Length; k++)
            {
                if (spots[k] == null) continue;
                var (sx, sz) = spots[k].Value;
                var counts = Fallbacks.Measure(() => MeshWorkChunk(detail, grid, sx, sz));
                tally[$"work {w.Config.Seed} {WorkKinds[k]} chunks"] = 1;
                for (int c = 0; c < Fallbacks.Kinds; c++) tally[$"work {w.Config.Seed} {WorkKinds[k]} {Fallbacks.Names[c]}"] = (int)Math.Min(counts[c], int.MaxValue);
            }
        }

        static bool RockFace(int shape) => shape == FeatureEdit.Cliff || shape == FeatureEdit.Slabs || shape == FeatureEdit.Overhang || shape == FeatureEdit.Tor || shape == FeatureEdit.Butte || shape == FeatureEdit.Lip || shape == FeatureEdit.SlotCanyon;

        static void MeshWorkChunk(TerrainDetail detail, EditGrid grid, float sx, float sz)
        {
            float sm = NearField.NodeStep(WorkLevel), size = NearField.NodeSize(WorkLevel);
            float x0 = (float)Math.Floor(sx / size) * size, z0 = (float)Math.Floor(sz / size) * size;
            var cols = new DetailColumns { Detail = detail, StepM = sm };
            var c = new NetsChunk { X0 = (int)(x0 / sm), Z0 = (int)(z0 / sm), Cells = NearField.NodeQuads, StepM = sm };
            var list = MeshedAt(grid, sm, x0, z0, x0 + size, z0 + size, new List<int>());
            var f = new NetsBuffers();
            var over = ColumnCache.Over(cols, c.X0 - 3, c.Z0 - 3, c.Cells + 7);
            if (list.Count > 0) SurfaceNets.EditedRows(over, list, c, ref f, 2);
            else SurfaceNets.Heightfield(over, c, ref f);
        }
    }
}
