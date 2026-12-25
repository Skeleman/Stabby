using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public readonly ref struct RockData
    {
        public readonly ReadOnlySpan<ushort> Body;
        public readonly ReadOnlySpan<byte> Formation;
        public readonly ReadOnlySpan<float> Offsets, Fractures, Falls;
        public readonly ReadOnlySpan<int> FallTiles;

        public RockData(ReadOnlySpan<ushort> body, ReadOnlySpan<byte> formation, ReadOnlySpan<float> offsets, ReadOnlySpan<float> fractures, ReadOnlySpan<float> falls = default, ReadOnlySpan<int> fallTiles = default)
        {
            Body = body;
            Formation = formation;
            Offsets = offsets;
            Fractures = fractures;
            Falls = falls;
            FallTiles = fallTiles;
        }
    }

    public static class RockFalls
    {
        public const int Floats = 13, RunBits = 8, MostTiles = 6000;
        public const float GridM = 20f, WallM = 12f, StandM = 9f, FootShare = 0.6f, StrongStep = 0.15f, SpanShare = 9f, RoofM = 3f, WidthLo = 8f, WidthHi = 110f, WidthDraw = 6f, WidthShare = 0.4f, RibM = 5f, RibShare = 0.1f, RibDraw = 0.6f, JoinShare = 0.35f, DepthLo = 1.4f, DepthShare = 0.09f, FullM = 0.5f, Quiet = 0.25f, Broken = 0.95f, SeaM = 3f;
        const int Zone = -1, Steps = 90;
        const ulong Salt = 0xA0761D6478BD642FUL;

        struct Seed
        {
            public int Tile;
            public ulong Key;
            public float Size, Stand, X, Z, Y, SlopeX, SlopeZ, UpX, UpZ, SideX, SideZ, Left, Right, Depth, Rise;
            public int Foot, Top;
        }

        public static void Build(GeneratedWorld w, in ReliefWorld rw, ushort[] body, byte[] formation, float[] offsets, out float[] falls, out int[] tiles)
        {
            GenerationOnly.Ran("RockFalls.Build");
            var lib = w.Materials?.Geology;
            falls = Array.Empty<float>();
            tiles = Array.Empty<int>();
            if (lib == null || rw.BedsAt == 0) return;
            var fractures = RockDescriptor.Fractures(lib);
            ulong seed = Rng.Stream(w.Config.Seed, "rock-falls").NextU64();
            int across = (int)(rw.Size * rw.CellM / GridM);
            var found = new Seed[across * across];
            var world = rw;
            Workers.For(0, across, v =>
            {
                var data = new RockData(body, formation, offsets, fractures);
                for (int u = 0; u < across; u++)
                {
                    ulong key = Rng.Mix(seed ^ (ulong)(uint)u * 0x9E3779B97F4A7C15UL ^ (ulong)(uint)v * 0xD6E8FEB86659FD93UL);
                    Find(w.Height, world, data, key, (u + Part(key, 0)) * GridM, (v + Part(key, 1)) * GridM, ref found[v * across + u]);
                }
            });
            var order = new List<int>();
            for (int i = 0; i < found.Length; i++) if (found[i].Size > 0f) order.Add(i);
            order.Sort((a, b) => found[a].Size != found[b].Size ? found[b].Size.CompareTo(found[a].Size) : found[a].Key.CompareTo(found[b].Key));
            var owner = new Dictionary<int, int>();
            var list = new List<float>();
            var at = new List<int>();
            var seen = new HashSet<int>();
            foreach (int i in order)
            {
                if (found[i].Size <= 0f || owner.ContainsKey(found[i].Tile)) continue;
                Join(found, across, i);
                var s = found[i];
                int id = list.Count / Floats, met = Spread(w.Height, rw, s, owner, seen, at);
                if (at.Count < 4 || 4 * met > at.Count) continue;
                foreach (int t in at) owner[t] = id;
                list.AddRange(new[] { s.X, s.Z, s.Y, s.SlopeX, s.SlopeZ, s.SideX, s.SideZ, s.Left, s.Right, s.Depth, s.Rise, s.Foot, s.Top });
            }
            falls = list.ToArray();
            tiles = Runs(owner);
        }

        static void Join(Seed[] found, int across, int at)
        {
            ref var s = ref found[at];
            for (bool more = true, last = false; !last;)
            {
                last = !more;
                more = false;
                int reach = (int)((Math.Max(s.Left, s.Right) + WidthHi) / GridM) + 1, u = at % across, v = at / across;
                for (int b = Math.Max(0, v - reach); b <= Math.Min(across - 1, v + reach); b++)
                    for (int a = Math.Max(0, u - reach); a <= Math.Min(across - 1, u + reach); a++)
                    {
                        ref var o = ref found[b * across + a];
                        if (b * across + a == at || o.Size <= 0f || o.Size > s.Size || o.SideX * s.SideX + o.SideZ * s.SideZ < 0.7f) continue;
                        float dx = o.X - s.X, dz = o.Z - s.Z, side = dx * s.SideX + dz * s.SideZ, gap = Math.Max(RibM, RibShare * Math.Min(s.Stand, o.Stand));
                        if (Math.Abs(dx * s.UpX + dz * s.UpZ) > 0.5f * s.Stand || o.Y >= s.Y + s.Stand || o.Y + o.Stand <= s.Y) continue;
                        if (side - o.Left > s.Right + gap || side + o.Right < -s.Left - gap) continue;
                        ulong pair = Rng.Mix(s.Key ^ o.Key);
                        if (last)
                        {
                            float room = Math.Abs(side) - (side > 0f ? s.Right : s.Left) - gap - RibDraw * Math.Min(s.Stand, o.Stand) * Part(pair, 1) * Part(pair, 1);
                            if (side > 0f) o.Left = Math.Min(o.Left, room);
                            else o.Right = Math.Min(o.Right, room);
                            if (room <= 0f || o.Left + o.Right < WidthLo) o.Size = 0f;
                            continue;
                        }
                        if (Part(pair, 0) > JoinShare) continue;
                        float left = Math.Max(s.Left, o.Left - side), right = Math.Max(s.Right, side + o.Right);
                        if (left + right > Math.Max(WidthHi, s.Left + s.Right)) continue;
                        o.Size = 0f;
                        more |= left > s.Left || right > s.Right;
                        s.Left = left;
                        s.Right = right;
                    }
            }
        }

        static int[] Runs(Dictionary<int, int> owner)
        {
            var keys = new int[owner.Count];
            owner.Keys.CopyTo(keys, 0);
            Array.Sort(keys);
            var runs = new List<int>();
            for (int k = 0; k < keys.Length;)
            {
                int n = 1, id = owner[keys[k]];
                while (k + n < keys.Length && n < (1 << RunBits) - 1 && keys[k + n] == keys[k] + n && owner[keys[k + n]] == id) n++;
                runs.Add(keys[k]);
                runs.Add(id << RunBits | n);
                k += n;
            }
            return runs.ToArray();
        }

        public static int At(ReadOnlySpan<int> runs, int tile)
        {
            int lo = 0, hi = runs.Length / 2 - 1;
            while (lo <= hi)
            {
                int m = (lo + hi) / 2;
                if (runs[2 * m] > tile) hi = m - 1;
                else if (runs[2 * m] + (runs[2 * m + 1] & (1 << RunBits) - 1) <= tile) lo = m + 1;
                else return runs[2 * m + 1] >> RunBits;
            }
            return -1;
        }

        static int Spread(float[] h, in ReliefWorld rw, in Seed s, Dictionary<int, int> owner, HashSet<int> seen, List<int> at)
        {
            int n = rw.Size, met = 0;
            float cm = rw.CellM;
            seen.Clear();
            at.Clear();
            seen.Add(s.Tile);
            at.Add(s.Tile);
            for (int k = 0; k < at.Count && at.Count < MostTiles; k++)
                for (int q = 0; q < 9; q++)
                {
                    int x = at[k] % n + q % 3 - 1, z = at[k] / n + q / 3 - 1, t = z * n + x;
                    if (x < 1 || z < 1 || x >= n - 2 || z >= n - 2 || !seen.Add(t)) continue;
                    float mx = (x + 0.5f) * cm - s.X, mz = (z + 0.5f) * cm - s.Z, side = mx * s.SideX + mz * s.SideZ;
                    if (side < -s.Left - cm || side > s.Right + cm) continue;
                    float hi = float.MinValue, gx = 0f, gz = 0f, steep = 0f, drop = 0f, bx = x - s.SideZ * s.Depth / cm, bz = z + s.SideX * s.Depth / cm;
                    for (int c = 0; c < 4; c++)
                    {
                        int i = t + (c & 1) + (c >> 1) * n;
                        Slope(h, n, cm, i, out float ax, out float az);
                        gx += ax;
                        gz += az;
                        steep = Math.Max(steep, ax * ax + az * az);
                        hi = Math.Max(hi, h[i]);
                        drop = Math.Max(drop, h[i] - Blend(h, n, bx + (c & 1), bz + (c >> 1)));
                    }
                    if ((steep < 0.7f || gx * s.UpX + gz * s.UpZ <= 0f) && drop < 0.7f * s.Depth || hi < s.Y + mx * s.SlopeX + mz * s.SlopeZ - cm) continue;
                    if (owner.ContainsKey(t)) { met++; continue; }
                    at.Add(t);
                }
            return met;
        }

        static float Blend(float[] h, int n, float x, float z)
        {
            int i = Math.Max(0, Math.Min(n - 2, (int)x)), k = Math.Max(0, Math.Min(n - 2, (int)z)), q = k * n + i;
            float u = x - i, v = z - k, a = h[q] + (h[q + 1] - h[q]) * u, b = h[q + n] + (h[q + n + 1] - h[q + n]) * u;
            return a + (b - a) * v;
        }

        static void Slope(float[] h, int n, float cm, int i, out float gx, out float gz)
        {
            gx = (h[i + 1] - h[i - 1]) / (2f * cm);
            gz = (h[i + n] - h[i - n]) / (2f * cm);
        }

        static void Find(float[] h, in ReliefWorld rw, in RockData rock, ulong key, float x, float z, ref Seed s)
        {
            int n = rw.Size;
            float cm = rw.CellM;
            int cx = (int)(x / cm), cz = (int)(z / cm);
            if (cx < 2 || cz < 2 || cx >= n - 3 || cz >= n - 3) return;
            Slope(h, n, cm, cz * n + cx, out float ux, out float uz);
            float grade = (float)Math.Sqrt(ux * ux + uz * uz);
            if (grade < 1.6f || h[cz * n + cx] <= 0f) return;
            ux /= grade;
            uz /= grade;
            Span<int> path = stackalloc int[2 * Steps + 1];
            int lo = Steps, hi = Steps;
            path[Steps] = cz * n + cx;
            for (int dir = -1; dir <= 1; dir += 2)
            {
                float px = cx, pz = cz;
                int k = Steps + dir;
                for (; k >= 0 && k < path.Length; k += dir)
                {
                    int i = path[k - dir];
                    Slope(h, n, cm, i, out float gx, out float gz);
                    float g = (float)Math.Sqrt(gx * gx + gz * gz);
                    if (g < 0.9f || gx * ux + gz * uz < 0.3f * g) break;
                    px += dir * gx / g;
                    pz += dir * gz / g;
                    int ix = (int)Math.Round(px), iz = (int)Math.Round(pz);
                    if (ix < 2 || iz < 2 || ix >= n - 3 || iz >= n - 3 || h[iz * n + ix] <= 0f) break;
                    path[k] = iz * n + ix;
                }
                if (dir < 0) lo = k + 1;
                else hi = k - 1;
            }
            float foot = h[path[lo]], top = h[path[hi]];
            if (top - foot < WallM) return;
            int tm = Texel(rw, path[lo + (hi - lo) / 2]), fi = rock.Formation[tm];
            if (fi == 255) return;
            var f = rock.Fractures.Slice(fi * RockRelief.FormationFloats, RockRelief.FormationFloats);
            float weight = 0f, last = foot + FootShare * (top - foot);
            int at = -1, foots = -1, tops = -1, sets = (int)f[0], pick = 1;
            float fy = 0f, sx = 0f, sz = 0f, rise = 0f, spacing = 20f, turn = -1f, tx = -uz, tz = ux, nx = tx, nz = tz;
            void Offer(float score, int place, float y, float slopeX, float slopeZ, float steepness, int bed, Span<int> way)
            {
                if (score <= 0f || top - y < StandM) return;
                weight += score;
                if (Part(Rng.Mix(key + (ulong)pick++ * Salt), 0) * weight >= score) return;
                at = way[place]; fy = y; sx = slopeX; sz = slopeZ; rise = steepness; foots = bed;
            }
            for (int k = 0; k < sets; k++)
            {
                int p = RockRelief.HeadFloats + 4 * k;
                var j = RockRelief.Set(rw.BodySeed, rw.DirX, rw.DirZ, rock.Body[tm], f[p], f[p + 1], f[p + 2], f[p + 3], k);
                bool gentle = f[p + 2] < FractureDef.GentleDeg;
                if (!gentle)
                {
                    float along = Math.Abs(-j.Z * tx + j.X * tz);
                    if (along > turn) { turn = along; if (along > 0.6f) { nx = -j.Z; nz = j.X; } }
                    if (spacing == 20f) spacing = f[p];
                    if (Math.Abs(j.Lean) < 0.35f) continue;
                    j.SlopeX = -j.Z / j.Lean;
                    j.SlopeZ = j.X / j.Lean;
                }
                float daylight = j.SlopeX * ux + j.SlopeZ * uz, wall = (top - foot) / ((hi - lo + 1) * cm);
                if (daylight < 0.12f || daylight > 0.85f * wall) continue;
                int q = lo + (int)(Part(key, 2) * FootShare * (hi - lo));
                Offer(1f, q, h[path[q]], j.SlopeX, j.SlopeZ, gentle ? 0.35f : 0.7f, -1, path);
            }
            if (foot < SeaM) Offer(0.5f, lo, foot + 1f, 0.3f * (Part(key, 3) - 0.5f), 0.3f * (Part(key, 2) - 0.5f), 0.45f, -1, path);
            if (f[1] > 0f)
            {
                var beds = rock.Fractures.Slice(rw.BedsAt);
                int k = 0, count = beds.Length / RockRelief.BedFloats;
                for (int q = lo; q <= hi && h[path[q]] < last; q++)
                {
                    int i = path[q];
                    float r = h[i] + rock.Offsets[i], floor = Math.Max(0f, (float)Math.Floor(r - 40f));
                    for (; k < count - 1; k++)
                    {
                        if (Math.Max(beds[k * RockRelief.BedFloats], beds[k * RockRelief.BedFloats + 1]) < floor) continue;
                        float bed = floor + RockRelief.Contact(rw, beds, k, i % n * cm, i / n * cm, floor) / RockRelief.ContactStep;
                        if (bed > r) break;
                        float step = beds[(k + 1) * RockRelief.BedFloats + 2] - beds[k * RockRelief.BedFloats + 2];
                        if (q == lo || step < StrongStep) continue;
                        Offer(3f * step * (float)Math.Sqrt(f[1]), q, bed - rock.Offsets[i], (rock.Offsets[i - 1] - rock.Offsets[i + 1]) / (2f * cm), (rock.Offsets[i - n] - rock.Offsets[i + n]) / (2f * cm), 0.5f, k, path);
                    }
                }
            }
            if (at < 0) return;
            float fx = at % n * cm, fz = at / n * cm, broken = Geology.Run(rw.FaciesSeed, Zone, fx / 3f, fz / 3f);
            ulong own = Rng.Mix(key ^ Salt);
            if (Part(own, 0) > Quiet + (Broken - Quiet) * broken) return;
            float d = Part(own, 1), stand = top - fy, least = Math.Max(WidthLo, WidthShare * stand), wide = least + Math.Max(0f, Math.Min(Math.Min(WidthHi, 2.5f * stand) - least, spacing * WidthDraw)) * d * d, share = 0.25f + 0.5f * Part(own, 2);
            float deep = Part(Rng.Mix(own), 0), depth = DepthLo + (Math.Min(RockRelief.Most - RockRelief.ProudM, DepthLo + DepthShare * stand) - DepthLo) * deep * (float)Math.Sqrt(deep);
            if (f[1] > 0f)
            {
                var beds = rock.Fractures.Slice(rw.BedsAt);
                int count = beds.Length / RockRelief.BedFloats, q = lo;
                for (int k = 0; k < count - 1 && q <= hi && tops < 0; k++)
                {
                    if (Math.Min(beds[k * RockRelief.BedFloats], beds[k * RockRelief.BedFloats + 1]) < fy + StandM + rock.Offsets[at] - 40f) continue;
                    while (q <= hi && h[path[q]] < BedAt(rw, beds, rock.Offsets, k, path[q] % n * cm, path[q] / n * cm)) q++;
                    if (q > hi) break;
                    float bed = BedAt(rw, beds, rock.Offsets, k, path[q] % n * cm, path[q] / n * cm), over = beds[(k + 1) * RockRelief.BedFloats + 2], thick = Math.Min(BedAt(rw, beds, rock.Offsets, k + 1, path[q] % n * cm, path[q] / n * cm), top) - bed;
                    if (bed < fy + StandM || bed > top - RoofM || wide > SpanShare * thick * over) continue;
                    float carry = RockRelief.LedgeM * (float)Math.Sqrt(f[1]) * RockRelief.Bridge(over, over - beds[k * RockRelief.BedFloats + 2], thick);
                    if (carry < DepthLo) continue;
                    tops = k;
                    depth = Math.Min(depth, carry);
                }
            }
            if (nx * tx + nz * tz < 0f) { nx = -nx; nz = -nz; }
            s = new Seed
            {
                Tile = at, Key = key, Size = wide * stand, Stand = stand, X = fx, Z = fz, Y = fy, SlopeX = sx, SlopeZ = sz, UpX = ux, UpZ = uz,
                SideX = nx, SideZ = nz, Left = share * wide, Right = (1f - share) * wide, Rise = rise * (0.7f + 0.6f * Part(own, 3)),
                Depth = depth, Foot = foots, Top = tops,
            };
        }

        internal static float BedAt(in ReliefWorld rw, ReadOnlySpan<float> beds, ReadOnlySpan<float> offsets, int bed, float x, float z)
        {
            float floor = Math.Max(0f, (float)Math.Floor(beds[bed * RockRelief.BedFloats] - 200f));
            return floor + RockRelief.Contact(rw, beds, bed, x, z, floor) / RockRelief.ContactStep - RockRelief.Offset(rw, offsets, x, z);
        }

        static int Texel(in ReliefWorld rw, int i)
            => Math.Min(rw.Side - 1, (int)((i / rw.Size + 0.5f) * rw.CellM / rw.TexelM)) * rw.Side + Math.Min(rw.Side - 1, (int)((i % rw.Size + 0.5f) * rw.CellM / rw.TexelM));

        static float Part(ulong h, int k) => (h >> 16 * k & 65535UL) * (1f / 65536f);
    }
}
