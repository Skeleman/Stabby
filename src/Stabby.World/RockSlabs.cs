using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public partial struct FeatureEdit
    {
        public const int SlabMax = 16;
        public const float SlabBackM = 0.125f, SlabFrontM = 6f, SlabDeepM = 24f, SlabYaw = 0.35f, SlabLean = 0.2f, SlabJointM = 5f, SlabJointLean = 0.3f, SlabWaveM = 5f, SlabWaveScale = 1f / 26f, SlabBrow = 0.8f, SlabBrowM = 4f, SlabBrowShare = 0.22f, SlabLapM = 0.75f, SlabTalus = 0.6f, SlabMaxMitre = 0.6f;

        static int SlabByte(ulong lo, ulong hi, int k) => (int)((k < 8 ? lo >> (8 * k) : hi >> (8 * (k - 8))) & 255);

        static void SlabByte(ref ulong lo, ref ulong hi, int k, int v)
        {
            if (k < 8) lo = lo & ~(255UL << (8 * k)) | (ulong)v << (8 * k);
            else hi = hi & ~(255UL << (8 * (k - 8))) | (ulong)v << (8 * (k - 8));
        }

        public float SlabTop(int k) => S + H * SlabByte(TopLo, TopHi, k) / 255f;
        public float SlabBack(int k) => SlabBackM * SlabByte(BackLo, BackHi, k) - SlabFrontM;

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
        }

        public struct SlabCut
        {
            public bool Ok, HasUp, HasDown;
            public float U, Q, A, B, Front, Floor, Dip, From, To, Down, Up, Mid, JointA, RiseA, JointB, RiseB, Face, Lean, BrowAt, FaceUp, FaceDown;
        }

        public SlabCut SlabAt(float x, float z)
        {
            var c = new SlabCut();
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = ex / len, uz = ez / len, px = x - Ax, pz = z - Az;
            float u = px * ux + pz * uz, q = pz * ux - px * uz;
            c.A = D * q - u - SlabLapM;
            c.B = u - len + F * q - SlabLapM;
            c.Front = -q - T;
            if (Math.Max(c.A, c.B) >= HoleSpan + SlabJointM || c.Front >= HoleSpan || q >= W + HoleSpan) return c;
            float t = Math.Max(0f, Math.Min(1f, u / len)), heap = Lerp(Bed, Above, t);
            c.U = u - 0.5f * len;
            c.Q = q;
            c.Floor = Lerp(Ay, By, t) + Math.Max(0f, Math.Min(heap, heap + SlabTalus * q));
            c.Dip = Lerp(P, Coarse, t) + SlabWaveM * (Value(SlabWaveSeed, x * SlabWaveScale, 0.5f, z * SlabWaveScale) - 0.5f);
            c.Ok = true;
            return c;
        }

        float HoleSpan => 1.25f * R * Blend;

        const uint SlabWaveSeed = 0x3C6EF372u;

        static void SlabJoint(float x, float z, int k, out float joint, out float rise)
        {
            uint h = Hash(SlabWaveSeed, (int)(x * 8f), k, (int)(z * 8f));
            joint = SlabJointM * 0.6f * ((h & 255) / 127.5f - 1f);
            rise = SlabJointLean * ((h >> 8 & 255) / 127.5f - 1f);
        }

        static float SlabJoint(float joint, float rise, float y) => Math.Max(-SlabJointM, Math.Min(SlabJointM, joint + rise * y));

        void SlabFace(int k, float u, out float face, out float lean, out float mid, out float browAt)
        {
            int tilt = SlabByte(TiltLo, TiltHi, k);
            float lo = k > 0 ? SlabTop(k - 1) : S, top = SlabTop(k);
            face = SlabBack(k) + (tilt / 16 - 7) * (SlabYaw / 7f) * u;
            lean = (tilt % 16 - 7) * (SlabLean / 7f);
            mid = 0.5f * (lo + top);
            browAt = top - Math.Min(SlabBrowM, SlabBrowShare * (top - lo));
        }

        static float SlabFace(float face, float lean, float mid, float browAt, float y) => face + lean * (y - mid) + SlabBrow * Math.Max(0f, y - browAt);

        float SlabFace(int k, float u, float y)
        {
            SlabFace(k, u, out float face, out float lean, out float mid, out float browAt);
            return SlabFace(face, lean, mid, browAt, y);
        }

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
            SlabJoint(Ax, Az, k, out c.JointA, out c.RiseA);
            SlabJoint(Bx, Bz, k, out c.JointB, out c.RiseB);
            SlabFace(k, c.U, out c.Face, out c.Lean, out c.Mid, out c.BrowAt);
            if (c.HasUp) c.FaceUp = SlabFace(k + 1, c.U, c.Up);
            if (c.HasDown) c.FaceDown = SlabFace(k - 1, c.U, c.Down);
        }

        public bool SlabReach(ref SlabCut c, float y, out float dist)
        {
            dist = R;
            float bound = Math.Max(c.Front, c.Floor - y);
            if (bound >= HoleSpan) return false;
            y -= c.Dip;
            float share = 255f * (y - S) / H;
            if (!(share >= c.From && share < c.To)) SlabBed(ref c, share);
            bound = Math.Max(bound, Math.Max(c.A + SlabJoint(c.JointA, c.RiseA, y - c.Mid), c.B - SlabJoint(c.JointB, c.RiseB, y - c.Mid)));
            if (bound >= HoleSpan) return false;
            float s = c.Q - SlabFace(c.Face, c.Lean, c.Mid, c.BrowAt, y);
            bool air = s < 0f;
            float near = Math.Abs(s);
            if (c.HasUp && c.Up - y < near && c.Q < c.FaceUp != air) near = c.Up - y;
            if (c.HasDown && y - c.Down < near && c.Q < c.FaceDown != air) near = y - c.Down;
            s = Math.Max(air ? -near : near, bound);
            dist = s + R - HoleSpan;
            return dist < R;
        }
    }

    public static class RockSlabs
    {
        public const float SeaDropM = 60f, InlandDropM = 60f, MostDropM = 300f, FootJumpM = 40f, NodeDropM = 25f, LineShare = 0.7f, KeepSlope = 1.6f, ClaimM = 260f, MinLineM = 120f, MaxLineM = 480f, FootSlope = 0.8f, FootStepM = 2f, OutMaxM = 46f, BendM = 5f, ChamferM = 14f;
        public const float WidthLoM = 10f, WidthHiM = 18f, SlabWideM = 60f, ThinM = 3f, ThickM = 40f, SeaFootM = 1.2f, SeaNearM = 35f, SeaHeapM = 1.5f, HeapMaxM = 14f, RadiusM = 2f, RimSlackM = 2f, EndM = 4f, ShelterM = 22f, LeanShare = 1.5f, TaperM = 36f;
        public const int Rounds = 5, TriesPerKind = 40;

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
                for (float at = 0f; at < len - 0.5f * WidthLoM || at == 0f; at += r.Range(WidthLoM, WidthHiM)) list.Add(new Joint { X = cx[k] + dx * at / len, Z = cz[k] + dz * at / len });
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

        sealed class Block { public int From, To, Bed; public float Back, Strength, Thick, Wide, Yaw, Lean, Firm, Mid; }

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
            float first = mass.Offset(cell[cols / 2]);
            for (int k = 0; k <= cols; k++)
            {
                var j = joints[k];
                j.Dip = first - 0.5f * (mass.Offset(cell[Math.Max(0, k - 1)]) + mass.Offset(cell[Math.Min(cols - 1, k)]));
                joints[k] = j;
                most = Math.Max(most, Math.Abs(j.Dip));
            }
            bottom -= most + 0.5f * FeatureEdit.SlabWaveM;
            top += most + 0.5f * FeatureEdit.SlabWaveM;
            var beds = Beds(w, mass, cell[cols / 2], bottom, top, ref r);
            var at = new Block[cols, beds.Count];
            var blocks = new List<Block>();
            for (int b = 0; b < beds.Count; b++)
                for (int c = 0; c < cols;)
                {
                    float lo = b > 0 ? beds[b - 1] : bottom, thick = beds[b] - lo, firm = Math.Min(1f, RockMass.Hold(w.Config, mass.Hardness(cell[c], 0.5f * (lo + beds[b]))));
                    float want = Math.Max(WidthLoM, Math.Min(SlabWideM, thick * r.Range(0.7f, 2f + firm)));
                    var k = new Block { From = c, Bed = b, Thick = thick, Firm = firm, Strength = (0.3f + firm) * r.Range(0.55f, 1.5f), Yaw = r.Range(-1f, 1f), Lean = r.Range(-1f, 1f) };
                    while (c < cols && (k.Wide == 0f || k.Wide + 0.5f * Length(joints, c) < want && Math.Abs(joints[c].Mitre) < 0.15f))
                    {
                        k.Back = Math.Max(k.Back, inset[c]);
                        k.Wide += Length(joints, c);
                        at[c++, b] = k;
                    }
                    k.To = c;
                    k.Mid = 0.5f * (joints[k.From].Along + joints[c].Along);
                    blocks.Add(k);
                }
            var fallen = new float[cols];
            Fail(blocks, at, joints, deep, sea, fallen, ref r);
            for (int k = 0; k <= cols; k++)
            {
                var j = joints[k];
                float area = 0.5f * (fallen[Math.Max(0, k - 1)] + fallen[Math.Min(cols - 1, k)]);
                j.Heap = sea ? SeaHeapM : Math.Min(HeapMaxM, (float)Math.Sqrt(2f * FeatureEdit.SlabTalus * 0.5f * area));
                joints[k] = j;
            }
            var made = new List<FeatureEdit>();
            for (int c = 0; c < cols; c++) made.Add(Column(joints[c], joints[c + 1], bottom, top, deep[c], Math.Min(1f, Math.Min(joints[c].Along + 0.5f * Length(joints, c), joints[cols].Along - joints[c].Along - 0.5f * Length(joints, c)) / TaperM), c, at, beds));
            list.RemoveAll(e => e.Shape == FeatureEdit.Overhang && Features.Overlaps(e, made, 0));
            list.AddRange(made);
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

        static void Fail(List<Block> blocks, Block[,] at, List<Joint> joints, float[] deep, bool sea, float[] fallen, ref Rng r)
        {
            int tall = at.GetLength(1);
            var notch = new float[at.GetLength(0)];
            for (int round = 0; round < Rounds; round++)
                foreach (var b in blocks)
                {
                    float under = 0f, load = 0f;
                    for (int c = b.From; c < b.To; c++)
                    {
                        float below;
                        if (b.Bed > 0) below = at[c, b.Bed - 1].Back;
                        else
                        {
                            notch[c] += (sea ? 1.6f : 1f) * (1.2f - b.Firm) * r.NextFloat();
                            below = b.Back + notch[c];
                        }
                        float mean = below, thick = 1f;
                        for (int down = 0; down < b.Bed; down++) { mean += at[c, down].Back * at[c, down].Thick; thick += at[c, down].Thick; }
                        under += Math.Max(below - b.Back, LeanShare * (mean / thick - b.Back)) * Length(joints, c) / b.Wide;
                        for (int up = b.Bed + 1; up < tall; up++) if (at[c, up].Back < b.Back + 1f) load += at[c, up].Thick * Length(joints, c) / b.Wide;
                    }
                    float carry = b.Strength * (1.2f + 0.12f * b.Thick), press = load / 100f, bare = Math.Max(0f, 1f - b.Back / ShelterM);
                    b.Back += bare * (1f - b.Firm) * (0.3f + 1.2f * b.Bed / tall) * r.NextFloat();
                    float roll = r.NextFloat(), size = r.NextFloat();
                    if (under <= carry && roll >= 0.04f + 0.06f * press / Math.Max(0.3f, b.Strength)) continue;
                    float most = Math.Min(20f, 5f + 0.5f * b.Thick + 0.15f * b.Wide), depth = bare * (2f + (most - 2f) * size * size * size);
                    b.Back += depth;
                    for (int c = b.From; c < b.To; c++)
                    {
                        fallen[c] += depth * b.Thick;
                        if (b.Bed == 0) notch[c] = 0f;
                    }
                }
        }

        static FeatureEdit Column(Joint a, Joint b, float bottom, float top, float deep, float taper, int c, Block[,] at, List<float> beds)
        {
            var e = new FeatureEdit { Kind = FeatureEdit.Carve, Shape = FeatureEdit.Slabs, R = RadiusM, Ax = a.X, Ay = a.Foot, Az = a.Z, Bx = b.X, By = b.Foot, Bz = b.Z, D = a.Mitre, F = b.Mitre, Bed = a.Heap, Above = b.Heap, T = Math.Max(a.Out, b.Out) + EndM };
            e.S = bottom;
            e.H = top - bottom;
            e.P = a.Dip;
            e.Coarse = b.Dip;
            float len = (float)Math.Sqrt((b.X - a.X) * (b.X - a.X) + (b.Z - a.Z) * (b.Z - a.Z)), along = a.Along + 0.5f * len, half = 0.5f * len + FeatureEdit.SlabJointM;
            for (int q = 0; q < beds.Count; q++)
            {
                var s = at[c, q];
                float back = Math.Min(deep - FeatureEdit.SlabYaw * Math.Abs(s.Yaw) * half, taper * (s.Back + s.Yaw * FeatureEdit.SlabYaw * (along - s.Mid)));
                e.SetSlab(q, q == beds.Count - 1 ? top : beds[q], back, taper * s.Yaw, s.Lean);
                e.W = Math.Max(e.W, back + FeatureEdit.SlabYaw * Math.Abs(s.Yaw) * half + FeatureEdit.SlabLean * 0.5f * s.Thick + FeatureEdit.SlabBrow * FeatureEdit.SlabBrowM);
            }
            float far = Math.Max(e.W, e.T), m = Math.Max(Math.Abs(e.D), Math.Abs(e.F));
            e.N = far * (float)Math.Sqrt(1f + m * m) + FeatureEdit.SlabJointM;
            return e;
        }
    }
}
