using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static partial class WorldChecks
    {
        public const int WorkLevel = 1, WorkChunks = 8, WorkWholes = 16, WorkPatches = 1920, WorkPatch = 4;
        public const string WorkWhole = "whole";
        public static readonly string[] WorkKinds = { "plain", "steep", "town", "cave", "cliff" };

        public static void TallyWork(GeneratedWorld w, TerrainDetail detail, EditGrid grid, IDictionary<string, int> tally)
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
                var every = chunks[k];
                if (every.Count == 0) continue;
                int have = every.Count, cells = have <= WorkWholes ? NearField.NodeQuads : WorkPatch, from = Math.Min(have, WorkPatches), each = have <= WorkWholes ? 1 : (WorkPatches + from - 1) / from;
                string kind = $"work {w.Config.Seed} {WorkKinds[k]}";
                var ran = k < 2 ? Array.Empty<long[]>() : new long[from][];
                Workers.For(0, ran.Length, i =>
                {
                    int at = (int)((long)i * have / from);
                    ran[i] = Fallbacks.Measure(() => MeshWorkChunk(detail, grid, every[at].nx, every[at].nz, cells, each));
                });
                long checks = 0;
                foreach (var r in ran) checks += r[Fallbacks.EditChecks];
                tally[$"{kind} {WorkWhole} chunks"] = have;
                tally[$"{kind} {WorkWhole} {Fallbacks.Names[Fallbacks.EditChecks]}"] = (int)Math.Min(checks, int.MaxValue);
                tally[$"{kind} {WorkWhole} {Fallbacks.Names[Fallbacks.MeshPoints]}"] = Math.Max(1, ran.Length) * each * (cells + 1) * (cells + 1);
                var picked = new long[Math.Min(WorkChunks, have)][];
                Workers.For(0, picked.Length, i =>
                {
                    int at = k < 2 || have <= WorkChunks ? i : (2 * i + 1) * have / (2 * WorkChunks);
                    picked[i] = k > 1 && have <= WorkWholes ? ran[at] : Fallbacks.Measure(() => MeshWorkChunk(detail, grid, every[at].nx, every[at].nz, NearField.NodeQuads, 1));
                });
                for (int i = 0; i < picked.Length; i++)
                    for (int c = 0; c < Fallbacks.WorldKinds; c++) tally[$"{kind} {i} {Fallbacks.Names[c]}"] = (int)Math.Min(picked[i][c], int.MaxValue);
            }
        }

        static bool RockFace(int shape) => shape == FeatureEdit.Cliff || shape == FeatureEdit.Slabs || shape == FeatureEdit.Overhang || shape == FeatureEdit.Tor || shape == FeatureEdit.Butte || shape == FeatureEdit.Lip || shape == FeatureEdit.SlotCanyon;

        static EditArray WorkEdits(EditGrid grid, int nx, int nz, List<int> ids)
        {
            float size = NearField.NodeSize(WorkLevel);
            return MeshedAt(grid, NearField.NodeStep(WorkLevel), nx * size, nz * size, nx * size + size, nz * size + size, ids);
        }

        static void MeshWorkChunk(TerrainDetail detail, EditGrid grid, int nx, int nz, int cells, int patches)
        {
            float sm = NearField.NodeStep(WorkLevel);
            var cols = new DetailColumns { Detail = detail, StepM = sm };
            var list = WorkEdits(grid, nx, nz, new List<int>());
            int n = NearField.NodeQuads / cells, spots = n * n;
            uint first = (uint)nx * 0x9E3779B1u ^ (uint)nz * 0x85EBCA77u;
            first = (first ^ first >> 15) * 0x2C1B3C6Du;
            first = (first ^ first >> 13) % (uint)spots;
            for (int p = 0; p < patches; p++)
            {
                int at = ((int)first + p * spots / patches) % spots;
                var c = new NetsChunk { X0 = nx * NearField.NodeQuads + at % n * cells, Z0 = nz * NearField.NodeQuads + at / n * cells, Cells = cells, StepM = sm };
                var f = new NetsBuffers();
                var over = ColumnCache.Over(cols, c.X0 - 3, c.Z0 - 3, c.Cells + 7, cells < NearField.NodeQuads);
                if (list.Count > 0) SurfaceNets.Edited(over, list, c, ref f);
                else SurfaceNets.Heightfield(over, c, ref f);
            }
        }
    }
}
