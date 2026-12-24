using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const int WorkLevel = 1, WorkChunks = 8;
        public static readonly string[] WorkKinds = { "plain", "steep", "town", "cave", "cliff" };

        static void TallyWork(GeneratedWorld w, TerrainDetail detail, EditGrid grid, IDictionary<string, int> tally)
        {
            float size = NearField.NodeSize(WorkLevel), sm = NearField.NodeStep(WorkLevel);
            int across = (int)Math.Ceiling(w.Config.Size * w.Config.CellMeters / size);
            var ids = new List<int>();
            var chunks = new List<(float order, int nx, int nz)>[WorkKinds.Length];
            for (int k = 0; k < chunks.Length; k++) chunks[k] = new List<(float, int, int)>();
            tally[$"work {w.Config.Seed} slab falls"] = w.SlabFalls;
            tally[$"work {w.Config.Seed} slab fall m3"] = w.SlabFallM3;
            var seen = new HashSet<(int, int, int)>();
            foreach (var e in grid.Edits)
            {
                int k = e.HousePlot ? 2 : e.Shape == FeatureEdit.Cave ? 3 : RockFace(e.Shape) ? 4 : -1, nx = (int)Math.Floor(e.Ax / size), nz = (int)Math.Floor(e.Az / size);
                if (k > 0 && seen.Add((k, nx, nz))) chunks[k].Add((WorkEdits(grid, nx, nz, ids).Count, nx, nz));
            }
            for (int nz = 0; nz < across; nz++)
                for (int nx = 0; nx < across; nx++)
                {
                    float x0 = nx * size, z0 = nz * size;
                    grid.Near(x0 - 1.5f * sm, z0 - 1.5f * sm, x0 + size + 1.5f * sm, z0 + size + 1.5f * sm, ids);
                    if (ids.Count > 0) continue;
                    detail.ChunkRange(default(NoEdits), x0, z0, size, 0, out float lo, out float hi);
                    if (lo < Erosion.MinLandHeight + 5) continue;
                    chunks[0].Add((hi - lo, nx, nz));
                    chunks[1].Add((lo - hi, nx, nz));
                }
            for (int k = 0; k < WorkKinds.Length; k++)
            {
                chunks[k].Sort();
                int have = chunks[k].Count;
                for (int i = 0; i < Math.Min(WorkChunks, have); i++)
                {
                    var (_, nx, nz) = chunks[k][k < 2 || have <= WorkChunks ? i : (2 * i + 1) * have / (2 * WorkChunks)];
                    var counts = Fallbacks.Measure(() => MeshWorkChunk(detail, grid, nx, nz));
                    for (int c = 0; c < Fallbacks.WorldKinds; c++) tally[$"work {w.Config.Seed} {WorkKinds[k]} {i} {Fallbacks.Names[c]}"] = (int)Math.Min(counts[c], int.MaxValue);
                }
            }
        }

        static bool RockFace(int shape) => shape == FeatureEdit.Cliff || shape == FeatureEdit.Slabs || shape == FeatureEdit.Overhang || shape == FeatureEdit.Tor || shape == FeatureEdit.Butte || shape == FeatureEdit.Lip || shape == FeatureEdit.SlotCanyon;

        static EditArray WorkEdits(EditGrid grid, int nx, int nz, List<int> ids)
        {
            float size = NearField.NodeSize(WorkLevel);
            return MeshedAt(grid, NearField.NodeStep(WorkLevel), nx * size, nz * size, nx * size + size, nz * size + size, ids);
        }

        static void MeshWorkChunk(TerrainDetail detail, EditGrid grid, int nx, int nz)
        {
            float sm = NearField.NodeStep(WorkLevel);
            var cols = new DetailColumns { Detail = detail, StepM = sm };
            var c = new NetsChunk { X0 = nx * NearField.NodeQuads, Z0 = nz * NearField.NodeQuads, Cells = NearField.NodeQuads, StepM = sm };
            var list = WorkEdits(grid, nx, nz, new List<int>());
            var f = new NetsBuffers();
            var over = ColumnCache.Over(cols, c.X0 - 3, c.Z0 - 3, c.Cells + 7);
            if (list.Count > 0) SurfaceNets.EditedRows(over, list, c, ref f, 2);
            else SurfaceNets.Heightfield(over, c, ref f);
        }
    }
}
