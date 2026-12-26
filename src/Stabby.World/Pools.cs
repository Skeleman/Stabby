using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Stabby.World
{
    [StructLayout(LayoutKind.Sequential, Pack = 4)]
    public struct PoolRecord
    {
        public const short LeaksBit = 1, DryBit = 2;
        public ulong Owner;
        public short Part, Kind, Liquid, Flags;
        public float X, Z, Reach, Level, Edge, Bottom, Top, Steam;

        public bool Leaks => (Flags & LeaksBit) != 0;
        public bool Dry => (Flags & DryBit) != 0;
    }

    public sealed class LiquidPool
    {
        public float X, Z, Reach, Designed, Level, Rim, Floor, Bottom, Top, Steam;
        public ulong Owner;
        public int Part, Kind, Liquid, I0, J0, Nx, Nz, Centre, WetCount;
        public bool Leaks;
        public float[] Ground;
        public bool[] Wet;

        public float NodeX(int i) => (I0 + i) * ObjectField.PoolStepM;
        public float NodeZ(int j) => (J0 + j) * ObjectField.PoolStepM;

        public PoolRecord Record()
        {
            float edge = 0;
            for (int j = 0; j < Nz; j++)
                for (int i = 0; i < Nx; i++)
                {
                    if (!Wet[j * Nx + i]) continue;
                    float dx = NodeX(i) - X, dz = NodeZ(j) - Z;
                    edge = Math.Max(edge, dx * dx + dz * dz);
                }
            return new PoolRecord
            {
                Owner = Owner, Part = (short)Part, Kind = (short)Kind, Liquid = (short)Liquid,
                Flags = (short)((Leaks ? PoolRecord.LeaksBit : 0) | (WetCount == 0 ? PoolRecord.DryBit : 0)),
                X = X, Z = Z, Reach = Reach, Level = Level, Edge = WetCount == 0 ? 0 : (float)Math.Sqrt(edge) + ObjectField.PoolStepM, Bottom = Bottom, Top = Top, Steam = Steam,
            };
        }
    }

    public readonly struct PoolLattice
    {
        public readonly int I0, J0, Nx, Nz;

        public PoolLattice(float x, float z, float reach)
        {
            float half = FeatureEdit.OutlineMax * reach + ObjectField.PoolPadM;
            I0 = (int)Math.Floor((x - half) / ObjectField.PoolStepM);
            J0 = (int)Math.Floor((z - half) / ObjectField.PoolStepM);
            Nx = (int)Math.Ceiling((x + half) / ObjectField.PoolStepM) - I0 + 1;
            Nz = (int)Math.Ceiling((z + half) / ObjectField.PoolStepM) - J0 + 1;
        }

        public int Count => Nx * Nz;
        public int WideNx => Nx + 2 * ObjectField.PoolSlopeNodes;
        public int WideNz => Nz + 2 * ObjectField.PoolSlopeNodes;
        public float NodeX(int i) => (I0 + i) * ObjectField.PoolStepM;
        public float NodeZ(int j) => (J0 + j) * ObjectField.PoolStepM;

        public static bool Shapes(in FeatureEdit e) => e.Shape != FeatureEdit.Pad && e.Shape != FeatureEdit.Trail && !e.Link;

        public bool Touches(in FeatureEdit e)
        {
            float pad = ObjectField.PoolSlopeM;
            return e.MaxX >= NodeX(0) - pad && e.MinX <= NodeX(Nx - 1) + pad && e.MaxZ >= NodeZ(0) - pad && e.MinZ <= NodeZ(Nz - 1) + pad;
        }

        public int HeightNode(float x, float z) => ((int)Math.Round(z / ObjectField.PoolStepM) - J0 + ObjectField.PoolSlopeNodes) * WideNx + (int)Math.Round(x / ObjectField.PoolStepM) - I0 + ObjectField.PoolSlopeNodes;

        public void Heights<TG>(TG ground, Span<float> heights) where TG : struct, IGroundHeight
        {
            int wide = WideNx;
            for (int k = 0; k < heights.Length; k++) heights[k] = ground.HeightAt(NodeX(k % wide - ObjectField.PoolSlopeNodes), NodeZ(k / wide - ObjectField.PoolSlopeNodes));
        }

        public void Surface<TG, TE>(TG heights, TE edits, float top, float bottom, Span<float> ground) where TG : struct, IGroundHeight where TE : struct, IEditList
        {
            for (int j = 0; j < Nz; j++)
                for (int i = 0; i < Nx; i++)
                    ground[j * Nx + i] = Walk.Surface(heights, edits, ObjectField.PoolSlopeM, NodeX(i), NodeZ(j), top, bottom);
        }

        public int Deep(ReadOnlySpan<float> ground, float x, float z, float reach, float level)
        {
            int ci = Math.Max(0, Math.Min(Nx - 1, (int)Math.Round(x / ObjectField.PoolStepM) - I0)), cj = Math.Max(0, Math.Min(Nz - 1, (int)Math.Round(z / ObjectField.PoolStepM) - J0));
            int best = cj * Nx + ci;
            if (ground[best] < level) return best;
            float near = reach * reach;
            for (int k = 0; k < ground.Length; k++)
            {
                float dx = NodeX(k % Nx) - x, dz = NodeZ(k / Nx) - z, d = dx * dx + dz * dz;
                if (d < near && ground[k] < level) { near = d; best = k; }
            }
            return best;
        }

        public int Flood(ReadOnlySpan<float> ground, int start, float level, Span<bool> wet, Span<int> stack, out bool leaks, out float floor)
        {
            leaks = false;
            floor = ground[start];
            if (!(ground[start] < level)) return 0;
            int count = 0, open = 1;
            stack[0] = start;
            wet[start] = true;
            while (open > 0)
            {
                int k = stack[--open], i = k % Nx, j = k / Nx;
                count++;
                floor = Math.Min(floor, ground[k]);
                if (i == 0 || j == 0 || i == Nx - 1 || j == Nz - 1) leaks = true;
                for (int d = 0; d < 9; d++)
                {
                    if (d == 4) continue;
                    int ni = i + d % 3 - 1, nj = j + d / 3 - 1;
                    if (ni < 0 || nj < 0 || ni >= Nx || nj >= Nz) continue;
                    int m = nj * Nx + ni;
                    if (wet[m] || !(ground[m] < level)) continue;
                    wet[m] = true;
                    stack[open++] = m;
                }
            }
            return count;
        }
    }

    struct PoolGround : IGroundHeight
    {
        public float[] Heights;
        public PoolLattice Lattice;

        public float HeightAt(float x, float z) => Heights[Lattice.HeightNode(x, z)];
        public bool Relief(float x, float z, ref ReliefTile tile) => false;
        public bool Rock(float x, float z, ref ReliefTile tile) => false;
    }

    public sealed partial class ObjectField
    {
        public const float PoolStepM = 0.5f, PoolSlopeM = PoolSlopeNodes * PoolStepM, PoolPadM = 1f, PoolGapM = 0.04f, PoolMinDepthM = 0.05f;
        public const int BogPool = -1, OasisPool = -4, PoolSlopeNodes = 2;
        readonly object liquidLock = new object(), oasisLiquidLock = new object();
        LiquidPool[] liquidPools, oasisLiquidPools;

        public LiquidPool[] LiquidPools()
        {
            GenerationOnly.Ran("ObjectField.LiquidPools");
            lock (liquidLock) return liquidPools ??= BuildLiquidPools();
        }

        public PoolRecord[] PoolRecords() => Array.ConvertAll(LiquidPools(), p => p.Record());

        public LiquidPool[] OasisLiquidPools()
        {
            lock (oasisLiquidLock)
            {
                if (oasisLiquidPools != null) return oasisLiquidPools;
                var oa = OasisPools();
                int water = w.Materials == null ? 0 : Math.Max(0, w.Materials.Liquid("water"));
                var built = new LiquidPool[oa.Length / OasisStride];
                Workers.For(0, built.Length, e =>
                {
                    int at = e * OasisStride;
                    float top = oa[at + 5] + OasisHeadM;
                    built[e] = Pool(OasisPool, water, oa[at], oa[at + 1], OasisReach(oa[at + 2], oa[at + 3], top), oa[at + 3], oa[at + 4] - OasisHeadM, top);
                });
                return oasisLiquidPools = built;
            }
        }

        LiquidPool[] BuildLiquidPools()
        {
            var jobs = new List<Func<LiquidPool>>();
            foreach (var o in Discoveries())
            {
                if (!IsVent(o)) continue;
                var pools = new List<float>();
                SpringPoolsAt(o, pools);
                int kind = VentKind(o), liquid = LiquidOf(o);
                ulong owner = VentSeed(o);
                for (int k = 0; k < pools.Count; k += SpringStride)
                {
                    int at = k;
                    jobs.Add(() =>
                    {
                        var p = Pool(kind, liquid, pools[at], pools[at + 1], pools[at + 3], pools[at + 4], pools[at + 7], pools[at + 8]);
                        p.Owner = owner;
                        p.Part = at / SpringStride;
                        p.Steam = pools[at + 2];
                        return p;
                    });
                }
            }
            var b = BogPools();
            int peat = w.Materials == null ? 0 : Math.Max(0, w.Materials.Liquid("peat"));
            for (int k = 0; k < b.Length; k += BogStride)
            {
                int at = k;
                float top = b[k + 5] + BogHeadM;
                jobs.Add(() => Pool(BogPool, peat, b[at], b[at + 1], BogReach(b[at + 2], b[at + 3], top), b[at + 3], b[at + 4] - BogHeadM, top));
            }
            var q = QuicksandPools();
            int sand = w.Materials == null ? 0 : Math.Max(0, w.Materials.Liquid("quicksand"));
            for (int k = 0; k < q.Length; k += BogStride)
            {
                int at = k;
                float top = q[k + 5] + BogHeadM;
                jobs.Add(() => Pool(QuicksandPool, sand, q[at], q[at + 1], BogReach(q[at + 2], q[at + 3], top), q[at + 3], q[at + 4] - BogHeadM, top));
            }
            var built = new LiquidPool[jobs.Count];
            Workers.For(0, jobs.Count, k => built[k] = jobs[k]());
            var list = new List<LiquidPool>(built);
            list.AddRange(OasisLiquidPools());
            list.AddRange(CavePools());
            list.AddRange(CenotePools());
            list.AddRange(VolcanoPools());
            return list.ToArray();
        }

        LiquidPool Pool(int kind, int liquid, float x, float z, float reach, float designed, float bottom, float top) => Pool(kind, liquid, x, z, reach, designed, bottom, top, null);

        LiquidPool Pool(int kind, int liquid, float x, float z, float reach, float designed, float bottom, float top, FeatureEdit[] own)
        {
            var at = new PoolLattice(x, z, reach);
            var p = new LiquidPool
            {
                X = x, Z = z, Reach = reach, Designed = designed, Bottom = bottom, Top = top, Owner = PoolKey(kind, x, z), Kind = kind, Liquid = liquid,
                I0 = at.I0, J0 = at.J0, Nx = at.Nx, Nz = at.Nz, Ground = new float[at.Count], Wet = new bool[at.Count],
            };
            var near = new List<FeatureEdit>();
            if (own != null) near.AddRange(own);
            foreach (var f in edits)
                if ((own == null || f.Shape != FeatureEdit.Boulder && f.Shape != FeatureEdit.Spring) && at.Touches(f)) near.Add(f);
            Bed(at, new DetailGround { Detail = detail }, near, top, bottom, p.Ground);
            p.Centre = at.Deep(p.Ground, x, z, reach, designed);
            p.Rim = Spill(p.Ground, at.Nx, at.Nz, p.Centre);
            p.Level = Math.Min(designed, p.Rim - (kind == QuicksandPool ? QuicksandGapM : PoolGapM));
            p.WetCount = at.Flood(p.Ground, p.Centre, p.Level, p.Wet, new int[at.Count], out p.Leaks, out p.Floor);
            return p;
        }

        static void Bed(PoolLattice at, DetailGround ground, List<FeatureEdit> near, float top, float bottom, float[] bed)
        {
            var g = new PoolGround { Heights = new float[at.WideNx * at.WideNz], Lattice = at };
            at.Heights(ground, g.Heights);
            at.Surface(g, new EditArray { Items = near.ToArray() }, top, bottom, bed);
        }

        internal static bool Holds(DetailGround ground, FeatureEdit[] around, FeatureEdit basin)
        {
            float reach = Underground.BasinReach(basin), level = Underground.BasinLevel(basin);
            var at = new PoolLattice(basin.Ax, basin.Az, reach);
            var near = new List<FeatureEdit> { basin };
            foreach (var f in around)
                if (PoolLattice.Shapes(f) && at.Touches(f)) near.Add(f);
            var bed = new float[at.Count];
            Bed(at, ground, near, Underground.BasinTop(basin), basin.Ay - basin.H - basin.R - Underground.PoolSealM, bed);
            return at.Flood(bed, at.Deep(bed, basin.Ax, basin.Az, reach, level), level, new bool[at.Count], new int[at.Count], out bool leaks, out _) > 0 && !leaks;
        }

        static ulong PoolKey(int kind, float x, float z)
        {
            ulong a = (uint)(int)Math.Floor(x * 4f), b = (uint)(int)Math.Floor(z * 4f);
            return Rng.Mix(a ^ (b << 32) ^ Rng.Mix((uint)kind ^ 0x9001CA5EUL));
        }

        static float Spill(float[] ground, int nx, int nz, int start)
        {
            int count = nx * nz;
            var order = new int[count];
            var keys = new float[count];
            var parent = new int[count];
            var edge = new bool[count];
            for (int k = 0; k < count; k++)
            {
                order[k] = k; keys[k] = ground[k]; parent[k] = -1;
                int i = k % nx, j = k / nx;
                edge[k] = i == 0 || j == 0 || i == nx - 1 || j == nz - 1;
            }
            Array.Sort(keys, order);
            int Root(int k)
            {
                while (parent[k] != k) { parent[k] = parent[parent[k]]; k = parent[k]; }
                return k;
            }
            for (int q = 0; q < count; q++)
            {
                int k = order[q], i = k % nx, j = k / nx;
                parent[k] = k;
                for (int d = 0; d < 9; d++)
                {
                    if (d == 4) continue;
                    int ni = i + d % 3 - 1, nj = j + d / 3 - 1;
                    if (ni < 0 || nj < 0 || ni >= nx || nj >= nz) continue;
                    int m = nj * nx + ni;
                    if (parent[m] < 0) continue;
                    int a = Root(k), b = Root(m);
                    if (a == b) continue;
                    parent[b] = a;
                    edge[a] |= edge[b];
                }
                if (parent[start] >= 0 && edge[Root(start)]) return keys[q];
            }
            return float.PositiveInfinity;
        }
    }
}
