using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public partial struct FeatureEdit
    {
        public const int SlabMax = 16, SlabFresh = 0, SlabWorn = 3;
        public const float SlabBackM = 0.125f, SlabFrontM = 6f, SlabDeepM = 24f, SlabYaw = 0.35f, SlabLean = 0.2f, SlabJointM = 8f, SlabStrike = 0.35f, SlabWaveM = 5f, SlabWaveScale = 1f / 26f, SlabRoundM = 4f, SlabStepM = 0.4f, SlabLapM = 0.75f, SlabTalus = 0.6f, SlabMaxMitre = 0.6f, SlabChipM = 2f;
        const float SlabIntact = -1000f, SlabLimitM = 0.25f, SlabProbeM = 1f, SlabSkinM = 0.25f, SlabSlackM = 0.05f;
        internal const float SlabHeapShare = 0.5f, SlabHeapM = 8f;

        static int SlabByte(ulong lo, ulong hi, int k) => (int)((k < 8 ? lo >> (8 * k) : hi >> (8 * (k - 8))) & 255);

        static void SlabByte(ref ulong lo, ref ulong hi, int k, int v)
        {
            if (k < 8) lo = lo & ~(255UL << (8 * k)) | (ulong)v << (8 * k);
            else hi = hi & ~(255UL << (8 * (k - 8))) | (ulong)v << (8 * (k - 8));
        }

        static int SlabNibble(ulong v, int k) => (int)(v >> (4 * k) & 15);

        static ulong SlabNibble(ulong v, int k, int n) => v & ~(15UL << (4 * k)) | (ulong)n << (4 * k);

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

        public void SetSlabLimits(float near, float far) => Step = (int)Math.Round(near / SlabLimitM) + 64 * (int)Math.Round(far / SlabLimitM);

        public struct SlabCut
        {
            public bool Ok, HasUp, HasDown, Shut;
            public float T, U, Q, A, B, Front, Floor, Dip, From, To, Down, Up, Mid, JointA, RiseA, JointB, RiseB, LimitA, LimitB, Face, Lean, Top, EndA, EndB, FaceUp, FaceDown, Len, Chip, ChipU, ChipY;
            public int Corner;
            public float StrikeA, StrikeB;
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

        internal bool SlabNear(float x, float z, float hx, float hz)
        {
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = ex / len, uz = ez / len, px = x - Ax, pz = z - Az, u = px * ux + pz * uz, q = pz * ux - px * uz;
            float along = hx * Math.Abs(ux) + hz * Math.Abs(uz), across = hx * Math.Abs(uz) + hz * Math.Abs(ux), lo = Math.Max(q - across, -T - HoleSpan), hi = Math.Min(q + across, W + HoleSpan);
            return lo <= hi && u + along > Math.Min(D * lo, D * hi) - SlabLapM - HoleSpan - SlabLimit(false) && u - along < len - Math.Min(F * lo, F * hi) + SlabLapM + HoleSpan + SlabLimit(true);
        }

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
            c.StrikeA = SlabStrikeOf(Ax, Az) * c.Q;
            c.StrikeB = SlabStrikeOf(Bx, Bz) * c.Q;
            c.T = t;
            c.U = u;
            c.Ok = true;
            return c;
        }

        void SlabSpan(float x, float z, ref SlabWave wave, out float lo, out float hi, out float open)
        {
            lo = float.MaxValue;
            hi = open = float.MinValue;
            if (!SlabPlan(x, z, out var c, out float u, out float t)) return;
            float dip = wave.At(this, x, z), far = HoleSpan + SlabRoundM;
            bool inside = c.A + c.LimitA < -HoleSpan && c.B + c.LimitB < -HoleSpan && c.Front < -HoleSpan;
            hi = MaxY;
            open = inside ? float.MaxValue : float.MinValue;
            int count = SlabCount;
            for (int k = count - 1; k >= 0; k--)
            {
                float bottom = k > 0 ? SlabTop(k - 1) : S, mid = float.MinValue, half = 0f, chip = SlabChip(k);
                if (SlabCutAt(k))
                {
                    int tilt = SlabByte(TiltLo, TiltHi, k);
                    mid = SlabBack(k) + (tilt / 16 - 7) * (SlabYaw / 7f) * u;
                    half = Math.Abs(tilt % 16 - 7) * (SlabLean / 7f) * 0.5f * (SlabTop(k) - bottom);
                }
                if (open == float.MaxValue && !(c.Q < mid - half + Math.Min(0f, chip) - HoleSpan)) open = k == count - 1 ? float.MinValue : SlabTop(k) + dip + HoleSpan;
                if (c.Q < mid + half + Math.Max(0f, chip) + far) lo = bottom + dip - HoleSpan;
            }
            if (lo == float.MaxValue) { hi = open = float.MinValue; return; }
            float floor = SlabFloor(c.Q, t);
            lo = Math.Max(lo, floor - HoleSpan);
            open = open == float.MaxValue ? floor + HoleSpan : open > float.MinValue ? Math.Max(open, floor + HoleSpan) : open;
        }

        public void SlabColumn(float x, float z, ref SlabWave wave, out float lo, out float hi, out float open) => SlabSpan(x, z, ref wave, out lo, out hi, out open);

        float HoleSpan => 1.25f * R * Blend;

        const uint SlabWaveSeed = 0x3C6EF372u;

        static float SlabStrikeOf(float x, float z) => SlabStrike * ((Hash(SlabWaveSeed, (int)(x * 8f), 99, (int)(z * 8f)) & 255) / 127.5f - 1f);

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

        void SlabBed(ref SlabCut c, float share)
        {
            int k = 0;
            while (k < SlabMax - 1 && SlabByte(TopLo, TopHi, k) <= share && SlabByte(TopLo, TopHi, k) < 255) k++;
            int top = SlabByte(TopLo, TopHi, k);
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
            if (c.Shut) return;
            c.Face = SlabFace(k, c.U, out c.Lean, out c.Mid);
            if (c.HasUp) c.FaceUp = SlabFace(k + 1, c.U, c.Up);
            if (c.HasDown) c.FaceDown = SlabFace(k - 1, c.U, c.Down);
            int chip = SlabByte(ChipLo, ChipHi, k), ends = SlabNibble(Worn, k);
            float leg = 0.5f + 0.3f * (chip >> 3 & 3);
            c.Chip = SlabChip(k);
            c.Corner = chip & 3;
            c.ChipU = 1f / (leg * c.Len);
            c.ChipY = 1f / (leg * (c.Up - c.Down));
            float worn = 2f * CutWornShare * (ends & 3) / SlabWorn, edge = Math.Min(SlabRoundM, worn * 0.5f * (c.Up - c.Down));
            c.Top = c.HasUp ? Math.Max(0f, Math.Min(edge, worn * (c.FaceUp - c.Face - c.Lean * (c.Up - c.Mid)))) : 0f;
            c.EndA = (ends & 4) != 0 ? edge : 0f;
            c.EndB = (ends & 8) != 0 ? edge : 0f;
        }

        public bool SlabReach(ref SlabCut c, float y, out float dist)
        {
            dist = R;
            float bound = Math.Max(c.Front, c.Floor - y);
            if (bound >= HoleSpan) return false;
            y -= c.Dip;
            float share = 255f * (y - S) / H;
            if (!(share >= c.From && share < c.To)) SlabBed(ref c, share);
            if (c.Shut) return false;
            float a = c.A + SlabJoint(c.JointA, c.RiseA, c.LimitA, y - c.Down), b = c.B - SlabJoint(c.JointB, c.RiseB, c.LimitB, y - c.Down), face = c.Face + c.Lean * (y - c.Mid);
            bound = Math.Max(bound, Math.Max(a, b));
            if (bound >= HoleSpan || c.Q >= face + HoleSpan + SlabRoundM + Math.Max(0f, c.Chip) && !(c.HasUp && c.Up - y < HoleSpan) && !(c.HasDown && y - c.Down < HoleSpan)) return false;
            if (c.Chip != 0f) face += c.Chip * Math.Max(0f, 1f - c.ChipU * Math.Max(0f, ((c.Corner & 1) == 0 ? -a : -b) - SlabLapM) - c.ChipY * Math.Max(0f, c.Corner > 1 ? c.Up - y : y - c.Down));
            if (c.Top > 0f) face += CutWear(c.Top, Math.Max(0f, c.Up - y));
            if (c.EndA > 0f) face += CutWear(c.EndA, Math.Max(0f, -a - SlabLapM));
            if (c.EndB > 0f) face += CutWear(c.EndB, Math.Max(0f, -b - SlabLapM));
            float s = c.Q - face;
            bool air = s < 0f;
            float near = Math.Abs(s);
            if (c.HasUp && c.Up - y < near && c.Q < c.FaceUp != air) near = c.Up - y;
            if (c.HasDown && y - c.Down < near && c.Q < c.FaceDown != air) near = y - c.Down;
            s = Math.Max(air ? -near : near, bound);
            dist = s + R - HoleSpan;
            return dist < R;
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
        public const float SeaDropM = 60f, InlandDropM = 60f, MostDropM = 300f, FootJumpM = 40f, NodeDropM = 25f, LineShare = 0.7f, KeepSlope = 1.6f, ClaimM = 260f, MinLineM = 120f, MaxLineM = 480f, FootSlope = 0.8f, FootStepM = 2f, OutMaxM = 46f, BendM = 5f, ChamferM = 14f;
        public const float WidthLoM = 7f, WidthHiM = 26f, SlabWideM = 64f, ThinM = 3f, ThickM = 40f, MergeM = 46f, SeaFootM = 1.2f, SeaNearM = 35f, SeaHeapM = 1.5f, HeapMaxM = 14f, RadiusM = 2f, RimSlackM = 2f, EndM = 4f, ShelterM = 24f, LeanShare = 1.5f, OpenM = 60f, OffM = 42f, SwingM = 9f, FreeM = 2f;
        public const float ZoneGapLoM = 35f, ZoneGapHiM = 110f, ZoneHalfLoM = 9f, ZoneHalfHiM = 30f, ZoneCalm = 0.2f, WedgeFrom = 0.6f, WedgeHalfLoM = 13f, WedgeHalfHiM = 32f, WedgeLoM = 7f, WedgeHiM = 20f, CrackEndM = 3f, CrackMostM = 13f, CrackBendM = 2f, CrackZoneLoM = 35f, CrackZoneHiM = 100f, CrackLeanLo = 0.12f, CrackLeanHi = 0.4f, CrackJogM = 9f, CrackJogShare = 0.6f, CrackOwnM = 2.5f, KeepShare = 0.45f, HeldShare = 0.7f, CornerShare = 0.6f, CornerPush = 0.55f, CornerBreak = 0.55f, UndercutCorner = 1.3f, SeatEveryM = 85f, SeatHalfLoM = 12f, SeatHalfHiM = 30f, SeatLoM = 11f, SeatHiM = 20f, CantileverM = 4f;
        public const int Rounds = 6, WedgeRound = 2, SeatRound = 1, TriesPerKind = 40;

        public static void Place(GeneratedWorld w, TerrainDetail detail, RockMass mass, List<FeatureEdit> list)
        {
            if (w.Sea == null || w.Water == null) return;
            foreach (bool sea in new[] { true, false })
            {
                var face = Tallest(w, detail, sea, list);
                if (face != null) Add(w, detail, mass, face, sea, list);
            }
        }

        sealed class Wall
        {
            public float[] X, Z;
            public float Score;
        }

        static float Slope(TerrainDetail d, float x, float z, float r, out float gx, out float gz)
        {
            gx = (d.Sample(x + r, z) - d.Sample(x - r, z)) / (2f * r);
            gz = (d.Sample(x, z + r) - d.Sample(x, z - r)) / (2f * r);
            return (float)Math.Sqrt(gx * gx + gz * gz);
        }

        static bool Beside(GeneratedWorld w, float x, float z)
        {
            int n = w.Config.Size, i = (int)Math.Round(x / w.Config.CellMeters), j = (int)Math.Round(z / w.Config.CellMeters);
            return i >= 0 && j >= 0 && i < n && j < n && w.Sea[j * n + i];
        }

        static void Foot(TerrainDetail d, float x, float z, float hx, float hz, out float run, out float foot)
        {
            run = 0f;
            foot = d.Sample(x, z);
            for (float s = FootStepM; s <= OutMaxM; s += FootStepM)
            {
                float y = d.Sample(x + s * hx, z + s * hz), far = d.Sample(x + (s + 3f * FootStepM) * hx, z + (s + 3f * FootStepM) * hz);
                run = s;
                foot = y;
                if (s >= 3f * FootStepM && y - far < FootSlope * 3f * FootStepM) return;
            }
        }

        static float Rim(TerrainDetail d, float x, float z, float hx, float hz)
        {
            float top = d.Sample(x, z);
            for (float s = FootStepM; s <= FeatureEdit.SlabDeepM + RadiusM; s += FootStepM) top = Math.Max(top, d.Sample(x - s * hx, z - s * hz));
            return top;
        }

        static Wall Tallest(GeneratedWorld w, TerrainDetail detail, bool sea, List<FeatureEdit> taken)
        {
            int n = w.Config.Size, m = Features.MarginCells + (int)Math.Ceiling(OutMaxM / w.Config.CellMeters) + 1, reach = (int)Math.Ceiling(OutMaxM / w.Config.CellMeters);
            float cm = w.Config.CellMeters;
            var seeds = new List<(float Drop, int Cell)>();
            for (int y = m; y < n - m; y++)
                for (int x = m; x < n - m; x++)
                {
                    int i = y * n + x;
                    float gx = (w.Height[i + 1] - w.Height[i - 1]) / (2f * cm), gz = (w.Height[i + n] - w.Height[i - n]) / (2f * cm), g = (float)Math.Sqrt(gx * gx + gz * gz);
                    if (g < 2f * KeepSlope || !Features.Dry(w, i)) continue;
                    int ox = (int)Math.Round(x - reach * gx / g), oz = (int)Math.Round(y - reach * gz / g), rx = (int)Math.Round(x + 2f * gx / g), rz = (int)Math.Round(y + 2f * gz / g);
                    int o = oz * n + ox;
                    if (w.Sea[o] != sea || !sea && !Features.Dry(w, o) || w.Sketch?.Landmark != null && w.Sketch.Landmark[i]) continue;
                    float drop = w.Height[rz * n + rx] - Math.Max(0f, w.Height[o]);
                    if (drop >= (sea ? SeaDropM : InlandDropM)) seeds.Add((drop, i));
                }
            seeds.Sort((a, b) => a.Drop != b.Drop ? b.Drop.CompareTo(a.Drop) : a.Cell.CompareTo(b.Cell));
            var tried = new List<(float X, float Z)>();
            Wall best = null;
            foreach (var s in seeds)
            {
                if (tried.Count >= TriesPerKind) break;
                float x = s.Cell % n * cm, z = s.Cell / n * cm;
                bool near = false;
                foreach (var t in tried) near |= (t.X - x) * (t.X - x) + (t.Z - z) * (t.Z - z) < ClaimM * ClaimM;
                if (near) continue;
                tried.Add((x, z));
                var wall = Trace(w, detail, sea, x, z, taken);
                if (wall != null && (best == null || wall.Score > best.Score)) best = wall;
            }
            return best;
        }

        static Wall Trace(GeneratedWorld w, TerrainDetail detail, bool sea, float x, float z, List<FeatureEdit> taken)
        {
            if (Slope(detail, x, z, w.Config.CellMeters, out float gx, out float gz) is var g && g <= 0f) return null;
            Foot(detail, x, z, -gx / g, -gz / g, out _, out float foot);
            float level = foot + LineShare * (Rim(detail, x, z, -gx / g, -gz / g) - foot);
            if (!Cliffs.OnContour(detail, level, ref x, ref z, gx / g, gz / g, KeepSlope)) return null;
            int most = (int)(0.5f * MaxLineM / Cliffs.StepM);
            bool Keep(int i) => Features.Dry(w, i);
            var back = Cliffs.Trace(w, detail, level, x, z, -1f, most, KeepSlope, Keep);
            var on = Cliffs.Trace(w, detail, level, x, z, 1f, most, KeepSlope, Keep);
            var px = new List<float>();
            var pz = new List<float>();
            for (int k = back.Count - 2; k >= 0; k -= 2) { px.Add(back[k]); pz.Add(back[k + 1]); }
            int start = px.Count;
            px.Add(x); pz.Add(z);
            for (int k = 0; k < on.Count; k += 2) { px.Add(on[k]); pz.Add(on[k + 1]); }
            int from = start, to = start;
            float score = 0f;
            float last = foot;
            while (from > 0 && Good(from - 1)) from--;
            last = foot;
            while (to + 1 < px.Count && Good(to + 1)) to++;
            bool Good(int k)
            {
                if (Slope(detail, px[k], pz[k], w.Config.CellMeters, out float sx, out float sz) is var sl && sl <= 0f) return false;
                float hx = -sx / sl, hz = -sz / sl;
                Foot(detail, px[k], pz[k], hx, hz, out float run, out float low);
                float drop = Rim(detail, px[k], pz[k], hx, hz) - low, ox = px[k] + (run + 12f) * hx, oz = pz[k] + (run + 12f) * hz;
                if (drop < NodeDropM || drop > MostDropM || run >= OutMaxM || Math.Abs(low - last) > FootJumpM || (Beside(w, ox, oz) || Beside(w, ox + SeaNearM * hx, oz + SeaNearM * hz)) != sea || !sea && !Features.DryAt(w, ox / w.Config.CellMeters, oz / w.Config.CellMeters)) return false;
                foreach (var e in taken)
                    if (e.Shape != FeatureEdit.Overhang && e.MinX < px[k] + OutMaxM && e.MaxX > px[k] - OutMaxM && e.MinZ < pz[k] + OutMaxM && e.MaxZ > pz[k] - OutMaxM) return false;
                last = low;
                score += drop * Cliffs.StepM;
                return true;
            }
            if ((to - from) * Cliffs.StepM < MinLineM) return null;
            return new Wall { X = px.GetRange(from, to - from + 1).ToArray(), Z = pz.GetRange(from, to - from + 1).ToArray(), Score = score };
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

        struct Joint { public float X, Z, Hx, Hz, Mitre, Foot, Out, Heap, Along, Dip; }

        static float Width(ref Rng r)
        {
            float u = r.NextFloat();
            return WidthLoM + (WidthHiM - WidthLoM) * u * u;
        }

        static List<Joint> Joints(Wall f, ref Rng r)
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
                for (float at = 0f; at < len - 0.5f * WidthLoM || at == 0f; at += Width(ref r)) list.Add(new Joint { X = cx[k] + dx * at / len, Z = cz[k] + dz * at / len });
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
                b.Mitre = Math.Max(-FeatureEdit.SlabMaxMitre, Math.Min(FeatureEdit.SlabMaxMitre, (ax * bz - az * bx) / den));
                b.Hx = (az + bz) / den;
                b.Hz = -(ax + bx) / den;
                list[k] = b;
            }
            return list;
        }

        sealed class Block { public int From, To, Low, High, Last; public bool Cut; public float Back, Strength, Thick, Wide, Yaw, Lean, Firm, Mid, Level;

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
            public Block[,] At;
            public float[,] Skin, Reach;
            public float[] Limit, Deep, Inset, Act, Fallen, Along, Len, Bed;
            public float[,,] Edge;
            public Chip[,] Chips;
            public float Bottom;
            public int Cols, Beds;

            public int Nibble(int k, int b, int end) => (int)Math.Round(7f * Edge[k, b, end] / Limit[k]);

            public void Push(int k, int b, int end, float by)
            {
                float at = Math.Max(-Limit[k], Math.Min(Limit[k], Edge[k, b, end] + by));
                if (k > 0) at = Math.Max(at, Edge[k - 1, b, end] - (1f - KeepShare) * Len[k - 1]);
                if (k < Cols) at = Math.Min(at, Edge[k + 1, b, end] + (1f - KeepShare) * Len[k]);
                Edge[k, b, end] = Math.Max(-Limit[k], Math.Min(Limit[k], at));
            }

            public float Lo(int b) => b > 0 ? Bed[b - 1] : Bottom;
            public float Level(int b) => 0.5f * (Lo(b) + Bed[b]);
            public float Cut(int c, int b, float u) => At[c, b].Back + At[c, b].Yaw * FeatureEdit.SlabYaw * (u - At[c, b].Mid) + At[c, b].Lean * FeatureEdit.SlabLean * (Level(b) - At[c, b].Level);
            public float Back(int c, int b) => At[c, b].Cut ? Math.Max(Skin[c, b], Cut(c, b, Along[c] + 0.5f * Len[c])) : Skin[c, b];
        }

        static void Add(GeneratedWorld w, TerrainDetail detail, RockMass mass, Wall face, bool sea, List<FeatureEdit> list)
        {
            var r = Rng.Stream(w.Config.Seed, sea ? "rock-slabs-sea" : "rock-slabs");
            var joints = Joints(face, ref r);
            int n = w.Config.Size, cols = joints.Count - 1;
            float cm = w.Config.CellMeters;
            for (int k = 0; k <= cols; k++)
            {
                var j = joints[k];
                float l = (float)Math.Sqrt(j.Hx * j.Hx + j.Hz * j.Hz);
                Foot(detail, j.X, j.Z, j.Hx / l, j.Hz / l, out j.Out, out j.Foot);
                if (k > 0) j.Along = joints[k - 1].Along + Length(joints, k - 1);
                if (sea) j.Foot = Math.Max(SeaFootM, j.Foot);
                joints[k] = j;
            }
            var cell = new int[cols];
            var rim = new float[cols];
            var low = new float[cols];
            var deep = new float[cols];
            var inset = new float[cols];
            float bottom = float.MaxValue, top = float.MinValue, most = 0f;
            for (int c = 0; c < cols; c++)
            {
                Joint a = joints[c], b = joints[c + 1];
                float ex = b.X - a.X, ez = b.Z - a.Z, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = ex / len, uz = ez / len, x = 0.5f * (a.X + b.X), z = 0.5f * (a.Z + b.Z);
                cell[c] = Math.Max(0, Math.Min(n * n - 1, (int)Math.Round((z + 8f * ux) / cm) * n + (int)Math.Round((x - 8f * uz) / cm)));
                rim[c] = Math.Max(Rim(detail, x, z, uz, -ux), Math.Max(Rim(detail, a.X, a.Z, uz, -ux), Rim(detail, b.X, b.Z, uz, -ux))) + RimSlackM;
                low[c] = Math.Min(a.Foot, b.Foot);
                float close = a.Mitre + b.Mitre;
                deep[c] = close > 0f ? Math.Min(FeatureEdit.SlabDeepM, (len - 2f) / close) : FeatureEdit.SlabDeepM;
                for (int k = 0; k < face.X.Length; k++)
                {
                    float px = face.X[k] - a.X, pz = face.Z[k] - a.Z, u = px * ux + pz * uz;
                    if (u >= 0f && u <= len) inset[c] = Math.Max(inset[c], pz * ux - px * uz);
                }
                inset[c] = Math.Min(inset[c], BendM);
                bottom = Math.Min(bottom, low[c]);
                top = Math.Max(top, rim[c]);
            }
            float first = mass.Offset(cell[cols / 2]), wx = joints[cols].X - joints[0].X, wz = joints[cols].Z - joints[0].Z, wide = (float)Math.Sqrt(wx * wx + wz * wz);
            wx /= wide;
            wz /= wide;
            double su = 0, sd = 0, suu = 0, sud = 0;
            for (int c = 0; c < cols; c++)
            {
                double u = (0.5f * (joints[c].X + joints[c + 1].X) - joints[0].X) * wx + (0.5f * (joints[c].Z + joints[c + 1].Z) - joints[0].Z) * wz, d = first - mass.Offset(cell[c]);
                su += u;
                sd += d;
                suu += u * u;
                sud += u * d;
            }
            double spread = suu - su * su / cols, tilt = spread > 1 ? (sud - su * sd / cols) / spread : 0;
            float px0 = (float)(tilt * wx), pz0 = (float)(tilt * wz), level = (float)((sd - tilt * su) / cols) - px0 * joints[0].X - pz0 * joints[0].Z;
            for (int k = 0; k <= cols; k++)
            {
                var j = joints[k];
                j.Dip = level + px0 * j.X + pz0 * j.Z;
                joints[k] = j;
                most = Math.Max(most, Math.Abs(j.Dip));
            }
            bottom -= most + 0.5f * FeatureEdit.SlabWaveM;
            top += most + 0.5f * FeatureEdit.SlabWaveM;
            var beds = Beds(w, mass, cell[cols / 2], bottom, top, ref r);
            var stack = new Stack { At = new Block[cols, beds.Count], Skin = new float[cols, beds.Count], Reach = new float[cols, beds.Count], Limit = new float[cols + 1], Deep = deep, Inset = inset, Act = Activity(joints, ref r), Fallen = new float[cols], Along = new float[cols], Len = new float[cols], Bed = beds.ToArray(), Edge = new float[cols + 1, beds.Count, 2], Chips = new Chip[cols, beds.Count], Bottom = bottom, Cols = cols, Beds = beds.Count };
            for (int c = 0; c < cols; c++)
            {
                stack.Along[c] = joints[c].Along;
                stack.Len[c] = Length(joints, c);
                Skin(detail, joints[c], joints[c + 1], c, stack);
            }
            var blocks = Blocks(w, mass, cell, joints, stack, ref r);
            Cracks(joints, stack, ref r);
            Fail(blocks, stack, sea, ref r);
            for (int k = 0; k <= cols; k++)
            {
                var j = joints[k];
                float area = 0.5f * (stack.Fallen[Math.Max(0, k - 1)] + stack.Fallen[Math.Min(cols - 1, k)]);
                j.Heap = sea ? SeaHeapM : Math.Min(HeapMaxM, FeatureEdit.SlabHeap(area));
                joints[k] = j;
            }
            var made = new List<FeatureEdit>();
            for (int c = 0; c < cols; c++)
            {
                bool any = false;
                for (int b = 0; b < beds.Count; b++) any |= stack.At[c, b].Cut;
                if (any) made.Add(Column(joints, top, c, stack, px0, pz0, level));
            }
            list.RemoveAll(e => e.Shape == FeatureEdit.Overhang && Features.Overlaps(e, made, 0));
            list.AddRange(made);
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
            for (int b = 0; b < s.Beds; b++)
                for (int k = 1; k < 6; k++) firm[b] += 0.2f * Math.Min(1f, RockMass.Hold(w.Config, mass.Hardness(cell[s.Cols / 2], s.Lo(b) + k / 6f * (s.Bed[b] - s.Lo(b)))));
            for (int b = 0; b < s.Beds; b++)
                for (int c = 0; c < s.Cols; c++)
                {
                    if (s.At[c, b] != null) continue;
                    float u = r.NextFloat(), v = r.NextFloat(), want = Math.Min(SlabWideM, WidthLoM + SlabWideM * firm[b] * firm[b] * u * u * u + 0.5f * (s.Bed[b] - s.Lo(b)) * v);
                    var k = new Block { From = c, To = c + 1, Low = b, High = b + 1, Wide = s.Len[c], Last = -1, Firm = firm[b], Strength = (0.3f + firm[b]) * r.Range(0.55f, 1.5f) };
                    while (k.To < s.Cols && s.At[k.To, b] == null && k.Wide + 0.5f * s.Len[k.To] < want && Math.Abs(joints[k.To].Mitre) < 0.15f) k.Wide += s.Len[k.To++];
                    while (k.High < s.Beds && Math.Min(firm[b], firm[k.High]) >= 0.4f && s.Bed[k.High] - s.Lo(b) <= MergeM && r.NextFloat() < 0.5f + 0.35f * firm[b])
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

        static List<float> Beds(GeneratedWorld w, RockMass mass, int cell, float bottom, float top, ref Rng r)
        {
            var beds = new List<float>();
            for (float from = bottom; from < top;)
            {
                float hold = 0f, y = from + ThinM;
                for (int k = 1; k <= 5; k++) hold += 0.2f * Math.Min(1f, RockMass.Hold(w.Config, mass.Hardness(cell, from + k)));
                float u = r.NextFloat(), want = Math.Min(ThickM, ThinM + (6f + 34f * hold) * u * u);
                bool firm = hold >= w.Config.StandHold;
                for (; y < from + want; y += 1f)
                    if (RockMass.Hold(w.Config, mass.Hardness(cell, y)) >= w.Config.StandHold != firm) break;
                from = top - y < ThinM ? top : y;
                beds.Add(from);
            }
            while (beds.Count > FeatureEdit.SlabMax)
            {
                int at = -1;
                for (int k = 0; k < 8 && at < 0; k++)
                {
                    int q = (int)(r.NextFloat() * (beds.Count - 1));
                    if (beds[q + 1] - (q > 0 ? beds[q - 1] : bottom) <= ThickM) at = q;
                }
                if (at < 0) at = 0;
                beds.RemoveAt(at);
            }
            return beds;
        }

        static void Fail(List<Block> blocks, Stack s, bool sea, ref Rng r)
        {
            var notch = new float[s.Cols];
            var plane = new float[s.Cols];
            for (int c = 0; c < s.Cols;)
            {
                float from = s.Along[c], run = r.Range(2f, 5f) * WidthHiM, most = 0f;
                int to = c;
                for (; to < s.Cols && s.Along[to] < from + run; to++) most = Math.Max(most, s.Inset[to]);
                for (; c < to; c++) plane[c] = most;
            }
            float swing = r.Range(0.35f, 0.9f), counter = -r.Range(0.35f, 0.9f);
            for (int round = 0; round < Rounds; round++)
            {
                if (round == WedgeRound) Wedges(s, round, ref r);
                if (round == SeatRound) Seats(s, round, ref r);
                foreach (var b in blocks)
                {
                    float under = 0f, load = 0f, act = 0f, own = 0f, rest = 0f, start = float.MinValue;
                    for (int c = b.From; c < b.To; c++)
                    {
                        float part = s.Len[c] / b.Wide, back = s.Back(c, b.Low), below, sum, thick = 1f;
                        act += s.Act[c] * part;
                        own += back * part;
                        rest += plane[c] * part;
                        start = Math.Max(start, back);
                        if (b.Low > 0) below = s.Back(c, b.Low - 1);
                        else
                        {
                            notch[c] += s.Act[c] * (sea ? 3f : 2f) * (1.2f - b.Firm) * r.NextFloat();
                            below = back + notch[c];
                        }
                        sum = below;
                        for (int q = 0; q < b.Low; q++) { float t = s.Bed[q] - s.Lo(q); sum += s.Back(c, q) * t; thick += t; }
                        under += Math.Max(below - back, LeanShare * (sum / thick - back)) * part;
                        for (int q = b.High; q < s.Beds; q++) if (s.Back(c, q) < back + 1f) load += (s.Bed[q] - s.Lo(q)) * part;
                    }
                    float roll = r.NextFloat(), size = r.NextFloat(), turn = r.NextFloat(), tip = r.Range(-1f, 1f), jitter = r.Range(-0.2f, 0.2f);
                    if (act < 0.01f || start >= OpenM - 1f) continue;
                    if (!b.Cut)
                    {
                        if (round > 1 || roll > 5f * act) continue;
                        b.Cut = true;
                        b.Back = rest * Math.Min(1f, act / ZoneCalm) + (roll < act ? 2f * size * size : 0f);
                        b.Last = 0;
                        for (int c = b.From; c < b.To; c++) Drop(s, c, b);
                        continue;
                    }
                    b.Back += (0.25f + act) * Math.Max(0f, 1f - own / ShelterM) * (1f - b.Firm) * (1f - b.Firm) * (1f - b.Firm) * 5f * r.NextFloat() * (b.Low > 0 ? 1f : 0.4f);
                    int free = 0;
                    if (b.From > 0 && s.Back(b.From - 1, b.Low) > own + FreeM) free++;
                    if (b.To < s.Cols && s.Back(b.To, b.Low) > own + FreeM) free++;
                    float carry = b.Strength * (1.2f + 0.12f * b.Thick) * (1.15f - 0.25f * free) / (0.4f + 1.6f * act), press = load / 100f, bare = Math.Max(0f, 1f - own / ShelterM);
                    if (under * Math.Abs(under) <= CantileverM * carry && roll >= act * act * (0.14f + 0.14f * free + 0.06f * press + 0.2f * (1f - b.Firm))) continue;
                    float most = Math.Min(20f, 4f + 0.5f * b.Thick + 0.12f * b.Wide), depth = bare * (1.2f + most * size * size * size * (0.5f + act)), lim = Math.Min(1f, SwingM / (FeatureEdit.SlabYaw * b.Wide));
                    b.Set(s, own + Math.Max(depth, bare * Math.Min(SeatHiM, under) * (0.55f + 0.4f * size)), round);
                    b.Yaw = Math.Max(-lim, Math.Min(lim, (turn < 0.45f ? 0f : turn < 0.72f ? swing : counter) + jitter));
                    b.Lean = Math.Max(-1f, Math.Min(1f, tip * tip * tip + 0.15f));
                    for (int c = b.From; c < b.To; c++)
                    {
                        Drop(s, c, b);
                        if (b.Low == 0) notch[c] = 0f;
                    }
                }
                if (round > 0) Corners(blocks, s, round, ref r);
            }
        }

        static void Cracks(List<Joint> joints, Stack s, ref Rng r)
        {
            for (int k = 0; k <= s.Cols; k++) s.Limit[k] = k == 0 || k == s.Cols ? CrackEndM : FeatureEdit.SlabLimitOf(CrackMostM, CrackBendM / Math.Max(0.01f, Math.Abs(joints[k].Mitre)));
            var lean = new float[s.Cols + 1];
            float way = r.NextFloat() < 0.5f ? 1f : -1f;
            for (int k = 0; k <= s.Cols;)
            {
                float to = s.Along[Math.Min(k, s.Cols - 1)] + r.Range(CrackZoneLoM, CrackZoneHiM), tilt = way * r.Range(CrackLeanLo, CrackLeanHi);
                for (; k <= s.Cols && (k == s.Cols || s.Along[k] < to); k++) lean[k] = tilt;
                way = -way;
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
                    if (n < 0 || n >= s.Cols || v < 0 || s.Act[c] < 0.01f || s.Skin[c, q] >= OpenM - 1f || s.Skin[n, q] >= OpenM - 1f) continue;
                    float own = s.Back(c, q), beside = s.Back(n, q) - own, past = v < s.Beds ? s.Back(c, v) - own : beside, act = Math.Max(s.Act[c], s.Act[n]), least = Math.Min(Math.Abs(beside), Math.Abs(past));
                    bool free = beside > FreeM && past > FreeM, held = beside < -FreeM && past < -FreeM && b.Cut;
                    var chip = s.Chips[c, q];
                    if (chip.Depth > 0 && chip.Corner == corner && chip.Left != held) s.Chips[c, q] = chip = default;
                    if (!free && !held) continue;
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
                float mid = s.Along[at] + 0.5f * s.Len[at], half = r.Range(SeatHalfLoM, SeatHalfHiM), depth = r.Range(SeatLoM, SeatHiM), tall = s.Bed[s.Beds - 1] - s.Bottom, least = float.MaxValue;
                used.Add(s.Along[at]);
                int bed = -1;
                for (int b = 0; b < s.Beds; b++)
                {
                    float level = (s.Level(b) - s.Bottom) / tall, firm = s.At[at, b].Firm + r.Range(0f, 0.15f);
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
                    k.Set(s, Math.Max(s.Inset[c], s.Back(c, bed)) + depth * (1f - off * off), round);
                    k.Yaw = 0f;
                    for (int q = k.From; q < k.To; q++) Drop(s, q, k);
                }
            }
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
                float mid = s.Along[c] + 0.5f * s.Len[c], half = r.Range(WedgeHalfLoM, WedgeHalfHiM), depth = Math.Min(r.Range(WedgeLoM, WedgeHiM), half), from = r.NextFloat() * 0.45f;
                int low = (int)(from * s.Beds);
                var seen = new HashSet<Block>();
                for (int q = 0; q < s.Cols; q++)
                    for (int b = low; b < s.Beds; b++)
                    {
                        var k = s.At[q, b];
                        float off = k.Mid - mid;
                        if (Math.Abs(off) >= half || k.Low < low || s.Skin[q, b] >= OpenM - 1f || !seen.Add(k)) continue;
                        float own = 0f;
                        for (int i = k.From; i < k.To; i++) own = Math.Max(own, Math.Max(s.Inset[i], s.Back(i, k.Low)));
                        k.Back = Math.Min(own, Math.Max(s.Inset[c], s.Skin[c, b])) + depth * (1f - Math.Abs(off) / half);
                        k.Yaw = Math.Max(-1f, Math.Min(1f, -Math.Sign(off) * depth / (half * FeatureEdit.SlabYaw)));
                        k.Lean = 0.15f;
                        k.Cut = true;
                        k.Last = round;
                        for (int i = k.From; i < k.To; i++) Drop(s, i, k);
                    }
            }
        }

        static FeatureEdit Column(List<Joint> joints, float top, int c, Stack s, float dipX, float dipZ, float level)
        {
            Joint a = joints[c], b = joints[c + 1];
            var e = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Slabs, R = RadiusM, Ax = a.X, Ay = a.Foot, Az = a.Z, Bx = b.X, By = b.Foot, Bz = b.Z, D = a.Mitre, F = b.Mitre, Bed = a.Heap, Above = b.Heap };
            e.S = s.Bottom + level;
            e.H = top - s.Bottom;
            e.P = dipX;
            e.Coarse = dipZ;
            float near = s.Limit[c], far = s.Limit[c + 1], half = 0.5f * s.Len[c] + Math.Max(near, far);
            e.SetSlabLimits(near, far);
            for (int q = 0; q < s.Beds; q++)
            {
                var k = s.At[c, q];
                var chip = s.Chips[c, q];
                float peak = level + (q == s.Beds - 1 ? top : s.Bed[q]), thick = s.Bed[q] - s.Lo(q);
                if (!k.Cut) e.LeaveSlab(q, peak);
                else
                {
                    e.T = Math.Max(e.T, EndM - s.Reach[c, q]);
                    float lean = FeatureEdit.SlabLean * 0.5f * thick * Math.Abs(k.Lean), back = Math.Max(0f, Math.Min(s.Deep[c] - FeatureEdit.SlabYaw * Math.Abs(k.Yaw) * half, s.Cut(c, q, s.Along[c] + 0.5f * s.Len[c])));
                    e.SetSlab(q, peak, back, k.Yaw, k.Lean);
                    e.SetSlabEnds(q, Math.Min(FeatureEdit.SlabWorn, (Rounds - 1 - k.Last + 1) / 2), Proud(s, c, c - 1, q, s.Along[c]), Proud(s, c, c + 1, q, s.Along[c] + s.Len[c]));
                    e.W = Math.Max(e.W, back + FeatureEdit.SlabYaw * Math.Abs(k.Yaw) * half + lean + FeatureEdit.SlabRoundM + (chip.Left ? 0f : FeatureEdit.SlabChipM * chip.Depth));
                    e.SetSlabChip(q, chip.Corner, chip.Left, chip.Leg, chip.Depth);
                }
                e.SetSlabJoint(q, s.Nibble(c, q, 0), s.Nibble(c, q, 1), s.Nibble(c + 1, q, 0), s.Nibble(c + 1, q, 1));
            }
            float reach = Math.Max(e.W, e.T), m = Math.Max(Math.Abs(e.D), Math.Abs(e.F));
            e.N = reach * (float)Math.Sqrt(1f + m * m) + Math.Max(near, far);
            return e;
        }

        static bool Proud(Stack s, int c, int other, int q, float u)
            => other >= 0 && other < s.Cols && s.At[other, q] != s.At[c, q] && s.At[other, q].Cut && s.Cut(other, q, u) > s.Cut(c, q, u) + FeatureEdit.SlabStepM;
    }
}
