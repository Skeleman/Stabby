using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Stabby.World;

namespace Stabby.Cli;

static class PlayTimes
{
    public const int Probes = 3000, Rounds = 7;

    interface IHeights { float Get(int i); }

    readonly struct Floats : IHeights
    {
        readonly float[] h;
        public Floats(float[] h) { this.h = h; }
        public float Get(int i) => h[i];
    }

    readonly struct RawFloats : IHeights
    {
        readonly float[] h;
        public RawFloats(float[] h) { this.h = h; }
        public float Get(int i) => Raw(h, i);
    }

    readonly struct RawCodes : IHeights
    {
        readonly ushort[] code;
        readonly int[] low;
        readonly double step;
        readonly int shift;
        public RawCodes(ushort[] code, int[] low, double step, int shift) { this.code = code; this.low = low; this.step = step; this.shift = shift; }
        public float Get(int i) => (float)((Raw(low, i >> shift) + Raw(code, i)) * step);
    }

    readonly struct RawQuotients : IHeights
    {
        readonly ushort[] code;
        readonly int[] low;
        readonly float per;
        readonly int shift;
        public RawQuotients(ushort[] code, int[] low, double step, int shift) { this.code = code; this.low = low; per = (float)(1 / step); this.shift = shift; }
        public float Get(int i) => (Raw(low, i >> shift) + Raw(code, i)) / per;
    }

    static T Raw<T>(T[] a, int i) => Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(a), i);

    readonly struct Played<T> : ICountedCells where T : struct, IHeights
    {
        public readonly NearArrays C;
        readonly T heights;
        public Played(NearArrays c, T heights) { C = c; this.heights = heights; }
        public float Height(int i) => heights.Get(i);
        public int N => C.N;
        public int LakeAt(int k) => C.LakeAt(k);
        public float CellMeters => C.CellMeters;
        public uint Seed => C.Seed;
        public uint GullySeed => C.GullySeed;
        public uint RockSeed => C.RockSeed;
        public uint CragSeed => C.CragSeed;
        public uint RiverSeed => C.RiverSeed;
        public uint PartingSeed => C.PartingSeed;
        public float Layering(float z) => C.Layering(z);
        public float JointAx => C.JointAx;
        public float JointAz => C.JointAz;
        public float JointBx => C.JointBx;
        public float JointBz => C.JointBz;
        public float Amp(int i) => C.Amp(i);
        public float Offset(int i) => C.Offset(i);
        public float Hard(int i) => C.Hard(i);
        public float Bare(int i) => C.Bare(i);
        public int PieceSlot(int bin) => C.PieceSlot(bin);
        public ulong PieceBits(int word) => C.PieceBits(word);
        public int PieceBase(int word) => C.PieceBase(word);
        public int PieceEnd(int k) => C.PieceEnd(k);
        public int PieceAt(int k) => C.PieceAt(k);
        public RiverPiece Piece(int p) => C.Piece(p);
        public int Dune(int i) => C.Dune(i);
        public DuneSpec DuneRegion(int r) => C.DuneRegion(r);
        public int Relief(int i) => C.Relief(i);
        public int LakeBins => C.LakeBins;
        public int LakeSlot(int bin) => C.LakeSlot(bin);
        public ulong LakeBits(int word) => C.LakeBits(word);
        public int LakeBase(int word) => C.LakeBase(word);
        public float LakeValue(int k) => C.LakeValue(k);
        public int PieceCount => C.PieceCount;
        public int DuneCount => C.DuneCount;
        public bool Wall(float x, float z, ref ReliefTile tile) => C.Wall(x, z, ref tile);
        public bool Rock(float x, float z, ref ReliefTile tile) => C.Rock(x, z, ref tile);
    }

    struct Columns<T> : IColumnField, IGroundHeight where T : struct, IHeights
    {
        public Played<T> C;
        public float StepM;
        public float Height(int i, int k) => At(i * StepM, k * StepM);
        public float At(float x, float z) => Math.Max(0f, NearField.Sample(C, x, z));
        public float HeightAt(float x, float z) => At(x, z);
        public bool Relief(float x, float z, ref ReliefTile tile) => false;
        public bool Rock(float x, float z, ref ReliefTile tile) => false;
    }

    struct Bare : IEditCells<EditArray>
    {
        public EditArray Cell(float x, float z) => default;
    }

    static readonly double[] Shares = [0.5, 0.99];
    static double sum;

    static Action<int>[] Jobs<T>(NearArrays c, T h, (float X, float Z)[] at) where T : struct, IHeights
    {
        float s = Features.LatticeStepM, fine = 0.5f * NearField.NodeStep(0);
        var g = new Columns<T> { C = new Played<T>(c, h), StepM = fine };
        return
        [
            k =>
            {
                float t = 0;
                uint r = (uint)k * 2654435761u + 1;
                for (int q = 0; q < 64; q++)
                {
                    r ^= r << 13; r ^= r >> 17; r ^= r << 5;
                    t += NearField.Sample(g.C, at[k].X + (r & 1023) * 0.1f, at[k].Z + (r >> 22) * 0.1f);
                }
                sum += t;
            },
            k =>
            {
                var sink = new NetsBuffers();
                SurfaceNets.Heightfield(g, new NetsChunk { X0 = (int)(at[k].X / fine), Z0 = (int)(at[k].Z / fine), Cells = 16, StepM = fine }, ref sink);
                sum += sink.Verts.Count;
            },
            k =>
            {
                float x = at[k].X, z = at[k].Z, y = g.HeightAt(x, z);
                for (int q = 0; q < 16; q++) Walk.Step(g, default(EditArray), s, ref x, ref y, ref z, 0.12f, 0.05f, 0.4f);
                sum += y;
            },
            k =>
            {
                float x = at[k].X, z = at[k].Z, a = k * 0.7f, p = 0.05f + k % 7 * 0.1f;
                for (int q = 0; q < 4; q++, a += 1.5f)
                    sum += CameraBoom.Clear<Columns<T>, Bare, EditArray, NoColumns>(g, default, default, s, x, g.HeightAt(x, z) + 1.6f, z, MathF.Cos(a) * MathF.Cos(p), MathF.Sin(p), MathF.Sin(a) * MathF.Cos(p), 5.5f, 1.2f, 0.5f, 48);
            },
        ];
    }

    static readonly string[] Names = { "sample", "mesh", "step", "ray" };
    static readonly int[] Per = { 64, 1, 16, 4 };

    static long[] Percentiles(long[] t, int per)
    {
        var s = (long[])t.Clone();
        Array.Sort(s);
        return [.. Shares.Select(p => (long)(s[(int)(p * (s.Length - 1))] * 1e9 / Stopwatch.Frequency / per))];
    }

    public static (int[] Low, ushort[] Code) Encode(float[] h, double step, int run)
    {
        var low = new int[(h.Length + run - 1) / run];
        var code = new ushort[h.Length];
        for (int s = 0; s < low.Length; s++)
        {
            int min = int.MaxValue, end = Math.Min(h.Length, s * run + run);
            for (int i = s * run; i < end; i++) min = Math.Min(min, (int)Math.Round(h[i] / step));
            low[s] = min;
            for (int i = s * run; i < end; i++) code[i] = checked((ushort)((int)Math.Round(h[i] / step) - min));
        }
        return (low, code);
    }

    public static void Run(Footprint.Report rep, NearArrays c, int scale)
    {
        int n = c.N;
        var h = new float[n * n];
        for (int i = 0; i < h.Length; i++) h[i] = c.Height(i);
        double step = ChunkCodes.Step(scale);
        int Shift = 8;
        int[] low = []; ushort[] code = [];
        bool fit = false;
        for (; !fit; Shift--)
            try { (low, code) = Encode(h, step, 1 << Shift); fit = true; }
            catch (OverflowException) when (Shift > 0) { }
        Shift++;
        rep.Totals.Add(("play.codes.run", 1L << Shift));
        void Same<T>(string name, T form) where T : struct, IHeights
        {
            long off = 0;
            for (int i = 0; i < h.Length; i++) if (BitConverter.SingleToInt32Bits(form.Get(i)) != BitConverter.SingleToInt32Bits(h[i])) off++;
            rep.Totals.Add(($"play.{name}.differ", off));
        }
        var codes = new RawCodes(code, low, step, Shift);
        var quotients = new RawQuotients(code, low, step, Shift);
        Same("codes", codes);
        Same("quotients", quotients);
        float cm = c.CellMeters;
        var land = Enumerable.Range(0, n * n).Where(i => h[i] > 1f && i % n is > 8 && i % n < n - 12 && i / n > 8 && i / n < n - 12).ToArray();
        var at = Enumerable.Range(0, Probes).Select(k => land[(int)((k * 2654435761L) % land.Length)]).Select(i => (i % n * cm, i / n * cm)).ToArray();
        var forms = new[] { ("checked", Jobs(c, new Floats(h), at)), ("floats", Jobs(c, new RawFloats(h), at)), ("codes", Jobs(c, codes, at)), ("quotients", Jobs(c, quotients, at)) };
        for (int j = 0; j < Names.Length; j++)
        {
            var t = forms.Select(_ => Enumerable.Repeat(long.MaxValue, Probes).ToArray()).ToArray();
            for (int r = 0; r < Rounds; r++)
                for (int k = 0; k < Probes; k++)
                    for (int o = 0; o < forms.Length; o++)
                    {
                        int f = (o + r + k) % forms.Length;
                        long a = Stopwatch.GetTimestamp();
                        forms[f].Item2[j](k);
                        if (r > 0) t[f][k] = Math.Min(t[f][k], Stopwatch.GetTimestamp() - a);
                    }
            for (int f = 0; f < forms.Length; f++)
            {
                var p = Percentiles(t[f], Per[j]);
                rep.Totals.Add(($"play.{Names[j]}.{forms[f].Item1}.median.ns", p[0]));
                rep.Totals.Add(($"play.{Names[j]}.{forms[f].Item1}.p99.ns", p[1]));
            }
        }
        GC.KeepAlive(sum);
    }
}
