using System;
using System.Collections.Generic;
using System.IO;

namespace Stabby.World
{
    public static class WaterBlock
    {
        public static void Bake(GeneratedWorld w)
        {
            var hy = w.Water;
            int n = w.Config.Size;
            var cover = new List<int>();
            var coverId = new List<int>();
            var dry = new List<int>();
            var dryBits = new List<int>();
            var flow = new List<int>();
            var flowEnd = new List<int>();
            float share = Features.DryBedShare * w.Config.RiverMinDischarge;
            for (int i = 0; i < n * n; i++)
            {
                if (hy.LakeCover != null && hy.LakeCover[i] >= 0) { cover.Add(i); coverId.Add(hy.LakeCover[i]); }
                bool sea = w.Sea[i], lake = hy.LakeId[i] >= 0, river = hy.IsRiver[i];
                if (!sea && !lake && !river && hy.WaterSurface[i] != w.Height[i]) { dry.Add(i); dryBits.Add(BitConverter.SingleToInt32Bits(hy.WaterSurface[i])); }
                if (river || (!sea && !lake && w.Height[i] > 0 && hy.DischargeM3s[i] >= share))
                {
                    int j = i;
                    for (int k = 0; k < Features.FlowSteps; k++)
                    {
                        int r = hy.Receiver[j];
                        if (r < 0 || r == j) break;
                        j = r;
                    }
                    flow.Add(i);
                    flowEnd.Add(j);
                }
            }
            hy.CoverCells = CellMap.Build(n, cover, coverId);
            hy.DryCells = CellMap.Build(n, dry, dryBits);
            hy.FlowCells = CellMap.Build(n, flow, flowEnd);
            hy.Index(n);
        }

        public static byte[] Write(GeneratedWorld w)
        {
            var hy = w.Water;
            var o = new List<byte>(1 << 16);
            Int(o, hy.Lakes.Count);
            foreach (var l in hy.Lakes)
            {
                Int(o, l.Liquid); Float(o, l.Level); Int(o, l.Outlet); Int(o, l.Below); Float(o, l.Outflow); Mix(o, l.Mix);
                Int(o, l.Inflows.Count);
                foreach (var f in l.Inflows) { Int(o, f.Cell); Float(o, f.Reach); Float(o, f.Discharge); Mix(o, f.Mix); }
                Runs(o, l.Cells);
            }
            Int(o, hy.Rivers.Count);
            foreach (var r in hy.Rivers)
            {
                Int(o, r.Liquid); Int(o, (int)r.End); Int(o, r.Downstream); Int(o, r.LakeId);
                Ints(o, r.Cells); Floats(o, r.Surface); Floats(o, r.Discharge); Floats(o, r.Width); Floats(o, r.Depth); Floats(o, r.X); Floats(o, r.Y);
                Int(o, r.Falls.Count);
                foreach (var f in r.Falls)
                {
                    Int(o, f.K);
                    foreach (float v in new[] { f.LipX, f.LipZ, f.LipY, f.BaseX, f.BaseZ, f.BaseY, f.Width, f.DirX, f.DirZ, f.PoolRadius, f.PoolCentre, f.Discharge }) Float(o, v);
                    if (f.LipPts == null) Int(o, -1);
                    else { Int(o, f.LipPts.Length); foreach (float v in f.LipPts) Float(o, v); }
                }
                Int(o, r.Mix.Count);
                foreach (var m in r.Mix) Mix(o, m);
            }
            Int(o, hy.Deltas.Count);
            foreach (var d in hy.Deltas) { Int(o, d.Apex); Int(o, d.Main); Ints(o, d.Heads); Ints(o, d.Branches); }
            hy.CoverCells.Write(o);
            hy.DryCells.Write(o);
            hy.FlowCells.Write(o);
            return o.ToArray();
        }

        public static void Read(GeneratedWorld w, byte[] d, int length)
        {
            int n = w.Config.Size, o = 0;
            var hy = w.Water;
            hy.Lakes.Clear(); hy.Rivers.Clear(); hy.Deltas.Clear();
            try
            {
                int lakes = Count(d, ref o);
                for (int id = 0; id < lakes; id++)
                {
                    var l = new Lake { Id = id, Liquid = Int(d, ref o), Level = Float(d, ref o), Outlet = Int(d, ref o), Below = Int(d, ref o), Outflow = Float(d, ref o), Mix = Mix(d, ref o) };
                    int inflows = Count(d, ref o);
                    for (int k = 0; k < inflows; k++) l.Inflows.Add(new LakeInflow { Cell = Int(d, ref o), Reach = Float(d, ref o), Discharge = Float(d, ref o), Mix = Mix(d, ref o) });
                    Runs(d, ref o, l.Cells, n);
                    hy.Lakes.Add(l);
                }
                int rivers = Count(d, ref o);
                for (int id = 0; id < rivers; id++)
                {
                    var r = new RiverSegment { Id = id, Liquid = Int(d, ref o), End = (RiverEnd)Int(d, ref o), Downstream = Int(d, ref o), LakeId = Int(d, ref o) };
                    Ints(d, ref o, r.Cells); Floats(d, ref o, r.Surface); Floats(d, ref o, r.Discharge); Floats(d, ref o, r.Width); Floats(d, ref o, r.Depth); Floats(d, ref o, r.X); Floats(d, ref o, r.Y);
                    int falls = Count(d, ref o);
                    for (int k = 0; k < falls; k++)
                    {
                        var f = new RiverFall { K = Int(d, ref o) };
                        f.LipX = Float(d, ref o); f.LipZ = Float(d, ref o); f.LipY = Float(d, ref o);
                        f.BaseX = Float(d, ref o); f.BaseZ = Float(d, ref o); f.BaseY = Float(d, ref o);
                        f.Width = Float(d, ref o); f.DirX = Float(d, ref o); f.DirZ = Float(d, ref o);
                        f.PoolRadius = Float(d, ref o); f.PoolCentre = Float(d, ref o); f.Discharge = Float(d, ref o);
                        int pts = Int(d, ref o);
                        if (pts >= 0)
                        {
                            if (pts > length) throw new InvalidDataException($"water block fall has {pts} lip points");
                            f.LipPts = new float[pts];
                            for (int p = 0; p < pts; p++) f.LipPts[p] = Float(d, ref o);
                        }
                        r.Falls.Add(f);
                    }
                    int mixes = Count(d, ref o);
                    for (int k = 0; k < mixes; k++) r.Mix.Add(Mix(d, ref o));
                    hy.Rivers.Add(r);
                }
                int deltas = Count(d, ref o);
                for (int k = 0; k < deltas; k++)
                {
                    var x = new RiverDelta { Apex = Int(d, ref o), Main = Int(d, ref o) };
                    Ints(d, ref o, x.Heads); Ints(d, ref o, x.Branches);
                    hy.Deltas.Add(x);
                }
                hy.CoverCells = CellMap.Read(n, d, ref o);
                hy.DryCells = CellMap.Read(n, d, ref o);
                hy.FlowCells = CellMap.Read(n, d, ref o);
            }
            catch (IndexOutOfRangeException e) { throw new InvalidDataException("water block ends early", e); }
            catch (ArgumentException e) { throw new InvalidDataException("water block ends early", e); }
            if (o != length) throw new InvalidDataException($"water block is {length} bytes, read {o}");
            hy.Index(n);
        }

        public static byte[] Empty(int n)
        {
            var w = new GeneratedWorld { Config = new WorldConfig { Size = n }, Water = Hydrology.Dry(n) };
            return Write(w);
        }

        static void Runs(List<byte> o, List<int> cells)
        {
            int runs = 0;
            for (int k = 0; k < cells.Count; k++) if (k == 0 || cells[k] != cells[k - 1] + 1) runs++;
            Int(o, runs);
            int prev = 0;
            for (int k = 0; k < cells.Count;)
            {
                int e = k + 1;
                while (e < cells.Count && cells[e] == cells[e - 1] + 1) e++;
                Int(o, cells[k] - prev); Int(o, e - k);
                prev = cells[e - 1] + 1;
                k = e;
            }
        }

        static void Runs(byte[] d, ref int o, List<int> cells, int n)
        {
            int runs = Count(d, ref o), at = 0;
            long total = (long)n * n;
            for (int r = 0; r < runs; r++)
            {
                at += Int(d, ref o);
                int len = Int(d, ref o);
                if (at < 0 || len <= 0 || at + (long)len > total) throw new InvalidDataException("water block lake run leaves the map");
                for (int k = 0; k < len; k++) cells.Add(at + k);
                at += len;
            }
        }

        static void Mix(List<byte> o, WaterMix m) { Float(o, m.A); Float(o, m.B); Float(o, m.C); }
        static WaterMix Mix(byte[] d, ref int o) => new WaterMix { A = Float(d, ref o), B = Float(d, ref o), C = Float(d, ref o) };
        static void Ints(List<byte> o, List<int> v) { Int(o, v.Count); foreach (int x in v) Int(o, x); }
        static void Floats(List<byte> o, List<float> v) { Int(o, v.Count); foreach (float x in v) Float(o, x); }
        static void Ints(byte[] d, ref int o, List<int> v) { int c = Count(d, ref o); for (int k = 0; k < c; k++) v.Add(Int(d, ref o)); }
        static void Floats(byte[] d, ref int o, List<float> v) { int c = Count(d, ref o); for (int k = 0; k < c; k++) v.Add(Float(d, ref o)); }

        static int Count(byte[] d, ref int o)
        {
            int c = Int(d, ref o);
            if (c < 0 || c > d.Length) throw new InvalidDataException($"water block count {c} is out of range");
            return c;
        }

        internal static void Int(List<byte> o, int v) { o.Add((byte)v); o.Add((byte)(v >> 8)); o.Add((byte)(v >> 16)); o.Add((byte)(v >> 24)); }
        internal static void Short(List<byte> o, int v) { o.Add((byte)v); o.Add((byte)(v >> 8)); }
        static void Float(List<byte> o, float v) => Int(o, BitConverter.SingleToInt32Bits(v));
        internal static int Int(byte[] d, ref int o) { int v = BitConverter.ToInt32(d, o); o += 4; return v; }
        internal static int Short(byte[] d, ref int o) { int v = d[o] | d[o + 1] << 8; o += 2; return v; }
        static float Float(byte[] d, ref int o) => BitConverter.Int32BitsToSingle(Int(d, ref o));
    }
}
