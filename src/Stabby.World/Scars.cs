using System;

namespace Stabby.World
{
    public partial struct FeatureEdit
    {
        public const int ScarWedges = 5;
        public const float ScarReliefSpan = 2.2f, ScarReliefLoM = 7f, ScarReliefHiM = 16f, ScarReliefShare = 0.13f, ScarSpreadMost = 1.4f, ScarFacetLo = 0.8f, ScarFacetHi = 1.4f, ScarKinkShare = 0.08f, ScarKinkLoM = 4f, ScarKinkHiM = 16f, ScarKinkRun = 0.25f;
        public const float ScarDeepM = 24f, ScarFrontM = 2f, ScarFrontRise = 0.7f, ScarLeastLean = 0.03f, ScarKnotLo = 0.15f, ScarWarp = 0.5f, ScarRestM = 0.25f, ScarTreadM = 2.4f, ScarFlat = 1.2f, ScarGroupWide = 2.7f, ScarGroupHigh = 2.6f, ScarGroupShare = 0.5f, ScarTilt = 0.8f, ScarBow = 0.2f, ScarFace = 0.6f, ScarMissing = 0.5f, ScarGap = 3f - 2f * ScarKnotLo, ScarSides = 2.4f, ScarChipSize = 0.36f, ScarChipLeastM = 2.5f, ScarChipEdgeM = 0.5f, ScarChipFace = 0.45f, ScarChipLoM = 0.25f, ScarChipHiM = 0.8f, ScarChipRise = 0.05f, ScarChipWhole = 0.3f;

        public struct ScarWedge
        {
            public float Floor, FloorV, Back, BackV, Near, Far, SideV, FarV, Side;

            public readonly float At(float y, float stair, float near, float far) => Math.Max(Side, Math.Max(Math.Max(Floor - FloorV * y, Back - BackV * stair), Math.Max(Near - SideV * near, Far - FarV * far)));

            public readonly float Level(float t, float rise, float side) => Side > t ? float.MaxValue : Math.Max((Floor - t) / FloorV, Math.Max(rise + (Back - t) / BackV, side + Math.Max((Near - t) / SideV, (Far - t) / FarV)));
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

        float ScarBlock => Math.Min(0.3f + 0.4f * W, Math.Max(0.5f, Math.Min(2.4f, 0.5f + 0.3f * Above))) * Math.Min(1f, ScarFlat * Bed / Above);

        float ScarBed => Math.Min(Bed, ScarTreadM / H);

        float ScarMassive => ScarGroupShare + (1f - ScarGroupShare) * Byte(Hash(Seed, 41, 7, 3), 16);

        public float ScarRise => ScarGap * ScarBed * (ScarMassive * ScarGroupHigh + 1f - ScarMassive);

        float ScarWorn => 1f - Smooth(0.08f, 0.3f, W / ScarLong);

        float ScarSheet => Math.Max(0f, Math.Min(1f, 0.5f * (Math.Min(Above, Bed) - 3.4f)));

        public float ScarNoise => ScarSwell + ScarBlock + ScarRelief + ScarChipM;

        float ScarChipM => Math.Min(ScarChipHiM, ScarChipLoM + ScarChipRise * Above);

        float ScarReliefM => Math.Max(ScarReliefLoM, Math.Min(ScarReliefHiM, ScarReliefSpan * Above));

        float ScarRelief => ScarReliefM * ScarReliefShare;

        float ScarKink => Math.Max(ScarKinkLoM, Math.Min(ScarKinkHiM, ScarKinkShare * W / (H - T)));

        public float ScarTurn => ScarRise + ScarGap * ScarKink;

        static float Facet(float n, float facet) => n + facet * (1f - 2f * Math.Abs(n) - n);

        float ScarSpread(float across, float along) => (Math.Abs(along) * N + Math.Abs(across) * Step) / ScarLong;

        public struct ScarPart
        {
            public float At, Wide, Foot, Deep, Lean, Yaw, Floor, Tilt, Rise, PinNear, PinFar, NearV, FarV, Fn, Bn, Nn, Gn;

            public readonly ScarWedge Wedge(float u, float q, float most)
            {
                float du = u - At, side = Math.Abs(du) - ScarSides * Wide;
                if (side > most) return new ScarWedge { Side = side };
                float own = q - Rise;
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
                    Side = side,
                };
            }
        }

        public struct ScarPlan
        {
            public float X, Z, Ux, Uz, Along, Across, Most;
            public ScarPart P0, P1, P2, P3, P4;

            public readonly ScarCut At(float x, float z)
            {
                var c = new ScarCut { X = x, Z = z };
                float dx = x - X, dz = z - Z;
                c.U = dx * Ux + dz * Uz;
                c.Q = dz * Ux - dx * Uz;
                if (Math.Abs(c.U) > Along || Math.Abs(c.Q) > Across) return c;
                c.W0 = P0.Wedge(c.U, c.Q, Most);
                c.W1 = P1.Wedge(c.U, c.Q, Most);
                c.W2 = P2.Wedge(c.U, c.Q, Most);
                c.W3 = P3.Wedge(c.U, c.Q, Most);
                c.W4 = P4.Wedge(c.U, c.Q, Most);
                c.Ok = Math.Min(Math.Min(Math.Min(c.W0.Side, c.W1.Side), Math.Min(c.W2.Side, c.W3.Side)), c.W4.Side) <= Most;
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
            float flare = ScarSpreadMost * wide * (H - T) / W, near = flare * (0.35f + 0.65f * Byte(d, 0)), far = flare * (0.35f + 0.65f * Byte(d, 8)), pinNear = 0.45f + 1.5f * Byte(d, 16), pinFar = 0.45f + 1.5f * Byte(d, 24);
            return new ScarPart
            {
                At = at, Wide = wide, Foot = foot, Deep = deep, Lean = lean, Yaw = yaw, Floor = floor, Tilt = tilt, Rise = H * (foot - mid), PinNear = pinNear, PinFar = pinFar, NearV = near + pinNear * H, FarV = far + pinFar * H,
                Fn = 1f / (float)Math.Sqrt(1f + floor * floor + tilt * tilt), Bn = 1f / (float)Math.Sqrt(1f + lean * lean + yaw * yaw),
                Nn = 1f / (float)Math.Sqrt(1f + near * near + pinNear * pinNear), Gn = 1f / (float)Math.Sqrt(1f + far * far + pinFar * pinFar),
            };
        }

        public ScarPlan ScarPlanOf()
        {
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez) + 1e-6f, half = 0.5f * len, grade = (By - Ay) / len;
            uint seed = Seed;
            return new ScarPlan
            {
                X = 0.5f * (Ax + Bx), Z = 0.5f * (Az + Bz), Ux = ex / len, Uz = ez / len, Along = half + N, Across = Step, Most = ScarNoise + Math.Max(2f * CutSoftM, 1.25f * R),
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
            float rough = ScarRough(ref c, y, out float stair, out float left, out float right);
            return c.At(y, stair, left, right) + rough;
        }

        const float CutSoftM = 1f;

        static bool Joint(uint seed, int set, int col, int i, out float at)
        {
            uint a = Hash(seed, set, i, 5);
            at = i + ScarKnotLo + (1f - 2f * ScarKnotLo) * Byte(a, 0);
            return (i & 1) == 0 || Byte(Hash(seed, set + 64, i, col), 0) >= ScarMissing;
        }

        static int Between(uint seed, int set, int col, float t, out float lo, out float hi)
        {
            int i = (int)Math.Floor(t), from = i, to = i;
            if (!Joint(seed, set, col, i, out lo) || lo > t)
            {
                from = i - 1;
                if (!Joint(seed, set, col, from, out lo)) Joint(seed, set, col, --from, out lo);
                if (Joint(seed, set, col, i, out hi) && hi > t) return from;
            }
            to = i + 1;
            if (!Joint(seed, set, col, to, out hi)) Joint(seed, set, col, ++to, out hi);
            return from;
        }

        static float ScarStep(uint seed, int set, int col, float t, float slope)
        {
            int i = Between(seed, set, col, t, out float lo, out float hi);
            float gap = hi - lo, ramp = slope * gap, at = Byte(Hash(seed, set + 128, i, col), 8) * (gap - ramp);
            return lo + gap * Math.Max(0f, Math.Min(1f, (t - lo - at) / ramp));
        }

        static float ScarBlock1(uint seed, int set, int i, float across, float wide, float y, float high, float slope, float sheet, out float stair)
        {
            uint a = Hash(seed, set, i, 77);
            float up = (y + across * wide * (ScarTilt * Math.Min(1f, high / wide) * (Byte(a, 0) - 0.5f) - sheet * ScarBow * across)) / high;
            stair = ScarStep(seed, set + 1, i, up, slope) - up;
            return (1f - ScarFace) * (2f * Byte(a, 8) - 1f) + ScarFace * (2f * Byte(a, 16) - 1f) * Math.Max(-1f, Math.Min(1f, across));
        }

        static float Beside(uint seed, int set, int col, float t, float edge, out int own, out int other, out float at, out float next)
        {
            own = Between(seed, set, col, t, out float lo, out float hi);
            float near = t - lo, far = hi - t, least = Math.Min(near, far);
            at = 0.5f * (lo + hi);
            other = own;
            next = at;
            if (least >= edge) return 0f;
            if (near < far)
            {
                other = own - 1;
                if (!Joint(seed, set, col, other, out float to)) Joint(seed, set, col, --other, out to);
                next = 0.5f * (lo + to);
            }
            else
            {
                other = own + 1;
                if (!Joint(seed, set, col, other, out _)) other++;
                if (!Joint(seed, set, col, other + 1, out float to)) Joint(seed, set, col, other + 2, out to);
                next = 0.5f * (hi + to);
            }
            return 0.5f * (1f - least / edge);
        }

        static float ScarBlocks(uint seed, int set, float along, float y, float wide, float high, float slope, float edge, float sheet, out float stair)
        {
            float t = along / wide, share = Beside(seed, set, 0, t, edge, out int i, out int j, out float at, out float next), off = ScarBlock1(seed, set, i, t - at, wide, y, high, slope, sheet, out stair);
            if (share <= 0f) return off;
            float other = ScarBlock1(seed, set, j, t - next, wide, y, high, slope, sheet, out float step);
            stair += share * (step - stair);
            return off + share * (other - off);
        }

        static float ScarChip(uint seed, int col, int row, float across, float up)
        {
            uint a = Hash(seed, col, row, 61);
            return (1f - ScarChipFace) * (2f * Byte(a, 0) - 1f) + ScarChipFace * ((2f * Byte(a, 8) - 1f) * across + (2f * Byte(a, 16) - 1f) * up);
        }

        static float ScarChipRow(uint seed, int col, float across, float up, float edge)
        {
            float share = Beside(seed, 13, col, up, edge, out int i, out int j, out float at, out float next), off = ScarChip(seed, col, i, across, up - at);
            return share <= 0f ? off : off + share * (ScarChip(seed, col, j, across, up - next) - off);
        }

        float ScarChips(uint seed, float along, float y)
        {
            float wide = Math.Max(ScarChipLeastM, ScarChipSize * Above), high = Math.Max(ScarChipLeastM, ScarChipSize * Bed), t = along / wide, up = y / high;
            float share = Beside(seed, 11, 0, t, ScarChipEdgeM / wide, out int i, out int j, out float at, out float next), off = ScarChipRow(seed, i, t - at, up, ScarChipEdgeM / high);
            return share <= 0f ? off : off + share * (ScarChipRow(seed, j, t - next, up, ScarChipEdgeM / high) - off);
        }

        float ScarRough(ref ScarCut c, float y, out float stair, out float left, out float right)
        {
            uint seed = Seed, d = Hash(seed, 41, 7, 3);
            float k = 1f / ScarWaveM, near = 0.3f / Above, bed = ScarBed, worn = ScarWorn, massive = ScarMassive, sheet = ScarSheet, slope = 0.3f + 0.3f * worn, edge = 0.25f + 0.5f * worn;
            float swell = 2f * Value(seed ^ 0x7F4A7C15u, c.X * k, 0.5f, c.Z * k) - 1f, warp = Value(seed ^ 0x2545F491u, c.X * near, 0.5f, c.Z * near) - 0.5f;
            float wave = 1f / ScarReliefM, facet = Smooth(ScarFacetLo, ScarFacetHi, Bed / Above), kink = ScarKink;
            float wide = 2f * Value(seed ^ 0x1B873593u, c.X * wave, 0.5f, c.Z * wave) - 1f;
            float relief = ScarRelief * Facet(wide, facet);
            float along = c.U + (Byte(d, 0) - 0.5f) * c.Q + ScarWarp * Above * warp, tilt = 0.3f * (Byte(d, 8) - 0.5f), up = y + tilt * c.U + 0.8f * bed * warp;
            float big = ScarBlocks(seed, 1, along, up, ScarGroupWide * Above, ScarGroupHigh * bed, slope, edge / (ScarGroupWide * Above), sheet, out float high);
            float small = ScarBlocks(seed, 4, along + 0.3f * c.Q, up, Above, bed, slope, edge / Above, sheet, out float low);
            stair = y + massive * ScarGroupHigh * bed * high + (1f - massive) * bed * low;
            left = kink * ScarStep(seed, 7, 0, stair / kink, ScarKinkRun);
            right = kink * ScarStep(seed, 9, 0, stair / kink, ScarKinkRun);
            float broken = ScarChipWhole + (1f - ScarChipWhole) * Smooth(0.35f, 0.65f, Value(seed ^ 0x5C4D7A19u, c.X * near, y * near, c.Z * near));
            return relief + ScarSwell * swell + ScarChipM * broken * ScarChips(seed, along, up) + ScarBlock * (massive * big + (1f - massive) * small);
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
