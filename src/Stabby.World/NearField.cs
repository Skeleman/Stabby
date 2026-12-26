using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public struct RiverSpan
    {
        public int Line, First, Count;
    }

    public sealed class RiverOrder
    {
        public readonly List<RiverPiece> Under = new List<RiverPiece>();
        public readonly List<uint> Tints = new List<uint>();
        public readonly List<RiverSpan> Spans = new List<RiverSpan>();
        readonly List<uint> underTints = new List<uint>();
        bool below;

        public void Add(int line, int carved, bool under, in RiverPiece piece, uint tint)
        {
            int last = Spans.Count - 1;
            if (last < 0 || Spans[last].Line != line || below != under)
            {
                Spans.Add(new RiverSpan { Line = line, First = under ? ~Under.Count : carved });
                last++;
            }
            below = under;
            var s = Spans[last];
            s.Count++;
            Spans[last] = s;
            if (under) Under.Add(piece);
            (under ? underTints : Tints).Add(tint);
        }

        public void Close(int carved)
        {
            for (int i = 0; i < Spans.Count; i++)
            {
                var s = Spans[i];
                if (s.First < 0) s.First = carved + ~s.First;
                Spans[i] = s;
            }
            Tints.AddRange(underTints);
        }
    }

    public struct RiverPiece
    {
        public float Ax, Az, Bx, Bz, Sa, Sb, Wa, Wb, Da, Db, Ka, Kb, Pa, Pb, Ra, Rb;
        public float Lx, Lz, Ux, Uz, Fy, Fr, Fd, Fc, Ft, Fh, Fs, Fb, Fw, Ia, Ib, Ja, Jb, Iy;
    }

    public struct PieceMask
    {
        ulong a, b, c, d;
        bool all;

        public PieceMask(int count) { a = b = c = d = 0; all = count > 256; }

        public void Set(int i)
        {
            ulong bit = 1UL << (i & 63);
            if (i < 64) a |= bit; else if (i < 128) b |= bit; else if (i < 192) c |= bit; else if (i < 256) d |= bit;
        }

        public bool Has(int i) => all || ((i < 64 ? a : i < 128 ? b : i < 192 ? c : d) >> (i & 63) & 1UL) != 0;
    }

    public sealed class RiverLine
    {
        public float[] X, Z, S, W, D, K, P, R;
        public RiverFall[] Falls;
        public int[] Lip;
        public int Liquid;
        public WaterMix[] Mix;
    }

    public interface INearCells
    {
        int N { get; }
        float CellMeters { get; }
        uint Seed { get; }
        uint GullySeed { get; }
        uint RockSeed { get; }
        uint CragSeed { get; }
        uint RiverSeed { get; }
        uint PartingSeed { get; }
        float Layering(float z);
        float JointAx { get; }
        float JointAz { get; }
        float JointBx { get; }
        float JointBz { get; }
        float Height(int i);
        float Amp(int i);
        float Offset(int i);
        float Hard(int i);
        float Bare(int i);
        int PieceSlot(int bin);
        ulong PieceBits(int word);
        int PieceBase(int word);
        int PieceEnd(int k);
        int PieceAt(int k);
        RiverPiece Piece(int p);
        int Dune(int i);
        DuneSpec DuneRegion(int r);
        int Relief(int i);
        int LakeBins { get; }
        int LakeSlot(int bin);
        ulong LakeBits(int word);
        int LakeBase(int word);
        float LakeValue(int k);
    }

    public static class NearField
    {
        public const float GullyFrac = 0.25f, GullyAlongM = 40f, GullyAcrossM = 14f, GullyDepthM = 2.5f, ShoreBlendM = 0.25f, ShoreTangentCap = 8f, CreaseSoft = 0.25f, WallSlope = 1f, WallLift = 1e4f, CutSoft = 1.5f, WallRampM = 4f;
        public const float BankMinM = 3f, BankPerWidth = 0.75f, BankRiseM = 1f, BankRisePerWidth = 0.05f, BankFadeMinM = 30f, BankFadeCells = 0.75f, MaskPadM = 0.5f;
        public const float CutMaxM = 4f, CutFlare = 2f, CutReach = 3f, CutBandM = 40f, CutFloorM = 0.05f, CoastPin = 0.35f;
        public const float NoHard = 0.5f, NoLake = -1e9f, LakeGapM = 0.25f, LakeHoldK = 3f;
        public const float CragFrac = 0.5f, CragMaxM = 10f, CragSlopeLo = 0.35f, CragSlopeHi = 1.2f, CragGridLo = 0.1f, CragGridHi = 0.25f, CrackM = 42f, CrackJitter = 0.9f, CrackAlongM = 45f, CrackLo = 0.4f, CrackHi = 0.8f, CrackFade = 0.5f, CrackSoftM = 14f, CrackSharpM = 2.5f, CrackDepth = 0.4f, CragFloorM = 0.25f, CragWeightFloor = 0.25f;
        public const float BareThinM = 0.15f, BareDeepM = 0.8f, OutcropFrac = 6f, OutcropMaxM = 24f, OutcropFloorM = 0.05f, OutcropHardLo = 0.12f, OutcropHardHi = 0.5f, OutcropSlopeLo = 0.45f, OutcropSlopeHi = 0.9f, LipRunM = 4f, LipLo = 0.5f, LipHi = 0.9f, OutcropCellM = 30f, OutcropStretch = 1.3f, OutcropLacunarity = 0.38f, OutcropGain = 0.45f, OutcropMean = 0.3f, OutcropReach = 1.7f, OutcropTilt = 0.5f, OutcropCapHi = 1f, OutcropCapVary = 0.2f, CrestLo = 0.6f, CrestHi = 1.4f, CrestTooth = 0.3f, OutcropSharpLo = 0.5f, OutcropSharpHi = 0.9f, OutcropScree = 0.3f, OutcropScreeBlend = 0.1f, OutcropAimLo = 0.02f, OutcropAimHi = 0.1f;
        public const int OutcropOctaves = 3;
        public const float OutcropWarpM = 1.2f, OutcropWarpWaveM = 17f, OutcropJitterLo = 0.15f, OutcropJitter = 0.7f, OutcropOctagon = 0.72f, OutcropScarp = 0.5f, OutcropLiftLo = 0.35f, OutcropCapLo = 0.25f, OutcropCapSoft = 0.55f, OutcropFaceLo = 0.45f, OutcropFaceHi = 0.9f, OutcropSteepLo = 0.3f, OutcropSteepHi = 1.5f, OutcropSteepCap = 4f, OutcropSteepFall = 0.35f, OutcropSteepReach = 2.2f, OutcropGradMax = 3.5f, OutcropGradSoft = 0.2f, OutcropGateSpan = 0.15f, OutcropRoundM = 1.4f, OutcropRoundMax = 0.35f;
        public const float GradeStepM = 3f, GateRun = 1f, ToeDrop = 2f, TurnFrac = 1.5f, TurnLoM = 1f, TurnHiM = 5f;
        public const float CragWarpM = 9f, CragWarpWaveM = 40f, LedgeMaxM = 4.5f, LedgeGradeLo = 6f, LedgeGradeHi = 12f, LedgeSlipLoM = 4f, LedgeSlipHiM = 10f, LedgeWarpM = 1.5f, LedgeWarpWaveM = 35f, LedgeRagM = 0.15f, LedgeRagWaveM = 4f;
        public const float BendFull = 0.05f, BarSkew = 0.6f, BarLiftFrac = 0.5f, CutShrink = 0.6f, BankNoise = 0.4f, BankNoiseM = 9f, BedNoise = 0.15f, BedNoiseM = 7f;
        public const float StepGradient = 0.025f, StepDropMin = 1.2f, StepDropMax = 3.5f, StepSpan = 4f, RapidBase = 0.35f, RapidFullGradient = 0.1f, BoulderFrac = 0.45f, BoulderM = 5f, PoolDropPerDepth = 2.5f, MaxBankSlope = 2f, HoldStageM = 0.5f;
        public const int Chaikin = 2, StepReach = 4, StepMinPieces = 3;
        static readonly float[] Plunge = { 0.55f, 0.5f, 0.25f };
        public const int NodeQuads = 64, NodeLevels = 9;

        public static float NodeStep(int level) => 1 << level;
        public static float NodeSize(int level) => NodeQuads * NodeStep(level);
        public const int FineTiles = 4;
        public static float FineTileSize => NodeSize(0) / FineTiles;

        public static float PoolDrop(float drop, float depth) => Math.Min(drop, PoolDropPerDepth * depth);

        public static float Bank(float halfWidth) => BankMinM + BankPerWidth * halfWidth;
        public static float Rise(float halfWidth) => BankRiseM + BankRisePerWidth * 2 * halfWidth;
        public static float Fade(float cm) => Math.Max(BankFadeMinM, BankFadeCells * cm);
        public static float Reach(float halfWidth, float cm) => halfWidth + Bank(halfWidth) + Fade(cm);

        public static Dictionary<int, Lake> Spills(Hydrology hy)
        {
            var spill = new Dictionary<int, Lake>();
            foreach (var lake in hy.Lakes) if (lake.Outlet >= 0) spill[lake.Below] = lake;
            return spill;
        }

        public static List<RiverLine> Lines(GeneratedWorld w)
        {
            var lines = new List<RiverLine>();
            if (w.Water == null) return lines;
            float cm = w.Config.CellMeters;
            var rng = Rng.Stream(w.Config.Seed, "river-steps");
            int n = w.Config.Size;
            var spill = Spills(w.Water);
            foreach (var r in w.Water.Rivers)
            {
                int count = r.Cells.Count;
                if (count < 2) continue;
                var px = new List<float>(); var pz = new List<float>(); var ps = new List<float>(); var pw = new List<float>(); var pd = new List<float>();
                var tint = new[] { new List<float>(), new List<float>(), new List<float>() };
                for (int k = 0; k < count; k++)
                {
                    if (!Hydrology.Knot(w.Config, r, spill, k)) continue;
                    px.Add(r.X[k] * cm); pz.Add(r.Y[k] * cm); ps.Add(Hydrology.Stage(w.Config, r, k)); pw.Add(r.Width[k] * 0.5f); pd.Add(r.Depth[k]);
                    var m = k < r.Mix.Count ? r.Mix[k] : default;
                    for (int t = 0; t < tint.Length; t++) tint[t].Add(m[t]);
                }
                if (spill.TryGetValue(r.Cells[0], out var from0))
                {
                    int o = from0.Outlet;
                    px.Insert(0, (r.X[0] + OutletReach * (o % n - r.X[0])) * cm); pz.Insert(0, (r.Y[0] + OutletReach * (o / n - r.Y[0])) * cm);
                    ps.Insert(0, Math.Max(ps[0], from0.Level)); pw.Insert(0, pw[0]); pd.Insert(0, pd[0]);
                    foreach (var t in tint) t.Insert(0, t[0]);
                }
                for (int it = 0; it < Chaikin; it++) { Smooth(px); Smooth(pz); Smooth(ps); Smooth(pw); Smooth(pd); foreach (var t in tint) Smooth(t); }
                var falls = new List<RiverFall>(); var lips = new List<int>();
                int from = 0;
                foreach (var f in r.Falls)
                {
                    int at = InsertFall(f, from, px, pz, ps, pw, pd, tint);
                    if (at < 0) continue;
                    falls.Add(f); lips.Add(at); from = at + 2;
                }
                var line = new RiverLine { X = px.ToArray(), Z = pz.ToArray(), S = ps.ToArray(), W = pw.ToArray(), D = pd.ToArray(), Falls = falls.ToArray(), Lip = lips.ToArray(), Liquid = r.Liquid, Mix = new WaterMix[px.Count] };
                for (int k = 0; k < px.Count; k++) line.Mix[k] = new WaterMix { A = tint[0][k], B = tint[1][k], C = tint[2][k] };
                Bends(line);
                var coast = new bool[px.Count];
                for (int k = 0; k < px.Count; k++) coast[k] = Hydrology.NearSea(w.Config, w.Sea, line.X[k], line.Z[k]);
                Steps(line, w.Config.ReferenceCellMeters, coast, ref rng);
                for (int k = 0; k < px.Count; k++)
                    if (!w.Sea[CellOf(line.X[k], line.Z[k], cm, w.Config.Size)]) line.S[k] = Math.Max(line.S[k], 0.5f * Erosion.MinLandHeight);
                lines.Add(line);
            }
            return lines;
        }

        public const float StepFallMinDrop = 0.3f, StepLipMargin = 0.3f, StepLipMin = 0.2f, StepLipMax = 0.75f, StepDischargePerArea = 2f;

        public static bool StepFall(RiverLine l, int k, out float lipT, out float drop, out float half, out float discharge, out float radius)
        {
            var p = default(RiverPiece);
            if (k >= 1 && k < l.X.Length)
                p = new RiverPiece
                {
                    Ax = l.X[k - 1], Az = l.Z[k - 1], Sa = l.S[k - 1], Wa = l.W[k - 1], Da = l.D[k - 1], Pa = l.P[k - 1],
                    Bx = l.X[k], Bz = l.Z[k], Sb = l.S[k], Wb = l.W[k], Db = l.D[k], Pb = l.P[k],
                };
            return StepFall(p, out lipT, out drop, out half, out discharge, out radius);
        }

        public static bool StepFall(in RiverPiece p, out float lipT, out float drop, out float half, out float discharge, out float radius)
        {
            lipT = half = discharge = radius = 0;
            drop = p.Sa - p.Sb;
            float dx = p.Bx - p.Ax, dz = p.Bz - p.Az;
            if (p.Pb <= 0 || drop < StepFallMinDrop || dx * dx + dz * dz < 1e-6f) return false;
            lipT = Math.Max(StepLipMin, Math.Min(StepLipMax, (drop + StepLipMargin - p.Da - p.Pa) / Math.Max(drop + p.Pb - p.Pa, 1e-3f)));
            half = p.Wa + (p.Wb - p.Wa) * lipT;
            discharge = StepDischargePerArea * half * (p.Da + (p.Db - p.Da) * lipT);
            radius = Hydrology.PlungePool(drop, discharge, 2 * half, 0, 0, half, out _);
            return true;
        }

        public const float FallDepthFrac = 0.5f, FallDepthBaseM = 0.8f, FallDepthPerDrop = 0.15f;
        public static float PoolReach(float c, float r) => c + (1 + FallRimFrac) * r + Math.Max(FallRingMinM, FallRingFrac * r) + 1f;
        public const float FallRadiusNoise = 0.25f, FallBowlNoise = 0.2f, FallBowlWaveM = 1.7f, FallRimWaveFrac = 0.7f, FallRimWaveM = 3f, FallRimHeight = 0.35f, FallRimCap = 0.15f, FallTalusWaveM = 2.5f, FallLowFrac = 1.3f;
        public const float FallTrimM = 0.1f, FallJagM = 0.6f, FallJagWaveM = 2.5f, FallRimFrac = 0.35f, FallRingMinM = 3f, FallRingFrac = 0.5f, FallLiftRise = 4f, FallBlendM = 1f, FallTalusFrac = 0.35f, FallSlumpFrac = 0.4f, FallClearM = 15f, FallOutletSlope = 1.2f, FallOutletFrac = 0.3f, FallOutletRise = 0.1f, FallFloorM = 0.02f, SurfaceFloorM = 0.02f, MouthDepthM = 0.8f, ShelfPadM = 4f, OutletReach = 1f, OutletWidth = 0.5f;

        static float AlongLip(RiverFall f, float x, float z) => (x - f.LipX) * f.DirX + (z - f.LipZ) * f.DirZ;

        static int InsertFall(RiverFall f, int from, List<float> px, List<float> pz, List<float> ps, List<float> pw, List<float> pd, List<float>[] tint)
        {
            int m = px.Count, j = -1;
            float best = float.MaxValue, bt = 0;
            for (int k = from; k + 1 < m; k++)
            {
                float ex = px[k + 1] - px[k], ez = pz[k + 1] - pz[k], l2 = ex * ex + ez * ez;
                float t = l2 > 0 ? Math.Max(0, Math.Min(1, ((f.LipX - px[k]) * ex + (f.LipZ - pz[k]) * ez) / l2)) : 0;
                float dx = px[k] + ex * t - f.LipX, dz = pz[k] + ez * t - f.LipZ, d = dx * dx + dz * dz;
                if (d < best) { best = d; j = k; bt = t; }
            }
            if (j < 0) return -1;
            float w = pw[j] + (pw[j + 1] - pw[j]) * bt, depth = pd[j] + (pd[j + 1] - pd[j]) * bt;
            int lo = j, hi = j + 1;
            while (lo >= from && AlongLip(f, px[lo], pz[lo]) > -FallTrimM - Hydrology.ShelfFlare * f.ShelfHalf) lo--;
            while (hi < m && AlongLip(f, px[hi], pz[hi]) < Hydrology.FallBaseOffsetM + FallTrimM) hi++;
            if (lo < from) return -1;
            int cut = hi - lo - 1;
            foreach (var t in tint)
            {
                float v = t[j] + (t[j + 1] - t[j]) * bt;
                t.RemoveRange(lo + 1, cut);
                t.InsertRange(lo + 1, new[] { v, v });
            }
            px.RemoveRange(lo + 1, cut); pz.RemoveRange(lo + 1, cut); ps.RemoveRange(lo + 1, cut); pw.RemoveRange(lo + 1, cut); pd.RemoveRange(lo + 1, cut);
            px.InsertRange(lo + 1, new[] { f.LipX, f.BaseX }); pz.InsertRange(lo + 1, new[] { f.LipZ, f.BaseZ });
            ps.InsertRange(lo + 1, new[] { f.LipY, f.BaseY }); pw.InsertRange(lo + 1, new[] { f.LipPts == null ? w : Math.Max(w, f.ShelfHalf + ShelfPadM), w }); pd.InsertRange(lo + 1, new[] { depth, depth });
            return lo + 1;
        }

        static void Bends(RiverLine l)
        {
            int m = l.X.Length;
            var raw = new float[m];
            var shelf = new bool[m];
            for (int i = 0; i < l.Lip.Length; i++) if (l.Falls[i].LipPts != null) shelf[l.Lip[i]] = true;
            for (int k = 1; k + 1 < m; k++)
            {
                int lo = Math.Max(0, k - 2), hi = Math.Min(m - 1, k + 2);
                float ax = l.X[k] - l.X[lo], az = l.Z[k] - l.Z[lo], bx = l.X[hi] - l.X[k], bz = l.Z[hi] - l.Z[k], cx = ax + bx, cz = az + bz;
                float la = (float)Math.Sqrt(ax * ax + az * az), lb = (float)Math.Sqrt(bx * bx + bz * bz), lc = (float)Math.Sqrt(cx * cx + cz * cz);
                if (la < 1e-3f || lb < 1e-3f || lc < 1e-3f) continue;
                float cross = ax * bz - az * bx;
                raw[k] = Math.Max(-1f, Math.Min(1f, l.W[shelf[k] ? k + 1 : k] * 2 * cross / (la * lb * lc) / BendFull));
            }
            l.K = new float[m];
            for (int k = 0; k < m; k++)
                l.K[k] = 0.25f * raw[Math.Max(0, k - 1)] + 0.5f * raw[k] + 0.25f * raw[Math.Min(m - 1, k + 1)];
        }

        static bool PoolOutlet(RiverLine l, float[] along, int k, float cm)
        {
            for (int f = 0; f < l.Lip.Length; f++)
            {
                int lip = l.Lip[f];
                if (k >= lip && along[k] - along[lip] <= Reach(Math.Max(l.W[k], l.W[k + 1]), cm) + PoolReach(l.Falls[f].PoolCentre, l.Falls[f].PoolRadius) + l.Falls[f].ShelfHalf + l.Falls[f].ShelfBow) return true;
            }
            return false;
        }

        static float[] Along(RiverLine l)
        {
            int m = l.X.Length;
            var along = new float[m];
            for (int k = 1; k < m; k++)
            {
                float dx = l.X[k] - l.X[k - 1], dz = l.Z[k] - l.Z[k - 1];
                along[k] = along[k - 1] + (float)Math.Sqrt(dx * dx + dz * dz);
            }
            return along;
        }

        static void Steps(RiverLine l, float cm, bool[] coast, ref Rng rng)
        {
            int m = l.X.Length;
            var along = Along(l);
            var mask = (bool[])coast.Clone();
            for (int k = 0; k < m && along[k] < 0.5f * cm; k++) mask[k] = true;
            for (int f = 0; f < l.Lip.Length; f++)
            {
                int lip = l.Lip[f];
                float a0 = along[lip] - 0.5f * cm, a1 = along[lip] + Math.Max(0.5f * cm, 2 * l.Falls[f].PoolRadius) + l.Falls[f].ShelfBow;
                for (int k = 0; k < m; k++) if (along[k] >= a0 && along[k] <= a1) mask[k] = true;
            }
            var ps = l.S;
            var g = new float[m];
            for (int k = 0; k < m; k++)
            {
                int lo = Math.Max(0, k - StepReach), hi = Math.Min(m - 1, k + StepReach);
                float run = along[hi] - along[lo];
                g[k] = run > 1e-3f ? Math.Max(0, ps[lo] - ps[hi]) / run : 0;
            }
            var st = (float[])ps.Clone();
            l.P = new float[m];
            l.R = new float[m];
            int i = 1;
            while (i < m)
            {
                if (g[i] < StepGradient || mask[i]) { i++; continue; }
                int a = i;
                while (i < m && g[i] >= StepGradient && !mask[i]) i++;
                int end = i - 1;
                for (int start = a; start <= end;)
                {
                    float target = rng.Range(StepDropMin, StepDropMax);
                    int b = start;
                    while (b < end && (ps[start] - ps[b] < target || b - start + 1 < StepMinPieces)) b++;
                    float half = 0;
                    for (int j = start - 1; j <= b; j++) half = Math.Max(half, l.W[j]);
                    if (2 * half > StepSpan * target)
                    {
                        for (int j = start; j <= b; j++) l.R[j] = Math.Max(l.R[j], RapidBase + (1 - RapidBase) * Math.Min(1, (g[j] - StepGradient) / (RapidFullGradient - StepGradient)));
                        start = b + 1;
                        continue;
                    }
                    for (int j = start; j <= b; j++) { st[j] = ps[b]; l.R[j] = Math.Max(l.R[j], RapidBase); }
                    float drop = PoolDrop(st[start - 1] - st[start], l.D[start]);
                    for (int j = Math.Max(0, start - 2); j < start; j++) l.R[j] = 1f;
                    for (int j = 0; j < Plunge.Length && start + j < m; j++) l.P[start + j] = Math.Max(l.P[start + j], Plunge[j] * drop);
                    start = b + 1;
                }
            }
            for (int f = 0; f < l.Lip.Length; f++)
            {
                int lip = l.Lip[f];
                for (int k = 0; k <= lip; k++) st[k] = Math.Max(st[k], l.Falls[f].LipY);
                for (int k = lip + 1; k < m; k++) st[k] = Math.Min(st[k], l.Falls[f].BaseY);
            }
            for (int k = 0; k < m; k++) if (mask[k]) { l.P[k] = 0; l.R[k] = 0; }
            for (int k = 0; k < m; k++) if (l.P[k] > 0) l.R[k] = 0;
            l.S = st;
        }

        public static List<RiverPiece> Pieces(GeneratedWorld w, List<int> starts = null, RiverOrder order = null)
        {
            var list = new List<RiverPiece>();
            if (w.Water == null) return list;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            var lines = Lines(w);
            for (int at = 0; at < lines.Count; at++)
            {
                var l = lines[at];
                starts?.Add(list.Count);
                var along = Along(l);
                int lead = 0;
                while (lead < l.X.Length && Lake(w, n, cm, l.X[lead], l.Z[lead])) lead++;
                for (int k = 0; k + 1 < l.X.Length; k++)
                {
                    bool under = k >= lead && (Lake(w, n, cm, l.X[k], l.Z[k]) || Lake(w, n, cm, l.X[k + 1], l.Z[k + 1])) && !PoolOutlet(l, along, k, cm);
                    if (under && order == null) continue;
                    var q = new RiverPiece
                    {
                        Ax = l.X[k], Az = l.Z[k], Bx = l.X[k + 1], Bz = l.Z[k + 1],
                        Sa = l.S[k], Sb = l.S[k + 1], Wa = l.W[k], Wb = l.W[k + 1], Da = l.D[k], Db = l.D[k + 1],
                        Ka = l.K[k], Kb = l.K[k + 1], Pa = l.P[k], Pb = l.P[k + 1], Ra = l.R[k], Rb = l.R[k + 1]
                    };
                    for (int f = 0; f < l.Lip.Length; f++)
                    {
                        int lip = l.Lip[f];
                        var fall = l.Falls[f];
                        bool pool = k + 1 == lip, clip = k >= lip && along[k] - along[lip] <= Reach(Math.Max(q.Wa, q.Wb), cm) + PoolReach(fall.PoolCentre, fall.PoolRadius) + fall.ShelfHalf + fall.ShelfBow;
                        if (!pool && !clip) continue;
                        q.Lx = fall.LipX; q.Lz = fall.LipZ; q.Ux = fall.DirX; q.Uz = fall.DirZ; q.Fs = fall.ShelfHalf; q.Fb = fall.ShelfBow;
                        if (pool) { q.Fy = fall.BaseY; q.Fr = fall.PoolRadius; q.Fc = fall.PoolCentre; q.Fd = Math.Min(FallDepthFrac * fall.PoolRadius, FallDepthBaseM + FallDepthPerDrop * fall.Drop); q.Ft = Hydrology.FallThrow(fall.Drop); q.Fh = fall.LipPts == null ? fall.SheetHalf : 0; q.Fw = fall.LipPts == null ? q.Wb : l.W[Math.Min(lip + 1, l.W.Length - 1)]; Isles(ref q, fall); break; }
                    }
                    order?.Add(at, list.Count, under, q, l.Mix[k].Packed);
                    if (!under) list.Add(q);
                }
            }
            var hy = w.Water;
            var spill = Spills(hy);
            foreach (var lake in hy.Lakes)
            {
                if (lake.Outlet < 0 || lake.Outflow < w.Config.RiverMinDischarge) continue;
                int below = lake.Below;
                for (int r = 0, i = 0; r < hy.Rivers.Count; r++)
                {
                    var cells = hy.Rivers[r].Cells;
                    if (cells.Count < 2) continue;
                    var l = lines[i++];
                    if ((cells[0] == below && spill[below] == lake) || !cells.Contains(below)) continue;
                    float ox = lake.Outlet % n * cm, oz = lake.Outlet / n * cm, bx = below % n * cm, bz = below / n * cm, near = float.MaxValue;
                    int j = 0;
                    for (int k = 0; k < l.X.Length; k++)
                    {
                        float dd = (l.X[k] - bx) * (l.X[k] - bx) + (l.Z[k] - bz) * (l.Z[k] - bz);
                        if (dd < near) { near = dd; j = k; }
                    }
                    starts?.Add(list.Count);
                    list.Add(new RiverPiece
                    {
                        Ax = ox, Az = oz, Bx = l.X[j], Bz = l.Z[j], Sa = Math.Max(lake.Level, l.S[j]), Sb = l.S[j],
                        Wa = OutletWidth * l.W[j], Wb = OutletWidth * l.W[j], Da = l.D[j], Db = l.D[j], Ka = l.K[j], Kb = l.K[j], Pa = l.P[j], Pb = l.P[j], Ra = l.R[j], Rb = l.R[j]
                    });
                    order?.Tints.Add(0);
                    break;
                }
            }
            order?.Close(list.Count);
            return list;
        }

        static void Isles(ref RiverPiece q, in RiverFall f)
        {
            var runs = Hydrology.LipRuns(f);
            q.Iy = f.LipY;
            if (runs.Count >= 4) { q.Ia = 0.5f * (runs[1] + runs[2]); q.Ja = 0.5f * (runs[2] - runs[1]); }
            if (runs.Count >= 6) { q.Ib = 0.5f * (runs[3] + runs[4]); q.Jb = 0.5f * (runs[4] - runs[3]); }
        }

        public const float IsleRadiusFrac = 0.6f, IsleStretch = 1.4f, IsleRiseM = 1f, IsleRisePerHalf = 0.6f, IsleSlope = 40f, IsleBack = 1f, IsleWaveM = 1.7f, IsleNoise = 0.25f, IsleCap = 0.4f;

        public static float Isle(RiverPiece q, uint seed, float x, float z)
        {
            float best = float.MinValue;
            for (int j = 0; j < 2; j++)
            {
                float half = j == 0 ? q.Ja : q.Jb, at = j == 0 ? q.Ia : q.Ib;
                if (half <= 0) continue;
                float lx = x - q.Lx, lz = z - q.Lz, along = lx * q.Ux + lz * q.Uz, side = lx * q.Uz - lz * q.Ux;
                float u = q.Fs > 0 ? Math.Max(-1f, Math.Min(1f, at / q.Fs)) : 0;
                float n = Math.Max(-1f, Math.Min(1f, Noise.Gradient(seed, x / IsleWaveM + 7.1f * j, z / IsleWaveM - 3.9f * j)));
                float r = IsleRadiusFrac * half * (1 + IsleNoise * n), rise = (IsleRiseM + IsleRisePerHalf * half) * (1 + IsleNoise * n);
                float a = (along - q.Fb * u * u) / IsleStretch + IsleBack * IsleRadiusFrac * half, sd = side - at, e = (float)Math.Sqrt(a * a + sd * sd);
                float top = q.Iy + rise - IsleCap * rise * Sq(Math.Min(1f, e / r));
                best = Math.Max(best, e <= r ? top : top - IsleSlope * (e - r));
            }
            return best;
        }

        static float Isles<T>(T c, int s0, int s1, float x, float z, float h) where T : struct, INearCells
        {
            for (int k = s0; k < s1; k++)
            {
                var q = c.Piece(c.PieceAt(k));
                if (q.Ja > 0) h = Math.Max(h, Isle(q, c.RiverSeed + 6u, x, z));
            }
            return h;
        }

        static bool Lake(GeneratedWorld w, int n, float cm, float x, float z)
        {
            int i = CellOf(x, z, cm, n);
            return w.Water.Lake(i) >= 0;
        }

        static void Smooth(List<float> p)
        {
            var o = new List<float>(p.Count * 2) { p[0] };
            for (int k = 0; k + 1 < p.Count; k++)
            {
                o.Add(p[k] + (p[k + 1] - p[k]) * 0.25f);
                o.Add(p[k] + (p[k + 1] - p[k]) * 0.75f);
            }
            o.Add(p[p.Count - 1]);
            p.Clear();
            p.AddRange(o);
        }

        public static int CellOf(float x, float z, float cm, int n)
        {
            int i = Clamp((int)Math.Floor(x / cm + 0.5f), n), k = Clamp((int)Math.Floor(z / cm + 0.5f), n);
            return k * n + i;
        }

        public static void PieceRange<T>(in T c, int cell, out int s0, out int s1) where T : struct, INearCells
        {
            int stride = WorldConfig.ReferenceStrideFor(c.CellMeters);
            NodeRange(c, NodeLayout.Across(c.N, stride), NodeLayout.Nearest(c.N, stride, cell), out s0, out s1);
        }

        public static void PieceRange<T>(in T c, float x, float z, out int s0, out int s1) where T : struct, INearCells
        {
            int stride = WorldConfig.ReferenceStrideFor(c.CellMeters), m = NodeLayout.Across(c.N, stride);
            NodeRange(c, m, CellOf(x, z, c.CellMeters * stride, m), out s0, out s1);
        }

        static void NodeRange<T>(in T c, int m, int node, out int s0, out int s1) where T : struct, INearCells
        {
            s0 = s1 = 0;
            CellMap.Place(m, node, out int b, out int l);
            int s = c.PieceSlot(b);
            if (s == 0) return;
            int k = CellMap.Rank(c.PieceBits(s + (l >> 6)), c.PieceBase(s + (l >> 6)), l);
            if (k < 0) return;
            s0 = k == 0 ? 0 : c.PieceEnd(k - 1);
            s1 = c.PieceEnd(k);
        }

        static float AmpAt<T>(in T c, float gx, float gz, int i00, int i10, int i01, int i11, float tx, float tz) where T : struct, INearCells
        {
            int stride = WorldConfig.ReferenceStrideFor(c.CellMeters);
            if (stride == 1) return Lerp2(c.Amp(i00), c.Amp(i10), c.Amp(i01), c.Amp(i11), tx, tz);
            ReferenceCell(c, gx, gz, out i00, out i10, out i01, out i11, out tx, out tz);
            return Lerp2(c.Amp(i00), c.Amp(i10), c.Amp(i01), c.Amp(i11), tx, tz);
        }

        internal static void ReferenceCell<T>(in T c, float gx, float gz, out int i00, out int i10, out int i01, out int i11, out float tx, out float tz) where T : struct, INearCells
        {
            int stride = WorldConfig.ReferenceStrideFor(c.CellMeters), m = NodeLayout.Across(c.N, stride);
            float ux = gx / stride, uz = gz / stride;
            int x0 = (int)Math.Floor(ux), z0 = (int)Math.Floor(uz);
            int ax = Clamp(x0, m), az = Clamp(z0, m), bx = Clamp(x0 + 1, m), bz = Clamp(z0 + 1, m);
            i00 = az * m + ax; i10 = az * m + bx; i01 = bz * m + ax; i11 = bz * m + bx;
            tx = ux - x0; tz = uz - z0;
        }

        static float AmpOver<T>(in T c, int cell) where T : struct, INearCells
        {
            int stride = WorldConfig.ReferenceStrideFor(c.CellMeters);
            if (stride == 1) return c.Amp(cell);
            int n = c.N, m = NodeLayout.Across(n, stride), x = cell % n, z = cell / n;
            int ax = x / stride, az = z / stride, bx = Math.Min((x + stride - 1) / stride, m - 1), bz = Math.Min((z + stride - 1) / stride, m - 1);
            return Math.Max(Math.Max(c.Amp(az * m + ax), c.Amp(az * m + bx)), Math.Max(c.Amp(bz * m + ax), c.Amp(bz * m + bx)));
        }

        public static void Index(List<RiverPiece> pieces, int n, float cm, out CellMap map, out int[] items)
        {
            var counts = new int[n * n + 1];
            var cells = new List<int>[pieces.Count];
            float half = 0.75f * cm;
            for (int p = 0; p < pieces.Count; p++)
            {
                var q = pieces[p];
                float r = Reach(Math.Max(q.Wa, q.Wb), cm) + half + (q.Fr > 0 ? PoolReach(q.Fc, q.Fr) + q.Fs + q.Fb : 0);
                int x0 = Clamp((int)Math.Floor((Math.Min(q.Ax, q.Bx) - r) / cm), n), x1 = Clamp((int)Math.Ceiling((Math.Max(q.Ax, q.Bx) + r) / cm), n);
                int z0 = Clamp((int)Math.Floor((Math.Min(q.Az, q.Bz) - r) / cm), n), z1 = Clamp((int)Math.Ceiling((Math.Max(q.Az, q.Bz) + r) / cm), n);
                var l = new List<int>();
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        Project(q, x * cm, z * cm, out float d, out _);
                        if (d <= r) { l.Add(z * n + x); counts[z * n + x + 1]++; }
                    }
                cells[p] = l;
            }
            var held = new List<int>();
            for (int i = 0; i < n * n; i++) if (counts[i + 1] > 0) held.Add(i);
            map = CellMap.Build(n, held, held);
            int end = 0;
            for (int k = 0; k < map.Count; k++)
            {
                int cell = map.Value[k];
                map.Value[k] = end += counts[cell + 1];
                counts[cell + 1] = map.Value[k] - counts[cell + 1];
            }
            items = new int[end];
            for (int p = 0; p < pieces.Count; p++)
                foreach (int c in cells[p]) items[counts[c + 1]++] = p;
        }

        static float StageGradient(RiverPiece q)
        {
            if (q.Ax == q.Lx && q.Az == q.Lz && (q.Ux != 0 || q.Uz != 0)) return 0f;
            float ex = q.Bx - q.Ax, ez = q.Bz - q.Az, l = (float)Math.Sqrt(ex * ex + ez * ez);
            return l > 1e-3f ? Math.Abs(q.Sb - q.Sa) / l : 0f;
        }

        public static void Project(RiverPiece q, float x, float z, out float d, out float t)
        {
            float ex = q.Bx - q.Ax, ez = q.Bz - q.Az, l2 = ex * ex + ez * ez;
            t = l2 > 0 ? ((x - q.Ax) * ex + (z - q.Az) * ez) / l2 : 0;
            t = t < 0 ? 0 : t > 1 ? 1 : t;
            if (q.Fs > 0 && q.Fr > 0)
            {
                float u = Math.Max(-1f, Math.Min(1f, ((x - q.Lx) * q.Uz - (z - q.Lz) * q.Ux) / q.Fs)), shift = q.Fb * u * u * t;
                x -= q.Ux * shift;
                z -= q.Uz * shift;
                t = l2 > 0 ? ((x - q.Ax) * ex + (z - q.Az) * ez) / l2 : 0;
                t = t < 0 ? 0 : t > 1 ? 1 : t;
            }
            float dx = x - q.Ax - ex * t, dz = z - q.Az - ez * t;
            d = (float)Math.Sqrt(dx * dx + dz * dz);
        }

        public static void Frame(RiverPiece q, float x, float z, out float along, out float side)
        {
            float lx = x - q.Lx, lz = z - q.Lz;
            along = lx * q.Ux + lz * q.Uz;
            side = lx * q.Uz - lz * q.Ux;
            if (q.Fs <= 0) { side = Math.Abs(side); return; }
            float u = Math.Max(-1f, Math.Min(1f, side / q.Fs));
            along -= q.Fb * u * u;
            side = Math.Max(0, Math.Abs(side) - q.Fs);
        }

        static float PoolDist(RiverPiece q, float along, float side) => (float)Math.Sqrt((along - q.Fc) * (along - q.Fc) + side * side);

        public const float DetailReach = GullyFrac + RockWeathering.DownFrac + CragFrac + Relief.ReachFrac, OutcropUpReach = OutcropReach * OutcropSteepReach * OutcropFrac * (1 + OutcropTilt) * (1 + CrestTooth);
        public const float OutcropTopM = 1f + OutcropGradMax * OutcropCellM * OutcropCapHi * (1 - OutcropCapVary) * (1 + 2 * OutcropTilt) / ((1 + OutcropScarp) * (1 - OutcropLacunarity));
        public const float OutcropDownM = (OutcropScree + OutcropScreeBlend) * OutcropMaxM * (1 + CrestTooth);
        const float SeaShare = 0.6f;

        public static float ReachUp(float amp) => DetailReach * amp + Math.Min(OutcropUpReach * amp, OutcropTopM);
        public static float ReachDown(float amp) => DetailReach * amp + Math.Min((OutcropScree + OutcropScreeBlend) * OutcropFrac * (1 + CrestTooth) * amp, OutcropDownM);
        const float Deepest = (1 + BarSkew) * (1 + BedNoise);

        public static void Range<T>(T c, float x0, float z0, float x1, float z1, out float lo, out float hi) where T : struct, INearCells
        {
            int n = c.N;
            float amp = 0, wlo = float.MaxValue, whi = float.MinValue;
            lo = float.MaxValue; hi = float.MinValue;
            Window(n, c.CellMeters, x0, z0, x1, z1, out int i0, out int i1, out int k0, out int k1);
            for (int k = k0; k <= k1; k++)
                for (int i = i0; i <= i1; i++)
                {
                    CellRange(c, k * n + i, out float h, out float top, out float a, out float clo, out float chi);
                    lo = Math.Min(lo, h); hi = Math.Max(hi, top); amp = Math.Max(amp, a);
                    wlo = Math.Min(wlo, clo); whi = Math.Max(whi, chi);
                }
            float ledge = LedgeMaxM * Grid.Smoothstep(CragGridLo, CragGridHi, (hi - lo) / c.CellMeters);
            lo -= ReachDown(amp) + ledge; hi += ReachUp(amp) + ledge;
            lo = Math.Min(lo, wlo); hi = Math.Max(hi, whi);
        }

        public static void Window(int n, float cm, float x0, float z0, float x1, float z1, out int i0, out int i1, out int k0, out int k1)
        {
            i0 = Clamp((int)Math.Floor(x0 / cm) - 1, n); i1 = Clamp((int)Math.Ceiling(x1 / cm) + 1, n);
            k0 = Clamp((int)Math.Floor(z0 / cm) - 1, n); k1 = Clamp((int)Math.Ceiling(z1 / cm) + 1, n);
        }

        public static void CellRange<T>(T c, int cell, out float h, out float top, out float amp, out float wlo, out float whi) where T : struct, INearCells
        {
            h = c.Height(cell); top = h + Dunes.Top(c, cell); amp = AmpOver(c, cell);
            wlo = float.MaxValue; whi = float.MinValue;
            PieceRange(c, cell, out int s0, out int s1);
            for (int q = s0; q < s1; q++)
            {
                var p = c.Piece(c.PieceAt(q));
                wlo = Math.Min(wlo, Math.Min(Math.Min(p.Sa - p.Da * Deepest - p.Pa, p.Sb - p.Db * Deepest - p.Pb), 0.5f * Math.Min(Math.Min(p.Sa, p.Sb), Erosion.MinLandHeight)));
                whi = Math.Max(whi, Math.Max(p.Sa + Rise(p.Wa), p.Sb + Rise(p.Wb)) + 1f);
                if (p.Fr > 0) wlo = Math.Min(wlo, p.Fy - FallLowFrac * p.Fd);
                if (p.Ja > 0) whi = Math.Max(whi, p.Iy + (IsleRiseM + IsleRisePerHalf * Math.Max(p.Ja, p.Jb)) * (1 + IsleNoise) + 1f);
            }
        }

        public static float Smooth<T>(T c, float x, float z) where T : struct, INearCells
        {
            float cm = c.CellMeters;
            return Coast(c, x / cm, z / cm);
        }

        public static float Coast<T>(T c, float gx, float gz) where T : struct, INearCells
        {
            float b = Base(c, gx, gz);
            if (Math.Abs(b) >= CutBandM) return b;
            int n = c.N, x0 = (int)Math.Floor(gx), z0 = (int)Math.Floor(gz);
            float tx = gx - x0, tz = gz - z0;
            int ax = Clamp(x0, n), az = Clamp(z0, n), bx = Clamp(x0 + 1, n), bz = Clamp(z0 + 1, n);
            int i00 = az * n + ax, i10 = az * n + bx, i01 = bz * n + ax, i11 = bz * n + bx;
            float bare = Lerp2(c.Bare(i00), c.Bare(i10), c.Bare(i01), c.Bare(i11), tx, tz);
            float hard = Lerp2(c.Hard(i00), c.Hard(i10), c.Hard(i01), c.Hard(i11), tx, tz);
            float r = CutMaxM * RockMass.Erodible(hard) * bare;
            if (r <= CutFloorM) return b;
            float cm = c.CellMeters, sx = Base(c, gx + 0.5f, gz) - Base(c, gx - 0.5f, gz), sz = Base(c, gx, gz + 0.5f) - Base(c, gx, gz - 0.5f);
            float grad = (float)Math.Sqrt(sx * sx + sz * sz), slope = Math.Min(grad / cm, CutBandM / (CutReach * CutMaxM));
            if (Math.Abs(b) >= CutReach * r * slope + 1e-3f) return b;
            float x = gx * cm, z = gz * cm, off = Lerp2(c.Offset(i00), c.Offset(i10), c.Offset(i01), c.Offset(i11), tx, tz);
            float width = Math.Max(RockWeathering.GrooveHardM + (RockWeathering.GrooveSoftM - RockWeathering.GrooveHardM) * (1 - hard), CutFlare * r);
            float px = gx - (float)Math.Round(gx), pz = gz - (float)Math.Round(gz);
            float k = r * RockWeathering.Joints(c.RockSeed, c.JointAx, c.JointAz, c.JointBx, c.JointBz, x, z, b + off, width) * (1 - Grid.Smoothstep(r, CutReach * r, Math.Abs(b) / Math.Max(slope, 1e-4f))) * Grid.Smoothstep(0, CoastPin * CoastPin, px * px + pz * pz);
            k -= CutFloorM;
            if (k <= 0 || grad <= 0) return b;
            float inv = k / (cm * grad);
            return Base(c, gx - sx * inv, gz - sz * inv);
        }

        public static float Fill<T>(T c, float x, float z) where T : struct, INearCells => Sample(c, x, z) - Sample(c, x, z, false);

        public static float Sample<T>(T c, float x, float z, bool banks = true) where T : struct, INearCells
        {
            int n = c.N;
            float cm = c.CellMeters, gx = x / cm, gz = z / cm;
            float b = Coast(c, gx, gz);
            int x0 = (int)Math.Floor(gx), z0 = (int)Math.Floor(gz);
            float tx = gx - x0, tz = gz - z0;
            int ax = Clamp(x0, n), az = Clamp(z0, n), bx = Clamp(x0 + 1, n), bz = Clamp(z0 + 1, n);
            int i00 = az * n + ax, i10 = az * n + bx, i01 = bz * n + ax, i11 = bz * n + bx;
            float a = Math.Min(AmpAt(c, gx, gz, i00, i10, i01, i11, tx, tz), SeaShare * Math.Max(0, b));

            PieceRange(c, x, z, out int s0, out int s1);
            float fade = 1f, f = Fade(cm);
            bool near = false, falls = false, isles = false;
            PieceMask mask = new PieceMask(s1 - s0), hold = mask;
            Span<float> pd = stackalloc float[HoldCap], pt = stackalloc float[HoldCap];
            if (s1 - s0 > HoldCap) Fallbacks.Add(Fallbacks.PieceCacheFull);
            for (int k = s0; k < s1; k++)
            {
                var q = c.Piece(c.PieceAt(k));
                Project(q, x, z, out float d, out float t);
                if (k - s0 < HoldCap) { pd[k - s0] = d; pt[k - s0] = t; }
                falls |= q.Fr > 0;
                isles |= q.Ja > 0;
                if (q.Fr > 0 && PoolZone(q, x, z, f)) near = true;
                float w = q.Wa + (q.Wb - q.Wa) * t, wb = w + Bank(w);
                if (d < wb + f + MaskPadM) mask.Set(k - s0);
                if (d < wb + Math.Min(Bank(w), f) + MaskPadM) hold.Set(k - s0);
                if (d >= wb + f) continue;
                fade = Math.Min(fade, Grid.Smoothstep(wb, wb + f, d));
                near = true;
            }

            float h = b;
            if (a > 0 && fade > 0)
            {
                h += fade * (Fine(c, x, z, b, a, tx, tz, ax, az, bx, bz) + Relief.At(c, x, z, a, gx, gz));
            }
            h += Dunes.At(c, x, z);
            if (!near) return isles ? Isles(c, s0, s1, x, z, h) : h;
            if (falls) h = Carve(c, s0, s1, x, z, h, f);

            float raised = h, sea = Grid.Smoothstep(0.75f, 1, Lerp2(SeaWeight(c.Height(i00)), SeaWeight(c.Height(i10)), SeaWeight(c.Height(i01)), SeaWeight(c.Height(i11)), tx, tz));
            float shore = LakeNear(c, i00, i10, i01, i11, tx, tz, out float lake);
            for (int k = s0; banks && k < s1; k++)
            {
                if (!mask.Has(k - s0)) continue;
                var q = c.Piece(c.PieceAt(k));
                Cached(q, k - s0, pd, pt, x, z, out float d, out float t);
                if (q.Fr <= 0 && q.Ax == q.Lx && q.Az == q.Lz && (q.Ux != 0 || q.Uz != 0)) t = 0;
                float w = q.Wa + (q.Wb - q.Wa) * t, wb = w + Bank(w);
                if (d >= wb + f) continue;
                float s = q.Sa + (q.Sb - q.Sa) * t, top = SmoothMax(h, s + Rise(w), 1f);
                if (shore > 0) top += (Math.Max(h, Math.Min(top, lake - LakeGapM + Math.Max(0, s + LakeHoldK * (s - lake) - lake + LakeGapM) * (1 - Grid.Smoothstep(wb, wb + Math.Min(Bank(w), f), d)))) - top) * shore;
                float ex = q.Bx - q.Ax, ez = q.Bz - q.Az, el = (float)Math.Sqrt(ex * ex + ez * ez), along = el > 1e-3f ? ((x - q.Ax) * ex + (z - q.Az) * ez) / el : 0;
                float cap = Grid.Smoothstep(0, Math.Min(Bank(w), f), Math.Max(along - el, -along)) * Math.Max(sea, shore);
                raised = Math.Max(raised, h + (top - h) * (1 - Grid.Smoothstep(wb, wb + f + (Math.Min(Bank(w), f) - f) * sea, d)) * (falls ? 1 - Gorge(c, s0, s1, x, z, s, f) : 1) * Grid.Smoothstep(0, Erosion.MinLandHeight, s) * (1 - cap) * (1 - sea * (1 - Grid.Smoothstep(2 * Erosion.MinLandHeight, 4 * Erosion.MinLandHeight, s))));
            }
            float cut = float.MaxValue, pool = float.MaxValue, bank = 1, off = 1, rim = 1, banked = 0, low = Math.Min(h, 0.5f * Erosion.MinLandHeight), land = low;
            Span<float> hs = stackalloc float[HoldCap], ha = stackalloc float[HoldCap], hm = stackalloc float[HoldCap], hp = stackalloc float[HoldCap];
            int hn = -1;
            bool hasJag = false, hasNb = false, hasRough = false, hasBoulder = false;
            float jag = 0, nb = 0, rough = 0, boulderNoise = 0;
            for (int k = s0; k < s1; k++)
            {
                if (!falls && !mask.Has(k - s0)) continue;
                var q = c.Piece(c.PieceAt(k));
                if (q.Fr > 0 && PoolZone(q, x, z, f)) low = Math.Min(low, Math.Max(FallFloorM, 0.5f * Math.Min(q.Fy, Erosion.MinLandHeight)));
                if (falls && q.Fr <= 0)
                {
                    Cached(q, k - s0, pd, pt, x, z, out float d0, out float t0);
                    float w0 = q.Wa + (q.Wb - q.Wa) * t0, b0 = Bank(w0), ex0 = q.Bx - q.Ax, ez0 = q.Bz - q.Az, l0 = (float)Math.Sqrt(ex0 * ex0 + ez0 * ez0);
                    float a0 = l0 > 1e-3f ? ((x - q.Ax) * ex0 + (z - q.Az) * ez0) / l0 : 0, inside = Grid.Smoothstep(0, FallBlendM, a0) * Grid.Smoothstep(0, FallBlendM, l0 - a0);
                    off = Math.Min(off, Grid.Smoothstep(w0, w0 + b0, d0));
                    rim = Math.Min(rim, 1 - inside * (1 - Grid.Smoothstep(w0 + b0, w0 + b0 + FallBlendM, d0)));
                }
                if (!mask.Has(k - s0)) continue;
                Cached(q, k - s0, pd, pt, x, z, out float d, out float t);
                float w = q.Wa + (q.Wb - q.Wa) * t, wb = w + Bank(w);
                bank = Math.Min(bank, Grid.Smoothstep(w, wb, d));
                if (q.Fr <= 0 && d < wb + Bank(w)) banked = 1;
                if (d >= wb + f) continue;
                float gate = 1;
                if (!(q.Fr > 0 || (q.Ux == 0 && q.Uz == 0)))
                {
                    if (!hasJag) { jag = Jag(c, x, z); hasJag = true; }
                    gate = Grid.Smoothstep(-FallTrimM - Math.Max(0, Math.Min(d, Math.Abs((x - q.Lx) * q.Uz - (z - q.Lz) * q.Ux)) - w), 0, ShearAlong(q, x, z) - jag);
                }
                float s = q.Sa + (q.Sb - q.Sa) * t, depth = q.Da + (q.Db - q.Da) * t, top = SmoothMax(h, s + Rise(w), 1f), p;
                float ex = q.Bx - q.Ax, ez = q.Bz - q.Az, el = (float)Math.Sqrt(ex * ex + ez * ez);
                float lat = el > 1e-3f ? ((z - q.Az) * ex - (x - q.Ax) * ez) / el : 0;
                float bend = q.Ka + (q.Kb - q.Ka) * t, inner = Math.Max(-1f, Math.Min(1f, bend * lat / w));
                float bar = Math.Min(BarLiftFrac * depth, 0.5f * Rise(w)) * Grid.Smoothstep(0.3f, 1f, inner);
                if (d < w)
                {
                    float bed = 1 - d * d / (w * w), plunge = q.Pa + (q.Pb - q.Pa) * t, rapid = q.Ra + (q.Rb - q.Ra) * t;
                    if (!hasRough) { rough = 1 + BedNoise * Math.Max(-1f, Math.Min(1f, Noise.Gradient(c.RiverSeed + 2u, x / BedNoiseM, z / BedNoiseM))); hasRough = true; }
                    if (rapid > 0 && !hasBoulder) { boulderNoise = Grid.Smoothstep(-0.2f, 0.8f, Noise.Gradient(c.RiverSeed + 3u, x / BoulderM, z / BoulderM)); hasBoulder = true; }
                    float boulder = rapid > 0 ? rapid * BoulderFrac * depth * boulderNoise : 0;
                    float mouth = MouthDepthM * bed * (1 - Grid.Smoothstep(0.5f * Erosion.MinLandHeight, Erosion.MinLandHeight, s));
                    p = Math.Max(s - bed * (depth * (1 - BarSkew * inner) * rough + plunge - boulder) - mouth + bar * (1 - bed), 0.5f * Math.Min(s, Erosion.MinLandHeight) - mouth);
                    low = Math.Min(low, land + (Math.Max(SurfaceFloorM, 0.5f * Math.Min(s, Erosion.MinLandHeight)) - mouth - land) * (1 - Grid.Smoothstep(0.5f * w, w, d)));
                }
                else
                {
                    if (hn == -1) hn = Held(c, s0, s1, hold, pd, pt, x, z, h, f, hs, ha, hm, hp);
                    top = hn < 0 ? Math.Max(top, Hold(c, s0, s1, hold, pd, pt, x, z, h, s, f)) : Hold(hs, ha, hm, hp, hn, h, s, top);
                    if (!hasNb) { nb = 0.5f + 0.5f * Math.Max(-1f, Math.Min(1f, Noise.Gradient(c.RiverSeed, x / BankNoiseM, z / BankNoiseM) + 0.5f * Noise.Gradient(c.RiverSeed + 1u, 2.3f * x / BankNoiseM, 2.3f * z / BankNoiseM))); hasNb = true; }
                    wb = w + Math.Max(Bank(w) * (1 - CutShrink * Math.Max(0, -inner)) * (1 - BankNoise * nb), Math.Min(Bank(w), (top - s - bar) / MaxBankSlope));
                    float r = Math.Min(WallRampM, 2f * (wb - w));
                    float u = d < wb ? (d - w) / (wb - w) : 1, ss = Grid.Smoothstep(0, 1, u), shape = ss + (u * u - ss) * Math.Max(0, inner);
                    p = (d < wb ? s + bar + (top - s - bar) * shape : top) + (WallSlope + 2f * StageGradient(q)) * Ramp(d - wb + 0.5f * r, r);
                    if (d >= wb) p += WallLift * Grid.Smoothstep(wb + 0.5f * f, wb + f, d);
                }
                cut = Math.Min(cut, p + (1 - gate) * Math.Max(0, raised + FallClearM - p));
            }
            for (int k = s0; falls && k < s1; k++)
            {
                var q = c.Piece(c.PieceAt(k));
                if (q.Fr <= 0) continue;
                float v = Pool(c, q, x, z, raised, out float carve), reach = PoolReach(q.Fc, q.Fr), along = (x - q.Lx) * q.Ux + (z - q.Lz) * q.Uz;
                float past = Math.Max(Grid.Smoothstep(reach, reach + 0.5f * f, along), banked * bank * (1 - Grid.Smoothstep(-FallBlendM, 0, PoolCircle(q, x, z))));
                v += Math.Min(carve, Math.Max(0, raised + FallBlendM - v)) * Grid.Smoothstep(0.5f, 1f, Math.Min(bank, off)) * (1 - rim) * (1 - Grid.Smoothstep(-FallBlendM, 0, PoolEdge(q, x, z)));
                pool = Math.Min(pool, cut < float.MaxValue ? v + past * Math.Max(0, cut - v) : v);
            }
            float ground = Math.Max(PolyMin(PolyMin(raised, cut, CutSoft), pool, FallBlendM), low);
            return isles ? Isles(c, s0, s1, x, z, ground) : ground;
        }

        static float Hold<T>(T c, int s0, int s1, PieceMask mask, ReadOnlySpan<float> pd, ReadOnlySpan<float> pt, float x, float z, float h, float s, float f) where T : struct, INearCells
        {
            float top = h;
            for (int k = s0; k < s1; k++)
            {
                if (!mask.Has(k - s0)) continue;
                var q = c.Piece(c.PieceAt(k));
                Cached(q, k - s0, pd, pt, x, z, out float d, out float t);
                float w = q.Wa + (q.Wb - q.Wa) * t, wb = w + Bank(w), reach = Math.Min(Bank(w), f);
                if (d >= wb + reach) continue;
                float sq = q.Sa + (q.Sb - q.Sa) * t;
                if (sq <= s) continue;
                top = Math.Max(top, h + Math.Max(0, sq + Rise(w) - h) * (1 - Grid.Smoothstep(wb, wb + reach, d)) * Grid.Smoothstep(0, HoldStageM, sq - s));
            }
            return top;
        }

        const int HoldCap = 256;

        static void Cached(in RiverPiece q, int i, ReadOnlySpan<float> pd, ReadOnlySpan<float> pt, float x, float z, out float d, out float t)
        {
            if (i < HoldCap) { d = pd[i]; t = pt[i]; }
            else Project(q, x, z, out d, out t);
        }

        static int Held<T>(T c, int s0, int s1, PieceMask mask, ReadOnlySpan<float> pd, ReadOnlySpan<float> pt, float x, float z, float h, float f, Span<float> hs, Span<float> ha, Span<float> hm, Span<float> hp) where T : struct, INearCells
        {
            int n = Gather(c, s0, s1, mask, pd, pt, x, z, h, f, hs, ha);
            if (n <= 0) return n;
            for (int i = 1; i < n; i++)
            {
                float ks = hs[i], ka = ha[i];
                int j = i - 1;
                for (; j >= 0 && hs[j] > ks; j--) { hs[j + 1] = hs[j]; ha[j + 1] = ha[j]; }
                hs[j + 1] = ks; ha[j + 1] = ka;
            }
            hm[n - 1] = ha[n - 1];
            for (int i = n - 2; i >= 0; i--) hm[i] = Math.Max(hm[i + 1], ha[i]);
            hp[0] = ha[0];
            for (int i = 1; i < n; i++) hp[i] = Math.Max(hp[i - 1], ha[i]);
            return n;
        }

        static int Gather<T>(T c, int s0, int s1, PieceMask mask, ReadOnlySpan<float> pd, ReadOnlySpan<float> pt, float x, float z, float h, float f, Span<float> hs, Span<float> ha) where T : struct, INearCells
        {
            int n = 0;
            for (int k = s0; k < s1; k++)
            {
                if (!mask.Has(k - s0)) continue;
                var q = c.Piece(c.PieceAt(k));
                Cached(q, k - s0, pd, pt, x, z, out float d, out float t);
                float w = q.Wa + (q.Wb - q.Wa) * t, wb = w + Bank(w), reach = Math.Min(Bank(w), f);
                if (d >= wb + reach) continue;
                float sq = q.Sa + (q.Sb - q.Sa) * t, a = Math.Max(0, sq + Rise(w) - h) * (1 - Grid.Smoothstep(wb, wb + reach, d));
                if (a == 0) continue;
                if (n == HoldCap) { Fallbacks.Add(Fallbacks.HoldFull); return -2; }
                hs[n] = sq;
                ha[n++] = a;
            }
            return n;
        }

        static float Hold(ReadOnlySpan<float> hs, ReadOnlySpan<float> ha, ReadOnlySpan<float> hm, ReadOnlySpan<float> hp, int n, float h, float s, float top)
        {
            int lo = 0, hi = n;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (hs[mid] <= s) lo = mid + 1; else hi = mid;
            }
            int e = n;
            hi = n;
            while (lo < hi)
            {
                int mid = (lo + hi) >> 1;
                if (hs[mid] - s >= HoldStageM) e = hi = mid; else lo = mid + 1;
            }
            top = Math.Max(top, h);
            if (e < n) top = Math.Max(top, h + hm[e]);
            for (int i = e - 1; i >= 0 && hs[i] > s; i--)
            {
                float g = Grid.Smoothstep(0, HoldStageM, hs[i] - s);
                if (h + hp[i] * g <= top) break;
                top = Math.Max(top, h + ha[i] * g);
            }
            return top;
        }

        static float Gorge<T>(T c, int s0, int s1, float x, float z, float s, float f) where T : struct, INearCells
        {
            float g = 0;
            for (int k = s0; k < s1; k++)
            {
                var q = c.Piece(c.PieceAt(k));
                if (q.Fr <= 0 || s <= q.Fy) continue;
                float band = Math.Min(f, 2 * (s - q.Fy) / FallOutletSlope);
                float lx = x - q.Lx, lz = z - q.Lz;
                g = Math.Max(g, Outlet(q, x, z, q.Fr * (1 + FallRadiusNoise), band) * Grid.Smoothstep(q.Fy, q.Fy + FallBlendM, s) * (1 - Grid.Smoothstep(0.5f * f, f, (float)Math.Sqrt(lx * lx + lz * lz))));
            }
            return g;
        }

        static float Carve<T>(T c, int s0, int s1, float x, float z, float h, float f) where T : struct, INearCells
        {
            float cut = 0;
            for (int k = s0; k < s1; k++)
            {
                var q = c.Piece(c.PieceAt(k));
                if (q.Fr > 0 || (q.Ux == 0 && q.Uz == 0)) continue;
                float g = Below(q, x, z, f);
                if (g <= 0) continue;
                Project(q, x, z, out float d, out float t);
                float w = q.Wa + (q.Wb - q.Wa) * t, e = Math.Max(0, d - w);
                if (e >= f) continue;
                cut = Math.Max(cut, g * ((1 - Grid.Smoothstep(0.5f * f, f, e)) * Math.Max(0, h - (q.Sa + (q.Sb - q.Sa) * t) - Rise(w) - FallOutletSlope * e)));
            }
            return h - cut;
        }

        static float Below(RiverPiece q, float x, float z, float f)
        {
            Frame(q, x, z, out float along, out float side);
            return Grid.Smoothstep(0, FallJagM, along) * (1 - Grid.Smoothstep(0.5f * f, f, (float)Math.Sqrt(along * along + side * side)));
        }

        static float Outlet(RiverPiece q, float x, float z, float half, float band)
        {
            float along = (x - q.Lx) * q.Ux + (z - q.Lz) * q.Uz, side = Math.Abs((x - q.Lx) * q.Uz - (z - q.Lz) * q.Ux);
            if (along <= FallJagM) return 0;
            float flare = Math.Min(along - FallJagM, band);
            return Grid.Smoothstep(FallJagM, FallJagM + FallBlendM, along) * (1 - Grid.Smoothstep(0.5f * flare, flare + FallBlendM, side - half));
        }

        static float Jag<T>(T c, float x, float z) where T : struct, INearCells
            => FallJagM * Math.Max(-1f, Math.Min(1f, Noise.Gradient(c.RiverSeed + 4u, x / FallJagWaveM + 0.37f, z / FallJagWaveM - 0.61f)));

        static float ShearAlong(RiverPiece q, float x, float z)
        {
            Frame(q, x, z, out float along, out _);
            return along;
        }

        public static bool PoolNear(RiverPiece q, float x, float z)
        {
            Frame(q, x, z, out float along, out float side);
            return PoolDist(q, along, side) < PoolReach(q.Fc, q.Fr) - q.Fc;
        }

        public static bool PoolZone(RiverPiece q, float x, float z, float f)
        {
            float along = (x - q.Lx) * q.Ux + (z - q.Lz) * q.Uz, side = Math.Abs((x - q.Lx) * q.Uz - (z - q.Lz) * q.Ux);
            return PoolNear(q, x, z) || (along > FallJagM && along < PoolReach(q.Fc, q.Fr) + f && side < q.Fw + OutletRing(q.Fr) + FallBlendM);
        }

        static float PoolMargin(RiverPiece q, float x, float z, float f)
        {
            float along = (x - q.Lx) * q.Ux + (z - q.Lz) * q.Uz, side = Math.Abs((x - q.Lx) * q.Uz - (z - q.Lz) * q.Ux);
            return Math.Max(PoolCircle(q, x, z), Math.Min(Math.Min(along - FallJagM, PoolReach(q.Fc, q.Fr) + f - along), q.Fw + OutletRing(q.Fr) + FallBlendM - side));
        }

        static float PoolCircle(RiverPiece q, float x, float z)
        {
            Frame(q, x, z, out float sa, out float ss);
            return PoolReach(q.Fc, q.Fr) - q.Fc - PoolDist(q, sa, ss);
        }

        static float PoolEdge(RiverPiece q, float x, float z)
        {
            Frame(q, x, z, out float sa, out float ss);
            return q.Fr * (1 + FallRadiusNoise) - PoolDist(q, sa, ss);
        }

        static float OutletRing(float r) => Math.Max(FallRingMinM, FallRingFrac * r);

        public static bool InPoolWater(RiverPiece q, float x, float z)
        {
            Frame(q, x, z, out float along, out float side);
            return q.Fr > 0 && PoolDist(q, along, side) < q.Fr * (1 + FallRadiusNoise);
        }

        static float Pool<T>(T c, RiverPiece q, float x, float z, float top, out float carve) where T : struct, INearCells
        {
            carve = 0;
            Frame(q, x, z, out float sa, out float ss);
            float along = (x - q.Lx) * q.Ux + (z - q.Lz) * q.Uz;
            float f = Fade(c.CellMeters), reach = PoolReach(q.Fc, q.Fr);
            if (sa < Jag(c, x, z) || !PoolZone(q, x, z, f)) return float.MaxValue;
            float dist = PoolDist(q, sa, ss);
            float wave = 1f + 0.6f * q.Fr;
            float rn = q.Fr * (1 + FallRadiusNoise * Math.Max(-0.6f, Math.Min(1f, Noise.Gradient(c.RiverSeed + 4u, x / wave + 17.3f, z / wave - 5.1f))));
            float u = dist / rn, v;
            float slump = Grid.Smoothstep(0.55f, 1f, u) * (1 - Grid.Smoothstep(1f, 1f + FallSlumpFrac, u)) + (1 - Grid.Smoothstep(0, FallSlumpFrac * q.Fr, sa)) * Grid.Smoothstep(0.3f, 0.7f, u) * (1 - Grid.Smoothstep(1f, 1f + FallSlumpFrac, u));
            float side = Math.Abs((x - q.Lx) * q.Uz - (z - q.Lz) * q.Ux), sheet = 1 - (1 - Grid.Smoothstep(q.Fh, q.Fh + FallBlendM, ss)) * (1 - Grid.Smoothstep(q.Ft, q.Ft + FallBlendM, sa));
            float talus = FallTalusFrac * q.Fd * sheet * Math.Min(1f, slump) * (0.5f + 0.5f * Math.Max(-1f, Math.Min(1f, Noise.Gradient(c.RiverSeed + 5u, x / FallTalusWaveM + 3.3f, z / FallTalusWaveM - 12.1f))));
            if (u < 1)
                v = q.Fy - q.Fd * (1 - u * u) * (1 + FallBowlNoise * Math.Max(-1f, Math.Min(1f, Noise.Gradient(c.RiverSeed + 4u, x / FallBowlWaveM - 31.7f, z / FallBowlWaveM + 8.9f))));
            else
            {
                float rw = FallRimWaveM + FallRimWaveFrac * q.Fr;
                float broken = 0.5f + 0.5f * Math.Max(-1f, Math.Min(1f, Noise.Gradient(c.RiverSeed + 5u, x / rw, z / rw)));
                float ring = Math.Max(FallRingMinM, FallRingFrac * q.Fr), lift = Math.Min(FallRimHeight * q.Fd, FallRimCap * q.Fr);
                float rim = q.Fy + lift * (0.2f + 0.8f * broken) * Grid.Smoothstep(1f, 1f + FallRimFrac, u);
                v = rim + Math.Max(0, top - rim) * Grid.Smoothstep(rn, rn + ring, dist) + FallLiftRise * Sq(Math.Max(0, dist - rn - ring));
            }
            float deep = 1 - Grid.Smoothstep(0.5f * q.Fw, q.Fw, side);
            float mouth = OutletRing(q.Fr), open = side - q.Fw - Math.Max(0, Math.Min(along - FallJagM, mouth)), late = along - reach - 0.5f * f;
            float floor = q.Fy + 0.5f * FallBlendM - (FallOutletFrac * q.Fd + 0.5f * FallBlendM) * deep * (1 - Grid.Smoothstep(reach, reach + 0.5f * f, along)) + FallOutletRise * Math.Max(0, along - reach);
            float notch = floor + FallOutletSlope * (Math.Max(0, side - q.Fw) + Math.Max(0, FallJagM + FallBlendM - along) + Math.Max(0, late)) + FallLiftRise * (Sq(Math.Max(0, open)) + Sq(Math.Max(0, late)));
            float cut = along <= FallJagM ? 0 : v - PolyMin(v, notch, FallBlendM), keep = 1 - Grid.Smoothstep(0, FallBlendM, cut);
            carve = cut;
            v = v - cut + talus * keep * (1 - Grid.Smoothstep(q.Fy - FallBlendM, q.Fy + FallTalusFrac * q.Fd + FallBlendM, v));
            return v + (1 - Grid.Smoothstep(0, 2 * FallBlendM, PoolMargin(q, x, z, f))) * Math.Max(0, top + FallBlendM - v);
        }

        static float Fine<T>(T c, float x, float z, float b, float a, float tx, float tz, int ax, int az, int bx, int bz) where T : struct, INearCells
        {
            int n = c.N;
            float cm = c.CellMeters;
            float gx = Lerp2(Dx(c, ax, az), Dx(c, bx, az), Dx(c, ax, bz), Dx(c, bx, bz), tx, tz) / cm;
            float gz = Lerp2(Dz(c, ax, az), Dz(c, bx, az), Dz(c, ax, bz), Dz(c, bx, bz), tx, tz) / cm;
            float slope2 = gx * gx + gz * gz, slope = (float)Math.Sqrt(slope2), inv = 1f / (float)Math.Sqrt(slope2 + 1e-6f);
            float dx = -gx * inv, dz = -gz * inv;
            float off = Lerp2(c.Offset(az * n + ax), c.Offset(az * n + bx), c.Offset(bz * n + ax), c.Offset(bz * n + bx), tx, tz);
            float hard = Lerp2(c.Hard(az * n + ax), c.Hard(az * n + bx), c.Hard(bz * n + ax), c.Hard(bz * n + bx), tx, tz), sf = Grid.Smoothstep(0.05f, 0.6f, slope);
            float ga = Math.Min(GullyDepthM * (0.4f + 1 - hard) * sf, GullyFrac * a);
            float fine = 0, turn = slope * cm * cm / (1e-3f + Lerp2(Turn(c, ax, az), Turn(c, bx, az), Turn(c, ax, bz), Turn(c, bx, bz), tx, tz));
            ga = Math.Min(ga, TurnFrac * turn);
            if (ga > 0)
            {
                float wsum = 1e-4f, g = 0;
                for (int i = 0; i < 4; i++)
                {
                    float ux = i == 0 ? 1f : i == 2 ? 0f : i == 1 ? 0.70710678f : -0.70710678f;
                    float uz = i == 0 ? 0f : i == 2 ? 1f : 0.70710678f;
                    float dot = ux * dx + uz * dz, w = dot * dot * dot * dot;
                    if (w < 1e-3f) continue;
                    float u = x * ux + z * uz, v = z * ux - x * uz;
                    uint s = c.GullySeed + (uint)i * 0x27D4EB2Fu;
                    float n1 = Ridge(Noise.Gradient(s, u / GullyAlongM, v / GullyAcrossM));
                    float n2 = Ridge(Noise.Gradient(s + 7u, 2 * u / GullyAlongM, 1.5f * v / GullyAcrossM));
                    float ch = n1 * n1 + 0.5f * n2 * n2;
                    g += w * (1 - ch * (2f / 1.5f));
                    wsum += w;
                }
                fine += ga * Math.Max(-1f, Math.Min(1f, g / wsum));
            }
            float bare = Lerp2(c.Bare(az * n + ax), c.Bare(az * n + bx), c.Bare(bz * n + ax), c.Bare(bz * n + bx), tx, tz);
            fine += RockWeathering.At(c.RockSeed, c.JointAx, c.JointAz, c.JointBx, c.JointBz, x, z, b + off, hard, bare, slope, a);
            float ca = Math.Min(Math.Min(CragMaxM, TurnFrac * turn), CragFrac * a) * Grid.Smoothstep(CragGridLo, CragGridHi, slope) * (0.4f + 0.6f * hard);
            float oa = Math.Min(OutcropMaxM, OutcropFrac * a) * OutcropWeight(bare, hard);
            float climb = ca <= CragFloorM && oa <= OutcropFloorM ? 0 : Lerp2(Climb(c, ax, az), Climb(c, bx, az), Climb(c, ax, bz), Climb(c, bx, bz), tx, tz);
            if (ca > CragFloorM)
            {
                float local = BaseGrade(c, x / cm, z / cm, Math.Max(GradeStepM, GateRun * ca)) / cm;
                float face = Grid.Smoothstep(CragSlopeLo, CragSlopeHi, local), open = Grid.Smoothstep(CragFloorM, 4 * CragFloorM, ca);
                ca = ca * face - CragFloorM;
                if (ca > 0) fine += Crag(c, x, z, dx, dz, ca);
                float la = Math.Min(Math.Min(LedgeMaxM * Math.Min(1f, a), TurnFrac * turn), SeaShare * Math.Max(0, b)) * face * open * (1 - Grid.Smoothstep(LedgeGradeLo, LedgeGradeHi, local));
                if (la > 0) la *= LedgeKeep(Slip(c, ax, az), Slip(c, bx, az), Slip(c, ax, bz), Slip(c, bx, bz), tx, tz);
                if (la > 0) fine += la / LedgeMaxM * Ledge(c, x, z, b + off, Layering(c, b + off));
            }
            if (oa > OutcropFloorM)
            {
                float crest = Lerp2(Crest(c, ax, az), Crest(c, bx, az), Crest(c, ax, bz), Crest(c, bx, bz), tx, tz);
                float steep = BaseGrade(c, x / cm, z / cm, Math.Max(GradeStepM, GateRun * oa)) / cm;
                float gate = Math.Max(Grid.Smoothstep(OutcropSlopeLo, Math.Max(OutcropSlopeHi, OutcropSlopeLo + OutcropGateSpan * climb), Math.Min(slope, steep)), crest) * (1 + CrestTooth * crest);
                float block = gate > 0 ? gate * Outcrop(c, c.CragSeed + 101u, x, z, b, dx, dz, slope, Math.Max(Math.Max(slope, steep), climb), turn, oa - OutcropFloorM, crest, Grid.Smoothstep(OutcropSharpLo, OutcropSharpHi, hard) * Grid.Smoothstep(OutcropFaceLo, OutcropFaceHi, slope)) : 0f;
                float run = Math.Max(1e-3f, Math.Min(LipRunM, TurnFrac * turn)), back = run * Math.Min(1f, slope / OutcropSlopeLo);
                if (block > 0) block = Lipped(block, Behind(c, x, z, b, back), run, Math.Max(steep, OutcropSlopeLo), crest);
                fine += block;
            }
            return fine;
        }

        public static float LedgeKeep(float s00, float s10, float s01, float s11, float tx, float tz) =>
            1 - Lerp2(Grid.Smoothstep(LedgeSlipLoM, LedgeSlipHiM, s00), Grid.Smoothstep(LedgeSlipLoM, LedgeSlipHiM, s10), Grid.Smoothstep(LedgeSlipLoM, LedgeSlipHiM, s01), Grid.Smoothstep(LedgeSlipLoM, LedgeSlipHiM, s11), tx, tz);

        static float Slip<T>(T c, int x, int z) where T : struct, INearCells
        {
            int n = c.N;
            float o = c.Offset(z * n + x), most = 0;
            for (int d = 0; d < 8; d++) most = Math.Max(most, Math.Abs(c.Offset(Clamp(z + Grid.DY[d], n) * n + Clamp(x + Grid.DX[d], n)) - o));
            return most;
        }

        static float Climb<T>(T c, int x, int z) where T : struct, INearCells
        {
            int n = c.N;
            float h = c.Height(z * n + x);
            float dx = Math.Max(Math.Abs(c.Height(z * n + Clamp(x + 1, n)) - h), Math.Abs(c.Height(z * n + Clamp(x - 1, n)) - h));
            float dz = Math.Max(Math.Abs(c.Height(Clamp(z + 1, n) * n + x) - h), Math.Abs(c.Height(Clamp(z - 1, n) * n + x) - h));
            return (float)Math.Sqrt(dx * dx + dz * dz) / c.CellMeters;
        }

        static float Behind<T>(T c, float x, float z, float b, float reach) where T : struct, INearCells
        {
            float cm = c.CellMeters;
            float rx = Math.Max(0f, Math.Max(Base(c, (x - reach) / cm, z / cm), Base(c, (x + reach) / cm, z / cm)) - b);
            float rz = Math.Max(0f, Math.Max(Base(c, x / cm, (z - reach) / cm), Base(c, x / cm, (z + reach) / cm)) - b);
            return (float)Math.Sqrt(rx * rx + rz * rz);
        }

        static float Lipped(float block, float rise, float run, float steep, float crest)
        {
            float free = Math.Max(crest, Grid.Smoothstep(LipLo, LipHi, rise / Math.Max(run * steep, Math.Min(block, LipRunM * steep)))), over = block - Math.Max(0f, rise);
            return over <= 0f ? block : block - over * (1f - free);
        }

        public static float OutcropKeep(float grade) => PolyMin(1, OutcropGradMax / grade, OutcropGradSoft);

        public static float OutcropWeight(float bare, float hard) => bare * Grid.Smoothstep(OutcropHardLo, OutcropHardHi, hard);

        public static float OutcropAt<T>(T c, float x, float z) where T : struct, INearCells
        {
            int n = c.N;
            float gx = x / c.CellMeters, gz = z / c.CellMeters;
            int x0 = (int)Math.Floor(gx), z0 = (int)Math.Floor(gz), ax = Clamp(x0, n), az = Clamp(z0, n), bx = Clamp(x0 + 1, n), bz = Clamp(z0 + 1, n);
            int i00 = az * n + ax, i10 = az * n + bx, i01 = bz * n + ax, i11 = bz * n + bx;
            return OutcropWeight(Lerp2(c.Bare(i00), c.Bare(i10), c.Bare(i01), c.Bare(i11), gx - x0, gz - z0), Lerp2(c.Hard(i00), c.Hard(i10), c.Hard(i01), c.Hard(i11), gx - x0, gz - z0));
        }

        static float Turn<T>(T c, int x, int z) where T : struct, INearCells
        {
            int n = c.N;
            float h = 2 * c.Height(z * n + x);
            return Math.Abs(c.Height(z * n + Clamp(x + 1, n)) + c.Height(z * n + Clamp(x - 1, n)) - h) + Math.Abs(c.Height(Clamp(z + 1, n) * n + x) + c.Height(Clamp(z - 1, n) * n + x) - h);
        }

        static float Crest<T>(T c, int x, int z) where T : struct, INearCells
        {
            int n = c.N;
            float h = c.Height(z * n + x), w = c.Height(z * n + Clamp(x - 1, n)), e = c.Height(z * n + Clamp(x + 1, n)), s = c.Height(Clamp(z - 1, n) * n + x), t = c.Height(Clamp(z + 1, n) * n + x);
            float across = Math.Max(0f, h - Math.Max(w, e)) + Math.Max(0f, h - Math.Max(s, t));
            return Grid.Smoothstep(CrestLo, CrestHi, 2 * across / c.CellMeters);
        }

        static float Outcrop<T>(T c, uint s, float x, float z, float b, float dx, float dz, float slope, float steep, float turn, float oa, float crest, float face) where T : struct, INearCells
        {
            float wu = x / OutcropWarpWaveM, wv = z / OutcropWarpWaveM;
            float wx = x + OutcropWarpM * Noise.Gradient(s + 1u, wu, wv), wz = z + OutcropWarpM * Noise.Gradient(s + 2u, wu + 13.7f, wv - 29.1f);
            float ws = Grid.Smoothstep(OutcropSteepLo, OutcropSteepHi, slope), lift = ws * Math.Min(OutcropSteepCap, slope), sh = 1, r = 0, cellU = OutcropCellM * OutcropStretch, cellV = OutcropCellM, w = 1;
            float low = OutcropCapSoft + (OutcropCapLo - OutcropCapSoft) * face, cap = low + (OutcropCapHi - low) * crest;
            for (int o = 0; o < OutcropOctaves; o++)
            {
                bool swap = (o & 1) == 1;
                float ux = swap ? c.JointBx : c.JointAx, uz = swap ? c.JointBz : c.JointAz, vx = swap ? c.JointAx : c.JointBx, vz = swap ? c.JointAz : c.JointBz;
                double u = ((double)wx * ux + (double)wz * uz) / cellU, v = ((double)wx * vx + (double)wz * vz + sh * b) / cellV;
                int iu = (int)Math.Floor(u), iv = (int)Math.Floor(v);
                float gu = (dx * ux + dz * uz) / cellU, gv = (dx * vx + dz * vz - sh * slope) / cellV, gl = Grid.Smoothstep(OutcropAimLo, OutcropAimHi, slope) * Grid.Smoothstep(TurnLoM, TurnHiM, turn) / Math.Max((float)Math.Sqrt(gu * gu + gv * gv), 1f / cellV);
                float k = w * (1 + lift), bound = k * oa * Math.Max((1 + OutcropScarp) / (cap * (1 - OutcropCapVary)), 2 * OutcropTilt) * (1 + sh * steep) / cellV;
                k *= OutcropKeep(bound);
                r += k * (Blocks(s + 16u + (uint)o * 0x9E3779B9u, iu, iv, (float)(u - iu), (float)(v - iv), gu * gl, gv * gl, cap, crest, Math.Min(OutcropRoundMax, OutcropRoundM / Math.Max(1e-3f, k * oa))) - OutcropMean);
                cellU *= OutcropLacunarity; cellV *= OutcropLacunarity; w *= OutcropGain; sh *= OutcropSteepFall; lift = 0;
            }
            return -oa * PolyMin(-r, OutcropScree, OutcropScreeBlend);
        }

        static float Blocks(uint s, int iu, int iv, float u, float v, float gu, float gv, float cap, float crest, float round)
        {
            float h = 0, lo = OutcropLiftLo * (1 - crest);
            for (int j = -1; j <= 1; j++)
                for (int i = -1; i <= 1; i++)
                {
                    uint k = Noise.Hash(s, iu + i, iv + j);
                    float du = u - (i + OutcropJitterLo + OutcropJitter * Unit(k)), dv = v - (j + OutcropJitterLo + OutcropJitter * Unit(k ^ 0x68E31DA4u));
                    float au = Math.Abs(du), av = Math.Abs(dv);
                    float d = Math.Max(Math.Max(au, av), OutcropOctagon * (au + av)) + OutcropScarp * Math.Max(0f, du * gu + dv * gv);
                    if (d >= 1) continue;
                    float lift = lo + (1 - lo) * Unit(k ^ 0xB5297A4Du), c = cap * (1 - OutcropCapVary + 2 * OutcropCapVary * Unit(k ^ 0x1B56C4E9u));
                    float top = 1 + OutcropTilt * ((2 * Unit(k ^ 0x2545F491u) - 1) * du + (2 * Unit(k ^ 0x3C6EF372u) - 1) * dv);
                    float b = lift * PolyMin(top, (1 - d) / c, Math.Min(round, (1 - d) / c));
                    h = -PolyMin(-h, -b, Math.Min(round, h + b));
                }
            return h;
        }

        static float Unit(uint k)
        {
            k ^= k >> 16; k *= 0x7FEB352Du; k ^= k >> 15; k *= 0x846CA68Bu; k ^= k >> 16;
            return (k >> 8) * (1f / 16777216f);
        }

        static void CragJoint(int i, out float ux, out float uz)
        {
            ux = i == 0 ? 1f : i == 2 ? 0f : i == 1 ? 0.70710678f : -0.70710678f;
            uz = i == 0 ? 0f : i == 2 ? 1f : 0.70710678f;
        }

        static float Crack(uint seed, int k) => (k + 0.5f + CrackJitter * (Unit(Noise.Hash(seed, k, 1)) - 0.5f)) * CrackM;

        static float Panels(uint seed, float along, float across)
        {
            int k = (int)Math.Floor(across / CrackM);
            if (across < Crack(seed, k)) k--;
            float left = across - Crack(seed, k), right = Crack(seed, k + 1) - across;
            int edge = left < right ? k : k + 1;
            float d = left < right ? left : -right, half = 0.5f * (left + right);
            float open = Grid.Smoothstep(CrackLo, CrackHi, Unit(Noise.Hash(seed, edge, 2)) + CrackFade * Noise.Gradient(seed + 3u, along / CrackAlongM, edge * 7.31f));
            float blend = Math.Min(half, CrackSoftM + (CrackSharpM - CrackSoftM) * open);
            float a = Unit(Noise.Hash(seed, edge - 1, 4)) - 0.5f, b = Unit(Noise.Hash(seed, edge, 4)) - 0.5f;
            return a + (b - a) * Grid.Smoothstep(-blend, blend, d) - CrackDepth * open * (1 - Grid.Smoothstep(0, Math.Min(half, CrackSharpM), Math.Abs(d)));
        }

        static float Crag<T>(T c, float x, float z, float dx, float dz, float ca) where T : struct, INearCells
        {
            uint s = c.CragSeed;
            float wu = x / CragWarpWaveM, wv = z / CragWarpWaveM;
            float wx = x + CragWarpM * Noise.Gradient(s + 1u, wu, wv), wz = z + CragWarpM * Noise.Gradient(s + 2u, wu + 31.7f, wv - 17.3f);
            float wsum = 1e-4f, m = 0;
            for (int i = 0; i < 4; i++)
            {
                CragJoint(i, out float ux, out float uz);
                float dot = ux * dx + uz * dz, w = dot * dot * dot * dot - CragWeightFloor;
                if (w <= 0) continue;
                m += w * Panels(s + 16u + (uint)i * 0x9E3779B9u, wx * ux + wz * uz, wz * ux - wx * uz);
                wsum += w;
            }
            return ca * Math.Max(-1f, Math.Min(1f, m / wsum));
        }

        public static float Layering<T>(T c, float strat) where T : struct, INearCells
        {
            float u = strat / NearArrays.LayerStepM - 0.5f, k = (float)Math.Floor(u);
            float lo = c.Layering((k + 0.5f) * NearArrays.LayerStepM), hi = c.Layering((k + 1.5f) * NearArrays.LayerStepM);
            return lo + (hi - lo) * (u - k);
        }

        static float Ledge<T>(T c, float x, float z, float strat, float sed) where T : struct, INearCells
        {
            uint s = c.CragSeed;
            float layer = strat + LedgeWarpM * Noise.Gradient(s + 41u, x / LedgeWarpWaveM, z / LedgeWarpWaveM) + LedgeRagM * Noise.Gradient(s + 43u, x / LedgeRagWaveM, z / LedgeRagWaveM);
            return Math.Max(-LedgeMaxM, Math.Min(LedgeMaxM, Partings.Step(c.PartingSeed, x, z, layer, Partings.Share(sed))));
        }

        static float Dx<T>(T c, int x, int z) where T : struct, INearCells
        {
            int n = c.N;
            return 0.5f * (c.Height(z * n + Clamp(x + 1, n)) - c.Height(z * n + Clamp(x - 1, n)));
        }

        static float Dz<T>(T c, int x, int z) where T : struct, INearCells
        {
            int n = c.N;
            return 0.5f * (c.Height(Clamp(z + 1, n) * n + x) - c.Height(Clamp(z - 1, n) * n + x));
        }

        static float Ridge(float g) => 1 + CreaseSoft - (float)Math.Sqrt(g * g + CreaseSoft * CreaseSoft);

        static float SmoothMax(float a, float b, float k)
        {
            float d = a - b;
            return 0.5f * (a + b + (float)Math.Sqrt(d * d + k * k));
        }

        static float Ramp(float e, float r) => e <= 0 ? 0 : e < r ? e * e / (2f * r) : e - 0.5f * r;

        static float Sq(float a) => a * a;

        static float PolyMin(float a, float b, float k)
        {
            float m = Math.Max(k - Math.Abs(a - b), 0) / k;
            return Math.Min(a, b) - m * m * k * 0.25f;
        }

        static float SeaWeight(float height) => 1 - Grid.Smoothstep(-1.8f * Erosion.MinLandHeight, -1.2f * Erosion.MinLandHeight, height);

        public static int LakeIndex<T>(T c, int i) where T : struct, INearCells
        {
            if (c.LakeBins == 0) return -1;
            CellMap.Place(c.N, i, out int b, out int l);
            int s = c.LakeSlot(b);
            return s == 0 ? -1 : CellMap.Rank(c.LakeBits(s + (l >> 6)), c.LakeBase(s + (l >> 6)), l);
        }

        public static float LakeLevel<T>(T c, int i) where T : struct, INearCells
        {
            int k = LakeIndex(c, i);
            return k < 0 ? NoLake : c.LakeValue(k);
        }

        static float LakeNear<T>(T c, int i00, int i10, int i01, int i11, float tx, float tz, out float level) where T : struct, INearCells
        {
            float l00 = LakeLevel(c, i00), l10 = LakeLevel(c, i10), l01 = LakeLevel(c, i01), l11 = LakeLevel(c, i11);
            float m00 = l00 > NoLake ? 1 : 0, m10 = l10 > NoLake ? 1 : 0, m01 = l01 > NoLake ? 1 : 0, m11 = l11 > NoLake ? 1 : 0;
            float m = Lerp2(m00, m10, m01, m11, tx, tz);
            level = m > 0 ? Lerp2(m00 * l00, m10 * l10, m01 * l01, m11 * l11, tx, tz) / m : NoLake;
            return Grid.Smoothstep(0f, 0.25f, m);
        }

        static float Lerp2(float v00, float v10, float v01, float v11, float tx, float tz)
        {
            float a = v00 + (v10 - v00) * tx, b = v01 + (v11 - v01) * tx;
            return a + (b - a) * tz;
        }

        public static float Base<T>(T c, float gx, float gz) where T : struct, INearCells
        {
            int n = c.N, x0 = (int)Math.Floor(gx), z0 = (int)Math.Floor(gz);
            float tx = gx - x0, tz = gz - z0;
            Span<float> h = stackalloc float[16];
            for (int j = 0; j < 4; j++)
            {
                int r = Clamp(z0 - 1 + j, n) * n;
                for (int i = 0; i < 4; i++) h[j * 4 + i] = c.Height(r + Clamp(x0 - 1 + i, n));
            }
            float r0 = Hermite(h[0], h[1], h[2], h[3], tx), r1 = Hermite(h[4], h[5], h[6], h[7], tx);
            float r2 = Hermite(h[8], h[9], h[10], h[11], tx), r3 = Hermite(h[12], h[13], h[14], h[15], tx);
            float herm = Hermite(r0, r1, r2, r3, tz);
            Span<float> bx = stackalloc float[4], bz = stackalloc float[4], ex = stackalloc float[4], ez = stackalloc float[4];
            Spline(tx, bx, ex);
            Spline(tz, bz, ez);
            float gxs = 0, gzs = 0;
            for (int j = 0; j < 4; j++)
                for (int i = 0; i < 4; i++)
                {
                    gxs += ex[i] * bz[j] * h[j * 4 + i];
                    gzs += bx[i] * ez[j] * h[j * 4 + i];
                }
            float grade = (float)Math.Sqrt(gxs * gxs + gzs * gzs) / c.CellMeters;
            if (grade <= WallGradeLo) return herm;
            float a0 = Slope(h[4], h[5], h[6], h[7], tx), a1 = Slope(h[8], h[9], h[10], h[11], tx), ownX = a0 + (a1 - a0) * Grid.Smoothstep(0f, 1f, tz), ownZ = Slope(r0, r1, r2, r3, tz);
            float own = (float)Math.Sqrt(ownX * ownX + ownZ * ownZ);
            float most = 0.5f * Math.Min(Math.Max(0f, herm - WaterQuery.SeaLevel), own), w = Grid.Smoothstep(WallGradeLo, WallGradeHi, grade) * Math.Min(1f, own / (grade * c.CellMeters));
            float inv = 1f / (grade * c.CellMeters), ux = gxs * inv, uz = gzs * inv, sum = 0, mean = 0, square = 0, lean = 0;
            for (int j = 0; j < 4; j++)
            {
                float dz = j - 1 - tz, wz = Edge(dz);
                if (wz <= 0) continue;
                for (int i = 0; i < 4; i++)
                {
                    float dx = i - 1 - tx, s = dx * ux + dz * uz, t = dz * ux - dx * uz;
                    float k = wz * Edge(dx) * Bump(s / WallAcross) * Bump(t / WallAlong);
                    sum += k;
                    float rise = h[j * 4 + i] - h[5];
                    mean += k * rise;
                    square += k * rise * rise;
                    lean += k * (gxs * dx + gzs * dz);
                }
            }
            if (sum <= 1e-6f) return herm;
            w *= Math.Min(1f, sum / WallMinWeight);
            mean /= sum;
            float spread = (float)Math.Sqrt(Math.Max(0f, square / sum - mean * mean));
            float fit = h[5] + mean + Math.Max(-spread, Math.Min(spread, -lean / sum));
            int rx = tx < 0.5f ? x0 : x0 + 1, rz = tz < 0.5f ? z0 : z0 + 1;
            float nx = gx - rx, nz = gz - rz, nd = nx * nx + nz * nz;
            if (nd < WallNodeR * WallNodeR)
            {
                int node = Clamp(rz, n) * n + Clamp(rx, n);
                if (LakeLevel(c, node) > NoLake) w *= Grid.Smoothstep(0f, WallNodeR, (float)Math.Sqrt(nd));
            }
            return herm + w * Math.Max(-most, Math.Min(most, fit - herm));
        }

        static void Spline(float t, Span<float> value, Span<float> slope)
        {
            float u = 1 - t;
            value[0] = u * u * u / 6;
            value[3] = t * t * t / 6;
            value[1] = (3 * t * t * t - 6 * t * t + 4) / 6;
            value[2] = 1 - value[0] - value[1] - value[3];
            slope[0] = -0.5f * u * u;
            slope[3] = 0.5f * t * t;
            slope[1] = 1.5f * t * t - 2 * t;
            slope[2] = -slope[0] - slope[1] - slope[3];
        }

        const float WallGradeLo = 0.5f, WallGradeHi = 1.2f, WallAcross = 1f, WallAlong = 2f, WallMinWeight = 0.05f, WallEdge = 1.75f, WallNodeR = 0.35f;

        static float Edge(float d) => 1f - Grid.Smoothstep(WallEdge, 2f, Math.Abs(d));

        static float Bump(float u)
        {
            float a = 1 - u * u;
            return a <= 0 ? 0 : a * a;
        }

        static float BaseGrade<T>(T c, float gx, float gz, float runM) where T : struct, INearCells
        {
            float e = Math.Min(0.25f, runM / c.CellMeters);
            float h = Base(c, gx, gz), x0 = Base(c, gx - e, gz), x1 = Base(c, gx + e, gz), z0 = Base(c, gx, gz - e), z1 = Base(c, gx, gz + e);
            float sx = x1 - x0, sz = z1 - z0, dx = Math.Max(0f, h - Math.Min(x0, x1)), dz = Math.Max(0f, h - Math.Min(z0, z1));
            return Math.Min((float)Math.Sqrt(sx * sx + sz * sz), ToeDrop * (float)Math.Sqrt(dx * dx + dz * dz)) / (2 * e);
        }


        static float Tangent(float p0, float p1, float p2)
        {
            float d0 = p1 - p0, d1 = p2 - p1;
            if (d0 * d1 <= 0) return 0;
            float harm = 2 * d0 * d1 / (d0 + d1);
            float cross = Math.Min(Math.Max(p0, Math.Max(p1, p2)), -Math.Min(p0, Math.Min(p1, p2)));
            if (cross <= 0) return harm;
            float step = Math.Min(Math.Abs(d0), Math.Abs(d1));
            float w = Math.Min(1f, cross / Math.Max(ShoreBlendM, step));
            float lim = ShoreTangentCap * step, mean = 0.5f * (d0 + d1);
            return harm + w * (Math.Max(-lim, Math.Min(lim, mean)) - harm);
        }

        static float Hermite(float p0, float p1, float p2, float p3, float t)
        {
            float d = p2 - p1, m1 = Tangent(p0, p1, p2), m2 = Tangent(p1, p2, p3);
            float t2 = t * t, t3 = t2 * t;
            return p1 + (t3 - 2 * t2 + t) * m1 + (3 * t2 - 2 * t3) * d + (t3 - t2) * m2;
        }

        static float Slope(float p0, float p1, float p2, float p3, float t)
        {
            float m1 = Tangent(p0, p1, p2), m2 = Tangent(p1, p2, p3), mid = t * (1 - t);
            return m1 + (m2 - m1) * Grid.Smoothstep(0f, 1f, t) + 24 * mid * mid * (p2 - p1 - 0.5f * (m1 + m2));
        }

        static int Clamp(int v, int n) => v < 0 ? 0 : v >= n ? n - 1 : v;
    }
}
