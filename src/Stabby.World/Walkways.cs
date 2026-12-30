using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class WalkRun
    {
        public float[] Joints;
        public float UpX, UpZ;
        public int Open;
        public int Count => Joints.Length / 4;
    }

    public sealed partial class ObjectField
    {
        const float WalkPoleIn = -0.34f, WalkPoleOut = 0.48f, WalkPostOut = 0.74f, WalkPostAlong = 0.17f, WalkLadderOff = 0.14f;
        int walkwayDef = -2;
        ObjectInstance[][] walkBins;

        public int WalkwayDef()
        {
            int d = walkwayDef;
            if (d != -2) return d;
            return walkwayDef = lib.Objects.FindIndex(o => o.Parts.Count > 0 && o.Parts[0].Shape == ObjectPart.Walkway);
        }

        void EmitWalkways(int d, int chunk, List<ObjectInstance> list, ref int ordinal)
        {
            if (walkBins == null) walkBins = BuildWalkways(d);
            var bin = walkBins[chunk];
            if (bin == null) return;
            foreach (var m in bin)
            {
                var o = m;
                o.Id = ObjectIds.Make(chunk, lib.Objects[d].Key, ordinal++);
                list.Add(o);
            }
        }

        ObjectInstance[][] BuildWalkways(int d)
        {
            var bins = new ObjectInstance[across * across][];
            var lists = new List<ObjectInstance>[across * across];
            foreach (var o in WalkwayPieces(w.Config, d))
            {
                int c = Math.Min(across - 1, (int)(o.Z / ChunkMeters)) * across + Math.Min(across - 1, (int)(o.X / ChunkMeters));
                (lists[c] ?? (lists[c] = new List<ObjectInstance>())).Add(o);
            }
            for (int c = 0; c < lists.Length; c++) if (lists[c] != null) bins[c] = lists[c].ToArray();
            return bins;
        }

        public static List<ObjectInstance> WalkwayPieces(WorldConfig config, int d)
        {
            var list = new List<ObjectInstance>();
            ulong stream = Rng.Mix(Rng.Stream(config.Seed, "trail-walkways").NextU64() ^ (ulong)config.Size);
            if (stream != WalkwayTrial.Map) return list;
            for (int r = 0; r < WalkwayTrial.Runs.Length; r++) LayWalkway(WalkwayTrial.Runs[r], d, new Rng(Rng.Mix(stream ^ (ulong)(r + 1) * 0x9E3779B97F4A7C15UL)), list);
            var rng = new Rng(Rng.Mix(stream));
            var at = WalkwayTrial.Ladders;
            for (int k = 0; k < at.Length; k += 6)
            {
                float zx = at[k + 3] - at[k], zy = at[k + 4] - at[k + 1], zz = at[k + 5] - at[k + 2], len = (float)Math.Sqrt(zx * zx + zy * zy + zz * zz), run = (float)Math.Sqrt(zx * zx + zz * zz);
                float ox = -zx / run, oz = -zz / run, tall = len > 0.5f * (Structures.WalkLadderM + Structures.WalkLadderTallM) ? Structures.WalkLadderTallM : Structures.WalkLadderM;
                int v = tall > Structures.WalkLadderM ? Structures.WalkLadderTall : Structures.WalkLadder + k / 6 % (Structures.WalkLadderTall - Structures.WalkLadder);
                float tilt = rng.Range(-0.03f, 0.03f);
                list.Add(WalkPiece(d, v, len / tall, at[k] + WalkLadderOff * ox, at[k + 1], at[k + 2] + WalkLadderOff * oz, ox * zy - oz * tilt, run, oz * zy + ox * tilt, zx, zy, zz));
            }
            return list;
        }

        static int WalkPick(ref Rng rng, ref int last, int from, int count) => from + (last = (last + 1 + rng.Range(0, count - 1)) % count);

        static ObjectInstance WalkPiece(int d, int v, float scale, float x, float y, float z, float yx, float yy, float yz, float zx, float zy, float zz)
        {
            float n = 1f / (float)Math.Sqrt(zx * zx + zy * zy + zz * zz);
            zx *= n; zy *= n; zz *= n;
            float xx = yy * zz - yz * zy, xy = yz * zx - yx * zz, xz = yx * zy - yy * zx;
            n = 1f / (float)Math.Sqrt(xx * xx + xy * xy + xz * xz);
            xx *= n; xy *= n; xz *= n;
            yx = zy * xz - zz * xy; yy = zz * xx - zx * xz; yz = zx * xy - zy * xx;
            var o = new ObjectInstance { Def = d, Variant = v, Size = Structures.WalkModuleM * scale, X = x, Y = y, Z = z };
            float t = xx + yy + zz, s;
            if (t > 0) { s = 2f * (float)Math.Sqrt(1 + t); o.Qw = 0.25f * s; o.Qx = (yz - zy) / s; o.Qy = (zx - xz) / s; o.Qz = (xy - yx) / s; }
            else if (xx > yy && xx > zz) { s = 2f * (float)Math.Sqrt(1 + xx - yy - zz); o.Qw = (yz - zy) / s; o.Qx = 0.25f * s; o.Qy = (yx + xy) / s; o.Qz = (zx + xz) / s; }
            else if (yy > zz) { s = 2f * (float)Math.Sqrt(1 + yy - xx - zz); o.Qw = (zx - xz) / s; o.Qx = (yx + xy) / s; o.Qy = 0.25f * s; o.Qz = (zy + yz) / s; }
            else { s = 2f * (float)Math.Sqrt(1 + zz - xx - yy); o.Qw = (xy - yx) / s; o.Qx = (zx + xz) / s; o.Qy = (zy + yz) / s; o.Qz = 0.25f * s; }
            return o;
        }

        static void LayWalkway(WalkRun run, int d, Rng rng, List<ObjectInstance> list)
        {
            int n = run.Count;
            var j = run.Joints;
            var ox = new float[n];
            var oz = new float[n];
            var length = new float[n];
            for (int i = 0; i < n; i++)
            {
                float sx = 0, sz = 0;
                for (int b = Math.Max(0, i - 1); b < Math.Min(n - 1, i + 1); b++)
                {
                    float tx = j[4 * b + 4] - j[4 * b], tz = j[4 * b + 6] - j[4 * b + 2], len = (float)Math.Sqrt(tx * tx + tz * tz);
                    sx -= tz / len; sz += tx / len;
                }
                if (sx * run.UpX + sz * run.UpZ > 0) { sx = -sx; sz = -sz; }
                float m = 1f / (float)Math.Sqrt(sx * sx + sz * sz);
                ox[i] = sx * m; oz[i] = sz * m;
                if (i > 0) length[i] = length[i - 1] + (float)Math.Sqrt((j[4 * i] - j[4 * i - 4]) * (j[4 * i] - j[4 * i - 4]) + (j[4 * i + 2] - j[4 * i - 2]) * (j[4 * i + 2] - j[4 * i - 2]));
            }
            int plank = 0, pole = 0, beam = 0, prop = 0, post = 0, rail = 0;
            const float Pole = -Structures.WalkPlankM - 0.004f, Beam = Pole - Structures.WalkPoleM + 0.015f;
            for (int i = 0; i + 1 < n; i++)
            {
                float ax = j[4 * i], ay = j[4 * i + 1], az = j[4 * i + 2], bx = j[4 * i + 4], by = j[4 * i + 5], bz = j[4 * i + 6];
                for (int side = 0; side < 2; side++)
                {
                    float pa = (side == 0 ? WalkPoleIn : WalkPoleOut) + rng.Range(-0.05f, 0.05f), pb = (side == 0 ? WalkPoleIn : WalkPoleOut) + rng.Range(-0.05f, 0.05f);
                    WalkAlong(d, WalkPick(ref rng, ref pole, Structures.WalkPole, 4), ax + pa * ox[i], ay + Pole, az + pa * oz[i], bx + pb * ox[i + 1], by + Pole, bz + pb * oz[i + 1], ox[i], oz[i], list);
                }
                if (j[4 * i + 3] == 0 || j[4 * i + 7] == 0 || (run.Open >> i & 1) != 0) continue;
                for (int level = 0; level < 2; level++)
                {
                    if (level == 1 && rng.NextFloat() < 0.2f) continue;
                    float h = level == 0 ? Structures.WalkRailM : 0.52f, o = WalkPostOut + 0.085f, ha = h + rng.Range(-0.05f, 0.03f), hb = h + rng.Range(-0.05f, 0.03f);
                    float tx = (bx - ax) / (length[i + 1] - length[i]) * WalkPostAlong, tz = (bz - az) / (length[i + 1] - length[i]) * WalkPostAlong;
                    WalkAlong(d, WalkPick(ref rng, ref rail, Structures.WalkRail, 5), ax + o * ox[i] + tx, ay + ha, az + o * oz[i] + tz, bx + o * ox[i + 1] + tx, by + hb, bz + o * oz[i + 1] + tz, ox[i], oz[i], list);
                }
            }
            for (int i = 0; i < n; i++)
            {
                float k = j[4 * i + 3], x = j[4 * i], y = j[4 * i + 1], z = j[4 * i + 2], tx = -oz[i], tz = ox[i];
                if (k == 0) continue;
                float yaw = rng.Range(-0.05f, 0.05f), dip = rng.Range(-0.01f, 0.04f), roll = rng.Range(-0.04f, 0.04f);
                float zx = ox[i] + yaw * tx, zz = oz[i] + yaw * tz;
                list.Add(WalkPiece(d, WalkPick(ref rng, ref beam, Structures.WalkBeam, 4), rng.Range(0.96f, 1.04f), x, y + Beam, z, roll * tx, 1, roll * tz, zx, dip, zz));
                int q = i + 1 < n ? i : i - 1;
                float bx = j[4 * q + 4] - j[4 * q], bz = j[4 * q + 6] - j[4 * q + 2], m = WalkPostAlong / (length[q + 1] - length[q]), lean = rng.Range(-0.035f, 0.035f), tip = rng.Range(-0.03f, 0.05f);
                list.Add(WalkPiece(d, WalkPick(ref rng, ref post, Structures.WalkPost, 5), rng.Range(0.97f, 1.04f), x + WalkPostOut * ox[i] + m * bx, y, z + WalkPostOut * oz[i] + m * bz, lean * tx + tip * ox[i], 1, lean * tz + tip * oz[i], zx, 0, zz));
                if (k < 0) continue;
                float splay = rng.Range(-0.24f, 0.24f), foot = 0.6f + rng.Range(-0.05f, 0.05f), drop = 0.5f * Structures.WalkBeamM;
                list.Add(WalkPiece(d, WalkPick(ref rng, ref prop, Structures.WalkProp, 5), rng.Range(0.96f, 1.04f), x + foot * ox[i], y + Beam - drop, z + foot * oz[i], tx, 0, tz, -k * ox[i] + splay * tx, -1, -k * oz[i] + splay * tz));
            }
            float s = rng.Range(0f, 0.04f) - 0.1f, end = length[n - 1] + 0.1f;
            while (s < end)
            {
                int v = WalkPick(ref rng, ref plank, 0, Structures.WalkPlanks);
                float scale = rng.Range(0.97f, 1.06f), wide = Structures.WalkPlankWide[v] * scale, at = s + 0.5f * wide, yaw = rng.Range(-0.03f, 0.03f), roll = rng.Range(-0.012f, 0.012f), dip = rng.Range(-0.012f, 0.012f);
                s += wide + rng.Range(0.006f, 0.022f) + (rng.NextFloat() < 0.12f ? rng.Range(0.02f, 0.05f) : 0f);
                int i = 0;
                while (i + 2 < n && at > length[i + 1]) i++;
                float t = (at - length[i]) / (length[i + 1] - length[i]), e = Math.Max(0f, Math.Min(1f, t));
                float nx = ox[i] + (ox[i + 1] - ox[i]) * e, nz = oz[i] + (oz[i + 1] - oz[i]) * e;
                float dx = j[4 * i + 4] - j[4 * i], dy = j[4 * i + 5] - j[4 * i + 1], dz = j[4 * i + 6] - j[4 * i + 2], g = dy / (length[i + 1] - length[i]);
                float ux = dx / (length[i + 1] - length[i]), uz = dz / (length[i + 1] - length[i]), slide = rng.Range(-0.05f, 0.05f);
                list.Add(WalkPiece(d, v, scale, j[4 * i] + dx * t + slide * nx, j[4 * i + 1] + dy * t + rng.Range(-0.007f, 0.007f), j[4 * i + 2] + dz * t + slide * nz, -(g + roll) * ux, 1, -(g + roll) * uz, nx + yaw * ux, dip, nz + yaw * uz));
            }
        }

        static void WalkAlong(int d, int v, float ax, float ay, float az, float bx, float by, float bz, float ox, float oz, List<ObjectInstance> list)
        {
            float tx = bx - ax, ty = by - ay, tz = bz - az, flat = tx * tx + tz * tz, side = tx * oz - tz * ox < 0 ? -1 : 1;
            list.Add(WalkPiece(d, v, (float)Math.Sqrt(flat + ty * ty) / Structures.WalkBayM, 0.5f * (ax + bx), 0.5f * (ay + by), 0.5f * (az + bz), -ty * tx / flat, 1, -ty * tz / flat, -side * tz, 0, side * tx));
        }
    }
}
