using System;

namespace Stabby.World
{
    public partial struct FeatureEdit
    {
        public const int ScarWedges = 5;
        public const float ScarSpreadMost = 0.6f, ScarFlareLeast = 0.3f, ScarFlareLo = 0.1f, ScarOut = 0.15f, ScarKinkShare = 0.3f, ScarKinkLoM = 4f, ScarKinkHiM = 24f, ScarCross = 0.6f;
        public const float ScarDeepM = 24f, ScarFrontM = 2f, ScarFrontRise = 0.7f, ScarLeastLean = 0.055f, ScarWarp = 0.5f, ScarRestM = 0.25f;
        public const float ScarPieceSpan = 3f, ScarPieceLoM = 8f, ScarPieceShare = 0.7f, ScarPieceDeep = 0.24f, ScarPieceCut = 0.45f, ScarPieceLow = 0.7f, ScarPieceHigh = 1.7f, ScarSideOpen = 1.3f, ScarSideCut = 1.2f, ScarShare = 0.8f, ScarBase = 0.25f, ScarMid = 0.3f, ScarBend = 0.1f, ScarBendHigh = 1.3f, ScarBite = 0.75f, ScarChipBite = 0.4f;
        public const float ScarSoft = 0.8f, ScarWornShare = 0.4f, ScarWornCut = 0.55f;
        public const int ScarChips = 3;

        public struct ScarWedge
        {
            public float Floor, FloorV, Back, BackV, Near, Far, SideV, FarV, NearOut, FarOut, NearOutV, FarOutV;

            public readonly float At(float y, float stair, float near, float far) => Math.Max(Math.Max(Floor - FloorV * y, Back - BackV * stair), Math.Max(Math.Max(Near - SideV * near, Far - FarV * far), Math.Max(NearOut - NearOutV * near, FarOut - FarOutV * far)));

            public readonly float Level(float t, float rise, float side) => Math.Max((Floor - t) / FloorV, Math.Max(rise + (Back - t) / BackV, side + Math.Max(Math.Max((Near - t) / SideV, (Far - t) / FarV), Math.Max((NearOut - t) / NearOutV, (FarOut - t) / FarOutV))));
        }

        public struct ScarCut
        {
            public bool Ok;
            public float X, Z, U, Q;
            public ScarWedge W0, W1, W2, W3, W4;

            public readonly float At(float y, float stair, float near, float far) => Math.Min(Math.Min(Math.Min(W0.At(y, stair, near, far), W1.At(y, stair, far, near)), Math.Min(W2.At(y, stair, near, far), W3.At(y, stair, far, near))), W4.At(y, stair, near, far));

            public readonly float Level(float t, float rise = 0f, float side = 0f) => Math.Min(Math.Min(Math.Min(W0.Level(t, rise, side), W1.Level(t, rise, side)), Math.Min(W2.Level(t, rise, side), W3.Level(t, rise, side))), W4.Level(t, rise, side));
        }

        public readonly bool WallCut => Shape == Scar;

        float ScarLong
        {
            get
            {
                float ex = Bx - Ax, ez = Bz - Az;
                return (float)Math.Sqrt(ex * ex + ez * ez) + 1e-6f;
            }
        }

        float ScarWaveM => Math.Max(4f, 0.35f * ScarLong);

        float ScarSwell => Math.Max(0.2f, Math.Min(1.2f, 0.04f * ScarLong));

        float ScarWide => Math.Max(ScarPieceLoM, Math.Min(ScarPieceShare * (1f - ScarWornShare * ScarWorn) * ScarLong, ScarPieceSpan * Above));

        float ScarHigh(float wide)
        {
            float form = wide * Math.Min(1.2f, Bed / Above);
            return Math.Max(ScarPieceLow * form, Math.Min(ScarPieceHigh * form, ScarSet(wide) / Math.Max(ScarLeastLean, T)));
        }

        float ScarSet(float wide) => Math.Min(ScarPieceDeep * wide, (ScarPieceCut + ScarWornCut * ScarWorn) * W);

        float ScarStep(float wide) => Math.Min(ScarHigh(wide), ScarSet(wide) / Math.Max(ScarLeastLean, T));

        public float ScarRise => 0.8f * ScarStep(ScarWide);

        float ScarWorn => 1f - Smooth(0.08f, 0.3f, W / ScarLong);

        public float ScarNoise => ScarSwell;

        float ScarKink => Math.Max(ScarKinkLoM, Math.Min(ScarKinkHiM, ScarKinkShare * W / (H - T)));

        float ScarShift => Math.Min(ScarKink, ScarSideCut * W / (ScarFlareLeast + H));

        public float ScarTurn => 0.8f * ScarShift;

        float ScarSpread(float across, float along) => (Math.Abs(along) * N + Math.Abs(across) * Step) / ScarLong;

        public struct ScarPart
        {
            public float At, Wide, Foot, Deep, Lean, Yaw, Floor, Tilt, Rise, PinNear, PinFar, NearV, FarV, NearOutV, FarOutV, Fn, Bn, Nn, Gn, No, Go;

            public readonly ScarWedge Wedge(float u, float q)
            {
                float du = u - At, own = q - Rise;
                return new ScarWedge
                {
                    Floor = (Foot + Floor * Math.Max(0f, own) + Tilt * du + ScarFrontRise * Math.Max(0f, -own - ScarFrontM)) * Fn,
                    FloorV = Fn,
                    Back = (own - Deep - Yaw * du + Lean * Foot) * Bn,
                    BackV = Lean * Bn,
                    Near = (-du - Wide + PinNear * own + NearV * Foot) * Nn,
                    SideV = NearV * Nn,
                    Far = (du - Wide + PinFar * own + FarV * Foot) * Gn,
                    FarV = FarV * Gn,
                    NearOut = (-du - Wide + ScarOut * PinNear * own + NearOutV * Foot) * No,
                    NearOutV = NearOutV * No,
                    FarOut = (du - Wide + ScarOut * PinFar * own + FarOutV * Foot) * Go,
                    FarOutV = FarOutV * Go,
                };
            }
        }

        public struct ScarPlan
        {
            public float X, Z, Ux, Uz, Along, Across;
            public ScarPart P0, P1, P2, P3, P4;

            public readonly ScarCut At(float x, float z)
            {
                var c = new ScarCut { X = x, Z = z };
                float dx = x - X, dz = z - Z;
                c.U = dx * Ux + dz * Uz;
                c.Q = dz * Ux - dx * Uz;
                if (Math.Abs(c.U) > Along || Math.Abs(c.Q) > Across) return c;
                c.W0 = P0.Wedge(c.U, c.Q);
                c.W1 = P1.Wedge(c.U, c.Q);
                c.W2 = P2.Wedge(c.U, c.Q);
                c.W3 = P3.Wedge(c.U, c.Q);
                c.W4 = P4.Wedge(c.U, c.Q);
                c.Ok = true;
                return c;
            }
        }

        ScarPart ScarPiece(uint seed, int k, float half, float grade)
        {
            uint a = Hash(seed, k, 3, 11), b = Hash(seed, k, 7, 23), c = Hash(seed, k, 13, 5), d = Hash(seed, k, 17, 29);
            float mid = 0.5f * (Ay + By), at = 0f, wide = half, foot = mid, deep = W, lean = T, yaw = 0.9f * (Byte(c, 8) - 0.5f);
            if (k > 0)
            {
                float size = 0.25f + 0.4f * Unit(a);
                at = ((k & 1) == 0 ? half : -half) * (0.4f + 0.6f * Byte(b, 0)) * ((Hash(seed, 0, 1, 1) & 1) == 0 ? 1f : -1f);
                wide = size * half;
                foot = mid + grade * at + half * (-0.3f + 2f * Byte(b, 8) * Byte(b, 16));
                deep = W * (float)Math.Sqrt(size) * (0.55f + 0.65f * Byte(b, 24));
                lean = Math.Max(ScarLeastLean, H - (H - T) * (0.7f + 0.9f * Byte(c, 0)));
                yaw *= 1.6f;
            }
            float floor = Coarse * (0.7f + 0.6f * Byte(c, 16)), tilt = k > 0 ? grade + 0.5f * (Byte(c, 24) - 0.5f) : grade;
            float flare = Math.Max(ScarSpreadMost * wide * (H - T) / W, ScarFlareLeast), near = flare * (ScarFlareLo + (1f - ScarFlareLo) * Byte(d, 0)), far = flare * (ScarFlareLo + (1f - ScarFlareLo) * Byte(d, 8)), soft = (1f + ScarSoft * ScarWorn) * (k > 0 ? ScarSideOpen : 1f), pinNear = (0.45f + 1.5f * Byte(d, 16)) * soft, pinFar = (0.45f + 1.5f * Byte(d, 24)) * soft;
            return new ScarPart
            {
                At = at, Wide = wide, Foot = foot, Deep = deep, Lean = lean, Yaw = yaw, Floor = floor, Tilt = tilt, Rise = H * (foot - mid), PinNear = pinNear, PinFar = pinFar, NearV = near + pinNear * H, FarV = far + pinFar * H, NearOutV = near + ScarOut * pinNear * H, FarOutV = far + ScarOut * pinFar * H,
                Fn = 1f / (float)Math.Sqrt(1f + floor * floor + tilt * tilt), Bn = 1f / (float)Math.Sqrt(1f + lean * lean + yaw * yaw),
                Nn = 1f / (float)Math.Sqrt(1f + near * near + pinNear * pinNear), Gn = 1f / (float)Math.Sqrt(1f + far * far + pinFar * pinFar),
                No = 1f / (float)Math.Sqrt(1f + near * near + ScarOut * ScarOut * pinNear * pinNear), Go = 1f / (float)Math.Sqrt(1f + far * far + ScarOut * ScarOut * pinFar * pinFar),
            };
        }

        public ScarPlan ScarPlanOf()
        {
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez) + 1e-6f, half = 0.5f * len, grade = (By - Ay) / len;
            uint seed = Seed;
            return new ScarPlan
            {
                X = 0.5f * (Ax + Bx), Z = 0.5f * (Az + Bz), Ux = ex / len, Uz = ez / len, Along = half + N, Across = Step,
                P0 = ScarPiece(seed, 0, half, grade), P1 = ScarPiece(seed, 1, half, grade), P2 = ScarPiece(seed, 2, half, grade), P3 = ScarPiece(seed, 3, half, grade), P4 = ScarPiece(seed, 4, half, grade),
            };
        }

        public ScarCut ScarAt(float x, float z)
        {
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez) + 1e-6f, dx = x - 0.5f * (Ax + Bx), dz = z - 0.5f * (Az + Bz);
            if (Math.Abs(dx * ex + dz * ez) > (0.5f * len + N) * len || Math.Abs(dz * ex - dx * ez) > Step * len) return default;
            return ScarPlanOf().At(x, z);
        }

        float ScarHole(ref ScarCut c, float y)
        {
            float most = ScarNoise + 2f * CutSoftM, rise = ScarRise, side = ScarTurn;
            if (c.At(y, y + rise, y + side, y + side) > most || c.At(y, y - rise, y - side, y - side) < -most) return c.At(y, y, y, y);
            float rough = ScarRough(ref c, y, out float stair, out float turn);
            return c.At(y, stair, turn, turn) + rough;
        }

        const float CutSoftM = 1f;

        static float ScarNotch(uint d, float bend, float v, float dv, float du, float half, float bite, float s, float steep, float ledge, float worn)
        {
            float face = v - (1f - 0.2f * Byte(d, 24)) * dv + bite + 0.4f * (Byte(d, 8) - 0.5f) * du;
            if (face <= s - worn) return s;
            float bent = du + bend, side = Math.Min(half + (0.14f + 0.28f * Byte(d, 0)) * dv + bent, half + (0.14f + 0.28f * Byte(d, 12)) * dv - bent), floor = dv - 0.5f * (Byte(d, 16) - 0.5f) * du;
            float f = Math.Min(face, s + Math.Min(steep * side, ledge * floor)), k = Math.Max(0f, 1f - Math.Abs(f - s) / worn);
            return Math.Max(s, f) + 0.25f * worn * k * k;
        }

        static float ScarBreaks(uint seed, int set, float t, float bend, float v, float s, float steep, float ledge, float worn)
        {
            int i = (int)Math.Floor(t), j = (int)Math.Floor(v + 0.45f);
            for (int q = j - 2; q <= j; q++)
                for (int p = i - 1; p <= i + 1; p++)
                {
                    uint a = Hash(seed, set, p, q), b = Hash(a, set, q, p);
                    if (Byte(b, 0) > ScarShare) continue;
                    float du = t - p - 0.2f - 0.6f * Byte(a, 0), dv = v - q - 0.6f * Byte(a, 8), half = 0.18f + 0.3f * Byte(b, 16) * Byte(b, 24);
                    s = ScarNotch(b * 0x9E3779B1u, bend, v, dv, du, half, ScarBite * (0.35f + 0.65f * Byte(a, 16)), s, steep, ledge, worn);
                    for (int k = 0; k < ScarChips; k++)
                    {
                        uint c = Hash(b, 3, k, 7);
                        float up = 0.5f * Byte(c, 0), out1 = (half + 0.28f * up) * ((k & 1) == 0 ? 1f : -1f) * (0.75f + 0.4f * Byte(c, 8));
                        s = ScarNotch(c * 0x9E3779B1u, bend, v, dv - up, du - out1, 0.13f + 0.11f * Byte(c, 16), ScarChipBite * (0.3f + 0.7f * Byte(c, 24)), s, steep, ledge, worn);
                    }
                }
            return s;
        }

        float ScarRough(ref ScarCut c, float y, out float stair, out float side)
        {
            uint seed = Seed, d = Hash(seed, 41, 7, 3);
            float k = 1f / ScarWaveM, near = 0.3f / Above, wide = ScarWide, high = ScarHigh(wide), lean = Math.Max(ScarLeastLean, T), worn = 0.25f + 0.25f * ScarWorn, kink = ScarKink;
            float swell = 2f * Value(seed ^ 0x7F4A7C15u, c.X * k, 0.5f, c.Z * k) - 1f, warp = Value(seed ^ 0x2545F491u, c.X * near, 0.5f, c.Z * near) - 0.5f, bend = ScarBend * (2f * Value(seed ^ 0x1B873593u, c.X / wide, y / (ScarBendHigh * high), c.Z / wide) - 1f);
            float along = (c.U + (Byte(d, 0) - 0.5f) * c.Q + ScarWarp * Above * warp) / wide, up = (y + 0.3f * (Byte(d, 8) - 0.5f) * c.U + 0.3f * high * warp) / high;
            float steep = Math.Max(3f, Math.Min(8f, 2.2f * wide / (lean * high))), ledge = Math.Max(3f, Math.Min(14f, 1.3f / lean));
            stair = y + ScarStep(wide) * (ScarBreaks(seed, 1, along, bend, up, up - ScarBase, steep, ledge, worn) - up - ScarMid);
            float into = (c.Q + ScarCross * c.U + ScarWarp * Above * warp) / wide, rung = (y + 0.3f * (Byte(d, 16) - 0.5f) * c.Q + 0.3f * kink * warp) / kink;
            side = y + ScarShift * (ScarBreaks(seed, 5, into, bend, rung, rung - ScarBase, steep, ledge, worn) - rung - ScarMid);
            return ScarSwell * swell;
        }

        public bool ScarReach(ref ScarCut c, float y, out float dist)
        {
            dist = R;
            if (y < MinY || y > MaxY) return false;
            dist = ScarHole(ref c, y) + R - 1.25f * R * Blend;
            return dist < R;
        }

        public void ScarSpan(float x, float z, out float lo, out float hi, out float open)
        {
            lo = float.MaxValue;
            hi = float.MinValue;
            open = float.MinValue;
            var c = ScarAt(x, z);
            if (!c.Ok) return;
            float low = Math.Max(MinY, c.Level(ScarNoise + 1.25f * R * Blend, -ScarRise, -ScarTurn));
            if (low >= MaxY) return;
            lo = low;
            hi = MaxY;
            open = Math.Max(MinY, c.Level(-ScarNoise - CutSoftM, ScarRise, ScarTurn));
            if (open >= MaxY) open = float.MinValue;
        }

        public bool ScarDepth(float x, float z, out float depth)
        {
            ScarSpan(x, z, out float lo, out float hi, out _);
            depth = Math.Max(0f, hi - lo);
            return hi > lo;
        }

        public float ScarGround(float x, float z, float h)
        {
            var c = ScarAt(x, z);
            if (!c.Ok) return h;
            float end = Math.Max(MinY, c.Level(ScarNoise, -ScarRise, -ScarTurn)), y = Math.Min(h, Math.Min(MaxY, c.Level(-ScarNoise, ScarRise, ScarTurn)));
            if (y <= end) return h;
            for (; y > end; y -= ScarRestM) if (ScarHole(ref c, y) > 0f) break;
            return Math.Min(h, y);
        }

        internal bool ScarNear(float x, float z, float hx, float hz)
        {
            float ex = Bx - Ax, ez = Bz - Az, len = ScarLong, ux = Math.Abs(ex / len), uz = Math.Abs(ez / len), dx = x - 0.5f * (Ax + Bx), dz = z - 0.5f * (Az + Bz);
            return Math.Abs(dx * ex + dz * ez) / len <= 0.5f * len + N + hx * ux + hz * uz && Math.Abs(dz * ex - dx * ez) / len <= Step + hx * uz + hz * ux;
        }

        internal bool ScarMeets(in FeatureEdit o)
            => o.MinX < MaxX && o.MaxX > MinX && o.MinY < MaxY && o.MaxY > MinY && o.MinZ < MaxZ && o.MaxZ > MinZ && ScarNear(0.5f * (o.MinX + o.MaxX), 0.5f * (o.MinZ + o.MaxZ), 0.5f * (o.MaxX - o.MinX), 0.5f * (o.MaxZ - o.MinZ));
    }
}
