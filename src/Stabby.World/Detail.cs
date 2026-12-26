using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class TerrainDetail
    {
        public const float WetFadeCells = 3f, SeaClearM = 3f, SeaRiseM = 15f;

        NearArrays cells;
        NearView view;
        readonly float cm;
        readonly int n;
        DetailArrays arrays;
        int[] starts;
        bool released;

        public TerrainDetail(GeneratedWorld w)
        {
            GenerationOnly.Ran("TerrainDetail.new/1");
            n = w.Config.Size;
            cm = w.Config.CellMeters;
            var h = w.Height;
            float[] amp = null, sea = null, offsets = null;
            byte[] hard = null, bare = null;
            List<RiverPiece> pieces = null;
            var lineStarts = new List<int>();
            var order = new RiverOrder();
            CellMap index = null;
            int[] items = null;
            bool strata = w.Materials != null && w.Materials.Strata.Count > 0;
            Workers.Invoke(
                () => amp = WetDistance(w, false),
                () => sea = WetDistance(w, true),
                () => offsets = strata ? RockMass.Of(w).BandOffsets() : new float[n * n],
                () => hard = strata ? Hard(w) : Array.Empty<byte>(),
                () => bare = strata ? Bare(w) : Array.Empty<byte>(),
                () => { pieces = NearField.Pieces(w, lineStarts, order); NearField.Index(pieces, w.Config.ReferenceLayout.M, w.Config.ReferenceCellMeters, out index, out items); });
            var relief = Relief.Build(w, out var reliefScale);
            var rock = RockDescriptor.Build(w);
            RockFalls.Build(w, ReliefWorld.Of(w, rock.Side), rock.Body, rock.Formation, offsets, out var falls, out var fallTiles);
            int stride = w.Config.ReferenceStride, m = w.Config.ReferenceLayout.M;
            float soft = w.Config.SoftRockSlope * cm * stride;
            Workers.For(0, m, t =>
            {
                for (int s = 0; s < m; s++)
                {
                    int x = s * stride, y = t * stride, i = y * n + x, o = t * m + s;
                    float lo = float.MaxValue, hi = float.MinValue, hc = h[i];
                    if (hc <= 0) { amp[o] = 0; continue; }
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            float k = soft * (dx != 0 && dy != 0 ? 1.41421356f : dx != 0 || dy != 0 ? 1f : 0f);
                            float u = h[Clamp(y + dy * stride) * n + Clamp(x + dx * stride)], v = Math.Max(hc - k, Math.Min(hc + k, u));
                            lo = Math.Min(lo, v); hi = Math.Max(hi, v);
                        }
                    float a = 2f + 0.12f * (hi - lo);
                    a *= Grid.Smoothstep(0.5f, 0.5f + WetFadeCells, amp[o]) * Math.Max(Grid.Smoothstep(0.5f, 0.5f + WetFadeCells, sea[o]), Grid.Smoothstep(SeaClearM, SeaRiseM, hc));
                    if (reliefScale != null) a *= reliefScale[o];
                    amp[o] = Math.Min(a, 40f);
                }
            });
            Dunes.Build(w, index, out var dunes, out var specs);
            if (dunes.Length == n * n)
                for (int o = 0; o < amp.Length; o++) amp[o] *= 1 - (dunes[o / m * stride * n + o % m * stride] & 255) / 255f;
            arrays = new DetailArrays { Amp = amp, Offsets = offsets, Hard = hard, Bare = bare, Pieces = pieces.ToArray(), PieceBins = index.Start, PieceLocal = index.Local, PieceEnds = index.Value, Items = items, Dunes = dunes, DuneSpecs = specs, Relief = relief, RockBody = rock.Body, RockFormation = rock.Formation, RockFalls = falls, RockFallTiles = fallTiles, LakePieces = order.Under.ToArray(), Tints = order.Tints.ToArray(), Spans = order.Spans.ToArray() };
            starts = lineStarts.ToArray();
            cells = Near(w, arrays);
            view = new NearView<NearArrays>(cells);
        }

        public TerrainDetail(GeneratedWorld w, DetailArrays stored)
        {
            n = w.Config.Size;
            cm = w.Config.CellMeters;
            int m = w.Config.ReferenceLayout.M;
            if (stored.Amp.Length != m * m || stored.Offsets.Length != n * n || !CellMap.Fits(m, stored.PieceBins, stored.PieceLocal, stored.PieceEnds) || (stored.Hard.Length != 0 && stored.Hard.Length != n * n) || (stored.Bare.Length != 0 && stored.Bare.Length != n * n) || (stored.Dunes.Length != 0 && stored.Dunes.Length != n * n) || (stored.Relief != null && stored.Relief.Length != 0 && stored.Relief.Length != m * m)
                || stored.Tints.Length != stored.Pieces.Length + stored.LakePieces.Length || !Array.TrueForAll(stored.Spans, p => p.Count > 0 && p.First >= 0 && p.First + p.Count <= stored.Tints.Length))
                throw new FormatException($"stored terrain detail does not fit a {n}x{n} world");
            arrays = stored;
            cells = Near(w, stored);
            view = new NearView<NearArrays>(cells);
        }

        public void Release<T>(GeneratedWorld w, T near) where T : struct, ICountedCells
        {
            var v = new NearView<T>(near);
            if (v.N != n || v.PieceCount != cells.PieceCount || v.DuneCount != cells.DuneCount) throw new ArgumentException("the replacement cells do not match this terrain detail");
            view = v;
            w.Near = v;
            w.Height = null;
            released = true;
            cells = default;
            arrays = null;
        }

        public bool Released => released;
        public NearView View => view;

        public static NearArrays WaterShape(GeneratedWorld w)
        {
            int m = w.Config.ReferenceLayout.M;
            var pieces = NearField.Pieces(w);
            NearField.Index(pieces, m, w.Config.ReferenceCellMeters, out var index, out var items);
            return Near(w, new DetailArrays { Amp = new float[m * m], Offsets = Array.Empty<float>(), Pieces = pieces.ToArray(), PieceBins = index.Start, PieceLocal = index.Local, PieceEnds = index.Value, Items = items });
        }

        static NearArrays Near(GeneratedWorld w, DetailArrays a)
        {
            var j = new Joints(w.Config.Seed);
            j.Regional(w.Materials?.Geology, out float bx, out float bz);
            return new NearArrays(w.Config.Size, w.Config.CellMeters, Rng.Stream(w.Config.Seed, "detail").NextU32(), Rng.Stream(w.Config.Seed, "near-gully").NextU32(), Rng.Stream(w.Config.Seed, "near-rock").NextU32(), Rng.Stream(w.Config.Seed, "near-crag").NextU32(), Rng.Stream(w.Config.Seed, "near-river").NextU32(), Partings.Seed(w.Config.Seed), w.Materials?.Geology?.LayeringBands(NearArrays.LayerStepM) ?? new float[1],
                j.DirX, j.DirZ, bx, bz, w.Height, a.Amp, a.Offsets, a.Hard, a.Bare, a.Pieces, CellMap.Of(w.Config.ReferenceLayout.M, a.PieceBins, a.PieceLocal, a.PieceEnds), a.Items, a.Dunes, a.DuneSpecs, a.Relief, Lakes(w), Levels(w), WallRock.Of(w, a));
        }

        static byte[] Hard(GeneratedWorld w)
        {
            var rock = RockMass.Of(w);
            var h = w.Height;
            var hard = new byte[h.Length];
            Workers.For(0, w.Config.Size, y =>
            {
                for (int i = y * w.Config.Size, e = i + w.Config.Size; i < e; i++)
                    hard[i] = (byte)Math.Round(255f * Math.Max(0f, Math.Min(1f, rock.Hardness(i, h[i]))));
            });
            return hard;
        }

        static byte[] Bare(GeneratedWorld w)
        {
            var soil = GeoFields.Of(w).SoilM;
            var bare = new byte[soil.Length];
            for (int i = 0; i < soil.Length; i++) bare[i] = (byte)Math.Round(255f * (1f - Grid.Smoothstep(NearField.BareThinM, NearField.BareDeepM, soil[i])));
            return bare;
        }

        public float HardAt(float gx, float gy)
        {
            var c = view;
            float x = Math.Max(0, Math.Min(n - 1, gx)), y = Math.Max(0, Math.Min(n - 1, gy));
            int ax = Math.Min(n - 2, (int)x), ay = Math.Min(n - 2, (int)y), i = ay * n + ax;
            float tx = x - ax, ty = y - ay;
            float a = c.Hard(i) + (c.Hard(i + 1) - c.Hard(i)) * tx, b = c.Hard(i + n) + (c.Hard(i + n + 1) - c.Hard(i + n)) * tx;
            return a + (b - a) * ty;
        }

        static float[] Levels(GeneratedWorld w)
        {
            var levels = new float[w.Water == null ? 0 : w.Water.Lakes.Count];
            for (int l = 0; l < levels.Length; l++) levels[l] = w.Water.Lakes[l].Level;
            return levels;
        }

        public static CellMap Lakes(GeneratedWorld w)
        {
            var hy = w.Water;
            if (hy == null || hy.LakeCells == null) return null;
            var cells = new List<int>();
            var ids = new List<int>();
            var cover = hy.CoverCells;
            for (int b = 0; b + 1 < cover.Start.Length; b++)
                for (int k = cover.Start[b]; k < cover.Start[b + 1]; k++) { cells.Add(cover.CellAt(b, k)); ids.Add(cover.Value[k]); }
            for (int l = 0; l < hy.Lakes.Count; l++)
                foreach (int i in hy.Lakes[l].Cells) { cells.Add(i); ids.Add(l); }
            return CellMap.Build(hy.LakeCells.N, cells, ids);
        }

        public DetailArrays Arrays => arrays;

        public int[] PieceStarts => starts;

        public int Size => n;
        public float CellMeters => cm;
        public NearArrays Cells => released ? throw new InvalidOperationException("the terrain detail was released after loading; read it through View") : cells;
        public uint Seed => view.Seed;
        public uint GullySeed => view.GullySeed;
        public uint RockSeed => view.RockSeed;
        public uint CragSeed => view.CragSeed;
        public float Height(int cell) => view.Height(cell);
        public float Amplitude(int cell) => view.Amp(NodeLayout.Nearest(n, WorldConfig.ReferenceStrideFor(cm), cell));
        public float Outcrop(int cell) => NearField.OutcropWeight(view.Bare(cell), view.Hard(cell));
        public float OutcropAt(float x, float z) => NearField.OutcropAt(Cells, x, z);
        public float[] Offsets => released ? null : cells.Offsets;
        public bool Wall(float x, float z, ref ReliefTile tile) => view.Wall(x, z, ref tile);
        public bool Rock(float x, float z, ref ReliefTile tile) => view.Rock(x, z, ref tile);

        const int MemoBits = 16;
        static int serial;
        [NonSerialized] int id;
        [NonSerialized] public bool Memoize;

        struct Memo
        {
            public long Key;
            public int Id;
            public float Value;
        }

        [ThreadStatic] static Memo[] memo;

        public float Sample(float x, float z)
        {
            if (!Memoize) return view.Sample(x, z);
            long key = ((long)BitConverter.SingleToInt32Bits(x) << 32) | (uint)BitConverter.SingleToInt32Bits(z);
            var m = memo ??= new Memo[1 << MemoBits];
            ulong hsh = (ulong)key * 0x9E3779B97F4A7C15UL;
            ref var e = ref m[(int)(hsh >> (64 - MemoBits))];
            int me = id;
            if (me == 0)
            {
                System.Threading.Interlocked.CompareExchange(ref id, System.Threading.Interlocked.Increment(ref serial), 0);
                me = id;
            }
            if (e.Id == me && e.Key == key) return e.Value;
            float v = view.Sample(x, z);
            e.Key = key;
            e.Id = me;
            e.Value = v;
            return v;
        }
        public float Smooth(float x, float z) => view.Smooth(x, z);
        public float Fill(float x, float z) => view.Fill(x, z);
        public float HeightAt(float gx, float gy) => Sample(gx * cm, gy * cm);
        public float DuneAt(float x, float z) => view.DuneAt(x, z);
        public bool HasDunes => view.DuneCount > 0;
        public int DunePack(int cell) => view.Dune(cell);

        public bool DuneNear(float x0, float z0, float x1, float z1)
        {
            var c = view;
            if (c.DuneCount == 0) return false;
            int a0 = Math.Max(0, (int)Math.Floor(x0 / cm)), a1 = Math.Min(n - 1, (int)Math.Ceiling(x1 / cm));
            int b0 = Math.Max(0, (int)Math.Floor(z0 / cm)), b1 = Math.Min(n - 1, (int)Math.Ceiling(z1 / cm));
            for (int y = b0; y <= b1; y++)
                for (int x = a0; x <= a1; x++)
                    if (c.Dune(y * n + x) != 0) return true;
            return false;
        }

        public void ChunkRange<TEdits>(TEdits edits, float x0, float z0, float size, float pad, out float lo, out float hi) where TEdits : struct, IEditList
        {
            view.Range(x0, z0, x0 + size, z0 + size, out lo, out hi);
            Fallbacks.Add(Fallbacks.EditChecks, edits.Count);
            for (int q = 0, count = edits.Count; q < count; q++)
            {
                var e = edits.At(q);
                if (e.MaxX < x0 || e.MinX > x0 + size || e.MaxZ < z0 || e.MinZ > z0 + size) continue;
                lo = Math.Min(lo, e.MinY); hi = Math.Max(hi, e.MaxY);
            }
            lo -= pad; hi += pad;
        }

        int Clamp(int v) => v < 0 ? 0 : v >= n ? n - 1 : v;

        static float[] WetDistance(GeneratedWorld w, bool sea)
        {
            int size = w.Config.Size, stride = w.Config.ReferenceStride, n = w.Config.ReferenceLayout.M;
            var d = new float[n * n];
            for (int i = 0; i < d.Length; i++) d[i] = float.MaxValue;
            void Wet(int i)
            {
                int x = i % size, y = i / size;
                for (int t = y / stride; t <= Math.Min((y + stride - 1) / stride, n - 1); t++)
                    for (int s = x / stride; s <= Math.Min((x + stride - 1) / stride, n - 1); s++) d[t * n + s] = 0f;
            }
            for (int i = 0; sea && i < size * size; i++) if (w.Sea[i]) Wet(i);
            if (!sea && w.Water != null)
                foreach (var lake in w.Water.Lakes)
                    foreach (int i in lake.Cells) Wet(i);
            for (int pass = 0; pass < 2; pass++)
            {
                int start = pass == 0 ? 0 : n * n - 1, step = pass == 0 ? 1 : -1;
                for (int i = start; i >= 0 && i < n * n; i += step)
                {
                    int x = i % n, y = i / n;
                    for (int k = 0; k < 8; k++)
                    {
                        bool back = Grid.DY[k] < 0 || (Grid.DY[k] == 0 && Grid.DX[k] < 0);
                        if (back != (pass == 0)) continue;
                        int nx = x + Grid.DX[k], ny = y + Grid.DY[k];
                        if (nx < 0 || ny < 0 || nx >= n || ny >= n) continue;
                        float v = d[ny * n + nx];
                        if (v != float.MaxValue) d[i] = Math.Min(d[i], v + Grid.Dist[k]);
                    }
                }
            }
            return d;
        }
    }

    public interface ICountedCells : INearCells
    {
        int PieceCount { get; }
        int DuneCount { get; }
        bool Wall(float x, float z, ref ReliefTile tile);
        bool Rock(float x, float z, ref ReliefTile tile);
        int LakeAt(int k);
    }

    public abstract class NearView
    {
        public abstract int N { get; }
        public abstract float CellMeters { get; }
        public abstract uint Seed { get; }
        public abstract uint GullySeed { get; }
        public abstract uint RockSeed { get; }
        public abstract uint CragSeed { get; }
        public abstract int PieceCount { get; }
        public abstract int DuneCount { get; }
        public abstract float Height(int i);
        public abstract float Amp(int i);
        public abstract float Hard(int i);
        public abstract float Bare(int i);
        public abstract int Dune(int i);
        public abstract RiverPiece Piece(int p);
        public abstract float Sample(float x, float z);
        public abstract float Fill(float x, float z);
        public abstract float Smooth(float x, float z);
        public abstract float DuneAt(float x, float z);
        public abstract bool Wall(float x, float z, ref ReliefTile tile);
        public abstract bool Rock(float x, float z, ref ReliefTile tile);
        public abstract void Range(float x0, float z0, float x1, float z1, out float lo, out float hi);
        public abstract void CellRange(int cell, out float h, out float top, out float amp, out float wlo, out float whi);
        public abstract bool Nearest(float x, float z, out RiverPiece q, out float d, out float t);
        public abstract TResult Run<TResult>(INearWork<TResult> work);
    }

    public interface INearWork<TResult>
    {
        TResult Run<T>(T cells) where T : struct, INearCells;
    }

    public sealed class NearView<T> : NearView where T : struct, ICountedCells
    {
        readonly T c;

        public NearView(T cells) { c = cells; }

        public T Cells => c;
        public override int N => c.N;
        public override float CellMeters => c.CellMeters;
        public override uint Seed => c.Seed;
        public override uint GullySeed => c.GullySeed;
        public override uint RockSeed => c.RockSeed;
        public override uint CragSeed => c.CragSeed;
        public override int PieceCount => c.PieceCount;
        public override int DuneCount => c.DuneCount;
        public override float Height(int i) => c.Height(i);
        public override float Amp(int i) => c.Amp(i);
        public override float Hard(int i) => c.Hard(i);
        public override float Bare(int i) => c.Bare(i);
        public override int Dune(int i) => c.Dune(i);
        public override RiverPiece Piece(int p) => c.Piece(p);
        public override float Sample(float x, float z) => NearField.Sample(c, x, z);
        public override float Fill(float x, float z) => NearField.Fill(c, x, z);
        public override float Smooth(float x, float z) => NearField.Smooth(c, x, z);
        public override float DuneAt(float x, float z) => Dunes.At(c, x, z);
        public override bool Wall(float x, float z, ref ReliefTile tile) => c.Wall(x, z, ref tile);
        public override bool Rock(float x, float z, ref ReliefTile tile) => c.Rock(x, z, ref tile);
        public override void Range(float x0, float z0, float x1, float z1, out float lo, out float hi) => NearField.Range(c, x0, z0, x1, z1, out lo, out hi);
        public override void CellRange(int cell, out float h, out float top, out float amp, out float wlo, out float whi) => NearField.CellRange(c, cell, out h, out top, out amp, out wlo, out whi);
        public override bool Nearest(float x, float z, out RiverPiece q, out float d, out float t) => BankSites.Nearest(c, x, z, out q, out d, out t);
        public override TResult Run<TResult>(INearWork<TResult> work) => work.Run(c);
    }

    public readonly struct NearArrays : ICountedCells
    {
        readonly float[] h, amp, off;
        readonly byte[] hard, bare;
        readonly RiverPiece[] pieces;
        readonly CellMap pieceMap;
        readonly int[] items;
        readonly ushort[] dunes;
        readonly DuneSpec[] specs;
        readonly byte[] relief;
        readonly CellMap lake;
        readonly WallRock wall;
        readonly float[] levels;
        readonly int n;
        readonly float cm;
        readonly uint seed, gully, rock, crag, river, parting;
        readonly float jax, jaz, jbx, jbz;
        readonly float[] layering;
        public const float LayerStepM = 1f;

        public NearArrays(int n, float cm, uint seed, uint gully, uint rock, uint crag, uint river, uint parting, float[] layering, float jax, float jaz, float jbx, float jbz, float[] h, float[] amp, float[] off, byte[] hard, byte[] bare, RiverPiece[] pieces, CellMap pieceMap, int[] items, ushort[] dunes, DuneSpec[] specs, byte[] relief, CellMap lake, float[] levels, WallRock wall)
        {
            this.n = n; this.cm = cm; this.seed = seed; this.gully = gully; this.rock = rock; this.crag = crag; this.river = river; this.parting = parting; this.layering = layering;
            this.jax = jax; this.jaz = jaz; this.jbx = jbx; this.jbz = jbz;
            this.h = h; this.amp = amp; this.off = off; this.hard = hard ?? Array.Empty<byte>(); this.bare = bare ?? Array.Empty<byte>();
            this.pieces = pieces; this.pieceMap = pieceMap; this.items = items;
            this.dunes = dunes ?? Array.Empty<ushort>(); this.specs = specs ?? Array.Empty<DuneSpec>();
            this.relief = relief ?? Array.Empty<byte>();
            this.lake = lake; this.levels = levels; this.wall = wall;
        }

        public int N => n;
        public float CellMeters => cm;
        public uint Seed => seed;
        public uint GullySeed => gully;
        public uint RockSeed => rock;
        public uint CragSeed => crag;
        public uint RiverSeed => river;
        public uint PartingSeed => parting;
        public float Layering(float z) => layering[Math.Clamp((int)(z / LayerStepM), 0, layering.Length - 1)];
        public int LayerCount => layering.Length;
        public float LayerAt(int k) => layering[k];
        public float JointAx => jax;
        public float JointAz => jaz;
        public float JointBx => jbx;
        public float JointBz => jbz;
        public int PieceCount => pieces.Length;
        public int IndexLength => items.Length;
        public float Height(int i) => h[i];
        public float Amp(int i) => amp[i];
        public int AmpCount => amp.Length;
        public float Offset(int i) => off[i];
        public float[] Offsets => off;
        public int HardCount => hard.Length;
        public byte HardByte(int i) => hard[i];
        public float Hard(int i) => hard.Length == 0 ? NearField.NoHard : hard[i] * (1f / 255f);
        public int BareCount => bare.Length;
        public byte BareByte(int i) => bare[i];
        public float Bare(int i) => bare.Length == 0 ? 0 : bare[i] * (1f / 255f);
        public int PieceBins => pieceMap.Slot.Length;
        public int PieceWords => pieceMap.Bits.Length;
        public int PieceCells => pieceMap.Count;
        public int PieceSlot(int bin) => pieceMap.Slot[bin];
        public ulong PieceBits(int word) => pieceMap.Bits[word];
        public int PieceBase(int word) => pieceMap.Base[word];
        public int PieceEnd(int k) => pieceMap.Value[k];
        public bool HasPiece(int cell) => pieceMap.Has(NodeLayout.Nearest(n, WorldConfig.ReferenceStrideFor(cm), cell));
        public int PieceAt(int k) => items[k];
        public RiverPiece Piece(int p) => pieces[p];
        public int DuneCount => dunes.Length;
        public bool Wall(float x, float z, ref ReliefTile tile) => wall != null && wall.Under(new NearColumns<NearArrays> { Cells = this, StepM = NearField.NodeStep(0) }, NearField.NodeStep(0), x, z, ref tile);
        public bool Rock(float x, float z, ref ReliefTile tile) => wall != null && wall.Read(new NearColumns<NearArrays> { Cells = this, StepM = NearField.NodeStep(0) }, NearField.NodeStep(0), x, z, ref tile);
        public int SpecCount => specs.Length;
        public int Dune(int i) => dunes.Length == 0 ? 0 : dunes[i];
        public DuneSpec DuneRegion(int r) => specs[r];
        public int ReliefCount => relief.Length;
        public int Relief(int i) => relief.Length == 0 ? 0 : relief[i];
        public int LakeBins => lake == null ? 0 : lake.Slot.Length;
        public int LakeWords => lake == null ? 0 : lake.Bits.Length;
        public int LakeCount => lake == null ? 0 : lake.Count;
        public int LakeSlot(int bin) => lake.Slot[bin];
        public ulong LakeBits(int word) => lake.Bits[word];
        public int LakeBase(int word) => lake.Base[word];
        public int LakeAt(int k) => lake.Value[k];
        public float LakeValue(int k) => levels[lake.Value[k]];
    }
}

namespace Stabby.World
{
    public static class Detail
    {
        public const float ReferenceLines = 1080f;
        public const float ReferenceFov = 60f;
        public const float Hysteresis = 0.15f;
        public const float CrossfadeSeconds = 0.75f;
        public const float MaxZoom = 1.5f;
        public const float ReferencePixelsPerMetre = 935.3074f;

        public static float PixelsPerMetreAt(float fovDegrees)
        {
            double f = Math.Min(Math.Max(fovDegrees, 5f), 170f) * Math.PI / 360.0;
            return (float)(ReferenceLines / (2.0 * Math.Tan(f)));
        }

        public static float ScreenSize(float sizeM, float distanceM, float pixelsPerMetre) =>
            sizeM / Math.Max(distanceM, 0.01f) * pixelsPerMetre;

        public static float Reach(float sizeM, float pixels, float pixelsPerMetre) =>
            sizeM * pixelsPerMetre / Math.Max(pixels, 1e-3f);

        public static float SimulationReach(float sizeM, float pixels) => Reach(sizeM, pixels, ReferencePixelsPerMetre);

        public const float SizeClassSpan = 2f;

        public static int SizeClasses(float minM, float maxM) =>
            minM > 0f && maxM > minM ? (int)Math.Ceiling(FMath.Log(maxM / minM) / FMath.Log(SizeClassSpan) - 1e-3) : 1;

        public static float SizeClassTop(float minM, float maxM, int classes, int k) =>
            k == 0 ? maxM : maxM * (float)FMath.Pow(minM / maxM, (double)k / classes);

        public const int ImpostorGutter = 4;

        public static float RenderedPixels(float lines, float renderScale, float quality) =>
            lines * renderScale / (ReferenceLines * Math.Max(quality, 0.1f));

        public static int ImpostorCell(float switchPixels, float rendered) =>
            (int)Math.Ceiling(switchPixels * rendered) + ImpostorGutter;

        public struct Thresholds
        {
            public float Near, Mid, Far;

            public Thresholds(float near, float mid, float far) { Near = near; Mid = mid; Far = far; }

            public Thresholds Scaled(float quality)
            {
                float q = Math.Max(quality, 0.1f);
                return new Thresholds(Near / q, Mid / q, Far / q);
            }
        }

        public static int Tier(float pixels, in Thresholds t, int previous)
        {
            int plain = pixels > t.Near ? 0 : pixels > t.Mid ? 1 : pixels > t.Far ? 2 : 3;
            if (previous < 0 || plain <= previous) return plain;
            float k = 1f - Hysteresis;
            int held = pixels > t.Near * k ? 0 : pixels > t.Mid * k ? 1 : pixels > t.Far * k ? 2 : 3;
            return Math.Max(held, previous);
        }

        public const int ShadowCascade = 0, ShadowLow = 1, ShadowNone = 2, ShadowFarMap = 3, ShadowCanopy = 4;
        public const int AnimFull = 0, AnimDecimated = 1, AnimSway = 2, AnimFrozen = 3;
        public const int LightShadowed = 0, LightUnshadowed = 1, LightGlow = 2, LightEmissive = 3;
        public const int GeometryGone = 3;
        public const float Never = float.MaxValue;

        public struct Rule
        {
            public Thresholds Geometry, Animation, Light;
            public float ShadowCascadePixels, ShadowPixels;

            public Rule(Thresholds geometry, float shadowCascadePixels, float shadowPixels, Thresholds animation, Thresholds light)
            {
                Geometry = geometry;
                ShadowCascadePixels = shadowCascadePixels;
                ShadowPixels = shadowPixels;
                Animation = animation;
                Light = light;
            }

            public static Rule LightOnly(in Thresholds light)
            {
                var never = new Thresholds(Never, Never, Never);
                return new Rule(never, Never, Never, never, light);
            }
        }

        public struct Decision
        {
            public ushort Bits;

            public Decision(int geometry, int shadow, int animation, int light) =>
                Bits = (ushort)((geometry & 3 | (shadow & 7) << 2 | (animation & 3) << 5 | (light & 3) << 7) + 1);

            public bool IsFirst => Bits == 0;
            public int Geometry => IsFirst ? -1 : Bits - 1 & 3;
            public int Shadow => IsFirst ? -1 : Bits - 1 >> 2 & 7;
            public int Animation => IsFirst ? -1 : Bits - 1 >> 5 & 3;
            public int Light => IsFirst ? -1 : Bits - 1 >> 7 & 3;
            public bool Casts => !IsFirst && Shadow < ShadowNone;
        }

        public static Decision Decide(in Rule rule, float sizeM, float distanceM, float pixelsPerMetre, float quality, Decision previous) =>
            Decide(rule, sizeM, distanceM, pixelsPerMetre, quality, default, previous);

        public static Decision Decide(in Rule rule, float sizeM, float distanceM, float pixelsPerMetre, float quality, in ShadowMap map, Decision previous)
        {
            float px = ScreenSize(sizeM, distanceM, pixelsPerMetre);
            int geometry = Tier(px, rule.Geometry.Scaled(quality), previous.Geometry);
            int shadow = geometry == GeometryGone ? ShadowNone : ShadowTier(px, sizeM, distanceM, rule, map, quality, previous.Shadow);
            int animation = Tier(px, rule.Animation.Scaled(quality), previous.Animation);
            int light = Tier(px, rule.Light.Scaled(quality), previous.Light);
            return new Decision(geometry, shadow, animation, light);
        }

        static int ShadowTier(float px, float sizeM, float distanceM, in Rule rule, in ShadowMap map, float quality, int previous)
        {
            if (rule.ShadowPixels >= Never) return ShadowNone;
            bool cast = previous == ShadowCascade || previous == ShadowLow;
            float q = Math.Max(quality, 0.1f);
            if (!Holds(px, rule.ShadowPixels / q, cast || previous == ShadowFarMap)) return ShadowNone;
            if (map.Count > 0 && map.Range > 0 && distanceM >= map.Range * (cast ? 1f / (1f - Hysteresis) : 1f)) return ShadowFarMap;
            if (!map.Holds(sizeM, distanceM, quality, cast)) return ShadowNone;
            return rule.ShadowCascadePixels < Never && Holds(px, rule.ShadowCascadePixels / q, previous == ShadowCascade) ? ShadowCascade : ShadowLow;
        }

        public static int TexelGeometry(float sizeM, int cascade, in Thresholds t, in ShadowMap map, int previous) =>
            cascade <= 0 ? 0 : Math.Min(Tier(sizeM / Math.Max(map.Texel(cascade), 1e-3f), t, previous), GeometryGone - 1);

        public static int ShadowGeometry(int camera, int texel) => Math.Max(camera, texel);

        public struct ShadowMap
        {
            public int Count;
            public float Range, Far0, Far1, Far2, Texel0, Texel1, Texel2, Texel3, Texels;

            public static ShadowMap Build(in Cascades c, float rangeM, int tileTexels, float pixelsPerMetre, float aspect, float texels)
            {
                var m = new ShadowMap { Count = Math.Max(c.Count, 1), Range = rangeM, Texels = texels };
                float spread = Spread(pixelsPerMetre, aspect);
                float res = Math.Max(tileTexels, 1);
                m.Far0 = m.Count > 1 ? c.Split1 * rangeM : rangeM;
                m.Far1 = m.Count > 2 ? c.Split2 * rangeM : rangeM;
                m.Far2 = m.Count > 3 ? c.Split3 * rangeM : rangeM;
                m.Texel0 = SliceTexel(0, m.Far0, spread, res);
                m.Texel1 = SliceTexel(m.Far0, m.Far1, spread, res);
                m.Texel2 = SliceTexel(m.Far1, m.Far2, spread, res);
                m.Texel3 = SliceTexel(m.Far2, rangeM, spread, res);
                return m;
            }

            public static float Spread(float pixelsPerMetre, float aspect)
            {
                float tanY = 0.5f * ReferenceLines / Math.Max(pixelsPerMetre, 1e-3f);
                return (float)Math.Sqrt(tanY * tanY * (1f + aspect * aspect));
            }

            public static float SliceTexel(float near, float far, float spread, float res)
            {
                if (far <= near) return 0;
                float a = near * spread, b = far * spread;
                float z = Math.Min(Math.Max((b * b - a * a + far * far - near * near) / (2f * (far - near)), near), far);
                float r = Math.Max((float)Math.Sqrt(a * a + (z - near) * (z - near)), (float)Math.Sqrt(b * b + (far - z) * (far - z)));
                return 2f * r / res;
            }

            public float Texel(int cascade) => cascade <= 0 ? Texel0 : cascade == 1 ? Texel1 : cascade == 2 ? Texel2 : Texel3;

            public float TexelAt(float distanceM) => Count <= 0 ? 0 : Slice(Math.Min(distanceM, Range));

            float Slice(float distanceM) =>
                distanceM <= Far0 ? Texel0 : distanceM <= Far1 ? Texel1 : distanceM <= Far2 ? Texel2 : Texel3;

            public bool Holds(float sizeM, float distanceM, float quality, bool was)
            {
                if (Count <= 0 || Texels <= 0) return true;
                float d = Math.Min(distanceM, Range);
                float boundary = TexelAt(d) * Texels / Math.Max(quality, 0.1f);
                return Detail.Holds(ScreenSize(sizeM, d, ReferencePixelsPerMetre), ScreenSize(boundary, d, ReferencePixelsPerMetre), was);
            }
        }

        public static float ShadowReach(float sizeM, in Rule rule, float pixelsPerMetre, float quality) =>
            rule.ShadowPixels >= Never ? 0 : Reach(sizeM, rule.ShadowPixels / Math.Max(quality, 0.1f), pixelsPerMetre);

        public static float CascadeReach(float sizeM, in Rule rule, float pixelsPerMetre, float quality) =>
            rule.ShadowCascadePixels >= Never ? 0 : Reach(sizeM, rule.ShadowCascadePixels / Math.Max(quality, 0.1f), pixelsPerMetre);

        public struct ShadowSpan
        {
            public float Near, Range;

            public void Add(float sizeM, in Rule rule, float pixelsPerMetre, float quality)
            {
                float far = ShadowReach(sizeM, rule, pixelsPerMetre, quality) / (1f - Hysteresis);
                if (far <= 0) return;
                Range = Math.Max(Range, far);
                float near = CascadeReach(sizeM, rule, pixelsPerMetre, quality);
                if (near > 0) Near = Near > 0 ? Math.Min(Near, near) : near;
            }
        }

        public const float RangeStep = 1.0905077f;

        public static float SnapRange(float range, float previous)
        {
            if (range <= 0) return 0;
            if (previous > 0 && range <= previous && range > previous * (1f - Hysteresis)) return previous;
            float steps = (float)Math.Ceiling(FMath.Log(range) / FMath.Log(RangeStep));
            return (float)FMath.Pow(RangeStep, steps);
        }

        public struct Cascades
        {
            public int Count;
            public float Split1, Split2, Split3;
        }

        public static Cascades CascadeSplits(float nearM, float rangeM)
        {
            float ratio = Math.Max(rangeM / Math.Max(nearM, 1e-3f), 4f);
            return new Cascades { Count = 2, Split1 = (float)FMath.Pow(1.0 / ratio, 0.5) };
        }

        public const float ShadowTexelBudgetPixels = 5.4f;

        public static float CascadeSplitM(float nearM, float rangeM) => CascadeSplits(nearM, rangeM).Split1 * rangeM;

        public static float CapRange(float nearM, float rangeM, int tileTexels, float pixelsPerMetre, float aspect, float budgetPixels)
        {
            if (rangeM <= 0) return 0;
            float split = CascadeSplitM(nearM, rangeM), spread = ShadowMap.Spread(pixelsPerMetre, aspect), res = Math.Max(tileTexels, 1);
            float lo = 2f * split, hi = rangeM;
            if (lo >= hi || LastTexelPixels(split, hi, spread, res) <= budgetPixels) return rangeM;
            if (LastTexelPixels(split, lo, spread, res) > budgetPixels) return lo;
            for (int k = 0; k < 24; k++)
            {
                float mid = 0.5f * (lo + hi);
                if (LastTexelPixels(split, mid, spread, res) <= budgetPixels) lo = mid; else hi = mid;
            }
            return lo;
        }

        static float LastTexelPixels(float split, float range, float spread, float res) =>
            ScreenSize(ShadowMap.SliceTexel(split, range, spread, res), split, ReferencePixelsPerMetre);

        public static Cascades CascadeSplits(float nearM, float rangeM, float cappedM)
        {
            if (cappedM <= 0 || cappedM >= rangeM) return CascadeSplits(nearM, rangeM);
            return new Cascades { Count = 2, Split1 = Math.Min(CascadeSplitM(nearM, rangeM) / cappedM, 0.5f) };
        }

        public static bool Holds(float value, float boundary, bool was) =>
            value > boundary || was && value > boundary * (1f - Hysteresis);

        public static float Crossfade(float value, float from, float to)
        {
            float t = Math.Min(Math.Max((value - from) / (to - from), 0f), 1f);
            return t * t * (3f - 2f * t);
        }

        public const float SlackRelative = 1e-5f, SlackAbsolute = 1e-4f, SlackRound = 1e-3f;

        public static float TierSlack(float px, in Thresholds t)
        {
            float k = 1f - Hysteresis;
            float a = Math.Min(Math.Abs(px - t.Near), Math.Abs(px - t.Near * k));
            float b = Math.Min(Math.Abs(px - t.Mid), Math.Abs(px - t.Mid * k));
            float c = Math.Min(Math.Abs(px - t.Far), Math.Abs(px - t.Far * k));
            return Math.Min(a, Math.Min(b, c));
        }

        public static float PixelSlack(in Rule rule, float px, float quality)
        {
            float s = Math.Min(TierSlack(px, rule.Geometry.Scaled(quality)), Math.Min(TierSlack(px, rule.Animation.Scaled(quality)), TierSlack(px, rule.Light.Scaled(quality))));
            if (rule.ShadowPixels >= Never) return s;
            float q = Math.Max(quality, 0.1f), k = 1f - Hysteresis;
            float a = rule.ShadowPixels / q;
            s = Math.Min(s, Math.Min(Math.Abs(px - a), Math.Abs(px - a * k)));
            if (rule.ShadowCascadePixels >= Never) return s;
            float b = rule.ShadowCascadePixels / q;
            return Math.Min(s, Math.Min(Math.Abs(px - b), Math.Abs(px - b * k)));
        }

        public static float MapSlack(in Rule rule, float sizeM, float distanceM, float quality, in ShadowMap map)
        {
            if (rule.ShadowPixels >= Never || map.Count <= 0) return Never;
            float d = distanceM, k = 1f - Hysteresis;
            float far = map.Range > 0 ? Math.Min(Math.Abs(d - map.Range), Math.Abs(d - map.Range / k)) : Never;
            if (map.Texels <= 0) return far;
            float b = map.TexelAt(distanceM) * map.Texels / Math.Max(quality, 0.1f);
            if (Math.Abs(sizeM - b) <= 1e-4f * b || Math.Abs(sizeM - b * k) <= 1e-4f * b) return 0;
            return Math.Min(Math.Min(Math.Abs(d - map.Far0), Math.Abs(d - map.Far1)), Math.Min(Math.Abs(d - map.Far2), far));
        }

        public static float Metres(float pixelSlack, float px, float distanceM)
        {
            if (distanceM < 1f) return 0;
            return pixelSlack >= 1e30f ? distanceM : distanceM * pixelSlack / (px + pixelSlack);
        }

        public static float Margin(float metres, float distanceM) =>
            distanceM < 1f ? 0 : Math.Max(metres - SlackRelative * distanceM - SlackAbsolute, 0f);

        public static float DecideSlack(in Rule rule, float sizeM, float distanceM, float pixelsPerMetre, float quality, in ShadowMap map)
        {
            float px = ScreenSize(sizeM, distanceM, pixelsPerMetre);
            return Margin(Math.Min(Metres(PixelSlack(rule, px, quality), px, distanceM), MapSlack(rule, sizeM, distanceM, quality, map)), distanceM);
        }

        public struct FadeSlack
        {
            public float Edge, Slope;

            public static FadeSlack Start => new FadeSlack { Edge = Never };

            public void Add(float px, float from, float to)
            {
                float lo = Math.Min(from, to), hi = Math.Max(from, to);
                if (px <= lo || px >= hi) Edge = Math.Min(Edge, Math.Min(Math.Abs(px - lo), Math.Abs(px - hi)));
                else Slope += 24f / (hi - lo);
            }

            public float Pixels(float sixteenths)
            {
                if (Slope <= 0) return Edge;
                float f = sixteenths - (float)Math.Floor(sixteenths);
                return Math.Min(Edge, Math.Max((Math.Abs(f - 0.5f) - SlackRound) / Slope, 0f));
            }
        }
    }
}
