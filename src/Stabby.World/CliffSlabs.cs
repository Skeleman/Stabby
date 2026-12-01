using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float CliffGapShare = 0.8f, CliffSeedM = 24f, CliffJitter = 0.4f, CliffSeekM = 30f, CliffStepM = 2f, CliffWalkM = 80f;
        public const float CliffReliefM = 25f, CliffCoverLo = 0.7f, CliffCoverHi = 0.9f, CliffShrink = 0.75f, CliffCull = 0.6f;
        public const float CliffYaw = 0.985f, CliffLean = 0.04f, CliffSeat = 0.25f, CliffSinkMax = 0.75f, CliffDropMax = 0.4f;
        public const float CliffProudLo = 0.1f, CliffProudHi = 0.3f, CliffTopMean = 0.72f, CliffProbeShare = 0.9f, CliffWallShare = 0.8f;
        public const int CliffProbes = 2;

        struct CliffFace
        {
            public float X, Z, Y, Gx, Gz, Size, Yaw, Flip, Proud, Lean, Turn;
            public int Variant;
            public ulong Rank;
        }

        public float CliffTan(int d) => Math.Max(lib.Objects[d].Placement.SlopeMin, growTan);

        static float GrowTan(ObjectLibrary lib)
        {
            float tan = lib.Foliage.Grass.SlopeMax;
            foreach (var def in lib.Objects)
                if (def.Kind != ObjectLibrary.Structure && def.Parts.Exists(p => ObjectPart.IsFoliage(p.Shape))) tan = Math.Max(tan, def.Placement.SlopeMax);
            return tan;
        }

        public ObjectInstance[] CliffChunk(int cx, int cz)
        {
            var list = new List<ObjectInstance>();
            for (int d = 0; d < lib.Objects.Count; d++)
                if (lib.Objects[d].Placement.PerSteepHectare > 0) PlaceInto(cx, cz, false, list, null, false, false, d);
            return list.ToArray();
        }

        public static bool CliffFit(TerrainDetail detail, float cm, float tan, float x, float z, float tx, float tz, float halfW, float halfU, out float y, out float gt, out float gu)
        {
            float sa = 0, sb = 0, sh = 0;
            y = gt = gu = 0;
            for (int a = -CliffProbes; a <= CliffProbes; a++)
                for (int b = -CliffProbes; b <= CliffProbes; b++)
                {
                    float px = x + (tx * a * halfW + tz * b * halfU) / CliffProbes, pz = z + (tz * a * halfW - tx * b * halfU) / CliffProbes;
                    if (Slope(detail, cm, px, pz, out _, out _) < tan) return false;
                    float h = GroundAt(detail, cm, px, pz);
                    sa += a * h; sb += b * h; sh += h;
                }
            int side = 2 * CliffProbes + 1;
            float sq = 0;
            for (int a = -CliffProbes; a <= CliffProbes; a++) sq += a * a;
            sq *= side;
            y = sh / (side * side);
            gt = sa / (sq * halfW / CliffProbes);
            gu = sb / (sq * halfU / CliffProbes);
            return true;
        }

        void EmitCliff(int d, int chunk, float x0, float z0, float sx, float sz, List<ObjectInstance> list, ref int ordinal)
        {
            var pl = lib.Objects[d].Placement;
            float tan = CliffTan(d), reach = CliffSeekM + CliffWalkM + CliffCull * pl.SizeMaxM, pitch = CliffSeedM;
            var faces = new List<CliffFace>();
            int ia = (int)Math.Floor((x0 - reach) / pitch), ib = (int)Math.Floor((x0 + sx + reach) / pitch);
            int ja = (int)Math.Floor((z0 - reach) / pitch), jb = (int)Math.Floor((z0 + sz + reach) / pitch);
            for (int jz = ja; jz <= jb; jz++)
                for (int ix = ia; ix <= ib; ix++)
                    if (Candidate(d, ix, jz, tan, out var f)) faces.Add(f);
            foreach (var f in faces)
            {
                if (f.X < x0 || f.Z < z0 || f.X >= x0 + sx || f.Z >= z0 + sz) continue;
                bool beaten = false;
                foreach (var e in faces)
                {
                    if (e.Size < f.Size || (e.Size == f.Size && e.Rank <= f.Rank)) continue;
                    float ex = e.X - f.X, ez = e.Z - f.Z, r = CliffCull * e.Size;
                    if (ex * ex + ez * ez < r * r) { beaten = true; break; }
                }
                if (!beaten) Slab(d, chunk, f, list, ref ordinal);
            }
        }

        bool Candidate(int d, int ix, int jz, float tan, out CliffFace f)
        {
            f = default;
            var def = lib.Objects[d];
            var pl = def.Placement;
            var p = def.Parts[0];
            var rng = new Rng(Rng.Mix(cliffStream ^ key[d] ^ ((ulong)(uint)ix << 32 | (uint)jz) * 0x9E3779B97F4A7C15UL));
            float x = (ix + 0.5f + rng.Range(-CliffJitter, CliffJitter)) * CliffSeedM, z = (jz + 0.5f + rng.Range(-CliffJitter, CliffJitter)) * CliffSeedM;
            float thin = rng.NextFloat();
            if (x < 0 || z < 0 || x >= worldM || z >= worldM || thin >= Density(d, x, z) * pl.PerSteepHectare / 100f) return false;
            if (!SeekWall(tan, ref x, ref z)) return false;
            float ux, uz, hx, hz, fx, fz;
            Climb(tan, x, z, 1, out hx, out hz);
            Climb(tan, x, z, -1, out fx, out fz);
            float relief = GroundAt(detail, cm, hx, hz) - GroundAt(detail, cm, fx, fz);
            float run = (float)Math.Sqrt((hx - fx) * (hx - fx) + (hz - fz) * (hz - fz));
            if (relief < CliffReliefM || run < 1e-3f) return false;
            ux = (hx - fx) / run; uz = (hz - fz) / run;
            float cx = 0.5f * (hx + fx), cz = 0.5f * (hz + fz), g0 = relief / run, rise = (float)Math.Sqrt(1 + g0 * g0);
            float size = Math.Min(pl.SizeMaxM, rng.Range(CliffCoverLo, CliffCoverHi) * run * rise / p.ScaleZ);
            float tx = -uz, tz = ux;
            for (int k = 0; k < 2; k++, size *= CliffShrink)
            {
                if (size < pl.SizeMinM) return false;
                float halfW = 0.5f * CliffProbeShare * p.ScaleX * size, halfU = 0.5f * CliffProbeShare * p.ScaleZ * size / rise;
                if (!CliffFit(detail, cm, tan, cx, cz, tx, tz, halfW, halfU, out float y, out float gt, out float gu)) continue;
                f = new CliffFace
                {
                    X = cx, Z = cz, Y = y, Size = size,
                    Gx = ux * gu + tx * gt, Gz = uz * gu + tz * gt,
                    Rank = rng.NextU64(),
                    Variant = (int)(rng.NextU32() % (uint)def.Variants),
                    Yaw = rng.Range(CliffYaw, 1f), Flip = rng.NextFloat() < 0.5f ? -1f : 1f,
                    Proud = rng.Range(CliffProudLo, CliffProudHi),
                    Lean = rng.Range(-CliffLean, CliffLean), Turn = rng.Range(-CliffLean, CliffLean),
                };
                return true;
            }
            return false;
        }

        bool SeekWall(float tan, ref float x, ref float z)
        {
            float g = Slope(detail, cm, x, z, out float gx, out float gz);
            if (g >= tan) return true;
            for (int dir = 1; dir >= -1; dir -= 2)
            {
                float px = x, pz = z;
                for (float m = 0; m < CliffSeekM; m += CliffStepM)
                {
                    float s = Slope(detail, cm, px, pz, out float sx, out float sz);
                    if (s < 0.02f) break;
                    px += dir * sx / s * CliffStepM; pz += dir * sz / s * CliffStepM;
                    if (Slope(detail, cm, px, pz, out _, out _) >= tan) { x = px; z = pz; return true; }
                }
            }
            return false;
        }

        void Climb(float tan, float x, float z, int dir, out float ex, out float ez)
        {
            ex = x; ez = z;
            for (float m = 0; m < CliffWalkM; m += CliffStepM)
            {
                float s = Slope(detail, cm, ex, ez, out float sx, out float sz);
                float px = ex + dir * sx / s * CliffStepM, pz = ez + dir * sz / s * CliffStepM;
                if (px < 0 || pz < 0 || px >= worldM || pz >= worldM || Slope(detail, cm, px, pz, out _, out _) < tan) return;
                ex = px; ez = pz;
            }
        }

        void Slab(int d, int chunk, CliffFace f, List<ObjectInstance> list, ref int ordinal)
        {
            var p = lib.Objects[d].Parts[0];
            if (!Accept(d, f.X, f.Z, f.Size, 1, 0, out var o, variant: f.Variant)) return;
            float g = (float)Math.Sqrt(f.Gx * f.Gx + f.Gz * f.Gz), ux = f.Gx / g, uz = f.Gz / g;
            float lx = f.Gx * (1 + f.Lean) - uz * g * f.Turn, lz = f.Gz * (1 + f.Lean) + ux * g * f.Turn;
            Face(ref o, lx, lz, f.Yaw, f.Flip);
            float thick = p.ScaleY * f.Size;
            o.Y = f.Y - Math.Min(0.5f * f.Size, Math.Max(0, (CliffTopMean - f.Proud) * thick) * (float)Math.Sqrt(1 + lx * lx + lz * lz));
            if (!Seat(detail, cm, p, ref o) || !OnWall(detail, cm, CliffTan(d), p, o)) return;
            if (CliffFault(detail, cm, lib, o) != null) return;
            o.Id = ObjectIds.Make(chunk, d, ordinal++);
            list.Add(o);
        }

        static void Face(ref ObjectInstance o, float gx, float gz, float yaw, float flip)
        {
            float g = (float)Math.Sqrt(gx * gx + gz * gz), ux = gx / g, uz = gz / g, l = (float)Math.Sqrt(1 + g * g);
            float nx = -gx / l, ny = 1 / l, nz = -gz / l;
            float ax = ux / l, ay = g / l, az = uz / l, tx = -uz, tz = ux;
            float c = (float)Math.Sqrt(1 - yaw * yaw) * flip, s = yaw * flip;
            float m00 = c * ax + s * tx, m10 = c * ay, m20 = c * az + s * tz;
            float m02 = c * tx - s * ax, m12 = -s * ay, m22 = c * tz - s * az;
            float m01 = nx, m11 = ny, m21 = nz;
            float tr = m00 + m11 + m22;
            if (tr > 0)
            {
                float k = 0.5f / (float)Math.Sqrt(tr + 1);
                o.Qw = 0.25f / k; o.Qx = (m21 - m12) * k; o.Qy = (m02 - m20) * k; o.Qz = (m10 - m01) * k;
            }
            else if (m00 > m11 && m00 > m22)
            {
                float k = 2 * (float)Math.Sqrt(1 + m00 - m11 - m22);
                o.Qw = (m21 - m12) / k; o.Qx = 0.25f * k; o.Qy = (m01 + m10) / k; o.Qz = (m02 + m20) / k;
            }
            else if (m11 > m22)
            {
                float k = 2 * (float)Math.Sqrt(1 + m11 - m00 - m22);
                o.Qw = (m02 - m20) / k; o.Qx = (m01 + m10) / k; o.Qy = 0.25f * k; o.Qz = (m12 + m21) / k;
            }
            else
            {
                float k = 2 * (float)Math.Sqrt(1 + m22 - m00 - m11);
                o.Qw = (m10 - m01) / k; o.Qx = (m02 + m20) / k; o.Qy = (m12 + m21) / k; o.Qz = 0.25f * k;
            }
        }

        static bool OnWall(TerrainDetail detail, float cm, float tan, ObjectPart p, ObjectInstance o)
        {
            float hx = 0.5f * CliffWallShare * p.ScaleX * o.Size, hz = 0.5f * CliffWallShare * p.ScaleZ * o.Size;
            Rotate(o, 1, 0, 0, out float ax, out _, out float az);
            Rotate(o, 0, 0, 1, out float bx, out _, out float bz);
            for (int a = -CliffProbes; a <= CliffProbes; a++)
                for (int b = -CliffProbes; b <= CliffProbes; b++)
                {
                    float px = o.X + (ax * a * hx + bx * b * hz) / CliffProbes, pz = o.Z + (az * a * hx + bz * b * hz) / CliffProbes;
                    if (Slope(detail, cm, px, pz, out _, out _) < tan) return false;
                }
            return true;
        }

        static bool Seat(TerrainDetail detail, float cm, ObjectPart p, ref ObjectInstance o)
        {
            float hx = 0.5f * p.ScaleX * o.Size, hz = 0.5f * p.ScaleZ * o.Size, thick = p.ScaleY * o.Size;
            Rotate(o, 0, 1, 0, out _, out float ny, out _);
            float worst = float.MinValue, least = float.MaxValue, sum = 0;
            for (int a = -1; a <= 1; a++)
                for (int b = -1; b <= 1; b++)
                {
                    Rotate(o, a * hx, 0, b * hz, out float rx, out float ry, out float rz);
                    float gap = (o.Y + ry - GroundAt(detail, cm, o.X + rx, o.Z + rz)) * ny;
                    worst = Math.Max(worst, gap);
                    least = Math.Min(least, gap);
                    sum += gap;
                }
            float shift = Math.Max(0, worst - CliffSeat * CliffGapShare * ObjectMeshes.CliffBury * thick);
            if (sum / 9 - shift < -CliffSinkMax * thick || least - shift < -CliffSinkMax * thick || shift / ny > CliffDropMax * o.Size || o.Y - shift / ny < GroundAt(detail, cm, o.X, o.Z) - o.Size) return false;
            o.Y -= shift / ny;
            return true;
        }

        public static string CliffFault(TerrainDetail detail, float cellMeters, ObjectLibrary lib, ObjectInstance o)
        {
            var p = lib.Objects[o.Def].Parts[0];
            float hx = 0.5f * p.ScaleX * o.Size, hz = 0.5f * p.ScaleZ * o.Size;
            float allow = CliffGapShare * ObjectMeshes.CliffBury * p.ScaleY * o.Size;
            Rotate(o, 0, 1, 0, out _, out float ny, out _);
            if (ny <= 0.05f) return "faces down";
            for (int a = -1; a <= 1; a++)
                for (int b = -1; b <= 1; b++)
                {
                    Rotate(o, a * hx, 0, b * hz, out float rx, out float ry, out float rz);
                    float gap = (o.Y + ry - GroundAt(detail, cellMeters, o.X + rx, o.Z + rz)) * ny;
                    if (gap > allow) return ry > 0 ? "pokes past the rim" : "not buried";
                }
            return null;
        }
    }
}
