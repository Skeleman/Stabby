using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace Stabby.World
{
    public partial struct FeatureEdit
    {
        public const int SlabMax = 16, SlabFresh = 0, SlabWorn = 3;
        public const float SlabBackM = 0.125f, SlabFrontM = 6f, SlabDeepM = 24f, SlabYaw = 0.35f, SlabLean = 0.2f, SlabJointM = 8f, SlabStrike = 0.35f, SlabWaveM = 5f, SlabWaveScale = 1f / 26f, SlabRoundM = 4f, SlabStepM = 0.4f, SlabLapM = 0.75f, SlabTalus = 0.6f, SlabMaxMitre = 0.6f;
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
        public const float WallDropM = 30f, MostDropM = 300f, FootJumpM = 40f, NodeDropM = 25f, LineShare = 0.7f, KeepSlope = 1.6f, ClearM = 14f, FootDropM = 200f, TierGapM = 10f, NearM = 150f, SeenM = 24f, MinLineM = 16f, MaxLineM = 480f, FootSlope = 0.8f, FootStepM = 2f, OutMaxM = 46f, BendM = 5f;
        public const float ThinM = 3f, WideShare = 1.1f, ThickM = 40f, WetFootM = 1.2f, WetRiseM = 3f, WetNearM = 24f, HeapMaxM = 14f, RadiusM = 2f, RimSlackM = 2f, RimReachM = 40f, EndM = 4f, LeanShare = 1.5f, OpenM = 60f;
        public const float SpacingStepM = 4f;
        public const int Rounds = 6, TraceSteps = 150, OtherRock = 3, SpacingSteps = 5, LoopSteps = 8;

        public static void Place(GeneratedWorld w, TerrainDetail detail, RockMass mass, List<FeatureEdit> list)
        {
            if (w.Sea == null || w.Water == null) return;
            var walls = Walls(w, detail, mass, list);
            var sets = new Joints(w.Config.Seed);
            ulong blockRoot = Rng.Stream(w.Config.Seed, "rock-blocks").NextU64();
            var blocks = new List<List<FeatureEdit>>[walls.Count];
            Parallel.For(0, walls.Count, k =>
            {
                var formation = WallFormation(w, detail, mass, walls[k]);
                blocks[k] = BlockWall(w, detail, mass, sets, walls[k], formation.Weathering, Rng.Mix(blockRoot + (ulong)walls[k].Cell));
            });
            var forms = list.FindAll(e => Landforms.Of(e.Shape));
            var slots = list.FindAll(e => e.Shape == FeatureEdit.SlotCanyon);
            var caves = list.FindAll(e => e.CaveCarve);
            var held = list.FindAll(e => e.Shape == FeatureEdit.Overhang && Features.Overlaps(e, caves, 0));
            var hangs = list.FindAll(e => e.Shape == FeatureEdit.Overhang);
            var groups = new List<List<FeatureEdit>>();
            foreach (var m in blocks) if (m != null) groups.AddRange(m);
            var loose = new bool[groups.Count];
            float sm = NearField.NodeStep(0);
            var index = new BoxIndex();
            foreach (var e in list) index.Add(e);
            Parallel.For(0, groups.Count, g => loose[g] = Leaves(detail, index, groups[g], sm));
            var cut = new BoxIndex();
            var laid = new BoxIndex();
            for (int g = 0; g < groups.Count; g++)
            {
                var group = groups[g];
                if (loose[g]) continue;
                if (group.Exists(e => forms.Exists(f => Features.Overlaps(f, group, 0)) || caves.Exists(c => Features.Overlaps(c, group, 0)) || Features.Overlaps(e, hangs, 0)) || SlotCanyons.Crosses(slots, group)) continue;
                if (group.Exists(e => cut.Hits(e) || e.Kind == FeatureEdit.Carve && laid.Hits(e))) continue;
                foreach (var e in group) (e.Kind == FeatureEdit.Carve ? cut : laid).Add(e);
                list.AddRange(group);
            }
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

            public bool Hits(FeatureEdit e)
            {
                foreach (int q in Ids(e.MinX, e.MinZ, e.MaxX, e.MaxZ))
                {
                    var o = items[q];
                    if (e.MinX < o.MaxX && e.MaxX > o.MinX && e.MinY < o.MaxY && e.MaxY > o.MinY && e.MinZ < o.MaxZ && e.MaxZ > o.MinZ) return true;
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

        static FormationDef WallFormation(GeneratedWorld w, TerrainDetail detail, RockMass mass, Wall face)
        {
            int k = face.X.Length / 2, cell = CellAt(w, face.X[k], face.Z[k]);
            return cell < 0 ? null : mass.FormationAt(cell, detail.Sample(face.X[k], face.Z[k]));
        }

        sealed class Wall
        {
            public float[] X, Z;
            public int Cell;
        }

        sealed class Frame
        {
            public RockMass Mass;
            public Joints Sets;
            public int Body;
            public float Wx, Wz;

            public void At(int cell, float y, out JointSet face, out JointSet end, out JointSet bed) => Sets.Body(Body, Mass.FormationAt(cell, y), Wx, Wz, out face, out end, out bed);

            public float EndM(int cell, float y)
            {
                At(cell, y, out _, out var end, out _);
                return end.SpacingM;
            }

            public float BedM(int cell, float y)
            {
                At(cell, y, out _, out _, out var bed);
                return bed.SpacingM;
            }
        }

        static float Spacing(GeneratedWorld w, TerrainDetail detail, RockMass mass, Frame frame, Wall face, out float spread, out float wear)
        {
            int k = face.X.Length / 2, cell = CellAt(w, face.X[k], face.Z[k]);
            float y = detail.Sample(face.X[k], face.Z[k]), sum = 0f;
            spread = wear = 0f;
            for (int q = -SpacingSteps; q <= SpacingSteps; q++)
            {
                frame.At(cell, y + q * SpacingStepM, out _, out var end, out _);
                sum += end.SpacingM;
                spread += end.Spread;
                wear += w.Materials.RockMaterial(mass.RockAt(cell, y + q * SpacingStepM)).EdgeWear;
            }
            spread /= 2 * SpacingSteps + 1;
            wear /= 2 * SpacingSteps + 1;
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
            int n = w.Config.Size, m = Features.MarginCells + (int)Math.Ceiling(OutMaxM / w.Config.CellMeters) + 1, reach = (int)Math.Ceiling(OutMaxM / w.Config.CellMeters);
            float cm = w.Config.CellMeters;
            var rows = new List<(float Drop, int Cell)>[n];
            Parallel.For(m, n - m, y =>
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

        static float Lerp(float a, float b, float t) => a + (b - a) * t;
    }
}
