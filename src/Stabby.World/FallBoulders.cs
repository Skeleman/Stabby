using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const float FallClearM = 60f, FallMainShare = 0.6f, FallSidesM3 = 120f, FallPairM3 = 3.2f, FallSinkPerAge = 0.06f, FallSinkMost = 0.3f, DebrisLo = 0.18f, DebrisHi = 0.4f, DebrisSpread = 1.4f;
        const int FallTries = 4, DebrisMost = 4;
        Dictionary<long, List<(float X, float Z)>> fallSpots;

        void FallBoulders(List<FeatureEdit> list)
        {
            fallSpots = new Dictionary<long, List<(float X, float Z)>>();
            int d = lib.Objects.FindIndex(o => o.Id == "large-boulder");
            if (d < 0) return;
            RemnantDebris(d, list);
            if (w.Falls == null) return;
            ulong stream = Rng.Stream(w.Config.Seed, "fall-boulders").NextU64();
            foreach (var f in w.Falls)
            {
                if (f.BoulderM3 <= 0) continue;
                var rng = new Rng(Rng.Mix(stream ^ (ulong)(uint)f.Cell));
                bool sides = f.BoulderM3 >= FallSidesM3;
                float fx = (f.Cell % n) * cm, fz = (f.Cell / n) * cm, dx = Grid.DX[f.Direction] / Grid.Dist[f.Direction], dz = Grid.DY[f.Direction] / Grid.Dist[f.Direction];
                float reach = FallReach(sides ? FallMainShare * f.BoulderM3 : f.BoulderM3), small = FallReach(0.5f * (1 - FallMainShare) * f.BoulderM3);
                float sink = Math.Min(FallSinkMost, FallSinkPerAge * f.Age);
                for (int t = 0; t < FallTries; t++)
                {
                    float roll = cm * rng.Range(0.3f, 1.2f), off = cm * rng.Range(-0.4f, 0.4f), qa = rng.Range(-1f, 1f), qb = rng.Range(-1f, 1f);
                    int variant = (int)(rng.NextU32() % (uint)lib.Objects[d].Variants);
                    float px = fx + dx * roll - dz * off, pz = fz + dz * roll + dx * off;
                    if (!PlaceFall(d, f.SourceY, px, pz, reach, qa, qb, variant, sink, list)) continue;
                    for (int s = 0; sides && s < 2; s++)
                    {
                        float along = rng.Range(-0.5f, 1.5f), across = (s == 0 ? 1f : -1f) * rng.Range(1.6f, 2.4f), sa = rng.Range(-1f, 1f), sb = rng.Range(-1f, 1f);
                        PlaceFall(d, f.SourceY, px + (dx * along - dz * across) * reach, pz + (dz * along + dx * across) * reach, small, sa, sb, variant ^ (s + 1), sink, list);
                    }
                    break;
                }
            }
        }

        void RemnantDebris(int d, List<FeatureEdit> list)
        {
            ulong stream = Rng.Stream(w.Config.Seed, "remnant-debris").NextU64();
            float least = footprint[d] * lib.Objects[d].Placement.SizeMinM;
            foreach (var e in EditBins.Edits)
            {
                if (!RockRemnants.Foot(e)) continue;
                float x = 0.5f * (e.Ax + e.Bx), z = 0.5f * (e.Az + e.Bz), rad = Math.Min(RockRemnants.SlimMaxR, 0.5f * Math.Min(e.MaxX - e.MinX, e.MaxZ - e.MinZ)), top = RockRemnants.TopOf(e);
                var rng = new Rng(Rng.Mix(stream + (ulong)((long)Cell(z) * n + Cell(x))));
                int want = 1 + (int)(rng.NextU32() % DebrisMost);
                for (int t = 0; t < want * FallTries && want > 0; t++)
                {
                    float dx = rng.Range(-1f, 1f), dz = rng.Range(-1f, 1f), len = (float)Math.Sqrt(dx * dx + dz * dz), out01 = rng.NextFloat(), reach = Math.Max(least, rng.Range(DebrisLo, DebrisHi) * rad), qa = rng.Range(-1f, 1f), qb = rng.Range(-1f, 1f), sink = rng.Range(0f, FallSinkMost);
                    int variant = (int)(rng.NextU32() % (uint)lib.Objects[d].Variants);
                    if (len < 0.2f || len > 1f) continue;
                    dx /= len; dz /= len;
                    float hx = 0.5f * (e.MaxX - e.MinX) + reach * BoulderReach, hz = 0.5f * (e.MaxZ - e.MinZ) + reach * BoulderReach;
                    float off = Math.Min(hx / Math.Max(1e-3f, Math.Abs(dx)), hz / Math.Max(1e-3f, Math.Abs(dz))) + out01 * out01 * DebrisSpread * rad;
                    if (PlaceFall(d, top, x + dx * off, z + dz * off, reach, qa, qb, variant, sink, list)) want--;
                }
            }
        }

        static float FallReach(float m3) => (float)FMath.Pow(m3 / FallPairM3, 1.0 / 3.0);

        bool PlaceFall(int d, float sourceY, float px, float pz, float reach, float qa, float qb, int variant, float sink, List<FeatureEdit> list)
        {
            if (px < 0 || pz < 0 || px >= worldM || pz >= worldM) return false;
            float span = ChunkMeters;
            int cx = (int)(px / span), cz = (int)(pz / span);
            float x0 = cx * span, z0 = cz * span, sx = Math.Min(span, worldM - x0), sz = Math.Min(span, worldM - z0);
            if (Cleared(SitesNear(cx, cz), px, pz, reach * BoulderReach) || OnTread(px, pz, reach * BoulderReach)) return false;
            if (!Accept(d, px, pz, reach / footprint[d], qa, qb, out var o, variant: variant)) return false;
            int at = list.Count;
            if (!AddBoulder(o, reach, qa, qb, x0, z0, sx, sz, list)) return false;
            for (int k = at; k < list.Count; k++)
            {
                var e = list[k];
                float drop = sink * e.R;
                e.Ay -= drop;
                e.By -= drop;
                e.Bed = sourceY - (e.Ay - BoulderLift * e.R);
                list[k] = e;
            }
            long key = FallKey((int)Math.Floor(px / FallClearM), (int)Math.Floor(pz / FallClearM));
            if (!fallSpots.TryGetValue(key, out var spots)) fallSpots[key] = spots = new List<(float X, float Z)>();
            spots.Add((px, pz));
            return true;
        }

        static long FallKey(int ix, int iz) => ((long)ix << 32) ^ (uint)iz;

        bool NearFall(float px, float pz)
        {
            if (fallSpots == null || fallSpots.Count == 0) return false;
            int ix = (int)Math.Floor(px / FallClearM), iz = (int)Math.Floor(pz / FallClearM);
            for (int j = iz - 1; j <= iz + 1; j++)
                for (int i = ix - 1; i <= ix + 1; i++)
                    if (fallSpots.TryGetValue(FallKey(i, j), out var spots))
                        foreach (var s in spots)
                            if ((s.X - px) * (s.X - px) + (s.Z - pz) * (s.Z - pz) < FallClearM * FallClearM) return true;
            return false;
        }
    }
}
