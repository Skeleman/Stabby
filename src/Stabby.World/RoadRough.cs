using System;
using System.Collections.Generic;
using System.Threading;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float RoughSpread = 0.8f;

        sealed class RoughSites
        {
            public int Tiles;
            public float TileM, MaxR;
            public float[] X, Z, R;
            public int[] Kind;
        }

        RoughSites rough;
        int[][] roughKinds, roughDefs;

        RoughSites Rough()
        {
            var s = Volatile.Read(ref rough);
            if (s != null) return s;
            lock (roadLock)
            {
                if (rough != null) return rough;
                var rd = lib.Roads.Rough;
                s = new RoughSites { TileM = rd.TileM };
                if (rd.Kinds.Count == 0 || !(rd.TileM > 0) || !(rd.Chance > 0)) { s.X = s.Z = s.R = Array.Empty<float>(); s.Kind = Array.Empty<int>(); Volatile.Write(ref rough, s); return s; }
                int t = s.Tiles = (int)Math.Ceiling(worldM / rd.TileM);
                s.X = new float[t * t]; s.Z = new float[t * t]; s.R = new float[t * t]; s.Kind = new int[t * t];
                float total = 0;
                foreach (var k in rd.Kinds) { total += k.Weight; s.MaxR = Math.Max(s.MaxR, k.MaxRadiusM); }
                var plans = TownPlans();
                for (int tz = 0; tz < t; tz++)
                    for (int tx = 0; tx < t; tx++)
                    {
                        int i = tz * t + tx;
                        var rng = new Rng(RoughKey(i));
                        if (rng.NextFloat() >= rd.Chance) continue;
                        float x = (tx + rng.Range(0.15f, 0.85f)) * rd.TileM, z = (tz + rng.Range(0.15f, 0.85f)) * rd.TileM, pick = rng.NextFloat() * total;
                        int kind = 0;
                        while (kind < rd.Kinds.Count - 1 && pick >= rd.Kinds[kind].Weight) { pick -= rd.Kinds[kind].Weight; kind++; }
                        var kd = rd.Kinds[kind];
                        float r = rng.Range(kd.MinRadiusM, kd.MaxRadiusM);
                        if (x < r || z < r || x >= worldM - r || z >= worldM - r || RoughWet(x, z)) continue;
                        bool open = false;
                        foreach (int d in roughDefs[kind]) open |= Open(d, x, z);
                        if (!open) continue;
                        bool town = false;
                        foreach (var p in plans)
                        {
                            float g = p.Radius + r + RoadHalfM, dx = x - p.X, dz = z - p.Z;
                            town |= dx * dx + dz * dz < g * g;
                        }
                        if (town) continue;
                        s.X[i] = x; s.Z[i] = z; s.R[i] = r; s.Kind[i] = kind;
                    }
                Volatile.Write(ref rough, s);
                return s;
            }
        }

        public List<(float X, float Z, float R, int Kind)> RoughSiteList()
        {
            var s = Rough();
            var list = new List<(float, float, float, int)>();
            for (int i = 0; i < s.R.Length; i++) if (s.R[i] > 0) list.Add((s.X[i], s.Z[i], s.R[i], s.Kind[i]));
            return list;
        }

        ulong RoughKey(int tile) => Rng.Mix(roughStream ^ (ulong)(tile + 1) * 0x9E3779B97F4A7C15UL);

        bool RoughWet(float x, float z)
        {
            int i = Cell(z) * n + Cell(x);
            return w.Sea[i] || w.Water.LakeId[i] >= 0 || w.Water.IsRiver[i];
        }

        public float RoughCost(float ax, float az, float bx, float bz)
        {
            var s = Rough();
            if (s.Tiles == 0) return 0f;
            float m = s.MaxR, tm = s.TileM;
            int t0 = Math.Max(0, (int)((Math.Min(ax, bx) - m) / tm)), t1 = Math.Min(s.Tiles - 1, (int)((Math.Max(ax, bx) + m) / tm));
            int u0 = Math.Max(0, (int)((Math.Min(az, bz) - m) / tm)), u1 = Math.Min(s.Tiles - 1, (int)((Math.Max(az, bz) + m) / tm));
            float dx = bx - ax, dz = bz - az, ll = dx * dx + dz * dz, sum = 0;
            if (ll < 1e-6f) return 0f;
            var kinds = lib.Roads.Rough.Kinds;
            for (int tz = u0; tz <= u1; tz++)
                for (int tx = t0; tx <= t1; tx++)
                {
                    int i = tz * s.Tiles + tx;
                    float r = s.R[i];
                    if (r <= 0) continue;
                    float fx = ax - s.X[i], fz = az - s.Z[i];
                    float b = (fx * dx + fz * dz) / ll, c = (fx * fx + fz * fz - r * r) / ll, disc = b * b - c;
                    if (disc <= 0) continue;
                    float root = (float)Math.Sqrt(disc), lo = Math.Max(0f, -b - root), hi = Math.Min(1f, -b + root);
                    if (hi > lo) sum += (hi - lo) * kinds[s.Kind[i]].Cost;
                }
            return sum * (float)Math.Sqrt(ll);
        }

        float RoughCost(List<float> px, List<float> pz, int from, int to)
        {
            float sum = 0;
            for (int k = from; k < to; k++) sum += RoughCost(px[k], pz[k], px[k + 1], pz[k + 1]);
            return sum;
        }

        void EmitRough(int d, int chunk, float x0, float z0, float sx, float sz, SiteIndex near, List<ObjectInstance> list, ref int ordinal)
        {
            var kinds = roughKinds[d];
            if (kinds == null) return;
            var s = Rough();
            if (s.Tiles == 0) return;
            var rd = lib.Roads.Rough;
            float m = s.MaxR, tm = s.TileM;
            int t0 = Math.Max(0, (int)((x0 - m) / tm)), t1 = Math.Min(s.Tiles - 1, (int)((x0 + sx + m) / tm));
            int u0 = Math.Max(0, (int)((z0 - m) / tm)), u1 = Math.Min(s.Tiles - 1, (int)((z0 + sz + m) / tm));
            Span<int> open = stackalloc int[16];
            for (int tz = u0; tz <= u1; tz++)
                for (int tx = t0; tx <= t1; tx++)
                {
                    int i = tz * s.Tiles + tx;
                    float r = s.R[i], cx = s.X[i], cz = s.Z[i];
                    if (r <= 0 || Array.IndexOf(kinds, s.Kind[i]) < 0) continue;
                    if (cx + r < x0 || cx - r >= x0 + sx || cz + r < z0 || cz - r >= z0 + sz) continue;
                    var kd = rd.Kinds[s.Kind[i]];
                    int opens = 0;
                    foreach (int od in roughDefs[s.Kind[i]]) if (opens < open.Length && Open(od, cx, cz)) open[opens++] = od;
                    if (opens == 0 || !OnRoad(cx, cz, r + rd.ReachM)) continue;
                    var rng = new Rng(Rng.Mix(RoughKey(i) ^ 0xC2B2AE3D27D4EB4FUL));
                    for (int p = 0; p < kd.Count; p++)
                    {
                        float ang = rng.NextFloat() * 6.2831853f, far = r * RoughSpread * (float)Math.Sqrt(rng.NextFloat()), grow = rng.NextFloat(), qa = rng.Range(-1f, 1f), qb = rng.Range(-1f, 1f);
                        int pd = open[(int)(rng.NextU32() % (uint)opens)];
                        uint vr = rng.NextU32();
                        if (pd != d) continue;
                        var pl = lib.Objects[d].Placement;
                        if (pl.EditMinSizeM > 0 && pl.EditMinSizeM <= pl.SizeMinM) continue;
                        float px = cx + (float)Math.Cos(ang) * far, pz = cz + (float)Math.Sin(ang) * far;
                        if (px < x0 || pz < z0 || px >= x0 + sx || pz >= z0 + sz) continue;
                        float size = pl.SizeMinM + (pl.SizeMaxM - pl.SizeMinM) * grow;
                        if (pl.EditMinSizeM > 0 && size >= pl.EditMinSizeM) size = pl.SizeMinM + (pl.EditMinSizeM - pl.SizeMinM) * 0.9f * grow;
                        if (Cleared(near, px, pz, footprint[d] * size)) continue;
                        if (!Accept(d, px, pz, size, qa, qb, out var o, variant: (int)(vr % (uint)lib.Objects[d].Variants))) continue;
                        o.Id = ObjectIds.Make(chunk, d, ordinal++);
                        list.Add(o);
                    }
                }
        }

        void ResolveRough()
        {
            var by = roughKinds = new int[lib.Objects.Count][];
            var kinds = lib.Roads.Rough.Kinds;
            roughDefs = new int[kinds.Count][];
            for (int k = 0; k < kinds.Count; k++)
            {
                var ids = new List<int>();
                foreach (var id in kinds[k].Objects)
                {
                    int d = lib.Objects.FindIndex(o => o.Id == id);
                    if (d < 0) continue;
                    ids.Add(d);
                    var have = by[d] ?? Array.Empty<int>();
                    if (Array.IndexOf(have, k) < 0) { Array.Resize(ref have, have.Length + 1); have[have.Length - 1] = k; by[d] = have; }
                }
                roughDefs[k] = ids.ToArray();
            }
        }
    }
}
