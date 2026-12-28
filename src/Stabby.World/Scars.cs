using System;

namespace Stabby.World
{
    public partial struct FeatureEdit
    {
        public const int ScarWedges = 5;
        public const float ScarDeepM = 24f, ScarFrontM = 2f, ScarFrontRise = 0.7f, ScarLeastLean = 0.03f, ScarNoiseY = 0.18f, ScarKnotLo = 0.1f, ScarWarp = 1.4f, ScarRestM = 0.25f;

        public struct ScarWedge
        {
            public float Floor, FloorV, Back, BackV, Near, Far, SideV, FarV;

            public readonly float At(float y) => Math.Max(Math.Max(Floor - FloorV * y, Back - BackV * y), Math.Max(Near - SideV * y, Far - FarV * y));

            public readonly float Level(float t) => Math.Max(Math.Max((Floor - t) / FloorV, (Back - t) / BackV), Math.Max((Near - t) / SideV, (Far - t) / FarV));
        }

        public struct ScarCut
        {
            public bool Ok;
            public float X, Z, U, Q;
            public ScarWedge W0, W1, W2, W3, W4;

            public readonly float At(float y) => Math.Min(Math.Min(Math.Min(W0.At(y), W1.At(y)), Math.Min(W2.At(y), W3.At(y))), W4.At(y));

            public readonly float Level(float t) => Math.Min(Math.Min(Math.Min(W0.Level(t), W1.Level(t)), Math.Min(W2.Level(t), W3.Level(t))), W4.Level(t));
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

        float ScarSwell => Math.Max(0.3f, Math.Min(2f, 0.06f * ScarLong));

        float ScarBlock => Math.Max(0.25f, Math.Min(1f, 0.2f * Above));

        public float ScarNoise => ScarSwell + ScarBlock;

        float ScarSpread(float across, float along) => (Math.Abs(along) * N + Math.Abs(across) * Step) / ScarLong;

        ScarWedge ScarPart(uint seed, int k, float half, float grade, float u, float q)
        {
            uint a = Hash(seed, k, 3, 11), b = Hash(seed, k, 7, 23), c = Hash(seed, k, 13, 5);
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
            float du = u - at, own = q - H * (foot - mid) , floor = Coarse * (0.7f + 0.6f * Byte(c, 16)), tilt = k > 0 ? grade + 0.5f * (Byte(c, 24) - 0.5f) : grade;
            uint d = Hash(seed, k, 17, 29);
            float near = 0.08f + 0.6f * Byte(d, 0) * Byte(d, 0), far = 0.08f + 0.6f * Byte(d, 8) * Byte(d, 8), pinNear = 0.45f + 1.5f * Byte(d, 16), pinFar = 0.45f + 1.5f * Byte(d, 24);
            float fn = 1f / (float)Math.Sqrt(1f + floor * floor + tilt * tilt), bn = 1f / (float)Math.Sqrt(1f + lean * lean + yaw * yaw);
            float nn = 1f / (float)Math.Sqrt(1f + near * near + pinNear * pinNear), gn = 1f / (float)Math.Sqrt(1f + far * far + pinFar * pinFar);
            return new ScarWedge
            {
                Floor = (foot + floor * Math.Max(0f, own) + tilt * du + ScarFrontRise * Math.Max(0f, -own - ScarFrontM)) * fn,
                FloorV = fn,
                Back = (own - deep - yaw * du + lean * foot) * bn,
                BackV = lean * bn,
                Near = (-du - wide + pinNear * own + (near + pinNear * H) * foot) * nn,
                SideV = (near + pinNear * H) * nn,
                Far = (du - wide + pinFar * own + (far + pinFar * H) * foot) * gn,
                FarV = (far + pinFar * H) * gn,
            };
        }

        public ScarCut ScarAt(float x, float z)
        {
            var c = new ScarCut { X = x, Z = z };
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez) + 1e-6f, ux = ex / len, uz = ez / len, dx = x - 0.5f * (Ax + Bx), dz = z - 0.5f * (Az + Bz);
            c.U = dx * ux + dz * uz;
            c.Q = dz * ux - dx * uz;
            if (Math.Abs(c.U) > 0.5f * len + N || Math.Abs(c.Q) > Step) return c;
            uint seed = Seed;
            float half = 0.5f * len, grade = (By - Ay) / len;
            c.W0 = ScarPart(seed, 0, half, grade, c.U, c.Q);
            c.W1 = ScarPart(seed, 1, half, grade, c.U, c.Q);
            c.W2 = ScarPart(seed, 2, half, grade, c.U, c.Q);
            c.W3 = ScarPart(seed, 3, half, grade, c.U, c.Q);
            c.W4 = ScarPart(seed, 4, half, grade, c.U, c.Q);
            c.Ok = true;
            return c;
        }

        float ScarHole(ref ScarCut c, float y)
        {
            float hole = c.At(y), most = ScarNoise + 2f * CutSoftM;
            return hole > most || hole < -most ? hole : hole + ScarRough(ref c, y);
        }

        const float CutSoftM = 1f;

        static float Broken(uint seed, int set, float t)
        {
            int i = (int)Math.Floor(t);
            uint a = Hash(seed, set, i, 5);
            float at = i + ScarKnotLo + (1f - 2f * ScarKnotLo) * Byte(a, 0);
            int j = t < at ? i - 1 : i + 1;
            uint b = Hash(seed, set, j, 5);
            float to = j + ScarKnotLo + (1f - 2f * ScarKnotLo) * Byte(b, 0), f = (t - at) / (to - at);
            return 2f * (Byte(a, 8) + f * (Byte(b, 8) - Byte(a, 8))) - 1f;
        }

        float ScarRough(ref ScarCut c, float y)
        {
            uint seed = Seed, d = Hash(seed, 41, 7, 3);
            float k = 1f / ScarWaveM, near = 0.4f / Above, swell = 2f * Value(seed ^ 0x7F4A7C15u, c.X * k, y * k * ScarNoiseY, c.Z * k) - 1f, warp = Value(seed ^ 0x2545F491u, c.X * near, y * near, c.Z * near) - 0.5f;
            float slant = 0.5f * (Byte(d, 0) - 0.5f), cross = (Byte(d, 8) < 0.5f ? -1f : 1f) * (0.5f + Byte(d, 16));
            float broken = 0.5f * Broken(seed, 1, (c.U + slant * y) / Above + ScarWarp * warp) + 0.3f * Broken(seed, 2, (0.45f * c.U + 0.8f * c.Q - slant * y) / Above - ScarWarp * warp);
            broken += (0.35f + 0.3f * swell) * Broken(seed, 3, (y + cross * c.U) / (Above + Bed) + ScarWarp * warp) + (0.2f - 0.15f * swell) * Broken(seed, 4, (y + 0.3f * slant * c.U) / Bed + warp);
            return ScarSwell * swell + ScarBlock * Math.Max(-1f, Math.Min(1f, broken));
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
            float low = Math.Max(MinY, c.Level(ScarNoise + 1.25f * R * Blend));
            if (low >= MaxY) return;
            lo = low;
            hi = MaxY;
            open = Math.Max(MinY, c.Level(-ScarNoise - CutSoftM));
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
            float end = Math.Max(MinY, c.Level(ScarNoise)), y = Math.Min(h, Math.Min(MaxY, c.Level(-ScarNoise)));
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
