using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float CliffGradMin = 0.3f, CliffAmpMin = 0.06f, CliffGapShare = 0.8f;
        public const float CliffWallTan = 1.19f, CliffSpanM = 6f, CliffReliefM = 15f, CliffReliefSpanM = 10f, CliffEndTan = 0.9f;
        public const float CliffPitchM = 18f, CliffJitter = 0.3f, CliffSkip = 0.15f, CliffYaw = 0.12f, CliffSeat = 0.25f, CliffSinkMax = 0.5f, CliffDropMax = 0.4f;

        public ObjectInstance[] CliffChunk(int cx, int cz)
        {
            var list = new List<ObjectInstance>();
            for (int d = 0; d < lib.Objects.Count; d++)
                if (lib.Objects[d].Placement.PerSteepHectare > 0) PlaceInto(cx, cz, false, list, null, false, false, d);
            return list.ToArray();
        }

        public static bool CliffWall(TerrainDetail detail, float cm, float x, float z, out float gx, out float gz)
        {
            float s = CliffSpanM;
            gx = (GroundAt(detail, cm, x + s, z) - GroundAt(detail, cm, x - s, z)) / (2 * s);
            gz = (GroundAt(detail, cm, x, z + s) - GroundAt(detail, cm, x, z - s)) / (2 * s);
            float g = (float)Math.Sqrt(gx * gx + gz * gz);
            if (g < CliffWallTan) return false;
            float ux = gx / g * CliffReliefSpanM, uz = gz / g * CliffReliefSpanM, h = GroundAt(detail, cm, x, z);
            float above = GroundAt(detail, cm, x + ux, z + uz) - h, below = h - GroundAt(detail, cm, x - ux, z - uz);
            return above + below >= CliffReliefM && above >= 0.3f * CliffReliefM && below >= 0.3f * CliffReliefM;
        }

        static float WallTan(TerrainDetail detail, float cm, float x, float z)
        {
            float s = CliffSpanM;
            float gx = GroundAt(detail, cm, x + s, z) - GroundAt(detail, cm, x - s, z), gz = GroundAt(detail, cm, x, z + s) - GroundAt(detail, cm, x, z - s);
            return (float)Math.Sqrt(gx * gx + gz * gz) / (2 * s);
        }

        void EmitCliff(int d, int chunk, float x0, float z0, float sx, float sz, List<ObjectInstance> list, ref int ordinal)
        {
            var def = lib.Objects[d];
            var pl = def.Placement;
            var p = def.Parts[0];
            float pitch = CliffPitchM;
            int ia = (int)Math.Floor(x0 / pitch) - 1, ib = (int)Math.Floor((x0 + sx) / pitch) + 1;
            int ja = (int)Math.Floor(z0 / pitch) - 1, jb = (int)Math.Floor((z0 + sz) / pitch) + 1;
            for (int jz = ja; jz <= jb; jz++)
                for (int ix = ia; ix <= ib; ix++)
                {
                    var rng = new Rng(Rng.Mix(cliffStream ^ key[d] ^ ((ulong)(uint)ix << 32 | (uint)jz) * 0x9E3779B97F4A7C15UL));
                    float x = (ix + 0.5f + rng.Range(-CliffJitter, CliffJitter)) * pitch, z = (jz + 0.5f + rng.Range(-CliffJitter, CliffJitter)) * pitch;
                    float size = pl.SizeMinM + (pl.SizeMaxM - pl.SizeMinM) * rng.NextFloat();
                    int variant = (int)(rng.NextU32() % (uint)def.Variants);
                    float yaw = rng.Range(-CliffYaw, CliffYaw), thin = rng.NextFloat(), flip = rng.NextFloat() < 0.5f ? -1f : 1f;
                    if (x < x0 || z < z0 || x >= x0 + sx || z >= z0 + sz) continue;
                    int gx = Cell(x), gz = Cell(z), i = gz * n + gx;
                    float hx = detail.Height(gz * n + Math.Min(n - 1, gx + 1)) - detail.Height(gz * n + Math.Max(0, gx - 1));
                    float hz = detail.Height(Math.Min(n - 1, gz + 1) * n + gx) - detail.Height(Math.Max(0, gz - 1) * n + gx);
                    if ((float)Math.Sqrt(hx * hx + hz * hz) / (2 * cm) < CliffGradMin && detail.Amplitude(i) / cm < CliffAmpMin) continue;
                    if (thin >= Density(d, x, z) * (1 - CliffSkip)) continue;
                    if (!CliffWall(detail, cm, x, z, out float wx, out float wz)) continue;
                    float g = (float)Math.Sqrt(wx * wx + wz * wz), ux = wx / g, uz = wz / g, half = 0.5f * p.ScaleZ * size;
                    if (WallTan(detail, cm, x - uz * half, z + ux * half) < CliffEndTan || WallTan(detail, cm, x + uz * half, z - ux * half) < CliffEndTan) continue;
                    if (!Accept(d, x, z, size, 1, 0, out var o, variant: variant)) continue;
                    Face(ref o, wx, wz, yaw, flip);
                    if (!Seat(detail, cm, p, ref o)) continue;
                    if (CliffFault(detail, cm, lib, o) != null) continue;
                    o.Id = ObjectIds.Make(chunk, d, ordinal++);
                    list.Add(o);
                }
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

        static bool Seat(TerrainDetail detail, float cm, ObjectPart p, ref ObjectInstance o)
        {
            float hx = 0.5f * p.ScaleX * o.Size, hz = 0.5f * p.ScaleZ * o.Size, thick = p.ScaleY * o.Size;
            Rotate(o, 0, 1, 0, out _, out float ny, out _);
            float worst = float.MinValue, sum = 0;
            for (int a = -1; a <= 1; a++)
                for (int b = -1; b <= 1; b++)
                {
                    Rotate(o, a * hx, 0, b * hz, out float rx, out float ry, out float rz);
                    float gap = (o.Y + ry - GroundAt(detail, cm, o.X + rx, o.Z + rz)) * ny;
                    worst = Math.Max(worst, gap);
                    sum += gap;
                }
            float shift = Math.Max(0, worst - CliffSeat * CliffGapShare * ObjectMeshes.CliffBury * thick);
            if (sum / 9 - shift < -CliffSinkMax * thick || shift / ny > CliffDropMax * o.Size) return false;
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
