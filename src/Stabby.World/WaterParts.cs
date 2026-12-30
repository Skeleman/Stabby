using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct WaterLake
    {
        public float Level, Swell, X0, Z0, X1, Z1;
        public int Liquid, First, Count;
        public WaterMix Mix;
    }

    public struct WaterLine
    {
        public int Span, Spans, Knots, Fall, Falls, Drawn, Liquid;
        public float Total, FadeFrom, FadeTo, End, Pad, MouthY, Spray;
        public bool Mouth, Sea, NearSea;
    }

    public struct WaterSpan
    {
        public int Knot, First, Count;
    }

    public struct WaterRun
    {
        public const int Pieces = 64, MaxPieces = 96;
        public int Line, Knot, Count, Fall;
        public float Along, X0, Z0, X1, Z1;
    }

    public struct WaterFall
    {
        public float LipX, LipY, LipZ, BaseY, Width, Bow, DirX, DirZ, PoolRadius, Discharge, LipT, Along, Room, U0, U1;
        public int Liquid, Knot, Runs, RunCount;

        public float Drop => LipY - BaseY;
        public float Throw => Hydrology.FallThrow(Drop);
        public float Mid => 0.5f * (U0 + U1);
        public float Span => 0.5f * (U1 - U0);
        public float RunWidth => Width * Span;
        public int Parts => RunCount == 0 ? 1 : RunCount;
        public float SideAt(int c, int cols) => Mid + Span * (2f * c / (cols - 1) - 1);
    }

    public struct WaterBrook
    {
        public int First, Count, Fall, Liquid;
        public bool Inflow;
        public float Spray, Half, PoolR, HeadX, HeadZ, HeadReach, HeadLevel, LipX, LipY, LipZ;
    }

    public struct WaterBrookRow
    {
        public float X, Y, Z, Half, Left, Right;
    }

    public interface IWaterCells
    {
        int LakeCount { get; }
        WaterLake Lake(int id);
        LakeInflow Inflow(int i);
        int RunCount { get; }
        WaterRun Run(int r);
        WaterLine Line(int l);
        WaterSpan Span(int s);
        RiverPiece LakePiece(int i);
        uint Tint(int p);
        WaterFall Fall(int f);
        float FallRun(int i);
        int SeaCount { get; }
        int SeaCell(int i);
        int BrookCount { get; }
        WaterBrook Brook(int b);
        WaterBrookRow BrookRow(int i);
    }

    public sealed class WaterParts
    {
        const float MinHalfM = 6f, MouthFadeWidths = 1f;
        public const float FootGap = 0.5f, FootMax = 0.95f;

        public WaterLake[] Lakes;
        public LakeInflow[] Inflows;
        public WaterLine[] Lines;
        public WaterSpan[] Spans;
        public WaterRun[] Runs;
        public WaterFall[] Falls;
        public float[] FallRuns;
        public int[] SeaCells;
        public WaterBrook[] Brooks;
        public WaterBrookRow[] BrookRows;

        public static WaterParts Of(GeneratedWorld w, DetailArrays a, CaveBrook[] brooks)
        {
            var p = new WaterParts();
            p.PlaceLakes(w);
            p.PlaceRivers(w, a);
            p.PlaceBrooks(w, brooks);
            return p;
        }

        static float SprayOf(GeneratedWorld w, int liquid)
        {
            if (w.Materials == null || liquid < 0 || liquid >= w.Materials.Liquids.Count) return 1;
            var l = w.Materials.Liquids[liquid];
            return l.Spray == LiquidDef.SprayNone || l.Spray == LiquidDef.SprayShimmer || l.SprayAmount <= 0 ? 0 : l.SprayAmount;
        }

        void PlaceLakes(GeneratedWorld w)
        {
            int count = w.Water == null ? 0 : w.Water.Lakes.Count, n = w.Config.Size;
            float cm = w.Config.CellMeters;
            Lakes = new WaterLake[count];
            var inflows = new List<LakeInflow>();
            for (int l = 0; l < count; l++)
            {
                var lk = w.Water.Lakes[l];
                Lakes[l] = new WaterLake
                {
                    Level = lk.Level, Swell = WaterQuery.LakeSwell(w.Config, lk), Liquid = lk.Liquid, Mix = lk.Mix, First = inflows.Count, Count = lk.Inflows.Count,
                    X0 = float.MaxValue, Z0 = float.MaxValue, X1 = float.MinValue, Z1 = float.MinValue,
                };
                inflows.AddRange(lk.Inflows);
                foreach (int i in lk.Cells) Hold(ref Lakes[l], i % n, i / n, cm);
            }
            if (count > 0 && w.Water.CoverCells != null)
            {
                var cover = w.Water.CoverCells;
                for (int b = 0; b + 1 < cover.Start.Length; b++)
                    for (int k = cover.Start[b]; k < cover.Start[b + 1]; k++) { int i = cover.CellAt(b, k); Hold(ref Lakes[cover.Value[k]], i % n, i / n, cm); }
            }
            Inflows = inflows.ToArray();
        }

        static void Hold(ref WaterLake l, int x, int z, float cm)
        {
            l.X0 = Math.Min(l.X0, (x - 1.5f) * cm);
            l.Z0 = Math.Min(l.Z0, (z - 1.5f) * cm);
            l.X1 = Math.Max(l.X1, (x + 1.5f) * cm);
            l.Z1 = Math.Max(l.Z1, (z + 1.5f) * cm);
        }

        void PlaceRivers(GeneratedWorld w, DetailArrays a)
        {
            var lines = new List<WaterLine>();
            var spans = new List<WaterSpan>();
            var runs = new List<WaterRun>();
            var falls = new List<WaterFall>();
            var fallRuns = new List<float>();
            var sea = new SortedSet<int>();
            var knots = new List<RiverPiece>();
            int at = 0;
            if (w.Water != null)
                foreach (var r in w.Water.Rivers)
                {
                    if (r.Cells.Count < 2) continue;
                    var line = new WaterLine { Span = spans.Count, Fall = falls.Count, Liquid = r.Liquid, Spray = SprayOf(w, r.Liquid) };
                    knots.Clear();
                    for (; at < a.Spans.Length && a.Spans[at].Line == lines.Count; at++)
                    {
                        var s = a.Spans[at];
                        spans.Add(new WaterSpan { Knot = knots.Count, First = s.First, Count = s.Count });
                        for (int k = s.First; k < s.First + s.Count; k++) knots.Add(k < a.Pieces.Length ? a.Pieces[k] : a.LakePieces[k - a.Pieces.Length]);
                    }
                    line.Spans = spans.Count - line.Span;
                    if (knots.Count > 0) PlaceLine(w, r, knots, lines.Count, ref line, runs, falls, fallRuns, sea);
                    line.Falls = falls.Count - line.Fall;
                    lines.Add(line);
                }
            Lines = lines.ToArray();
            Spans = spans.ToArray();
            Runs = runs.ToArray();
            Falls = falls.ToArray();
            FallRuns = fallRuns.ToArray();
            SeaCells = new int[sea.Count];
            sea.CopyTo(SeaCells);
        }

        static void PlaceLine(GeneratedWorld w, RiverSegment r, List<RiverPiece> pieces, int id, ref WaterLine line, List<WaterRun> runs, List<WaterFall> falls, List<float> fallRuns, SortedSet<int> sea)
        {
            int last = pieces.Count, n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var x = new float[last + 1];
            var z = new float[last + 1];
            var along = new float[last + 1];
            var reach = new float[last + 1];
            for (int k = 0; k <= last; k++)
            {
                var p = pieces[Math.Min(k, last - 1)];
                x[k] = k < last ? p.Ax : p.Bx;
                z[k] = k < last ? p.Az : p.Bz;
                reach[k] = Math.Max(k < last ? p.Wa : p.Wb, MinHalfM);
                if (k > 0) along[k] = along[k - 1] + Length(x[k] - x[k - 1], z[k] - z[k - 1]);
            }
            int coast = last + 1;
            if (w.Sea != null) while (coast > 0 && w.Sea[NearField.CellOf(x[coast - 1], z[coast - 1], cm, n)]) coast--;
            line.Knots = last + 1;
            line.Mouth = coast <= last;
            line.Total = along[last];
            float coastS = line.Mouth ? along[coast] : 0, end = reach[last];
            line.Sea = line.Mouth;
            line.FadeFrom = coastS - WaterQuery.CoverInland(end, cm);
            line.FadeTo = coastS - end - WaterQuery.CoverPad(cm);
            line.End = coastS + end + WaterQuery.CoverPad(cm);
            line.Pad = line.Mouth ? WaterQuery.CoverPad(cm) : 0;
            line.Drawn = last;
            if (line.Mouth) for (int k = last; k >= 0; k--) if (along[k] >= line.End) line.Drawn = Math.Max(k, 1);
            int stored = 0, firstFall = falls.Count;
            for (int k = 1; k <= line.Drawn; k++)
                if (FallAt(r, pieces[k - 1], k, along[k], ref stored, fallRuns, out var f))
                {
                    falls.Add(f);
                    reach[k] = Math.Max(reach[k], Math.Max(0.5f * f.Width, f.PoolRadius));
                    reach[k - 1] = Math.Max(reach[k - 1], reach[k]);
                }
            if (!line.Mouth) LakeMouth(w, pieces, x, z, along, end, falls.Count > firstFall ? falls[falls.Count - 1].Knot : 0, ref line);
            bool near = false;
            for (int k = 0; k <= line.Drawn; k++) near |= SeaNear(w, x[k], z[k], reach[k] + cm, sea);
            if (line.Mouth && line.End > line.Total)
            {
                float dx = x[last] - x[last - 1], dz = z[last] - z[last - 1], len = Math.Max(Length(dx, dz), 1e-5f);
                for (float s = 0; s < line.End - line.Total + cm; s += cm) near |= SeaNear(w, x[last] + dx / len * s, z[last] + dz / len * s, end + 2 * cm, sea);
            }
            line.NearSea = near;
            int fall = firstFall;
            for (int k = 0; k < line.Drawn;)
            {
                int count = line.Drawn - k <= WaterRun.MaxPieces ? line.Drawn - k : WaterRun.Pieces;
                while (fall < falls.Count && falls[fall].Knot < k) fall++;
                var run = new WaterRun { Line = id, Knot = k, Count = count, Fall = fall, Along = along[k], X0 = x[k], X1 = x[k], Z0 = z[k], Z1 = z[k] };
                for (int j = k + 1; j < k + count; j++)
                {
                    run.X0 = Math.Min(run.X0, x[j]);
                    run.X1 = Math.Max(run.X1, x[j]);
                    run.Z0 = Math.Min(run.Z0, z[j]);
                    run.Z1 = Math.Max(run.Z1, z[j]);
                }
                runs.Add(run);
                k += count;
            }
        }

        static void LakeMouth(GeneratedWorld w, List<RiverPiece> pieces, float[] x, float[] z, float[] along, float end, int first, ref WaterLine line)
        {
            int last = pieces.Count, n = w.Config.Size, k = last + 1;
            float cm = w.Config.CellMeters;
            var lakes = new WorldLakes(w);
            while (k > first + 1 && Covered(k - 1)) k--;
            if (k >= last) return;
            line.Mouth = true;
            line.MouthY = SheetAt(x[last], z[last]) - WaterQuery.LakeLift;
            line.FadeFrom = along[k];
            line.FadeTo = Math.Min(along[last], along[k] + Math.Max(MouthFadeWidths * 2 * end, cm));
            while (along[k] < line.FadeTo) k++;
            line.Drawn = k;

            float SheetAt(float px, float pz)
            {
                int i = NearField.CellOf(px, pz, cm, n);
                return LakeSheet.Height(lakes, i % n, i / n);
            }

            bool Covered(int j)
            {
                var p = pieces[Math.Min(j, last - 1)];
                int a = Math.Max(j - 1, 0), b = Math.Min(j + 1, last);
                float s = (j < last ? p.Sa : p.Sb) + WaterQuery.RiverLift, half = Math.Max(j < last ? p.Wa : p.Wb, MinHalfM);
                float dx = x[b] - x[a], dz = z[b] - z[a], to = half / Math.Max(Length(dx, dz), 1e-5f);
                return SheetAt(x[j], z[j]) >= s && SheetAt(x[j] + dz * to, z[j] - dx * to) >= s && SheetAt(x[j] - dz * to, z[j] + dx * to) >= s;
            }
        }

        static bool FallAt(RiverSegment r, in RiverPiece p, int k, float along, ref int stored, List<float> fallRuns, out WaterFall f)
        {
            float dx = p.Bx - p.Ax, dz = p.Bz - p.Az, seg = Length(dx, dz), lipT = 0;
            f = default;
            int at = stored;
            while (at < r.Falls.Count && (r.Falls[at].LipX != p.Ax || r.Falls[at].LipZ != p.Az)) at++;
            if (at < r.Falls.Count)
            {
                stored = at + 1;
                var rf = r.Falls[at];
                f = new WaterFall
                {
                    LipX = rf.LipX, LipZ = rf.LipZ, LipY = rf.LipY + WaterQuery.RiverLift, BaseY = rf.BaseY + WaterQuery.RiverLift,
                    Width = 2 * rf.SheetHalf, Bow = rf.ShelfBow, DirX = rf.DirX, DirZ = rf.DirZ, PoolRadius = rf.PoolRadius, Discharge = rf.Discharge,
                };
                var runs = Hydrology.LipRuns(rf);
                if (runs.Count > 2)
                {
                    f.Runs = fallRuns.Count;
                    f.RunCount = runs.Count / 2;
                    foreach (float u in runs) fallRuns.Add(u / rf.SheetHalf);
                }
            }
            else
            {
                if (!NearField.StepFall(p, out lipT, out _, out float half, out float discharge, out float radius)) return false;
                f = new WaterFall
                {
                    LipX = p.Ax + dx * lipT, LipZ = p.Az + dz * lipT, LipY = p.Sa + WaterQuery.RiverLift, BaseY = p.Sb + WaterQuery.RiverLift,
                    Width = Hydrology.SheetWidth(2 * half), DirX = dx / seg, DirZ = dz / seg, PoolRadius = radius, Discharge = discharge,
                };
            }
            f.U0 = -1;
            f.U1 = 1;
            f.LipT = lipT;
            f.Along = along - seg * (1 - lipT);
            f.Room = (FootMax - lipT) * seg - FootGap;
            f.Liquid = r.Liquid;
            f.Knot = k;
            return true;
        }

        static bool SeaNear(GeneratedWorld w, float x, float z, float reach, SortedSet<int> sea)
        {
            if (w.Sea == null) return false;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            int x0 = Math.Max(0, (int)((x - reach) / cm)), x1 = Math.Min(n - 1, (int)((x + reach) / cm) + 1);
            int z0 = Math.Max(0, (int)((z - reach) / cm)), z1 = Math.Min(n - 1, (int)((z + reach) / cm) + 1);
            bool any = false;
            for (int k = z0; k <= z1; k++)
                for (int i = x0; i <= x1; i++)
                    if (w.Sea[k * n + i]) { sea.Add(k * n + i); any = true; }
            return any;
        }

        void PlaceBrooks(GeneratedWorld w, CaveBrook[] brooks)
        {
            int liquid = w.Materials == null ? 0 : Math.Max(0, w.Materials.Liquid("water"));
            float spray = SprayOf(w, liquid);
            Brooks = new WaterBrook[brooks == null ? 0 : brooks.Length];
            var rows = new List<WaterBrookRow>();
            for (int b = 0; b < Brooks.Length; b++)
            {
                var c = brooks[b];
                var to = new WaterBrook
                {
                    First = rows.Count, Count = c.Rows, Fall = c.Fall, Liquid = liquid, Inflow = c.Source == CaveBrook.Inflow, Spray = spray, PoolR = c.PoolR,
                    HeadX = c.HeadX, HeadZ = c.HeadZ, HeadReach = c.HeadReach, HeadLevel = c.HeadLevel, LipX = c.LipX, LipY = c.LipY, LipZ = c.LipZ,
                };
                for (int k = 0; k < c.Rows; k++)
                {
                    int o = k * CaveBrook.Stride;
                    rows.Add(new WaterBrookRow { X = c.Points[o], Y = c.Points[o + 1], Z = c.Points[o + 2], Half = c.Points[o + 3], Left = c.Points[o + 4], Right = c.Points[o + 5] });
                    to.Half = Math.Max(to.Half, c.Points[o + 3]);
                }
                Brooks[b] = to;
            }
            BrookRows = rows.ToArray();
        }

        static float Length(float x, float z) => (float)Math.Sqrt(x * x + z * z);
    }

    public readonly struct WaterArrays : IWaterCells
    {
        readonly WaterParts parts;
        readonly DetailArrays a;

        public WaterArrays(WaterParts parts, DetailArrays arrays) { this.parts = parts; a = arrays; }

        public int LakeCount => parts.Lakes.Length;
        public WaterLake Lake(int id) => parts.Lakes[id];
        public LakeInflow Inflow(int i) => parts.Inflows[i];
        public int RunCount => parts.Runs.Length;
        public WaterRun Run(int r) => parts.Runs[r];
        public WaterLine Line(int l) => parts.Lines[l];
        public WaterSpan Span(int s) => parts.Spans[s];
        public RiverPiece LakePiece(int i) => a.LakePieces[i];
        public uint Tint(int p) => a.Tints[p];
        public WaterFall Fall(int f) => parts.Falls[f];
        public float FallRun(int i) => parts.FallRuns[i];
        public int SeaCount => parts.SeaCells.Length;
        public int SeaCell(int i) => parts.SeaCells[i];
        public int BrookCount => parts.Brooks.Length;
        public WaterBrook Brook(int b) => parts.Brooks[b];
        public WaterBrookRow BrookRow(int i) => parts.BrookRows[i];
    }
}
