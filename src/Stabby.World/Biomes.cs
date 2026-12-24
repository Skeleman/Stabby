using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class BiomeDef
    {
        public string Id;
        public string Name;
        public float TempMinC, TempMaxC;
        public float PrecipMinMm, PrecipMaxMm;
        public uint Color;
        public float HeightMinM = float.NaN, HeightMaxM = float.NaN;
        public float WaterWithinM = float.NaN, WaterRiseM = float.NaN, CoastWithinM = float.NaN;

        public int ReliefKind = Relief.Plain;
        public List<string> Tags = new List<string>();

        public List<BiomeVariant> Variants = new List<BiomeVariant>();

        public bool Conditional => !float.IsNaN(HeightMinM) || !float.IsNaN(HeightMaxM) || !float.IsNaN(WaterWithinM) || !float.IsNaN(CoastWithinM);
    }

    public sealed class BiomeVariant
    {
        public string Id;
        public string Name;
        public float Weight, Wet, Slope, High, Fertile, Soil, Flood;
        public float[] Rock;
        public int ReliefKind = -1;
    }

    public static class Biomes
    {
        public const int MaxVariants = 4;
        public const string SandstoneSheet = "sandstone-sheet", GraniteStock = "granite-stock", ShaleBasin = "shale-basin";
        public const string Mesa = "mesa", SlotCanyon = "slot-canyon", Volcano = "volcano", Oasis = "oasis", Hoodoo = "hoodoo", Tor = "tor", Cenote = "cenote", DuneField = "dune-field", BogPool = "bog-pool";
        public static readonly string[] TagNames = { SandstoneSheet, GraniteStock, ShaleBasin, Mesa, SlotCanyon, Volcano, Oasis, Hoodoo, Tor, Cenote, DuneField, BogPool };

        public static bool Has(BiomeDef d, string tag) => d != null && d.Tags.Contains(tag);

        public static bool Has(IReadOnlyList<BiomeDef> defs, string id, string tag)
        {
            int d = defs == null ? -1 : IndexOf(defs, id);
            return d >= 0 && Has(defs[d], tag);
        }

        public static BiomeDef Def(GeneratedWorld w, int b)
        {
            if (w.Biomes == null) throw new InvalidOperationException("world has biome ids but no biome definitions");
            int d = IndexOf(w.Biomes, w.BiomeIds[b]);
            return d < 0 ? null : w.Biomes[d];
        }

        public static bool[] Mask(GeneratedWorld w, string tag)
        {
            var mask = new bool[w.BiomeIds == null ? 0 : w.BiomeIds.Length];
            for (int b = 0; b < mask.Length; b++) mask[b] = Has(Def(w, b), tag);
            return mask;
        }

        public static bool Any(bool[] mask) => Array.IndexOf(mask, true) >= 0;

        public static bool In(bool[] mask, int b) => b >= 0 && b < mask.Length && mask[b];
        public const float VariantWavelengthM = 900f, VariantSlopeSpread = 0.05f, VariantFertileSpread = 0.05f, VariantSoilSpreadM = 0.1f;

        public static int[] Classify(WorldConfig c, IReadOnlyList<BiomeDef> defs, ClimateField climate, float[] height, bool[] sea, Hydrology hy, bool[] water)
        {
            int count = climate.TemperatureC.Length;
            bool needWater = false, needCoast = false;
            foreach (var d in defs) { needWater |= !float.IsNaN(d.WaterWithinM); needCoast |= !float.IsNaN(d.CoastWithinM); }
            float[] toWater = null, toCoast = null, waterLevel = null;
            if (needWater)
            {
                var src = new bool[count];
                for (int i = 0; i < count; i++) src[i] = hy.IsRiver[i] || hy.LakeId[i] >= 0;
                waterLevel = (float[])hy.WaterSurface.Clone();
                toWater = Distance(c.Size, src, c.CellMeters, waterLevel);
            }
            if (needCoast) toCoast = Distance(c.Size, sea, c.CellMeters);
            var result = new int[count];
            for (int i = 0; i < count; i++)
            {
                if (water[i]) { result[i] = -1; continue; }
                float inf = float.PositiveInfinity;
                int best = Pick(defs, climate.TemperatureC[i], climate.PrecipitationMm[i], height[i], toWater == null ? inf : toWater[i], waterLevel == null ? inf : height[i] - waterLevel[i], toCoast == null ? inf : toCoast[i]);
                result[i] = Math.Max(0, best);
            }
            return result;
        }

        public static int Pick(IReadOnlyList<BiomeDef> defs, float t, float p, float height, float toWater, float waterRise, float toCoast)
        {
            int best = -1; float bestScore = float.MinValue;
            for (int b = 0; b < defs.Count; b++)
            {
                var d = defs[b];
                if (!d.Conditional) continue;
                if (!float.IsNaN(d.HeightMinM) && height < d.HeightMinM) continue;
                if (!float.IsNaN(d.HeightMaxM) && height > d.HeightMaxM) continue;
                if (!float.IsNaN(d.WaterWithinM) && toWater > d.WaterWithinM) continue;
                if (!float.IsNaN(d.WaterRiseM) && waterRise > d.WaterRiseM) continue;
                if (!float.IsNaN(d.CoastWithinM) && toCoast > d.CoastWithinM) continue;
                float score = Score(d, t, p);
                if (score >= 0 && score > bestScore) { bestScore = score; best = b; }
            }
            if (best < 0)
                for (int b = 0; b < defs.Count; b++)
                {
                    if (defs[b].Conditional) continue;
                    float score = Score(defs[b], t, p);
                    if (score > bestScore) { bestScore = score; best = b; }
                }
            return best;
        }

        static float Score(BiomeDef d, float t, float p)
        {
            float st = Math.Min(t - d.TempMinC, d.TempMaxC - t) / (d.TempMaxC - d.TempMinC);
            float sp = Math.Min(p - d.PrecipMinMm, d.PrecipMaxMm - p) / (d.PrecipMaxMm - d.PrecipMinMm);
            return Math.Min(st, sp);
        }

        public static float[] Distance(int n, bool[] source, float cellMeters, float[] carry = null)
        {
            const float Diag = 1.41421356f;
            var d = new float[n * n];
            for (int i = 0; i < d.Length; i++) d[i] = source[i] ? 0 : float.MaxValue;
            void Relax(int i, int j, float step)
            {
                float v = d[j] + step;
                if (v >= d[i]) return;
                d[i] = v;
                if (carry != null) carry[i] = carry[j];
            }
            for (int y = 0; y < n; y++)
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x;
                    if (x > 0) Relax(i, i - 1, 1);
                    if (y > 0)
                    {
                        Relax(i, i - n, 1);
                        if (x > 0) Relax(i, i - n - 1, Diag);
                        if (x < n - 1) Relax(i, i - n + 1, Diag);
                    }
                }
            for (int y = n - 1; y >= 0; y--)
                for (int x = n - 1; x >= 0; x--)
                {
                    int i = y * n + x;
                    if (x < n - 1) Relax(i, i + 1, 1);
                    if (y < n - 1)
                    {
                        Relax(i, i + n, 1);
                        if (x < n - 1) Relax(i, i + n + 1, Diag);
                        if (x > 0) Relax(i, i + n - 1, Diag);
                    }
                }
            for (int i = 0; i < d.Length; i++) d[i] = d[i] == float.MaxValue ? float.MaxValue : d[i] * cellMeters;
            return d;
        }

        public const float RegionCore = 0.6f;

        public static void ApplyRegions(WorldConfig c, IReadOnlyList<BiomeDef> defs, WorldSketch s, bool[] water, int[] biome)
        {
            int n = c.Size;
            uint seed = Rng.Stream(c.Seed, "region-edge").NextU32();
            foreach (var r in s.Regions)
            {
                int id = IndexOf(defs, r.Biome);
                if (id < 0) continue;
                int x0 = Math.Max(0, (int)(r.X - r.Radius)), x1 = Math.Min(n - 1, (int)(r.X + r.Radius) + 1);
                int y0 = Math.Max(0, (int)(r.Y - r.Radius)), y1 = Math.Min(n - 1, (int)(r.Y + r.Radius) + 1);
                for (int y = y0; y <= y1; y++)
                    for (int x = x0; x <= x1; x++)
                    {
                        int i = y * n + x;
                        if (water[i]) continue;
                        float dx = x - r.X, dy = y - r.Y;
                        float d = (float)Math.Sqrt(dx * dx + dy * dy) / r.Radius;
                        float edge = 0.8f + 0.2f * Noise.Fbm(seed, x * 12f / n, y * 12f / n, 3);
                        if (d < Math.Max(RegionCore, edge)) biome[i] = id;
                    }
            }
        }

        public static byte[] Variants(WorldConfig c, IReadOnlyList<BiomeDef> defs, ClimateField climate, float[] height, int[] biome, GeoFields geo = null)
        {
            int n = c.Size, nb = defs.Count;
            var variant = new byte[n * n];
            var seeds = new uint[nb * MaxVariants];
            var rng = Rng.Stream(c.Seed, "biome-variant");
            for (int k = 0; k < seeds.Length; k++) seeds[k] = rng.NextU32();
            var sum = new double[nb];
            var sq = new double[nb];
            var cnt = new int[nb];
            var fsum = new double[nb];
            var fsq = new double[nb];
            var ssum = new double[nb];
            var ssq = new double[nb];
            var gsum = new double[nb];
            var gsq = new double[nb];
            float cm = c.CellMeters, f = cm / VariantWavelengthM;
            int step = c.ReferenceStride;
            float Grade(int x, int y)
            {
                float gx = (height[y * n + Math.Min(x + step, n - 1)] - height[y * n + Math.Max(x - step, 0)]) / (2 * step * cm);
                float gz = (height[Math.Min(y + step, n - 1) * n + x] - height[Math.Max(y - step, 0) * n + x]) / (2 * step * cm);
                return (float)Math.Sqrt(gx * gx + gz * gz);
            }
            for (int i = 0; i < biome.Length; i++)
            {
                int b = biome[i];
                if (b < 0 || defs[b].Variants.Count < 2) continue;
                sum[b] += height[i]; sq[b] += (double)height[i] * height[i]; cnt[b]++;
                float g = Grade(i % n, i / n);
                gsum[b] += g; gsq[b] += (double)g * g;
                if (geo == null) continue;
                fsum[b] += geo.Fertility[i]; fsq[b] += (double)geo.Fertility[i] * geo.Fertility[i];
                ssum[b] += geo.SoilM[i]; ssq[b] += (double)geo.SoilM[i] * geo.SoilM[i];
            }
            var mean = new float[nb];
            var spread = new float[nb];
            var fmean = new float[nb];
            var fspread = new float[nb];
            var smean = new float[nb];
            var sspread = new float[nb];
            var gmean = new float[nb];
            var gspread = new float[nb];
            for (int b = 0; b < nb; b++)
            {
                if (cnt[b] == 0) continue;
                Spread(sum[b], sq[b], cnt[b], 20f, out mean[b], out spread[b]);
                Spread(gsum[b], gsq[b], cnt[b], VariantSlopeSpread, out gmean[b], out gspread[b]);
                Spread(fsum[b], fsq[b], cnt[b], VariantFertileSpread, out fmean[b], out fspread[b]);
                Spread(ssum[b], ssq[b], cnt[b], VariantSoilSpreadM, out smean[b], out sspread[b]);
            }
            var kind = new int[nb * MaxVariants];
            for (int b = 0; b < nb; b++)
                for (int v = 0; v < defs[b].Variants.Count && v < MaxVariants; v++)
                    kind[b * MaxVariants + v] = Relief.KindOf(defs[b], v);
            Workers.For(0, n, y =>
            {
                Span<float> score = stackalloc float[MaxVariants];
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x, b = biome[i];
                    if (b < 0) continue;
                    var vs = defs[b].Variants;
                    if (vs.Count < 2) continue;
                    var d = defs[b];
                    float wet = 2f * Clamp((climate.PrecipitationMm[i] - d.PrecipMinMm) / (d.PrecipMaxMm - d.PrecipMinMm)) - 1f;
                    float slope = Clamp(0.5f + 0.5f * (Grade(x, y) - gmean[b]) / gspread[b]);
                    float high = Math.Max(-1f, Math.Min(1f, (height[i] - mean[b]) / spread[b]));
                    float fertile = 0f, soil = 0f, flood = 0f;
                    int rock = 0;
                    if (geo != null)
                    {
                        fertile = Math.Max(-1f, Math.Min(1f, (geo.Fertility[i] - fmean[b]) / fspread[b]));
                        soil = Math.Max(-1f, Math.Min(1f, (geo.SoilM[i] - smean[b]) / sspread[b]));
                        flood = geo.Flood(i);
                        rock = geo.Rock[i];
                    }
                    int best = 0;
                    float top = float.MinValue;
                    for (int v = 0; v < vs.Count; v++)
                    {
                        var e = vs[v];
                        score[v] = Noise.Fbm(seeds[b * MaxVariants + v], x * f, y * f, 5) + e.Weight + e.Wet * wet + e.Slope * slope + e.High * high;
                        if (score[v] > top) { top = score[v]; best = v; }
                    }
                    if (geo != null)
                    {
                        int k = kind[b * MaxVariants + best];
                        top = float.MinValue;
                        for (int v = 0; v < vs.Count; v++)
                        {
                            if (kind[b * MaxVariants + v] != k) continue;
                            var e = vs[v];
                            float s = score[v] + e.Fertile * fertile + e.Soil * soil + e.Flood * flood + (e.Rock == null ? 0f : e.Rock[rock]);
                            if (s > top) { top = s; best = v; }
                        }
                    }
                    variant[i] = (byte)best;
                }
            });
            return variant;
        }

        static float Clamp(float v) => v < 0f ? 0f : v > 1f ? 1f : v;

        static void Spread(double sum, double sq, int count, float floor, out float mean, out float spread)
        {
            double m = sum / count;
            mean = (float)m;
            spread = Math.Max(floor, 2f * (float)Math.Sqrt(Math.Max(0, sq / count - m * m)));
        }

        public static string[] ZoneIds(string[] biomeIds, IReadOnlyList<BiomeDef> defs)
        {
            int nb = biomeIds == null ? 0 : biomeIds.Length;
            var z = new string[nb * MaxVariants];
            for (int b = 0; b < nb; b++)
            {
                int d = defs == null ? -1 : IndexOf(defs, biomeIds[b]);
                var vs = d < 0 ? null : defs[d].Variants;
                for (int v = 0; v < MaxVariants; v++)
                    z[b * MaxVariants + v] = vs != null && v < vs.Count ? biomeIds[b] + "/" + vs[v].Id : biomeIds[b];
            }
            return z;
        }

        public static string BiomeOf(string zone)
        {
            int k = zone.IndexOf('/');
            return k < 0 ? zone : zone.Substring(0, k);
        }

        public static float[] ZoneTable(string[] zones, Func<string, float> lookup, float none)
        {
            var t = new float[zones.Length];
            for (int z = 0; z < zones.Length; z++)
            {
                float v = lookup(zones[z]);
                if (float.IsNaN(v)) v = lookup(BiomeOf(zones[z]));
                t[z] = float.IsNaN(v) ? none : v;
            }
            return t;
        }

        public static int IndexOf(IReadOnlyList<BiomeDef> defs, string id)
        {
            for (int b = 0; b < defs.Count; b++) if (defs[b].Id == id) return b;
            return -1;
        }

        public static List<string> Validate(IReadOnlyList<BiomeDef> defs)
        {
            var errors = new List<string>();
            var ids = new HashSet<string>();
            foreach (var d in defs)
            {
                if (string.IsNullOrEmpty(d.Id)) errors.Add("biome without id");
                else if (!ids.Add(d.Id)) errors.Add("duplicate biome id " + d.Id);
                if (d.TempMaxC <= d.TempMinC) errors.Add(d.Id + ": tempMaxC must exceed tempMinC");
                if (d.PrecipMaxMm <= d.PrecipMinMm) errors.Add(d.Id + ": precipMaxMm must exceed precipMinMm");
                if (d.PrecipMinMm < 0) errors.Add(d.Id + ": precipMinMm below 0");
                if (d.HeightMaxM <= d.HeightMinM) errors.Add(d.Id + ": heightMaxM must exceed heightMinM");
                if (d.WaterWithinM <= 0) errors.Add(d.Id + ": waterWithinM must be above 0");
                if (d.WaterRiseM <= 0) errors.Add(d.Id + ": waterRiseM must be above 0");
                if (!float.IsNaN(d.WaterRiseM) && float.IsNaN(d.WaterWithinM)) errors.Add(d.Id + ": waterRiseM needs waterWithinM");
                if (d.CoastWithinM <= 0) errors.Add(d.Id + ": coastWithinM must be above 0");
                if (d.Variants.Count > MaxVariants) errors.Add(d.Id + ": more than " + MaxVariants + " variants");
                if (d.Variants.Count == 1) errors.Add(d.Id + ": a single variant changes nothing");
                if (d.ReliefKind < 0 || d.ReliefKind >= Relief.Kinds) errors.Add(d.Id + ": relief must be one of " + string.Join(", ", Relief.Names));
                var tags = new HashSet<string>();
                foreach (var t in d.Tags)
                    if (Array.IndexOf(TagNames, t) < 0 || !tags.Add(t)) errors.Add(d.Id + ": tag '" + t + "' is unknown or repeated; tags are " + string.Join(", ", TagNames));
                var vids = new HashSet<string>();
                foreach (var v in d.Variants)
                {
                    if (string.IsNullOrEmpty(v.Id) || !vids.Add(v.Id)) errors.Add(d.Id + ": variant without id or duplicate " + v.Id);
                    if (v.ReliefKind < -1 || v.ReliefKind >= Relief.Kinds) errors.Add(d.Id + "/" + v.Id + ": relief must be one of " + string.Join(", ", Relief.Names));
                }
            }
            return errors;
        }
    }
}
