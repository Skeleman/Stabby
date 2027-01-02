using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public partial struct FeatureEdit
    {
        public const int Add = 0, Carve = 1;
        public const int Overhang = 0, Cave = 2, CaveRoom = 3, Boulder = 4, Spring = 7, Lip = 8, Bridge = 9, Speleothem = 10, CrystalCell = 11, Sink = 12, Shaft = 14, Vault = 15, Mine = 16, Cenote = 18, SeaStack = 19, SlotCanyon = 20, Cliff = 21, Pad = 22, Trail = 23, Scar = 24, Shapes = 25;
        public static readonly string[] ShapeNames =
        {
            "overhang", "", "cave", "cave room", "boulder", "", "", "spring edit", "rim lip", "cave bridge", "speleothem", "crystal cell", "swallow hole",
            "", "shaft", "vault", "mine", "", "cenote", "sea stack", "slot canyon", "", "pad", "trail", "rock fall",
        };
        public const float PadBand = 1.5f, PadSlackM = 0.4f, PadStepM = 0.5f;

        public static bool IsCaveCarve(int shape) => shape == Cave || shape == CaveRoom || shape == CrystalCell || shape == Mine;

        public static bool IsRoom(int shape) => shape == CaveRoom || shape == CrystalCell;

        public readonly bool CaveCarve => Kind == Carve && IsCaveCarve(Shape);

        public readonly bool VaultCarve => Kind == Carve && Shape == Vault;

        public readonly bool RoundsFar => Kind == Add && Shape == Boulder;

        public readonly bool Flanks => Kind == Add && W <= 0f && Shape != Spring && Shape != SeaStack && Shape != Cenote && Shape != SlotCanyon && Shape != Cliff && Shape != Scar && Shape != Pad && Shape != Trail;


        public const float FlankPadM = 2f;

        public readonly bool Flank(float dist) => Flanks && dist > R;

        public readonly float FlankPad => Flanks ? FlankPadM : 0f;

        public const float Blend = 0.5f;

        public const float MinMeshSteps = 0.75f, FadeSteps = 0.25f, GrowSteps = 1f, CliffMeshMaxStepM = 4f, ShapeStepM = 1f, StencilSteps = 1.1f, NearSteps = StencilSteps + GrowSteps;

        public bool MeshedIn(float stepM, float x0, float z0, float x1, float z1)
        {
            float reach = StencilSteps * stepM, far = NearSteps * stepM;
            if (MaxX <= x0 - far || MinX >= x1 + far || MaxZ <= z0 - far || MinZ >= z1 + far) return false;
            var e = AtStep(stepM);
            return (Shape != Cliff || stepM <= CliffMeshMaxStepM) && (e.Thick >= MinMeshSteps * stepM) && e.MaxX > x0 - reach && e.MinX < x1 + reach && e.MaxZ > z0 - reach && e.MinZ < z1 + reach && (Shape != Scar || ScarNear(0.5f * (x0 + x1), 0.5f * (z0 + z1), 0.5f * (x1 - x0) + stepM, 0.5f * (z1 - z0) + stepM));
        }

        public bool Near(float x, float z, float hx, float hz) => Shape == Scar ? ScarNear(x, z, hx, hz) : Shape != Pad || PadNear(x, z, hx, hz);

        bool PadNear(float x, float z, float hx, float hz)
        {
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
            float ux = len > 0 ? ex / len : 1f, uz = len > 0 ? ez / len : 0f, px = x - 0.5f * (Ax + Bx), pz = z - 0.5f * (Az + Bz);
            float along = Math.Abs(px * ux + pz * uz) - hx * Math.Abs(ux) - hz * Math.Abs(uz), across = Math.Abs(pz * ux - px * uz) - hx * Math.Abs(uz) - hz * Math.Abs(ux);
            return along <= 0.5f * len + T + PadNearSlackM && across <= W + T + PadNearSlackM;
        }

        public const float PadNearSlackM = 0.01f;

        public bool FineIn(float x0, float z0, float x1, float z1)
        {
            if (!Fine) return false;
            float s = NearField.NodeStep(0);
            var e = AtStep(s);
            return e.MaxX + s >= x0 && e.MinX - s <= x1 && e.MaxZ + s >= z0 && e.MinZ - s <= z1;
        }

        public FeatureEdit AtStep(float stepM)
        {
            if (Shape != Boulder) stepM = ShapeStepM;
            if (CaveCarve)
            {
                var c = this;
                c.Coarse = Math.Max(0f, Math.Min(1f, (stepM - RockFineM) / RockFineM));
                return c;
            }
            if (Shape == Cliff)
            {
                var r = this;
                r.Step = stepM;
                return r;
            }
            if (Shape != Boulder || R >= MinMeshSteps * stepM || R < FadeSteps * stepM) return this;
            var e = this;
            float grow = MinMeshSteps * stepM - R;
            e.R += grow;
            e.Ay -= grow;
            e.By -= grow;
            e.N = 0f;
            return e;
        }

        public int Kind, Shape;
        public float Ax, Ay, Az, Bx, By, Bz, R;
        public float W, H, P, T;
        public float D, F, N, S;
        public float Coarse, Bed, Step, Above;

        public const float Wave = 1.2f, LobeM = 2.5f, LumpM = 1.8f, Riser = 0.55f, Grain = 4.7f, GrainShare = 0.2f;

        public float Thick => Shape == Cliff ? R + 2f * W : Shape == Scar ? R + W : R + Math.Min(W, H);

        public bool Fine, Ice, Obsidian, Link;

        public FeatureEdit Finer()
        {
            var e = this;
            e.Fine = true;
            return e;
        }

        public const float BoulderFoot = 2f;

        float Spread => Shape == Spring ? (Lobed ? SpringSpan + (OutlineMax - 1f) * CrustR : SpringSpan) : Shape == Cenote ? CenoteSpan : Shape == SlotCanyon ? SlotSpan : Shape == Pad ? W + T : Shape == Cliff ? CliffSpan * W : Flanks ? W + FlankPadM : W;

        float SpringSpan => T < 0f ? W - 2f * H * T : W;


        bool Lobed => Ax == Bx && Az == Bz;

        public const float OutlineLobe = 0.5f, OutlineLong = 0.09f, OutlineFine = 0.14f, OutlineMin = 0.74f, OutlineMax = 1.26f;

        float Outline(float dx, float dz)
        {
            float d2 = dx * dx + dz * dz;
            if (d2 < 1e-6f) return 1f;
            float inv = 1f / (float)Math.Sqrt(d2), ux = dx * inv, uz = dz * inv;
            uint seed = Seed ^ 0x51ED270Bu;
            float ax = Unit(Hash(seed, 1, 5, 9)) - 0.5f, az = Unit(Hash(seed, 2, 5, 9)) - 0.5f, al = ax * ax + az * az, along = ux * ax + uz * az;
            float k = 1f + OutlineLobe * (Value(seed, 0.5f + 0.9f * ux, 0f, 0.5f + 0.9f * uz) - 0.5f) + OutlineFine * (Value(seed, 0.5f + 2.6f * ux, 3f, 0.5f + 2.6f * uz) - 0.5f);
            if (al > 1e-4f) k += OutlineLong * (2f * along * along / al - 1f);
            return Math.Max(OutlineMin, Math.Min(OutlineMax, k));
        }

        float CliffSpread(float across, float along)
        {
            float len = (float)Math.Sqrt(across * across + along * along);
            return len <= 0f ? CliffSpan * W : W * (Math.Abs(across) + Math.Max(Math.Abs(D), Math.Abs(F)) * Math.Abs(along)) / len;
        }

        readonly float VaultSpread(float across, float along)
        {
            float len = (float)Math.Sqrt(across * across + along * along);
            return len <= 0f ? W : W * Math.Abs(across) / len;
        }

        float SpreadX => Shape == Cliff ? CliffSpread(Bz - Az, Bx - Ax) : Shape == Vault ? VaultSpread(Bz - Az, Bx - Ax) : Shape == Scar ? ScarSpread(Bz - Az, Bx - Ax) : Spread;
        float SpreadZ => Shape == Cliff ? CliffSpread(Bx - Ax, Bz - Az) : Shape == Vault ? VaultSpread(Bx - Ax, Bz - Az) : Shape == Scar ? ScarSpread(Bx - Ax, Bz - Az) : Spread;

        public float MinX => Math.Min(Ax, Bx) - R - SpreadX;
        public float MaxX => Math.Max(Ax, Bx) + R + SpreadX;
        public float MinY => Shape == Scar ? P : Shape == Cliff ? Math.Min(P, T) - R - 0.5f * W : Shape == Pad ? Math.Min(Ay, By) - H - PadBand : Shape == SeaStack ? Ay - H - 1f : Shape == SlotCanyon ? Math.Min(Ay, By) - R - SlotRippleM - 1f : Math.Min(Ay, By) - (Shape == Boulder ? BoulderFoot : 1f) * R - H - (Flanks ? FlankPadM : 0f);
        public float MaxY => Shape == Scar ? D : Shape == Cliff ? Math.Max(Ay, By) + R + W : Shape == Pad ? Math.Max(Ay, By) + H + PadBand : Shape == SeaStack ? By + F + StackBand + 1f : Math.Max(Ay, By) + R + (Shape == Boulder ? 0f : H) + (Flanks ? FlankPadM : 0f);
        public float MinZ => Math.Min(Az, Bz) - R - SpreadZ;
        public float MaxZ => Math.Max(Az, Bz) + R + SpreadZ;

        public bool Contains(float x, float y, float z) => x >= MinX && x <= MaxX && y >= MinY && y <= MaxY && z >= MinZ && z <= MaxZ;

        public float Apply(float d, float x, float y, float z)
        {
            if (!Reach(x, y, z, out float dist)) return d;
            return Kind == Add ? Math.Max(d, R - dist) : Cut(d, Hole(dist), CutSoft(x, y, z));
        }

        public bool Reach(float x, float y, float z, out float dist) => Reach(x, y, z, out dist, out _);

        public bool Reach(float x, float y, float z, out float dist, out float floor)
        {
            dist = R;
            floor = float.MaxValue;
            if (Shape == Trail || !Contains(x, y, z)) return false;
            if (Shape == Spring) return Basin(x, y, z, out dist);
            if (Shape == SeaStack) return Stack(x, y, z, out dist);
            if (Shape == Cenote) return Pit(x, y, z, out dist);
            if (Shape == SlotCanyon) return Slot(x, y, z, out dist);
            if (Shape == Cliff) return Face(x, y, z, out dist);
            if (Shape == Scar)
            {
                var c = ScarAt(x, z);
                return c.Ok && ScarReach(ref c, y, out dist);
            }
            if (Shape == Pad) return Plot(x, y, z, out dist, out floor);
            if (Recessed) return Recess(x, y, z, out dist);
            if (W > 0f) return Slab(x, y, z, out dist);
            float ex = Bx - Ax, ey = By - Ay, ez = Bz - Az, px = x - Ax, py = y - Ay, pz = z - Az;
            float ll = ex * ex + ey * ey + ez * ez;
            float t = ll > 0 ? Math.Max(0f, Math.Min(1f, (px * ex + py * ey + pz * ez) / ll)) : 0f;
            float qx = px - t * ex, qy = py - t * ey, qz = pz - t * ez;
            if (CaveCarve)
            {
                if (qx * qx + qy * qy + qz * qz >= R * R) return false;
                dist = Rock(x, y, z, qx, qy, qz, t, out floor);
                return dist < R;
            }
            dist = Shell(x, y, z, qx, qy, qz, t);
            return dist < R;
        }

        public const float CenoteLobe = 0.16f, CenoteLobeM = 9f, CenoteRoughM = 0.8f, CenoteGrainM = 0.35f, CenoteLedgeM = 0.6f, CenoteGullyM = 2.6f, CenoteFlare = 0.05f, CenoteToeM = 0.6f, CenoteFoot = 0.25f, CenoteSpread = 0.85f, CenoteCapM = 3f, CenoteDive = 2.5f, CenoteRubbleM = 0.4f, CenoteScreeM = 1.5f;

        public float CenoteWall => D * (1f + CenoteLobe) + N + CenoteRoughM + CenoteGrainM + CenoteLedgeM;

        float CenoteSpan => CenoteWall + 1f;

        public float CenoteAxis(out float ux, out float uz)
        {
            float gx = Bx - Ax, gz = Bz - Az, len = (float)Math.Sqrt(gx * gx + gz * gz);
            ux = len > 0f ? gx / len : 1f;
            uz = len > 0f ? gz / len : 0f;
            return len;
        }

        public float CenoteRamp(float u, float v)
        {
            float du = Math.Max(0f, D - u), sv = v / CenoteSpread, cap = CenoteCapM * CenoteCapM;
            float y = P - CenoteToeM + T * (u - CenoteFoot * D) - T * ((float)Math.Sqrt(du * du + sv * sv + cap) - (float)Math.Sqrt(du * du + cap));
            return y < P ? P - CenoteDive * (P - y) : y;
        }

        float CenoteFan(float u, float v, float x, float y, float z) => CenoteRamp(u, v) + CenoteRubbleM * (2f * Value(Seed ^ 0x5BE0CD19u, x / 2.5f, y / 2.5f, z / 2.5f) - 1f);

        public float CenoteScree(float x, float y, float z)
        {
            if (Shape != Cenote || y < P) return 0f;
            CenoteAxis(out float ux, out float uz);
            float px = x - Ax, pz = z - Az, u = px * ux + pz * uz, v = pz * ux - px * uz;
            if (px * px + pz * pz > CenoteWall * CenoteWall && (u < 0f || u > D + CenoteWall || Math.Abs(v) > 1.3f * CenoteGullyM)) return 0f;
            float ramp = CenoteFan(u, v, x, y, z);
            return 1f - Math.Min(1f, Math.Max(0f, (Math.Abs(y - ramp) - 0.5f * CenoteScreeM) / (0.5f * CenoteScreeM)));
        }

        bool Pit(float x, float y, float z, out float dist)
        {
            uint seed = Seed;
            float len = CenoteAxis(out float ux, out float uz), px = x - Ax, pz = z - Az, rh = (float)Math.Sqrt(px * px + pz * pz);
            float u = px * ux + pz * uz, v = pz * ux - px * uz;
            float t = Math.Max(0f, Math.Min(1f, (y - By) / Math.Max(1f, F - By)));
            float rw = D * (1f + CenoteLobe * (2f * Value(seed, x / CenoteLobeM, 0f, z / CenoteLobeM) - 1f)) + N * (1f - t * t)
                + CenoteRoughM * (2f * Value(seed ^ 0x3C6EF372u, x / 3f, y / 3f, z / 3f) - 1f)
                + CenoteGrainM * (2f * Value(seed ^ 0x510E527Fu, x / 1.2f, y / 1.2f, z / 1.2f) - 1f)
                + CenoteLedgeM * (2f * Value(seed ^ 0x9B05688Cu, x / 12f, y / 1.7f, z / 12f) - 1f);
            float pit = Math.Max(rh - rw, By - y);
            float wg = CenoteGullyM * (1f + 0.3f * (2f * Value(seed ^ 0x1F83D9ABu, x / 6f, y / 4f, z / 6f) - 1f)) + CenoteFlare * Math.Max(0f, u - D);
            float gully = Math.Max(Math.Abs(v) - wg, Math.Max(-u, u - len));
            float ramp = CenoteFan(u, v, x, y, z);
            float g = T / CenoteSpread * (ramp < P ? CenoteDive : 1f);
            float s = Math.Max(Math.Min(pit, gully), (ramp - y) / (float)Math.Sqrt(1f + g * g));
            dist = HoleR + s;
            return s < R;
        }

        public const float SlotBelly = 0.45f, SlotPinch = 0.4f, SlotFlare = 0.8f, SlotScallopM = 0.45f, SlotLedgeM = 0.3f, SlotGrainM = 0.12f, SlotSwayM = 1.1f, SlotSwaySpanM = 11f, SlotLeanM = 0.9f, SlotRippleM = 0.12f, SlotSandM = 0.7f;

        float SlotSpan => W * (1f + SlotBelly) + SlotFlare + SlotScallopM + SlotLedgeM + SlotGrainM + SlotSwayM + SlotLeanM + 1f;

        public float SlotSway(float x, float z) => SlotSwayM * (2f * Value(Seed, x / SlotSwaySpanM, 0f, z / SlotSwaySpanM) - 1f);

        void SlotFrame(float x, float z, out float t, out float a, out float v)
        {
            float ex = Bx - Ax, ez = Bz - Az, ll = ex * ex + ez * ez, len = (float)Math.Sqrt(ll);
            float ux = len > 0f ? ex / len : 1f, uz = len > 0f ? ez / len : 0f, px = x - Ax, pz = z - Az;
            t = ll > 0f ? Math.Max(0f, Math.Min(1f, (px * ex + pz * ez) / ll)) : 0f;
            float qx = px - t * ex, qz = pz - t * ez;
            a = qx * ux + qz * uz;
            v = qz * ux - qx * uz;
        }

        float SlotAxis(float x, float z, out float t, out float a, out float v)
        {
            SlotFrame(x, z, out t, out a, out v);
            return Ay + (By - Ay) * t + SlotRippleM * (2f * Value(Seed ^ 0x5BE0CD19u, x / 1.6f, 0f, z / 1.6f) - 1f);
        }

        bool SlotOut(float x, float y, float z)
        {
            SlotFrame(x, z, out float t, out float a, out float v);
            float off = Math.Max(0f, Math.Abs(v) - SlotSwayM - SlotLeanM), half = W * (1f + SlotBelly) + SlotFlare + SlotScallopM + SlotLedgeM + SlotGrainM;
            return (float)Math.Sqrt(a * a + off * off) - half > R + 0.05f || Ay + (By - Ay) * t - SlotRippleM - y > R + 0.05f;
        }

        public float SlotSand(float x, float y, float z)
        {
            float floor = SlotAxis(x, z, out _, out float a, out float v), dv = v - SlotSway(x, z);
            if (a * a + dv * dv > Sq(W + SlotGrainM + SlotScallopM + 0.5f)) return 0f;
            return 1f - Smooth(0.5f * SlotSandM, SlotSandM, y - floor);
        }

        public const float CliffSpan = 1.2f, CliffBand = 3f, CliffRimShare = 0.7f, CliffReach = 0.6f, CliffMaxMitre = 0.6f, CliffBulge = 0.05f, CliffSwell = 0.1f, CliffBulgeMaxM = 20f, CliffBatter = 0.12f, CliffTalus = 0.15f, CliffBack = 1.5f, CliffSinkM = 3f, CliffFadeW = 6f, CliffEaseLo = 0.5f, CliffEaseHi = 1.3f, CliffEaseW = 16f, CliffEdgeShare = 0.2f, CliffScreeShare = 0.2f, CliffScreeMaxM = 12f, CliffScreeGrade = 0.7f, CliffLipRunM = 24f, CliffLipLo = 0.2f, CliffLipHi = 0.5f;
        public const float CliffBedM = 4f, CliffBedHardM = 4f, CliffDip = 0.15f, CliffJointM = 8f, CliffJointSpreadM = 6f, CliffJointLean = 0.22f, CliffWarp = 0.12f, CliffWarpM = 24f, CliffBedWave = 0.9f, CliffBedWaveM = 26f, CliffBedWaveYM = 14f, CliffDipMin = 0.07f, CliffJointWave = 0.3f, CliffJointWaveM = 22f, CliffCellWarp = 0.16f, CliffCellWarpM = 7f, CliffColRunBeds = 5f, CliffRampSteps = 2f;
        public const float CliffButtressM = 6.5f, CliffButtressShare = 0.25f, CliffRecessM = 4f, CliffRecessShare = 0.2f, CliffRampM = 1f, CliffLedgeM = 0.8f, CliffLedgeShare = 0.15f, CliffEdgeM = 0.6f, CliffBlockM = 6f, CliffBlockShare = 0.1f, CliffUnderM = 0.8f, CliffJointCutM = 5f, CliffJointCutWM = 1.5f, CliffJointShare = 0.3f, CliffJointRunBeds = 5f, CliffCapM = 5f, CliffCapShare = 0.35f, CliffFootM = 2f, CliffFootBeds = 1f, CliffRockMaxM = 8f, CliffAxisMin = 0.42f;
        public const float CliffStepM = 0.5f, CliffCellM = 2.4f, CliffTiltM = 3.2f, CliffCleftM = 2.2f, CliffCleftWM = 1.4f, CliffCleftShare = 0.45f;

        public float CliffWidthA => N < 0f ? W * (1f + N) : W;
        public float CliffWidthB => N > 0f ? W * (1f - N) : W;

        public bool CliffFrame(float x, float z, out float t, out float q, out float w)
        {
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
            t = q = w = 0f;
            if (len <= 0f) return false;
            float ux = ex / len, uz = ez / len, px = x - Ax, pz = z - Az, a = px * ux + pz * uz;
            q = px * uz - pz * ux;
            float den = len + (F - D) * q;
            if (den < 0.25f * len) return false;
            t = (a - D * q) / den;
            if (t < -1e-4f || t > 1f + 1e-4f) return false;
            t = Math.Max(0f, Math.Min(1f, t));
            w = Lerp(CliffWidthA, CliffWidthB, t);
            return Math.Abs(q) <= w;
        }

        public void CliffPoint(float t, float share, out float x, out float z)
        {
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez), ux = ex / len, uz = ez / len;
            float q = share * Lerp(CliffWidthA, CliffWidthB, t), a = Lerp(D, F, t) * q + t * len;
            x = Ax + ux * a + uz * q;
            z = Az + uz * a - ux * q;
        }

        bool CliffColumn(float x, float z, out float q, out float w, out float rim, out float foot, out float rise, out float m, out float fine, out float ease, out float reach, out float lean, out float sink)
        {
            rim = foot = rise = m = fine = ease = reach = lean = sink = 0f;
            if (!CliffFrame(x, z, out float t, out q, out w)) return false;
            rim = Lerp(Ay, By, t); foot = Lerp(P, T, t); rise = Math.Max(0f, rim - foot); m = Math.Min(w, CliffBulgeMaxM); fine = Math.Min(1f, w / (2f * CliffFadeW));
            float grade = rise / Math.Max(1e-3f, 2f * CliffRimShare * w);
            ease = Smooth(CliffEaseLo, CliffEaseHi, grade) * Smooth(0f, CliffEaseW, w);
            reach = CliffReach * w;
            lean = Lerp(Math.Max(CliffBatter * (1f - 0.5f * H), reach / Math.Max(1e-3f, 0.5f * rise)), CliffBatter * (1f - 0.5f * H), ease);
            sink = CliffSinkM * (1f - Smooth(0f, CliffFadeW, w));
            return true;
        }

        static float CliffTop(float rim, float q, float w) => rim - CliffBack * Math.Max(0f, -q - CliffRimShare * w);

        static float CliffFloor(float foot, float rise, float ease, float lean, float q, float w)
        {
            float scree = Math.Min(CliffScreeMaxM, CliffScreeShare * rise) * ease - CliffScreeGrade * Math.Max(0f, q - 0.5f * lean * rise);
            return foot + Math.Max(scree, CliffTalus * Math.Max(0f, CliffRimShare * w - q)) + CliffBack * Math.Max(0f, q - CliffRimShare * w);
        }

        public void Column(float x, float z, out float lo, out float hi)
        {
            lo = MinY;
            hi = MaxY;
            if (Shape == Scar)
            {
                ScarSpan(x, z, out lo, out hi, out _);
                return;
            }
            if (Shape != Cliff) return;
            if (!CliffColumn(x, z, out float q, out float w, out float rim, out float foot, out float rise, out float m, out float fine, out float ease, out float reach, out float lean, out float sink))
            {
                lo = float.MaxValue;
                hi = float.MinValue;
                return;
            }
            float mid = 0.5f * (rim + foot), spread = ((CliffBulge + CliffSwell) * m + CliffRockMaxM * fine) * ease + ColumnSlackM;
            if (Kind == Add)
            {
                float need = q - CliffBand + sink;
                hi = Math.Min(hi, CliffTop(rim, q, w) + CliffBand - sink + ColumnSlackM);
                if (reach + ColumnSlackM <= need) hi = float.MinValue;
                else if (-reach <= need && lean > ColumnLeanMin) hi = Math.Min(hi, mid + (spread - need) / lean);
                return;
            }
            float lim = q + R - sink;
            lo = Math.Max(lo, CliffFloor(foot, rise, ease, lean, q, w) + sink - R - ColumnSlackM);
            if (-reach >= lim + ColumnSlackM) lo = float.MaxValue;
            else if (reach >= lim && lean > ColumnLeanMin) lo = Math.Max(lo, mid - (lim + spread) / lean);
        }

        public const float ColumnSlackM = 0.25f, ColumnLeanMin = 0.01f;

        public struct Lattice { public int Iy; public bool On; public float A, B, C, D; }

        public struct CliffNoise { public Lattice Bulge, Swell, Warp, Cell, Bed, JointK, JointV; }

        public struct CliffCut
        {
            public bool Ok;
            public float Q, W, Rim, Foot, Rise, M, Fine, Ease, Reach, Lean, Sink;
        }

        public CliffCut CliffAt(float x, float z)
        {
            var c = new CliffCut();
            c.Ok = CliffColumn(x, z, out c.Q, out c.W, out c.Rim, out c.Foot, out c.Rise, out c.M, out c.Fine, out c.Ease, out c.Reach, out c.Lean, out c.Sink);
            return c;
        }

        public bool Reach(in CliffCut c, ref CliffNoise n, float x, float y, float z, out float dist, out float floor)
        {
            if (Shape != Cliff) return Reach(x, y, z, out dist, out floor);
            dist = R;
            floor = float.MaxValue;
            return c.Ok && Contains(x, y, z) && Face(c, ref n, x, y, z, out dist);
        }

        bool Face(float x, float y, float z, out float dist)
        {
            dist = R;
            var c = CliffAt(x, z);
            var n = new CliffNoise();
            return c.Ok && Face(c, ref n, x, y, z, out dist);
        }

        bool Face(in CliffCut c, ref CliffNoise n, float x, float y, float z, out float dist)
        {
            dist = R;
            float q = c.Q, w = c.W, rim = c.Rim, foot = c.Foot, rise = c.Rise, m = c.M, fine = c.Fine, ease = c.Ease, reach = c.Reach, lean = c.Lean, sink = c.Sink;
            uint seed = Seed;
            float edge = Smooth(foot, foot + CliffEdgeShare * rise, y) * Lerp(1f, Smooth(rim, rim - CliffEdgeShare * rise, y), Smooth(CliffLipLo, CliffLipHi, Above)), relief = ease * edge;
            float batter = -lean * (y - 0.5f * (rim + foot)), spread = ((CliffBulge + CliffSwell) * m + CliffRockMaxM * fine) * relief;
            float s, top = 0f, floor = 0f;
            if (Kind == Add)
            {
                top = CliffTop(rim, q, w);
                if (Math.Max(q - Math.Min(reach, batter + spread), y - top) + sink >= CliffBand) return false;
            }
            else
            {
                floor = CliffFloor(foot, rise, ease, lean, q, w);
                if (Math.Max(Math.Max(-reach, batter - spread) - q, floor - y) + sink >= R) return false;
            }
            float o = relief * (m * (CliffBulge * (2f * Value(seed, x / 14f, y / 50f, z / 14f, ref n.Bulge) - 1f) + CliffSwell * (2f * Value(seed ^ 0x3C6EF372u, x / 45f, y / 90f, z / 45f, ref n.Swell) - 1f))
                + fine * RockFace(seed, x, y, z, foot, rim, H, ref n)) + batter;
            o = Math.Max(-reach, Math.Min(reach, o));
            if (Kind == Add)
            {
                s = Math.Max(q - o, y - top) + sink;
                dist = R + s;
                return s < CliffBand;
            }
            s = Math.Max(o - q, floor - y) + sink;
            dist = HoleR + s;
            return s < R;
        }

        static void JointAxis(uint h, out float ax, out float az)
        {
            ax = (CliffAxisMin + (1f - 2f * CliffAxisMin) * Unit(h)) * ((h & 1u) == 0u ? 1f : -1f);
            float a = 1f - ax * ax;
            az = (h & 2u) == 0u ? (float)Math.Sqrt(a) : -(float)Math.Sqrt(a);
        }

        float RockFace(uint seed, float x, float y, float z, float foot, float top, float hard, ref CliffNoise n)
        {
            float soft = 1f - hard, warp = CliffWarp * (2f * Value(seed ^ 0x510E527Fu, x / CliffWarpM, y / (2f * CliffWarpM), z / CliffWarpM, ref n.Warp) - 1f);
            float lean = CliffJointLean * (2f * Unit(Hash(seed, 8, 0, 0)) - 1f), bed = CliffBedM + CliffBedHardM * hard;
            float ja = CliffJointM + CliffJointSpreadM * Unit(Hash(seed, 4, 0, 0));
            JointAxis(Hash(seed, 6, 0, 0), out float dx, out float dz);
            float dm = CliffDipMin + (CliffDip - CliffDipMin) * Unit(Hash(seed, 7, 0, 0));
            dx *= dm;
            dz *= dm;
            float cw = CliffCellWarp * (2f * Value(seed ^ 0x2545F491u, x / CliffCellWarpM, y / CliffCellWarpM, z / CliffCellWarpM, ref n.Cell) - 1f);
            float u = (y + Bed + dx * x + dz * z) / bed + 0.3f * warp + CliffBedWave * (2f * Value(seed ^ 0x4F6CDD1Du, x / CliffBedWaveM, y / CliffBedWaveYM, z / CliffBedWaveM, ref n.Bed) - 1f) + cw;
            JointAxis(Hash(seed, 1, 0, 0), out float ax, out float az);
            JointAxis(Hash(seed, 3, 0, 0), out float bx, out float bz);
            if (Math.Abs(ax * bx + az * bz) > 0.7f) bz = -bz;
            float jb = CliffJointM + CliffJointSpreadM * Unit(Hash(seed, 5, 0, 0));
            float v = (ax * x + az * z + lean * (y - foot)) / ja + 0.5f * warp;
            float k = (bx * x + bz * z - lean * (y - foot)) / jb - 0.5f * warp + CliffJointWave * (2f * Value(seed ^ 0x1B873593u, x / CliffJointWaveM, y / CliffJointWaveM, z / CliffJointWaveM, ref n.JointK) - 1f), fk = (float)Math.Floor(k);
            float kk = k - fk, gk = Math.Min(kk, 1f - kk) * jb;
            int ik = (int)fk, ikj = (int)Math.Floor(k + 0.5f);
            v += CliffJointWave * (2f * Value(seed ^ 0x7C159E3Bu, x / CliffJointWaveM, y / CliffJointWaveM, z / CliffJointWaveM, ref n.JointV) - 1f) - cw;
            float fv = (float)Math.Floor(v), vv = v - fv;
            int iv = (int)fv, ij = (int)Math.Floor(v + 0.5f);
            uint hcol = Hash(seed ^ 0x9B05688Cu, iv, ik, 7);
            u += Unit(hcol * 0x7FEB352Du);
            float fu = (float)Math.Floor(u), uu = u - fu, sg = u / CliffColRunBeds + Unit(hcol * 0x846CA68Bu), fsg = (float)Math.Floor(sg), ss = sg - fsg, run = CliffColRunBeds * bed;
            int iu = (int)fu, isg = (int)fsg;
            float rw = Math.Max(CliffRampM, CliffRampSteps * Step);
            float gj = Math.Min(vv, 1f - vv) * ja, gv = Math.Min(gj, gk), gu = Math.Min(uu, 1f - uu) * bed, gs = Math.Min(ss, 1f - ss) * run, lift = ss * run, side = Smooth(0f, rw, gv), cell = Smooth(0f, rw, Math.Min(gs, gv));
            uint hbed = Hash(seed ^ 0x1F83D9ABu, iu, iv, 2 * ik), hc = Hash(seed ^ 0x6A09E667u, isg, iv, 3 + 2 * ik);
            int jid = gj <= gk ? ij : ikj, jfam = gj <= gk ? 0 : 1;
            float c = Unit(hcol), o = CliffStepM * (2f * Unit(hbed * 0x5851F42Du) - 1f) * Smooth(0f, rw, gu) + CliffCellM * (2f * Unit(hc * 0x7F4A7C15u) - 1f) * cell;
            o += CliffTiltM * ((Unit(hc * 0x6C8E9CF5u) - 0.5f) * (ss - 0.5f) + (Unit(hc * 0x4F1BBCDDu) - 0.5f) * (vv - 0.5f) + (Unit(hc * 0x3AD6E4B1u) - 0.5f) * (kk - 0.5f)) * cell;
            if (Unit(hc ^ 0x5BE0CD19u) < CliffCleftShare) o -= CliffCleftM * (1f - Smooth(0f, Math.Max(CliffCleftWM, rw), Math.Min(gs, gv)));
            if (c < CliffButtressShare * (0.6f + 0.4f * hard)) o += CliffButtressM * (0.6f + 0.4f * Unit(hcol * 0x2C1B3C6Du)) * side;
            else if (c > 1f - CliffRecessShare * (0.6f + 0.4f * soft)) o -= CliffRecessM * (0.5f + 0.5f * Unit(hcol * 0x297A2D39u)) * side;
            float ledge = Unit(hbed) < CliffLedgeShare * (0.5f + 0.5f * hard) ? CliffLedgeM * (0.6f + 0.4f * Unit(hbed * 0x165667B1u)) : 0f;
            o += ledge * Smooth(0f, Math.Max(CliffEdgeM, rw), gu);
            if (Unit(hc) < CliffBlockShare * (0.6f + 0.4f * hard))
                o += CliffBlockM * (0.6f + 0.4f * Unit(hc * 0x2C1B3C6Du)) * Smooth(0f, Math.Max(CliffUnderM, rw), lift) * (1f - Smooth(0.5f * run, run, lift)) * side;
            float ru = u / CliffJointRunBeds, fr = ru - (float)Math.Floor(ru);
            if (Unit(Hash(seed ^ 0xA54FF53Au, jid, (int)Math.Floor(ru), jfam)) < CliffJointShare)
                o -= CliffJointCutM * (0.6f + 0.4f * hard) * (1f - Smooth(0f, Math.Max(CliffJointCutWM, rw), gv)) * Smooth(0f, rw, Math.Min(fr, 1f - fr) * CliffJointRunBeds * bed);
            if (y > top - 1.2f * bed && Unit(Hash(seed ^ 0x3C6EF372u, iv, ik, 1)) < CliffCapShare) o -= CliffCapM * Smooth(top - 1.2f * bed, top, y) * side;
            float above = (y - foot) / bed;
            if (above < CliffFootBeds) o += CliffFootM * Unit(hcol ^ 0x5BE0CD19u) * (1f - Math.Max(0f, above) / CliffFootBeds) * side;
            return Math.Max(-CliffRockMaxM, Math.Min(CliffRockMaxM, o));
        }

        bool Slot(float x, float y, float z, out float dist)
        {
            dist = R;
            if (SlotOut(x, y, z)) return false;
            uint seed = Seed;
            float floor = SlotAxis(x, z, out float t, out float a, out float v), rise = y - floor, rim = P + (T - P) * t;
            float tau = Math.Max(0f, Math.Min(1.2f, rise / Math.Max(1f, rim - floor))), up = Smooth(1.5f, 5f, rise);
            float sway = SlotSway(x, z) + SlotLeanM * up * (2f * Value(seed ^ 0x3C6EF372u, x / 8f, y / 6f, z / 8f) - 1f);
            float dv = v - sway, h = (float)Math.Sqrt(a * a + dv * dv);
            float half = W * (1f + SlotBelly * 4f * tau * (1f - tau) * up - SlotPinch * Smooth(0.6f, 0.9f, tau) * Smooth(2.5f, 4f, rise)) + SlotFlare * Smooth(0.95f, 1.15f, tau)
                + up * (SlotScallopM * (2f * Value(seed ^ 0x510E527Fu, x / 2.6f, y / 1.8f, z / 2.6f) - 1f) + SlotLedgeM * (2f * Value(seed ^ 0x1F83D9ABu, x / 14f, y / 1.3f, z / 14f) - 1f))
                + SlotGrainM * (2f * Value(seed ^ 0x9B05688Cu, x / 0.7f, y / 0.5f, z / 0.7f) - 1f);
            float s = Math.Max(h - half, floor - y);
            if (F > 0f)
            {
                SlotChock(out float cx, out float cy, out float cz);
                float cr = F * (1f + 0.2f * (2f * Value(seed ^ 0x6A09E667u, x / 1.1f, y / 1.1f, z / 1.1f) - 1f));
                s = Math.Max(s, cr - (float)Math.Sqrt(Sq(x - cx) + Sq(y - cy) + Sq(z - cz)));
            }
            dist = HoleR + s;
            return s < R;
        }

        public void SlotChock(out float cx, out float cy, out float cz)
        {
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
            float nx = len > 0f ? -ez / len : 0f, nz = len > 0f ? ex / len : 1f;
            cx = Ax + N * ex;
            cz = Az + N * ez;
            float sway = SlotSway(cx, cz);
            cx += nx * sway;
            cz += nz * sway;
            cy = Ay + (By - Ay) * N + D;
        }

        public float SlotFloor(float x, float z) => SlotAxis(x, z, out _, out _, out _);

        public const float StackBand = 2f, StackLobe = 0.22f, StackLobeM = 11f, StackFluteM = 0.9f, StackLumpM = 1.1f, StackLedgeM = 0.7f, StackNotchM = 1.8f, StackNotchY = 0.7f, StackNotchW = 1.6f, StackFootM = 2.5f, StackShoulderM = 1.2f, StackHoleRough = 0.12f;

        public static float StackReach(float d) => d * (1f + StackLobe) + StackFluteM + StackLumpM + StackFootM + StackBand + 1f;

        bool Stack(float x, float y, float z, out float dist)
        {
            uint seed = Seed;
            float ex = Bx - Ax, ez = Bz - Az, px = x - Ax, pz = z - Az, ll = ex * ex + ez * ez;
            float t = ll > 0f ? Math.Max(0f, Math.Min(1f, (px * ex + pz * ez) / ll)) : 0f;
            float qx = px - t * ex, qz = pz - t * ez, rh = (float)Math.Sqrt(qx * qx + qz * qz);
            float u = Math.Max(0f, Math.Min(1f, y / Math.Max(1f, By))), k = Math.Min(1f, D / 8f);
            float rim = D * (1f + StackLobe * (2f * Value(seed, x / StackLobeM, y / (2f * StackLobeM), z / StackLobeM) - 1f)) * (1f - N * u);
            rim += StackFluteM * k * (2f * Value(seed ^ 0x3C6EF372u, x / 3.5f, y / 15f, z / 3.5f) - 1f);
            rim += StackLumpM * k * (2f * Value(seed ^ 0x510E527Fu, x / 5f, y / 5f, z / 5f) - 1f);
            rim -= StackLedgeM * k * Sq(Value(seed ^ 0x1F83D9ABu, x / 40f, y / 2.6f, z / 40f));
            rim -= StackNotchM * k * Math.Max(0f, 1f - Sq((y - StackNotchY) / StackNotchW)) * (0.6f + 0.4f * Value(seed ^ 0x9B05688Cu, x / 6f, 0f, z / 6f));
            rim += StackFootM * k * Smooth(-1f, -9f, y);
            float top = By + F * (2f * Value(seed ^ 0x6A09E667u, x / 6f, 0f, z / 6f) - 1f) - StackShoulderM * k * Smooth(-4f, 0f, rh - rim);
            float s = Math.Max(rh - rim, Math.Max(y - top, Ay - H - y));
            if (P > 0f)
            {
                float len = (float)Math.Sqrt(ll), hx = x - Ax - 0.5f * ex, hz = z - Az - 0.5f * ez;
                float a = len > 0f ? (hx * ex + hz * ez) / len : hx, dy = (y - T) * (y > T ? 0.8f : 1.25f);
                float hr = P * (1f + StackHoleRough * (2f * Value(seed ^ 0xA54FF53Au, x / 3f, y / 3f, z / 3f) - 1f));
                s = Math.Max(s, hr - (float)Math.Sqrt(a * a + dy * dy));
            }
            dist = R + s;
            return s < StackBand;
        }

        public bool StackOpen(float x, float y, float z) => !Reach(x, y, z, out float dist) || dist >= R;

        float Shell(float x, float y, float z, float qx, float qy, float qz, float t)
        {
            if (Shape != Boulder) return Surface(x, y, z, qx, qy, qz, t);
            float ex = Bx - Ax, ez = Bz - Az, hl = ex * ex + ez * ez, px = x - Ax, pz = z - Az;
            float th = hl > 0 ? Math.Max(0f, Math.Min(1f, (px * ex + pz * ez) / hl)) : 0f, hy = y - Ay - th * (By - Ay);
            float foot = Surface(x, y - hy, z, px - th * ex, 0f, pz - th * ez, th);
            return hy < 0f ? foot : Math.Max(foot, Surface(x, y, z, qx, qy, qz, t));
        }

        float Surface(float x, float y, float z, float qx, float qy, float qz, float t)
        {
            float dist = (float)Math.Sqrt(qx * qx + qy * qy + qz * qz);
            if (P > 0f) dist += R * P * Pinch(t);
            if (N > 0f) dist += Weathering(x, y, z);
            return dist;
        }

        public float BoulderDistance(float x, float y, float z)
        {
            float ex = Bx - Ax, ey = By - Ay, ez = Bz - Az, px = x - Ax, py = y - Ay, pz = z - Az;
            float ll = ex * ex + ey * ey + ez * ez;
            float t = ll > 0 ? Math.Max(0f, Math.Min(1f, (px * ex + py * ey + pz * ez) / ll)) : 0f;
            return Shell(x, y, z, px - t * ex, py - t * ey, pz - t * ez, t);
        }

        const float BeyondSlackM = 1e-3f;

        public bool Beyond(float x, float z, float d)
        {
            if (!RoundsFar || P > 0f) return false;
            float ex = Bx - Ax, ez = Bz - Az, hl = ex * ex + ez * ez, px = x - Ax, pz = z - Az;
            return Beyond(px, pz, ex, ez, hl, R, d);
        }

        internal static bool Beyond(float px, float pz, float ex, float ez, float hl, float r, float d)
        {
            float th = hl > 0 ? Math.Max(0f, Math.Min(1f, (px * ex + pz * ez) / hl)) : 0f, qx = px - th * ex, qz = pz - th * ez, near = r - d + BeyondSlackM;
            return near <= 0f || qx * qx + qz * qz >= near * near;
        }

        public const float Fill = 0.35f, RockBand = 6f, RockFade = 3f, DebrisBand = 4.5f, RockRefM = 10f, RockFineM = 2f;

        public float HoleR => R - 1.25f * R * Blend;

        public float FloorHalf
        {
            get
            {
                float h = HoleR, r = h + Fill * h, c = h - Fill * h;
                return (float)Math.Sqrt(r * r - c * c);
            }
        }

        public const float ReliefLo = 2.2f, ReliefHi = 2.6f;

        public void RockSpan(out float lo, out float hi)
        {
            lo = hi = 0f;
            if (!CaveCarve) return;
            float h = HoleR, k = Math.Min(1f, h / RockRefM);
            lo = 2f * Fill * h + k * ReliefLo;
            hi = k * ReliefHi;
            if (!Natural) return;
            float m = Math.Min(1f, h / ProfileRefM);
            lo += m * (UndercutM + 0.5f * LedgeStepM + CeilDomeM) + LeanMax * (2f * h + 1f) + (CeilShift + WideW + RiftH) * h;
            hi += m * (CeilBumpM + CeilDropM + MoundM + BankM) + (WideH + RiftTopW) * 2f * h;
        }

        uint RockSeed => (uint)(F * 16777216f) * 0x9E3779B1u + 0x7F4A7C15u;

        float Rock(float x, float y, float z, float qx, float qy, float qz, float t, out float floor)
        {
            if (Natural) return Passage(x, y, z, qx, qy, qz, t, out floor);
            float hole = HoleR, sy = qy + Fill * hole;
            bool cell = Shape == CrystalCell;
            float wall = (cell ? Facets(qx, sy, qz) : (float)Math.Sqrt(qx * qx + sy * sy + qz * qz)) - Fill * hole;
            if (N > 0f) wall += N * Lump(x, y, z);
            float k = Math.Min(1f, hole / RockRefM), band = Math.Abs(wall - hole);
            if (band < RockBand * k) wall += (cell ? CellRelief : Shape == Mine ? MineRelief : 1f) * k * Relief(x, y, z) * Math.Min(1f, (RockBand * k - band) / (RockFade * k));
            floor = -qy;
            if (Math.Abs(floor - hole) < DebrisBand * k) floor += k * Debris(x, z);
            return Math.Max(wall, floor);
        }

        public bool Natural => Shape == Cave || Shape == CaveRoom;

        public const float ProfileRefM = 2.2f, BigRefM = 4.5f, LeanMax = 0.35f, LeanSpanM = 9f, SideSpanM = 11f, CeilShift = 0.45f, ShiftSpanM = 13f, SectionSpanM = 12f, WideW = 0.25f, WideH = 0.2f, RiftFloorW = 0.05f, RiftTopW = 0.3f, RiftH = 0.7f;
        public const float LedgeStepM = 1.1f, LedgeRise = 0.6f, UndercutM = 0.6f, UndercutAtM = 0.8f, UndercutSpanM = 0.55f, CeilBumpM = 0.35f, CeilDropM = 0.9f, CeilDomeM = 1.0f, CeilSpanM = 21f, MoundM = 0.3f, BankM = 0.5f;
        const uint ProfileSeed = 0x3C6EF372u;

        float Passage(float x, float y, float z, float qx, float qy, float qz, float t, out float floor)
        {
            float hole = HoleR, m = Math.Min(1f, hole / ProfileRefM), shell = 2f * (float)Math.Sqrt(qx * qx + qy * qy + qz * qz) - R;
            float ex = Bx - Ax, ez = Bz - Az, run = (float)Math.Sqrt(ex * ex + ez * ez);
            float px = run > 1e-3f ? -ez / run : 1f, pz = run > 1e-3f ? ex / run : 0f;
            float u = qx * px + qz * pz, a2 = Math.Max(0f, qx * qx + qz * qz - u * u), half = FloorHalf;
            float k = Math.Min(1f, hole / RockRefM), vf = qy + hole, big = 1f / Math.Max(1f, hole / BigRefM), side = 2f * Value(ProfileSeed ^ 0xA54FF53Au, x / SideSpanM, 0f, z / SideSpanM) - 1f;
            float tilt = CeilShift * hole * (2f * Value(ProfileSeed ^ 0x6A09E667u, x * big / ShiftSpanM, 0f, z * big / ShiftSpanM) - 1f) * Smooth(0.3f * hole, 1.3f * hole, vf);
            float lean = LeanMax * (2f * Value(ProfileSeed ^ 0x510E527Fu, x * big / LeanSpanM, 0f, z * big / LeanSpanM) - 1f), su = u - lean * vf - tilt;
            float sec = Value(ProfileSeed ^ 0xBB67AE85u, x * big / SectionSpanM, 0f, z * big / SectionSpanM), wide = Smooth(0.35f, 0.15f, sec), rift = Smooth(0.65f, 0.85f, sec);
            float sw = 1f + WideW * wide - rift * (RiftFloorW + RiftTopW * Smooth(0f, 1.5f * hole, vf)), sh = 1f - WideH * wide + RiftH * rift;
            float off = Math.Abs(u) / half;
            floor = -qy + m * (MoundM * Value(ProfileSeed ^ 0x5BE0CD19u, x / 4.5f, 0f, z / 4.5f) * Smooth(0.75f, 0.95f, off) + BankM * Smooth(0.75f, 1.05f, off));
            if (Math.Abs(floor - hole) < DebrisBand * k) floor += k * Debris(x, z);
            float most = Math.Max(floor, shell);
            bool own = Fabricked;
            float ledge = Smooth(0.2f, 0.7f, side * su / hole) * Smooth(0.6f, 1.4f, vf), cut = Smooth(0.2f, 0.7f, -side * su / hole);
            var fabric = default(CaveFabric);
            bool known = false;
            if (own && ledge > 0f)
            {
                fabric = Fabric(t, vf);
                known = true;
                ledge *= fabric.Lava * (1f - fabric.Broken);
            }
            float sy = qy + Fill * hole;
            if (ledge > 0f)
            {
                float g = vf / LedgeStepM, gf = g - (float)Math.Floor(g);
                sy += ledge * LedgeRise * LedgeStepM * (gf * gf * gf * (gf * (6f * gf - 15f) + 10f) - gf);
            }
            float near = Math.Min(sw, sh), len = (float)Math.Sqrt(Sq(su / sw) + a2 + Sq(sy / sh)), wall = hole + (len - (1f + Fill) * hole) * near;
            if (wall + N + k * ReliefHi + m * (CeilBumpM + CeilDropM) <= most) return most;
            if (N > 0f) wall += N * Lump(x, y, z);
            float band = Math.Abs(wall - hole);
            if (band < RockBand * k)
            {
                if (own && !known) fabric = Fabric(t, vf);
                float nu = su / (sw * sw), ny = sy / (sh * sh) - lean * nu, nx = qx + (nu - u) * px, nz = qz + (nu - u) * pz;
                float n2 = nx * nx + ny * ny + nz * nz + 1e-6f, back = (hole - wall) * len / (near * n2), steep = Math.Min(1f, near * (float)Math.Sqrt(n2) / (len + 1e-3f));
                nx = x + back * nx;
                ny = y + back * ny;
                nz = z + back * nz;
                float bulge = k * (own ? Structure(nx, ny, nz, fabric, vf) : Relief(nx, ny, nz));
                if (own && bulge > 0f) bulge *= Smooth(ProfileRefM, BigRefM, hole);
                wall += steep * bulge * Math.Min(1f, (RockBand * k - band) / (RockFade * k));
            }
            float under = Math.Max(0f, 1f - Sq((vf - UndercutAtM) / UndercutSpanM));
            wall -= m * UndercutM * cut * under * under;
            float above = Smooth(0.2f * hole, 0.9f * hole, qy);
            if (above > 0f)
            {
                float c = Value(ProfileSeed ^ 0x9B05688Cu, x / CeilSpanM, 0f, z / CeilSpanM);
                float roof = CeilBumpM * (2f * Value(ProfileSeed ^ 0x1F83D9ABu, x / 3.5f, y / 3.5f, z / 3.5f) - 1f) + CeilDropM * Smooth(0.6f, 0.85f, c) - CeilDomeM * Smooth(0.6f, 0.85f, 1f - c);
                wall += m * roof * above;
            }
            return Math.Max(wall, most);
        }

        static float Sq(float v) => v * v;

        internal static float Smooth(float a, float b, float v)
        {
            float t = Math.Max(0f, Math.Min(1f, (v - a) / (b - a)));
            return t * t * (3f - 2f * t);
        }

        public const float CellRelief = 0.3f, MineRelief = 0.3f, FacetJitter = 0.2f;

        float Facets(float x, float y, float z)
        {
            uint seed = RockSeed ^ 0x2545F491u;
            float ca = Unit(Hash(seed, 1, 0, 0)) - 0.5f, sa = Unit(Hash(seed, 2, 0, 0)) - 0.5f, n = (float)Math.Sqrt(ca * ca + sa * sa);
            if (n < 1e-3f) { ca = 1f; sa = 0f; } else { ca /= n; sa /= n; }
            float rx = ca * x - sa * z, rz = sa * x + ca * z, best = float.MinValue;
            float p = 1.618034f, l = (float)Math.Sqrt(1f + p * p), a = 1f / l, b = p / l;
            for (int k = 0; k < 12; k++)
            {
                int s = k / 3, r = k - 3 * s;
                float u = (s & 1) == 0 ? a : -a, v = (s & 2) == 0 ? b : -b;
                float fx = r == 0 ? 0f : r == 1 ? u : v, fy = r == 0 ? u : r == 1 ? v : 0f, fz = r == 0 ? v : r == 1 ? 0f : u;
                float d = (rx * fx + y * fy + rz * fz) * (1f + FacetJitter * Unit(Hash(seed, k, 3, 5)));
                if (d > best) best = d;
            }
            return best;
        }

        float Relief(float x, float y, float z)
        {
            uint seed = RockSeed;
            float w = 3f * (Value(seed ^ 0x1B56C4E9u, x / 9f, y / 9f, z / 9f) - 0.5f);
            float wx = x + w, wy = y + 0.5f * w, wz = z - w;
            float lump = Value(seed, wx / 6f, wy / 5f, wz / 6f);
            float facet = 1f - Math.Abs(2f * Value(seed ^ 0x5851F42Du, wx / 3.6f, wy / 3.2f, wz / 3.6f) - 1f);
            float s = wy / 1.8f + 1.5f * lump, f = s - (float)Math.Floor(s);
            return 2.6f * (lump - 0.5f) + (1f - Coarse) * (0.9f * (facet - 0.5f) + 0.9f * (Ledge(f) - 0.25f));
        }

        public const float LedgeDrop = 0.65f;

        static float Ledge(float f)
        {
            if (f > 1f - LedgeDrop) return Smooth(0f, 1f, (1f - f) / LedgeDrop);
            float t = f / (1f - LedgeDrop);
            return t * t * t;
        }

        float Debris(float x, float z) => 0.35f * Value(RockSeed ^ 0x9E3779B9u, x / 8f, 0f, z / 8f);

        readonly uint Seed => (uint)(S * 16777216f) * 0x9E3779B1u + 0x632BE5ABu;

        public const float TrailPieceM = 8f, TrailDepthMin = 0.06f, TrailDepthMax = 0.2f, TrailCore = 0.55f, TrailWobbleM = 0.3f, TrailBandM = 1f;

        public static FeatureEdit TrailPiece(float ax, float az, float bx, float bz, float half, float clear, float low, float high, float seed) => new FeatureEdit
        {
            Kind = Carve, Shape = Trail, Ax = ax, Az = az, Bx = bx, Bz = bz, Ay = low - TrailBandM, By = high + TrailBandM,
            W = half + clear, T = TrailCore * half, H = TrailBandM, D = TrailDepthMax, S = seed
        };

        public float Groove(float x, float z)
        {
            float ex = Bx - Ax, ez = Bz - Az, l2 = ex * ex + ez * ez;
            float t = l2 > 1e-6f ? Math.Max(0f, Math.Min(1f, ((x - Ax) * ex + (z - Az) * ez) / l2)) : 0f;
            float dx = x - Ax - t * ex, dz = z - Az - t * ez, off = (float)Math.Sqrt(dx * dx + dz * dz);
            if (off >= W + TrailWobbleM) return 0f;
            uint seed = Seed ^ 0x7A11D0E5u;
            float lat = off + TrailWobbleM * (Value(seed, 0.4f * x, 0f, 0.4f * z) - 0.5f);
            if (lat >= W) return 0f;
            float depth = TrailDepthMin + (D - TrailDepthMin) * Value(seed ^ 0x3C6EF372u, 0.08f * x, 1f, 0.08f * z);
            return depth * (1f - Smooth(T, W, lat));
        }

        readonly float Lump(float x, float y, float z)
        {
            float k = 1f / (Wave * R);
            uint seed = Seed;
            return 0.65f * Value(seed, x * k, y * k, z * k) + 0.35f * Value(seed ^ 0x68E31DA4u, 2.1f * k * x, 2.1f * k * y, 2.1f * k * z);
        }

        public float Weathering(float x, float y, float z)
        {
            if (N <= 0f) return 0f;
            if (Shape != Boulder) return N * Lump(x, y, z);
            float k = Grain / (Wave * R);
            return N * ((1f - GrainShare) * Lump(x, y, z) + GrainShare * Value(Seed ^ 0x2545F491u, k * x, k * y, k * z));
        }

        static uint Hash(uint seed, int x, int y, int z)
        {
            uint h = seed ^ ((uint)x * 0x9E3779B1u) ^ ((uint)y * 0x85EBCA77u) ^ ((uint)z * 0xC2B2AE3Du);
            h ^= h >> 16; h *= 0x7FEB352Du;
            h ^= h >> 15; h *= 0x846CA68Bu;
            h ^= h >> 16;
            return h;
        }

        static float Unit(uint h) => (h >> 8) * (1f / 16777216f);

        static float Byte(uint h, int shift) => ((h >> shift) & 255u) * (1f / 255f);

        internal static float Value(uint seed, float x, float y, float z)
        {
            float fx0 = (float)Math.Floor(x), fy0 = (float)Math.Floor(y), fz0 = (float)Math.Floor(z);
            int ix = (int)fx0, iy = (int)fy0, iz = (int)fz0;
            float fx = x - fx0, fy = y - fy0, fz = z - fz0;
            float u = fx * fx * (3f - 2f * fx), v = fy * fy * (3f - 2f * fy), w = fz * fz * (3f - 2f * fz);
            float a = Lerp(Unit(Hash(seed, ix, iy, iz)), Unit(Hash(seed, ix + 1, iy, iz)), u);
            float b = Lerp(Unit(Hash(seed, ix, iy + 1, iz)), Unit(Hash(seed, ix + 1, iy + 1, iz)), u);
            float c = Lerp(Unit(Hash(seed, ix, iy, iz + 1)), Unit(Hash(seed, ix + 1, iy, iz + 1)), u);
            float d = Lerp(Unit(Hash(seed, ix, iy + 1, iz + 1)), Unit(Hash(seed, ix + 1, iy + 1, iz + 1)), u);
            return Lerp(Lerp(a, b, v), Lerp(c, d, v), w);
        }

        static float Value(uint seed, float x, float y, float z, ref Lattice n)
        {
            float fx0 = (float)Math.Floor(x), fy0 = (float)Math.Floor(y), fz0 = (float)Math.Floor(z);
            int ix = (int)fx0, iy = (int)fy0, iz = (int)fz0;
            float fx = x - fx0, fy = y - fy0, fz = z - fz0;
            float u = fx * fx * (3f - 2f * fx), v = fy * fy * (3f - 2f * fy), w = fz * fz * (3f - 2f * fz);
            if (!n.On || n.Iy != iy)
            {
                if (n.On && n.Iy == iy - 1) { n.A = n.B; n.C = n.D; }
                else
                {
                    n.A = Lerp(Unit(Hash(seed, ix, iy, iz)), Unit(Hash(seed, ix + 1, iy, iz)), u);
                    n.C = Lerp(Unit(Hash(seed, ix, iy, iz + 1)), Unit(Hash(seed, ix + 1, iy, iz + 1)), u);
                }
                n.B = Lerp(Unit(Hash(seed, ix, iy + 1, iz)), Unit(Hash(seed, ix + 1, iy + 1, iz)), u);
                n.D = Lerp(Unit(Hash(seed, ix, iy + 1, iz + 1)), Unit(Hash(seed, ix + 1, iy + 1, iz + 1)), u);
                n.Iy = iy;
                n.On = true;
            }
            return Lerp(Lerp(n.A, n.B, v), Lerp(n.C, n.D, v), w);
        }

        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        float Pinch(float t)
        {
            float span = Math.Max(T, 1f - T), u = (t - T) / span;
            return Math.Max(0f, 1f - u * u);
        }

        public float PadGap(float x, float z, out float top) => PadGap(x, z, out top, out _);

        float PadGap(float x, float z, out float top, out int sides, int only = 15, float drop = PadSteepM)
        {
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
            float ux = len > 0 ? ex / len : 1f, uz = len > 0 ? ez / len : 0f;
            float px = x - 0.5f * (Ax + Bx), pz = z - 0.5f * (Az + Bz), half = 0.5f * len, along = px * ux + pz * uz, across = pz * ux - px * uz;
            float a = Math.Max(Math.Abs(along) - half, 0f), b = Math.Max(Math.Abs(across) - W, 0f);
            top = Ay + (By - Ay) * (len > 0 ? Math.Max(0f, Math.Min(1f, 0.5f + along / len)) : 0.5f);
            sides = (a > 0 ? (along < 0 ? 4 : 8) : 0) | (b > 0 ? (across < 0 ? 1 : 2) : 0);
            if ((sides & 12 & only) == 0) a = 0f;
            if ((sides & 3 & only) == 0) b = 0f;
            int steep = sides & (PadCuts | PadFills);
            if (steep != 0 && T > drop)
            {
                if ((steep & 12) != 0) a = PadFall(a, steep & 12, drop);
                if ((steep & 3) != 0) b = PadFall(b, steep & 3, drop);
            }
            return (float)Math.Sqrt(a * a + b * b);
        }

        float PadFall(float gap, int side, float drop) => Kind == Add && (PadFills & side) != 0 && gap < PadEdgeM ? 0f : gap * T / PadRun(side, drop);

        float PadBankGap(float x, float z, out float top, out int sides) => PadGap(x, z, out top, out sides, 15, PadDropM);

        internal struct PadSpot
        {
            float ax, ay, az, bx, by, bz, r, w, t, f;
            public float Gap, Top;
            public int Sides;

            public PadSpot(in FeatureEdit e) : this()
            {
                ax = e.Ax; ay = e.Ay; az = e.Az; bx = e.Bx; by = e.By; bz = e.Bz;
                r = e.R; w = e.W; t = e.T; f = e.F;
            }

            public bool Fits(in FeatureEdit e) => e.Ax == ax && e.Ay == ay && e.Az == az && e.Bx == bx && e.By == by && e.Bz == bz && e.R == r && e.W == w && e.T == t && e.F == f;
        }

        internal PadSpot PadSpotAt(float x, float z)
        {
            var spot = new PadSpot(this);
            spot.Gap = PadBankGap(x, z, out spot.Top, out spot.Sides);
            return spot;
        }

        internal bool PadReach(in PadSpot spot, bool twin, float x, float z, out bool flat, out float level)
        {
            float p = twin && (spot.Sides & (PadCuts | PadFills)) != 0 ? PadBankGap(x, z, out _, out _) : spot.Gap, rise = PadRise(p);
            flat = Kind == Add || p <= 0f || PadCuts == 0;
            level = Kind == Carve ? spot.Top + rise : spot.Top - rise;
            return p < T;
        }

        internal float PadDist(float level, float y) => Kind == Carve ? level - y + HoleR : R - (level - y);

        public float PadClimb => Math.Abs(By - Ay) / Math.Max(1e-3f, (float)Math.Sqrt((Bx - Ax) * (Bx - Ax) + (Bz - Az) * (Bz - Az)));

        float PadRise(float p) => H * p / T * (Kind == Carve ? p / T : 1f);

        public float Lay(float x, float z, float h)
        {
            float p = PadBankGap(x, z, out float top, out _);
            return p >= T ? h : Kind == Carve ? Math.Min(h, top + PadRise(p)) : Math.Max(h, top - PadRise(p));
        }

        public const float PadSteepM = 0.3f, PadDropM = 0.05f, PadEdgeM = 0.01f;

        public int PadCuts => Shape == Pad ? (int)F & 15 : 0;

        public int PadFills => Shape == Pad ? ((int)F >> 4) & 15 : 0;

        public int PadStyle => Shape == Pad ? ((int)F >> 8) & 255 : 0;

        public const int PadTilled = 1 << 16, PadBank = 1 << 17, PadFooting = 1 << 18;

        public bool Tilled => Shape == Pad && ((int)F & PadTilled) != 0;

        public bool Bank => Shape == Pad && ((int)F & PadBank) != 0;

        public bool Footing => Shape == Pad && ((int)F & PadFooting) != 0;

        public bool PadRoad => Shape == Pad && P > 0f;

        public bool PadSeam => PadRoad && W <= 0.5f * ObjectField.SeamM;

        public const int PadTread = 255;

        public bool Tread => Shape == Pad && PadStyle == PadTread;
        public bool HousePlot => Shape == Pad && !Tread && !PadRoad && !Tilled && !Bank && !Footing;

        bool Plot(float x, float y, float z, out float dist) => Plot(x, y, z, out dist, out _);

        bool Plot(float x, float y, float z, out float dist, out float floor)
        {
            float p = PadBankGap(x, z, out float top, out int sides);
            dist = R;
            floor = float.MaxValue;
            if (p >= T) return false;
            float rise = PadRise(p);
            int cut = Kind == Carve && p > 0f ? sides & PadCuts : 0;
            if (cut != 0)
            {
                float g = p * PadFaceRun / T, rest = 0f;
                if (cut != sides)
                {
                    float c = PadGap(x, z, out _, out _, cut);
                    g = c * PadFaceRun / T;
                    rest = H * Math.Max(0f, p * p - c * c) / (T * T);
                }
                dist = HoleR - Cut(y - top - rest, -CutFace(x, y, z, top, g), CutToe(g));
                floor = HoleR + top + rest - y;
                return true;
            }
            dist = Kind == Carve ? top + rise - y + HoleR : R - (top - rise - y);
            return true;
        }

        public const float RecessDroop = 0.5f, RecessFrontM = 8f, RecessRoofM = 0.8f, RecessRoofRunM = 9f, RecessBackRunM = 13f, RecessBackVary = 0.45f, RecessHeel = 0.75f, RecessBedM = 2.2f, RecessBedIn = 0.12f;

        public bool Recessed => Kind == Carve && Shape == Overhang && W > 0f;

        bool Recess(float x, float y, float z, out float dist)
        {
            uint seed = Seed;
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez) + 1e-6f, px = x - Ax, pz = z - Az;
            float u = (px * ex + pz * ez) / len, v = (pz * ex - px * ez) / len, t = Math.Max(0f, Math.Min(1f, u / len));
            float roof = Ay + (By - Ay) * t + RecessRoofM * (2f * Value(seed, x / RecessRoofRunM, 0f, z / RecessRoofRunM) - 1f);
            float q = Math.Max(0f, Math.Min(1f, (roof - y) / H)), past = Math.Max(0f, Math.Max(-u, u - len));
            float deep = (D + (F - D) * t) * (1f - RecessBackVary * Value(seed ^ 0x2F6B19D3u, x / RecessBackRunM, 2f * y / RecessBackRunM, z / RecessBackRunM)) * (1f - RecessHeel * q * q);
            deep -= RecessBedIn * D * Value(seed ^ 0x6A09E667u, x / RecessBackRunM, y / RecessBedM, z / RecessBackRunM);
            float s = Math.Max(-v - deep, v - RecessFrontM), drop = 0f;
            if (past > 0f)
            {
                float off = (float)Math.Sqrt(past * past + v * v), wide = deep + (RecessFrontM - deep) * (0.5f + 0.5f * v / off);
                s = off - wide;
                drop = RecessDroop * H * Math.Min(1f, past * past / (wide * wide));
            }
            s = Math.Max(Math.Max(y - roof + drop, roof - H - y), s);
            dist = s + R - 1.25f * R * Blend;
            return dist < R;
        }

        public readonly float SlabGap(float x, float y, float z)
        {
            Slab(x, y, z, out float dist);
            return dist;
        }

        readonly bool Slab(float x, float y, float z, out float dist)
        {
            float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
            float ux = len > 0 ? ex / len : 1f, uz = len > 0 ? ez / len : 0f;
            float px = x - 0.5f * (Ax + Bx), pz = z - 0.5f * (Az + Bz), half = 0.5f * len;
            float along = px * ux + pz * uz, across = pz * ux - px * uz, sn = Math.Max(-1f, Math.Min(1f, along / (half + W)));
            float wide = W * (1f - Math.Abs(T) * (0.5f - 0.5f * (T > 0f ? sn : -sn)));
            float a = Math.Max(Math.Abs(along) - half, 0f);
            float b = Math.Max(Math.Abs(across) - wide, 0f);
            float dy = y - 0.5f * (Ay + By), h = H;
            if (dy > 0f && D > 0f)
            {
                float ea = along / (half + W + R), eb = across / (W + R);
                h -= D * Math.Min(1f, ea * ea + eb * eb);
            }
            float c = Math.Max(Math.Abs(dy) - h, 0f);
            dist = (float)Math.Sqrt(a * a + b * b + c * c);
            if (N > 0f) dist += N * Lump(x, y, z);
            return dist < R;
        }

        bool Basin(float x, float y, float z, out float dist)
        {
            float dx = x - Ax, dz = z - Az, ay = Ay;
            if (Bx != Ax || Bz != Az)
            {
                float fx = Bx - Ax, fz = Bz - Az, t = Math.Max(0f, Math.Min(1f, (dx * fx + dz * fz) / (fx * fx + fz * fz)));
                dx -= t * fx;
                dz -= t * fz;
                ay += t * (By - Ay);
            }
            float lobe = Lobed ? (Outline(dx, dz) - 1f) * CrustR : 0f;
            float h = Math.Max(y - ay + H, 0f);
            if (D > 0f)
            {
                float j = 0.6f * Value(Seed ^ 0x3C6EF372u, x / 3f, 0f, z / 3f), s = h / D + j, i = (float)Math.Floor(s), f = s - i;
                float f2 = f * f;
                h = Math.Max(0f, D * (i + Lerp(f, f2 * f2, Riser) - j));
            }
            float rad = T != 0f ? W - T * h : W;
            float wob = P > 0f ? P * rad * Value(Seed, x / 1.5f, 0f, z / 1.5f) : 0f;
            if (P < 0f)
            {
                float l = Math.Max(W, LobeM);
                wob += P * W * (1f - Value(Seed ^ 0xA54FF53Au, x / l, 0f, z / l));
            }
            float a = (float)Math.Sqrt(dx * dx + dz * dz) - rad - wob - lobe;
            if (T != 0f) a /= (float)Math.Sqrt(1f + T * T);
            a = Math.Max(a, 0f);
            float c = Math.Max(Math.Abs(y - ay) - H, 0f);
            dist = (float)Math.Sqrt(a * a + c * c);
            if (N > 0f)
            {
                float sc = Math.Max(1f, LumpM / (Wave * R));
                dist += N * Lump(x / sc, y / sc, z / sc);
            }
            return dist < R;
        }

        public const float CrustReach = 3f, CrustWarp = 0.4f;

        public bool Crusts => Shape == Spring && Kind == Add && F < 0.5f;

        public float CrustR => R + W + Math.Abs(T) * H;

        public float CrustExtent => CrustR * (1f + (CrustReach - 1f) * (1f + CrustWarp));

        public float Crust(float x, float z)
        {
            float rf = CrustR, dx = x - Ax, dz = z - Az, ext = CrustExtent;
            if (Math.Abs(dx) >= ext || Math.Abs(dz) >= ext) return 0f;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
            if (dist >= ext) return 0f;
            uint seed = Seed ^ 0x2C1B3C6Du;
            float k = 1f / rf;
            float n = 0.5f * Value(seed, x * k, 0f, z * k) + 0.3f * Value(seed ^ 0x297A2D39u, 2.3f * k * x, 0f, 2.3f * k * z) + 0.2f * Value(seed ^ 0x1B873593u, 5.1f * k * x, 0f, 5.1f * k * z);
            float t = (dist - rf) / ((CrustReach - 1f) * rf) + 2f * CrustWarp * (n - 0.5f);
            t = Math.Max(0f, Math.Min(1f, t));
            return 1f - t * t * (3f - 2f * t);
        }

        public const float FertileWarp = 0.45f;


        public bool Footprinted => (Shape == Boulder && !Fine) || Shape == Spring || Shape == Scar;

        public float FootReach => Math.Max(Math.Max(MaxX - Ax, Ax - MinX), Math.Max(MaxZ - Az, Az - MinZ)) + (Crusts ? CrustExtent : 0f);

        public void FootBox(out float x0, out float z0, out float x1, out float z1)
        {
            float ext = Crusts ? CrustExtent : 0f;
            x0 = Math.Min(MinX, Ax - ext); z0 = Math.Min(MinZ, Az - ext);
            x1 = Math.Max(MaxX, Ax + ext); z1 = Math.Max(MaxZ, Az + ext);
        }

        public float FootGap(float x, float z)
        {
            FootBox(out float x0, out float z0, out float x1, out float z1);
            float cx = Math.Max(x0, Math.Min(x, x1)), cz = Math.Max(z0, Math.Min(z, z1));
            return (float)Math.Sqrt((cx - x) * (cx - x) + (cz - z) * (cz - z));
        }

        public bool Oasis => Shape == Spring && Kind == Carve && F <= -ObjectField.OasisTag;

        public float OasisR => -F - ObjectField.OasisTag;

        public float FertileExtent => ObjectField.OasisMargin(OasisR) + ObjectField.OasisRingM * FertileWarp;

        public float Fertile(float x, float z)
        {
            float r = OasisR, dx = x - Ax, dz = z - Az, ext = FertileExtent;
            if (Math.Abs(dx) >= ext || Math.Abs(dz) >= ext) return 0f;
            float dist = (float)Math.Sqrt(dx * dx + dz * dz);
            if (dist >= ext) return 0f;
            uint seed = Seed ^ 0x5F356495u;
            float k = 1f / ObjectField.OasisRingM;
            float n = 0.5f * Value(seed, x * k, 0f, z * k) + 0.3f * Value(seed ^ 0x297A2D39u, 2.3f * k * x, 0f, 2.3f * k * z) + 0.2f * Value(seed ^ 0x1B873593u, 5.1f * k * x, 0f, 5.1f * k * z);
            float t = (dist - r) / ObjectField.OasisRingM + 2f * FertileWarp * (n - 0.5f);
            t = Math.Max(0f, Math.Min(1f, t));
            return 1f - t * t * (3f - 2f * t);
        }

        public bool Under(float x, float z)
        {
            if (Shape == Pad) return PadGap(x, z, out _) <= T;
            if (Shape == Spring)
            {
                float sx = x - Ax, sz = z - Az, rr = Spread + R, gx = Bx - Ax, gz = Bz - Az, gg = gx * gx + gz * gz;
                if (gg > 0f)
                {
                    float u = Math.Max(0f, Math.Min(1f, (sx * gx + sz * gz) / gg));
                    sx -= u * gx;
                    sz -= u * gz;
                }
                return sx * sx + sz * sz <= rr * rr;
            }
            if (Shape == Cenote)
            {
                float len = CenoteAxis(out float ux, out float uz), px = x - Ax, pz = z - Az, u = px * ux + pz * uz, v = pz * ux - px * uz, rw = CenoteWall + R;
                if (px * px + pz * pz <= rw * rw) return true;
                float wg = 1.3f * CenoteGullyM + CenoteFlare * Math.Max(0f, u - D) + R;
                return u >= 0f && u <= len && Math.Abs(v) <= wg;
            }
            if (Shape == SlotCanyon)
            {
                SlotAxis(x, z, out _, out float a, out float v);
                return a * a + v * v <= Sq(Spread + R);
            }
            if (Shape == Cliff) return CliffFrame(x, z, out _, out _, out _);
            if (Shape == Scar) return ScarDepth(x, z, out _);
            if (Recessed)
            {
                float rx = Bx - Ax, rz = Bz - Az, rl = (float)Math.Sqrt(rx * rx + rz * rz) + 1e-6f, u = ((x - Ax) * rx + (z - Az) * rz) / rl, v = ((z - Az) * rx - (x - Ax) * rz) / rl;
                return u >= -W - R && u <= rl + W + R && v >= -W - R && v <= RecessFrontM + R;
            }
            if (W > 0f)
            {
                float ex = Bx - Ax, ez = Bz - Az, len = (float)Math.Sqrt(ex * ex + ez * ez);
                float ux = len > 0 ? ex / len : 1f, uz = len > 0 ? ez / len : 0f;
                float px = x - 0.5f * (Ax + Bx), pz = z - 0.5f * (Az + Bz);
                float a = Math.Max(Math.Abs(px * ux + pz * uz) - 0.5f * len, 0f), b = Math.Max(Math.Abs(pz * ux - px * uz) - W, 0f);
                return a * a + b * b <= R * R;
            }
            float fx = Bx - Ax, fz = Bz - Az, ll = fx * fx + fz * fz, qx0 = x - Ax, qz0 = z - Az;
            float t = ll > 0 ? Math.Max(0f, Math.Min(1f, (qx0 * fx + qz0 * fz) / ll)) : 0f;
            float qx = qx0 - t * fx, qz = qz0 - t * fz;
            return qx * qx + qz * qz <= R * R;
        }

        public float Hole(float dist) => dist - (R - 1.25f * R * Blend);

        public static float Cut(float d, float c, float k)
        {
            if (k == 0f) return Math.Min(d, c);
            float h = Math.Max(0f, Math.Min(1f, 0.5f + 0.5f * (c - d) / k));
            return c + (d - c) * h - k * h * (1 - h);
        }
    }

    public interface IEditList
    {
        int Count { get; }
        FeatureEdit At(int k);
    }

    public interface IEditCells<TE> where TE : struct, IEditList
    {
        TE Cell(float x, float z);
    }

    public struct NoEdits : IEditList
    {
        public int Count => 0;
        public FeatureEdit At(int k) => default;
    }

    public struct EditArray : IEditList
    {
        public FeatureEdit[] Items;
        public int Count => Items == null ? 0 : Items.Length;
        public FeatureEdit At(int k) => Items[k];
    }

    public struct CellEdits<TEdits> : IEditList where TEdits : struct, IEditList
    {
        const int Most = 64, Window = 1024;
        const ulong Lanes = 0x0001000100010001UL;
        TEdits all;
        ulong w0, w1, w2, w3, w4, w5, w6, w7, w8, w9, w10, w11, w12, w13, w14, w15;
        ulong p0, p1, p2, p3;
        int count, lo;
        bool every, bits;

        public int Count => every ? all.Count : count;
        public FeatureEdit At(int k) => all.At(every ? k : bits ? Bit(k) : Packed(k));

        int Packed(int k) => (int)(Word(k >> 2) >> (16 * (k & 3)) & 65535);

        ulong Word(int w) => w switch { 0 => w0, 1 => w1, 2 => w2, 3 => w3, 4 => w4, 5 => w5, 6 => w6, 7 => w7, 8 => w8, 9 => w9, 10 => w10, 11 => w11, 12 => w12, 13 => w13, 14 => w14, _ => w15 };

        int Before(int w) => (int)((w < 8 ? w < 4 ? p0 : p1 : w < 12 ? p2 : p3) >> (16 * (w & 3)) & 65535);

        public CellEdits(TEdits edits, float x0, float z0, float x1, float z1) : this()
        {
            all = edits;
            for (int q = 0, n = edits.Count; q < n && !every; q++)
            {
                var e = edits.At(q);
                if (e.RoundsFar || (e.MaxX >= x0 && e.MinX <= x1 && e.MaxZ >= z0 && e.MinZ <= z1 && e.Near(0.5f * (x0 + x1), 0.5f * (z0 + z1), 0.5f * (x1 - x0), 0.5f * (z1 - z0)))) Add(q);
            }
        }

        public CellEdits(TEdits edits, in EditRow row, float x0, float x1) : this()
        {
            all = edits;
            if (row.Full)
            {
                for (int q = 0, n = edits.Count; q < n && !every; q++)
                {
                    var e = edits.At(q);
                    bool keep = row.Far && e.RoundsFar;
                    if (!keep && (e.MaxZ < row.Z0 || e.MinZ > row.Z1 || e.MaxX < x0 || e.MinX > x1)) continue;
                    if (!e.Near(0.5f * (x0 + x1), row.MidZ, 0.5f * (x1 - x0), row.HalfZ)) continue;
                    Add(q);
                }
                return;
            }
            for (int q = 0; q < row.Count && !every; q++)
            {
                if (row.MaxX[q] < x0 || row.MinX[q] > x1) continue;
                if (row.Shaped && !edits.At(row.Pick[q]).Near(0.5f * (x0 + x1), row.MidZ, 0.5f * (x1 - x0), row.HalfZ)) continue;
                Add(row.Pick[q]);
            }
        }

        void Add(int q)
        {
            if (!bits && (count == Most || q > 65535)) ToBits(q);
            if (bits)
            {
                if (q - lo >= Window) { every = true; Fallbacks.Add(Fallbacks.CellEditsEvery); return; }
                Set(q - lo);
                count++;
                return;
            }
            Or(count >> 2, (ulong)q << (16 * (count & 3)));
            count++;
        }

        void Or(int w, ulong v)
        {
            switch (w)
            {
                case 0: w0 |= v; break;
                case 1: w1 |= v; break;
                case 2: w2 |= v; break;
                case 3: w3 |= v; break;
                case 4: w4 |= v; break;
                case 5: w5 |= v; break;
                case 6: w6 |= v; break;
                case 7: w7 |= v; break;
                case 8: w8 |= v; break;
                case 9: w9 |= v; break;
                case 10: w10 |= v; break;
                case 11: w11 |= v; break;
                case 12: w12 |= v; break;
                case 13: w13 |= v; break;
                case 14: w14 |= v; break;
                default: w15 |= v; break;
            }
        }

        void ToBits(int q)
        {
            var old = this;
            lo = count > 0 ? Packed(0) : q;
            w0 = w1 = w2 = w3 = w4 = w5 = w6 = w7 = w8 = w9 = w10 = w11 = w12 = w13 = w14 = w15 = 0;
            bits = true;
            for (int k = 0; k < old.count; k++) Set(old.Packed(k) - lo);
        }

        void Set(int i)
        {
            int w = i >> 6;
            Or(w, 1UL << (i & 63));
            if (w < 3) p0 += Lanes << (16 * (w + 1));
            if (w < 7) p1 += w < 4 ? Lanes : Lanes << (16 * (w - 3));
            if (w < 11) p2 += w < 8 ? Lanes : Lanes << (16 * (w - 7));
            if (w < 15) p3 += w < 12 ? Lanes : Lanes << (16 * (w - 11));
        }

        int Bit(int k)
        {
            int w = 15;
            while (Before(w) > k) w--;
            ulong x = Word(w);
            for (int r = k - Before(w); r > 0; r--) x &= x - 1;
            x &= ~x + 1;
            int t = 0;
            if ((x & 0xFFFFFFFF00000000UL) != 0) t += 32;
            if ((x & 0xFFFF0000FFFF0000UL) != 0) t += 16;
            if ((x & 0xFF00FF00FF00FF00UL) != 0) t += 8;
            if ((x & 0xF0F0F0F0F0F0F0F0UL) != 0) t += 4;
            if ((x & 0xCCCCCCCCCCCCCCCCUL) != 0) t += 2;
            if ((x & 0xAAAAAAAAAAAAAAAAUL) != 0) t += 1;
            return lo + 64 * w + t;
        }
    }

    public ref struct EditRow
    {
        public const int Most = 512;
        public Span<int> Pick;
        public Span<float> MinX, MaxX;
        public int Count;
        public bool Full, Shaped, Far;
        public uint Shapes;
        public float MidZ, HalfZ, Z0, Z1;

        public void Fill<TEdits>(TEdits edits, float z0, float z1, bool far) where TEdits : struct, IEditList
        {
            Count = 0;
            Full = Shaped = false;
            Shapes = 0;
            Far = far;
            Z0 = z0;
            Z1 = z1;
            MidZ = 0.5f * (z0 + z1);
            HalfZ = 0.5f * (z1 - z0);
            for (int q = 0, n = edits.Count; q < n; q++)
            {
                var e = edits.At(q);
                bool keep = far && e.RoundsFar;
                if (!keep && (e.MaxZ < z0 || e.MinZ > z1)) continue;
                if (Count == Pick.Length) { Full = true; Shapes = uint.MaxValue; Fallbacks.Add(Fallbacks.EditRowFull); return; }
                Pick[Count] = q;
                if (e.MaxZ >= z0 && e.MinZ <= z1) Shapes |= 1u << e.Shape;
                Shaped |= e.Shape == FeatureEdit.Scar || e.Shape == FeatureEdit.Pad;
                MinX[Count] = keep ? float.MinValue : e.MinX;
                MaxX[Count++] = keep ? float.MaxValue : e.MaxX;
            }
        }
    }

    public struct NearEdit
    {
        public const int Trail = 0, Pad = 1, Twin = 2, Round = 3, Other = 4;
        public int Index, Sort;
        public float MinX, MaxX, MinY, MaxY, MinZ, MaxZ, Ax, Az, RunX, RunZ, Ll, R;

        public NearEdit(ref FeatureEdit e, int q) : this()
        {
            Index = q;
            Sort = e.Shape == FeatureEdit.Trail ? Trail : e.Shape == FeatureEdit.Pad ? Pad : e.RoundsFar ? Round : Other;
            MinX = e.MinX; MaxX = e.MaxX; MinY = e.MinY; MaxY = e.MaxY; MinZ = e.MinZ; MaxZ = e.MaxZ;
            if (Sort != Round) return;
            Ax = e.Ax; Az = e.Az; RunX = e.Bx - e.Ax; RunZ = e.Bz - e.Az; Ll = RunX * RunX + RunZ * RunZ;
            R = e.P > 0f ? float.MaxValue : e.R;
        }

        public readonly bool Holds(float x, float y, float z) => x >= MinX && x <= MaxX && y >= MinY && y <= MaxY && z >= MinZ && z <= MaxZ;

        public readonly bool Meets(float x0, float x1, float y0, float y1, float z0, float z1) => x1 >= MinX && x0 <= MaxX && y1 >= MinY && y0 <= MaxY && z1 >= MinZ && z0 <= MaxZ;

        public readonly bool Beyond(float x, float z, float d) => R < float.MaxValue && FeatureEdit.Beyond(x - Ax, z - Az, RunX, RunZ, Ll, R, d);
    }

    public struct EditAt
    {
        public int Near;
        public bool Flat;
        public float Level;
    }

    public struct EditEffect
    {
        public const int Slots = 1024;
        const float SlotsPerM = 4096f;
        public float X, Y, Z, From, Top, Laid, Floor, K;

        public static void Forget(Span<EditEffect> known)
        {
            for (int q = 0; q < known.Length; q++) known[q].X = float.NaN;
        }

        public static int Slot(float x, float y, float z, int slots)
        {
            uint h = (uint)(int)(x * SlotsPerM) * 0x9E3779B1u;
            h = (h ^ h >> 15) + (uint)(int)(z * SlotsPerM) * 0x85EBCA77u;
            h = (h ^ h >> 13) + (uint)(int)(y * SlotsPerM) * 0xC2B2AE3Du;
            return (int)(h ^ h >> 16) & slots - 1;
        }

        public readonly bool Knows(float d, float x, float y, float z) => x == X && y == Y && z == Z && d >= From;

        public readonly float On(float d)
        {
            d = Math.Max(d, Top);
            return Floor < float.MaxValue ? Math.Max(Laid, FeatureEdit.Cut(d, Floor, K)) : d;
        }
    }

    public struct EditedSolid<TCols, TEdits> : ISolidField where TCols : struct, IColumnField where TEdits : struct, IEditList
    {
        public TCols Columns;
        public TEdits Edits;
        public float StepM;
        public uint Without;

        const uint Ways = 1u << FeatureEdit.Trail | 1u << FeatureEdit.Cliff, Hollows = 1u << FeatureEdit.Cave | 1u << FeatureEdit.CaveRoom, Stones = 1u << FeatureEdit.Boulder;

        bool Any(uint shapes) => (shapes & ~Without) != 0;

        public float Density(int i, int j, int k) => Features.Apply(Columns, Edits, Columns.Height(i, k) - j * StepM, i, j, k, StepM);
        public bool Sharp(int i, int j, int k) => Any(~(Ways | 1u << FeatureEdit.Scar)) && Features.Covers(Edits, i * StepM, j * StepM, k * StepM, StepM);
        public bool Round(int i, int j, int k) => Any(Stones) && Features.Rounds(Edits, i * StepM, j * StepM, k * StepM, StepM);
        public bool Rough(int i, int j, int k) => Any(StepM < NearField.NodeStep(0) ? ~(Ways | Stones | 1u << FeatureEdit.Pad) : Hollows) && Features.Roughs(Edits, i * StepM, j * StepM, k * StepM, StepM);
        public float Base(int i, int j, int k) => Features.Level(Columns, Columns.Height(i, k) - j * StepM, i, k, StepM);
        public float Ground(float x, float z) => Columns.At(x, z);

        public float Edit(float d, float x, float y, float z) => Features.Edit(Edits, d, x, y, z, true);
        public int Gather(float x0, float x1, float y0, float y1, float z0, float z1, Span<NearEdit> near) => Features.Gather(Edits, x0, x1, y0, y1, z0, z1, near);
        public float Edit(ReadOnlySpan<NearEdit> near, int count, float d, float x, float y, float z, ref EditEffect known) => Features.Edit(Edits, near, count, d, x, y, z, ref known);
        public int Reach(ReadOnlySpan<NearEdit> near, int count, float x, float z, float lo, float hi, Span<EditAt> reach) => Features.Reach(Edits, near, count, x, z, lo, hi, reach);
        public float Edit(ReadOnlySpan<NearEdit> near, ReadOnlySpan<EditAt> reach, int count, float d, float x, float y, float z, ref EditEffect known) => Features.Edit(Edits, near, reach, count, d, x, y, z, ref known);
    }

    public static class Features
    {
        public const float TileM = 360f, MarginM = 33.75f;
        public const int EdgeCells = 3;
        public const float ReferenceCellM = 45f;
        public const float CaveMinDrop = 30f, CaveRoof = 12f, CaveGrade = 0.18f, RoofSampleM = 4f;
        public const float CaveHollow = 1f - 1.25f * FeatureEdit.Blend, JoinBlend = 0.25f;
        public const float LatticeStepM = WorldConfig.ReferenceMeters, MinRadiusSteps = 1.25f;

        public static float Apply<TCols, TEdits>(TCols columns, TEdits edits, float d, int i, int j, int k, float s) where TCols : struct, IColumnField where TEdits : struct, IEditList
            => Edit(edits, Level(columns, d, i, k, s), i * s, j * s, k * s);

        public static float Edit<TEdits>(TEdits edits, float d, float x, float y, float z, bool smooth = false) where TEdits : struct, IEditList
        {
            var mix = new EditMix(d);
            Fallbacks.Add(Fallbacks.EditChecks, edits.Count);
            for (int q = 0, n = edits.Count; q < n; q++)
            {
                var e = edits.At(q);
                if (e.Shape == FeatureEdit.Trail)
                {
                    mix.Tread(ref e, x, y, z);
                    continue;
                }
                mix.Settle();
                if (mix.Whole && e.Beyond(x, z, mix.D)) continue;
                if (e.Reach(x, y, z, out float dist, out float floor) || e.Flank(dist)) mix.Lay(edits, ref e, q, dist, floor, x, y, z);
                else if (smooth && mix.Whole && e.RoundsFar) mix.Round(ref e, x, y, z);
            }
            mix.Settle(true);
            return mix.D;
        }

        public const int NearMost = 64;

        public static int Gather<TEdits>(TEdits edits, float x0, float x1, float y0, float y1, float z0, float z1, Span<NearEdit> near) where TEdits : struct, IEditList
        {
            int count = 0;
            bool trail = false;
            var last = new FeatureEdit.PadSpot();
            Fallbacks.Add(Fallbacks.EditChecks, edits.Count);
            for (int q = 0, n = edits.Count; q < n; q++)
            {
                var e = edits.At(q);
                var a = new NearEdit(ref e, q);
                trail |= a.Sort == NearEdit.Trail;
                if (!trail && a.Sort != NearEdit.Round && !a.Meets(x0, x1, y0, y1, z0, z1)) continue;
                if (count == near.Length) return -1;
                if (a.Sort == NearEdit.Pad)
                {
                    if (e.Kind == FeatureEdit.Add && count > 0 && near[count - 1].Sort == NearEdit.Pad && last.Fits(e)) a.Sort = NearEdit.Twin;
                    else last = new FeatureEdit.PadSpot(e);
                }
                near[count++] = a;
            }
            return count;
        }

        public static float Edit<TEdits>(TEdits edits, ReadOnlySpan<NearEdit> near, int count, float d, float x, float y, float z) where TEdits : struct, IEditList
        {
            var known = new EditEffect();
            return Edit(edits, near, count, d, x, y, z, ref known);
        }

        public static float Edit<TEdits>(TEdits edits, ReadOnlySpan<NearEdit> near, int count, float d, float x, float y, float z, ref EditEffect known) where TEdits : struct, IEditList
        {
            if (count < 0) return Edit(edits, d, x, y, z, true);
            var mix = new EditMix(d);
            var spot = new FeatureEdit.PadSpot();
            int held = -1, twins = 0;
            for (int q = 0; q < count; q++)
            {
                ref readonly var a = ref near[q];
                if (a.Sort == NearEdit.Twin) twins++;
                if (Skips(a, ref mix, x, y, z)) continue;
                var e = edits.At(a.Index);
                if (a.Sort == NearEdit.Pad || a.Sort == NearEdit.Twin)
                {
                    bool twin = a.Sort == NearEdit.Twin && held == q - 1;
                    if (!twin) spot = e.PadSpotAt(x, z);
                    held = q;
                    if (!e.PadReach(spot, twin, x, z, out bool flat, out float level)) continue;
                    if (flat) mix.Lay(edits, ref e, a.Index, e.PadDist(level, y), float.MaxValue, x, y, z);
                    else Lay(edits, a, ref e, ref mix, x, y, z);
                }
                else Lay(edits, a, ref e, ref mix, x, y, z);
            }
            Fallbacks.Add(Fallbacks.EditChecks, count - twins);
            return mix.End(x, y, z, ref known);
        }

        public static int Reach<TEdits>(TEdits edits, ReadOnlySpan<NearEdit> near, int count, float x, float z, float lo, float hi, Span<EditAt> reach) where TEdits : struct, IEditList
        {
            if (count < 0) return -1;
            var spot = new FeatureEdit.PadSpot();
            int held = -1, twins = 0, kept = 0;
            bool trail = false;
            for (int q = 0; q < count; q++)
            {
                ref readonly var a = ref near[q];
                var at = new EditAt { Near = q };
                trail |= a.Sort == NearEdit.Trail;
                if (a.Sort == NearEdit.Twin) twins++;
                bool meets = a.Sort == NearEdit.Round || a.Meets(x, x, lo, hi, z, z);
                if (meets && (a.Sort == NearEdit.Pad || a.Sort == NearEdit.Twin))
                {
                    var e = edits.At(a.Index);
                    bool twin = a.Sort == NearEdit.Twin && held == q - 1;
                    if (!twin) spot = e.PadSpotAt(x, z);
                    held = q;
                    meets = e.PadReach(spot, twin, x, z, out at.Flat, out at.Level);
                    at.Flat &= meets;
                }
                if (meets || trail) reach[kept++] = at;
            }
            Fallbacks.Add(Fallbacks.EditChecks, count - twins);
            return kept;
        }

        public static float Edit<TEdits>(TEdits edits, ReadOnlySpan<NearEdit> near, ReadOnlySpan<EditAt> reach, int count, float d, float x, float y, float z) where TEdits : struct, IEditList
        {
            var known = new EditEffect();
            return Edit(edits, near, reach, count, d, x, y, z, ref known);
        }

        public static float Edit<TEdits>(TEdits edits, ReadOnlySpan<NearEdit> near, ReadOnlySpan<EditAt> reach, int count, float d, float x, float y, float z, ref EditEffect known) where TEdits : struct, IEditList
        {
            if (count < 0) return Edit(edits, d, x, y, z, true);
            var mix = new EditMix(d);
            Fallbacks.Add(Fallbacks.EditChecks, count);
            for (int q = 0; q < count; q++)
            {
                ref readonly var at = ref reach[q];
                ref readonly var a = ref near[at.Near];
                if (Skips(a, ref mix, x, y, z)) continue;
                var e = edits.At(a.Index);
                if (at.Flat) mix.Lay(edits, ref e, a.Index, e.PadDist(at.Level, y), float.MaxValue, x, y, z);
                else Lay(edits, a, ref e, ref mix, x, y, z);
            }
            return mix.End(x, y, z, ref known);
        }

        static bool Skips(in NearEdit a, ref EditMix mix, float x, float y, float z)
        {
            if (a.Sort == NearEdit.Trail) return false;
            mix.Settle();
            return a.Sort == NearEdit.Round && mix.Whole ? mix.Past(a, x, z) : !a.Holds(x, y, z);
        }

        static void Lay<TEdits>(TEdits edits, in NearEdit a, ref FeatureEdit e, ref EditMix mix, float x, float y, float z) where TEdits : struct, IEditList
        {
            if (a.Sort == NearEdit.Trail) mix.Tread(ref e, x, y, z);
            else if (e.Reach(x, y, z, out float dist, out float floor) || e.Flank(dist)) mix.Lay(edits, ref e, a.Index, dist, floor, x, y, z);
            else if (a.Sort == NearEdit.Round && mix.Whole) mix.Round(ref e, x, y, z);
        }

        struct EditMix
        {
            float d, top, from, hole, low, laid, k, sink;
            int owner;
            bool once;

            public EditMix(float d)
            {
                this.d = d;
                hole = low = float.MaxValue;
                top = from = laid = float.MinValue;
                k = sink = 0f;
                owner = 0;
                once = false;
            }

            public readonly float D => Math.Max(d, top);

            public readonly bool Whole => hole == float.MaxValue;

            public void Settle(bool last = false)
            {
                if (!last && !(sink > 0f)) return;
                once |= sink > 0f;
                d = D;
                top = float.MinValue;
                Resolve(ref d, ref hole, ref low, ref laid, ref k, ref sink);
            }

            public float End(float x, float y, float z, ref EditEffect known)
            {
                if (!once && !(sink > 0f)) known = new EditEffect { X = x, Y = y, Z = z, From = from, Top = top, Laid = laid, Floor = Whole ? hole : Math.Max(hole, low), K = k };
                Settle(true);
                return d;
            }

            public bool Past(in NearEdit a, float x, float z)
            {
                bool past = a.Beyond(x, z, D);
                if (past) from = d;
                else once |= a.R < float.MaxValue;
                return past;
            }

            public void Tread(ref FeatureEdit e, float x, float y, float z)
            {
                if (e.Contains(x, y, z)) sink = Math.Max(sink, e.Groove(x, z));
            }

            public void Round(ref FeatureEdit e, float x, float y, float z) => top = Math.Max(top, e.R - e.BoulderDistance(x, y, z));

            public void Lay<TEdits>(TEdits edits, ref FeatureEdit e, int q, float dist, float floor, float x, float y, float z) where TEdits : struct, IEditList
            {
                if (e.Kind == FeatureEdit.Add)
                {
                    Fill(e.R - dist, ref top, ref hole, ref low, ref laid, ref k, ref owner);
                    return;
                }
                float c = e.Hole(dist), kc = e.CutSoft(x, y, z), was = hole;
                Dig(edits, q, ref e, c, e.CutJoin(k, kc), x, y, z, ref hole, ref laid, ref owner);
                low = Math.Min(low, floor < float.MaxValue ? e.Hole(floor) : c);
                k = e.CutBlend(was, c, k, kc);
            }
        }

        static void Resolve(ref float d, ref float hole, ref float low, ref float laid, ref float k, ref float sink)
        {
            d = (hole < float.MaxValue ? Math.Max(laid, FeatureEdit.Cut(d, Math.Max(hole, low), k)) : d) - sink;
            hole = low = float.MaxValue;
            laid = float.MinValue;
            k = sink = 0f;
        }

        static void Dig<TEdits>(TEdits edits, int q, ref FeatureEdit e, float cut, float join, float x, float y, float z, ref float hole, ref float laid, ref int owner) where TEdits : struct, IEditList
        {
            float fin = 0f;
            if (hole < float.MaxValue && owner >= 0)
            {
                var other = edits.At(owner);
                fin = e.FinClose(ref other, hole, cut, x, y, z);
                join = Math.Max(join, e.CutCorner(ref other, hole - cut, x, y, z));
            }
            if (cut < hole) owner = q;
            hole = hole < float.MaxValue ? FeatureEdit.Cut(hole, cut, join) - fin : cut;
            laid = FeatureEdit.Cut(laid, cut, join) - fin;
        }

        static void Fill(float rock, ref float d, ref float hole, ref float low, ref float laid, ref float k, ref int owner)
        {
            d = Math.Max(d, rock);
            if (hole == float.MaxValue) return;
            k *= 1f - FeatureEdit.Smooth(0f, 1f, rock - Math.Max(hole, low));
            if (rock > hole) owner = -1;
            hole = Math.Max(hole, rock);
            low = Math.Max(low, rock);
            laid = Math.Max(laid, rock);
        }

        public const int ColumnBlock = 32;

        public static void EditColumn<TEdits>(TEdits edits, float h, float l, float x, float z, float s, int j0, int n, Span<float> d, Span<float> hole, Span<float> low, Span<float> k, Span<float> sink) where TEdits : struct, IEditList
        {
            for (int t = 0; t < n; t++)
            {
                d[t] = Level(h - (j0 + t) * s, l);
                hole[t] = low[t] = float.MaxValue;
                k[t] = sink[t] = 0f;
            }
            Span<int> owner = stackalloc int[n];
            Span<float> laid = stackalloc float[n];
            laid.Fill(float.MinValue);
            Fallbacks.Add(Fallbacks.EditChecks, edits.Count);
            for (int q = 0, count = edits.Count; q < count; q++)
            {
                var e = edits.At(q);
                if (e.MaxX < x || e.MinX > x || e.MaxZ < z || e.MinZ > z) continue;
                var c = e.Shape == FeatureEdit.Cliff ? e.CliffAt(x, z) : default;
                if (e.Shape == FeatureEdit.Cliff && !c.Ok) continue;
                var scar = e.Shape == FeatureEdit.Scar ? e.ScarAt(x, z) : default;
                if (e.Shape == FeatureEdit.Scar && !scar.Ok) continue;
                var rn = new FeatureEdit.CliffNoise();
                for (int t = 0; t < n; t++)
                {
                    float y = (j0 + t) * s;
                    if (e.Shape == FeatureEdit.Trail)
                    {
                        if (e.Contains(x, y, z)) sink[t] = Math.Max(sink[t], e.Groove(x, z));
                        continue;
                    }
                    if (sink[t] > 0f) Resolve(ref d[t], ref hole[t], ref low[t], ref laid[t], ref k[t], ref sink[t]);
                    if (hole[t] == float.MaxValue && e.Beyond(x, z, d[t])) continue;
                    float dist, floor = float.MaxValue;
                    if (e.Shape == FeatureEdit.Scar ? !e.ScarReach(ref scar, y, out dist) : !e.Reach(c, ref rn, x, y, z, out dist, out floor) && !e.Flank(dist)) continue;
                    if (e.Kind == FeatureEdit.Add)
                    {
                        Fill(e.R - dist, ref d[t], ref hole[t], ref low[t], ref laid[t], ref k[t], ref owner[t]);
                    }
                    else
                    {
                        float cut = e.Hole(dist), kc = e.CutSoft(x, y, z), was = hole[t];
                        Dig(edits, q, ref e, cut, e.CutJoin(k[t], kc), x, y, z, ref hole[t], ref laid[t], ref owner[t]);
                        low[t] = Math.Min(low[t], floor < float.MaxValue ? e.Hole(floor) : cut);
                        k[t] = e.CutBlend(was, cut, k[t], kc);
                    }
                }
            }
            for (int t = 0; t < n; t++) Resolve(ref d[t], ref hole[t], ref low[t], ref laid[t], ref k[t], ref sink[t]);
        }

        public static float Level<TCols>(TCols columns, float d, int i, int k, float s) where TCols : struct, IColumnField
            => Level(d, Slope(columns.Height(i + 1, k), columns.Height(i - 1, k), columns.Height(i, k + 1), columns.Height(i, k - 1), s));

        public const float SlopeFullM = 8f, SlopeGoneM = 24f;

        public static float Level(float d, float slope) => d <= SlopeFullM ? d / slope : d / (slope + (1f - slope) * FeatureEdit.Smooth(SlopeFullM, SlopeGoneM, d));

        public static float Slope(float xp, float xm, float zp, float zm, float s)
        {
            float gx = (xp - xm) / (2 * s), gz = (zp - zm) / (2 * s);
            return (float)Math.Sqrt(1 + gx * gx + gz * gz);
        }

        public static bool Covers<TEdits>(TEdits edits, float x, float y, float z, float s) where TEdits : struct, IEditList
        {
            bool any = false;
            Fallbacks.Add(Fallbacks.EditChecks, edits.Count);
            for (int q = 0, n = edits.Count; q < n; q++)
            {
                var e = edits.At(q);
                if (e.Shape != FeatureEdit.Trail && e.Shape != FeatureEdit.Cliff && e.Shape != FeatureEdit.Scar && e.MinX <= x + s && e.MaxX >= x && e.MinY <= y + s && e.MaxY >= y && e.MinZ <= z + s && e.MaxZ >= z && e.Near(x + 0.5f * s, z + 0.5f * s, 0.5f * s, 0.5f * s))
                {
                    if (e.Natural || e.Shape != FeatureEdit.Pad && (s < NearField.NodeStep(0) || (e.Fine && e.Shape != FeatureEdit.Cave && e.Shape != FeatureEdit.Mine))) return false;
                    if (e.Shape == FeatureEdit.Boulder && s <= NearField.NodeStep(0)) return false;
                    any = true;
                }
            }
            return any;
        }

        public static bool Rounds<TEdits>(TEdits edits, float x, float y, float z, float s) where TEdits : struct, IEditList
        {
            if (s > NearField.NodeStep(0)) return false;
            Fallbacks.Add(Fallbacks.EditChecks, edits.Count);
            for (int q = 0, n = edits.Count; q < n; q++)
            {
                var e = edits.At(q);
                if (e.Shape == FeatureEdit.Boulder && e.MinX <= x + s && e.MaxX >= x && e.MinY <= y + s && e.MaxY >= y && e.MinZ <= z + s && e.MaxZ >= z) return true;
            }
            return false;
        }

        public static bool Roughs<TEdits>(TEdits edits, float x, float y, float z, float s) where TEdits : struct, IEditList
        {
            bool near = s < NearField.NodeStep(0);
            Fallbacks.Add(Fallbacks.EditChecks, edits.Count);
            for (int q = 0, n = edits.Count; q < n; q++)
            {
                var e = edits.At(q);
                if ((e.Natural || near && !e.Fine && e.Shape != FeatureEdit.Boulder && e.Shape != FeatureEdit.Pad && e.Shape != FeatureEdit.Trail && e.Shape != FeatureEdit.Cliff) && e.MinX <= x + s && e.MaxX >= x && e.MinY <= y + s && e.MaxY >= y && e.MinZ <= z + s && e.MaxZ >= z) return true;
            }
            return false;
        }

        public static int TileCells(float cellMeters) => WorldConfig.StrideFor(cellMeters, TileM, 32);

        public static int MarginCells(float cellMeters) => WorldConfig.StrideFor(cellMeters, MarginM, 3);

        public static int TileAt(float x, float z, float cellMeters)
        {
            float span = TileCells(cellMeters) * cellMeters;
            return (int)Math.Floor(z / span) * 65536 + (int)Math.Floor(x / span);
        }

        public static int TileOf(FeatureEdit e, float cellMeters)
        {
            float span = TileCells(cellMeters) * cellMeters;
            int tx = (int)Math.Floor(e.MinX / span), tz = (int)Math.Floor(e.MinZ / span);
            return (int)Math.Floor(e.MaxX / span) == tx && (int)Math.Floor(e.MaxZ / span) == tz ? tz * 65536 + tx : -1;
        }

        public static bool Inside(FeatureEdit e, float cellMeters)
        {
            return Inside(e.MinX, e.MaxX, e.MinZ, e.MaxZ, cellMeters);
        }

        public static bool Inside(float minX, float maxX, float minZ, float maxZ, float cellMeters)
        {
            float span = TileCells(cellMeters) * cellMeters, m = MarginCells(cellMeters) * cellMeters;
            float x0 = (float)Math.Floor(minX / span) * span, z0 = (float)Math.Floor(minZ / span) * span;
            return minX >= x0 + m && maxX <= x0 + span - m && minZ >= z0 + m && maxZ <= z0 + span - m;
        }

        public static FeatureEdit[] Place(GeneratedWorld w, TerrainDetail detail) => Place(w, detail, out _);

        public static FeatureEdit[] Place(GeneratedWorld w, TerrainDetail detail, out CaveGraph[] caves) => Place(w, detail, out caves, out _);

        public static FeatureEdit[] Place(GeneratedWorld w, TerrainDetail detail, out CaveGraph[] caves, out ObjectInstance[] discoveries) => Place(w, detail, out caves, out discoveries, out _);

        public static FeatureEdit[] Place(GeneratedWorld w, TerrainDetail detail, out CaveGraph[] caves, out ObjectInstance[] discoveries, out RoadSegment[] roads) => Place(w, detail, out caves, out discoveries, out roads, out _);

        public static FeatureEdit[] Place(GeneratedWorld w, TerrainDetail detail, out CaveGraph[] caves, out ObjectInstance[] discoveries, out RoadSegment[] roads, out ObjectField field) => Place(w, detail, Rock(w, detail), out caves, out discoveries, out roads, out field);

        public sealed class RockStage
        {
            public FeatureEdit[] Edits;
            public CaveGraph[] Caves;
        }

        public static CaveGraph[] Caves(GeneratedWorld w, TerrainDetail detail)
        {
            bool memo = detail.Memoize;
            detail.Memoize = true;
            try
            {
                var graphs = new List<CaveGraph>();
                Hollows(w, detail, graphs, out _, out _);
                return graphs.ToArray();
            }
            finally { detail.Memoize = memo; }
        }

        public static RockStage Rock(GeneratedWorld w, TerrainDetail detail)
        {
            bool memo = detail.Memoize;
            detail.Memoize = true;
            try
            {
                Fallbacks.Enter("terrain");
                var graphs = new List<CaveGraph>();
                var terrain = Terrain(w, detail, graphs);
                var caves = graphs.ToArray();
                Fallbacks.Leave("terrain", terrain.Length);
                Fallbacks.Enter("terrain/cave brook heads");
                var heads = CaveBrooks.Heads(w, detail, terrain, caves);
                Fallbacks.Leave("terrain/cave brook heads", heads.Length);
                Fallbacks.Enter("terrain/cave brook sinks");
                var sinks = CaveBrooks.Sinks(w, detail, Sunk(terrain, heads), caves);
                return new RockStage { Edits = Sunk(Sunk(terrain, sinks), heads), Caves = caves };
            }
            finally
            {
                Fallbacks.Leave("terrain/cave brook sinks");
                detail.Memoize = memo;
            }
        }

        public sealed class NaturalStage
        {
            public FeatureEdit[] Edits;
            public CaveGraph[] Caves;
            public int Terrain;
            public ObjectInstance[] Finds;
            public ObjectInstance[] Vents;
            public float[] Bogs, Oases, Quicksand;
            public Geothermal Hotspots;
            public WorldSketch Sketch;
            public TownPlan[] Towns;
        }

        public static NaturalStage Natural(GeneratedWorld w, TerrainDetail detail, RockStage rock)
        {
            bool memo = detail.Memoize;
            detail.Memoize = true;
            try
            {
                if (w.Objects == null || w.Biome == null)
                {
                    return new NaturalStage { Edits = rock.Edits, Caves = rock.Caves, Terrain = rock.Edits.Length };
                }
                Fallbacks.Enter("nature");
                var terrain = rock.Edits;
                var nature = Nature(w, detail, ref terrain);
                nature.QuicksandPools();
                Fallbacks.Leave("nature");
                Fallbacks.Enter("nature/boulders");
                var boulders = nature.Boulders();
                Fallbacks.Leave("nature/boulders", boulders.Length);
                Fallbacks.Enter("nature/vent springs");
                var springs = nature.VentSpringEdits();
                Fallbacks.Leave("nature/vent springs", springs.Length);
                Fallbacks.Enter("nature/bogs");
                var bogs = nature.BogEdits();
                Fallbacks.Leave("nature/bogs", bogs.Length);
                Fallbacks.Enter("nature/quicksand");
                var quicksand = nature.QuicksandEdits();
                Fallbacks.Leave("nature/quicksand", quicksand.Length);
                Fallbacks.Enter("nature/oases");
                var oases = nature.OasisEdits();
                Fallbacks.Leave("nature/oases", oases.Length);
                var natural = Concat(terrain, boulders, springs, bogs, quicksand, oases);
                Fallbacks.Enter("nature/finds");
                var staged = nature.Stage(natural, rock.Caves, terrain.Length);
                Fallbacks.Leave("nature/finds");
                return staged;
            }
            finally
            {
                detail.Memoize = memo;
            }
        }

        public static FeatureEdit[] Place(GeneratedWorld w, TerrainDetail detail, RockStage rock, out CaveGraph[] caves, out ObjectInstance[] discoveries, out RoadSegment[] roads, out ObjectField field) => Place(w, detail, Natural(w, detail, rock), out caves, out discoveries, out roads, out field);

        public static FeatureEdit[] Place(GeneratedWorld w, TerrainDetail detail, NaturalStage natural, out CaveGraph[] caves, out ObjectInstance[] discoveries, out RoadSegment[] roads, out ObjectField field)
        {
            GenerationOnly.Ran("Features.Place");
            bool memo = detail.Memoize;
            detail.Memoize = true;
            try
            {
                var edits = Placed(w, detail, natural, out caves, out discoveries, out roads, out field);
                if (field == null) return edits;
                Fallbacks.Enter("built/pads");
                var pads = field.PadEdits(edits);
                Fallbacks.Leave("built/pads", pads.Length);
                Fallbacks.Enter("built/benches");
                var benches = field.BenchEdits(edits, pads);
                field.WallsOnBeds();
                if (field.BanksOnBeds()) pads = field.PadEdits(edits);
                var built = field.LayPads(benches, pads);
                Fallbacks.Leave("built/benches", benches.Length);
                Fallbacks.Enter("built/trail edits");
                var trails = field.TrailEdits();
                Fallbacks.Leave("built/trail edits", trails.Length);
                Fallbacks.Enter("built/treads");
                var treads = field.TreadEdits();
                Fallbacks.Leave("built/treads", treads.Length);
                if (built.Length + trails.Length + treads.Length == 0) return edits;
                var all = new FeatureEdit[edits.Length + built.Length + trails.Length + treads.Length];
                edits.CopyTo(all, 0);
                built.CopyTo(all, edits.Length);
                trails.CopyTo(all, edits.Length + built.Length);
                treads.CopyTo(all, edits.Length + built.Length + trails.Length);
                Fallbacks.Enter("built/grounds");
                if (field.GroundsOffCuts(all)) roads = field.DrawnRoads();
                Fallbacks.Leave("built/grounds", roads.Length);
                return all;
            }
            finally
            {
                detail.Memoize = memo;
            }
        }

        public static bool Pad(GeneratedWorld w, TerrainDetail detail, FeatureEdit plot, float capM, FeatureEdit[] existing, List<FeatureEdit> into, float bank = 0f, float stepM = FeatureEdit.PadStepM) => Pad(w, detail, plot, capM, existing, into, out _, out _, bank, stepM);

        public static bool Pad(GeneratedWorld w, TerrainDetail detail, FeatureEdit plot, float capM, FeatureEdit[] existing, List<FeatureEdit> into, out int why, out int by, float bank = 0f, float stepM = FeatureEdit.PadStepM, bool rivers = true)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            plot.Shape = FeatureEdit.Pad;
            plot.Kind = FeatureEdit.Carve;
            plot.R = 0.5f;
            plot.H = capM + FeatureEdit.PadSlackM;
            why = PadFits;
            by = -1;
            if (bank <= 0f && (why = PadBlock(w, plot, existing, out by, rivers)) != PadFits) return false;
            float reach = ObjectField.PadFall(detail, cm, ref plot, capM, bank, stepM);
            if (reach > capM) why = PadDeep;
            else if (bank > 0f) why = PadBlock(w, plot, existing, out by, rivers);
            if (why != PadFits) return false;
            plot.H = reach + FeatureEdit.PadSlackM;
            if (into == null) return true;
            plot.Fine = plot.PadCuts != 0 && reach >= FeatureEdit.PadFineM || (plot.PadFills != 0 || plot.PadSeam) && reach > EdgeRule.WorkM;
            if (plot.PadCuts != 0)
            {
                int px = Math.Max(0, Math.Min(n - 1, (int)(0.5f * (plot.Ax + plot.Bx) / cm))), pz = Math.Max(0, Math.Min(n - 1, (int)(0.5f * (plot.Az + plot.Bz) / cm)));
                var mass = RockMass.Of(w);
                float tx = 0.5f * (plot.Ax + plot.Bx) / cm - px, tz = 0.5f * (plot.Az + plot.Bz) / cm - pz;
                int at = pz * n + px, east = px < n - 1 ? 1 : 0, south = pz < n - 1 ? n : 0;
                float a = mass.Offset(at), b = mass.Offset(at + east), c = mass.Offset(at + south), d = mass.Offset(at + east + south);
                plot.Bed = a + (b - a) * tx + (c - a) * tz + (a - b - c + d) * tx * tz;
                plot.N = FeatureEdit.PadDip((b - a + (a - b - c + d) * tz) / cm);
                plot.S = FeatureEdit.PadDip((c - a + (a - b - c + d) * tx) / cm);
            }
            into.Add(plot);
            plot.Kind = FeatureEdit.Add;
            into.Add(plot);
            return true;
        }

        public const int PadFits = 0, PadEdge = 1, PadWater = 2, PadEdit = 3, PadDeep = 4;
        internal const float RoadDryM = 0.3f;

        public static int PadBlock(GeneratedWorld w, in FeatureEdit plot, FeatureEdit[] existing, out int by, bool rivers = true)
        {
            by = -1;
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            if (plot.T <= 0f || plot.MinX < cm || plot.MinZ < cm || plot.MaxX > (n - 2) * cm || plot.MaxZ > (n - 2) * cm) return PadEdge;
            for (int gz = (int)(plot.MinZ / cm) - 1; gz <= (int)(plot.MaxZ / cm) + 1; gz++)
                for (int gx = (int)(plot.MinX / cm) - 1; gx <= (int)(plot.MaxX / cm) + 1; gx++)
                    if (!Dry(w, gz * n + gx, rivers) && (!plot.PadRoad || Wets(w, plot, gx, gz, cm))) return PadWater;
            if (existing != null)
                foreach (var e in existing)
                {
                    by++;
                    if (e.MinX < plot.MaxX && e.MaxX > plot.MinX && e.MinZ < plot.MaxZ && e.MaxZ > plot.MinZ && e.MinY < plot.MaxY && e.MaxY > plot.MinY) return PadEdit;
                }
            return PadFits;
        }

        static bool Wets(GeneratedWorld w, in FeatureEdit road, int gx, int gz, float cm)
        {
            int i = gz * w.Config.Size + gx;
            float gap = road.PadGap((gx + 0.5f) * cm, (gz + 0.5f) * cm, out float top), water = w.Water.Surface(i, w.Sea[i], w.HeightOf(i));
            return gap < road.T || top < water + RoadDryM;
        }

        static FeatureEdit[] Placed(GeneratedWorld w, TerrainDetail detail, NaturalStage stage, out CaveGraph[] caves, out ObjectInstance[] discoveries, out RoadSegment[] roads, out ObjectField field)
        {
            roads = Array.Empty<RoadSegment>();
            field = null;
            var graphs = new List<CaveGraph>(stage.Caves);
            caves = graphs.ToArray();
            var natural = stage.Edits;
            discoveries = null;
            if (stage.Vents == null) return Brooked(w, detail, natural, caves);
            field = ObjectField.ManMade(w, detail, stage);
            Fallbacks.Enter("built/dungeon edits");
            var vaults = field.DungeonEdits();
            Fallbacks.Leave("built/dungeon edits", vaults.Length);
            discoveries = field.Discoveries();
            roads = field.DrawnRoads();
            Fallbacks.Enter("built/tunnel edits");
            var tunnels = field.TunnelEdits(out var bores);
            Fallbacks.Leave("built/tunnel edits", tunnels.Length);
            graphs.AddRange(bores);
            caves = graphs.ToArray();
            if (natural.Length == stage.Terrain && vaults.Length + tunnels.Length == 0) return Brooked(w, detail, natural, caves);
            Fallbacks.Enter("built/dungeon links", natural.Length + vaults.Length + tunnels.Length);
            var all = DungeonLinks.Place(w, detail, field, discoveries, Concat(natural, vaults, tunnels), graphs);
            Fallbacks.Leave("built/dungeon links", all.Length);
            caves = graphs.ToArray();
            return Brooked(w, detail, all, caves);
        }

        static ObjectField Nature(GeneratedWorld w, TerrainDetail detail, ref FeatureEdit[] terrain)
        {
            var bare = Array.FindAll(terrain, e => e.Shape != FeatureEdit.Scar);
            var field = ObjectField.Natural(w, detail, bare, w.Objects);
            if (bare.Length == terrain.Length) return field;
            var vents = field.CalmVentSites();
            float g = ObjectField.VentFieldRadiusM;
            terrain = Array.FindAll(terrain, e => e.Shape != FeatureEdit.Scar || !vents.Exists(v => v.X + g >= e.MinX && v.X - g <= e.MaxX && v.Z + g >= e.MinZ && v.Z - g <= e.MaxZ));
            return ObjectField.Natural(w, detail, terrain, w.Objects, field);
        }

        internal static FeatureEdit[] Concat(params FeatureEdit[][] parts)
        {
            int count = 0;
            foreach (var p in parts) count += p.Length;
            var all = new FeatureEdit[count];
            count = 0;
            foreach (var p in parts) { p.CopyTo(all, count); count += p.Length; }
            return all;
        }

        static FeatureEdit[] Rested(TerrainDetail detail, FeatureEdit[] all, int from, float cm)
        {
            var later = new HashSet<int>();
            for (int i = from; i < all.Length; i++) if (all[i].Kind == FeatureEdit.Carve) later.Add(TileOf(all[i], cm));
            var tiles = new Dictionary<int, List<FeatureEdit>>();
            for (int i = 0; i < from; i++)
                if (all[i].Shape == FeatureEdit.Speleothem && later.Contains(TileOf(all[i], cm))) tiles[TileOf(all[i], cm)] = new List<FeatureEdit>();
            if (tiles.Count == 0) return all;
            foreach (var q in all) if (q.Shape != FeatureEdit.Speleothem && tiles.TryGetValue(TileOf(q, cm), out var list)) list.Add(q);
            var rocks = new Dictionary<int, FeatureEdit[]>();
            foreach (var t in tiles) rocks[t.Key] = t.Value.ToArray();
            var ground = new DetailGround { Detail = detail };
            var kept = new List<FeatureEdit>(all.Length);
            foreach (var q in all)
                if (q.Shape != FeatureEdit.Speleothem || !rocks.TryGetValue(TileOf(q, cm), out var rock) || Underground.DripFault(ground, new EditArray { Items = rock }, LatticeStepM, q, rock, 0, rock.Length, Underground.PassM) == null) kept.Add(q);
            return kept.Count == all.Length ? all : kept.ToArray();
        }

        static FeatureEdit[] Brooked(GeneratedWorld w, TerrainDetail detail, FeatureEdit[] edits, CaveGraph[] caves)
        {
            Fallbacks.Enter("built/cave brooks");
            var channels = CaveBrooks.Channels(w, CaveBrooks.Build(w, detail, edits, caves));
            Fallbacks.Leave("built/cave brooks", channels.Length);
            if (channels.Length == 0) return edits;
            var all = new FeatureEdit[edits.Length + channels.Length];
            edits.CopyTo(all, 0);
            channels.CopyTo(all, edits.Length);
            Fallbacks.Enter("built/rested");
            var rested = Rested(detail, all, edits.Length, w.Config.CellMeters);
            Fallbacks.Leave("built/rested");
            return rested;
        }

        internal static FeatureEdit[] Sunk(FeatureEdit[] terrain, FeatureEdit[] holes)
        {
            if (holes.Length == 0) return terrain;
            var kept = new List<FeatureEdit>(terrain.Length + holes.Length);
            foreach (var e in terrain)
            {
                bool drop = false;
                if (e.Shape == FeatureEdit.Speleothem)
                    foreach (var h in holes)
                        if (e.MinX < h.MaxX && e.MaxX > h.MinX && e.MinZ < h.MaxZ && e.MaxZ > h.MinZ && e.MinY < h.MaxY && e.MaxY > h.MinY) drop = true;
                if (!drop) kept.Add(e);
            }
            kept.AddRange(holes);
            return kept.ToArray();
        }

        static FeatureEdit[] Terrain(GeneratedWorld w, TerrainDetail detail, List<CaveGraph> caves)
        {
            var list = Hollows(w, detail, caves, out var mass, out var craters);
            if (mass == null) return list.ToArray();
            Fallbacks.Enter("terrain/craters", list.Count);
            foreach (var crater in craters)
                if (!Overlaps(crater, list, 0)) list.Add(crater);
            Fallbacks.Leave("terrain/craters", list.Count);
            Fallbacks.Enter("terrain/cenotes", list.Count);
            Cenotes.Place(w, detail, list);
            Fallbacks.Leave("terrain/cenotes", list.Count);
            Fallbacks.Enter("terrain/sea stacks", list.Count);
            SeaStacks.Place(w, detail, list);
            Fallbacks.Leave("terrain/sea stacks", list.Count);
            SlotCanyons.Place(w, detail, list);
            RockFalls.Place(w, detail, mass, list);
            return list.ToArray();
        }

        static List<FeatureEdit> Hollows(GeneratedWorld w, TerrainDetail detail, List<CaveGraph> caves, out RockMass mass, out List<FeatureEdit> craters)
        {
            mass = null;
            craters = new List<FeatureEdit>();
            var list = new List<FeatureEdit>();
            if (w.Biome == null || 16f < MinRadiusSteps * LatticeStepM) return list;
            if (w.Materials == null) throw new InvalidOperationException("feature placement needs the material library");
            Fallbacks.Enter("terrain/rock mass");
            mass = RockMass.Of(w);
            Fallbacks.Leave("terrain/rock mass");
            int tiles = w.Config.Size / TileCells(w.Config.CellMeters);
            ulong ro = Rng.Stream(w.Config.Seed, "rock-recess").NextU64();
            ulong rc = Rng.Stream(w.Config.Seed, "cave-graph").NextU64();
            ulong rk = Rng.Stream(w.Config.Seed, "cave-rock").NextU64(), rd = Rng.Stream(w.Config.Seed, "cave-speleothems").NextU64(), rf = Rng.Stream(w.Config.Seed, "cave-flowstone").NextU64();
            ulong rw = Rng.Stream(w.Config.Seed, "cave-width").NextU64(), rp = Rng.Stream(w.Config.Seed, "cave-pools").NextU64(), rg = Rng.Stream(w.Config.Seed, "cave-crystal").NextU64(), ri = Rng.Stream(w.Config.Seed, "cave-ice").NextU64(), rv = Rng.Stream(w.Config.Seed, "cave-obsidian").NextU64();
            ulong rl = Rng.Stream(w.Config.Seed, "mesa-lips").NextU64(), rs = Rng.Stream(w.Config.Seed, "cave-skylights").NextU64();
            Fallbacks.Enter("terrain/biome masks");
            var lips = Biomes.Mask(w, Biomes.Mesa);
            Fallbacks.Leave("terrain/biome masks");
            Fallbacks.Enter("terrain/craters");
            if (w.Sketch != null) foreach (var v in w.Sketch.Volcanoes) if (Volcanoes.HasPool(w, v)) craters.Add(Volcanoes.Crater(detail, v));
            Fallbacks.Leave("terrain/craters");
            int from = 0;
            var tile = new List<FeatureEdit>();
            for (int ty = 0; ty < tiles; ty++)
                for (int tx = 0; tx < tiles; tx++)
                {
                    ulong t = (ulong)(ty * tiles + tx);
                    tile.Clear();
                    var rock = new Rng(Rng.Mix(ro + t));
                    Fallbacks.Enter("terrain/overhangs", list.Count);
                    Overhangs.Tile(w, detail, mass, tx, ty, ref rock, tile);
                    Keep(w, tile, list, craters);
                    Fallbacks.Leave("terrain/overhangs", list.Count);
                    var r = new Rng(Rng.Mix(rc + t));
                    tile.Clear();
                    var width = new Rng(Rng.Mix(rw + t));
                    Fallbacks.Enter("terrain/underground", list.Count);
                    Underground.Tile(w, detail, w.Caves, tx, ty, ref r, ref width, Rng.Mix(rk + t), Rng.Mix(rd + t), Rng.Mix(rf + t), Rng.Mix(rp + t), Rng.Mix(rg + t), Rng.Mix(ri + t), Rng.Mix(rv + t), Rng.Mix(rs + t), list.GetRange(from, list.Count - from), tile, out var graph);
                    if (Keep(w, tile, list, craters) && graph != null) caves.Add(graph);
                    Fallbacks.Leave("terrain/underground", list.Count);
                    r = new Rng(Rng.Mix(rl + t));
                    tile.Clear();
                    Fallbacks.Enter("terrain/mesa lips", list.Count);
                    Mesas.Lip(w, detail, lips, tx, ty, ref r, tile);
                    if (tile.Count == 0 || !Overlaps(tile[0], list, from)) Keep(w, tile, list, craters);
                    Fallbacks.Leave("terrain/mesa lips", list.Count);
                    from = list.Count;
                }
            Fallbacks.Enter("terrain/authored caves", list.Count);
            if (w.Sketch != null)
                for (int k = 0; k < w.Sketch.Caves.Count; k++)
                {
                    ulong t = (ulong)(tiles * tiles + k);
                    var r = new Rng(Rng.Mix(rc + t));
                    var width = new Rng(Rng.Mix(rw + t));
                    tile.Clear();
                    Underground.Lay(w, detail, w.Caves, w.Sketch.Caves[k], ref r, ref width, Rng.Mix(rk + t), Rng.Mix(rd + t), Rng.Mix(rf + t), Rng.Mix(rp + t), Rng.Mix(rs + t), list, tile, out var graph);
                    if (Keep(w, tile, list, craters) && graph != null) caves.Add(graph);
                }
            Fallbacks.Leave("terrain/authored caves", list.Count);
            Fallbacks.Enter("terrain/mines", list.Count);
            Mines.Place(w, detail, mass, list, caves);
            Fallbacks.Leave("terrain/mines", list.Count);
            return list;
        }

        static bool Keep(GeneratedWorld w, List<FeatureEdit> tile, List<FeatureEdit> list, List<FeatureEdit> craters)
        {
            foreach (var e in tile) if (!Inside(e, w.Config.CellMeters) || Overlaps(e, craters, 0)) return false;
            list.AddRange(tile);
            return true;
        }

        internal static bool Overlaps(FeatureEdit e, List<FeatureEdit> list, int from)
        {
            for (int q = from; q < list.Count; q++)
            {
                var o = list[q];
                if (e.MinX < o.MaxX && e.MaxX > o.MinX && e.MinY < o.MaxY && e.MaxY > o.MinY && e.MinZ < o.MaxZ && e.MaxZ > o.MinZ) return true;
            }
            return false;
        }

        internal static bool Dry(GeneratedWorld w, int i, bool rivers = true) => !w.Sea[i] && w.Water.Lake(i) < 0 && !(rivers && w.Water.River(i)) && w.HeightOf(i) > 0;

        public const float DryBedShare = 0.25f;
        public const int FlowSteps = 3;

        internal static bool DryAt(GeneratedWorld w, float x, float z)
        {
            int n = w.Config.Size, ix = (int)Math.Round(x), iz = (int)Math.Round(z);
            return ix >= 0 && iz >= 0 && ix < n && iz < n && Dry(w, iz * n + ix);
        }

        internal static int Steepest(GeneratedWorld w, int i)
        {
            if (!Dry(w, i)) return -1;
            int n = w.Config.Size, dir = -1;
            float most = Math.Min(CaveMinDrop, CaveMinDrop / ReferenceCellM * w.Config.CellMeters);
            for (int k = 0; k < 8; k++)
            {
                int j = i + Grid.DY[k] * n + Grid.DX[k];
                float drop = (w.Height[i] - w.Height[j]) / Grid.Dist[k];
                if (drop > most && Dry(w, j)) { most = drop; dir = k; }
            }
            return dir;
        }
    }
}
