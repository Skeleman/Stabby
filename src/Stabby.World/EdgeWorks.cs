using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public static class EdgeRule
    {
        public const int None = 0, SoilBank = 1, Wall = 2, SoilScar = 3, RockFace = 4, Kinds = 5;
        public const float TinyM = 0.15f, WorkM = 0.5f, RockShowM = 0.3f;

        public static int Treat(float cut, float soilM)
        {
            if (Math.Abs(cut) <= TinyM) return None;
            if (cut > 0f) return cut - soilM >= RockShowM ? RockFace : SoilScar;
            return -cut > WorkM ? Wall : SoilBank;
        }
    }

    public partial struct FeatureEdit
    {
        public const float PadFaceMaxM = 2.6f, PadFaceGrade = 0.5f, PadFaceGapM = 0.25f, PadScarFullM = 0.45f, PadRockFadeM = 0.2f, PadFineM = 0.8f;
        const float CutBedM = 1.8f, CutBedWaveM = 22f, CutBedWave = 0.7f, CutBlockM = 4.5f, CutJointM = 6f, CutJointSoft = 0.45f, CutRagM = 0.12f, CutRagWaveM = 5f, CutLean = 0.7f, CutBedOut = 0.25f, CutBlockOut = 0.15f, CutBankM = 1.5f, CutBankRough = 1.1f, CutBankLean = 0.35f, CutFaceMinM = 0.04f, CutProbeM = 0.1f;
        const float CutSetM = 1.3f, CutWornShare = 0.28f, CutWearRunM = 3.1f, CutToeSoilM = 0.6f, CutToeRockM = 0.25f, CutLipSoilM = 1.1f, CutLipFadeM = 0.35f, CutLipFromM = 0.15f, CutLipFullM = 1.2f, CutSinkM = 0.03f, CutSetRunM = 14f, PadTurfM = 1f, PadTurfRimM = 0.75f;
        const int CutBedsUp = 3;
        const uint PadFaceSeed = 0x5CA12E5Fu;

        public float PadFaceRun => Math.Min(T, PadSteepM + PadFaceGapM + Math.Min(PadFaceMaxM, PadFaceGrade * H));

        float PadRun(int side, float drop) => Kind == Add && (PadFills & side) != 0 ? drop : (PadCuts & side) != 0 ? PadFaceRun : T;

        bool PadRock => H - PadSlackM - D >= EdgeRule.RockShowM;

        float CutFace(float x, float y, float z, float top, float g)
        {
            float lim = PadFaceRun - PadFaceGapM, up = Math.Max(0f, y - top);
            if (!PadRock) return g - CutClamp(lim, CutBankLean * up + CutBankRough * (Value(PadFaceSeed, x / CutBankM, y / CutBankM, z / CutBankM) - 0.4f));
            float wave = CutBedWave * Value(PadFaceSeed, x / CutBedWaveM, 0f, z / CutBedWaveM) + CutRagM * Value(PadFaceSeed + 3u, x / CutRagWaveM, y / CutRagWaveM, z / CutRagWaveM) + (Bed + N * (x - 0.5f * (Ax + Bx)) + S * (z - 0.5f * (Az + Bz))) / CutBedM, u = y / CutBedM + wave, foot = top / CutBedM + wave;
            int bed = (int)Math.Floor(u);
            float above = CutBedM * (bed + 1 - u), band = CutSetM * (0.75f + 0.5f * Value(PadFaceSeed + 5u, x / CutWearRunM, y / CutWearRunM, z / CutWearRunM)), here = CutLedge(x, z, bed, foot, lim);
            if (above >= band) return g - here;
            float t = 1f - above / band, step = CutLedge(x, z, bed + 1, foot, lim) - here, lean = 6f * t * (1f - t) * step / band;
            return (g - here - step * t * t * (3f - 2f * t)) / (float)Math.Sqrt(1f + lean * lean);
        }

        static float CutWear(float radius, float below)
        {
            if (below >= radius) return 0f;
            float t = 1f - below / radius;
            return radius * (1f - (float)Math.Sqrt(1f - t * t));
        }

        float CutToe(float g) => Math.Max(1e-3f, Math.Min(PadRock ? CutToeRockM : CutToeSoilM, g));

        public float CutSoft(float x, float y, float z)
        {
            float k = R * Blend;
            if (PadCuts == 0 || Kind != Carve) return k;
            float p = PadGap(x, z, out float top), run = PadFaceRun / T;
            if (p <= 0f || p >= T || y <= top) return k;
            float ease = Ramp(0f, CutLipFadeM, p * run) * Ramp(0f, CutLipFadeM, (T - p) * run) * Ramp(CutLipFromM, CutLipFullM, y - top);
            if (ease <= 0f) return k;
            return k + ease * (PadRock ? CutWornShare * Math.Min(CutBedM, y - top) : CutLipSoilM) * (0.5f + Value(PadFaceSeed + 4u, x / CutWearRunM, y / CutWearRunM, z / CutWearRunM));
        }

        public float CutJoin(float k, float kc) => Shape == Pad ? Math.Max(0f, Math.Min(k, kc) - (1f - Features.JoinBlend) * R * Blend) : Features.JoinBlend * Math.Min(k, kc);

        const float CutCornerM = 1.6f, CutCornerFrom = 0.1f, CutCornerFull = 0.7f, PadDipMost = 0.3f;

        public static float PadDip(float slope) => Math.Max(-PadDipMost, Math.Min(PadDipMost, slope));

        public float CutCorner(ref FeatureEdit other, float apart, float x, float y, float z)
        {
            if (Math.Abs(apart) >= CutCornerM || !CutOut(x, z, out float ax, out float az, out float top) || !other.CutOut(x, z, out float bx, out float bz, out float beside)) return 0f;
            float up = Ramp(0f, CutLipFadeM, y - Math.Max(top, beside));
            return up <= 0f ? 0f : CutCornerM * up * Ramp(CutCornerFrom, CutCornerFull, 1f - ax * bx - az * bz) * (0.5f + 0.5f * Value(PadFaceSeed + 6u, x / CutWearRunM, y / CutWearRunM, z / CutWearRunM));
        }

        bool CutOut(float x, float z, out float ox, out float oz, out float top)
        {
            ox = oz = top = 0f;
            if (PadCuts == 0 || Kind != Carve || PadGap(x, z, out top, out int sides) <= 0f || (sides & PadCuts) == 0) return false;
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = len > 0 ? ex / len : 1f, uz = len > 0 ? ez / len : 0f;
            float px = x - 0.5f * (Ax + Bx), pz = z - 0.5f * (Az + Bz), along = px * ux + pz * uz, across = pz * ux - px * uz;
            float a = (sides & PadCuts & 12) != 0 ? along - Math.Sign(along) * 0.5f * len : 0f, b = (sides & PadCuts & 3) != 0 ? across - Math.Sign(across) * W : 0f, far = (float)Math.Sqrt(a * a + b * b);
            if (far <= 0f) return false;
            ox = (a * ux - b * uz) / far;
            oz = (a * uz + b * ux) / far;
            return true;
        }

        public const float FinM = 2f * CaveBrooks.FineStepM, FinProbeM = 0.1f, FinFacing = 0.2f, FinFacingRun = 0.3f;

        public float FinClose(ref FeatureEdit other, float held, float cut, float x, float y, float z)
        {
            float thick = held + cut;
            if (!(held > 0f && cut > 0f && thick < FinM)) return 0f;
            float lean = FinLean(x, z), against = other.FinLean(x, z);
            if (lean < float.MaxValue && against < float.MaxValue && lean * against <= 1f) return 0f;
            if (!Pull(x, y, z, out float ax, out float ay, out float az) || !other.Pull(x, y, z, out float bx, out float by, out float bz)) return 0f;
            float la = ax * ax + ay * ay + az * az, lb = bx * bx + by * by + bz * bz;
            if (!(la > 0f && lb > 0f)) return 0f;
            float facing = -(ax * bx + ay * by + az * bz) / (float)Math.Sqrt(la * lb);
            return Ramp(FinFacing, FinFacing + FinFacingRun, facing) * (FinM - thick);
        }

        bool Pull(float x, float y, float z, out float gx, out float gy, out float gz)
        {
            float e = FinProbeM;
            gx = gy = gz = 0f;
            if (!Reach(x + e, y, z, out float xp) || !Reach(x - e, y, z, out float xm) || !Reach(x, y, z + e, out float zp) || !Reach(x, y, z - e, out float zm)) return false;
            if (!Reach(x, y + e, z, out float yp) || !Reach(x, y - e, z, out float ym)) return false;
            gx = xp - xm;
            gy = yp - ym;
            gz = zp - zm;
            return true;
        }

        float FinLean(float x, float z)
        {
            if (Shape != Pad || Kind != Carve) return float.MaxValue;
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = len > 0 ? ex / len : 1f, uz = len > 0 ? ez / len : 0f;
            float px = x - 0.5f * (Ax + Bx), pz = z - 0.5f * (Az + Bz), along = px * ux + pz * uz, across = pz * ux - px * uz, reach = 1.1f * FinProbeM;
            float a = Math.Max(0f, Math.Abs(along) - 0.5f * len + reach), b = Math.Max(0f, Math.Abs(across) - W + reach);
            int near = (a <= 0f ? 0 : along > reach ? 8 : along < -reach ? 4 : 12) | (b <= 0f ? 0 : across > reach ? 2 : across < -reach ? 1 : 3);
            return (near & PadCuts) != 0 ? float.MaxValue : PadClimb + 2f * H * Math.Min(T, a + b) / (T * T);
        }

        public float CutBlend(float hole, float cut, float k, float kc)
        {
            if (Shape != Pad || k <= 0f) return Math.Max(k, kc);
            return k + (kc - k) * Ramp(-CutLipFadeM, CutLipFadeM, hole - cut);
        }

        static float CutClamp(float lim, float off) => Math.Max(CutFaceMinM, Math.Min(lim, off));

        float CutLedge(float x, float z, int bed, float foot, float lim)
        {
            float back = lim;
            for (int b = bed; b <= bed + CutBedsUp; b++) back = Math.Min(back, CutBack(x, z, b, foot, lim));
            return back;
        }

        float CutBack(float x, float z, int bed, float foot, float lim)
        {
            float rise = Math.Max(0f, (bed + 0.5f - foot) * CutBedM / Math.Max(CutBedM, H - PadSlackM));
            return CutClamp(lim, lim * (CutLean * rise + CutBedOut * Ramp(0.25f, 0.75f, Value(PadFaceSeed + 2u, x / CutSetRunM, bed, z / CutSetRunM)) + CutBlockOut * CutBlock(x, z, bed) - 0.1f));
        }

        public float CutTo(float x, float z, float ground)
        {
            float p = PadGap(x, z, out float top);
            if (p >= T || ground <= top) return ground;
            float down = ground;
            while (down > top && Plot(x, down, z, out float dist) && Cut(ground - down, Hole(dist), CutSoft(x, down, z)) < -CutSinkM) down -= CutProbeM;
            return Math.Max(top, down);
        }

        static float CutBlock(float x, float z, int bed)
        {
            float shift = Unit(Hash(PadFaceSeed + 1u, bed, 0, 0)) + 1.1f * (Value(PadFaceSeed + 1u, x / 2.7f, bed, z / 2.7f) - 0.5f);
            float a = (0.82f * x + 0.57f * z) / CutBlockM + shift, b = (0.82f * z - 0.57f * x) / CutJointM - shift;
            int ia = (int)Math.Floor(a), ib = (int)Math.Floor(b);
            float u = Ramp(1f - CutJointSoft, 1f, a - ia), v = Ramp(1f - CutJointSoft, 1f, b - ib), at = Joint(ia, bed, ib);
            if (u > 0f) at += (Joint(ia + 1, bed, ib) - at) * u;
            if (v <= 0f) return at;
            float next = Joint(ia, bed, ib + 1);
            if (u > 0f) next += (Joint(ia + 1, bed, ib + 1) - next) * u;
            return at + (next - at) * v;
        }

        static float Joint(int a, int bed, int b) => Unit(Hash(PadFaceSeed, a, bed, b));

        public float PadScar(float x, float z, float cover, out float rock)
        {
            rock = 0f;
            if (Shape != Pad || Kind != Carve || Tread || PadGap(x, z, out _) >= (Tilled ? T + PadTurfRimM : T)) return -1f;
            rock = Ramp(D - PadRockFadeM, D + PadRockFadeM, cover) * (Tilled ? Ramp(0f, PadRockFadeM, cover) : 1f);
            float bare = Tilled ? Math.Max(rock, Ramp(PadTurfM, 1.5f * PadTurfM, cover)) : 1f;
            return cover <= EdgeRule.TinyM ? 0f : bare * Ramp(EdgeRule.TinyM, PadScarFullM, cover);
        }

        static float Ramp(float a, float b, float v)
        {
            float t = Math.Max(0f, Math.Min(1f, (v - a) / (b - a)));
            return t * t * (3f - 2f * t);
        }
    }

    public struct PadSide
    {
        public int Side;
        public float Ox, Oz, Tx, Tz, Reach, Lo, Hi, Cx, Cz, Ux, Uz, Len;
        public bool Cut, Fill;

        public float X(float off, float t) => Cx + Ox * off + Tx * t;

        public float Z(float off, float t) => Cz + Oz * off + Tz * t;

        public ulong Key() => Place(X(Reach, 0f), Z(Reach, 0f));

        public static ulong Place(float x, float z) => Rng.Mix((ulong)(uint)(int)(x * 64f) << 32 | (uint)(int)(z * 64f));

        public static PadSide Of(in FeatureEdit e, int side)
        {
            float ex = e.Bx - e.Ax, ez = e.Bz - e.Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
            float ux = len > 0 ? ex / len : 1f, uz = len > 0 ? ez / len : 0f, half = 0.5f * len, sign = (side & 1) == 0 ? -1f : 1f;
            bool along = side < 2;
            return new PadSide
            {
                Side = side, Cut = (e.PadCuts & (1 << side)) != 0, Fill = (e.PadFills & (1 << side)) != 0,
                Ox = along ? sign * -uz : sign * ux, Oz = along ? sign * ux : sign * uz, Tx = along ? ux : -uz, Tz = along ? uz : ux,
                Reach = along ? e.W : half, Lo = along ? -half : -e.W, Hi = along ? half : e.W,
                Cx = 0.5f * (e.Ax + e.Bx), Cz = 0.5f * (e.Az + e.Bz), Ux = ux, Uz = uz, Len = len,
            };
        }

        public float Line(in FeatureEdit e, float t) => Side >= 2 || Len <= 0f ? Top(e, X(Reach, t), Z(Reach, t)) : 0.5f * (e.Ay + e.By) + (e.By - e.Ay) * t / Len;

        public float Top(in FeatureEdit e, float x, float z) =>
            e.Ay + (e.By - e.Ay) * (Len > 0 ? Math.Max(0f, Math.Min(1f, 0.5f + ((x - Cx) * Ux + (z - Cz) * Uz) / Len)) : 0.5f);
    }

    public sealed partial class ObjectField
    {
        public const float EdgeStepM = 0.5f, EdgeGapM = 0.3f, EdgeIdleM = 0.3f, EdgePieceMinM = 0.7f, EdgePieceMaxM = 1.5f, EdgeTierLap = 0.97f, EdgeLeanM = 0.2f, EdgeStubM = 0.3f, EdgeSetM = 0.2f, EdgeBackM = 2f * EdgeSetM - FeatureEdit.PadSteepM, FootStepM = 1f;
        public const float DoorFlightM = 1.3f, DoorDropM = 0.3f, DoorClearM = 2.5f;
        const int PadFits = 8, EdgeTiers = 12, DoorSteps = 14;

        public struct EdgeWall
        {
            public int Pad, Side;
            public ObjectInstance Piece;
        }

        public struct EdgeFlight
        {
            public int Pad, Side;
            public float T;
            public ObjectInstance[] Treads;
        }

        const float FallSeenShare = 0.58f, FallTail = 0.4545f, FallLeast = 0.25f, FallWorn = 0.6f, FallWidest = 0.7f, FallToeSlope = 0.8f, FallToeM = 80f, FallStepM = 2f, FallLedgeShare = 0.25f, FallRestSlope = 1f, FallRestLean = 0.35f;
        int cutScreeDef = -2, fallBlockDef = -2;
        FeatureEdit[] edgePads;
        int[][] edgeBins;
        int edgeAcross;
        List<EdgeWall> edgeWalls;
        List<EdgeFlight> edgeFlights;
        int[][] scarBins;
        ObjectInstance[][] edgeScree, flightBins;

        public FeatureEdit[] EdgePads { get { EdgeWorks(); return edgePads; } }

        public List<EdgeWall> EdgeWalls { get { EdgeWorks(); return edgeWalls; } }

        public List<EdgeFlight> EdgeFlights { get { EdgeWorks(); return edgeFlights; } }

        public static float PadFall(TerrainDetail detail, float cm, ref FeatureEdit plot, float capM, float bank, float stepM)
        {
            float start = plot.T, least = bank > 0f ? float.MaxValue : capM;
            if (bank > 0f) plot.T = (capM + FeatureEdit.PadSlackM) / bank;
            var fall = new PadFalls(plot, bank > 0f);
            for (float z = plot.MinZ; z <= plot.MaxZ; z += stepM)
                for (float x = plot.MinX; x <= plot.MaxX; x += stepM)
                    if (fall.Probe(detail, cm, x, z) > least) return fall.Reach;
            for (int side = 0; side < 4; side++)
            {
                var s = PadSide.Of(plot, side);
                if (!s.Cut && !s.Fill) continue;
                for (float t = s.Lo; t <= s.Hi; t += EdgeStepM)
                    for (float off = 0.02f; off < plot.PadFaceRun; off += 0.5f * FeatureEdit.PadSteepM)
                        if (fall.Probe(detail, cm, s.X(s.Reach + off, t), s.Z(s.Reach + off, t)) > least) return fall.Reach;
            }
            if (bank <= 0f) return fall.Reach;
            plot.T = start;
            for (int k = 0; k < PadFits; k++)
            {
                float reach = fall.Within(plot.T), need = (reach + FeatureEdit.PadSlackM) / bank;
                if (reach > capM || need <= plot.T * (1f + 1e-3f)) return reach;
                plot.T = need;
            }
            return float.MaxValue;
        }

        struct PadFalls
        {
            FeatureEdit cut, fill;
            readonly List<float> kept;
            public float Reach;

            public PadFalls(in FeatureEdit plot, bool keep)
            {
                cut = fill = plot;
                cut.Kind = FeatureEdit.Carve;
                fill.Kind = FeatureEdit.Add;
                kept = keep ? new List<float>() : null;
                Reach = 0f;
            }

            public float Probe(TerrainDetail detail, float cm, float x, float z)
            {
                if (cut.PadGap(x, z, out float top) > cut.T) return Reach;
                float gap = GroundAt(detail, cm, x, z) - top;
                if (kept == null) Take(x, z, gap);
                else { kept.Add(x); kept.Add(z); kept.Add(gap); }
                return Reach;
            }

            void Take(float x, float z, float gap)
            {
                if (Math.Abs(gap) > Reach && (gap > 0f ? cut : fill).PadGap(x, z, out _) <= cut.T) Reach = Math.Abs(gap);
            }

            public float Within(float t)
            {
                (cut.T, fill.T, Reach) = (t, t, 0f);
                for (int i = 0; i < kept.Count; i += 3) Take(kept[i], kept[i + 1], kept[i + 2]);
                return Reach;
            }
        }

        int CutScreeDef()
        {
            int d = cutScreeDef;
            return d != -2 ? d : cutScreeDef = lib.Objects.FindIndex(o => o.Id == "cliff-scree");
        }

        int FallBlockDef()
        {
            int d = fallBlockDef;
            return d != -2 ? d : fallBlockDef = lib.Objects.FindIndex(o => o.Id == "fallen-slab");
        }

        float EdgeSoil(in FeatureEdit e) => GeoFields.SoilAt(w, 0.5f * (e.Ax + e.Bx), 0.5f * (e.Az + e.Bz));

        int[][] EdgeBins()
        {
            var order = new List<FeatureEdit>(benches);
            order.AddRange(Array.FindAll(plots, e => !e.Tread));
            order.AddRange(Array.FindAll(plots, e => e.Tread));
            var seen = new HashSet<(int, int, int)>();
            order.RemoveAll(e => e.PadRoad && !seen.Add(((int)Math.Round(5f * (e.Ax + e.Bx)), (int)Math.Round(5f * (e.Az + e.Bz)), (int)Math.Round(10f * e.W))));
            edgePads = order.ToArray();
            edgeAcross = Math.Max(1, (int)Math.Ceiling(worldM / BenchBinM));
            return PlanBins(edgePads, e => true);
        }

        int[][] PlanBins(FeatureEdit[] edits, Predicate<FeatureEdit> takes)
        {
            int a = edgeAcross;
            var lists = new List<int>[a * a];
            for (int q = 0; q < edits.Length; q++)
            {
                var e = edits[q];
                if (!takes(e)) continue;
                for (int bz = Bin(e.MinZ, a); bz <= Bin(e.MaxZ, a); bz++)
                    for (int bx = Bin(e.MinX, a); bx <= Bin(e.MaxX, a); bx++) (lists[bz * a + bx] ??= new List<int>()).Add(q);
            }
            return Array.ConvertAll(lists, l => l?.ToArray());
        }

        public float EdgeGround(float x, float z)
        {
            float h = GroundAt(detail, cm, x, z);
            int bin = Bin(z, edgeAcross) * edgeAcross + Bin(x, edgeAcross);
            var scars = scarBins[bin];
            for (float was = float.MaxValue; scars != null && h < was;)
            {
                was = h;
                foreach (int q in scars)
                    if (solid[q].MinX <= x && solid[q].MaxX >= x && solid[q].MinZ <= z && solid[q].MaxZ >= z) h = solid[q].ScarGround(x, z, h);
            }
            var list = edgeBins[bin];
            if (list == null) return h;
            foreach (int q in list)
            {
                var e = edgePads[q];
                float p = e.PadGap(x, z, out float top);
                if (p >= e.T) continue;
                float cut = e.CutTo(x, z, h);
                e.Kind = FeatureEdit.Add;
                h = e.Lay(x, z, cut);
            }
            return h;
        }

        float EdgeFoot(int own, float x, float z)
        {
            float h = EdgeGround(x, z);
            var list = edgeBins[Bin(z, edgeAcross) * edgeAcross + Bin(x, edgeAcross)];
            if (list == null) return h;
            foreach (int q in list)
            {
                if (q == own || edgePads[q].PadCuts == 0 || edgePads[q].PadGap(x, z, out _) > edgePads[q].T + FootStepM) continue;
                for (int k = 0; k < 8; k++) h = Math.Min(h, EdgeGround(x + FootX[k] * FootStepM, z + FootX[(k + 2) & 7] * FootStepM));
                return h;
            }
            return h;
        }

        internal static readonly float[] FootX = { 1f, 0.71f, 0f, -0.71f, -1f, -0.71f, 0f, 0.71f };

        public bool EdgeCrossed(in FeatureEdit e, float x, float z, float clear)
        {
            var segs = builder.Roads();
            int own = e.PadRoad ? (int)e.P - 1 : -1;
            int gx = (int)Math.Floor(x / cm), gz = (int)Math.Floor(z / cm);
            if (gx < 0 || gz < 0 || gx >= n || gz >= n) return true;
            foreach (int k in RoadsNear(x, z, clear))
            {
                if (k == own) continue;
                var o = segs[k];
                float r = o.HalfWidth + clear;
                if (o.Kind != RoadSegment.Tunnel && PointSegment2(x, z, o.X0, o.Z0, o.X1, o.Z1) < r * r) return true;
            }
            return false;
        }

        public bool EdgeCovered(int own, float x, float z, float top)
        {
            foreach (int q in edgeBins[Bin(z, edgeAcross) * edgeAcross + Bin(x, edgeAcross)] ?? Array.Empty<int>())
            {
                if (q == own) continue;
                var s = PadSide.Of(edgePads[q], 1);
                float across = Math.Abs((x - s.Cx) * s.Ox + (z - s.Cz) * s.Oz), along = Math.Abs((x - s.Cx) * s.Ux + (z - s.Cz) * s.Uz);
                if (across <= edgePads[q].W + FeatureEdit.PadSteepM - 0.05f && along <= 0.5f * s.Len + FeatureEdit.PadSteepM && s.Top(edgePads[q], x, z) >= top - EdgeRule.WorkM) return true;
            }
            return false;
        }

        void EdgeWorks()
        {
            if (edgeWalls != null) return;
            builder.Roads();
            Fallbacks.Begin(Fallbacks.PlanWaitTicks);
            lock (padWorkLock)
            {
                Fallbacks.End(Fallbacks.PlanWaitTicks);
                if (edgeWalls != null) return;
                Fallbacks.Add(Fallbacks.EdgeBuilds);
                Fallbacks.Begin(Fallbacks.EdgeTicks);
                edgeBins = EdgeBins();
                scarBins = PlanBins(solid, e => e.Shape == FeatureEdit.Scar);
                var walls = new List<EdgeWall>();
                var doors = EdgeDoors(true);
                var flights = new List<EdgeFlight>();
                var scree = new List<ObjectInstance>();
                var spoil = new List<EdgeWall>();
                int wall = PadWorkDef(), rubble = CutScreeDef();
                Rng wallRoot = Rng.Stream(w.Config.Seed, "edge-walls"), screeRoot = Rng.Stream(w.Config.Seed, "edge-scree");
                ulong wallSeed = wallRoot.NextU64(), screeSeed = screeRoot.NextU64();
                for (int q = 0; q < edgePads.Length; q++)
                {
                    var e = edgePads[q];
                    if (e.Tread) continue;
                    doors.TryGetValue(q, out var at);
                    for (int side = 0; side < 4; side++)
                    {
                        var s = PadSide.Of(e, side);
                        ulong place = s.Key();
                        Rng wallRng = new Rng(Rng.Mix(wallSeed ^ place)), screeRng = new Rng(Rng.Mix(screeSeed ^ place));
                        if (s.Fill && wall >= 0) EdgeFill(e, q, s, wall, at, ref wallRng, walls, flights);
                        else DoorFlights(e, q, s, at, flights);
                        if (s.Cut) EdgeCut(e, q, s, wall, rubble, ref screeRng, scree, spoil);
                    }
                }
                var fallRng = Rng.Stream(w.Config.Seed, "fall-scree");
                ulong fallSeed = fallRng.NextU64();
                int block = FallBlockDef();
                var forms = new float[block < 0 ? 0 : lib.Objects[block].Variants];
                for (int v = 0; v < forms.Length; v++) ObjectMeshes.SlabForm(ObjectMeshes.Key(lib.Objects[block].Id, 0, v), out forms[v], out _);
                var feet = new List<ObjectInstance>[solid.Length];
                Workers.For(0, solid.Length, q =>
                {
                    if (solid[q].Shape != FeatureEdit.Scar) return;
                    var rng = new Rng(Rng.Mix(fallSeed ^ PadSide.Place(solid[q].Ax, solid[q].Az)));
                    FallFoot(solid[q], block, forms, ref rng, feet[q] = new List<ObjectInstance>());
                });
                foreach (var foot in feet) if (foot != null) scree.AddRange(foot);
                walls.AddRange(spoil);
                edgeScree = ByChunk(scree);
                var treads = new List<ObjectInstance>();
                foreach (var f in flights) treads.AddRange(f.Treads);
                flightBins = ByChunk(treads);
                edgeFlights = flights;
                padWorkBins = ByChunk(walls.ConvertAll(p => p.Piece));
                edgeWalls = walls;
                Fallbacks.End(Fallbacks.EdgeTicks);
            }
        }

        ObjectInstance[][] ByChunk(List<ObjectInstance> all)
        {
            var lists = new List<ObjectInstance>[across * across];
            float span = ChunkMeters;
            foreach (var o in all)
            {
                if (o.X < 0 || o.Z < 0 || o.X >= worldM || o.Z >= worldM) continue;
                int c = Math.Min(across - 1, (int)(o.Z / span)) * across + Math.Min(across - 1, (int)(o.X / span));
                (lists[c] ??= new List<ObjectInstance>()).Add(o);
            }
            return Array.ConvertAll(lists, l => l?.ToArray());
        }

        void EdgeFill(in FeatureEdit e, int q, PadSide s, int wall, List<(float x, float z)> doors, ref Rng rng, List<EdgeWall> walls, List<EdgeFlight> flights, int turn = 0)
        {
            float foot = s.Reach + FeatureEdit.PadSteepM, lo = s.Lo, hi = s.Hi;
            bool openLo = turn == 0 ? EdgeOpen(e, q, s, false) : turn < 0, openHi = turn == 0 ? EdgeOpen(e, q, s, true) : turn > 0;
            if (turn == 0 && s.Side < 2)
            {
                if ((e.PadFills & 4) != 0) lo -= FeatureEdit.PadSteepM - EdgeSetM;
                if ((e.PadFills & 8) != 0) hi += FeatureEdit.PadSteepM - EdgeSetM;
            }
            if (turn == 0 && openLo) lo -= FeatureEdit.PadSteepM - EdgeSetM;
            if (turn == 0 && openHi) hi += FeatureEdit.PadSteepM - EdgeSetM;
            if (hi - lo < 0.5f * EdgeStepM) return;
            int steps = Math.Max(1, (int)Math.Ceiling((hi - lo) / EdgeStepM));
            float step = (hi - lo) / steps, half = 0.5f * step;
            var ground = new float[2 * steps + 1];
            var top = new float[2 * steps + 1];
            for (int i = 0; i <= 2 * steps; i++)
            {
                float t = lo + i * half, x = s.X(foot + PadWallProbeM, t), z = s.Z(foot + PadWallProbeM, t);
                ground[i] = EdgeFoot(q, x, z);
                top[i] = s.Top(e, x, z);
            }
            var kind = new int[steps];
            for (int i = 0; i < steps; i++)
            {
                bool crossed = false, covered = true;
                float cut = float.MaxValue;
                for (int k = 0; k < 3; k++)
                {
                    float t = lo + (2 * i + k) * half, x = s.X(foot, t), z = s.Z(foot, t);
                    crossed |= EdgeCrossed(e, x, z, EdgeGapM);
                    covered &= EdgeCovered(q, x, z, s.Top(e, x, z));
                    cut = Math.Min(cut, ground[2 * i + k] - top[2 * i + k]);
                }
                kind[i] = crossed || covered ? EdgeRule.None : EdgeRule.Treat(cut, 0f);
            }
            int first = walls.Count, met = 0;
            var gaps = turn == 0 ? DoorFlights(e, q, s, doors, flights) : new List<(float a, float b)>();
            for (int i = 0; i < steps;)
            {
                if (kind[i] == EdgeRule.None) { i++; continue; }
                int j = i;
                bool held = false;
                while (j < steps && kind[j] != EdgeRule.None) held |= kind[j++] == EdgeRule.Wall;
                if (held && (turn == 0 || (turn < 0 ? i == 0 : j == steps))) Open(lo + i * step, lo + j * step, 0, ref rng, e);
                if (held && turn == 0)
                    for (int end = 0; end < 2; end++)
                        if ((end == 0 ? openLo && i == 0 : openHi && j == steps) && (met & 1 << end) != 0)
                        {
                            var p = Around(e, s, end == 1);
                            EdgeFill(e, q, p, wall, doors, ref rng, walls, flights, p.Lo + p.Hi > 0 ? 1 : -1);
                        }
                i = j;
            }
            if (turn != 0 && met == 0) walls.RemoveRange(first, walls.Count - first);

            bool Decked(float t) => WalkWithin(s.X(foot - EdgeSetM, t), s.Z(foot - EdgeSetM, t), WalkLeanWide, false);

            void Open(float a, float b, int g, ref Rng r, in FeatureEdit pad)
            {
                for (; g < gaps.Count; g++)
                {
                    if (gaps[g].b <= a || gaps[g].a >= b) continue;
                    if (gaps[g].a - a > 0.2f) Open(a, gaps[g].a, g + 1, ref r, pad);
                    if (b - gaps[g].b > 0.2f) Open(gaps[g].b, b, g + 1, ref r, pad);
                    return;
                }
                Split(a, b, ref r, pad);
            }

            void Split(float a, float b, ref Rng r, in FeatureEdit pad)
            {
                for (int end = 0; end < 2; end++)
                {
                    float mark = end == 0 ? s.Lo + RunOutWallM : s.Hi - RunOutWallM;
                    if (mark - a < RunOutEdgeM || b - mark < RunOutEdgeM || !RunsOutAt(pad, s, end == 1)) continue;
                    Split(a, mark, ref r, pad);
                    Split(mark, b, ref r, pad);
                    return;
                }
                float span = b - a, low = float.MaxValue, fall = Math.Max(RunOutFall(pad, s, 0.5f * (a + b)), turn != 0 && (Decked(a) || Decked(0.5f * (a + b)) || Decked(b)) ? WalkUnderM : 0f);
                int i0 = Math.Max(0, (int)Math.Floor((a - lo) / half)), i1 = Math.Min(2 * steps, (int)Math.Ceiling((b - lo) / half));
                for (int i = i0; i <= i1; i++) low = Math.Min(low, ground[i]);
                float ya = s.Line(pad, a), yb = s.Line(pad, b), deep = Math.Max(ya, yb) - low + PadWallBuryM;
                if (span > 1.25f * PadWallWide * Math.Max(EdgePieceMinM, Math.Min(EdgePieceMaxM, deep)))
                {
                    float mid = a + span * r.Range(0.4f, 0.6f);
                    Split(a, mid, ref r, pad);
                    Split(mid, b, ref r, pad);
                    return;
                }
                (ya, yb, deep) = (ya - fall, yb - fall, deep - fall);
                if (fall > 0f && deep <= PadWallBuryM || !Holds(s, foot, a, b, Math.Max(ya, yb))) return;
                float rise = yb - ya, chord = (float)Math.Sqrt(span * span + rise * rise), mt = 0.5f * (a + b), y = 0.5f * (ya + yb);
                deep += 0.5f * Math.Abs(rise);
                float least = WallLeast(deep), size = Math.Max(least, chord / PadWallWide), over = Math.Max(0f, 0.5f * (least * PadWallWide - span));
                int corner = (openLo && a <= lo + 0.01f ? 1 : 0) - (openHi && b >= hi - 0.01f ? 1 : 0);
                float inset = over * corner;
                mt += inset;
                if (BedGap(pad, s, a - over + inset, b + over + inset, EdgeBackM) > EdgeRule.TinyM || EdgeTierLap * size < EdgeIdleM && BedGap(pad, s, a - over + inset, b + over + inset, EdgeBackM - EdgeLean(size, 1)) > EdgeRule.TinyM)
                {
                    if (span <= EdgeStubM * PadWallWide) return;
                    Split(a, 0.5f * (a + b), ref r, pad);
                    Split(0.5f * (a + b), b, ref r, pad);
                    return;
                }
                int variant = Math.Max(0, Math.Min(PadSpoilVariant - 1, pad.PadStyle));
                if (corner != 0) met |= corner > 0 ? 1 : 2;
                StackWall(walls, new EdgeWall { Pad = q, Side = s.Side, Piece = new ObjectInstance { Def = wall, Variant = variant } }, s, foot - EdgeSetM, mt, y, rise, span, size, deep, corner);
            }
        }

        static float WallLeast(float deep) => Math.Max(EdgeStubM, deep / (1f + (EdgeTiers - 1) * EdgeTierLap));

        static void StackWall(List<EdgeWall> walls, EdgeWall one, in PadSide s, float line, float mt, float y, float rise, float span, float size, float deep, int corner)
        {
            float chord = (float)Math.Sqrt(rise * rise + span * span), d = (float)Math.Sqrt(0.5f * (1f + span / chord)), c = (s.Oz * s.Tx - s.Ox * s.Tz >= 0 ? 0.5f : -0.5f) * rise / (chord * d);
            float qb = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 + s.Oz))), qa = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 - s.Oz)));
            if (s.Ox < 0) qa = -qa;
            for (int k = 0; k < EdgeTiers && (k == 0 || size * (1f + (k - 1) * EdgeTierLap) < deep); k++)
            {
                float lean = EdgeLean(size, k), at = line + lean, wide = corner == 0 ? 0f : lean, mk = mt - 0.5f * corner * wide;
                one.Piece = new ObjectInstance { Def = one.Piece.Def, Variant = one.Piece.Variant, Size = size + wide / PadWallWide, X = s.X(at, mk), Y = y - EdgeTierLap * size * k, Z = s.Z(at, mk), Qx = qa * c, Qy = qa * d, Qz = qb * c, Qw = qb * d };
                walls.Add(one);
            }
        }

        static float EdgeLean(float size, int k) => Math.Min(EdgeLeanM, 0.04f * size * k);

        bool EdgeOpen(in FeatureEdit e, int q, in PadSide s, bool far)
        {
            if (!e.PadRoad || (e.PadFills & (s.Side < 2 ? 4 : 1) << (far ? 1 : 0)) != 0) return false;
            float t = far ? s.Hi + FeatureEdit.PadSteepM : s.Lo - FeatureEdit.PadSteepM, line = s.Reach + FeatureEdit.PadSteepM - EdgeSetM, x = s.X(line, t), z = s.Z(line, t);
            return !EdgeCovered(q, x, z, s.Top(e, x, z));
        }

        static PadSide Around(in FeatureEdit e, in PadSide s, bool far)
        {
            var p = PadSide.Of(e, (s.Side < 2 ? 2 : 0) + (far ? 1 : 0));
            float corner = s.Reach * (s.Ox * p.Tx + s.Oz * p.Tz);
            int both = s.Side < 2 ? 3 : 12;
            bool halved = (e.PadFills & both) == both;
            if (corner > 0) (p.Lo, p.Hi) = (halved ? 0f : p.Lo, corner + FeatureEdit.PadSteepM - EdgeSetM);
            else (p.Lo, p.Hi) = (corner - FeatureEdit.PadSteepM + EdgeSetM, halved ? 0f : p.Hi);
            return p;
        }

        bool Holds(in PadSide s, float foot, float a, float b, float top)
        {
            for (int i = 0; i < 6; i++)
            {
                float t = a + 0.5f * (i >> 1) * (b - a), off = foot + PadWallProbeM + (i & 1) * FootStepM;
                if (top - EdgeGround(s.X(off, t), s.Z(off, t)) > EdgeRule.TinyM) return true;
            }
            return false;
        }

        public float BedGap(in FeatureEdit e, in PadSide s, float a, float b, float inward)
        {
            float gap = 0f, most = s.Side < 2 ? 0.5f * s.Len : e.W, step = 0.25f * EdgeStepM;
            int end = (int)Math.Ceiling(2f * most / step), last = b >= most ? end : Math.Max(0, (int)Math.Floor((b + most) / step + 0.01f));
            for (int i = Math.Min(end, Math.Max(0, (int)Math.Ceiling((a + most) / step - 0.01f))); i <= last; i++)
            {
                float t = Math.Min(most, i * step - most), x = s.X(s.Reach - inward, t), z = s.Z(s.Reach - inward, t);
                gap = Math.Max(gap, s.Top(e, x, z) - EdgeGround(x, z));
            }
            return gap;
        }

        static int NearestSide(in FeatureEdit e, float x, float z)
        {
            int best = 0;
            float slack = float.MaxValue;
            for (int side = 0; side < 4; side++)
            {
                var s = PadSide.Of(e, side);
                float d = s.Reach - ((x - s.Cx) * s.Ox + (z - s.Cz) * s.Oz);
                if (d < slack) { slack = d; best = side; }
            }
            return best;
        }

        Dictionary<int, List<(float x, float z)>> EdgeDoors(bool stairs)
        {
            var found = new Dictionary<int, List<(float, float)>>();
            EachDoor(stairs, Spot);
            return found;
            void Spot(float ox, float oz, float x, float z)
            {
                var list = edgeBins[Bin(oz, edgeAcross) * edgeAcross + Bin(ox, edgeAcross)];
                if (list == null) return;
                foreach (int q in list)
                {
                    if (edgePads[q].PadRoad || edgePads[q].Tread || edgePads[q].PadGap(ox, oz, out _) > 0f) continue;
                    if (!found.TryGetValue(q, out var at)) found[q] = at = new List<(float, float)>();
                    at.Add((x, z));
                    return;
                }
            }
        }

        void EachDoor(bool stairs, Action<float, float, float, float> spot)
        {
            void Add(in ObjectInstance o)
            {
                DoorSpot(o, out float x, out float z);
                spot(o.X, o.Z, x, z);
                if (!stairs) return;
                if (WayInPart(o.Def) > 0) return;
                var part = lib.Objects[o.Def].Parts[0];
                foreach (var q in Structures.OuterDoors(part.Shape, ObjectMeshes.Key(lib.Objects[o.Def].Id, 0, o.Variant)))
                {
                    Rotate(o, o.Size * (part.OffsetX + part.ScaleX * q.X), 0, o.Size * (part.OffsetZ + part.ScaleZ * q.Z), out float dx, out _, out float dz);
                    if (Math.Abs(o.X + dx - x) + Math.Abs(o.Z + dz - z) > DoorFlightM) spot(o.X, o.Z, o.X + dx, o.Z + dz);
                }
            }
            foreach (var p in builder.Plans())
                foreach (var o in p.Members)
                    if (Plotted(o.Def)) Add(o);
            if (stairs)
                foreach (var p in builder.Plans())
                    foreach (var (_, x, z) in GardenStairs(p)) spot(x, z, x, z);
            foreach (var o in builder.Tolls()) Add(o);
        }

        public IEnumerable<(int pad, int side, float t)> PadDoors(bool all)
        {
            foreach (var d in EdgeDoors(all))
                foreach (var (x, z) in d.Value)
                {
                    int side = NearestSide(edgePads[d.Key], x, z);
                    var s = PadSide.Of(edgePads[d.Key], side);
                    yield return (d.Key, side, (x - s.Cx) * s.Tx + (z - s.Cz) * s.Tz);
                }
        }

        List<(float a, float b)> DoorFlights(in FeatureEdit e, int q, in PadSide s, List<(float x, float z)> doors, List<EdgeFlight> flights)
        {
            var gaps = new List<(float a, float b)>();
            if (doors != null)
                foreach (var d in doors)
                {
                    float t = (d.x - s.Cx) * s.Tx + (d.z - s.Cz) * s.Tz;
                    if (NearestSide(e, d.x, d.z) != s.Side || !Flight(e, q, s, t, out var f)) continue;
                    flights.Add(f);
                    gaps.Add((t - 0.5f * DoorFlightM, t + 0.5f * DoorFlightM));
                }
            return gaps;
        }

        bool Flight(in FeatureEdit e, int q, in PadSide s, float t, out EdgeFlight f)
        {
            f = default;
            int d = StairDef();
            float foot = s.Reach + FeatureEdit.PadSteepM, half = 0.5f * DoorFlightM;
            if (d < 0 || t - half < s.Lo || t + half > s.Hi) return false;
            float top = s.Top(e, s.X(foot, t), s.Z(foot, t)), drop = top - EdgeGround(s.X(foot + PadWallProbeM, t), s.Z(foot + PadWallProbeM, t));
            if (drop < DoorDropM) return false;
            int depth = 0;
            while (depth < Structures.StairDepths - 1 && Structures.StairDepth[depth] * DoorFlightM < StairGoingM) depth++;
            var treads = new List<ObjectInstance>();
            Descend(e, d, depth, s.X(foot, t), s.Z(foot, t), s.Ox, s.Oz, top, 0, treads);
            if (treads.Count == 0 && drop > EdgeRule.WorkM) Turned(e, d, depth, s, foot, t, top, treads);
            f = new EdgeFlight { Pad = q, Side = s.Side, T = t, Treads = treads.ToArray() };
            return treads.Count > 0;
        }

        void Turned(in FeatureEdit e, int d, int depth, in PadSide s, float foot, float t, float top, List<ObjectInstance> treads)
        {
            int flat = Structures.StairDepths - 1;
            float half = 0.5f * DoorFlightM, going = Structures.StairDepth[flat] * DoorFlightM;
            var landing = new List<ObjectInstance>();
            if (!Tread(e, d, flat, s.X(foot + going, t), s.Z(foot + going, t), s.Ox, s.Oz, top + 0.01f, true, landing, out _)) return;
            List<ObjectInstance> best = null;
            for (int way = -1; way <= 1; way += 2)
            {
                var run = new List<ObjectInstance>();
                Descend(e, d, depth, s.X(foot + half, t + way * half), s.Z(foot + half, t + way * half), way * s.Tx, way * s.Tz, top, 1, run);
                if (run.Count > 0 && (best == null || run.Count < best.Count)) best = run;
            }
            if (best == null) return;
            treads.AddRange(landing);
            treads.AddRange(best);
        }

        void Descend(in FeatureEdit e, int d, int depth, float x, float z, float ox, float oz, float top, int first, List<ObjectInstance> treads)
        {
            float left = float.MaxValue;
            int landed = 0;
            for (int i = first; i < DoorSteps; i++)
            {
                float at = i * StairGoingM;
                if (!Tread(e, d, depth, x + ox * at, z + oz * at, ox, oz, top + 0.01f - i * StairRiseM, i > 0, treads, out float over)) break;
                left = over;
                if (over < StairBuryLipM) break;
                if (left <= 1.5f * StairRiseM) landed = treads.Count;
            }
            if (left > 1.5f * StairRiseM) treads.RemoveRange(landed, treads.Count - landed);
        }

        bool Tread(in FeatureEdit e, int d, int depth, float x, float z, float ox, float oz, float y, bool clear, List<ObjectInstance> treads, out float over)
        {
            float half = 0.5f * DoorFlightM, tall = Structures.StairBury * DoorFlightM, low = float.MaxValue;
            over = 0f;
            for (int k = -1; k <= 1; k++)
            {
                float px = x - oz * k * half, pz = z + ox * k * half;
                if (EdgeCrossed(e, px, pz, 0.05f) || clear && Occupied(e, px, pz)) return false;
                low = Math.Min(low, EdgeGround(px, pz));
            }
            over = y - low;
            if (over < StairBuryLipM) return true;
            float qw = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 - oz))), qy = (float)Math.Sqrt(Math.Max(0f, 0.5f * (1 + oz)));
            if (ox > 0) qy = -qy;
            int style = Math.Max(0, Math.Min(Structures.Styles - 1, e.PadStyle));
            for (int k = 0; k < EdgeTiers && (k == 0 || y - k * 0.95f * tall > low); k++)
                treads.Add(new ObjectInstance { Def = d, Variant = style * Structures.StairDepths + depth, Size = DoorFlightM, X = x, Y = y - k * 0.95f * tall, Z = z, Qy = qy, Qw = qw });
            return true;
        }

        const float StairBuryLipM = 0.02f, RubbleFootM = 0.02f;

        bool Occupied(in FeatureEdit own, float x, float z)
        {
            var solid = new List<ObjectColumn>();
            foreach (var p in builder.Plans())
            {
                float dx = x - p.X, dz = z - p.Z, r = p.Radius + 30f;
                if (dx * dx + dz * dz > r * r) continue;
                foreach (var o in Concat(p.Members, p.Works))
                {
                    if (own.PadGap(o.X, o.Z, out _) <= 0f) continue;
                    float ox = o.X - x, oz = o.Z - z, f = footprint[o.Def] * o.Size;
                    if (ox * ox + oz * oz >= f * f) continue;
                    solid.Clear();
                    ColumnsOf(o, solid);
                    if (solid.Count == 0) return true;
                    foreach (var c in solid)
                        if (c.Bottom < o.Y + Walk.Height && c.Top > o.Y && c.Touches(x, z, Walk.Skin)) return true;
                }
            }
            return false;
        }

        void EdgeCut(in FeatureEdit e, int q, in PadSide s, int wall, int rubble, ref Rng rng, List<ObjectInstance> scree, List<EdgeWall> spoil)
        {
            float probe = s.Reach + e.PadFaceRun, keep = e.PadRoad ? builder.Roads()[(int)e.P - 1].HalfWidth : s.Reach - PadApronM;
            for (float t = s.Lo + rng.Range(0.1f, 0.8f); t < s.Hi; t += rng.Range(0.5f, 1.7f))
            {
                float cut = EdgeGround(s.X(probe, t), s.Z(probe, t)) - s.Top(e, s.X(probe, t), s.Z(probe, t)), pick = rng.NextFloat(), grow = rng.NextFloat(), spin = rng.Range(0f, 6.2831855f);
                int variant = (int)(rng.NextU32() & 0xFFFF);
                int kind = EdgeRule.Treat(cut, e.D);
                if (EdgeCrossed(e, s.X(s.Reach, t), s.Z(s.Reach, t), EdgeGapM)) continue;
                if (kind == EdgeRule.RockFace && rubble >= 0)
                {
                    var pl = lib.Objects[rubble].Placement;
                    int count = 2 + (int)(pick * 2.99f);
                    for (int k = 0; k < count; k++)
                    {
                        float share = k == 0 ? 1f : rng.Range(0.4f, 0.8f), at = t + (k == 0 ? 0f : rng.Range(-0.35f, 0.35f)), size = Math.Max(pl.SizeMinM, share * Math.Min(pl.SizeMaxM, pl.SizeMinM + 0.3f * cut * (0.4f + grow)));
                        float r = footprint[rubble] * size, off = Math.Max(keep + r, s.Reach + rng.Range(-0.3f, -RubbleFootM));
                        if (off > s.Reach || at < s.Lo || at > s.Hi) continue;
                        float x = s.X(off, at), z = s.Z(off, at);
                        if (!Ashore(Cell(x), Cell(z), EdgeGround(x, z), false) || !OffEdits(x, EdgeGround(x, z), z, r) || OnStep(x, z, r) || EdgeFall(x, z, r) > size) continue;
                        scree.Add(new ObjectInstance { Def = rubble, Variant = (variant + k) % lib.Objects[rubble].Variants, X = x, Y = EdgeGround(x, z) - pl.Sink * size, Z = z, Size = size, Qy = (float)Math.Sin(0.5f * spin + k), Qw = (float)Math.Cos(0.5f * spin + k) });
                    }
                }
                else if (kind == EdgeRule.SoilScar && cut > EdgeRule.WorkM && pick < 0.3f && wall >= 0)
                {
                    float off = s.Reach + 0.1f, x = s.X(off, t), z = s.Z(off, t), size = PadSpoilM * (0.67f + 0.45f * grow);
                    if (OnStep(x, z, PadSpoilReach * size)) continue;
                    spoil.Add(new EdgeWall { Pad = q, Side = s.Side, Piece = new ObjectInstance { Def = wall, Variant = PadSpoilVariant, Size = size, X = x, Y = s.Top(e, x, z), Z = z, Qy = (float)Math.Sin(0.5f * spin), Qw = (float)Math.Cos(0.5f * spin) } });
                }
            }
        }

        void FallFoot(in FeatureEdit e, int d, float[] forms, ref Rng rng, List<ObjectInstance> scree)
        {
            if (d < 0) return;
            var pl = lib.Objects[d].Placement;
            float ex = e.Bx - e.Ax, ez = e.Bz - e.Az, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = ex / len, uz = ez / len;
            float largest = Math.Min(Math.Min(pl.SizeMaxM, FallWidest * len), (float)FMath.Pow(FallSeenShare * e.F, 1f / 3f)) * rng.Range(0.65f, 1f), age = rng.NextFloat(), least = Math.Max(pl.SizeMinM, (FallLeast + FallWorn * age) * largest);
            Span<float> toe = stackalloc float[3];
            for (int k = 0; k < 3; k++) toe[k] = FallToe(e, 0.2f + 0.3f * k, ux, uz);
            float size = largest;
            for (int k = 0; size >= least; size = largest * (float)FMath.Pow(++k + 1, -FallTail) * rng.Range(0.8f, 1.1f))
            {
                float u = rng.NextFloat(), v = rng.NextFloat(), spin = rng.Range(-1f, 1f), leanX = rng.Range(-FallRestLean, FallRestLean), leanZ = rng.Range(-FallRestLean, FallRestLean), stay = rng.NextFloat(), aside = rng.Range(-0.6f, 0.6f);
                int variant = rng.Range(0, forms.Length);
                float far = toe[(int)(u * 2.999f)], q = k > 0 && stay < FallLedgeShare ? v * e.W : -far + (1f - v) * 0.3f * size - v * v * (3f + 1.4f * size);
                if (q < 0f && far < 0f) continue;
                float along = u * len + aside * size, r = footprint[d] * size, x = e.Ax + ux * along - uz * q, z = e.Az + uz * along + ux * q, g = Math.Max(1f, 0.35f * size);
                float y = EdgeGround(x, z), gx = (EdgeGround(x + g, z) - EdgeGround(x - g, z)) / (2f * g), gz = (EdgeGround(x, z + g) - EdgeGround(x, z - g)) / (2f * g);
                if (gx * gx + gz * gz > FallRestSlope * FallRestSlope || !Ashore(Cell(x), Cell(z), y, false) || !OffEdits(x, y, z, r, true) || !OffRivers(x, y, z, r) || OnRoad(x, z, r)) continue;
                float nx = leanX - gx, nz = leanZ - gz, nl = (float)Math.Sqrt(nx * nx + 1f + nz * nz), tx = nz / nl, tz = -nx / nl, tw = 1f + 1f / nl, tl = (float)Math.Sqrt(tx * tx + tz * tz + tw * tw), yw = (float)Math.Sqrt(1f - spin * spin);
                tx /= tl; tz /= tl; tw /= tl;
                float sink = pl.Sink * forms[variant] + 0.35f * (float)Math.Sqrt(leanX * leanX + leanZ * leanZ);
                scree.Add(new ObjectInstance { Def = d, Variant = variant, X = x, Y = y - sink * size, Z = z, Size = size, Qx = tx * yw - tz * spin, Qy = tw * spin, Qz = tz * yw + tx * spin, Qw = tw * yw });
            }
        }

        float FallToe(in FeatureEdit e, float t, float ux, float uz)
        {
            float x = e.Ax + (e.Bx - e.Ax) * t, z = e.Az + (e.Bz - e.Az) * t, was = GroundAt(detail, cm, x, z);
            for (float far = FallStepM; far <= FallToeM; far += FallStepM)
            {
                float now = GroundAt(detail, cm, x + far * uz, z - far * ux);
                if (far > 2f * FallStepM && was - now < FallToeSlope * FallStepM) return far;
                was = now;
            }
            return -1f;
        }

        void EmitScree(int d, int chunk, float x0, float z0, float sx, float sz, List<ObjectInstance> list, ref int ordinal, bool nearRoads)
        {
            EdgeWorks();
            var bin = edgeScree[chunk];
            if (bin == null) return;
            foreach (var m in bin)
            {
                var o = m;
                if (o.Def != d || o.X < x0 || o.Z < z0 || o.X >= x0 + sx || o.Z >= z0 + sz || (nearRoads && !OnRoad(o.X, o.Z, footprint[d] * o.Size))) continue;
                o.Id = ObjectIds.Make(chunk, lib.Objects[d].Key, ordinal++);
                list.Add(o);
            }
        }

        public bool OnCutFace(in ObjectInstance o) => o.Def == CutScreeDef() && EdgeFall(o.X, o.Z, footprint[o.Def] * o.Size) > o.Size;

        float EdgeFall(float x, float z, float r)
        {
            float ground = EdgeGround(x, z), low = ground;
            for (int k = 0; k < 8; k++) low = Math.Min(low, EdgeGround(x + FootX[k] * r, z + FootX[(k + 2) & 7] * r));
            return ground - low;
        }

        public bool IsEdgeScree(in ObjectInstance o)
        {
            EdgeWorks();
            float span = ChunkMeters;
            var bin = edgeScree[Math.Min(across - 1, (int)(o.Z / span)) * across + Math.Min(across - 1, (int)(o.X / span))];
            if (bin == null) return false;
            foreach (var m in bin)
                if (m.Def == o.Def && Math.Abs(m.X - o.X) < 0.01f && Math.Abs(m.Z - o.Z) < 0.01f) return true;
            return false;
        }

        public void EdgeTally(int[] edges, float[] metres)
        {
            EdgeWorks();
            for (int q = 0; q < edgePads.Length; q++)
            {
                var e = edgePads[q];
                if (e.Tread) continue;
                for (int side = 0; side < (e.PadRoad ? 2 : 4); side++)
                {
                    var s = PadSide.Of(e, side);
                    float off = s.Reach + FeatureEdit.PadSteepM + PadWallProbeM;
                    int last = EdgeRule.None;
                    for (float t = s.Lo + 0.5f * EdgeStepM; t < s.Hi; t += EdgeStepM)
                    {
                        float x = s.X(off, t), z = s.Z(off, t);
                        int kind = EdgeRule.Treat(GroundAt(detail, cm, x, z) - s.Top(e, x, z), e.D);
                        metres[kind] += EdgeStepM;
                        if (kind != last) edges[kind]++;
                        last = kind;
                    }
                }
            }
        }
    }
}
