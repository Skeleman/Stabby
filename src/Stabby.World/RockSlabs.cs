using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Stabby.World
{
    public partial struct FeatureEdit
    {
        public const int SlabMax = 16, SlabWorn = 3;
        public const float SlabBackM = 0.125f, SlabFrontM = 6f, SlabYaw = 0.35f, SlabLean = 0.2f, SlabStrike = 0.35f, SlabWaveM = 5f, SlabWaveScale = 1f / 26f, SlabRoundM = 4f, SlabLapM = 0.75f, SlabTalus = 0.6f;
        const float SlabIntact = -1000f, SlabLimitM = 0.25f, SlabProbeM = 1f, SlabSkinM = 0.25f, SlabSlackM = 0.05f, SlabGapM = 1f;
        internal const float SlabHeapShare = 0.5f, SlabHeapM = 8f;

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

        public static float SlabLimitOf(float most, float bend) => SlabLimitM * (float)Math.Floor(Math.Min(most, Math.Max(SlabLapM, bend)) / SlabLimitM);

        public void SetSlabLimits(float near, float far, float strikeNear = 0f, float strikeFar = 0f) => Step = (int)Math.Round(near / SlabLimitM) + 64 * (int)Math.Round(far / SlabLimitM) + 4096 * SlabStrikeCode(strikeNear) + 262144 * SlabStrikeCode(strikeFar);
        public float SlabStrikeAt(bool far) => SlabStrikeOf((int)Step >> (far ? 18 : 12) & 63);

        public struct SlabCut
        {
            public bool Ok, HasUp, HasDown, OpenUp, OpenDown, Shut;
            public float T, U, Q, A, B, Front, Floor, Dip, From, To, Down, Up, Mid, JointA, RiseA, JointB, RiseB, LimitA, LimitB, Face, Lean, Top, EndA, EndB, FaceUp, Len;
            public int Bed;
            public float StrikeA, StrikeB, SpanA, SpanB;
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
            bool inside = c.A + c.LimitA < -HoleSpan && c.B + c.LimitB < -HoleSpan && c.Front < -HoleSpan;
            hi = MaxY;
            open = inside ? float.MaxValue : float.MinValue;
            int count = SlabCount;
            for (int k = count - 1; k >= 0; k--)
            {
                float bottom = k > 0 ? SlabTop(k - 1) : S, mid = float.MinValue, half = 0f;
                if (SlabCutAt(k))
                {
                    int tilt = SlabByte(TiltLo, TiltHi, k);
                    mid = SlabBack(k) + (tilt / 16 - 7) * (SlabYaw / 7f) * u;
                    half = Math.Abs(tilt % 16 - 7) * (SlabLean / 7f) * 0.5f * (SlabTop(k) - bottom);
                }
                if (open == float.MaxValue && !(c.Q < mid - half - HoleSpan)) open = k == count - 1 ? float.MinValue : SlabTop(k) + dip + HoleSpan;
                if (c.Q < mid + half + far && SlabHits(ref c, strikeA, strikeB, k, k > 0 ? 0f : below, k < count - 1 ? SlabTop(k) - bottom : SlabOpenUpM)) lo = bottom + dip + (k > 0 ? 0f : below) - HoleSpan;
            }
            if (lo == float.MaxValue) { hi = open = float.MinValue; return true; }
            float floor = SlabFloor(c.Q, t);
            lo = Math.Max(lo, floor - HoleSpan);
            open = open == float.MaxValue ? floor + HoleSpan : open > float.MinValue ? Math.Max(open, floor + HoleSpan) : open;
            return true;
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
            int ends = SlabNibble(Worn, k);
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
            float wear = 0f;
            if (c.Top > 0f) wear = CutWear(c.Top, Math.Max(0f, c.Up - y));
            if (c.EndA > 0f) wear = Math.Max(wear, CutWear(c.EndA, Math.Max(0f, -a - SlabLapM)));
            if (c.EndB > 0f) wear = Math.Max(wear, CutWear(c.EndB, Math.Max(0f, -b - SlabLapM)));
            return Math.Max(c.Q - face - wear, Math.Max(Math.Max(a, b), 0.5f * (a + b + SlabGapM)));
        }

        public bool SlabReach(ref SlabCut c, float y, out float dist)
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
                if ((Math.Max(a, b) < HoleSpan && c.Q < face + HoleSpan + SlabRoundM) || (c.OpenUp && c.Up - y < HoleSpan) || (c.OpenDown && y - c.Down < HoleSpan))
                {
                    s = SlabSolid(ref c, y, a, b, face);
                    bool air = s < 0f;
                    float near = Math.Abs(s);
                    if (c.HasUp && c.Up - y < near && c.OpenUp != air) near = c.Up - y;
                    if (c.HasDown && y - c.Down < near && c.OpenDown != air) near = y - c.Down;
                    s = air ? -near : near;
                }
            }
            if (c.HasUp && c.Up - y < s) s = Math.Min(s, SlabBeside(c, c.Bed + 1, c.Up, c.Up - y));
            if (c.HasDown && y - c.Down < s) s = Math.Min(s, SlabBeside(c, c.Bed - 1, c.Down, y - c.Down));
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

    public static partial class RockSlabs
    {
        public const float WallDropM = 30f, KeepSlope = 1.6f, ClearM = 14f, FootDropM = 200f, NearM = 150f, FootSlope = 0.8f, FootStepM = 2f, OutMaxM = 46f, BendM = 5f;
        public const float ThinM = 3f, ThickM = 40f, WetFootM = 1.2f, WetRiseM = 3f, WetNearM = 24f, HeapMaxM = 14f, RadiusM = 2f, RimSlackM = 2f, LeanShare = 1.5f, OpenM = 60f;
        public const int Rounds = 6;

        public static void Place(GeneratedWorld w, TerrainDetail detail, RockMass mass, List<FeatureEdit> list, Action<string> say = null)
        {
            if (w.Sea == null || w.Water == null) return;
            bool memo = detail.Memoize;
            detail.Memoize = true;
            try { Falls(w, detail, mass, list, say); }
            finally { detail.Memoize = memo; }
        }

        static void Falls(GeneratedWorld w, TerrainDetail detail, RockMass mass, List<FeatureEdit> list, Action<string> say)
        {
            var clock = System.Diagnostics.Stopwatch.StartNew();
            var forms = list.FindAll(e => Landforms.Of(e.Shape));
            var slots = list.FindAll(e => e.Shape == FeatureEdit.SlotCanyon);
            var caves = list.FindAll(e => e.CaveCarve);
            var hangs = list.FindAll(e => e.Shape == FeatureEdit.Overhang);
            var index = new BoxIndex();
            var taken = new BoxIndex();
            foreach (var e in list)
            {
                index.Add(e);
                if (e.Shape != FeatureEdit.Overhang) taken.Add(e);
            }
            var sites = Sites(w, detail, mass, taken, out int tested);
            long found = clock.ElapsedMilliseconds;
            var sets = new Joints(w.Config.Seed);
            var groups = new List<FeatureEdit>[sites.Count];
            var loose = new bool[sites.Count];
            var took = new long[4];
            Parallel.For(0, sites.Count, k =>
            {
                groups[k] = FallAt(w, detail, mass, sets, sites[k], took);
                long at = System.Diagnostics.Stopwatch.GetTimestamp();
                loose[k] = groups[k].Count == 0 || Leaves(detail, index, groups[k], NearField.NodeStep(0));
                Interlocked.Add(ref took[3], System.Diagnostics.Stopwatch.GetTimestamp() - at);
            });
            var cut = new BoxIndex();
            var laid = new BoxIndex();
            var pile = new RockPile();
            int falls = 0, scars = 0, bitten = 0;
            for (int g = 0; g < groups.Length; g++)
            {
                var group = groups[g];
                if (group.Count > 0) bitten++;
                if (loose[g]) continue;
                if (group.Exists(e => forms.Exists(f => Features.Overlaps(f, group, 0)) || caves.Exists(c => Features.Overlaps(c, group, 0)) || Features.Overlaps(e, hangs, 0)) || SlotCanyons.Crosses(slots, group)) continue;
                if (group.Exists(e => e.Kind == FeatureEdit.Carve && (cut.Hits(e, FallFinM) || laid.Hits(e)))) continue;
                group.RemoveAll(e => e.Kind != FeatureEdit.Carve && (cut.Hits(e) || pile.Hits(e)));
                falls++;
                foreach (var e in group)
                {
                    if (e.Kind == FeatureEdit.Carve) { cut.Add(e); scars++; }
                    else { laid.Add(e); pile.Add(e); }
                }
                list.AddRange(group);
            }
            if (say == null) return;
            float S(int k) => took[k] / (float)System.Diagnostics.Stopwatch.Frequency;
            say(FormattableString.Invariant($"spots {tested} tested | {sites.Count} traced | {bitten} failed | {falls} fallen, {scars} scars, {pile.Count} rocks; wall s: test {0.001f * found:F1}, all {0.001f * clock.ElapsedMilliseconds:F1} on {Environment.ProcessorCount} cores; cpu s: trace {S(0):F1}, cut {S(1):F1}, rubble {S(2):F1}, float {S(3):F1}"));
        }

        sealed class BoxIndex
        {
            const float CellM = 64f;
            const int MostCells = 64;
            readonly List<FeatureEdit> items = new List<FeatureEdit>();
            readonly List<int> big = new List<int>();
            readonly Dictionary<long, List<int>> cells = new Dictionary<long, List<int>>();

            static long Key(int i, int k) => ((long)i << 32) ^ (uint)k;

            public void Add(FeatureEdit e)
            {
                int id = items.Count;
                items.Add(e);
                int i0 = (int)Math.Floor(e.MinX / CellM), i1 = (int)Math.Floor(e.MaxX / CellM), k0 = (int)Math.Floor(e.MinZ / CellM), k1 = (int)Math.Floor(e.MaxZ / CellM);
                if ((long)(i1 - i0 + 1) * (k1 - k0 + 1) > MostCells) { big.Add(id); return; }
                for (int k = k0; k <= k1; k++)
                    for (int i = i0; i <= i1; i++)
                    {
                        if (!cells.TryGetValue(Key(i, k), out var l)) cells[Key(i, k)] = l = new List<int>();
                        l.Add(id);
                    }
            }

            List<int> Ids(float x0, float z0, float x1, float z1)
            {
                var ids = new List<int>(big);
                int i0 = (int)Math.Floor(x0 / CellM), i1 = (int)Math.Floor(x1 / CellM), k0 = (int)Math.Floor(z0 / CellM), k1 = (int)Math.Floor(z1 / CellM);
                for (int k = k0; k <= k1; k++)
                    for (int i = i0; i <= i1; i++)
                        if (cells.TryGetValue(Key(i, k), out var l)) ids.AddRange(l);
                ids.Sort();
                return ids;
            }

            public bool Hits(FeatureEdit e, float gap = 0f)
            {
                foreach (int q in Ids(e.MinX - gap, e.MinZ - gap, e.MaxX + gap, e.MaxZ + gap))
                {
                    var o = items[q];
                    if (e.MinX - gap < o.MaxX && e.MaxX + gap > o.MinX && e.MinY - gap < o.MaxY && e.MaxY + gap > o.MinY && e.MinZ - gap < o.MaxZ && e.MaxZ + gap > o.MinZ) return true;
                }
                return false;
            }

            public void Near(float x0, float z0, float x1, float z1, List<FeatureEdit> into)
            {
                int last = -1;
                foreach (int q in Ids(x0, z0, x1, z1))
                {
                    if (q == last) continue;
                    last = q;
                    var e = items[q];
                    if (e.MaxX > x0 && e.MinX < x1 && e.MaxZ > z0 && e.MinZ < z1) into.Add(e);
                }
            }
        }

        static bool Leaves(TerrainDetail detail, BoxIndex list, List<FeatureEdit> group, float sm)
        {
            foreach (var br in group)
            {
                if (br.Kind != FeatureEdit.Carve) continue;
                FeatureEdit.FloatBox(br, sm, out float x0, out float z0, out float x1, out float z1);
                float far = FeatureEdit.NearSteps * sm;
                var near = new List<FeatureEdit>(group);
                list.Near(x0 - far, z0 - far, x1 + far, z1 + far, near);
                if (FeatureEdit.Floats(detail, near, br, sm, out _, out _, out _)) return true;
            }
            return false;
        }

        static float Slope(TerrainDetail d, float x, float z, float r, out float gx, out float gz)
        {
            gx = (High(d, x + r, z) - High(d, x - r, z)) / (2f * r);
            gz = (High(d, x, z + r) - High(d, x, z - r)) / (2f * r);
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
            foot = High(d, x, z);
            float start = foot;
            for (float s = FootStepM; s <= OutMaxM; s += FootStepM)
            {
                float y = High(d, x + s * hx, z + s * hz), far = High(d, x + (s + 3f * FootStepM) * hx, z + (s + 3f * FootStepM) * hz);
                run = s;
                foot = y;
                if (start - y > FootDropM) return;
                if (s >= 3f * FootStepM && y - far < FootSlope * 3f * FootStepM) return;
            }
        }

        static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
