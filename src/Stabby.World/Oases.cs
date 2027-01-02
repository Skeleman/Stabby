using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed partial class ObjectField
    {
        public const int OasisStride = 6, OasisTries = 12;
        public const float OasisCellM = 640f, OasisChance = 0.6f, OasisMinR = 5f, OasisMaxR = 10f, OasisMinDepthM = 0.7f, OasisMaxDepthM = 1.3f;
        public const float OasisRiverM = 80f, OasisSiteM = 30f, OasisGapM = 40f, OasisSteadyM = 1.2f, OasisDipM = 0.15f, OasisTopM = 0.3f;
        public const float OasisRound = 0.4f, OasisBank = 2f, OasisLobe = 0.18f, OasisLumpM = 0.1f, OasisLipM = 1f, OasisHeadM = 1.2f, OasisBasinM = 36f, OasisSinkM = 0.25f;
        public const float OasisRingM = 12f, OasisTag = 1000f;
        readonly object oasisLock = new object();
        float[] oasisPools;

        public float[] OasisPools()
        {
            var known = oasisPools;
            if (known != null) return known;
            lock (oasisLock) return oasisPools ??= PlaceOases();
        }

        public static float OasisReach(float r, float level, float top) => r + OasisBank * (top - OasisRound - level) + OasisRound;

        public static float OasisMargin(float r) => r + OasisRingM;

        public static float OasisFootM(float[] b, int k) => OasisMargin(OasisReach(b[k + 2], b[k + 3], b[k + 5] + OasisHeadM));

        bool OasisBiome(int c, bool[] oasis)
        {
            int b = w.Biome[c];
            return Biomes.In(oasis, b);
        }

        float[] PlaceOases()
        {
            var list = new List<float>();
            if (w.Biome == null || w.BiomeIds == null) return list.ToArray();
            var oasis = Biomes.Mask(w, Biomes.Oasis);
            if (!Biomes.Any(oasis)) return list.ToArray();
            Fallbacks.Enter("lazy/oases");
            var keep = new List<float>();
            var pools = new List<float>();
            foreach (var o in Vents())
            {
                SpringPoolsAt(o, pools);
                for (int k = 0; k < pools.Count; k += SpringStride) { keep.Add(pools[k]); keep.Add(pools[k + 1]); keep.Add(pools[k + 3]); }
            }
            ulong stream = Rng.Stream(w.Config.Seed, "oasis-pools").NextU64();
            int cells = (int)Math.Ceiling(worldM / OasisCellM);
            var tx = new float[OasisTries];
            var tz = new float[OasisTries];
            var score = new float[OasisTries];
            for (int cz = 0; cz < cells; cz++)
                for (int cx = 0; cx < cells; cx++)
                {
                    var rng = new Rng(Rng.Mix(stream ^ (ulong)(cz * cells + cx + 1) * 0x9E3779B97F4A7C15UL));
                    float chance = rng.NextFloat(), r = rng.Range(OasisMinR, OasisMaxR), depth = rng.Range(OasisMinDepthM, OasisMaxDepthM);
                    if (chance >= OasisChance) continue;
                    for (int t = 0; t < OasisTries; t++)
                    {
                        tx[t] = (cx + rng.NextFloat()) * OasisCellM; tz[t] = (cz + rng.NextFloat()) * OasisCellM;
                        score[t] = OasisBasin(tx[t], tz[t], r, oasis);
                    }
                    for (int pass = 0; pass < OasisTries; pass++)
                    {
                        int best = -1;
                        for (int t = 0; t < OasisTries; t++) if (score[t] >= OasisSinkM && (best < 0 || score[t] > score[best])) best = t;
                        if (best < 0) break;
                        score[best] = float.NegativeInfinity;
                        if (OasisAt(tx[best], tz[best], r, depth, keep, list)) break;
                    }
                }
            Fallbacks.Leave("lazy/oases", list.Count / OasisStride);
            return list.ToArray();
        }

        float OasisBasin(float x, float z, float r, bool[] oasis)
        {
            float probe = OasisMargin(r) + OasisBasinM;
            if (x - probe < 0 || z - probe < 0 || x + probe >= worldM || z + probe >= worldM) return float.NegativeInfinity;
            int c = Cell(z) * n + Cell(x);
            if (!OasisBiome(c, oasis) || w.Sea[c] || w.Water.Lake(c) >= 0) return float.NegativeInfinity;
            float centre = GroundAt(detail, cm, x, z), sum = 0f;
            for (int p = 0; p < 8; p++)
            {
                FanDir(p, 0.70710678f, out float ux, out float uz);
                float px = x + ux * OasisBasinM, pz = z + uz * OasisBasinM;
                int i = Cell(pz) * n + Cell(px);
                if (!OasisBiome(i, oasis) || w.Sea[i] || w.Water.Lake(i) >= 0) return float.NegativeInfinity;
                sum += GroundAt(detail, cm, px, pz);
            }
            return sum / 8f - centre;
        }

        bool OasisAt(float x, float z, float r, float depth, List<float> keep, List<float> list)
        {
            float probe = OasisReach(r, 0f, OasisSteadyM + OasisDipM + OasisTopM + OasisHeadM), reach = Math.Max(Math.Max(probe, OasisRiverM), r + OasisLipM);
            if (detail.DuneNear(x - reach, z - reach, x + reach, z + reach)) return false;
            float low = GroundAt(detail, cm, x, z), high = low;
            for (int ring = 0; ring < 3; ring++)
                for (int p = 0; p < 8; p++)
                {
                    FanDir(p, 0.70710678f, out float ux, out float uz);
                    float rr = ring == 0 ? r + OasisLipM : ring == 1 ? probe : OasisRiverM, px = x + ux * rr, pz = z + uz * rr;
                    if (RiverGap(px, pz, OasisRiverM - rr) <= OasisRiverM - rr) return false;
                    if (ring == 2) continue;
                    if (w.Water.Lake(Cell(pz) * n + Cell(px)) >= 0) return false;
                    float g = GroundAt(detail, cm, px, pz);
                    low = Math.Min(low, g); high = Math.Max(high, g);
                }
            if (RiverGap(x, z, OasisRiverM) <= OasisRiverM || high - low > OasisSteadyM) return false;
            float level = low - OasisDipM, top = high + OasisTopM, rout = OasisReach(r, level, top + OasisHeadM), clear = OasisMargin(rout);
            float wet = clear + 4f + cm;
            for (int gz = Math.Max(0, Cell(z - wet)); gz <= Math.Min(n - 1, Cell(z + wet)); gz++)
                for (int gx = Math.Max(0, Cell(x - wet)); gx <= Math.Min(n - 1, Cell(x + wet)); gx++)
                    if (w.Water.Lake(gz * n + gx) >= 0) return false;
            foreach (var f in edits)
                if (f.Shape != FeatureEdit.Boulder && f.Shape != FeatureEdit.Spring && x + clear >= f.MinX && x - clear <= f.MaxX && z + clear >= f.MinZ && z - clear <= f.MaxZ) return false;
            for (int k = 0; k < keep.Count; k += 3)
            {
                float dx = keep[k] - x, dz = keep[k + 1] - z, gap = keep[k + 2] + clear + OasisSiteM;
                if (dx * dx + dz * dz < gap * gap) return false;
            }
            for (int k = 0; k < list.Count; k += OasisStride)
            {
                float dx = list[k] - x, dz = list[k + 1] - z, gap = OasisMargin(OasisReach(list[k + 2], list[k + 3], list[k + 5] + OasisHeadM)) + clear + OasisGapM;
                if (dx * dx + dz * dz < gap * gap) return false;
            }
            if (UnderMesa(x, z, clear)) return false;
            if (!OasisPlaced(x, z) && !OasisHolds(x, z, r, level, depth, top, rout)) return false;
            list.Add(x); list.Add(z); list.Add(r); list.Add(level); list.Add(level - depth); list.Add(top);
            return true;
        }

        bool OasisHolds(float x, float z, float r, float level, float depth, float top, float rout)
        {
            var basin = Pool(OasisPool, 0, x, z, rout, level, level - depth - OasisHeadM, top + OasisHeadM, new[] { OasisEdit(x, z, r, level, level - depth, top + OasisHeadM) });
            return !basin.Leaks && basin.WetCount != 0 && basin.Level - basin.Floor >= OasisMinDepthM * 0.5f;
        }

        bool OasisPlaced(float x, float z)
        {
            foreach (int e in EditBins.Ids(x, z, x, z))
                if (EditBins.Edits[e].Oasis && EditBins.Edits[e].Ax == x && EditBins.Edits[e].Az == z) return true;
            return false;
        }

        public bool NearOasis(FeatureEdit e)
        {
            var b = OasisPools();
            for (int k = 0; k < b.Length; k += OasisStride)
            {
                float reach = OasisFootM(b, k);
                if (e.MinX < b[k] + reach && e.MaxX > b[k] - reach && e.MinZ < b[k + 1] + reach && e.MaxZ > b[k + 1] - reach) return true;
            }
            return false;
        }

        public FeatureEdit[] OasisEdits()
        {
            var b = OasisPools();
            var list = new FeatureEdit[b.Length / OasisStride];
            for (int k = 0, e = 0; k < b.Length; k += OasisStride, e++)
                list[e] = OasisEdit(b[k], b[k + 1], b[k + 2], b[k + 3], b[k + 4], b[k + 5] + OasisHeadM);
            return list;
        }

        public float OasisGround(FeatureEdit e, float x, float z)
        {
            var g = new DetailGround { Detail = detail };
            return Walk.Surface(g, new EditArray { Items = new[] { e } }, PoolSlopeM, x, z, e.MaxY, e.MinY);
        }

        static FeatureEdit OasisEdit(float x, float z, float r, float level, float floor, float top)
        {
            float seed = (float)((Rng.Mix(((ulong)(uint)(int)(x * 64f) << 32 | (uint)(int)(z * 64f)) ^ 0x0A515UL) >> 40) / 16777216.0);
            return Disc(FeatureEdit.Carve, x, z, top, floor, OasisReach(r, level, top) - OasisRound, OasisRound, -OasisBank, -OasisLobe, OasisLumpM, seed, -(r + OasisTag), 0);
        }

        public bool InOasis(float x, float z, float pad)
        {
            var b = OasisPools();
            for (int k = 0; k < b.Length; k += OasisStride)
            {
                float dx = x - b[k], dz = z - b[k + 1], reach = OasisFootM(b, k) + pad;
                if (dx * dx + dz * dz < reach * reach) return true;
            }
            return false;
        }

        public float OasisFoot(float x, float z)
        {
            var b = OasisPools();
            float bare = GroundAt(detail, cm, x, z);
            for (int k = 0; k < b.Length; k += OasisStride)
            {
                float dx = x - b[k], dz = z - b[k + 1], reach = OasisFootM(b, k);
                if (dx * dx + dz * dz >= reach * reach) continue;
                var e = OasisEdit(b[k], b[k + 1], b[k + 2], b[k + 3], b[k + 4], b[k + 5] + OasisHeadM);
                return e.Reach(x, bare, z, out _) ? OasisGround(e, x, z) : bare;
            }
            return bare;
        }

        public static int OasisKind(string s) => s == "palm" ? OasisPalm : s == "reeds" ? OasisReeds : s == "grass" ? OasisGrass : s == "shrub" ? OasisShrub : 0;

        public const int OasisPalm = 1, OasisReeds = 2, OasisGrass = 3, OasisShrub = 4, OasisPalmTries = 8, OasisReedClumps = 2;
        public const float OasisPalmGapM = 3f, OasisPalmRiseM = 0.1f, OasisShrubRiseM = 0.1f, OasisReedSpread = 0.3f;

        static void Aim(ref Rng rng, out float x, out float z)
        {
            x = 1f; z = 0f;
            for (int t = 0; t < 8; t++)
            {
                float a = rng.Range(-1f, 1f), b = rng.Range(-1f, 1f), l = (float)Math.Sqrt(a * a + b * b);
                if (l < 0.1f || l > 1f) continue;
                x = a / l; z = b / l;
                return;
            }
        }

        void EmitOasis(int d, int chunk, float x0, float z0, float sx, float sz, List<ObjectInstance> list, ref int ordinal)
        {
            var def = lib.Objects[d];
            var pl = def.Placement;
            int kind = OasisKind(pl.Oasis);
            var b = OasisPools();
            var palms = new List<float>();
            for (int k = 0, idx = 0; k < b.Length; k += OasisStride, idx++)
            {
                float ox = b[k], oz = b[k + 1], r = b[k + 2], level = b[k + 3], top = b[k + 5] + OasisHeadM;
                float outer = OasisFootM(b, k) + 4f;
                if (ox + outer < x0 || ox - outer >= x0 + sx || oz + outer < z0 || oz - outer >= z0 + sz) continue;
                var e = OasisEdit(ox, oz, r, level, b[k + 4], top);
                var rng = new Rng(Rng.Mix(oasisStream ^ (ulong)(idx + 1) * 0x9E3779B97F4A7C15UL ^ key[d]));
                float lo, hi, inner, far;
                int count, tries = 1;
                if (kind == OasisPalm) { count = 5 + (int)(rng.NextU32() % 5u); tries = OasisPalmTries; inner = r + 1.5f; far = r + 0.8f * OasisRingM; lo = level + OasisPalmRiseM; hi = float.MaxValue; }
                else if (kind == OasisReeds) { count = (int)(0.8f * r); inner = r - 2f; far = r + 2f; lo = level - 0.35f; hi = level + 0.2f; }
                else if (kind == OasisGrass) { count = (int)(1.5f * r); inner = r - 0.5f; far = r + 4f; lo = level + 0.05f; hi = level + 0.6f; }
                else { count = 2 + (int)(rng.NextU32() % 4u); tries = 3; inner = r + 4f; far = r + OasisRingM + 3f; lo = level + OasisShrubRiseM; hi = float.MaxValue; }
                palms.Clear();
                float ax = 0f, az = 0f;
                for (int m = 0; m < count; m++)
                {
                    if (kind == OasisReeds && m % Math.Max(1, (count + OasisReedClumps - 1) / OasisReedClumps) == 0) Aim(ref rng, out ax, out az);
                    for (int t = 0; t < tries; t++)
                    {
                        float ux = rng.Range(-1f, 1f), uz = rng.Range(-1f, 1f), at = rng.NextFloat(), grow = rng.NextFloat(), qa = rng.Range(-1f, 1f), qb = rng.Range(-1f, 1f);
                        int variant = (int)(rng.NextU32() % (uint)def.Variants);
                        float ul = (float)Math.Sqrt(ux * ux + uz * uz);
                        if (ul < 0.1f || ul > 1f) continue;
                        if (kind == OasisReeds)
                        {
                            ux = ax + OasisReedSpread * ux; uz = az + OasisReedSpread * uz;
                            ul = (float)Math.Sqrt(ux * ux + uz * uz);
                        }
                        float rr = inner + (far - inner) * at, px = ox + ux / ul * rr, pz = oz + uz / ul * rr;
                        float y = OasisGround(e, px, pz);
                        if (y < lo || y > hi) continue;
                        int biome = BiomeBorder.At(w, px, pz);
                        if (pl.Biomes.Count > 0 && (biome < 0 || !pl.Biomes.Contains(w.BiomeIds[biome]))) continue;
                        if (kind == OasisPalm)
                        {
                            bool close = false;
                            for (int j = 0; j < palms.Count && !close; j += 2)
                            {
                                float dx = palms[j] - px, dz = palms[j + 1] - pz;
                                close = dx * dx + dz * dz < OasisPalmGapM * OasisPalmGapM;
                            }
                            if (close) continue;
                            palms.Add(px); palms.Add(pz);
                        }
                        float size = pl.SizeMinM + (pl.SizeMaxM - pl.SizeMinM) * grow;
                        if (RoadBarred(d, false) && OnRoad(px, pz, footprint[d] * size)) continue;
                        if (Array.Exists(builder.Plans(), p => ByTownWall(p, px, pz, footprint[d] * size))) continue;
                        if (px >= x0 && pz >= z0 && px < x0 + sx && pz < z0 + sz)
                        {
                            var o = new ObjectInstance { Def = d, Variant = variant, X = px, Y = y - pl.Sink * size, Z = pz, Size = size };
                            Yaw(qa, qb, false, ref o);
                            o.Id = ObjectIds.Make(chunk, lib.Objects[d].Key, ordinal++);
                            list.Add(o);
                        }
                        break;
                    }
                }
            }
        }
    }
}
