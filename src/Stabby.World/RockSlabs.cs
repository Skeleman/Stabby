using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace Stabby.World
{
    public partial struct FeatureEdit
    {
        public const int SlabMax = 16, SlabFresh = 0, SlabWorn = 3;
        public const float SlabBackM = 0.125f, SlabFrontM = 6f, SlabDeepM = 24f, SlabYaw = 0.35f, SlabLean = 0.2f, SlabJointM = 8f, SlabStrike = 0.35f, SlabWaveM = 5f, SlabWaveScale = 1f / 26f, SlabRoundM = 4f, SlabStepM = 0.4f, SlabLapM = 0.75f, SlabTalus = 0.6f, SlabMaxMitre = 0.6f, SlabChipM = 2f;
        const float SlabIntact = -1000f, SlabLimitM = 0.25f, SlabProbeM = 1f, SlabSkinM = 0.25f, SlabSlackM = 0.05f, SlabGapM = 1f;
        internal const float SlabHeapShare = 0.5f, SlabHeapM = 8f;

        public bool WallCut => Shape == Slabs || Shape == Fall;

        static int SlabByte(ulong lo, ulong hi, int k) => (int)((k < 8 ? lo >> (8 * k) : hi >> (8 * (k - 8))) & 255);

        static void SlabByte(ref ulong lo, ref ulong hi, int k, int v)
        {
            if (k < 8) lo = lo & ~(255UL << (8 * k)) | (ulong)v << (8 * k);
            else hi = hi & ~(255UL << (8 * (k - 8))) | (ulong)v << (8 * (k - 8));
        }

        internal static int SlabNibble(ulong v, int k) => (int)(v >> (4 * k) & 15);

        static ulong SlabNibble(ulong v, int k, int n) => v & ~(15UL << (4 * k)) | (ulong)n << (4 * k);

        public bool SlabTopped => SlabByte(TopLo, TopHi, SlabCount - 1) == 255;
        public float SlabTop(int k) => S + H * SlabByte(TopLo, TopHi, k) / 255f;
        public float SlabBack(int k) => SlabBackM * SlabByte(BackLo, BackHi, k) - SlabFrontM;
        public bool SlabCutAt(int k) => SlabByte(BackLo, BackHi, k) > 0;
        public int SlabWear(int k) => SlabNibble(Worn, k) & 3;
        public float SlabLimit(bool far) => SlabLimitM * ((int)Step >> (far ? 6 : 0) & 63);

        public float SlabFallen
        {
            get
            {
                float area = 0f;
                for (int k = 0, n = SlabCount; k < n; k++)
                    if (SlabCutAt(k)) area += SlabHeapShare * Math.Min(SlabHeapM, Math.Max(0f, SlabBack(k))) * (SlabTop(k) - (k > 0 ? SlabTop(k - 1) : S));
                return area;
            }
        }

        public static float SlabHeap(float fallen) => (float)Math.Sqrt(SlabTalus * fallen);

        public int SlabCount
        {
            get
            {
                int k = 0;
                while (k < SlabMax - 1 && SlabByte(TopLo, TopHi, k) < 255) k++;
                return k + 1;
            }
        }

        public void SetSlab(int k, float top, float back, float yaw, float lean)
        {
            SlabByte(ref TopLo, ref TopHi, k, Math.Max(0, Math.Min(255, (int)Math.Round((top - S) / H * 255f))));
            SlabByte(ref BackLo, ref BackHi, k, Math.Max(0, Math.Min(255, (int)Math.Round((back + SlabFrontM) / SlabBackM))));
            int y = Math.Max(0, Math.Min(14, (int)Math.Round(7f + 7f * yaw))), l = Math.Max(0, Math.Min(14, (int)Math.Round(7f + 7f * lean)));
            SlabByte(ref TiltLo, ref TiltHi, k, y * 16 + l);
            SetSlabJoint(k, 0, 0, 0, 0);
        }

        public const int FallSide = 8;
        const float FallR = 0.5f;

        public static FeatureEdit FallBrick(int x0, int y0, int z0) => new FeatureEdit { Kind = Carve, Shape = Fall, R = FallR, Ax = x0, Ay = y0, Az = z0, Bx = x0 + FallSide - 1, By = y0 + FallSide - 1, Bz = z0 + FallSide - 1 };

        ulong FallWord(int k) => k switch { 0 => TopLo, 1 => TopHi, 2 => BackLo, 3 => BackHi, 4 => TiltLo, 5 => TiltHi, 6 => JointNear, _ => JointFar };

        public void SetFall(int i, int j, int k)
        {
            ulong bit = 1UL << (j * FallSide + i);
            switch (k)
            {
                case 0: TopLo |= bit; break;
                case 1: TopHi |= bit; break;
                case 2: BackLo |= bit; break;
                case 3: BackHi |= bit; break;
                case 4: TiltLo |= bit; break;
                case 5: TiltHi |= bit; break;
                case 6: JointNear |= bit; break;
                default: JointFar |= bit; break;
            }
        }

        public bool FallHas(int i, int j, int k) => (uint)i < FallSide && (uint)j < FallSide && (uint)k < FallSide && (FallWord(k) >> (j * FallSide + i) & 1) != 0;

        bool FallReach(float x, float y, float z, out float dist)
        {
            float px = x - Ax, py = y - Ay, pz = z - Az, best = float.MaxValue;
            int i0 = (int)Math.Floor(px), j0 = (int)Math.Floor(py), k0 = (int)Math.Floor(pz);
            for (int k = k0; k <= k0 + 1; k++)
                for (int j = j0; j <= j0 + 1; j++)
                    for (int i = i0; i <= i0 + 1; i++)
                        if (FallHas(i, j, k)) best = Math.Min(best, Math.Max(Math.Abs(px - i), Math.Max(Math.Abs(py - j), Math.Abs(pz - k))));
            dist = best - 0.5f + (R - 1.25f * R * Blend);
            return best < 1f;
        }

        public void LeaveSlab(int k, float top) => SetSlab(k, top, -SlabFrontM, 0f, 0f);

        public void SetSlabEnds(int k, int wear, bool near, bool far) => Worn = SlabNibble(Worn, k, wear | (near ? 4 : 0) | (far ? 8 : 0));

        public void SetSlabJoint(int k, int near, int nearTop, int far, int farTop)
        {
            JointNear = SlabNibble(JointNear, k, 7 + near);
            RiseNear = SlabNibble(RiseNear, k, 7 + nearTop);
            JointFar = SlabNibble(JointFar, k, 7 + far);
            RiseFar = SlabNibble(RiseFar, k, 7 + farTop);
        }

        public void SetSlabChip(int k, int corner, bool left, int leg, int depth) => SlabByte(ref ChipLo, ref ChipHi, k, corner | (left ? 4 : 0) | leg << 3 | depth << 5);

        float SlabChip(int k)
        {
            int chip = SlabByte(ChipLo, ChipHi, k);
            return (chip & 4) != 0 ? -SlabChipM * (chip >> 5) : SlabChipM * (chip >> 5);
        }

        public static float SlabLimitOf(float most, float bend) => SlabLimitM * (float)Math.Floor(Math.Min(most, Math.Max(SlabLapM, bend)) / SlabLimitM);

        public void SetSlabLimits(float near, float far, float strikeNear = 0f, float strikeFar = 0f) => Step = (int)Math.Round(near / SlabLimitM) + 64 * (int)Math.Round(far / SlabLimitM) + 4096 * SlabStrikeCode(strikeNear) + 262144 * SlabStrikeCode(strikeFar);
        public float SlabStrikeAt(bool far) => SlabStrikeOf((int)Step >> (far ? 18 : 12) & 63);

        public struct SlabCut
        {
            public bool Ok, HasUp, HasDown, OpenUp, OpenDown, Shut;
            public float T, U, Q, A, B, Front, Floor, Dip, From, To, Down, Up, Mid, JointA, RiseA, JointB, RiseB, LimitA, LimitB, Face, Lean, Top, EndA, EndB, FaceUp, Len, Chip, ChipU, ChipY;
            public int Corner, Bed;
            public float StrikeA, StrikeB, SpanA, SpanB, SpanChip;
        }

        public struct SlabWave
        {
            bool ok;
            float p, coarse, dip;

            public float At(in FeatureEdit e, float x, float z)
            {
                if (ok && p == e.P && coarse == e.Coarse) return dip;
                ok = true;
                p = e.P;
                coarse = e.Coarse;
                return dip = e.SlabDip(x, z);
            }
        }

        bool SlabPlan(float x, float z, out SlabCut c, out float u, out float t)
        {
            c = new SlabCut();
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = ex / len, uz = ez / len, px = x - Ax, pz = z - Az, q = pz * ux - px * uz;
            c.Len = len;
            u = px * ux + pz * uz;
            t = Math.Max(0f, Math.Min(1f, u / len));
            c.LimitA = SlabLimit(false);
            c.LimitB = SlabLimit(true);
            c.A = D * q - u - SlabLapM;
            c.B = u - len + F * q - SlabLapM;
            u -= 0.5f * len;
            c.Q = q;
            c.Front = -q - T;
            return c.A - c.LimitA < HoleSpan && c.B - c.LimitB < HoleSpan && c.Front < HoleSpan && q < W + HoleSpan;
        }

        internal bool SlabMaybe(float x0, float z0, float x1, float z1)
        {
            const float slack = 0.05f;
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = ex / len, uz = ez / len, la = SlabLimit(false), lb = SlabLimit(true);
            float a = float.MaxValue, b = float.MaxValue, f = float.MaxValue, w = float.MaxValue;
            for (int c = 0; c < 4; c++)
            {
                float px = ((c & 1) == 0 ? x0 : x1) - Ax, pz = ((c & 2) == 0 ? z0 : z1) - Az, q = pz * ux - px * uz, u = px * ux + pz * uz;
                a = Math.Min(a, D * q - u - SlabLapM - la);
                b = Math.Min(b, u - len + F * q - SlabLapM - lb);
                f = Math.Min(f, -q - T);
                w = Math.Min(w, q - W);
            }
            float h = HoleSpan + slack;
            return a < h && b < h && f < h && w < h;
        }

        internal bool SlabNear(float x, float z, float hx, float hz)
        {
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = ex / len, uz = ez / len, px = x - Ax, pz = z - Az, u = px * ux + pz * uz, q = pz * ux - px * uz;
            float along = hx * Math.Abs(ux) + hz * Math.Abs(uz), across = hx * Math.Abs(uz) + hz * Math.Abs(ux), lo = Math.Max(q - across, -T - HoleSpan), hi = Math.Min(q + across, W + HoleSpan);
            return lo <= hi && u + along > Math.Min(D * lo, D * hi) - SlabLapM - HoleSpan - SlabLimit(false) && u - along < len - Math.Min(F * lo, F * hi) + SlabLapM + HoleSpan + SlabLimit(true);
        }

        internal bool SlabMeets(in FeatureEdit o)
            => o.MinX < MaxX && o.MaxX > MinX && o.MinY < MaxY && o.MaxY > MinY && o.MinZ < MaxZ && o.MaxZ > MinZ && SlabNear(0.5f * (o.MinX + o.MaxX), 0.5f * (o.MinZ + o.MaxZ), 0.5f * (o.MaxX - o.MinX), 0.5f * (o.MaxZ - o.MinZ));

        float SlabFloor(float q, float t)
        {
            float heap = Lerp(Bed, Above, t);
            return Lerp(Ay, By, t) + Math.Max(0f, Math.Min(heap, heap + SlabTalus * q));
        }

        public float SlabDip(float x, float z) => P * x + Coarse * z + SlabWaveM * (Value(SlabWaveSeed, x * SlabWaveScale, 0.5f, z * SlabWaveScale) - 0.5f);

        public bool SlabDepth(float x, float z, out float depth)
        {
            bool near = SlabPlan(x, z, out var c, out _, out _);
            depth = c.Q;
            return near;
        }

        public bool SlabIn(float x, float z) => SlabPlan(x, z, out _, out _, out _);

        public SlabCut SlabAt(float x, float z)
        {
            var wave = new SlabWave();
            return SlabAt(x, z, ref wave);
        }

        public SlabCut SlabAt(float x, float z, ref SlabWave wave)
        {
            if (!SlabPlan(x, z, out var c, out float u, out float t)) return c;
            c.Floor = SlabFloor(c.Q, t);
            c.Dip = wave.At(this, x, z);
            c.StrikeA = SlabStrikeAt(false) * c.Q;
            c.StrikeB = SlabStrikeAt(true) * c.Q;
            c.T = t;
            c.U = u;
            c.Ok = true;
            return c;
        }

        bool SlabSpan(float x, float z, ref SlabWave wave, out float lo, out float hi, out float open)
        {
            lo = float.MaxValue;
            hi = open = float.MinValue;
            if (!SlabPlan(x, z, out var c, out float u, out float t)) return false;
            float dip = wave.At(this, x, z), far = HoleSpan + SlabRoundM, strikeA = SlabStrikeAt(false) * c.Q, strikeB = SlabStrikeAt(true) * c.Q, below = Math.Min(0f, SlabFloor(c.Q, t) - HoleSpan - dip - S);
            int count = SlabCount;
            for (int k = 0; k < count && lo == float.MaxValue; k++)
            {
                SlabBand(k, u, out float mid, out float half, out float chip);
                if (c.Q < mid + half + Math.Max(0f, chip) + far && SlabHits(ref c, strikeA, strikeB, k, k > 0 ? 0f : below, k < count - 1 ? SlabTop(k) - (k > 0 ? SlabTop(k - 1) : S) : SlabOpenUpM)) lo = (k > 0 ? SlabTop(k - 1) : S) + dip + (k > 0 ? 0f : below) - HoleSpan;
            }
            if (lo == float.MaxValue) return true;
            hi = MaxY;
            if (c.A + c.LimitA < -HoleSpan && c.B + c.LimitB < -HoleSpan && c.Front < -HoleSpan)
            {
                open = float.MaxValue;
                for (int k = count - 1; k >= 0 && open == float.MaxValue; k--)
                {
                    SlabBand(k, u, out float mid, out float half, out float chip);
                    if (!(c.Q < mid - half + Math.Min(0f, chip) - HoleSpan)) open = k == count - 1 ? float.MinValue : SlabTop(k) + dip + HoleSpan;
                }
            }
            float floor = SlabFloor(c.Q, t);
            lo = Math.Max(lo, floor - HoleSpan);
            open = open == float.MaxValue ? floor + HoleSpan : open > float.MinValue ? Math.Max(open, floor + HoleSpan) : open;
            return true;
        }

        void SlabBand(int k, float u, out float mid, out float half, out float chip)
        {
            mid = float.MinValue;
            half = 0f;
            chip = SlabChip(k);
            if (!SlabCutAt(k)) return;
            int tilt = SlabByte(TiltLo, TiltHi, k);
            mid = SlabBack(k) + (tilt / 16 - 7) * (SlabYaw / 7f) * u;
            half = Math.Abs(tilt % 16 - 7) * (SlabLean / 7f) * 0.5f * (SlabTop(k) - (k > 0 ? SlabTop(k - 1) : S));
        }

        bool SlabHits(ref SlabCut c, float strikeA, float strikeB, int k, float from, float to)
        {
            SlabJoint(strikeA, JointNear, RiseNear, c.LimitA, k, out float a, out float riseA);
            SlabJoint(strikeB, JointFar, RiseFar, c.LimitB, k, out float b, out float riseB);
            float reach = HoleSpan + SlabSlackM;
            return c.A + Math.Min(SlabJoint(a, riseA, c.LimitA, from), SlabJoint(a, riseA, c.LimitA, to)) < reach * (float)Math.Sqrt(1f + riseA * riseA)
                && c.B - Math.Max(SlabJoint(b, riseB, c.LimitB, from), SlabJoint(b, riseB, c.LimitB, to)) < reach * (float)Math.Sqrt(1f + riseB * riseB);
        }

        public void SlabColumn(float x, float z, ref SlabWave wave, out float lo, out float hi, out float open) => SlabSpan(x, z, ref wave, out lo, out hi, out open);

        internal bool SlabColumnIn(float x, float z, ref SlabWave wave, out float lo, out float open) => SlabSpan(x, z, ref wave, out lo, out _, out open);

        float HoleSpan => 1.25f * R * Blend;

        const float SlabOpenUpM = 1e6f;

        const uint SlabWaveSeed = 0x3C6EF372u;

        internal static int SlabStrikeCode(float strike) => Math.Max(0, Math.Min(62, (int)Math.Round(strike / SlabStrike * 31f) + 31));
        internal static float SlabStrikeOf(int code) => SlabStrike * (code - 31) / 31f;

        void SlabJoint(float strike, ulong joints, ulong rises, float limit, int k, out float joint, out float rise)
        {
            int n = SlabNibble(joints, k) - 7;
            joint = limit / 7f * n + strike;
            rise = limit / 7f * (SlabNibble(rises, k) - 7 - n) / (SlabTop(k) - (k > 0 ? SlabTop(k - 1) : S));
        }

        static float SlabJoint(float joint, float rise, float limit, float up) => Math.Max(-limit, Math.Min(limit, joint + rise * up));

        float SlabFace(int k, float u, out float lean, out float mid)
        {
            int tilt = SlabByte(TiltLo, TiltHi, k);
            lean = 0f;
            mid = 0.5f * ((k > 0 ? SlabTop(k - 1) : S) + SlabTop(k));
            if (!SlabCutAt(k)) return SlabIntact;
            lean = (tilt % 16 - 7) * (SlabLean / 7f);
            return SlabBack(k) + (tilt / 16 - 7) * (SlabYaw / 7f) * u;
        }

        float SlabFace(int k, float u, float y) => SlabFace(k, u, out float lean, out float mid) + lean * (y - mid);

        internal static float SlabEdge(int wear, float thick) => Math.Min(SlabRoundM, CutWornShare * wear / SlabWorn * thick);

        int SlabIndex(float share)
        {
            int k = 0;
            while (k < SlabMax - 1 && SlabByte(TopLo, TopHi, k) <= share && SlabByte(TopLo, TopHi, k) < 255) k++;
            return k;
        }

        void SlabBed(ref SlabCut c, float share) => SlabBed(ref c, SlabIndex(share), true);

        void SlabBed(ref SlabCut c, int k, bool open)
        {
            int top = SlabByte(TopLo, TopHi, k);
            c.Bed = k;
            c.HasUp = top < 255 && k < SlabMax - 1;
            c.HasDown = k > 0;
            c.From = k > 0 ? SlabByte(TopLo, TopHi, k - 1) : float.MinValue;
            c.To = c.HasUp ? top : float.MaxValue;
            c.Down = k > 0 ? SlabTop(k - 1) : S;
            c.Up = SlabTop(k);
            SlabJoint(c.StrikeA, JointNear, RiseNear, c.LimitA, k, out c.JointA, out c.RiseA);
            SlabJoint(c.StrikeB, JointFar, RiseFar, c.LimitB, k, out c.JointB, out c.RiseB);
            float thick = c.Up - c.Down;
            c.Shut = c.HasUp && c.HasDown && (c.A + Math.Min(SlabJoint(c.JointA, c.RiseA, c.LimitA, 0f), SlabJoint(c.JointA, c.RiseA, c.LimitA, thick)) >= HoleSpan + SlabSlackM
                || c.B - Math.Max(SlabJoint(c.JointB, c.RiseB, c.LimitB, 0f), SlabJoint(c.JointB, c.RiseB, c.LimitB, thick)) >= HoleSpan + SlabSlackM);
            if (c.HasUp) c.FaceUp = SlabFace(k + 1, c.U, c.Up);
            c.OpenUp = open && c.HasUp && SlabAir(c, k + 1, c.Up);
            c.OpenDown = open && c.HasDown && SlabAir(c, k - 1, c.Down);
            if (c.Shut &= !c.OpenUp && !c.OpenDown) return;
            c.Face = SlabFace(k, c.U, out c.Lean, out c.Mid);
            c.SpanA = (float)Math.Sqrt(1f + c.RiseA * c.RiseA);
            c.SpanB = (float)Math.Sqrt(1f + c.RiseB * c.RiseB);
            int chip = SlabByte(ChipLo, ChipHi, k), ends = SlabNibble(Worn, k);
            float leg = 0.5f + 0.3f * (chip >> 3 & 3);
            c.Chip = SlabChip(k);
            c.Corner = chip & 3;
            c.ChipU = 1f / (leg * c.Len);
            c.ChipY = 1f / (leg * (c.Up - c.Down));
            c.SpanChip = (float)Math.Sqrt(1f + c.Chip * c.Chip * (c.ChipU * c.ChipU + c.ChipY * c.ChipY));
            float worn = 2f * CutWornShare * (ends & 3) / SlabWorn, edge = SlabEdge(ends & 3, c.Up - c.Down);
            c.Top = c.HasUp ? Math.Max(0f, Math.Min(edge, worn * (c.FaceUp - c.Face - c.Lean * (c.Up - c.Mid)))) : 0f;
            c.EndA = (ends & 4) != 0 ? edge : 0f;
            c.EndB = (ends & 8) != 0 ? edge : 0f;
        }

        bool SlabAir(SlabCut c, int k, float y)
        {
            SlabBed(ref c, k, false);
            if (c.Shut) return false;
            SlabPlanes(ref c, y, out float a, out float b, out float face);
            return SlabSolid(ref c, y, a, b, face) < 0f;
        }

        static void SlabPlanes(ref SlabCut c, float y, out float a, out float b, out float face)
        {
            a = (c.A + SlabJoint(c.JointA, c.RiseA, c.LimitA, y - c.Down)) / c.SpanA;
            b = (c.B - SlabJoint(c.JointB, c.RiseB, c.LimitB, y - c.Down)) / c.SpanB;
            face = c.Face + c.Lean * (y - c.Mid);
        }

        static float SlabSolid(ref SlabCut c, float y, float a, float b, float face)
        {
            float chip = c.Chip == 0f ? 0f : Math.Max(0f, 1f - c.ChipU * Math.Max(0f, ((c.Corner & 1) == 0 ? -a : -b) - SlabLapM) - c.ChipY * Math.Max(0f, c.Corner > 1 ? c.Up - y : y - c.Down));
            float wear = Math.Max(0f, c.Chip * chip);
            if (c.Top > 0f) wear = Math.Max(wear, CutWear(c.Top, Math.Max(0f, c.Up - y)));
            if (c.EndA > 0f) wear = Math.Max(wear, CutWear(c.EndA, Math.Max(0f, -a - SlabLapM)));
            if (c.EndB > 0f) wear = Math.Max(wear, CutWear(c.EndB, Math.Max(0f, -b - SlabLapM)));
            face += wear + Math.Min(0f, c.Chip * chip);
            return Math.Max((c.Q - face) / (chip > 0f ? c.SpanChip : 1f), Math.Max(Math.Max(a, b), 0.5f * (a + b + SlabGapM)));
        }

        public bool SlabReach(ref SlabCut c, float y, out float dist) => SlabReach(ref c, y, float.MaxValue, out dist);

        internal bool SlabReach(ref SlabCut c, float y, float care, out float dist)
        {
            dist = R;
            float bound = Math.Max(c.Front, c.Floor - y);
            if (bound >= HoleSpan) return false;
            y -= c.Dip;
            float share = 255f * (y - S) / H;
            if (!(share >= c.From && share < c.To)) SlabBed(ref c, share);
            float s = HoleSpan;
            if (!c.Shut)
            {
                SlabPlanes(ref c, y, out float a, out float b, out float face);
                if ((Math.Max(a, b) < HoleSpan && c.Q < face + HoleSpan + SlabRoundM + Math.Max(0f, c.Chip)) || (c.OpenUp && c.Up - y < HoleSpan) || (c.OpenDown && y - c.Down < HoleSpan))
                {
                    s = SlabSolid(ref c, y, a, b, face);
                    bool air = s < 0f;
                    float near = Math.Abs(s);
                    if (c.HasUp && c.Up - y < near && c.OpenUp != air) near = c.Up - y;
                    if (c.HasDown && y - c.Down < near && c.OpenDown != air) near = y - c.Down;
                    s = air ? -near : near;
                }
            }
            if (c.HasUp && c.Up - y < Math.Min(s, care)) s = Math.Min(s, SlabBeside(c, c.Bed + 1, c.Up, c.Up - y));
            if (c.HasDown && y - c.Down < Math.Min(s, care)) s = Math.Min(s, SlabBeside(c, c.Bed - 1, c.Down, y - c.Down));
            s = Math.Max(s, bound);
            dist = s + R - HoleSpan;
            return dist < R;
        }

        float SlabBeside(SlabCut c, int k, float y, float gap)
        {
            SlabBed(ref c, k, false);
            if (c.Shut) return HoleSpan;
            SlabPlanes(ref c, y, out float a, out float b, out float face);
            float s = SlabSolid(ref c, y, a, b, face);
            return s > 0f ? (float)Math.Sqrt(s * s + gap * gap) : gap;
        }

        public float SlabGround(float x, float z, float h)
        {
            var c = SlabAt(x, z);
            float lo = h - SlabSkinM;
            if (!c.Ok || !Open(ref c, lo) && !Open(ref c, lo = h - SlabProbeM)) return h;
            float hi = lo, low = SlabFloor(c.Q, c.T);
            while (lo > low && Open(ref c, lo)) { hi = lo; lo -= SlabProbeM; }
            for (int k = 0; k < 4; k++)
            {
                float mid = 0.5f * (lo + hi);
                if (Open(ref c, mid)) hi = mid; else lo = mid;
            }
            return lo;
        }

        bool Open(ref SlabCut c, float y) => SlabReach(ref c, y, out float dist) && dist < R - HoleSpan;
    }

    public static class RockSlabs
    {
        public const float WallDropM = 30f, MostDropM = 300f, FootJumpM = 40f, NodeDropM = 25f, LineShare = 0.7f, KeepSlope = 1.6f, ClearM = 14f, FootDropM = 200f, TierGapM = 10f, NearM = 150f, SeenM = 24f, MinLineM = 16f, MaxLineM = 480f, FootSlope = 0.8f, FootStepM = 2f, OutMaxM = 46f, BendM = 5f, ChamferM = 14f;
        public const float WidthLoM = 6f, WidthHiM = 30f, SlabWideM = 64f, ThinM = 3f, SliverM = 2f, SliverStepM = 0.5f, JointRise = 0.8f, WideShare = 1.1f, WeakRockCost = 4f, ThickM = 40f, MergeM = 46f, WetFootM = 1.2f, WetRiseM = 3f, WetNearM = 24f, WetHeapM = 1.5f, TouchM = 2f, WetNotchM = 3f, DryNotchM = 2f, HeapMaxM = 14f, RadiusM = 2f, RimSlackM = 2f, RimReachM = 40f, EndM = 4f, ShelterM = 24f, LeanShare = 1.5f, OpenM = 60f, LidM = 2f, OffM = 30f, SwingM = 9f, FreeM = 2f;
        public const float ZoneGapLoM = 35f, ZoneGapHiM = 110f, ZoneHalfLoM = 9f, ZoneHalfHiM = 30f, ZoneCalm = 0.2f, WedgeFrom = 0.6f, WedgeHalfLoM = 13f, WedgeHalfHiM = 32f, WedgeLoM = 7f, WedgeHiM = 20f, WedgeTip = 0.3f, WedgeRiseM = 45f, WedgeLean = 0.3f, CrackEndM = 3f, CrackMostM = 13f, CrackBendM = 2f, CrackZoneLoM = 35f, CrackZoneHiM = 100f, CrackJogM = 9f, CrackJogShare = 0.6f, CrackOwnM = 2.5f, KeepShare = 0.45f, HeldShare = 0.7f, CornerShare = 0.6f, CornerPush = 0.55f, CornerBreak = 0.55f, UndercutCorner = 1.3f, SeatEveryM = 85f, SeatHalfLoM = 12f, SeatHalfHiM = 30f, SeatLoM = 11f, SeatHiM = 20f, CantileverM = 4f, SpacingStepM = 4f, MergeBeds = 2.2f, SoftWear = 0.25f, FlatTurn = 1e-4f, BedSpacing = 1.2f, BreakShare = 0.6f, LooseM = 1.5f, PartShare = 0.4f, ConjugateShare = 0.3f, SpallShare = 0.7f, SpallM = 1.5f, FaceLeanShare = 0.5f, TiltMost = 0.5f;
        public const int Rounds = 6, WedgeRound = 2, SeatRound = 1, TraceSteps = 150, OtherRock = 3, SpacingSteps = 5, LoopSteps = 8;

        public sealed class Raised
        {
            internal object Keep;
            internal List<FeatureEdit> Forms;
        }

        public static Raised Place(GeneratedWorld w, TerrainDetail detail, RockMass mass, List<FeatureEdit> list)
        {
            if (w.Sea == null || w.Water == null) return null;
            var walls = Walls(w, detail, mass, list);
            var made = new Built[walls.Count];
            ulong root = Rng.Stream(w.Config.Seed, "rock-slabs").NextU64();
            var sets = new Joints(w.Config.Seed);
            Workers.For(0, made.Length, k => made[k] = Add(w, detail, mass, sets, walls[k], new Rng(Rng.Mix(root + (ulong)walls[k].Cell))));
            var forms = list.FindAll(e => Landforms.Of(e.Shape));
            var slots = list.FindAll(e => e.Shape == FeatureEdit.SlotCanyon);
            var caves = list.FindAll(e => e.CaveCarve);
            var held = list.FindAll(e => e.Shape == FeatureEdit.Overhang && Features.Overlaps(e, caves, 0));
            var keep = new List<Built>();
            foreach (var m in made)
                if (m != null && !m.Made.Exists(s => forms.Exists(f => s.SlabMeets(f)) || caves.Exists(c => s.SlabMeets(c))) && !held.Exists(h => Features.Overlaps(h, m.Made, 0)) && !SlotCanyons.Crosses(slots, m.Made)) keep.Add(m);
            Meet(keep);
            var all = new List<FeatureEdit>();
            foreach (var m in keep) all.AddRange(m.Made);
            list.RemoveAll(e => e.Shape == FeatureEdit.Overhang && Features.Overlaps(e, all, 0));
            list.AddRange(all);
            return new Raised { Keep = keep, Forms = forms };
        }

        public static FeatureEdit[] Support(GeneratedWorld w, TerrainDetail detail, Raised raised, FeatureEdit[] terrain, Func<FeatureEdit, bool> gone)
        {
            if (raised == null || !(raised.Keep is List<Built> keep) || keep.Count == 0) return terrain;
            var slabs = new List<int>();
            for (int i = 0; i < terrain.Length; i++) if (terrain[i].Shape == FeatureEdit.Slabs) slabs.Add(i);
            int total = 0;
            foreach (var m in keep) total += m.Made.Count;
            if (total != slabs.Count) throw new InvalidOperationException("slab edits changed between placement and support");
            var live = new List<Built>();
            var stacks = new Dictionary<Stack, Stack>();
            var joints = new Dictionary<List<Joint>, List<Joint>>();
            var wall = new int[terrain.Length];
            var drop = new bool[terrain.Length];
            int at = 0;
            foreach (var m in keep)
            {
                var made = new List<FeatureEdit>();
                var owner = new List<int>();
                for (int q = 0; q < m.Made.Count; q++, at++)
                {
                    int i = slabs[at];
                    wall[i] = live.Count;
                    if (gone(terrain[i])) { drop[i] = true; continue; }
                    made.Add(terrain[i]);
                    owner.Add(m.Owner[q]);
                }
                if (made.Count == 0) { for (int q = at - m.Made.Count; q < at; q++) wall[slabs[q]] = -1; continue; }
                if (!stacks.TryGetValue(m.Stack, out var own)) stacks[m.Stack] = own = m.Stack.Fresh();
                if (!joints.TryGetValue(m.Joints, out var path)) joints[m.Joints] = path = new List<Joint>(m.Joints);
                live.Add(new Built { Made = made, Owner = owner, Joints = path, Stack = own, Px = m.Px, Pz = m.Pz, Level = m.Level, Whole = made.Count == m.Made.Count, ShutNear = m.ShutNear, ShutFar = m.ShutFar });
            }
            var bricks = Settle(w, detail, live, raised.Forms, gone);
            var fresh = new List<FeatureEdit>(bricks);
            foreach (var m in live) if (m.Moved) fresh.AddRange(m.Made);
            var list = new List<FeatureEdit>(terrain.Length + bricks.Count);
            var done = new bool[live.Count];
            for (int i = 0; i < terrain.Length; i++)
            {
                var e = terrain[i];
                if (e.Shape == FeatureEdit.Overhang && Features.Overlaps(e, fresh, 0)) continue;
                if (e.Shape != FeatureEdit.Slabs) { list.Add(e); continue; }
                int b = wall[i];
                if (b < 0 || done[b]) continue;
                done[b] = true;
                list.AddRange(live[b].Made);
            }
            list.AddRange(bricks);
            return list.ToArray();
        }

        sealed class Wall
        {
            public float[] X, Z;
            public int Cell;
        }

        static float Spacing(GeneratedWorld w, TerrainDetail detail, RockMass mass, Wall face)
        {
            int k = face.X.Length / 2, cell = CellAt(w, face.X[k], face.Z[k]);
            float y = detail.Sample(face.X[k], face.Z[k]), sum = 0f;
            for (int q = -SpacingSteps; q <= SpacingSteps; q++) sum += w.Materials.RockMaterial(mass.RockAt(cell, y + q * SpacingStepM)).JointM;
            return sum / (2 * SpacingSteps + 1) * Wide(mass, cell);
        }

        static float Wide(RockMass mass, int cell) => (float)FMath.Exp(WideShare * mass.Jointing(cell));

        static float Slope(TerrainDetail d, float x, float z, float r, out float gx, out float gz)
        {
            gx = (d.Sample(x + r, z) - d.Sample(x - r, z)) / (2f * r);
            gz = (d.Sample(x, z + r) - d.Sample(x, z - r)) / (2f * r);
            return (float)Math.Sqrt(gx * gx + gz * gz);
        }

        static int CellAt(GeneratedWorld w, float x, float z)
        {
            int n = w.Config.Size, i = (int)Math.Round(x / w.Config.CellMeters), j = (int)Math.Round(z / w.Config.CellMeters);
            return i >= 0 && j >= 0 && i < n && j < n ? j * n + i : -1;
        }

        static bool Wet(GeneratedWorld w, float x, float z, float hx, float hz, float run, ref float foot)
        {
            bool wet = false;
            for (float far = run; far <= run + WetNearM; far += 0.5f * WetNearM)
            {
                int i = CellAt(w, x + far * hx, z + far * hz);
                if (i < 0 || !w.Sea[i] && w.Water.Lake(i) < 0 && !w.Water.River(i)) continue;
                float level = w.Water.Surface(i, w.Sea[i], w.HeightOf(i));
                if (level < foot - WetRiseM) continue;
                foot = Math.Max(foot, level + WetFootM);
                wet = true;
            }
            foot = Math.Max(foot, WetFootM);
            return wet;
        }

        static void Foot(TerrainDetail d, float x, float z, float hx, float hz, out float run, out float foot)
        {
            run = 0f;
            foot = d.Sample(x, z);
            float start = foot;
            for (float s = FootStepM; s <= OutMaxM; s += FootStepM)
            {
                float y = d.Sample(x + s * hx, z + s * hz), far = d.Sample(x + (s + 3f * FootStepM) * hx, z + (s + 3f * FootStepM) * hz);
                run = s;
                foot = y;
                if (start - y > FootDropM) return;
                if (s >= 3f * FootStepM && y - far < FootSlope * 3f * FootStepM) return;
            }
        }

        static float Rim(TerrainDetail d, float x, float z, float hx, float hz, float reach)
        {
            float top = d.Sample(x, z);
            for (float s = FootStepM; s <= reach; s += FootStepM) top = Math.Max(top, d.Sample(x - s * hx, z - s * hz));
            return top;
        }

        struct Node
        {
            public float X, Z, Hx, Hz, Out, Foot, Rim;
            public byte Rock;
            public bool Good;

            public bool Meets(in Node o)
            {
                float dx = o.X - X, dz = o.Z - Z, reach = 2f * (OutMaxM + FeatureEdit.SlabDeepM);
                if (dx * dx + dz * dz > reach * reach || o.Foot - Rim > TierGapM || Foot - o.Rim > TierGapM) return false;
                for (int a = 0; a <= 4; a++)
                    for (int b = 0; b <= 4; b++)
                    {
                        float u = Lerp(-FeatureEdit.SlabDeepM, Out, 0.25f * a), v = Lerp(-FeatureEdit.SlabDeepM, o.Out, 0.25f * b), x = dx + v * o.Hx - u * Hx, z = dz + v * o.Hz - u * Hz;
                        if (x * x + z * z < ClearM * ClearM) return true;
                    }
                return false;
            }
        }

        static List<Wall> Walls(GeneratedWorld w, TerrainDetail detail, RockMass mass, List<FeatureEdit> taken)
        {
            int n = w.Config.Size, m = Features.EdgeCells + (int)Math.Ceiling(OutMaxM / w.Config.CellMeters) + 1, reach = (int)Math.Ceiling(OutMaxM / w.Config.CellMeters);
            float cm = w.Config.CellMeters;
            var rows = new List<(float Drop, int Cell)>[n];
            Workers.For(m, n - m, y =>
            {
                rows[y] = new List<(float, int)>();
                for (int x = m; x < n - m; x++)
                {
                    int i = y * n + x;
                    float gx = (w.Height[i + 1] - w.Height[i - 1]) / (2f * cm), gz = (w.Height[i + n] - w.Height[i - n]) / (2f * cm), g = (float)Math.Sqrt(gx * gx + gz * gz);
                    if (g < KeepSlope || !Features.Dry(w, i)) continue;
                    int ox = (int)Math.Round(x - reach * gx / g), oz = (int)Math.Round(y - reach * gz / g), rx = (int)Math.Round(x + 2f * gx / g), rz = (int)Math.Round(y + 2f * gz / g);
                    float drop = w.Height[rz * n + rx] - Math.Max(0f, w.Height[oz * n + ox]);
                    if (drop >= WallDropM) rows[y].Add((drop, i));
                }
            });
            var seeds = new List<(float Drop, int Cell)>();
            for (int y = m; y < n - m; y++) seeds.AddRange(rows[y]);
            seeds.Sort((a, b) => a.Drop != b.Drop ? b.Drop.CompareTo(a.Drop) : a.Cell.CompareTo(b.Cell));
            var busy = new Dictionary<int, (float Lo, float Hi)>();
            foreach (var e in taken)
            {
                if (e.Shape == FeatureEdit.Overhang) continue;
                int x0 = Math.Max(0, (int)((e.MinX - ClearM) / cm)), x1 = Math.Min(n - 1, (int)((e.MaxX + ClearM) / cm) + 1), z0 = Math.Max(0, (int)((e.MinZ - ClearM) / cm)), z1 = Math.Min(n - 1, (int)((e.MaxZ + ClearM) / cm) + 1);
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                        busy[z * n + x] = busy.TryGetValue(z * n + x, out var v) ? (Math.Min(v.Lo, e.MinY), Math.Max(v.Hi, e.MaxY)) : (e.MinY, e.MaxY);
            }
            var seen = new bool[n * n];
            var near = new Dictionary<(int, int), List<Node>>();
            var walls = new List<Wall>();
            foreach (var s in seeds)
                if (!seen[s.Cell]) Trace(w, detail, mass, s.Cell, busy, seen, near, walls);
            return walls;
        }

        static Node At(GeneratedWorld w, TerrainDetail detail, RockMass mass, float x, float z, Dictionary<int, (float Lo, float Hi)> busy, Dictionary<(int, int), List<Node>> near)
        {
            var p = new Node { X = x, Z = z };
            int cell = CellAt(w, x, z);
            if (cell < 0 || Slope(detail, x, z, w.Config.CellMeters, out float sx, out float sz) is var sl && sl <= 0f) return p;
            p.Hx = -sx / sl;
            p.Hz = -sz / sl;
            Foot(detail, x, z, p.Hx, p.Hz, out p.Out, out p.Foot);
            Wet(w, x, z, p.Hx, p.Hz, p.Out, ref p.Foot);
            p.Rim = Rim(detail, x, z, p.Hx, p.Hz, FeatureEdit.SlabDeepM + RadiusM);
            p.Rock = mass.KindAt(cell, 0.5f * (p.Foot + p.Rim));
            if (p.Rim - p.Foot < NodeDropM || p.Rim - p.Foot > MostDropM || w.Sketch?.Landmark != null && w.Sketch.Landmark[cell]) return p;
            float front = p.Out + HeapMaxM / FeatureEdit.SlabTalus;
            for (int a = 0; a <= 12; a++)
            {
                float far = Lerp(-RimReachM, front, a / 12f);
                int i = CellAt(w, x + far * p.Hx, z + far * p.Hz);
                if (i < 0 || busy.TryGetValue(i, out var v) && v.Lo < p.Rim + ThickM && v.Hi > p.Foot - ClearM) return p;
            }
            int gx = (int)(x / NearM), gz = (int)(z / NearM);
            for (int j = gz - 1; j <= gz + 1; j++)
                for (int i = gx - 1; i <= gx + 1; i++)
                    if (near.TryGetValue((i, j), out var list))
                        foreach (var o in list) if (p.Meets(o)) return p;
            p.Good = true;
            return p;
        }

        static void Trace(GeneratedWorld w, TerrainDetail detail, RockMass mass, int cell, Dictionary<int, (float Lo, float Hi)> busy, bool[] seen, Dictionary<(int, int), List<Node>> near, List<Wall> walls)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters, x = cell % n * cm, z = cell / n * cm;
            seen[cell] = true;
            if (Slope(detail, x, z, cm, out float gx, out float gz) is var g && g <= 0f) return;
            Foot(detail, x, z, -gx / g, -gz / g, out _, out float foot);
            float level = foot + LineShare * (Rim(detail, x, z, -gx / g, -gz / g, FeatureEdit.SlabDeepM + RadiusM) - foot);
            if (!Cliffs.OnContour(detail, level, ref x, ref z, gx / g, gz / g, KeepSlope)) return;
            bool Keep(int i) => Features.Dry(w, i);
            var back = Cliffs.Trace(w, detail, level, x, z, -1f, TraceSteps, KeepSlope, Keep);
            var on = Cliffs.Trace(w, detail, level, x, z, 1f, TraceSteps, KeepSlope, Keep);
            var line = new List<Node>();
            for (int k = back.Count - 2; k >= 0; k -= 2) line.Add(At(w, detail, mass, back[k], back[k + 1], busy, near));
            line.Add(At(w, detail, mass, x, z, busy, near));
            for (int k = 0; k < on.Count; k += 2) line.Add(At(w, detail, mass, on[k], on[k + 1], busy, near));
            int wide = (int)(SeenM / cm);
            foreach (var p in line)
            {
                int i = (int)Math.Round(p.X / cm), j = (int)Math.Round(p.Z / cm);
                for (int b = Math.Max(0, j - wide); b <= Math.Min(n - 1, j + wide); b++)
                    for (int a = Math.Max(0, i - wide); a <= Math.Min(n - 1, i + wide); a++) seen[b * n + a] = true;
            }
            for (int from = 0; from < line.Count;)
            {
                if (!line[from].Good) { from++; continue; }
                int to = from, other = 0;
                for (; to + 1 < line.Count && line[to + 1].Good; to++)
                {
                    Node last = line[to], next = line[to + 1], first = line[from];
                    if (Math.Abs(next.Foot - last.Foot) > FootJumpM || Math.Abs(next.Foot - first.Foot) > FootJumpM || (to - from) * Cliffs.StepM >= MaxLineM) break;
                    other = next.Rock == first.Rock ? 0 : other + 1;
                    if (other >= OtherRock) { to -= other - 1; break; }
                    bool loop = false;
                    for (int k = from; k < to - LoopSteps && !loop; k++) loop = next.Meets(line[k]);
                    if (loop) break;
                }
                if ((to - from) * Cliffs.StepM >= MinLineM)
                {
                    var wall = new Wall { X = new float[to - from + 1], Z = new float[to - from + 1], Cell = CellAt(w, line[from].X, line[from].Z) };
                    for (int k = from; k <= to; k++) { wall.X[k - from] = line[k].X; wall.Z[k - from] = line[k].Z; }
                    walls.Add(wall);
                    for (int k = from; k <= to; k++)
                    {
                        var key = ((int)(line[k].X / NearM), (int)(line[k].Z / NearM));
                        if (!near.TryGetValue(key, out var list)) near[key] = list = new List<Node>();
                        list.Add(line[k]);
                    }
                    for (int k = to + 1; k < line.Count; k++)
                    {
                        var p = line[k];
                        for (int q = from; q <= to && p.Good && k - q > LoopSteps; q++) if (p.Meets(line[q])) p.Good = false;
                        line[k] = p;
                    }
                }
                from = Math.Max(from + 1, to);
            }
        }

        static void Straighten(Wall f, int a, int b, List<int> keep)
        {
            float ex = f.X[b] - f.X[a], ez = f.Z[b] - f.Z[a], len = (float)Math.Sqrt(ex * ex + ez * ez) + 1e-6f, most = BendM;
            int at = -1;
            for (int k = a + 1; k < b; k++)
            {
                float off = Math.Abs((f.Z[k] - f.Z[a]) * ex - (f.X[k] - f.X[a]) * ez) / len;
                if (off > most) { most = off; at = k; }
            }
            if (at < 0) { keep.Add(b); return; }
            Straighten(f, a, at, keep);
            Straighten(f, at, b, keep);
        }

        struct Joint { public float X, Z, Hx, Hz, Mitre, Foot, Out, Heap, Along, Dip, Strike, Tilt; public bool Wet; }

        static float Width(float joint, ref Rng r)
        {
            float u = r.NextFloat();
            return Math.Max(WidthLoM, Math.Min(WidthHiM, joint * (0.5f + 2f * u * u * u)));
        }

        static List<Joint> Joints(Wall f, float joint, ref Rng r)
        {
            var keep = new List<int> { 0 };
            Straighten(f, 0, f.X.Length - 1, keep);
            var cx = new List<float>();
            var cz = new List<float>();
            for (int k = 0; k < keep.Count; k++)
            {
                float x = f.X[keep[k]], z = f.Z[keep[k]];
                if (k == 0 || k == keep.Count - 1) { cx.Add(x); cz.Add(z); continue; }
                for (int side = -1; side <= 1; side += 2)
                {
                    float dx = f.X[keep[k + side]] - x, dz = f.Z[keep[k + side]] - z, len = (float)Math.Sqrt(dx * dx + dz * dz), cut = Math.Min(ChamferM, 0.33f * len) / len;
                    cx.Add(x + dx * cut);
                    cz.Add(z + dz * cut);
                }
            }
            var list = new List<Joint>();
            for (int k = 0; k + 1 < cx.Count; k++)
            {
                float dx = cx[k + 1] - cx[k], dz = cz[k + 1] - cz[k], len = (float)Math.Sqrt(dx * dx + dz * dz);
                for (float at = 0f; at < len - 0.5f * WidthLoM || at == 0f; at += Width(joint, ref r)) list.Add(new Joint { X = cx[k] + dx * at / len, Z = cz[k] + dz * at / len });
            }
            list.Add(new Joint { X = cx[cx.Count - 1], Z = cz[cz.Count - 1] });
            for (int k = 0; k < list.Count; k++)
            {
                Joint a = list[Math.Max(0, k - 1)], b = list[k], c = list[Math.Min(list.Count - 1, k + 1)];
                if (k == 0) { a.X = b.X + b.X - c.X; a.Z = b.Z + b.Z - c.Z; }
                if (k == list.Count - 1) { c.X = b.X + b.X - a.X; c.Z = b.Z + b.Z - a.Z; }
                float ax = b.X - a.X, az = b.Z - a.Z, bx = c.X - b.X, bz = c.Z - b.Z, al = (float)Math.Sqrt(ax * ax + az * az), bl = (float)Math.Sqrt(bx * bx + bz * bz);
                ax /= al; az /= al; bx /= bl; bz /= bl;
                float den = Math.Max(0.5f, 1f + ax * bx + az * bz);
                float turn = (ax * bz - az * bx) / den;
                b.Mitre = Math.Abs(turn) < FlatTurn ? 0f : Math.Max(-FeatureEdit.SlabMaxMitre, Math.Min(FeatureEdit.SlabMaxMitre, turn));
                b.Hx = (az + bz) / den;
                b.Hz = -(ax + bx) / den;
                list[k] = b;
            }
            return list;
        }

        sealed class Block { public int From, To, Low, High, Last; public bool Cut; public float Back, Strength, Thick, Wide, Yaw, Lean, Firm, Mid, Level, Rise;

            public Block Piece(Stack s, int from, int to, int low, int high)
            {
                var k = (Block)MemberwiseClone();
                k.Take(s, from, to, low, high);
                return k;
            }

            public void Take(Stack s, int from, int to, int low, int high)
            {
                From = from;
                To = to;
                Low = low;
                High = high;
                Wide = s.Along[to - 1] + s.Len[to - 1] - s.Along[from];
                Thick = s.Bed[high - 1] - s.Lo(low);
                for (int c = from; c < to; c++)
                    for (int b = low; b < high; b++) s.At[c, b] = this;
            }

            public void Set(Stack s, float back, int round)
            {
                Back = back;
                Mid = s.Along[From] + 0.5f * Wide;
                Level = s.Lo(Low) + 0.5f * Thick;
                Last = round;
                Cut = true;
                for (int c = From; c < To; c++)
                    for (int b = Low; b < High; b++) s.Chips[c, b] = default;
            }
        }

        struct Chip { public int Corner, Leg, Depth; public bool Left; }

        sealed class Stack
        {
            public Stack Fresh()
            {
                var k = (Stack)MemberwiseClone();
                k.Fallen = (float[])Fallen.Clone();
                return k;
            }

            public Block[,] At;
            public float[,] Skin, Reach, Trim, Part, Ground;
            public float[] Notch, Limit, Deep, Inset, Act, Fallen, Along, Len, Bed, Turn;
            public float Lean;
            public float[,,] Edge;
            public Chip[,] Chips;
            public int[] From, To;
            public float Bottom, Tall, Loose;
            public int Cols, Beds;

            public float EdgeAt(int k, int b, float h)
            {
                while (b > 0 && h < Lo(b)) b--;
                while (b < Beds - 1 && h > Bed[b]) b++;
                return Edge[k, b, 0] + (Edge[k, b, 1] - Edge[k, b, 0]) * (h - Lo(b)) / Math.Max(0.01f, Bed[b] - Lo(b));
            }

            public int Nibble(int k, int b, float lo, float hi, int end)
            {
                float e0 = EdgeAt(k, b, lo), e1 = EdgeAt(k, b, hi), mid = 0.5f * (e0 + e1), half = 0.5f * JointRise * (hi - lo);
                return Math.Max(-7, Math.Min(7, (int)Math.Round(7f * Math.Max(mid - half, Math.Min(mid + half, end == 0 ? e0 : e1)) / Limit[k])));
            }

            public int Nibble(int k, int b, int end)
            {
                float mid = 0.5f * (Edge[k, b, 0] + Edge[k, b, 1]), half = 0.5f * JointRise * (Bed[b] - Lo(b));
                return (int)Math.Round(7f * Math.Max(mid - half, Math.Min(mid + half, Edge[k, b, end])) / Limit[k]);
            }

            public void Push(int k, int b, int end, float by)
            {
                float at = Math.Max(-Limit[k], Math.Min(Limit[k], Edge[k, b, end] + by));
                if (k > 0) at = Math.Max(at, Edge[k - 1, b, end] - (1f - KeepShare) * Len[k - 1]);
                if (k < Cols) at = Math.Min(at, Edge[k + 1, b, end] + (1f - KeepShare) * Len[k]);
                Edge[k, b, end] = Math.Max(-Limit[k], Math.Min(Limit[k], at));
            }

            public float Face(int c, int b, float u) => At[c, b].Cut || Trim[c, b] != 0f ? Face(c, b) + At[c, b].Yaw * FeatureEdit.SlabYaw * (u - Along[c] - 0.5f * Len[c]) : Skin[c, b];

            public Chip Chipped(int c, int b)
            {
                var chip = Chips[c, b];
                if (chip.Depth == 0) return chip;
                int n = (chip.Corner & 1) == 0 ? c - 1 : c + 1, v = chip.Corner > 1 ? b + 1 : b - 1;
                if (n < 0 || n >= Cols || b < From[n] || b >= To[n] || v < From[c] || v >= To[c]) return default;
                float u = n < c ? Along[c] : Along[c] + Len[c], way = chip.Left ? -1f : 1f, own = Face(c, b, u), least = Math.Min(way * (Face(n, b, u) - own), way * (Face(c, v, u) - own));
                chip.Depth = Math.Min(chip.Depth, (int)(least / FeatureEdit.SlabChipM));
                return chip.Depth > 0 ? chip : default;
            }

            float Crack(List<Joint> j, int k, int b, int end, float q)
                => Math.Max(-Limit[k], Math.Min(Limit[k], Limit[k] / 7f * Nibble(k, b, end) + j[k].Strike * q));

            public float Joint(List<Joint> j, int k, int b, float q) => (k < Cols ? Along[k] : Along[k - 1] + Len[k - 1]) + 0.5f * (Crack(j, k, b, 0, q) + Crack(j, k, b, 1, q));

            public float Width(List<Joint> j, int c, int b, float q)
                => Len[c] - (j[c].Mitre + j[c + 1].Mitre) * q + Math.Min(Crack(j, c + 1, b, 0, q) - Crack(j, c, b, 0, q), Crack(j, c + 1, b, 1, q) - Crack(j, c, b, 1, q));

            public float Lo(int b) => b > 0 ? Bed[b - 1] : Bottom;
            public float Level(int b) => 0.5f * (Lo(b) + Bed[b]);
            public float Cut(int c, int b, float u) => Skin[c, b] + At[c, b].Back + At[c, b].Yaw * FeatureEdit.SlabYaw * (u - At[c, b].Mid) + At[c, b].Lean * FeatureEdit.SlabLean * (Level(b) - At[c, b].Level);
            public float Back(int c, int b) => At[c, b].Cut ? Math.Max(Skin[c, b], Cut(c, b, Along[c] + 0.5f * Len[c])) : Skin[c, b];
            public float Half(int c) => 0.5f * Len[c] + Math.Max(Limit[c], Limit[c + 1]);
            public bool Carves(int c, int b) => (At[c, b].Cut || Trim[c, b] != 0f) && Face(c, b) > Math.Max(Reach[c, b], -FeatureEdit.SlabFrontM);
            public float Face(int c, int b) => Math.Max(-FeatureEdit.SlabFrontM, Math.Min(FeatureEdit.SlabDeepM, Math.Min(Deep[c] - FeatureEdit.SlabYaw * Math.Abs(At[c, b].Yaw) * Half(c), Trim[c, b] == 0f ? Cut(c, b, Along[c] + 0.5f * Len[c]) : Back(c, b)) + Trim[c, b]));
        }

        sealed class Built
        {
            public List<FeatureEdit> Made;
            public List<int> Owner;
            public List<Joint> Joints;
            public Stack Stack;
            public float Px, Pz, Level;
            public bool Whole, Moved, ShutNear, ShutFar;
        }

        static Built Add(GeneratedWorld w, TerrainDetail detail, RockMass mass, Joints sets, Wall face, Rng r)
        {
            var joints = Joints(face, Spacing(w, detail, mass, face), ref r);
            int n = w.Config.Size, cols = joints.Count - 1;
            float cm = w.Config.CellMeters;
            for (int k = 0; k <= cols; k++)
            {
                var j = joints[k];
                float l = (float)Math.Sqrt(j.Hx * j.Hx + j.Hz * j.Hz);
                if (!(l > 0f)) return null;
                Foot(detail, j.X, j.Z, j.Hx / l, j.Hz / l, out j.Out, out j.Foot);
                if (k > 0) j.Along = joints[k - 1].Along + Length(joints, k - 1);
                j.Wet = Wet(w, j.X, j.Z, j.Hx / l, j.Hz / l, j.Out, ref j.Foot);
                joints[k] = j;
            }
            var cell = new int[cols];
            var rim = new float[cols];
            var low = new float[cols];
            var deep = new float[cols];
            var inset = new float[cols];
            float bottom = float.MaxValue, top = float.MinValue;
            for (int c = 0; c < cols; c++)
            {
                Joint a = joints[c], b = joints[c + 1];
                float ex = b.X - a.X, ez = b.Z - a.Z, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = ex / len, uz = ez / len, x = 0.5f * (a.X + b.X), z = 0.5f * (a.Z + b.Z);
                cell[c] = Math.Max(0, Math.Min(n * n - 1, (int)Math.Round((z + 8f * ux) / cm) * n + (int)Math.Round((x - 8f * uz) / cm)));
                rim[c] = Math.Max(Rim(detail, x, z, uz, -ux, RimReachM), Math.Max(Rim(detail, a.X, a.Z, uz, -ux, RimReachM), Rim(detail, b.X, b.Z, uz, -ux, RimReachM))) + RimSlackM;
                low[c] = Math.Min(a.Foot, b.Foot);
                float close = a.Mitre + b.Mitre;
                deep[c] = close > 0f ? Math.Min(FeatureEdit.SlabDeepM, (len + 2f * FeatureEdit.SlabLapM) / close) : FeatureEdit.SlabDeepM;
                for (int k = 0; k < face.X.Length; k++)
                {
                    float px = face.X[k] - a.X, pz = face.Z[k] - a.Z, u = px * ux + pz * uz;
                    if (u >= 0f && u <= len) inset[c] = Math.Max(inset[c], pz * ux - px * uz);
                }
                inset[c] = Math.Min(inset[c], BendM);
            }
            for (int c = 0; c < cols; c++)
                if (rim[c] - low[c] < ThinM) return null;
            float first = mass.Offset(cell[cols / 2]), wx = joints[cols].X - joints[0].X, wz = joints[cols].Z - joints[0].Z, wide = (float)Math.Sqrt(wx * wx + wz * wz);
            wx /= wide;
            wz /= wide;
            sets.Body(mass.Blocks.Parent(mass.Block(cell[cols / 2])), out float ax, out float az, out float bx, out float bz, out float dipA, out float dipB);
            bool aFace = Math.Abs(ax * wx + az * wz) >= Math.Abs(bx * wx + bz * wz);
            float fx = aFace ? ax : bx, fz = aFace ? az : bz, gx = aFace ? bx : ax, gz = aFace ? bz : az, dipF = aFace ? dipA : dipB, dipE = aFace ? dipB : dipA;
            for (int k = 0; k <= cols; k++)
            {
                var j = joints[k];
                float l = (float)Math.Sqrt(j.Hx * j.Hx + j.Hz * j.Hz), tx = -j.Hz / l, tz = j.Hx / l, en = Math.Max(1e-3f, Math.Abs(gz * tx - gx * tz)), et = (gx * tx + gz * tz) * Math.Sign(gz * tx - gx * tz);
                j.Strike = FeatureEdit.SlabStrikeOf(FeatureEdit.SlabStrikeCode(et / en));
                j.Tilt = Math.Max(-TiltMost, Math.Min(TiltMost, dipE / en));
                joints[k] = j;
            }
            double su = 0, sd = 0, suu = 0, sud = 0;
            for (int c = 0; c < cols; c++)
            {
                double u = (0.5f * (joints[c].X + joints[c + 1].X) - joints[0].X) * wx + (0.5f * (joints[c].Z + joints[c + 1].Z) - joints[0].Z) * wz, d = first - mass.Offset(cell[c]);
                su += u;
                sd += d;
                suu += u * u;
                sud += u * d;
            }
            double spread = suu - su * su / cols, tilt = spread > 1 ? Math.Max(-RockMass.SheetTiltMax, Math.Min(RockMass.SheetTiltMax, (sud - su * sd / cols) / spread)) : 0;
            float px0 = (float)(tilt * wx), pz0 = (float)(tilt * wz), level = (float)((sd - tilt * su) / cols) - px0 * joints[0].X - pz0 * joints[0].Z;
            for (int k = 0; k <= cols; k++)
            {
                var j = joints[k];
                j.Dip = level + px0 * j.X + pz0 * j.Z;
                joints[k] = j;
            }
            for (int c = 0; c < cols; c++)
            {
                low[c] -= Math.Max(joints[c].Dip, joints[c + 1].Dip) + FeatureEdit.SlabWaveM;
                rim[c] -= Math.Min(joints[c].Dip, joints[c + 1].Dip) - FeatureEdit.SlabWaveM;
                bottom = Math.Min(bottom, low[c]);
                top = Math.Max(top, rim[c]);
            }
            float loose = Wide(mass, cell[cols / 2]);
            var beds = Beds(w, mass, cell[cols / 2], loose, bottom, top, ref r);
            var from = new int[cols];
            var to = new int[cols];
            float tall = Fit(w, mass, cell[cols / 2], beds, bottom, low, rim, from, to, ref r);
            var stack = new Stack { From = from, To = to, Tall = tall, Loose = loose, Notch = new float[cols], At = new Block[cols, beds.Count], Skin = new float[cols, beds.Count], Ground = new float[cols, (int)FeatureEdit.SlabDeepM + 2], Reach = new float[cols, beds.Count], Limit = new float[cols + 1], Deep = deep, Turn = new float[cols], Inset = inset, Act = Activity(joints, ref r), Fallen = new float[cols], Along = new float[cols], Len = new float[cols], Bed = beds.ToArray(), Edge = new float[cols + 1, beds.Count, 2], Chips = new Chip[cols, beds.Count], Bottom = bottom, Cols = cols, Beds = beds.Count };
            for (int c = 0; c < cols; c++)
            {
                stack.Along[c] = joints[c].Along;
                stack.Len[c] = Length(joints, c);
                Skin(detail, joints[c], joints[c + 1], c, stack);
                float ux = (joints[c + 1].X - joints[c].X) / stack.Len[c], uz = (joints[c + 1].Z - joints[c].Z) / stack.Len[c], fu = fx * ux + fz * uz;
                stack.Turn[c] = Math.Abs(fu) < 1e-3f ? 0f : Math.Max(-1f, Math.Min(1f, (fz * ux - fx * uz) / fu / FeatureEdit.SlabYaw));
            }
            float along = fx * wx + fz * wz;
            stack.Lean = Math.Abs(along) < 1e-3f ? 0f : FaceLeanShare * Math.Max(-1f, Math.Min(1f, dipF / along / FeatureEdit.SlabLean));
            var blocks = Blocks(w, mass, cell, joints, stack, ref r);
            Cracks(joints, stack, ref r);
            for (int c = 0; c < cols; c++) stack.Notch[c] = joints[c].Wet || joints[c + 1].Wet ? WetNotchM : DryNotchM;
            Fail(blocks, stack, ref r);
            Heaps(joints, stack);
            Slivers(joints, stack);
            Partings(stack, ref r);
            var owner = new List<int>();
            var made = Emit(joints, stack, px0, pz0, level, owner);
            return made.Count == 0 ? null : new Built { Made = made, Owner = owner, Joints = joints, Stack = stack, Px = px0, Pz = pz0, Level = level };
        }

        static List<FeatureEdit> Settle(GeneratedWorld w, TerrainDetail detail, List<Built> built, List<FeatureEdit> forms, Func<FeatureEdit, bool> gone)
        {
            var edits = new List<FeatureEdit>();
            var from = new List<(int B, int Q)>();
            for (int b = 0; b < built.Count; b++)
                for (int q = 0; q < built[b].Made.Count; q++) { edits.Add(built[b].Made[q]); from.Add((b, q)); }
            var groups = Clusters(edits);
            var teams = Teams(built, from, groups);
            Workers.For(0, teams.Count, t => Settle(w, detail, built, forms, gone, edits, from, groups, teams[t]));
            if (built.Exists(m => m.Moved))
            {
                edits.Clear();
                foreach (var m in built) edits.AddRange(m.Made);
                groups = Clusters(edits);
            }
            var found = new List<List<(int X, int Y, int Z)>>[groups.Count];
            Workers.For(0, groups.Count, g => found[g] = Pieces(w, detail, edits, groups[g], null, false));
            return Bricks(found);
        }

        static List<(List<int> Walls, List<int> Groups)> Teams(List<Built> built, List<(int B, int Q)> from, List<List<int>> groups)
        {
            var root = new int[built.Count];
            for (int b = 0; b < root.Length; b++) root[b] = b;
            int Find(int b) { while (root[b] != b) b = root[b] = root[root[b]]; return b; }
            void Link(int a, int b)
            {
                a = Find(a);
                b = Find(b);
                root[Math.Max(a, b)] = Math.Min(a, b);
            }
            var shared = new Dictionary<object, int>();
            for (int b = 0; b < built.Count; b++)
            {
                if (!shared.TryAdd(built[b].Stack, b)) Link(shared[built[b].Stack], b);
                if (!shared.TryAdd(built[b].Joints, b)) Link(shared[built[b].Joints], b);
            }
            foreach (var g in groups) foreach (int q in g) Link(from[g[0]].B, from[q].B);
            var teams = new List<(List<int> Walls, List<int> Groups)>();
            var slot = new int[built.Count];
            for (int b = 0; b < built.Count; b++)
            {
                int r = Find(b);
                if (r == b) { slot[b] = teams.Count; teams.Add((new List<int>(), new List<int>())); }
                teams[slot[r]].Walls.Add(b);
            }
            for (int g = 0; g < groups.Count; g++) teams[slot[Find(from[groups[g][0]].B)]].Groups.Add(g);
            return teams;
        }

        static void Settle(GeneratedWorld w, TerrainDetail detail, List<Built> built, List<FeatureEdit> forms, Func<FeatureEdit, bool> gone, List<FeatureEdit> edits, List<(int B, int Q)> from, List<List<int>> groups, (List<int> Walls, List<int> Groups) team)
        {
            var seen = new ConcurrentDictionary<(int, int, long), Tile>();
            var moved = new HashSet<int>();
            int pieces = 0, m3 = 0;
            foreach (int g in team.Groups)
                foreach (var piece in Pieces(w, detail, edits, groups[g], seen, false))
                {
                    pieces++;
                    m3 += piece.Count;
                    var foot = piece[0];
                    foreach (var v in piece) if (v.Y < foot.Y) foot = v;
                    int best = groups[g][0];
                    float near = float.MaxValue;
                    foreach (int q in groups[g])
                    {
                        var e = edits[q];
                        float mx = 0.5f * (e.Ax + e.Bx) - foot.X, mz = 0.5f * (e.Az + e.Bz) - foot.Z, m = mx * mx + mz * mz;
                        if (m < near) { near = m; best = q; }
                    }
                    var (bi, qi) = from[best];
                    var s = built[bi].Stack;
                    int c = built[bi].Owner[qi];
                    s.Fallen[c] += piece.Count / Math.Max(1f, s.Len[c]);
                    moved.Add(bi);
                }
            Count(w, pieces, m3);
            bool any = false;
            foreach (int b in team.Walls)
            {
                if (!moved.Contains(b) || !built[b].Whole) continue;
                var m = built[b];
                Heaps(m.Joints, m.Stack);
                var owner = new List<int>();
                var again = Emit(m.Joints, m.Stack, m.Px, m.Pz, m.Level, owner);
                if (!again.Exists(e => gone(e) || forms.Exists(f => e.SlabMeets(f)))) { m.Made = again; m.Owner = owner; m.Moved = any = true; Shut(m); }
            }
            if (!any) return;
            var now = new List<FeatureEdit>();
            foreach (int b in team.Walls) now.AddRange(built[b].Made);
            foreach (var g in Clusters(now)) Pieces(w, detail, now, g, seen, true);
        }

        static void Meet(List<Built> keep)
        {
            var ends = new Dictionary<(float, float), (int Wall, bool Far)>();
            for (int b = 0; b < keep.Count; b++)
                for (int end = 0; end < 2; end++)
                {
                    var j = keep[b].Joints[end == 0 ? 0 : keep[b].Stack.Cols];
                    if (ends.TryGetValue((j.X, j.Z), out var o) && o.Wall != b) { Mark(keep[o.Wall], o.Far); Mark(keep[b], end == 1); }
                    else ends[(j.X, j.Z)] = (b, end == 1);
                }
            foreach (var m in keep) Shut(m);

            static void Mark(Built m, bool far)
            {
                if (far) m.ShutFar = true;
                else m.ShutNear = true;
            }
        }

        static void Shut(Built m)
        {
            int last = m.Made.Count - 1;
            if (m.ShutNear && m.Owner[0] == 0) { var e = m.Made[0]; e.SetSlabLimits(0f, e.SlabLimit(true), e.SlabStrikeAt(false), e.SlabStrikeAt(true)); m.Made[0] = e; }
            if (m.ShutFar && m.Owner[last] == m.Stack.Cols - 1) { var e = m.Made[last]; e.SetSlabLimits(e.SlabLimit(false), 0f, e.SlabStrikeAt(false), e.SlabStrikeAt(true)); m.Made[last] = e; }
        }

        static List<List<(int X, int Y, int Z)>> Pieces(GeneratedWorld w, TerrainDetail detail, List<FeatureEdit> edits, List<int> group, ConcurrentDictionary<(int, int, long), Tile> seen, bool again)
        {
            if (w.SlabPieces == null) Interlocked.CompareExchange(ref w.SlabPieces, new ConcurrentDictionary<long, (FeatureEdit[], List<List<(int, int, int)>>)>(), null);
            var memo = w.SlabPieces;
            var wall = new FeatureEdit[group.Count];
            for (int q = 0; q < wall.Length; q++) wall[q] = edits[group[q]];
            long key = PieceKey(wall);
            if (memo.TryGetValue(key, out var hit) && Same(hit.Item1, wall)) return hit.Item2;
            var found = Fragments(detail, wall, Array.Empty<FeatureEdit>(), seen, again);
            memo[key] = (wall, found);
            return found;
        }

        static long PieceKey(FeatureEdit[] wall)
        {
            long h = wall.Length;
            foreach (var e in wall)
            {
                h = h * 1099511628211L ^ BitConverter.SingleToInt32Bits(e.MinX);
                h = h * 1099511628211L ^ BitConverter.SingleToInt32Bits(e.MinZ);
                h = h * 1099511628211L ^ BitConverter.SingleToInt32Bits(e.MaxX);
                h = h * 1099511628211L ^ BitConverter.SingleToInt32Bits(e.MaxZ);
                h = h * 1099511628211L ^ BitConverter.SingleToInt32Bits(e.Ay);
            }
            return h;
        }

        static bool Same(FeatureEdit[] a, FeatureEdit[] b)
        {
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (!a[i].Equals(b[i])) return false;
            return true;
        }

        static List<FeatureEdit> Bricks(List<List<(int X, int Y, int Z)>>[] found)
        {
            var bricks = new Dictionary<(int, int, int), FeatureEdit>();
            foreach (var g in found)
                foreach (var piece in g)
                    foreach (var v in piece)
                    {
                        var key = (FloorDiv(v.X), FloorDiv(v.Y), FloorDiv(v.Z));
                        if (!bricks.TryGetValue(key, out var e)) e = FeatureEdit.FallBrick(key.Item1 * FeatureEdit.FallSide, key.Item2 * FeatureEdit.FallSide, key.Item3 * FeatureEdit.FallSide);
                        e.SetFall(v.X - (int)e.Ax, v.Y - (int)e.Ay, v.Z - (int)e.Az);
                        bricks[key] = e;
                    }
            return new List<FeatureEdit>(bricks.Values);
        }

        public static List<List<int>> Clusters(IList<FeatureEdit> edits)
        {
            var order = new int[edits.Count];
            for (int i = 0; i < order.Length; i++) order[i] = i;
            Array.Sort(order, (a, b) => edits[a].MinX.CompareTo(edits[b].MinX) is int t && t != 0 ? t : a.CompareTo(b));
            var root = new int[edits.Count];
            for (int i = 0; i < root.Length; i++) root[i] = i;
            int Find(int a) { while (root[a] != a) a = root[a] = root[root[a]]; return a; }
            for (int a = 0; a < order.Length; a++)
            {
                var x = edits[order[a]];
                for (int b = a + 1; b < order.Length && edits[order[b]].MinX <= x.MaxX + TouchM; b++)
                {
                    var y = edits[order[b]];
                    if (y.MinZ <= x.MaxZ + TouchM && x.MinZ <= y.MaxZ + TouchM)
                    {
                        int ra = Find(order[a]), rb = Find(order[b]);
                        if (ra != rb) root[Math.Max(ra, rb)] = Math.Min(ra, rb);
                    }
                }
            }
            var groups = new List<List<int>>();
            var slot = new Dictionary<int, int>();
            for (int i = 0; i < edits.Count; i++)
            {
                int r = Find(i);
                if (!slot.TryGetValue(r, out int g)) { slot[r] = g = groups.Count; groups.Add(new List<int>()); }
                groups[g].Add(i);
            }
            return groups;
        }

        static int FloorDiv(int v) => (int)Math.Floor(v / (float)FeatureEdit.FallSide);

        static void Heaps(List<Joint> joints, Stack s)
        {
            for (int k = 0; k <= s.Cols; k++)
            {
                var j = joints[k];
                float area = 0.5f * (s.Fallen[Math.Max(0, k - 1)] + s.Fallen[Math.Min(s.Cols - 1, k)]);
                j.Heap = Math.Min(j.Wet ? WetHeapM : HeapMaxM, FeatureEdit.SlabHeap(area));
                joints[k] = j;
            }
        }

        static List<FeatureEdit> Emit(List<Joint> joints, Stack s, float px0, float pz0, float level, List<int> owner)
        {
            var made = new List<FeatureEdit>();
            owner.Clear();
            for (int c = 0; c < s.Cols; c++)
            {
                bool any = false;
                for (int b = s.From[c]; b < s.To[c]; b++) any |= s.Carves(c, b);
                if (!any) continue;
                made.Add(Column(joints, c, s, px0, pz0, level));
                owner.Add(c);
            }
            return made;
        }

        [System.Diagnostics.Conditional("STABBY_COUNTERS")]
        static void Count(GeneratedWorld w, int pieces, int m3)
        {
            System.Threading.Interlocked.Add(ref w.SlabFalls, pieces);
            System.Threading.Interlocked.Add(ref w.SlabFallM3, m3);
        }

        [ThreadStatic] static List<int> fragNear;
        [ThreadStatic] static float[] fragColumn;
        [ThreadStatic] static FeatureEdit.SlabCut[] fragCuts;

        sealed class Tile
        {
            public FeatureEdit[] Wall;
            public int[] Of;
            public int Wide, Deep;
            public float[] Ground;
            public int[] Low, Top, Count;
            public List<int> Runs;

            public bool Is(FeatureEdit[] of, int wide, int deep)
            {
                if (Wide != wide || Deep != deep || Of.Length != of.Length) return false;
                for (int q = 0; q < of.Length; q++) if (!Wall[Of[q]].Equals(of[q])) return false;
                return true;
            }
        }

        const float SureM = 1e-3f, CareM = 1e-2f, DeepM = 2f * RadiusM * FeatureEdit.Blend;

        static int Rock(in EditIds slabs, FeatureEdit.SlabCut[] cuts, float h, float x, int y, float z)
        {
            float d = Features.Level(h - y, 1f), care = d < DeepM ? float.MaxValue : CareM, low = float.MaxValue;
            for (int q = 0; q < slabs.N; q++)
            {
                ref var e = ref slabs.Items[slabs.Ids[slabs.Start + q]];
                if (!cuts[q].Ok || !e.SlabReach(ref cuts[q], y, care, out float dist)) continue;
                low = Math.Min(low, e.Hole(dist));
                if (low < -SureM) return -1;
            }
            if (low == float.MaxValue) return 1;
            float left = d < DeepM ? FeatureEdit.Cut(d, low, RadiusM * FeatureEdit.Blend) : low;
            return left > SureM ? 1 : left < -SureM ? -1 : 0;
        }

        public static List<List<(int X, int Y, int Z)>> Fragments(TerrainDetail detail, FeatureEdit[] wall, FeatureEdit[] falls) => Fragments(detail, wall, falls, null, false);

        static List<List<(int X, int Y, int Z)>> Fragments(TerrainDetail detail, FeatureEdit[] wall, FeatureEdit[] falls, ConcurrentDictionary<(int, int, long), Tile> seen, bool again)
        {
            var found = new List<List<(int X, int Y, int Z)>>();
            if (wall.Length == 0) return found;
            float fx0 = float.MaxValue, fz0 = float.MaxValue, fx1 = float.MinValue, fz1 = float.MinValue;
            foreach (var e in wall) { fx0 = Math.Min(fx0, e.MinX); fz0 = Math.Min(fz0, e.MinZ); fx1 = Math.Max(fx1, e.MaxX); fz1 = Math.Max(fz1, e.MaxZ); }
            int ax = (int)Math.Floor(fx0) - 1, az = (int)Math.Floor(fz0) - 1, sx = (int)Math.Ceiling(fx1) + 2 - ax, nz = (int)Math.Ceiling(fz1) + 2 - az, bx = (sx >> 4) + 1, bz = (nz >> 4) + 1;
            var src = wall;
            if (falls.Length > 0)
            {
                src = new FeatureEdit[wall.Length + falls.Length];
                wall.CopyTo(src, 0);
                falls.CopyTo(src, wall.Length);
            }
            var buckets = new List<int>[bx * bz];
            var fallen = new List<int>[bx * bz];
            void Bin(List<int>[] into, int q)
            {
                var e = src[q];
                for (int k = Math.Max(0, ((int)Math.Floor(e.MinZ) - az) >> 4); k <= Math.Min(bz - 1, ((int)Math.Ceiling(e.MaxZ) - az) >> 4); k++)
                    for (int i = Math.Max(0, ((int)Math.Floor(e.MinX) - ax) >> 4); i <= Math.Min(bx - 1, ((int)Math.Ceiling(e.MaxX) - ax) >> 4); i++)
                        (into[k * bx + i] ??= new List<int>()).Add(q);
            }
            for (int q = 0; q < wall.Length; q++) Bin(buckets, q);
            for (int q = wall.Length; q < src.Length; q++) Bin(fallen, q);
            var slot = new int[bx * bz];
            var tiles = new List<int>();
            for (int t = 0; t < slot.Length; t++)
            {
                slot[t] = buckets[t] == null ? -1 : tiles.Count;
                if (buckets[t] != null) tiles.Add(t);
            }
            int cols = tiles.Count << 8;
            var low = new int[cols];
            var top = new int[cols];
            var at = new int[cols + 1];
            var ground = new float[cols];
            var lists = new EditIds[cols];
            var tile = new Tile[tiles.Count];
            Workers.For(0, tiles.Count, s =>
            {
                int t = tiles[s], ti = (t % bx) << 4, tk = (t / bx) << 4;
                var near = fragNear ??= new List<int>();
                near.Clear();
                var mine = buckets[t].FindAll(q => src[q].SlabMaybe(ax + ti, az + tk, ax + ti + 15, az + tk + 15));
                if (seen != null)
                {
                    var of = new FeatureEdit[mine.Count];
                    for (int q = 0; q < of.Length; q++) of[q] = src[mine[q]];
                    int wide = Math.Min(16, sx - ti), deep = Math.Min(16, nz - tk);
                    var key = (ax + ti, az + tk, PieceKey(of));
                    if (seen.TryGetValue(key, out var old) && old.Is(of, wide, deep))
                    {
                        tile[s] = old;
                        Array.Copy(old.Ground, 0, ground, s << 8, 256);
                        Array.Copy(old.Low, 0, low, s << 8, 256);
                        Array.Copy(old.Top, 0, top, s << 8, 256);
                        for (int col = 0; col < 256; col++) if (old.Count[col] >= 0) lists[s << 8 | col].Items = src;
                        return;
                    }
                    if (!again) seen[key] = tile[s] = new Tile { Wall = src, Of = mine.ToArray(), Wide = wide, Deep = deep };
                }
                for (int col = s << 8; col < (s + 1) << 8; col++)
                {
                    int i = ti + (col & 15), k = tk + (col >> 4 & 15);
                    ground[col] = float.NaN;
                    if (i >= sx || k >= nz) continue;
                    float x = ax + i, z = az + k, lo = float.MaxValue, open = float.MinValue;
                    bool bare = false;
                    var wave = new FeatureEdit.SlabWave();
                    int from = near.Count;
                    foreach (int q in mine)
                    {
                        ref var e = ref src[q];
                        if (x < e.MinX || x > e.MaxX || z < e.MinZ || z > e.MaxZ) continue;
                        bool plan = e.SlabColumnIn(x, z, ref wave, out float l, out float o);
                        if (l == float.MaxValue) { if (plan) near.Add(q); continue; }
                        near.Add(q);
                        lo = Math.Min(lo, l);
                        if (o == float.MinValue) bare = true;
                        else open = Math.Max(open, o + 2f);
                    }
                    if (lo == float.MaxValue) { near.RemoveRange(from, near.Count - from); continue; }
                    float h = ground[col] = detail.Sample(x, z);
                    if (bare) open = Math.Max(open, h);
                    if (lo >= h) { near.RemoveRange(from, near.Count - from); continue; }
                    if (fallen[t] != null)
                        foreach (int q in fallen[t]) if (x >= src[q].MinX && x <= src[q].MaxX && z >= src[q].MinZ && z <= src[q].MaxZ) near.Add(q);
                    low[col] = (int)Math.Floor(lo);
                    top[col] = Math.Max(low[col], (int)Math.Ceiling(Math.Min(h, open)));
                    lists[col] = new EditIds { Items = src, Start = from, N = near.Count - from };
                }
                var ids = near.ToArray();
                for (int col = s << 8; col < (s + 1) << 8; col++) lists[col].Ids = ids;
            });
            int tall = 0;
            for (int col = 0; col < cols; col++) if (lists[col].Items != null) tall = Math.Max(tall, top[col] - low[col]);
            var made = new List<int>[tiles.Count];
            var count = new int[cols + 1];
            Workers.For(0, tiles.Count, s =>
            {
                int t = tiles[s], ti = (t % bx) << 4, tk = (t / bx) << 4;
                var own = tile[s];
                if (own?.Runs != null)
                {
                    made[s] = own.Runs;
                    for (int col = 0; col < 256; col++) count[(s << 8 | col) + 1] = Math.Max(0, own.Count[col]);
                    return;
                }
                if (fragColumn == null || fragColumn.Length < 5 * tall) fragColumn = new float[5 * tall];
                var d = fragColumn.AsSpan(0, tall);
                var hole = fragColumn.AsSpan(tall, tall);
                var floor = fragColumn.AsSpan(2 * tall, tall);
                var soft = fragColumn.AsSpan(3 * tall, tall);
                var sink = fragColumn.AsSpan(4 * tall, tall);
                var runs = made[s] = new List<int>();
                bool plain = fallen[t] == null;
                var cuts = fragCuts ??= new FeatureEdit.SlabCut[16];
                for (int col = s << 8; col < (s + 1) << 8; col++)
                {
                    int n = top[col] - low[col];
                    if (lists[col].Items == null || n <= 0) continue;
                    float h = ground[col];
                    float x = ax + ti + (col & 15), z = az + tk + (col >> 4 & 15);
                    if (plain)
                    {
                        if (cuts.Length < lists[col].N) cuts = fragCuts = new FeatureEdit.SlabCut[2 * lists[col].N];
                        var wave = new FeatureEdit.SlabWave();
                        for (int q = 0; q < lists[col].N; q++) cuts[q] = src[lists[col].Ids[lists[col].Start + q]].SlabAt(x, z, ref wave);
                        Fallbacks.Add(Fallbacks.EditChecks, lists[col].N);
                    }
                    else Features.EditColumn(lists[col], h, 1f, x, z, 1f, low[col], n, d, hole, floor, soft, sink);
                    int start = -1;
                    for (int q = 0; q <= n; q++)
                    {
                        bool rock = q < n && low[col] + q < h;
                        if (rock && plain)
                        {
                            int sure = Rock(lists[col], cuts, h, x, low[col] + q, z);
                            if (sure == 0) Features.EditColumn(lists[col], h, 1f, x, z, 1f, low[col] + q, 1, d, hole, floor, soft, sink);
                            rock = sure > 0 || sure == 0 && d[0] > 0;
                        }
                        else if (rock) rock = d[q] > 0;
                        if (rock && start < 0) start = low[col] + q;
                        else if (!rock && start >= 0) { runs.Add(start); runs.Add(low[col] + q); count[col + 1]++; start = -1; }
                    }
                }
                if (own == null) return;
                own.Ground = ground.AsSpan(s << 8, 256).ToArray();
                own.Low = low.AsSpan(s << 8, 256).ToArray();
                own.Top = top.AsSpan(s << 8, 256).ToArray();
                own.Count = new int[256];
                for (int col = 0; col < 256; col++) own.Count[col] = lists[s << 8 | col].Items == null ? -1 : count[(s << 8 | col) + 1];
                own.Runs = runs;
            });
            for (int col = 0; col < cols; col++) at[col + 1] = at[col] + count[col + 1];
            int total = at[cols];
            if (total == 0) return found;
            var y0 = new int[total];
            var y1 = new int[total];
            Workers.For(0, tiles.Count, s =>
            {
                int r = at[s << 8], q = 0;
                var runs = made[s];
                for (; q < runs.Count; q += 2, r++) { y0[r] = runs[q]; y1[r] = runs[q + 1]; }
            });
            int Col(int i, int k) => i < 0 || k < 0 || i >= sx || k >= nz || slot[(k >> 4) * bx + (i >> 4)] < 0 ? -1 : slot[(k >> 4) * bx + (i >> 4)] << 8 | (k & 15) << 4 | (i & 15);
            var up = new int[total];
            var held = new bool[total];
            for (int r = 0; r < total; r++) up[r] = r;
            int Root(int r)
            {
                while (up[r] != r) r = up[r] = up[up[r]];
                return r;
            }
            void Join(int a, int b)
            {
                a = Root(a);
                b = Root(b);
                if (a == b) return;
                if (a < b) up[b] = a;
                else up[a] = b;
            }
            bool Holds(int i, int k, int a, int b, bool link, int r)
            {
                if (i < 0 || k < 0 || i >= sx || k >= nz) return true;
                int col = Col(i, k);
                float g = col < 0 ? detail.Sample(ax + i, az + k) : float.IsNaN(ground[col]) ? ground[col] = detail.Sample(ax + i, az + k) : ground[col];
                if (col < 0 || lists[col].Items == null) return a < g;
                if (link)
                    for (int o = at[col]; o < at[col + 1]; o++)
                        if (y0[o] < b && a < y1[o]) Join(r, o);
                return a < Math.Min(g, low[col]) || Math.Max(a, top[col]) < Math.Min(b, g);
            }
            for (int s = 0; s < tiles.Count; s++)
            {
                int t = tiles[s], ti = (t % bx) << 4, tk = (t / bx) << 4;
                for (int col = s << 8; col < (s + 1) << 8; col++)
                {
                    if (at[col] == at[col + 1]) continue;
                    int i = ti + (col & 15), k = tk + (col >> 4 & 15);
                    for (int r = at[col]; r < at[col + 1]; r++)
                    {
                        int a = y0[r], b = y1[r];
                        bool hold = a == low[col] || (b == top[col] && top[col] < ground[col]);
                        hold |= Holds(i + 1, k, a, b, true, r);
                        hold |= Holds(i, k + 1, a, b, true, r);
                        hold |= Holds(i - 1, k, a, b, false, r);
                        hold |= Holds(i, k - 1, a, b, false, r);
                        if (hold) held[r] = true;
                    }
                }
            }
            for (int r = 0; r < total; r++) if (held[r]) held[Root(r)] = true;
            var piece = new Dictionary<int, List<(int X, int Y, int Z)>>();
            for (int s = 0; s < tiles.Count; s++)
            {
                int t = tiles[s], ti = (t % bx) << 4, tk = (t / bx) << 4;
                for (int col = s << 8; col < (s + 1) << 8; col++)
                    for (int r = at[col]; r < at[col + 1]; r++)
                    {
                        int root = Root(r);
                        if (held[root]) continue;
                        if (!piece.TryGetValue(root, out var cell))
                        {
                            piece[root] = cell = new List<(int X, int Y, int Z)>();
                            found.Add(cell);
                        }
                        for (int y = y0[r]; y < y1[r]; y++) cell.Add((ax + ti + (col & 15), y, az + tk + (col >> 4 & 15)));
                    }
            }
            return found;
        }

        static void Skin(TerrainDetail detail, Joint a, Joint b, int c, Stack s)
        {
            float ux = (b.X - a.X) / s.Len[c], uz = (b.Z - a.Z) / s.Len[c];
            for (int k = 0; k < s.Beds; k++) s.Reach[c, k] = float.MaxValue;
            for (int i = 0; i < 3; i++)
            {
                float x = Lerp(a.X, b.X, 0.5f * i), z = Lerp(a.Z, b.Z, 0.5f * i), dip = Lerp(a.Dip, b.Dip, 0.5f * i), q = -Math.Max(a.Out, b.Out), high = detail.Sample(x - q * uz, z + q * ux);
                for (int k = 0; k < s.Beds; k++)
                {
                    while (high < s.Lo(k) + dip - 0.5f * FeatureEdit.SlabWaveM && q < OpenM) high = detail.Sample(x - (q += 1f) * uz, z + q * ux);
                    s.Reach[c, k] = Math.Min(s.Reach[c, k], q);
                    while (high < s.Level(k) + dip && q < OpenM) high = detail.Sample(x - (q += 1f) * uz, z + q * ux);
                    if (i == 1) s.Skin[c, k] = q;
                }
            }
            for (int q = 0; q < s.Ground.GetLength(1); q++)
            {
                s.Ground[c, q] = float.MaxValue;
                for (int i = 0; i < 3; i++)
                {
                    float x = Lerp(a.X, b.X, 0.5f * i), z = Lerp(a.Z, b.Z, 0.5f * i);
                    s.Ground[c, q] = Math.Min(s.Ground[c, q], detail.Sample(x - q * uz, z + q * ux) - Lerp(a.Dip, b.Dip, 0.5f * i));
                }
            }
        }

        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        static float[] Activity(List<Joint> joints, ref Rng r)
        {
            int cols = joints.Count - 1;
            var act = new float[cols];
            float total = joints[cols].Along;
            for (int c = 0; c < cols; c++) act[c] = ZoneCalm;
            for (float at = r.Range(0.2f, 1f) * ZoneGapLoM; at < total; at += r.Range(ZoneGapLoM, ZoneGapHiM))
            {
                float u = r.NextFloat(), force = 0.35f + 0.85f * u * u, half = r.Range(ZoneHalfLoM, ZoneHalfHiM);
                for (int c = 0; c < cols; c++)
                {
                    float off = Math.Abs(joints[c].Along + 0.5f * Length(joints, c) - at) / half;
                    act[c] = Math.Max(act[c], force / (1f + off * off * off));
                }
            }
            for (int c = 0; c < cols; c++)
            {
                float mid = joints[c].Along + 0.5f * Length(joints, c), end = Math.Min(1f, Math.Min(mid, total - mid) / OffM);
                act[c] *= end * end * (3f - 2f * end);
            }
            return act;
        }

        static List<Block> Blocks(GeneratedWorld w, RockMass mass, int[] cell, List<Joint> joints, Stack s, ref Rng r)
        {
            var blocks = new List<Block>();
            var firm = new float[s.Beds];
            var rock = new LibraryMaterial[s.Beds];
            for (int b = 0; b < s.Beds; b++) rock[b] = w.Materials.RockMaterial(mass.RockAt(cell[s.Cols / 2], s.Level(b)));
            for (int b = 0; b < s.Beds; b++)
                for (int k = 1; k < 6; k++) firm[b] += 0.2f * Math.Min(1f, RockMass.Hold(w.Config, mass.Hardness(cell[s.Cols / 2], s.Lo(b) + k / 6f * (s.Bed[b] - s.Lo(b)))));
            for (int b = 0; b < s.Beds; b++)
                for (int c = 0; c < s.Cols; c++)
                {
                    if (s.At[c, b] != null) continue;
                    float u = r.NextFloat(), want = Math.Min(SlabWideM, Math.Max(rock[b].JointM * s.Loose, BedSpacing * (s.Bed[b] - s.Lo(b))) * (0.45f + 3.5f * firm[b] * firm[b] * u * u * u));
                    var k = new Block { From = c, To = c + 1, Low = b, High = b + 1, Wide = s.Len[c], Last = -1, Firm = firm[b], Strength = (0.3f + firm[b]) * r.Range(0.55f, 1.5f) };
                    while (k.To < s.Cols && s.At[k.To, b] == null && k.Wide + 0.5f * s.Len[k.To] < want && Math.Abs(joints[k.To].Mitre) < 0.15f) k.Wide += s.Len[k.To++];
                    while (k.High < s.Beds && Math.Min(firm[b], firm[k.High]) >= 0.4f && s.Bed[k.High] - s.Lo(b) <= Math.Min(MergeM, MergeBeds * rock[b].BedM * s.Loose) && r.NextFloat() < 0.5f + 0.35f * firm[b])
                    {
                        bool free = true;
                        for (int q = k.From; q < k.To; q++) free &= s.At[q, k.High] == null;
                        if (!free) break;
                        k.High++;
                    }
                    k.Thick = s.Bed[k.High - 1] - s.Lo(b);
                    k.Mid = s.Along[k.From] + 0.5f * k.Wide;
                    k.Level = s.Lo(b) + 0.5f * k.Thick;
                    for (int q = k.From; q < k.To; q++)
                        for (int h = k.Low; h < k.High; h++) s.At[q, h] = k;
                    blocks.Add(k);
                }
            return blocks;
        }

        static float Length(List<Joint> j, int c) => (float)Math.Sqrt((j[c + 1].X - j[c].X) * (j[c + 1].X - j[c].X) + (j[c + 1].Z - j[c].Z) * (j[c + 1].Z - j[c].Z));

        static List<float> Beds(GeneratedWorld w, RockMass mass, int cell, float loose, float bottom, float top, ref Rng r)
        {
            var beds = new List<float>();
            for (float from = bottom; from < top;)
            {
                float y = from + ThinM, bed = float.MaxValue;
                bool firm = Firm(w, mass, cell, from + 0.5f * ThinM);
                float u = r.NextFloat();
                u = 0.35f + 2f * u * u;
                for (float at = from + 1f; at < y; at += 1f) bed = Math.Min(bed, w.Materials.RockMaterial(mass.RockAt(cell, at)).BedM);
                for (; y < from + Math.Max(ThinM, Math.Min(ThickM, bed * loose * u)); y += 1f)
                    if (Firm(w, mass, cell, y) != firm) break;
                from = top - y < ThinM ? top : y;
                beds.Add(from);
            }
            return beds;
        }

        static bool Firm(GeneratedWorld w, RockMass mass, int cell, float y) => RockMass.Hold(w.Config, mass.Hardness(cell, y)) >= w.Config.StandHold;

        static float Fit(GeneratedWorld w, RockMass mass, int cell, List<float> beds, float bottom, float[] low, float[] rim, int[] from, int[] to, ref Rng r)
        {
            while (true)
            {
                int worst = 0;
                float tall = 0f;
                for (int c = 0; c < from.Length; c++)
                {
                    from[c] = to[c] = 0;
                    while (beds[from[c]] <= low[c]) from[c]++;
                    while (to[c] < beds.Count - 1 && beds[to[c]] < rim[c]) to[c]++;
                    to[c]++;
                    if (to[c] - from[c] > to[worst] - from[worst]) worst = c;
                    tall = Math.Max(tall, beds[to[c] - 1] - (from[c] > 0 ? beds[from[c] - 1] : bottom));
                }
                int many = to[worst] - from[worst], first = from[worst];
                if (many > FeatureEdit.SlabMax)
                {
                    int at = first;
                    float least = float.MaxValue;
                    for (int q = first; q < first + many - 1; q++)
                    {
                        float from0 = q > 0 ? beds[q - 1] : bottom, thick = beds[q + 1] - from0;
                        var under = mass.RockAt(cell, 0.5f * (from0 + beds[q]));
                        float cost = thick / w.Materials.RockMaterial(under).BedM * (0.7f + 0.6f * r.NextFloat()) * (Firm(w, mass, cell, 0.5f * (from0 + beds[q])) == Firm(w, mass, cell, 0.5f * (beds[q] + beds[q + 1])) ? 1f : WeakRockCost);
                        if (cost >= least) continue;
                        least = cost;
                        at = q;
                    }
                    beds.RemoveAt(at);
                    continue;
                }
                float unit = tall / 253f;
                for (int k = 0; k < beds.Count; k++) beds[k] = bottom + unit * (float)Math.Round((beds[k] - bottom) / unit);
                return 255f * unit;
            }
        }

        static void Fail(List<Block> blocks, Stack s, ref Rng r)
        {
            var notch = new float[s.Cols];
            var plane = new float[s.Cols];
            var cut = new float[s.Cols];
            for (int c = 0; c < s.Cols;)
            {
                float from = s.Along[c], run = r.Range(2f, 5f) * WidthHiM, most = 0f;
                int to = c;
                for (; to < s.Cols && s.Along[to] < from + run; to++) most = Math.Max(most, s.Inset[to]);
                for (; c < to; c++) plane[c] = most;
            }
            for (int round = 0; round < Rounds; round++)
            {
                if (round == WedgeRound) Wedges(s, round, ref r);
                if (round == SeatRound) Seats(s, round, ref r);
                for (int i = 0, count = blocks.Count; i < count; i++)
                {
                    var b = blocks[i];
                    bool buried = true, thin = false;
                    float lid = 0f, under = 0f, load = 0f, act = 0f, own = 0f, rest = 0f, start = float.MinValue;
                    for (int c = b.From; c < b.To; c++)
                    {
                        float part = s.Len[c] / b.Wide, back = s.Back(c, b.Low), below, sum, thick = 1f;
                        buried &= b.High <= s.From[c];
                        act += s.Act[c] * part;
                        own += back * part;
                        rest += plane[c] * part;
                        start = Math.Max(start, back);
                        if (b.Low > s.From[c]) below = s.Back(c, b.Low - 1);
                        else
                        {
                            notch[c] += s.Act[c] * s.Notch[c] * (1.2f - b.Firm) * r.NextFloat();
                            below = back + notch[c];
                        }
                        sum = below;
                        for (int q = s.From[c]; q < b.Low; q++) { float t = s.Bed[q] - s.Lo(q); sum += s.Back(c, q) * t; thick += t; }
                        cut[c] = Math.Max(below - back, LeanShare * (sum / thick - back));
                        under += cut[c] * part;
                        if (below > back + FreeM && b.Low > s.From[c] && Roof(s, c, b.Low, back, below) < LidM) { thin = true; lid = Math.Max(lid, below); }
                        for (int q = b.High; q < s.To[c]; q++) if (s.Back(c, q) < back + 1f) load += (s.Bed[q] - s.Lo(q)) * part;
                    }
                    float roll = r.NextFloat(), size = r.NextFloat(), tip = r.Range(-1f, 1f), jitter = r.Range(-0.2f, 0.2f);
                    if (act < 0.01f || start >= OpenM - 1f || buried) continue;
                    if (!b.Cut && !thin)
                    {
                        if (round > 1 || roll > 5f * act) continue;
                        b.Cut = true;
                        b.Back = rest * Math.Min(1f, act / ZoneCalm) + (roll < act ? 2f * size * size : 0f);
                        b.Last = 0;
                        for (int c = b.From; c < b.To; c++) Drop(s, c, b);
                        continue;
                    }
                    b.Back += (0.25f + act) * Math.Max(0f, 1f - own / ShelterM) * (1f - b.Firm) * (1f - b.Firm) * (1f - b.Firm) * 5f * r.NextFloat() * (b.Low > s.From[b.From] ? 1f : 0.4f);
                    int free = 0;
                    if (b.From > 0 && s.Back(b.From - 1, b.Low) > own + FreeM) free++;
                    if (b.To < s.Cols && s.Back(b.To, b.Low) > own + FreeM) free++;
                    float carry = b.Strength * (1.2f + 0.12f * b.Thick) * (1.15f - 0.25f * free) / (0.4f + 1.6f * act), press = load / 100f, bare = Math.Max(0f, 1f - own / ShelterM);
                    if (!thin && under * Math.Abs(under) <= CantileverM * carry && roll >= act * act * (0.14f + 0.14f * free + 0.06f * press + 0.2f * (1f - b.Firm))) continue;
                    bool broke = under * Math.Abs(under) > CantileverM * carry;
                    if (broke && !thin && b.To - b.From > 1)
                    {
                        int peak = b.From;
                        for (int c = b.From + 1; c < b.To; c++) if (cut[c] > cut[peak]) peak = c;
                        int lo = peak, hi = peak + 1;
                        while (lo > b.From && cut[lo - 1] >= BreakShare * cut[peak]) lo--;
                        while (hi < b.To && cut[hi] >= BreakShare * cut[peak]) hi++;
                        if (lo > b.From) blocks.Add(b.Piece(s, b.From, lo, b.Low, b.High));
                        if (hi < b.To) blocks.Add(b.Piece(s, hi, b.To, b.Low, b.High));
                        b.Take(s, lo, hi, b.Low, b.High);
                    }
                    float most = Math.Min(20f, 4f + 0.5f * b.Thick + 0.12f * b.Wide), depth = broke || thin ? bare * (1.2f + most * size * size * size * (0.5f + act)) : bare * LooseM * (0.3f + size), lim = Math.Min(1f, SwingM / (FeatureEdit.SlabYaw * b.Wide));
                    b.Set(s, Math.Max(lid, own + (broke || thin ? Math.Max(depth, bare * Math.Min(SeatHiM, under) * (0.55f + 0.4f * size)) : depth)), round);
                    b.Yaw = Math.Max(-lim, Math.Min(lim, s.Turn[(b.From + b.To - 1) / 2] + jitter));
                    b.Lean = Math.Max(-1f, Math.Min(1f, s.Lean + 0.5f * tip * tip * tip + 0.15f));
                    for (int c = b.From; c < b.To; c++)
                    {
                        Drop(s, c, b);
                        if (b.Low <= s.From[c]) notch[c] = 0f;
                    }
                }
                if (round > 0) Corners(blocks, s, round, ref r);
            }
        }

        static void Cracks(List<Joint> joints, Stack s, ref Rng r)
        {
            for (int k = 0; k <= s.Cols; k++) s.Limit[k] = k == 0 || k == s.Cols ? CrackEndM : FeatureEdit.SlabLimitOf(CrackMostM, CrackBendM / Math.Max(0.01f, Math.Abs(joints[k].Mitre)));
            var lean = new float[s.Cols + 1];
            for (int k = 0; k <= s.Cols;)
            {
                float to = s.Along[Math.Min(k, s.Cols - 1)] + r.Range(CrackZoneLoM, CrackZoneHiM), tilt = (r.NextFloat() < ConjugateShare ? -1f : 1f) * r.Range(0.7f, 1.3f);
                for (; k <= s.Cols && (k == s.Cols || s.Along[k] < to); k++) lean[k] = tilt * joints[k].Tilt;
            }
            float shift = r.Range(-CrackJogM, CrackJogM);
            for (int b = 0; b < s.Beds; b++)
            {
                float jog = r.NextFloat() < CrackJogShare ? r.Range(-CrackJogM, CrackJogM) : 0f, thick = s.Bed[b] - s.Lo(b);
                for (int k = 0; k <= s.Cols; k++)
                {
                    bool run = b > 0 && (k > 0 && s.At[k - 1, b] == s.At[k - 1, b - 1] || k < s.Cols && s.At[k, b] == s.At[k, b - 1]);
                    float own = r.Range(-CrackOwnM, CrackOwnM), from = b == 0 ? shift + own : s.Edge[k, b - 1, 1], most = s.Limit[k];
                    if (b > 0 && !run) from += jog + own;
                    if (Math.Abs(from + lean[k] * thick) > most) from = run ? from : -Math.Sign(lean[k]) * most * (0.5f + 0.1f * own);
                    s.Edge[k, b, 0] = from;
                    s.Edge[k, b, 1] = from + lean[k] * thick + 0.5f * own;
                }
                for (int end = 0; end < 2; end++)
                    for (int k = 0; k <= s.Cols; k++)
                    {
                        float at = Math.Max(-s.Limit[k], Math.Min(s.Limit[k], s.Edge[k, b, end]));
                        s.Edge[k, b, end] = k > 0 ? Math.Min(s.Limit[k], Math.Max(at, s.Edge[k - 1, b, end] - (1f - KeepShare) * s.Len[k - 1])) : at;
                    }
            }
        }

        static void Corners(List<Block> blocks, Stack s, int round, ref Rng r)
        {
            for (int i = 0, count = blocks.Count; i < count; i++)
                for (int corner = 0; corner < 4; corner++)
                {
                    var b = blocks[i];
                    int side = (corner & 1) * 2 - 1, end = corner >> 1, c = side < 0 ? b.From : b.To - 1, n = c + side, q = end == 1 ? b.High - 1 : b.Low, v = q + 2 * end - 1, seam = side < 0 ? c : c + 1;
                    float roll = r.NextFloat(), size = r.NextFloat(), rest = r.NextFloat();
                    if (n < 0 || n >= s.Cols || v < s.From[c] || q >= s.To[c] || s.Act[c] < 0.01f || s.Skin[c, q] >= OpenM - 1f || s.Skin[n, q] >= OpenM - 1f) continue;
                    float own = s.Back(c, q), beside = s.Back(n, q) - own, past = v < s.Beds ? s.Back(c, v) - own : beside, act = Math.Max(s.Act[c], s.Act[n]), least = Math.Min(Math.Abs(beside), Math.Abs(past));
                    bool free = beside > FreeM && past > FreeM, held = beside < -FreeM && past < -FreeM && b.Cut;
                    var chip = s.Chips[c, q];
                    if (chip.Depth > 0 && chip.Corner == corner && chip.Left != held) s.Chips[c, q] = chip = default;
                    if (!free && !held)
                    {
                        var by = s.At[n, q];
                        if (!b.Cut && by.Cut && by.Last == round && beside > FreeM && rest < SpallShare) s.Push(seam, q, end, -side * SpallM * (0.3f + size) * (1.35f - b.Firm));
                        continue;
                    }
                    int depth = Math.Min(7, (int)(least * (0.6f + 0.5f * rest) / FeatureEdit.SlabChipM + 0.5f));
                    if (depth > chip.Depth && roll < (held ? HeldShare : CornerShare)) s.Chips[c, q] = new Chip { Corner = corner, Left = held, Leg = (int)(size * 3.99f), Depth = depth };
                    if (held) continue;
                    float weak = (1.35f - b.Firm) * (end == 0 ? UndercutCorner : 1f), push = -side * CornerPush * Math.Min(FeatureEdit.SlabJointM, s.Len[c]) * weak * (0.3f + size);
                    s.Push(seam, q, end, push);
                    if (Math.Abs(s.Edge[seam, q, end]) > 0.8f * s.Limit[seam])
                    {
                        s.Push(seam, q, 1 - end, 0.5f * push);
                        int on = q + 1 - 2 * end;
                        if (on >= b.Low && on < b.High) s.Edge[seam, on, end] = s.Edge[seam, q, 1 - end];
                    }
                    if (b.To - b.From == 1 && b.High - b.Low == 1 || roll >= CornerBreak * weak * Math.Min(1f, 0.3f + act)) continue;
                    int low = q, high = q + 1;
                    while (end == 1 ? low > b.Low && s.Bed[q] - s.Lo(low - 1) < s.Len[c] * (0.6f + rest) : high < b.High && s.Bed[high] - s.Lo(q) < s.Len[c] * (0.6f + rest)) if (end == 1) low--; else high++;
                    var piece = b.Piece(s, c, c + 1, low, high);
                    if (low > b.Low) blocks.Add(b.Piece(s, c, c + 1, b.Low, low));
                    if (high < b.High) blocks.Add(b.Piece(s, c, c + 1, high, b.High));
                    if (b.To - b.From > 1) b.Take(s, side < 0 ? c + 1 : b.From, side < 0 ? b.To : c, b.Low, b.High);
                    else blocks[i] = piece;
                    if (blocks[i] != piece) blocks.Add(piece);
                    piece.Set(s, own + Math.Min(beside, past) * (0.35f + 0.6f * rest), round);
                    piece.Yaw = Math.Max(-1f, Math.Min(1f, side * (0.3f + 0.7f * size)));
                    piece.Strength *= 0.8f;
                    Drop(s, c, piece);
                }
        }

        static void Seats(Stack s, int round, ref Rng r)
        {
            var used = new List<float>();
            float total = s.Along[s.Cols - 1] + s.Len[s.Cols - 1];
            for (int want = Math.Max(1, (int)(total / SeatEveryM + 0.5f)); used.Count < want;)
            {
                int at = -1;
                for (int c = 0; c < s.Cols; c++)
                {
                    bool open = true;
                    foreach (float u in used) open &= Math.Abs(u - s.Along[c]) > 0.6f * SeatEveryM;
                    if (open && (at < 0 || s.Act[c] > s.Act[at])) at = c;
                }
                if (at < 0 || s.Act[at] < 0.1f) return;
                float mid = s.Along[at] + 0.5f * s.Len[at], half = r.Range(SeatHalfLoM, SeatHalfHiM), depth = r.Range(SeatLoM, SeatHiM), foot = s.Lo(s.From[at]), tall = s.Bed[s.To[at] - 1] - foot, least = float.MaxValue;
                used.Add(s.Along[at]);
                int bed = -1;
                for (int b = s.From[at]; b < s.To[at]; b++)
                {
                    float level = (s.Level(b) - foot) / tall, firm = s.At[at, b].Firm + r.Range(0f, 0.15f);
                    if (level < 0.06f || level > 0.6f || s.Skin[at, b] >= OpenM - 1f || firm >= least) continue;
                    least = firm;
                    bed = b;
                }
                if (bed < 0) continue;
                var seen = new HashSet<Block>();
                for (int c = 0; c < s.Cols; c++)
                {
                    var k = s.At[c, bed];
                    float off = Math.Max(0f, Math.Abs(s.Along[k.From] + 0.5f * k.Wide - mid) - 0.5f * k.Wide) / half;
                    if (off >= 1f || !seen.Add(k)) continue;
                    k.Set(s, Math.Max(s.Inset[c], s.Back(c, bed) - s.Skin[c, bed]) + depth * (1f - off * off) * Math.Min(1f, 1.2f - k.Firm), round);
                    k.Yaw = 0f;
                    for (int q = k.From; q < k.To; q++) Drop(s, q, k);
                }
            }
        }

        static float Roof(Stack s, int c, int low, float from, float to)
        {
            float least = float.MaxValue;
            int last = s.Ground.GetLength(1) - 1;
            for (int q = Math.Max(0, (int)from); q <= Math.Min(last, (int)Math.Ceiling(to)); q++) least = Math.Min(least, s.Ground[c, q] - s.Lo(low));
            return least;
        }

        static void Drop(Stack s, int c, Block b)
        {
            for (int q = b.Low; q < b.High; q++)
                if (s.Skin[c, q] < OpenM - 1f) s.Fallen[c] += FeatureEdit.SlabHeapShare * Math.Min(FeatureEdit.SlabHeapM, Math.Max(0f, s.Back(c, q) - s.Skin[c, q])) * (s.Bed[q] - s.Lo(q));
        }

        static void Wedges(Stack s, int round, ref Rng r)
        {
            for (int c = 1; c + 1 < s.Cols; c++)
            {
                if (s.Act[c] < WedgeFrom || s.Act[c] < s.Act[c - 1] || s.Act[c] <= s.Act[c + 1]) continue;
                float mid = s.Along[c] + 0.5f * s.Len[c], half = r.Range(WedgeHalfLoM, WedgeHalfHiM), depth = Math.Min(r.Range(WedgeLoM, WedgeHiM), half), from = r.NextFloat() * 0.45f, plunge = r.Range(-WedgeLean, WedgeLean);
                int low = s.From[c] + (int)(from * (s.To[c] - s.From[c]));
                var seen = new HashSet<Block>();
                for (int q = 0; q < s.Cols; q++)
                    for (int b = low; b < s.Beds; b++)
                    {
                        var k = s.At[q, b];
                        float up = Math.Max(0f, k.Level - s.Lo(low)), open = WedgeTip + (1f - WedgeTip) * Math.Min(1f, up / WedgeRiseM), wide = half * open, off = k.Mid - mid - plunge * up;
                        if (Math.Abs(off) >= wide || k.Low < low || s.Skin[q, b] >= OpenM - 1f || !seen.Add(k)) continue;
                        float own = 0f;
                        for (int i = k.From; i < k.To; i++) own = Math.Max(own, Math.Max(s.Inset[i], s.Back(i, k.Low) - s.Skin[i, k.Low]));
                        k.Back = Math.Min(own, s.Inset[c]) + depth * open * (1f - Math.Abs(off) / wide);
                        k.Yaw = Math.Max(-1f, Math.Min(1f, -Math.Sign(off) * depth / (half * FeatureEdit.SlabYaw)));
                        k.Lean = 0.15f;
                        k.Cut = true;
                        k.Last = round;
                        for (int i = k.From; i < k.To; i++) Drop(s, i, k);
                    }
            }
        }

        static void Slivers(List<Joint> joints, Stack s)
        {
            var was = new float[s.Cols, s.Beds];
            s.Trim = new float[s.Cols, s.Beds];
            for (int round = 0; round < 2; round++)
            {
                for (int c = 0; c < s.Cols; c++)
                    for (int b = s.From[c]; b < s.To[c]; b++) was[c, b] = s.At[c, b].Cut || s.Trim[c, b] != 0f ? s.Face(c, b) : s.Skin[c, b];
                for (int c = 0; c < s.Cols; c++)
                    for (int b = s.From[c]; b < s.To[c]; b++)
                    {
                        if (s.Skin[c, b] >= OpenM - 1f) continue;
                        float own = was[c, b] + Yaw(c, b, 0.5f * (s.Joint(joints, c, b, was[c, b]) + s.Joint(joints, c + 1, b, was[c, b]))), at = own, left = Side(c, b, -1, own), right = Side(c, b, 1, own), high = Math.Max(left, right), low = Math.Min(left, right), deep = Math.Max(low, Math.Min(high, s.Deep[c] + own - was[c, b]));
                        while (at > high && Free(c, b, at) + 2f * FeatureEdit.SlabLapM < SliverM) at = Math.Max(high, at - SliverStepM);
                        for (float q = own; q < deep; q = Math.Min(deep, q + SliverStepM))
                            if (Free(c, b, Math.Min(deep, q + SliverStepM)) - 2f * FeatureEdit.SlabLapM < SliverM) at = Math.Min(deep, q + SliverStepM);
                        s.Trim[c, b] += at - own;
                    }
            }

            bool In(int c, int b) => c >= 0 && c < s.Cols && b >= s.From[c] && b < s.To[c];

            float Side(int c, int b, int dir, float q)
            {
                int n = c + dir;
                while (In(n, b) && In(n + dir, b) && s.Width(joints, n, b, q) <= 0f) n += dir;
                return In(n, b) ? was[n, b] + Yaw(n, b, s.Joint(joints, dir < 0 ? c : c + 1, b, q)) : q;
            }

            float Yaw(int c, int b, float u) => s.At[c, b].Cut || s.Trim[c, b] != 0f ? s.At[c, b].Yaw * FeatureEdit.SlabYaw * (u - s.Along[c] - 0.5f * s.Len[c]) : 0f;

            float Free(int c, int b, float q)
            {
                float w = s.Width(joints, c, b, q);
                for (int dir = -1; dir <= 1; dir += 2)
                    for (int n = c + dir; In(n, b) && In(n + dir, b); n += dir)
                    {
                        float o = s.Width(joints, n, b, q);
                        if (o > 0f) break;
                        w += o;
                    }
                return w;
            }
        }

        static FeatureEdit Column(List<Joint> joints, int c, Stack s, float dipX, float dipZ, float level)
        {
            Joint a = joints[c], b = joints[c + 1];
            var e = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Slabs, R = RadiusM, Ax = a.X, Ay = a.Foot, Az = a.Z, Bx = b.X, By = b.Foot, Bz = b.Z, D = a.Mitre, F = b.Mitre, Bed = a.Heap, Above = b.Heap };
            e.S = s.Lo(s.From[c]) + level;
            e.H = s.Tall;
            e.P = dipX;
            e.Coarse = dipZ;
            float near = s.Limit[c], far = s.Limit[c + 1], half = 0.5f * s.Len[c] + Math.Max(near, far);
            e.SetSlabLimits(near, far, a.Strike, b.Strike);
            e.T = Math.Max(Front(s, c), Math.Max(c > 0 ? Front(s, c - 1) : 0f, c + 1 < s.Cols ? Front(s, c + 1) : 0f));
            int top = Top(s, c);
            for (int q = s.From[c]; q < top; q++)
            {
                int i = q - s.From[c];
                var k = s.At[c, q];
                var chip = s.Chipped(c, q);
                float peak = level + (q == top - 1 ? s.Lo(s.From[c]) + s.Tall : s.Bed[q] + s.Part[c, q]), thick = s.Bed[q] - s.Lo(q);
                float trim = s.Trim[c, q];
                if (!s.Carves(c, q)) e.LeaveSlab(i, peak);
                else
                {
                    float lean = FeatureEdit.SlabLean * 0.5f * thick * Math.Abs(k.Lean), back = s.Face(c, q);
                    e.SetSlab(i, peak, back, k.Yaw, k.Lean);
                    int wear = Math.Min(FeatureEdit.SlabWorn, (Rounds - 1 - k.Last + 1) / 2 + (k.Firm < SoftWear ? 1 : 0));
                    float step = Math.Max(FeatureEdit.SlabStepM, FeatureEdit.SlabEdge(wear, thick));
                    e.SetSlabEnds(i, wear, Proud(s, c, c - 1, q, s.Along[c], step), Proud(s, c, c + 1, q, s.Along[c] + s.Len[c], step));
                    e.W = Math.Max(e.W, back + FeatureEdit.SlabYaw * Math.Abs(k.Yaw) * half + lean + FeatureEdit.SlabRoundM + (chip.Left ? 0f : FeatureEdit.SlabChipM * chip.Depth));
                    e.SetSlabChip(i, chip.Corner, chip.Left, chip.Leg, chip.Depth);
                }
                Span(s, c, q, top, out float lo, out float hi);
                float plo = lo, phi = hi;
                if (c > 0 && q >= s.From[c - 1] && q < Top(s, c - 1))
                {
                    Span(s, c - 1, q, Top(s, c - 1), out float alo, out float ahi);
                    float same = 0.75f * s.Tall / 255f;
                    if (Math.Abs(alo - lo) < same && Math.Abs(ahi - hi) < same) { plo = alo; phi = ahi; }
                }
                int nearJ = s.Nibble(c, q, plo, phi, 0), farJ = s.Nibble(c + 1, q, lo, hi, 0), nearTop = s.Nibble(c, q, plo, phi, 1), farTop = s.Nibble(c + 1, q, lo, hi, 1);
                if (q == top - 1 && c > 0 && Top(s, c - 1) > top && Below(s, c - 1, q, hi)) nearJ = nearTop = Spanned(s, c, q, Top(s, c - 1), -1);
                if (q == top - 1 && c + 1 < s.Cols && Top(s, c + 1) > top && Below(s, c + 1, q, hi)) farJ = farTop = Spanned(s, c + 1, q, Top(s, c + 1), 1);
                e.SetSlabJoint(i, nearJ, nearTop, farJ, farTop);
            }
            float reach = Math.Max(e.W, e.T), m = Math.Max(Math.Abs(e.D), Math.Abs(e.F));
            e.N = reach * (float)Math.Sqrt(1f + m * m) + Math.Max(near, far);
            return e;
        }

        static void Partings(Stack s, ref Rng r)
        {
            s.Part = new float[s.Cols, s.Beds];
            float step = 1.5f * s.Tall / 255f;
            var seen = new HashSet<Block>();
            for (int c = 0; c < s.Cols; c++)
                for (int b = s.From[c]; b < s.To[c] - 1; b++)
                {
                    Block k = s.At[c, b], up = s.At[c, b + 1];
                    if (k == up) continue;
                    bool low = k.Cut || s.Trim[c, b] != 0f;
                    if (!low && !up.Cut && s.Trim[c, b + 1] == 0f) continue;
                    var own = low ? k : up;
                    if (seen.Add(own)) own.Rise = r.Range(-1f, 1f);
                    s.Part[c, b] = step * (float)Math.Round(PartShare * own.Rise * Math.Max(0f, Math.Min(s.Bed[b] - s.Lo(b), s.Bed[b + 1] - s.Bed[b]) - 4f * s.Tall / 255f) / step);
                    for (int j = c; j <= c + 1; j++) s.Push(j, b + 1, 0, s.Edge[j, b, 1] - s.Edge[j, b + 1, 0]);
                }
        }

        static int Top(Stack s, int c)
        {
            int top = s.To[c];
            while (top - 1 > s.From[c] && !s.At[c, top - 1].Cut && s.Trim[c, top - 1] == 0f && s.Skin[c, top - 1] >= OpenM - 1f) top--;
            return top;
        }

        static void Span(Stack s, int c, int q, int top, out float lo, out float hi)
        {
            lo = q > s.From[c] ? s.Bed[q - 1] + s.Part[c, q - 1] : s.Lo(q);
            hi = q == top - 1 ? s.Lo(s.From[c]) + s.Tall : s.Bed[q] + s.Part[c, q];
        }

        static bool Below(Stack s, int n, int q, float hi) => q < s.From[n] || s.Bed[q] + s.Part[n, q] < hi - 0.75f * s.Tall / 255f;

        static int Spanned(Stack s, int k, int from, int to, int dir)
        {
            int most = s.Nibble(k, from, 0) * dir;
            for (int b = from; b < to; b++) most = Math.Max(most, Math.Max(s.Nibble(k, b, 0) * dir, s.Nibble(k, b, 1) * dir));
            return most * dir;
        }

        static float Front(Stack s, int c)
        {
            float t = 0f;
            for (int q = s.From[c]; q < s.To[c]; q++)
                if (s.At[c, q].Cut || s.Trim[c, q] != 0f) t = Math.Max(t, EndM - s.Reach[c, q]);
            return t;
        }

        static bool Proud(Stack s, int c, int other, int q, float u, float step)
            => other >= 0 && other < s.Cols && q >= s.From[other] && q < s.To[other] && s.Face(other, q, u) > s.Face(c, q, u) + step;
    }
}
