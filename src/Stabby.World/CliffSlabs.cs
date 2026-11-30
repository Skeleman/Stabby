using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float CliffGradMin = 0.3f, CliffAmpMin = 0.06f, CliffGapShare = 0.8f;
        public const float CliffWallTan = 1.19f, CliffSpanM = 6f, CliffReliefM = 15f, CliffReliefSpanM = 10f, CliffEndTan = 0.9f;
        public const float CliffSeedM = 40f, CliffTierM = 9f, CliffReach = 1.1f, CliffLift = 0.12f, CliffSnapM = 8f;
        public const int CliffRunMin = 6, CliffRunMax = 14, CliffRunKeep = 3;
        public const float CliffJitter = 0.4f, CliffYaw = 0.12f, CliffSeat = 0.25f, CliffSinkMax = 0.75f, CliffDropMax = 0.4f;
        public const float CliffSizeLo = 0.6f, CliffSizeHi = 1.6f, CliffOverlapLo = 0.15f, CliffOverlapHi = 0.3f, CliffPillar = 0.12f, CliffLean = 0.1f;
        public const float CliffProudLo = 0.5f, CliffProudHi = 1.5f, CliffTopMean = 0.72f, CliffTallM = 30f, CliffTallSpanM = 22f;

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
            float pitch = CliffSeedM, mid = 0.5f * (pl.SizeMinM + pl.SizeMaxM), reach = CliffRunMax * (1 - CliffOverlapLo) * p.ScaleZ * mid * CliffSizeHi + pitch;
            var starts = new Dictionary<(int, int, int), (float x, float z)>();
            var run = new List<(float x, float z, float ux, float uz, float g, float size)>();
            int ia = (int)Math.Floor((x0 - reach) / pitch), ib = (int)Math.Floor((x0 + sx + reach) / pitch);
            int ja = (int)Math.Floor((z0 - reach) / pitch), jb = (int)Math.Floor((z0 + sz + reach) / pitch);
            for (int jz = ja; jz <= jb; jz++)
                for (int ix = ia; ix <= ib; ix++)
                {
                    if (!Seed(d, ix, jz, out _, out _, out int lvl) || !Start(d, ix, jz, lvl, starts, out float px, out float pz)) continue;
                    var rng = new Rng(Rng.Mix(cliffStream ^ key[d] ^ ((ulong)(uint)ix << 32 | (uint)jz) * 0x9E3779B97F4A7C15UL ^ 0xD6E8FEB86659FD93UL));
                    int cap = CliffRunMin + (int)(rng.NextU32() % (uint)(CliffRunMax - CliffRunMin + 1));
                    float level = lvl * CliffTierM, size = mid * rng.Range(CliffSizeLo, CliffSizeHi);
                    bool handed = false, stagger = (lvl & 1) != 0;
                    run.Clear();
                    while (run.Count < cap)
                    {
                        CliffWall(detail, cm, px, pz, out float wx, out float wz);
                        float next = mid * rng.Range(CliffSizeLo, CliffSizeHi), lap = rng.Range(CliffOverlapLo, CliffOverlapHi);
                        float g = (float)Math.Sqrt(wx * wx + wz * wz), ux = wx / g, uz = wz / g, tx = -uz, tz = ux, len = p.ScaleZ * size;
                        float ahead = stagger ? 0.5f * len : 0.5f * (len + p.ScaleZ * next) * (1 - lap);
                        if (!stagger) run.Add((px, pz, ux, uz, g, size));
                        if (Handoff(d, ix, jz, (int)Math.Floor(level / CliffTierM + 0.5f), px, pz, tx, tz, ahead, len, pitch, starts)) { handed = true; break; }
                        bool moved = false;
                        for (int k = 0; k < 3 && !moved; k++)
                        {
                            float qx = px + tx * ahead, qz = pz + tz * ahead, at = level + (k == 0 ? 0 : k == 1 ? 0.5f : -0.5f) * CliffTierM;
                            if (!Snap(detail, cm, at, ref qx, ref qz) || !CliffWall(detail, cm, qx, qz, out _, out _)) continue;
                            float mx = qx - px, mz = qz - pz;
                            if (mx * mx + mz * mz > 2.25f * ahead * ahead || mx * tx + mz * tz < 0.5f * ahead) continue;
                            px = qx; pz = qz; level = at; moved = true;
                        }
                        if (!moved) break;
                        if (!stagger) size = next;
                        stagger = false;
                    }
                    if (!handed && run.Count < CliffRunKeep) continue;
                    var look = new Rng(Rng.Mix(cliffStream ^ key[d] ^ ((ulong)(uint)ix << 32 | (uint)jz) * 0x9E3779B97F4A7C15UL ^ 0xA0761D6478BD642FUL));
                    foreach (var (x, z, ux, uz, g, sz0) in run)
                    {
                        int variant = (int)(look.NextU32() % (uint)def.Variants);
                        bool pillar = look.NextFloat() < CliffPillar;
                        float yaw = pillar ? look.Range(1 - CliffYaw, 1) : look.Range(-CliffYaw, CliffYaw), flip = look.NextFloat() < 0.5f ? -1f : 1f;
                        float lift = look.Range(-CliffLift, CliffLift) * CliffTierM + (pillar ? 0.5f * CliffTierM : 0), proud = look.Range(CliffProudLo, CliffProudHi);
                        float lean = look.Range(-CliffLean, CliffLean), turn = look.Range(-CliffLean, CliffLean);
                        float qx = x + ux * lift / g, qz = z + uz * lift / g;
                        if (qx >= x0 && qz >= z0 && qx < x0 + sx && qz < z0 + sz)
                            Slab(d, chunk, qx, qz, sz0, variant, yaw, flip, proud, lean, turn, list, ref ordinal);
                    }
                }
        }

        bool Seed(int d, int ix, int jz, out float x, out float z, out int k0)
        {
            var rng = new Rng(Rng.Mix(cliffStream ^ key[d] ^ ((ulong)(uint)ix << 32 | (uint)jz) * 0x9E3779B97F4A7C15UL));
            x = (ix + 0.5f + rng.Range(-CliffJitter, CliffJitter)) * CliffSeedM;
            z = (jz + 0.5f + rng.Range(-CliffJitter, CliffJitter)) * CliffSeedM;
            float thin = rng.NextFloat();
            k0 = 0;
            if (x < 0 || z < 0 || x >= worldM || z >= worldM) return false;
            if (thin >= Density(d, x, z)) return false;
            int gx = Cell(x), gz = Cell(z), i = gz * n + gx;
            float hx = detail.Height(gz * n + Math.Min(n - 1, gx + 1)) - detail.Height(gz * n + Math.Max(0, gx - 1));
            float hz = detail.Height(Math.Min(n - 1, gz + 1) * n + gx) - detail.Height(Math.Max(0, gz - 1) * n + gx);
            if ((float)Math.Sqrt(hx * hx + hz * hz) / (2 * cm) < CliffGradMin && detail.Amplitude(i) / cm < CliffAmpMin) return false;
            if (!CliffWall(detail, cm, x, z, out float wx, out float wz) || !Tall(detail, cm, x, z, wx, wz)) return false;
            k0 = (int)Math.Floor(GroundAt(detail, cm, x, z) / CliffTierM + 0.5f);
            return true;
        }

        bool Start(int d, int ix, int jz, int lvl, Dictionary<(int, int, int), (float x, float z)> starts, out float x, out float z)
        {
            if (starts.TryGetValue((ix, jz, lvl), out var s)) { x = s.x; z = s.z; return !float.IsNaN(x); }
            bool ok = Seed(d, ix, jz, out x, out z, out int k0) && lvl == k0 && Snap(detail, cm, lvl * CliffTierM, ref x, ref z) && CliffWall(detail, cm, x, z, out _, out _);
            if (!ok) { x = float.NaN; z = float.NaN; }
            starts[(ix, jz, lvl)] = (x, z);
            return ok;
        }

        bool Handoff(int d, int ix, int jz, int lvl, float px, float pz, float tx, float tz, float ahead, float len, float pitch, Dictionary<(int, int, int), (float x, float z)> starts)
        {
            int cx = (int)Math.Floor(px / pitch), cz = (int)Math.Floor(pz / pitch);
            for (int dz = -1; dz <= 1; dz++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int bx = cx + dx, bz = cz + dz;
                    if ((bx == ix && bz == jz) || !Start(d, bx, bz, lvl, starts, out float sx, out float sz)) continue;
                    float ex = sx - px, ez = sz - pz, along = ex * tx + ez * tz, across = ex * tz - ez * tx;
                    if (along > 0 && along <= CliffReach * ahead && Math.Abs(across) < 0.5f * len) return true;
                }
            return false;
        }

        static bool Tall(TerrainDetail detail, float cm, float x, float z, float gx, float gz)
        {
            float g = (float)Math.Sqrt(gx * gx + gz * gz), ux = gx / g * CliffTallSpanM, uz = gz / g * CliffTallSpanM, h = GroundAt(detail, cm, x, z);
            return GroundAt(detail, cm, x + ux, z + uz) - GroundAt(detail, cm, x - ux, z - uz) >= CliffTallM;
        }

        static bool Snap(TerrainDetail detail, float cm, float level, ref float x, ref float z)
        {
            float s = CliffSpanM;
            for (int k = 0; k < 4; k++)
            {
                float h = GroundAt(detail, cm, x, z), miss = level - h;
                if (Math.Abs(miss) < 0.25f) return true;
                float gx = (GroundAt(detail, cm, x + s, z) - GroundAt(detail, cm, x - s, z)) / (2 * s);
                float gz = (GroundAt(detail, cm, x, z + s) - GroundAt(detail, cm, x, z - s)) / (2 * s);
                float g2 = gx * gx + gz * gz;
                if (g2 < 0.25f) return false;
                float gl = (float)Math.Sqrt(g2), t = Math.Max(-CliffSnapM, Math.Min(CliffSnapM, miss / gl)) / gl;
                x += gx * t; z += gz * t;
            }
            return Math.Abs(GroundAt(detail, cm, x, z) - level) < 1.5f;
        }

        void Slab(int d, int chunk, float x, float z, float size, int variant, float yaw, float flip, float proud, float lean, float turn, List<ObjectInstance> list, ref int ordinal)
        {
            var p = lib.Objects[d].Parts[0];
            if (!CliffWall(detail, cm, x, z, out float wx, out float wz)) return;
            float g = (float)Math.Sqrt(wx * wx + wz * wz), ux = wx / g, uz = wz / g, half = 0.5f * p.ScaleZ * size;
            if (WallTan(detail, cm, x - uz * half, z + ux * half) < CliffEndTan || WallTan(detail, cm, x + uz * half, z - ux * half) < CliffEndTan) return;
            if (!Accept(d, x, z, size, 1, 0, out var o, variant: variant)) return;
            float lx = wx * (1 + lean) - uz * g * turn, lz = wz * (1 + lean) + ux * g * turn;
            Face(ref o, lx, lz, yaw, flip);
            o.Y -= Math.Min(0.5f * size, Math.Max(0, CliffTopMean * p.ScaleY * size - proud) * (float)Math.Sqrt(1 + lx * lx + lz * lz));
            if (!Seat(detail, cm, p, ref o)) return;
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
