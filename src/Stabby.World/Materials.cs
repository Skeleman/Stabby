using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class StratumDef
    {
        public string Id;
        public string Name;
        public uint Color;
        public float ThicknessM;
        public float Hardness;
        public string Rock;
    }

    public sealed class RockSurface
    {
        public float GrainAmp;
        public float BumpAmp, BumpWavelengthM;
        public float BedSpacingM, BedDepthM;
        public float JointSpacingM, JointDepthM;
        public float Parallax;
        public float Roughness = float.NaN;
    }

    public sealed class CoatDef
    {
        public string Id, Material;
        public List<string> Biomes = new List<string>();
        public float BumpAmp;
        public float GrainAmp;
        public float FeatureAmp, FeatureWavelengthM;
        public float Parallax, AlbedoVar, Roughness = float.NaN;
    }

    public sealed class StuccoDef
    {
        public string Id;
        public float StainAmp, GrainAmp;
    }

    public sealed class BiomeTone
    {
        public string Biome;
        public uint Tone;
        public float Mottle;
        public string Coat;
    }

    public sealed class GroundLayer
    {
        public string Material;
        public float[] Slope, AboveWaterM, Forest, AltitudeM, Rest;
        public float[][] Ramps => new[] { Slope, AboveWaterM, Forest, AltitudeM };
        public static readonly string[] RampNames = { "slope", "aboveWaterM", "forest", "altitudeM" };
    }

    public sealed class GroundList
    {
        public string Biome;
        public List<GroundLayer> Layers = new List<GroundLayer>();
    }

    public sealed class SinterDef
    {
        public uint White = 0xd6cfbf, Ochre = 0xc99a4a, Orange = 0xc4642a;
        public float Roughness = 0.55f;
    }

    public sealed class MudDef
    {
        public uint Surface = 0x6c675d, Clay = 0xa49a84, Grey = 0x8c897f;
        public float Roughness = 0.3f;
    }

    public sealed class PeatDef
    {
        public uint Wet = 0x2a2016, Dark = 0x17110b, Fibre = 0x5a4630;
        public float Roughness = 0.25f;
    }

    public sealed class WallDef
    {
        public uint Vein = 0xd8d2c2, Ore = 0x7a4a2c, Crust = 0xd9d0b8;
        public float VeinWidthM = 0.12f, SeepDark = 0.45f, CrackDepth = 0.6f;
    }

    public sealed class SurfaceVariant
    {
        public static readonly string[] Uses = { "cut" }, Patterns = { "none", "hewn" };
        public const int Cut = 0, Max = 15;
        public const float MaxTint = 0.15f, MaxRoughness = 0.3f;
        public string Id, Pattern = "none";
        public float Normal, Relief = 1, Roughness;
        public float[] Tint = { 1, 1, 1 };

        public int PatternIndex => Array.IndexOf(Patterns, Pattern);
    }

    public sealed class LookDef
    {
        public float NoiseContrast = 0.12f, AlbedoVar = 0.08f, DetailWavelengthM = 0.35f, DetailLacunarity = 2.7f, DetailGain = 0.55f;
        public int DetailOctaves = 5;
        public float Saturation = 0.65f, Roughness = 0.85f, Specular = 0.04f, RoughnessVar;

        public void Fill(CoatDef c)
        {
            if (float.IsNaN(c.GrainAmp)) c.GrainAmp = NoiseContrast;
            if (float.IsNaN(c.AlbedoVar)) c.AlbedoVar = AlbedoVar;
            if (float.IsNaN(c.Roughness)) c.Roughness = Roughness;
        }
    }

    public sealed class SurfaceDetail
    {
        public static readonly string[] CoatKinds = { "grass", "soil", "sand", "snow" };
        public static readonly string[] StuccoKinds = { "plaster", "adobe" };
        public const int Grass = 0, Soil = 1, Sand = 2, Snow = 3;

        public float FadePixels, ParallaxFootprintM, WindDeg;
        public float StrataWobbleM, StrataWobbleWavelengthM;
        public float CoatPatchAmp, CoatPatchWavelengthM;
        public RockSurface Rock = new RockSurface();
        public CoatDef[] Coats = new CoatDef[CoatKinds.Length];
        public StuccoDef[] Stucco = new StuccoDef[StuccoKinds.Length];
        public List<BiomeTone> Tones = new List<BiomeTone>();
        public List<GroundList> Ground = new List<GroundList>();
        public List<GroundLayer> Bed = new List<GroundLayer>();
        public string ShoreMaterial, ShoreGravel, NeedleLitter, LeafLitter;
        public string FreshLava, OldLava, AshGround, ScoriaGround;
        public float[] EruptedSlope = { 0.1f, 0.5f };
        public float ShoreAboveWaterM = 2.2f, LitterCue = 0.45f;

        public GroundList GroundOf(string biomeId)
        {
            foreach (var g in Ground)
                if (g.Biome == biomeId) return g;
            return null;
        }

        public BiomeTone ToneOf(string biomeId)
        {
            foreach (var t in Tones)
                if (t.Biome == biomeId) return t;
            return null;
        }

        public byte[] ZoneTones(string[] zones)
        {
            var pm = new byte[zones.Length * 4];
            for (int b = 0; b < zones.Length; b++)
            {
                var t = ToneOf(zones[b]) ?? ToneOf(Biomes.BiomeOf(zones[b]));
                if (t == null) continue;
                float m = Math.Max(0f, Math.Min(1f, t.Mottle));
                pm[b * 4] = (byte)Math.Round(((t.Tone >> 16) & 255) * m);
                pm[b * 4 + 1] = (byte)Math.Round(((t.Tone >> 8) & 255) * m);
                pm[b * 4 + 2] = (byte)Math.Round((t.Tone & 255) * m);
                pm[b * 4 + 3] = (byte)Math.Round(255 * m);
            }
            return pm;
        }

        public int CoatOf(string biomeId)
        {
            for (int k = 0; k < Coats.Length; k++)
                if (Coats[k] != null && Coats[k].Biomes.Contains(biomeId)) return k;
            return -1;
        }

        public int[] CoatKindOfZones(GeneratedWorld w)
        {
            var zones = w.Zones;
            var kind = new int[zones.Length];
            for (int b = 0; b < kind.Length; b++) { kind[b] = CoatOf(zones[b]); if (kind[b] < 0) kind[b] = CoatOf(Biomes.BiomeOf(zones[b])); if (kind[b] < 0) kind[b] = Soil; }
            return kind;
        }

        public byte[] CoatGround(MaterialLibrary lib)
        {
            var table = lib.GroundTable();
            var ids = new byte[CoatKinds.Length];
            for (int k = 0; k < ids.Length; k++) ids[k] = (byte)table.IndexOf(lib.Find(Coats[k]?.Material ?? ""));
            return ids;
        }

        const int StackLandCells = 48;

        static void StackGround(GeneratedWorld w, FeatureEdit[] edits, byte[] ids)
        {
            var lib = w.Materials;
            if (edits == null || w.Biome == null || lib?.Surface == null) return;
            var kind = lib.Surface.CoatKindOfZones(w);
            var coat = lib.Surface.CoatGround(lib);
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            foreach (var e in edits)
            {
                if (e.Shape != FeatureEdit.SeaStack) continue;
                int cx = (int)(0.5f * (e.Ax + e.Bx) / cm), cz = (int)(0.5f * (e.Az + e.Bz) / cm), k = -1;
                for (int r = 1; r <= StackLandCells && k < 0; r++)
                    for (int dz = -r; dz <= r && k < 0; dz++)
                        for (int dx = -r; dx <= r; dx++)
                        {
                            if (Math.Max(Math.Abs(dx), Math.Abs(dz)) != r) continue;
                            int x = cx + dx, z = cz + dz;
                            if (x < 0 || z < 0 || x >= n || z >= n) continue;
                            int i = z * n + x;
                            if (w.Sea[i] || w.Biome[i] < 0) continue;
                            k = kind[BiomeBorder.CellZone(w, i)];
                            if (k == Sand) k = 1;
                            break;
                        }
                if (k < 0) k = 1;
                float reach = FeatureEdit.StackReach(e.D), ex = e.Bx - e.Ax, ez = e.Bz - e.Az, ll = ex * ex + ez * ez;
                int x0 = Math.Max(0, (int)Math.Floor((Math.Min(e.Ax, e.Bx) - reach) / cm)), x1 = Math.Min(n - 1, (int)Math.Ceiling((Math.Max(e.Ax, e.Bx) + reach) / cm));
                int z0 = Math.Max(0, (int)Math.Floor((Math.Min(e.Az, e.Bz) - reach) / cm)), z1 = Math.Min(n - 1, (int)Math.Ceiling((Math.Max(e.Az, e.Bz) + reach) / cm));
                for (int z = z0; z <= z1; z++)
                    for (int x = x0; x <= x1; x++)
                    {
                        float qx = x * cm - e.Ax, qz = z * cm - e.Az, t = ll > 0f ? Math.Max(0f, Math.Min(1f, (qx * ex + qz * ez) / ll)) : 0f;
                        qx -= t * ex; qz -= t * ez;
                        if (qx * qx + qz * qz > (reach + 1.5f * cm) * (reach + 1.5f * cm)) continue;
                        int i = z * n + x;
                        if (!w.Sea[i]) continue;
                        ids[i] = coat[k];
                    }
            }
        }

        public static byte[] ForestWeights(GeneratedWorld w, ObjectLibrary objects, IReadOnlyList<BiomeDef> defs, int stride = 1)
        {
            var zones = w.Zones;
            int n = w.Config.Size, m = NodeLayout.Across(n, stride), biomes = zones.Length;
            var px = new byte[m * m * 4];
            if (objects == null || w.Biome == null || biomes == 0) return px;
            var trees = new List<ObjectDef>();
            var leaf = new List<bool>();
            var crown = new List<float>();
            foreach (var d in objects.Objects)
                foreach (var p in d.Parts)
                    if (p.Shape == ObjectPart.Broadleaf || p.Shape == ObjectPart.Conifer) { trees.Add(d); leaf.Add(p.Shape == ObjectPart.Broadleaf); crown.Add(p.Form.Spread); break; }
            var reach = new float[trees.Count * biomes];
            for (int t = 0; t < trees.Count; t++)
            {
                var pl = trees[t].Placement;
                float a = pl.SizeMinM * crown[t], b = pl.SizeMaxM * crown[t], spread = (float)Math.PI * 0.25f * (a * a + a * b + b * b) / 3f;
                for (int k = 0; k < biomes; k++)
                    reach[t * biomes + k] = pl.PerHectare * pl.ScaleIn(zones[k]) * pl.FarShare * spread / 10000f;
            }
            var wets = new float[biomes];
            for (int k = 0; k < biomes; k++)
                foreach (var bd in defs)
                    if (bd.Id == w.BiomeIds[k / Biomes.MaxVariants])
                    {
                        float rain = 0.5f * (bd.PrecipMinMm + bd.PrecipMaxMm), temp = 0.5f * (bd.TempMinC + bd.TempMaxC);
                        wets[k] = Saturate((rain - 900f) / 1700f) * Saturate((temp + 2f) / 6f) * Saturate((26f - temp) / 6f);
                    }
            float cm = w.Config.CellMeters;
            void Row(int y, float[] raw, int at)
            {
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x, k = BiomeBorder.CellZone(w, i), o = (at + x) * 3;
                    if (w.Sea[i] || k < 0) continue;
                    float gx = (w.Height[y * n + Math.Min(x + 1, n - 1)] - w.Height[y * n + Math.Max(x - 1, 0)]) / (2 * cm);
                    float gz = (w.Height[Math.Min(y + 1, n - 1) * n + x] - w.Height[Math.Max(y - 1, 0) * n + x]) / (2 * cm);
                    float slope = (float)Math.Sqrt(gx * gx + gz * gz), settled = EruptionLayers.Settled(w, x * cm, y * cm), broad = 0, needle = 0;
                    for (int t = 0; t < trees.Count; t++)
                    {
                        float r = reach[t * biomes + k];
                        if (r <= 0 || trees[t].Placement.Stand is PlantStand s && ClimateField.TemperatureAt(w.Config, w.Height[i]) < s.ColdestC) continue;
                        r *= Saturate((trees[t].Placement.SlopeMax * 1.2f - slope) / (trees[t].Placement.SlopeMax * 0.6f));
                        r *= trees[t].Placement.RootsIn(settled);
                        if (leaf[t]) broad += r; else needle += r;
                    }
                    float cover = 1f - (float)FMath.Exp(-(broad + needle));
                    float sum = Math.Max(broad + needle, 1e-6f);
                    raw[o] = cover * broad / sum;
                    raw[o + 1] = cover * needle / sum;
                    raw[o + 2] = wets[k];
                }
            }
            const int band = 64;
            Workers.For(0, (n + band - 1) / band, () => new float[(band + 2) * n * 3], (b, _, raw) =>
            {
                int y0 = b * band, y1 = Math.Min(n, y0 + band), r0 = Math.Max(y0 - 1, 0), r1 = Math.Min(y1 + 1, n);
                Array.Clear(raw, 0, (r1 - r0) * n * 3);
                for (int y = r0; y < r1; y++) Row(y, raw, (y - r0) * n);
                for (int v = (y0 + stride - 1) / stride; v * stride < y1; v++)
                    for (int u = 0; u < m; u++)
                    {
                        int i = v * m + u, x = u * stride, y = v * stride;
                        for (int c = 0; c < 3; c++)
                        {
                            float s = 0, wsum = 0;
                            for (int dy = -1; dy <= 1; dy++)
                                for (int dx = -1; dx <= 1; dx++)
                                {
                                    int xx = Math.Min(Math.Max(x + dx, 0), n - 1), yy = Math.Min(Math.Max(y + dy, 0), n - 1);
                                    float wt = (dx == 0 ? 2 : 1) * (dy == 0 ? 2 : 1);
                                    s += raw[((yy - r0) * n + xx) * 3 + c] * wt; wsum += wt;
                                }
                            px[i * 4 + c] = (byte)Math.Round(Saturate(s / wsum) * 255f);
                        }
                    }
                return raw;
            }, _ => { });
            return px;
        }

        public const byte NoGround = 255;
        public const float AshHold = 0.04f, SettledSoil = 0.5f, ShoreJitterM = 0.6f, TidalJitter = 0.4f;
        public const int MaxGround = 64, GroundWarpFlag = 64, ShoreMixFlag = 128, ShoreMixCells = 3;
        public const float GroundWarpM = 40f;
        const float RestEdge = 0.03f;

        public static byte[] GroundIndices(GeneratedWorld w)
        {
            int n = w.Config.Size, cells = w.Height.Length;
            var g = new byte[cells];
            for (int i = 0; i < cells; i++) g[i] = NoGround;
            var lib = w.Materials;
            if (lib?.Surface == null || w.Biome == null || w.BiomeIds == null) return g;
            var table = lib.GroundTable();
            var rules = new GroundLayer[w.BiomeIds.Length][];
            var ids = new byte[w.BiomeIds.Length][];
            for (int b = 0; b < rules.Length; b++)
            {
                var list = lib.Surface.GroundOf(w.BiomeIds[b]);
                if (list == null) continue;
                rules[b] = list.Layers.ToArray();
                ids[b] = Ids(rules[b]);
            }
            var bed = lib.Surface.Bed.ToArray();
            var bedIds = Ids(bed);
            var shape = TerrainDetail.WaterShape(w);

            byte[] Ids(GroundLayer[] rs) => Array.ConvertAll(rs, l => (byte)table.IndexOf(lib.Find(l.Material)));

            var forest = ForestWeights(w, w.Objects, w.Biomes);
            var level = WaterQuery.LevelGrid(w);
            var beach = WaterQuery.BeachGrid(w);
            var s = lib.Surface;
            var kind = s.CoatKindOfZones(w);
            var coat = s.CoatGround(lib);
            int needle = table.IndexOf(lib.Find(s.NeedleLitter ?? "")), leaf = table.IndexOf(lib.Find(s.LeafLitter ?? "")), shore = table.IndexOf(lib.Find(s.ShoreMaterial ?? "")), gravel = table.IndexOf(lib.Find(s.ShoreGravel ?? ""));
            int lava = table.IndexOf(lib.Find(s.FreshLava ?? "")), oldLava = table.IndexOf(lib.Find(s.OldLava ?? "")), ash = table.IndexOf(lib.Find(s.AshGround ?? "")), scoria = table.IndexOf(lib.Find(s.ScoriaGround ?? ""));
            uint salt = (uint)Rng.Stream(w.Config.Seed, "ground").NextU64();
            float cm = w.Config.CellMeters;
            Workers.For(0, n, y =>
            {
                var q = new float[4];
                for (int x = 0; x < n; x++)
                {
                    int i = y * n + x, zone = BiomeBorder.CellZone(w, i), b = zone / Biomes.MaxVariants;
                    if (w.Sea[i]) { g[i] = coat[Sand]; continue; }
                    float above = (level[i] > 0 ? NearField.Sample(shape, x * cm, y * cm) : w.Height[i]) - level[i];
                    bool under = level[i] > 0 && above < 0;
                    float lj = 0.7f * Noise.Gradient(salt ^ 0x27d4eb2fu, x * 0.3f, y * 0.3f) + 0.3f * Noise.Gradient(salt ^ 0x165667b1u, x * 1.1f, y * 1.1f);
                    bool tidal = under && shore >= 0 && WaterQuery.Beach(w.ShoreM(i)) + TidalJitter * lj > 0.5f;
                    if (zone < 0)
                    {
                        g[i] = coat[Soil];
                        Layers(i, x, above, bed, bedIds);
                        if (tidal) g[i] = (byte)shore;
                        continue;
                    }
                    int k = kind[zone];
                    g[i] = coat[k];
                    float fr = forest[i * 4] / 255f, fn = forest[i * 4 + 1] / 255f, cue = Saturate((fr + fn) / 0.75f);
                    if ((k == Grass || k == Soil) && needle >= 0 && leaf >= 0 && cue * cue * (3 - 2 * cue) + 0.3f * lj > s.LitterCue) g[i] = (byte)(fn >= fr ? needle : leaf);
                    if (under) Layers(i, x, above, bed, bedIds);
                    else if (rules[b] != null) Layers(i, x, above, rules[b], ids[b]);
                    if (tidal) g[i] = (byte)shore;
                    if (!tidal && gravel >= 0 && WaterQuery.Wash(w, x, y, w.Height[i] + ShoreJitterM * lj) > 0.5f) g[i] = (byte)gravel;
                    if (lava >= 0) Erupted(i, x, cue, lj);
                    if (!under && shore >= 0 && above + ShoreJitterM * lj < s.ShoreAboveWaterM && beach[i] > 0.5f) g[i] = (byte)shore;
                }

                float Slope(int x)
                {
                    float gx = (w.Height[y * n + Math.Min(x + 1, n - 1)] - w.Height[y * n + Math.Max(x - 1, 0)]) / (2 * cm);
                    float gz = (w.Height[Math.Min(y + 1, n - 1) * n + x] - w.Height[Math.Max(y - 1, 0) * n + x]) / (2 * cm);
                    return (float)Math.Sqrt(gx * gx + gz * gz);
                }

                void Erupted(int i, int x, float cue, float lj)
                {
                    byte rock = EruptionLayers.At(w.Erupted, x, y, w.Height[i], out bool fresh);
                    if (rock == EruptionLayers.None || (!fresh && g[i] < table.Count && table[g[i]].Ground.Coat == Snow)) return;
                    float slope = Slope(x), ny = 1f / (float)Math.Sqrt(1 + slope * slope);
                    bool aged = EruptionLayers.Settled(w, x * cm, y * cm) + 0.15f * lj > SettledSoil, steep = ny < (g[i] < table.Count ? table[g[i]].Ground.Repose : 0.9f);
                    if (aged && !steep && Saturate((slope - s.EruptedSlope[0]) / (s.EruptedSlope[1] - s.EruptedSlope[0])) - 0.6f * cue + 0.6f * lj < 0.5f) return;
                    int loose = Noise.Gradient(salt ^ 0x2545f491u, x * 0.035f, y * 0.035f) + 0.5f * lj > 0.08f ? scoria : ash;
                    float rest = table[loose].Ground.Repose + AshHold;
                    bool holds = rock != EruptionLayers.Lava && (1 + slope * slope) * rest * rest < 1;
                    g[i] = (byte)(holds ? loose : fresh ? lava : oldLava);
                }

                void Layers(int i, int x, float above, GroundLayer[] rs, byte[] to)
                {
                    q[0] = Slope(x);
                    q[1] = above;
                    q[2] = (forest[i * 4] + forest[i * 4 + 1]) / 255f;
                    q[3] = w.Height[i];
                    float grade = w.Rest == null || (rs == bed && w.ShoreM(i) < WaterQuery.BeachFarM) ? 0 : w.Rest[i] / 255f;
                    for (int l = 0; l < rs.Length; l++)
                    {
                        var ramps = rs[l].Ramps;
                        float v = 1;
                        for (int k = 0; k < 4; k++)
                            if (ramps[k] != null) v *= Saturate((q[k] - ramps[k][0]) / (ramps[k][1] - ramps[k][0]));
                        var rest = rs[l].Rest;
                        if (rest != null) v *= Saturate((0.5f * (rest[1] - rest[0]) + RestEdge - Math.Abs(grade - 0.5f * (rest[0] + rest[1]))) * (0.5f / RestEdge));
                        float jit = 0.7f * Noise.Gradient(salt + (uint)l * 0x9E3779B9u, x * 0.3f, y * 0.3f) + 0.3f * Noise.Gradient(salt ^ 0x5bd1e995u + (uint)l, x * 1.1f, y * 1.1f);
                        if (v + 0.3f * jit > 0.5f) g[i] = to[l];
                    }
                }
            });
            return g;
        }

        public static int CanopyTile(byte[] forest, int i) => -(forest[4 * i] | forest[4 * i + 1] << 8 | forest[4 * i + 2] << 16);

        public static byte[][] GroundIds(GeneratedWorld w, FeatureEdit[] edits, int mips)
        {
            int n = w.Config.Size;
            var ids = (w.Ground ?? new SparseBytes(n, w.Config.CellMeters, NoGround)).Dense();
            StackGround(w, edits, ids);
            var levels = new List<byte[]> { ids };
            for (int m = n; levels.Count <= mips && m > 1; m /= 2) levels.Add(GroundMip(levels[levels.Count - 1], m));
            var table = w.Materials?.GroundTable() ?? new List<LibraryMaterial>();
            var shoreKinds = ShoreKinds(w.Materials);
            for (int l = 0; l < levels.Count; l++) FlagGround(levels[l], n >> l, w.Config.CellMeters * (1 << l), table, shoreKinds);
            return levels.ToArray();
        }

        public static LevelAtlas GroundTiles(GeneratedWorld w, FeatureEdit[] edits, int mips) =>
            new LevelAtlas(w.Config.Size, w.Config.CellMeters, Array.ConvertAll(GroundIds(w, edits, mips), l => (Func<int, byte>)(i => l[i])));

        public static byte GroundKind(byte code) => (code & MaxGround - 1) == MaxGround - 1 ? NoGround : (byte)(code & MaxGround - 1);

        public static byte[] ShoreKinds(MaterialLibrary lib)
        {
            var kinds = new[] { NoGround, NoGround, NoGround, NoGround };
            var s = lib?.Surface;
            if (s == null) return kinds;
            var table = lib.GroundTable();
            int count = 0;
            var names = s.Bed.ConvertAll(l => l.Material);
            names.Add(s.ShoreGravel);
            names.Add(s.ShoreMaterial);
            foreach (string id in names)
            {
                int k = table.IndexOf(lib.Find(id ?? ""));
                if (k >= 0 && count < kinds.Length && Array.IndexOf(kinds, (byte)k) < 0) kinds[count++] = (byte)k;
            }
            return kinds;
        }

        public static void FlagGround(byte[] ids, int n, float cellM, List<LibraryMaterial> table, byte[] shoreKinds)
        {
            int words = (n + 63) / 64;
            var warps = new bool[NoGround + 1];
            for (int k = 0; k < table.Count; k++) warps[k] = table[k].Ground.Warp > 0;
            var warp = Near(ids, n, 1 + (int)(GroundWarpM / cellM), warps);
            var land = new bool[NoGround + 1];
            for (int k = 0; k < table.Count; k++) land[k] = Array.IndexOf(shoreKinds, (byte)k) < 0;
            ulong[] seen = Near(ids, n, ShoreMixCells - 1, land), mixed = new ulong[words * n];
            foreach (byte kind in shoreKinds)
            {
                if (kind == NoGround) continue;
                var one = new bool[NoGround + 1];
                one[kind] = true;
                var near = Near(ids, n, ShoreMixCells - 1, one);
                Workers.For(0, n, y =>
                {
                    for (int k = y * words, end = k + words; k < end; k++) { mixed[k] |= seen[k] & near[k]; seen[k] |= near[k]; }
                });
            }
            Workers.For(0, n, y =>
            {
                for (int x = 0, i = y * n; x < n; x++, i++)
                    ids[i] = (byte)(ids[i] & MaxGround - 1 | (int)(warp[y * words + x / 64] >> x & 1) * GroundWarpFlag | (int)(mixed[y * words + x / 64] >> x & 1) * ShoreMixFlag);
            });
        }

        static ulong[] Near(byte[] ids, int n, int reach, bool[] of)
        {
            int words = (n + 63) / 64;
            ulong[] near = new ulong[words * n], all = new ulong[words * n];
            Workers.For(0, n, y =>
            {
                int row = y * words;
                for (int x = 0, i = y * n; x < n; x++, i++)
                    if (of[ids[i]]) near[row + x / 64] |= 1UL << x;
                ulong before = 0, own = near[row];
                for (int k = 0; k < words; k++)
                {
                    ulong after = k + 1 < words ? near[row + k + 1] : 0, wide = own;
                    if ((before | own | after) != 0)
                        for (int s = 1; s <= reach; s++) wide |= own << s | own >> s | before >> 64 - s | after << 64 - s;
                    near[row + k] = wide;
                    (before, own) = (own, after);
                }
            });
            Workers.For(0, n, y =>
            {
                int last = Math.Min(n - 1, y + reach);
                for (int v = Math.Max(0, y - reach); v <= last; v++)
                    for (int k = 0; k < words; k++) all[y * words + k] |= near[v * words + k];
            });
            return all;
        }

        static byte[] GroundMip(byte[] ids, int n)
        {
            int h = n / 2;
            var o = new byte[h * h];
            Workers.For(0, h, y =>
            {
                for (int x = 0, i = 2 * y * n; x < h; x++, i += 2)
                {
                    byte a = ids[i], b = ids[i + 1], c = ids[i + n], d = ids[i + n + 1];
                    o[y * h + x] = a == b || a == c || a == d ? a : b == c || b == d ? b : c == d ? c : a;
                }
            });
            return o;
        }

        public static byte[] RockTones(byte[] blocks, int size, MaterialLibrary lib, out byte[] mass)
        {
            const int kinds = GeoFields.KindCount;
            int f = GeoFields.ToneBlock(size), m = size / f;
            var tone = new float[3 * kinds];
            for (int k = 0; k < kinds; k++)
                for (int c = 0; c < 3; c++) tone[3 * k + c] = (float)Linear(lib.RockMaterial((RockKind)k).Color >> (16 - 8 * c) & 255);
            var px = new byte[4 * m * m];
            var share = mass = new byte[2 * m * m];
            float inv = 1f / (f * f);
            byte Unit(float v) => (byte)Math.Round(Math.Min(1f, v * inv) * 255f);
            Workers.For(0, m, z =>
            {
                for (int x = 0; x < m; x++)
                {
                    int p = z * m + x, at = p * kinds, all = 0;
                    bool same = x > 0;
                    for (int k = at; k < at + kinds; k++)
                    {
                        same = same && blocks[k] == blocks[k - kinds];
                        all += blocks[k];
                    }
                    if (same)
                    {
                        for (int k = 4 * p; k < 4 * p + 4; k++) px[k] = px[k - 4];
                        for (int k = 2 * p; k < 2 * p + 2; k++) share[k] = share[k - 2];
                        continue;
                    }
                    for (int c = 0; c < 3; c++)
                    {
                        float s = 0;
                        for (int k = 0; k < kinds; k++) s += tone[3 * k + c] * blocks[at + k];
                        px[4 * p + c] = Unit(s);
                    }
                    px[4 * p + 3] = Unit(all);
                    share[2 * p] = Unit(blocks[at + (int)RockKind.Granite]);
                    share[2 * p + 1] = Unit(blocks[at + (int)RockKind.Basalt]);
                }
            });
            return px;
        }

        public static double Linear(uint channel)
        {
            double v = channel / 255.0;
            return v <= 0.04045 ? v / 12.92 : FMath.Pow((v + 0.055) / 1.055, 2.4);
        }

        static float Saturate(float v) => v < 0 ? 0 : v > 1 ? 1 : v;
    }

    public sealed class LiquidDef
    {
        public const int SprayNone = 0, SprayMist = 1, SprayDust = 2, SprayShimmer = 3, Max = 16, TintSlots = 3;
        public static readonly string[] SprayNames = { "none", "mist", "dust", "shimmer" };
        public string Id;
        public List<string> Biomes = new List<string>();
        public uint DeepColor, ShallowColor, FilmColor, EmissionColor;
        public float ClarityM, ShoreM, FoamWidthM, OpaqueDepthM = 0.25f;
        public float WaveScaleM, WaveSpeed, WaveStrength;
        public float SwellScaleM, SwellStrength, LakeSwell;
        public float FlowSpeed, RapidsSlope, BedFieldM;
        public float Silt, Opacity, Viscosity, Bubbles, Film, Emission, Roughness, GroundTint;
        public int Spray;
        public float FallSpeed, SheetOpacity, SprayAmount, Froth;
        public uint SprayColor;
    }

    public sealed class WakeDef
    {
        public float FadePixels = 4f, FullPixels = 12f;
        public float RingAmplitude = 1f, VAmplitude = 1f, NormalStrength = 1.5f;
        public float RefSpeedMps = 1.6f, RefSizeM = 1.2f, SpeedExponent = 0.5f, SizeExponent = 0.5f, MaxGain = 3f;
        public float SpeedSmoothS = 0.25f;
        public float TrailLifeS = 2.5f, TrailSpacingM = 0.25f, TrailLengthM = 8f, CreatureMinGain = 2f;
        public int TrailPoints = 24;
        public float IdleAmplitudeM = 0.03f, IdleWidthM = 0.3f, IdleWavelengthM = 0.9f, IdleReachM = 4f, IdlePeriodS = 2.6f;

        public void Window(float quality, out float fadePixels, out float fullPixels)
        {
            float q = Math.Max(quality, 0.1f);
            fadePixels = FadePixels / q;
            fullPixels = FullPixels / q;
        }

        public void Validate(List<string> errors)
        {
            if (!(FadePixels > 0 && FullPixels > FadePixels && FullPixels <= 200)) errors.Add("wakes: fullPixels must exceed fadePixels > 0, at most 200");
            if (!(RingAmplitude >= 0 && RingAmplitude <= 4)) errors.Add($"wakes.ringAmplitude {RingAmplitude} outside 0..4");
            if (!(VAmplitude >= 0 && VAmplitude <= 4)) errors.Add($"wakes.vAmplitude {VAmplitude} outside 0..4");
            if (!(NormalStrength >= 0 && NormalStrength <= 4)) errors.Add($"wakes.normalStrength {NormalStrength} outside 0..4");
            if (!(RefSpeedMps >= 0.1f && RefSpeedMps <= 20)) errors.Add($"wakes.refSpeedMps {RefSpeedMps} outside 0.1..20");
            if (!(RefSizeM >= 0.1f && RefSizeM <= 50)) errors.Add($"wakes.refSizeM {RefSizeM} outside 0.1..50");
            if (!(SpeedExponent >= 0 && SpeedExponent <= 2)) errors.Add($"wakes.speedExponent {SpeedExponent} outside 0..2");
            if (!(SizeExponent >= 0 && SizeExponent <= 2)) errors.Add($"wakes.sizeExponent {SizeExponent} outside 0..2");
            if (!(MaxGain >= 1 && MaxGain <= 10)) errors.Add($"wakes.maxGain {MaxGain} outside 1..10");
            if (!(SpeedSmoothS >= 0 && SpeedSmoothS <= 2)) errors.Add($"wakes.speedSmoothS {SpeedSmoothS} outside 0..2");
            if (!(TrailLifeS >= 0.2f && TrailLifeS <= 10)) errors.Add($"wakes.trailLifeS {TrailLifeS} outside 0.2..10");
            if (!(TrailLengthM >= 0 && TrailLengthM <= 40)) errors.Add($"wakes.trailLengthM {TrailLengthM} outside 0..40");
            if (!(CreatureMinGain >= 1 && CreatureMinGain <= MaxGain)) errors.Add($"wakes.creatureMinGain {CreatureMinGain} outside 1..maxGain");
            if (!(TrailSpacingM >= 0.05f && TrailSpacingM <= 4)) errors.Add($"wakes.trailSpacingM {TrailSpacingM} outside 0.05..4");
            if (!(TrailPoints >= 2 && TrailPoints <= 40)) errors.Add($"wakes.trailPoints {TrailPoints} outside 2..40");
            if (!(IdleAmplitudeM >= 0 && IdleAmplitudeM <= 0.5f)) errors.Add($"wakes.idleAmplitudeM {IdleAmplitudeM} outside 0..0.5");
            if (!(IdleWidthM >= 0.02f && IdleWidthM <= 4)) errors.Add($"wakes.idleWidthM {IdleWidthM} outside 0.02..4");
            if (!(IdleWavelengthM >= 0.05f && IdleWavelengthM <= 8)) errors.Add($"wakes.idleWavelengthM {IdleWavelengthM} outside 0.05..8");
            if (!(IdleReachM >= 0.2f && IdleReachM <= 20)) errors.Add($"wakes.idleReachM {IdleReachM} outside 0.2..20");
            if (!(IdlePeriodS >= 0.2f && IdlePeriodS <= 20)) errors.Add($"wakes.idlePeriodS {IdlePeriodS} outside 0.2..20");
        }
    }

    public sealed class LibraryMaterial
    {
        public string Id, Name;
        public uint Color;
        public float Glow, Translucency, Grime, JointM, BedM, Sheen = 1;
        public int GlowPattern;
        public bool KeepHue, Rust;
        public GroundProfile Ground;
        public StoneBed Stones;
        public Daub Daub;
        public Masonry Masonry;
        public Wood Wood;
        public float[] Pattern;
        public static readonly string[] GlowPatterns = { "facet", "cap" };
        public static readonly string[] PatternNames = { "speckle", "pits", "laminae", "wavy", "crossbed", "cracks", "streaks", "stain", "tone", "lichen", "polygons", "lichenhue" };
    }

    public sealed class GroundProfile
    {
        public static readonly string[] Grains = { "granular", "pebbly", "litter", "peat" };
        public static readonly string[] Families = { "rock", "granular", "cover" };
        public static readonly string[] Edges = { "soft", "tufted", "sparse", "crisp" };
        public int Grain, Coat = SurfaceDetail.Soil, Family = 1, Edge, CoverOrder;
        public bool BiomeTone;
        public string Under;
        public float Normal = 1, Roughness = 0.85f, Wet = 1, Rock, Coverage = 1, LeafShare, Warp, Repose = 0.9f, FarStreak = 0.3f, FarPatch = 0.4f;
        public float OwnStone, Clods = 1f, Blocks;
        public StoneBed Stones;
    }

    public sealed class MaterialLibrary
    {
        public SurfaceDetail Surface = new SurfaceDetail();
        public List<LiquidDef> Liquids = new List<LiquidDef>();
        public WakeDef Wakes = new WakeDef();
        public LiquidDef Water => Liquids != null && Liquids.Count > 0 ? Liquids[0] : null;

        public int Liquid(string id)
        {
            for (int i = 0; Liquids != null && i < Liquids.Count; i++) if (Liquids[i].Id == id) return i;
            return -1;
        }

        public int[] TintSlots()
        {
            var slots = new List<int>();
            for (int i = 0; Liquids != null && i < Liquids.Count; i++) if (Liquids[i].Biomes.Count > 0) slots.Add(i);
            return slots.ToArray();
        }

        public LookDef Look = new LookDef();
        public SinterDef Sinter = new SinterDef();
        public MudDef Mud = new MudDef();
        public PeatDef Peat = new PeatDef();
        public WallDef Walls = new WallDef();
        public List<SurfaceVariant> Variants = new List<SurfaceVariant>();
        public LibraryMaterial Wall(int kind) => Materials.Find(m => m.Masonry?.Kind == kind);

        public LibraryMaterial Timber(int kind) => Materials.Find(m => m.Wood?.Kind == kind);
        public SurfaceVariant Variant(int use) => Variants.Find(v => v.Id == SurfaceVariant.Uses[use]);
        public List<StratumDef> Strata = new List<StratumDef>();
        public GeologyLibrary Geology;
        public List<LibraryMaterial> Materials = new List<LibraryMaterial>();
        public static readonly string[] KitNames = { "timber", "plank", "plaster", "thatch", "iron", "cloth", "ash", "fungus", "turf", "ember", "soil", "petrified", "char", "adobe", "glass" };
        public static readonly int[] KitSlots = { 6, 1, 3, 4, 2, 4, 5, 10, 2, 2, 3, 5, 3, 3, 2 };
        public const int KitColors = 55;
        public Dictionary<string, List<string>> Kit = new Dictionary<string, List<string>>();
        public float KitLightnessCap, GroundLightnessCap;

        static int[] KitBody(int slot) => slot == Structures.Timber ? new[] { 4 } : slot == Structures.Thatch ? new[] { 0, 1 } : new[] { 0 };

        public void KitContrast(int style, LibraryMaterial stone, string where, List<string> errors)
        {
            var body = new List<LibraryMaterial>();
            foreach (int slot in Structures.StyleKit(style))
            {
                if (slot == Structures.Stone) { if (stone != null) body.Add(stone); continue; }
                if (Kit == null || !Kit.TryGetValue(KitNames[slot - 1], out var ids) || ids == null) continue;
                foreach (int i in KitBody(slot))
                    if (i < ids.Count && Find(ids[i]) is LibraryMaterial m) body.Add(m);
            }
            LightnessCap(body, stone, KitLightnessCap, "kitLightnessCap", "on one building", where, errors);
        }

        public void TownGroundContrast(RoadDef roads, List<TownDef> towns, List<string> errors)
        {
            var paved = new List<LibraryMaterial>();
            foreach (string cls in new[] { "road", "lane", "square" })
                if (roads.SurfaceOf(Array.IndexOf(RoadDef.ClassNames, cls)) is RoadSurfaceDef s && Find(s.Strength > 0 ? s.Stone : s.Ground) is LibraryMaterial m) paved.Add(m);
            var seen = new HashSet<string>();
            foreach (var town in towns)
                foreach (string biome in town.Biomes)
                {
                    if (!seen.Add(biome)) continue;
                    var open = Surface?.GroundOf(biome)?.Layers.Find(l => l.Rest == null && Array.TrueForAll(l.Ramps, r => r == null));
                    if (open == null || !(Find(open.Material) is LibraryMaterial coat)) continue;
                    LightnessCap(new List<LibraryMaterial>(paved) { coat }, null, GroundLightnessCap, "groundLightnessCap", "on town ground", "surface.ground." + biome, errors);
                }
        }

        static void LightnessCap(List<LibraryMaterial> body, LibraryMaterial with, float cap, string capName, string place, string where, List<string> errors)
        {
            var inv = System.Globalization.CultureInfo.InvariantCulture;
            for (int a = 0; a < body.Count; a++)
                for (int b = a + 1; b < body.Count; b++)
                {
                    if (with != null && body[a] != with && body[b] != with) continue;
                    double la = WorldChecks.Lab(body[a].Color)[0], lb = WorldChecks.Lab(body[b].Color)[0];
                    if (Math.Abs(la - lb) > cap)
                        errors.Add($"{where}: {body[a].Id} (L* {la.ToString("0.0", inv)}) and {body[b].Id} (L* {lb.ToString("0.0", inv)}) meet {place} and differ by more than {capName} {cap.ToString("0.#", inv)}");
                }
        }

        public void StoneContrast(int shape, int variants, LibraryMaterial stone, string where, List<string> errors)
        {
            if (stone == null) return;
            var seen = new bool[Structures.Styles];
            for (int v = 0; v < variants; v++)
            {
                int s = Structures.StyleOf(shape, v);
                if (s < 0 || s >= Structures.Styles || seen[s]) continue;
                seen[s] = true;
                KitContrast(s, stone, where + " in style " + Structures.StyleIds[s], errors);
            }
        }

        public List<LibraryMaterial> GroundTable()
        {
            var t = new List<LibraryMaterial>();
            foreach (var m in Materials)
                if (m.Ground != null) t.Add(m);
            return t;
        }

        public LibraryMaterial Find(string id)
        {
            foreach (var m in Materials)
                if (m.Id == id) return m;
            return null;
        }

        public static readonly string[] RockKindIds = { "granite", "limestone", "sandstone", "basalt", "shale" };

        public static RockKind RockOf(StratumDef s) => (RockKind)Math.Max(0, Array.IndexOf(RockKindIds, s.Rock));

        public LibraryMaterial RockMaterial(RockKind kind) => Find(RockKindIds[(int)kind]);

        public float[] KitGrime()
        {
            var g = new float[KitNames.Length + 1];
            for (int i = 0; i < KitNames.Length; i++)
                if (Kit.TryGetValue(KitNames[i], out var ids) && ids.Count > 0) g[i + 1] = Find(ids[0])?.Grime ?? 0;
            return g;
        }

        public float[] KitSheen()
        {
            var g = new float[KitNames.Length + 1];
            for (int i = 0; i < g.Length; i++) g[i] = 1;
            for (int i = 0; i < KitNames.Length; i++)
                if (Kit.TryGetValue(KitNames[i], out var ids) && ids.Count > 0) g[i + 1] = Find(ids[0])?.Sheen ?? 1;
            return g;
        }

        public uint[] KitPalette()
        {
            var c = new uint[KitColors];
            int k = 0;
            foreach (var name in KitNames)
                foreach (var id in Kit[name]) c[k++] = Find(id).Color;
            return c;
        }
        public float OffsetAmplitudeM;
        public float OffsetWavelengthM;
        public float TiltPerKm;
        public float FaultSpacingM, FaultThrowM, FaultWanderM, FaultZoneM, BlockDipPerKm;

        public void StrataAroundRocks()
        {
            var sums = new Dictionary<string, double[]>();
            foreach (var s in Strata)
            {
                if (s.Rock == null || !(Find(s.Rock) is LibraryMaterial rock)) continue;
                if (s.Color == 0u) s.Color = rock.Color;
                if (!sums.TryGetValue(s.Rock, out var sum)) sums[s.Rock] = sum = new double[4];
                for (int ch = 0; ch < 3; ch++) sum[ch] += s.ThicknessM * Channel(s.Color, ch);
                sum[3] += s.ThicknessM;
            }
            foreach (var s in Strata)
            {
                if (s.Rock == null || !sums.TryGetValue(s.Rock, out var sum) || !(Find(s.Rock) is LibraryMaterial rock)) continue;
                double r = Channel(s.Color, 0), g = Channel(s.Color, 1), b = Channel(s.Color, 2);
                double luma = Luma(r, g, b) * sum[3] / Math.Max(Luma(sum[0], sum[1], sum[2]), 1e-6);
                uint c = 0;
                for (int ch = 0; ch < 3; ch++)
                {
                    double v = Channel(rock.Color, ch) * Math.Sqrt(Channel(s.Color, ch) * sum[3] / Math.Max(sum[ch], 1e-6) * luma);
                    c = (c << 8) | (uint)Math.Min(255, Math.Round(v));
                }
                s.Color = c;
            }
        }

        static double Channel(uint c, int ch) => (c >> (16 - 8 * ch)) & 0xffu;

        static double Luma(double r, double g, double b) => 0.2126 * r + 0.7152 * g + 0.0722 * b;

        public void FillCoats()
        {
            if (Look == null || Surface == null || Surface.Coats == null) return;
            foreach (var c in Surface.Coats)
                if (c != null) Look.Fill(c);
        }

        public float[] Offsets(GeneratedWorld w) => Offsets(w.Config);

        public float[] Offsets(WorldConfig c)
        {
            int n = c.Size;
            float cm = c.CellMeters, scale = cm / Math.Max(1f, OffsetWavelengthM);
            var r = Rng.Stream(c.Seed, "strata");
            uint seed = r.NextU32();
            float tx = r.Range(-1f, 1f), ty = r.Range(-1f, 1f);
            float norm = (float)Math.Sqrt(tx * tx + ty * ty) + 1e-6f;
            tx *= TiltPerKm * cm / 1000f / norm;
            ty *= TiltPerKm * cm / 1000f / norm;
            var fb = Faults(c);
            bool faults = FaultThrowM > 0 || fb.Dip > 0;
            var off = new float[n * n];
            Workers.For(0, n, y =>
            {
                for (int x = 0; x < n; x++)
                    off[y * n + x] = OffsetAmplitudeM * Noise.Fbm(seed, x * scale, y * scale, 3) + tx * x + ty * y + (faults ? fb.Offset(x, y, out _, out _) : 0f);
            });
            return off;
        }

        public FaultBlocks Faults(WorldConfig c)
        {
            float cm = c.CellMeters;
            var f = Rng.Stream(c.Seed, "strata-faults");
            uint fs = f.NextU32(), ws = f.NextU32();
            return new FaultBlocks(fs, ws, Math.Max(1f, FaultSpacingM) / cm, FaultWanderM / cm, BlockDipPerKm * cm / 1000f, FaultThrowM, FaultZoneM / Math.Max(1f, FaultSpacingM));
        }

        public static List<string> Validate(MaterialLibrary lib)
        {
            var errors = new List<string>();
            var look = lib.Look;
            if (look == null) errors.Add("look: required");
            else
            {
                Amp(errors, "look.noiseContrast", look.NoiseContrast);
                Amp(errors, "look.albedoVar", look.AlbedoVar);
                Len(errors, "look.detailWavelengthM", look.DetailWavelengthM);
                if (!(look.DetailLacunarity >= 1.5f && look.DetailLacunarity <= 4)) errors.Add($"look.detailLacunarity {look.DetailLacunarity} outside 1.5..4");
                if (look.DetailOctaves < 1 || look.DetailOctaves > 6) errors.Add($"look.detailOctaves {look.DetailOctaves} outside 1..6");
                Amp(errors, "look.detailGain", look.DetailGain);
                Amp(errors, "look.saturation", look.Saturation);
                Amp(errors, "look.roughness", look.Roughness);
                Amp(errors, "look.specular", look.Specular);
                Amp(errors, "look.roughnessVar", look.RoughnessVar);
            }
            if (lib.Sinter == null) errors.Add("sinter: required");
            else
            {
                Amp(errors, "sinter.roughness", lib.Sinter.Roughness);
            }
            if (lib.Mud == null) errors.Add("mud: required");
            else Amp(errors, "mud.roughness", lib.Mud.Roughness);
            if (lib.Peat == null) errors.Add("peat: required");
            else Amp(errors, "peat.roughness", lib.Peat.Roughness);
            if (lib.Walls == null) errors.Add("walls: required");
            else
            {
                if (!(lib.Walls.VeinWidthM >= 0.02f && lib.Walls.VeinWidthM <= 0.5f)) errors.Add($"walls.veinWidthM {lib.Walls.VeinWidthM} outside 0.02..0.5");
                Amp(errors, "walls.seepDark", lib.Walls.SeepDark);
                Amp(errors, "walls.crackDepth", lib.Walls.CrackDepth);
            }
            ValidateVariants(lib.Variants, errors);
            if (lib.Wakes == null) errors.Add("wakes: required");
            else lib.Wakes.Validate(errors);
            if (lib.Strata.Count == 0) errors.Add("strata: at least one stratum required");
            var ids = new HashSet<string>();
            foreach (var s in lib.Strata)
            {
                if (string.IsNullOrEmpty(s.Id) || !ids.Add(s.Id)) errors.Add($"strata: id '{s.Id}' missing or repeated");
                if (!(s.ThicknessM >= 0.5f && s.ThicknessM <= GeologyLibrary.MaxSpanM)) errors.Add($"strata {s.Id}: thicknessM {s.ThicknessM} outside 0.5..{GeologyLibrary.MaxSpanM}");
                if (!(s.Hardness >= 0 && s.Hardness <= 0.99f)) errors.Add($"strata {s.Id}: hardness {s.Hardness} outside 0..0.99");
            }
            var names = new HashSet<string>();
            foreach (var m in lib.Materials)
            {
                if (string.IsNullOrEmpty(m.Id) || !names.Add(m.Id)) errors.Add($"materials: id '{m.Id}' missing or repeated");
                if (!(m.Glow >= 0f && m.Glow <= 1f)) errors.Add($"materials {m.Id}: glow {m.Glow} outside 0..1");
                if (!(m.Translucency >= 0f && m.Translucency <= 1f) || (m.Glow > 0f && m.Translucency > 0f)) errors.Add($"materials {m.Id}: translucency {m.Translucency} outside 0..1 or set with glow");
                if (m.KeepHue && (m.Glow > 0f || m.Translucency > 0f)) errors.Add($"materials {m.Id}: keepHue set with glow or translucency");
                if (m.Rust && (m.Glow > 0f || m.Translucency > 0f)) errors.Add($"materials {m.Id}: rust set with glow or translucency");
                if (!(m.Sheen >= 0f && m.Sheen <= 1f)) errors.Add($"materials {m.Id}: sheen {m.Sheen} outside 0..1");
                if (!(m.Grime >= 0f && m.Grime <= 1f)) errors.Add($"materials {m.Id}: grime {m.Grime} outside 0..1");
                if (m.GlowPattern < 0 || m.GlowPattern >= LibraryMaterial.GlowPatterns.Length) errors.Add($"materials {m.Id}: unknown glowPattern");
                if (m.Ground is GroundProfile gp)
                {
                    if (gp.Grain < 0 || gp.Grain >= GroundProfile.Grains.Length) errors.Add($"materials {m.Id}: unknown ground.grain");
                    if (!(gp.Normal >= 0f && gp.Normal <= 3f)) errors.Add($"materials {m.Id}: ground.normal {gp.Normal} outside 0..3");
                    if (!(gp.Roughness >= 0.05f && gp.Roughness <= 1f)) errors.Add($"materials {m.Id}: ground.roughness {gp.Roughness} outside 0.05..1");
                    if (!(gp.Wet >= 0f && gp.Wet <= 2f)) errors.Add($"materials {m.Id}: ground.wet {gp.Wet} outside 0..2");
                    if (gp.Coat < 0 || gp.Coat >= SurfaceDetail.CoatKinds.Length) errors.Add($"materials {m.Id}: unknown ground.coat");
                    if (gp.Family < 0 || gp.Family >= GroundProfile.Families.Length) errors.Add($"materials {m.Id}: unknown ground.family");
                    if (gp.Edge < 0 || gp.Edge >= GroundProfile.Edges.Length) errors.Add($"materials {m.Id}: unknown ground.edge");
                    if (gp.CoverOrder < 0 || gp.CoverOrder > 9) errors.Add($"materials {m.Id}: ground.coverOrder {gp.CoverOrder} outside 0..9");
                    if (!(gp.Coverage >= 0.1f && gp.Coverage <= 1f)) errors.Add($"materials {m.Id}: ground.coverage {gp.Coverage} outside 0.1..1");
                    if (!(gp.LeafShare >= 0f && gp.LeafShare <= 1f)) errors.Add($"materials {m.Id}: ground.leafShare {gp.LeafShare} outside 0..1");
                    if (!(gp.OwnStone >= 0f && gp.OwnStone <= 1f) || !(gp.Clods >= 0f && gp.Clods <= 1f) || !(gp.Blocks >= 0f && gp.Blocks <= 1f)) errors.Add($"materials {m.Id}: ground.ownStone, clods and blocks must be 0..1");
                    if (!(gp.Warp >= 0f && gp.Warp <= 1f)) errors.Add($"materials {m.Id}: ground.warp {gp.Warp} outside 0..1");
                    if (gp.Under != null && !lib.GroundTable().Exists(u => u.Id == gp.Under && u.Ground.Under == null)) errors.Add($"materials {m.Id}: ground.under {gp.Under} is not a ground material without its own under");
                    if (!(gp.FarStreak >= 0f && gp.FarStreak <= 1f) || !(gp.FarPatch >= 0f && gp.FarPatch <= 1f)) errors.Add($"materials {m.Id}: ground.far outside 0..1");
                    if (!(gp.Repose >= 0.5f && gp.Repose <= 1f)) errors.Add($"materials {m.Id}: ground.repose {gp.Repose} outside 0.5..1");
                }
            }
            if (lib.GroundTable().Count >= SurfaceDetail.MaxGround) errors.Add($"materials: {lib.GroundTable().Count} ground profiles, max {SurfaceDetail.MaxGround - 1}");
            foreach (var id in RockKindIds)
            {
                if (!names.Contains(id)) { errors.Add($"materials: rock kind '{id}' required"); continue; }
                Len(errors, $"materials {id}: jointM", lib.Find(id).JointM);
                Len(errors, $"materials {id}: bedM", lib.Find(id).BedM);
            }
            foreach (var m in lib.Materials)
                if (m.Pattern != null && (Array.IndexOf(RockKindIds, m.Id) < 0 || m.Pattern.Length != LibraryMaterial.PatternNames.Length || Array.Exists(m.Pattern, v => !(v >= 0 && v <= 1))))
                    errors.Add($"materials {m.Id}: pattern needs a rock kind and values in 0..1");
            foreach (var m in lib.Materials)
            {
                if (m.Daub != null) ValidateDaub($"materials {m.Id}: daub", m, errors);
                if (m.Masonry != null) ValidateMasonry($"materials {m.Id}: masonry", m, errors);
                if (m.Wood != null) ValidateWood($"materials {m.Id}: wood", m, errors);
            }
            for (int k = 0; k < Masonry.Kinds.Length; k++)
                if (lib.Materials.FindAll(m => m.Masonry?.Kind == k).Count != 1) errors.Add($"materials: one material must carry the masonry of kind '{Masonry.Kinds[k]}'");
            for (int k = 0; k < Wood.Kinds.Length; k++)
                if (lib.Materials.FindAll(m => m.Wood?.Kind == k).Count != 1) errors.Add($"materials: one material must carry the wood of kind '{Wood.Kinds[k]}'");
            foreach (var s in lib.Strata)
                if (s.Rock != null && Array.IndexOf(RockKindIds, s.Rock) < 0) errors.Add($"strata {s.Id}: rock '{s.Rock}' is not a rock kind");
            for (int i = 0; i < KitNames.Length; i++)
            {
                if (lib.Kit == null || !lib.Kit.TryGetValue(KitNames[i], out var kitIds) || kitIds == null) { errors.Add($"kit.{KitNames[i]}: required"); continue; }
                if (kitIds.Count != KitSlots[i]) errors.Add($"kit.{KitNames[i]}: {kitIds.Count} materials, expected {KitSlots[i]}");
                foreach (var id in kitIds)
                    if (!names.Contains(id)) errors.Add($"kit.{KitNames[i]}: unknown material '{id}'");
            }
            if (lib.Kit != null)
                foreach (var key in lib.Kit.Keys)
                    if (Array.IndexOf(KitNames, key) < 0) errors.Add($"kit: unknown kit material '{key}'");
            if (!(lib.KitLightnessCap > 0 && lib.KitLightnessCap <= 100)) errors.Add("kitLightnessCap must be above 0 and at most 100");
            else
                for (int s = 0; s < Structures.Styles; s++) lib.KitContrast(s, null, "kit style " + Structures.StyleIds[s], errors);
            if (!(lib.GroundLightnessCap > 0 && lib.GroundLightnessCap <= 100)) errors.Add("groundLightnessCap must be above 0 and at most 100");
            if (!(lib.OffsetAmplitudeM >= 0)) errors.Add("offsetAmplitudeM must be >= 0");
            if (!(lib.OffsetWavelengthM > 0)) errors.Add("offsetWavelengthM must be > 0");
            if (!(lib.TiltPerKm >= 0)) errors.Add("tiltPerKm must be >= 0");
            if (!(lib.FaultSpacingM >= 200 && lib.FaultSpacingM <= 20000)) errors.Add($"faultSpacingM {lib.FaultSpacingM} outside 200..20000");
            if (!(lib.FaultThrowM >= 0 && lib.FaultThrowM <= 200)) errors.Add($"faultThrowM {lib.FaultThrowM} outside 0..200");
            if (!(lib.FaultWanderM >= 0 && lib.FaultWanderM <= lib.FaultSpacingM)) errors.Add($"faultWanderM {lib.FaultWanderM} outside 0..faultSpacingM");
            if (!(lib.FaultZoneM > 0 && lib.FaultZoneM <= 0.5f * lib.FaultSpacingM)) errors.Add($"faultZoneM {lib.FaultZoneM} outside 0..faultSpacingM/2");
            if (!(lib.BlockDipPerKm >= 0 && lib.BlockDipPerKm <= 300)) errors.Add($"blockDipPerKm {lib.BlockDipPerKm} outside 0..300");
            var d = lib.Surface;
            if (d == null) errors.Add("surface: required");
            else
            {
                if (!(d.StrataWobbleM >= 0 && d.StrataWobbleM <= 50)) errors.Add($"surface.strataWobbleM {d.StrataWobbleM} outside 0..50");
                if (!(d.FadePixels >= 0.5f && d.FadePixels <= 16)) errors.Add($"surface.fadePixels {d.FadePixels} outside 0.5..16");
                if (!(d.ParallaxFootprintM >= 0.001f && d.ParallaxFootprintM <= 1)) errors.Add($"surface.parallaxFootprintM {d.ParallaxFootprintM} outside 0.001..1");
                if (!(d.WindDeg >= 0 && d.WindDeg < 360)) errors.Add($"surface.windDeg {d.WindDeg} outside 0..360");
                Amp(errors, "surface.coatPatchAmp", d.CoatPatchAmp);
                var biomes = new HashSet<string>();
                foreach (var g in d.Ground)
                {
                    if (string.IsNullOrEmpty(g.Biome) || !biomes.Add(g.Biome)) errors.Add($"surface.ground: biome '{g.Biome}' missing or repeated");
                    if (g.Layers.Count < 1) errors.Add($"surface.ground {g.Biome}: no layers");
                    Layers("surface.ground " + g.Biome, g.Layers);
                }
                if (d.Bed.Count < 1) errors.Add("surface.bed: no layers");
                Layers("surface.bed", d.Bed);

                void Layers(string where, List<GroundLayer> layers)
                {
                    foreach (var l in layers)
                    {
                        if (!names.Contains(l.Material ?? "")) errors.Add($"{where}: unknown material '{l.Material}'");
                        else if (lib.Find(l.Material).Ground == null) errors.Add($"{where}: material '{l.Material}' has no ground profile");
                        var ramps = l.Ramps;
                        for (int k = 0; k < ramps.Length; k++)
                            if (ramps[k] != null && (ramps[k].Length != 2 || !(ramps[k][0] != ramps[k][1]))) errors.Add($"{where} {l.Material}: {GroundLayer.RampNames[k]} needs two different values");
                        if (l.Rest != null && (l.Rest.Length != 2 || !(l.Rest[0] >= 0 && l.Rest[0] < l.Rest[1] && l.Rest[1] <= 1))) errors.Add($"{where} {l.Material}: rest needs a grade band lo < hi in 0..1");
                    }
                }
                Len(errors, "surface.strataWobbleWavelengthM", d.StrataWobbleWavelengthM);
                Len(errors, "surface.coatPatchWavelengthM", d.CoatPatchWavelengthM);
                var r = d.Rock;
                if (r == null) errors.Add("surface.rock: required");
                else
                {
                    Amp(errors, "surface.rock.grainAmp", r.GrainAmp);
                    Amp(errors, "surface.rock.bumpAmp", r.BumpAmp);
                    if (!float.IsNaN(r.Roughness) && !(r.Roughness >= 0.05f && r.Roughness <= 1)) errors.Add($"surface.rock.roughness {r.Roughness} outside 0.05..1");
                    Len(errors, "surface.rock.bumpWavelengthM", r.BumpWavelengthM);
                    Len(errors, "surface.rock.bedSpacingM", r.BedSpacingM);
                    Len(errors, "surface.rock.jointSpacingM", r.JointSpacingM);
                    Depth(errors, "surface.rock.bedDepthM", r.BedDepthM);
                    Depth(errors, "surface.rock.jointDepthM", r.JointDepthM);
                    if (!(r.Parallax >= 0 && r.Parallax <= 2)) errors.Add($"surface.rock.parallax {r.Parallax} outside 0..2");
                }
                var seen = new HashSet<string>();
                for (int k = 0; k < SurfaceDetail.CoatKinds.Length; k++)
                {
                    var c = d.Coats == null || d.Coats.Length <= k ? null : d.Coats[k];
                    string n = "surface.coats." + SurfaceDetail.CoatKinds[k];
                    if (c == null) { errors.Add(n + ": required"); continue; }
                    if (lib.Find(c.Material ?? "")?.Ground is not GroundProfile cg || !cg.BiomeTone || cg.Coat != k) errors.Add($"{n}.material '{c.Material}' must be a biome-tone ground material of coat {SurfaceDetail.CoatKinds[k]}");
                    foreach (var b in c.Biomes)
                        if (!seen.Add(b)) errors.Add($"{n}: biome '{b}' already has a coat");
                    Amp(errors, n + ".bumpAmp", c.BumpAmp);
                    Amp(errors, n + ".grainAmp", c.GrainAmp);
                    Amp(errors, n + ".featureAmp", c.FeatureAmp);
                    Amp(errors, n + ".albedoVar", c.AlbedoVar);
                    Amp(errors, n + ".roughness", c.Roughness);
                    Len(errors, n + ".featureWavelengthM", c.FeatureWavelengthM);
                    if (!(c.Parallax >= 0 && c.Parallax <= 2)) errors.Add($"{n}.parallax {c.Parallax} outside 0..2");
                }
                foreach (var (key, id) in new[] { ("shore.material", d.ShoreMaterial), ("shore.gravel", d.ShoreGravel), ("litter.needle", d.NeedleLitter), ("litter.leaf", d.LeafLitter), ("erupted.lava", d.FreshLava), ("erupted.oldLava", d.OldLava), ("erupted.ash", d.AshGround), ("erupted.scoria", d.ScoriaGround) })
                    if (lib.Find(id ?? "")?.Ground == null) errors.Add($"surface.{key} '{id}' must be a ground material");
                for (int k = 0; k < SurfaceDetail.StuccoKinds.Length; k++)
                {
                    var c = d.Stucco == null || d.Stucco.Length <= k ? null : d.Stucco[k];
                    string n = "surface.stucco." + SurfaceDetail.StuccoKinds[k];
                    if (c == null) { errors.Add(n + ": required"); continue; }
                    Amp(errors, n + ".stainAmp", c.StainAmp);
                    Amp(errors, n + ".grainAmp", c.GrainAmp);
                    if (lib.Kit != null && lib.Kit.TryGetValue(SurfaceDetail.StuccoKinds[k], out var skin) && skin?.Count > 0 && lib.Find(skin[0]) is { Daub: null }) errors.Add($"materials {skin[0]}: daub required, it is the wall of {n}");
                }
                var toned = new HashSet<string>();
                foreach (var t in d.Tones)
                {
                    if (!toned.Add(t.Biome)) errors.Add($"surface.tones: biome '{t.Biome}' listed twice");
                    Amp(errors, $"surface.tones.{t.Biome}.mottle", t.Mottle);
                    if (lib.Find(t.Coat) == null) errors.Add($"surface.tones.{t.Biome}.coat: unknown material '{t.Coat}'");
                }
            }
            if (lib.Liquids == null || lib.Liquids.Count == 0) errors.Add("liquids: required");
            else
            {
                if (lib.Liquids[0].Id != "water") errors.Add("liquids: first entry must be water");
                if (lib.Liquids.Count > LiquidDef.Max) errors.Add($"liquids: {lib.Liquids.Count} entries, at most {LiquidDef.Max}");
                if (lib.Liquids[0].Biomes.Count > 0) errors.Add("liquids: water is the default and takes no biomes");
                if (lib.TintSlots().Length > LiquidDef.TintSlots) errors.Add($"liquids: {lib.TintSlots().Length} biome tints, at most {LiquidDef.TintSlots}");
                var tinted = new HashSet<string>();
                foreach (var l in lib.Liquids)
                    foreach (var b in l.Biomes)
                        if (!tinted.Add(b)) errors.Add($"liquids: biome {b} tinted twice");
                for (int i = 0; i < lib.Liquids.Count; i++)
                {
                    var w = lib.Liquids[i];
                    string n = w.Id ?? "";
                    if (n.Length == 0) errors.Add($"liquids[{i}].id required");
                    if (lib.Liquid(n) != i) errors.Add($"liquids: duplicate id {n}");
                    if (!(w.ClarityM >= 0.1f && w.ClarityM <= 100)) errors.Add($"{n}.clarityM {w.ClarityM} outside 0.1..100");
                    if (!(w.ShoreM >= 0.01f && w.ShoreM <= 5)) errors.Add($"{n}.shoreM {w.ShoreM} outside 0.01..5");
                    if (!(w.OpaqueDepthM >= 0 && w.OpaqueDepthM <= 5)) errors.Add($"{n}.opaqueDepthM {w.OpaqueDepthM} outside 0..5");
                    if (!(w.FoamWidthM >= 0 && w.FoamWidthM <= 50)) errors.Add($"{n}.foamWidthM {w.FoamWidthM} outside 0..50");
                    Len(errors, n + ".waveScaleM", w.WaveScaleM);
                    Len(errors, n + ".swellScaleM", w.SwellScaleM);
                    if (!(w.WaveSpeed >= 0 && w.WaveSpeed <= 10)) errors.Add($"{n}.waveSpeed {w.WaveSpeed} outside 0..10");
                    if (!(w.FlowSpeed >= 0 && w.FlowSpeed <= 10)) errors.Add($"{n}.flowSpeed {w.FlowSpeed} outside 0..10");
                    Amp(errors, n + ".waveStrength", w.WaveStrength);
                    Amp(errors, n + ".swellStrength", w.SwellStrength);
                    Amp(errors, n + ".lakeSwell", w.LakeSwell);
                    if (!(w.RapidsSlope > 0 && w.RapidsSlope <= 1)) errors.Add($"{n}.rapidsSlope {w.RapidsSlope} outside 0..1");
                    if (!(w.BedFieldM >= 1 && w.BedFieldM <= 5000)) errors.Add($"{n}.bedFieldM {w.BedFieldM} outside 1..5000");
                    Amp(errors, n + ".silt", w.Silt);
                    Amp(errors, n + ".opacity", w.Opacity);
                    Amp(errors, n + ".viscosity", w.Viscosity);
                    Amp(errors, n + ".groundTint", w.GroundTint);
                    Amp(errors, n + ".bubbles", w.Bubbles);
                    Amp(errors, n + ".film", w.Film);
                    if (!(w.Emission >= 0 && w.Emission <= 8)) errors.Add($"{n}.emission {w.Emission} outside 0..8");
                    Amp(errors, n + ".roughness", w.Roughness);
                    Amp(errors, n + ".fall.sheetOpacity", w.SheetOpacity);
                    Amp(errors, n + ".fall.froth", w.Froth);
                    if (!(w.SprayAmount >= 0 && w.SprayAmount <= 2)) errors.Add($"{n}.fall.sprayAmount {w.SprayAmount} outside 0..2");
                    if (!(w.Spray >= 0 && w.Spray < LiquidDef.SprayNames.Length)) errors.Add($"{n}.fall.spray {w.Spray} unknown");
                    if (!(w.FallSpeed >= 0.05f && w.FallSpeed <= 4)) errors.Add($"{n}.fall.speed {w.FallSpeed} outside 0.05..4");
                }
            }
            return errors;
        }

        static void ValidateVariants(List<SurfaceVariant> variants, List<string> errors)
        {
            foreach (string use in SurfaceVariant.Uses)
                if (variants.FindAll(v => v.Id == use).Count != 1) errors.Add($"variants: exactly one '{use}' required");
            foreach (var v in variants)
            {
                string at = $"variants {v.Id}";
                if (Array.IndexOf(SurfaceVariant.Uses, v.Id) < 0) errors.Add($"{at}: nothing uses this id; known ids: {string.Join(", ", SurfaceVariant.Uses)}");
                if (v.PatternIndex < 0) errors.Add($"{at}: unknown pattern '{v.Pattern}'; known patterns: {string.Join(", ", SurfaceVariant.Patterns)}");
                Amp(errors, at + ": normal", v.Normal);
                Amp(errors, at + ": relief", v.Relief);
                if (!(Math.Abs(v.Roughness) <= SurfaceVariant.MaxRoughness)) errors.Add($"{at}: roughness {v.Roughness} outside -{SurfaceVariant.MaxRoughness}..{SurfaceVariant.MaxRoughness}");
                if (v.Tint == null || v.Tint.Length != 3 || !Array.TrueForAll(v.Tint, t => Math.Abs(t - 1) <= SurfaceVariant.MaxTint + 1e-4f))
                    errors.Add($"{at}: tint must be three multipliers within {1 - SurfaceVariant.MaxTint}..{1 + SurfaceVariant.MaxTint}");
            }
        }

        static void ValidateDaub(string n, LibraryMaterial m, List<string> errors)
        {
            void In(string key, float v, float lo, float hi) { if (!(v >= lo && v <= hi)) errors.Add($"{n}.{key} {v} outside {lo}..{hi}"); }
            var d = m.Daub;
            if (m.Stones != null) errors.Add($"{n}: a material has stones or a daub, not both");
            In("tileM", d.TileM, 0.5f, 4);
            In("waveMm", 1000 * d.Wave, 0, 10);
            In("roughness", d.Rough, 0.05f, 1);
            Amp(errors, n + ".grain", d.Grain);
            Amp(errors, n + ".tone", d.Tone);
            Amp(errors, n + ".pits", d.Pits);
            if (d.Straw is { } s)
            {
                In("straw.perM2", s.PerM2, 1, 4000);
                In("straw.lengthCm[0]", 100 * s.LengthMin, 0.2f, 20);
                In("straw.lengthCm[1]", 100 * s.LengthMax, 100 * s.LengthMin, 20);
                In("straw.widthMm[0]", 1000 * s.WidthMin, 0.3f, 20);
                In("straw.widthMm[1]", 1000 * s.WidthMax, 1000 * s.WidthMin, 20);
                In("straw.reliefMm", 1000 * s.Relief, 0, 10);
                Amp(errors, n + ".straw.bent", s.Bent);
                Amp(errors, n + ".straw.buried", s.Buried);
                if (s.Colors == null || s.Colors.Length == 0 || s.Colors.Length > StonePatterns.MaxColors || s.Shares?.Length != s.Colors.Length) errors.Add($"{n}.straw.palette: 1 to {StonePatterns.MaxColors} colours, each with a share");
            }
            if (d.Patches is { } p)
            {
                In("patches.sizeCm", 100 * p.Size, 1, 50);
                In("patches.depthMm", 1000 * p.Depth, 0, 20);
                In("patches.soft", p.Soft, 0.001f, 1);
                In("patches.plateCm", 100 * p.Plate, 0, 50);
                In("patches.roughness", p.Rough, 0.05f, 1);
                Amp(errors, n + ".patches.share", p.Share);
                Amp(errors, n + ".patches.ragged", p.Ragged);
                Amp(errors, n + ".patches.grain", p.Grain);
            }
            if (d.Cracks is { } c)
            {
                In("cracks.cellCm", 100 * c.Cell, 4, 100);
                In("cracks.widthMm", 1000 * c.Width, 0.1f, 20);
                In("cracks.stretch", c.Stretch, 0.2f, 5);
                Amp(errors, n + ".cracks.share", c.Share);
                Amp(errors, n + ".cracks.dark", c.Dark);
            }
        }

        static void ValidateWood(string n, LibraryMaterial m, List<string> errors)
        {
            void In(string key, float v, float lo, float hi) { if (!(v >= lo && v <= hi)) errors.Add($"{n}.{key} {v} outside {lo}..{hi}"); }
            var w = m.Wood;
            if (m.Stones != null || m.Daub != null || m.Masonry != null) errors.Add($"{n}: a material has stones, a daub, masonry or wood, only one of them");
            if (w.Kind < 0 || w.Kind >= Wood.Kinds.Length) errors.Add($"{n}.kind unknown; known kinds: {string.Join(", ", Wood.Kinds)}");
            if ((w.Kind == Wood.Hewn) != (w.Charred != null)) errors.Add($"{n}.char: the burnt strip shares the tile of the hewn wood, and only that one");
            In("tileM", w.TileM, 0.5f, 4);
            In("wideM", w.WideM, 0.25f, 2);
            In("lineMm", 1000 * w.Line, 2, 40);
            In("bendMm", 1000 * w.Bend, 0, 60);
            In("cracksPerM2", w.Cracks, 0, 60);
            In("crackMm", 1000 * w.CrackWidth, 1, 20);
            In("crackDeepMm", 1000 * w.CrackDepth, 0, 15);
            In("knotsPerM2", w.Knots, 0, 20);
            In("knotMm", 1000 * w.KnotSize, 4, 60);
            In("ridgeMm", 1000 * w.Ridge, 0, 3);
            In("boardCm", 100 * w.BoardM, 8, 60);
            In("boardLongM", w.BoardLongM, 0.8f, 8);
            In("gapMm", 1000 * w.GapM, 1, 15);
            Amp(errors, n + ".lines", w.Lines);
            Amp(errors, n + ".fibre", w.Fibre);
            Amp(errors, n + ".blotch", w.Blotch);
            Amp(errors, n + ".band", w.Band);
            Amp(errors, n + ".checks", w.Checks);
            Amp(errors, n + ".tone", w.Tone);
            if (w.Adze != null)
            {
                In("adze.longCm", 100 * w.Adze.Pitch, 2, 50);
                In("adze.wideCm", 100 * w.Adze.Wide, 2, 50);
                In("adze.deepMm", 1000 * w.Adze.Depth, 0, 15);
                Amp(errors, n + ".adze.edge", w.Adze.Edge);
            }
            if (w.Charred != null)
            {
                In("char.cellCm[0]", 100 * w.Charred.CellMin, 1, 20);
                In("char.cellCm[1]", 100 * w.Charred.CellMax, 100 * w.Charred.CellMin, 20);
                In("char.crackMm", 1000 * w.Charred.CrackWidth, 1, 15);
                In("char.deepMm", 1000 * w.Charred.Depth, 0, 15);
                Amp(errors, n + ".char.ash", w.Charred.Ash);
            }
        }

        static void ValidateMasonry(string n, LibraryMaterial m, List<string> errors)
        {
            void In(string key, float v, float lo, float hi) { if (!(v >= lo && v <= hi)) errors.Add($"{n}.{key} {v} outside {lo}..{hi}"); }
            var w = m.Masonry;
            if (m.Stones != null || m.Daub != null) errors.Add($"{n}: a material has stones, a daub or masonry, only one of them");
            if (w.Kind < 0 || w.Kind >= Masonry.Kinds.Length) errors.Add($"{n}.kind unknown; known kinds: {string.Join(", ", Masonry.Kinds)}");
            if (w.TileM != 1 && w.TileM != 2 && w.TileM != 4) errors.Add($"{n}.tileM {w.TileM} must be 1, 2 or 4, the steps that close over the shader's 16 m grid");
            if (!(w.BedM > 0) || Math.Abs(w.TileM / w.BedM - MathF.Round(w.TileM / w.BedM)) > 1e-4f) errors.Add($"{n}.bedM {w.BedM} must divide tileM {w.TileM}");
            In("bedM", w.BedM, 0.25f, 4);
            if (w.Step > 0 && (int)MathF.Round(w.TileM / w.BedM) % 2 != 0) errors.Add($"{n}.stepCm: a stepped bed needs an even number of beds in the tile");
            In("waverMm", 1000 * w.Waver, 0, 50);
            In("heightCm[0]", 100 * w.HeightMin, 3, 100);
            In("heightCm[1]", 100 * w.HeightMax, 100 * w.HeightMin, 100 * w.BedM);
            In("lengthCm[0]", 100 * w.LengthMin, 3, 200);
            In("lengthCm[1]", 100 * w.LengthMax, 100 * w.LengthMin, 50 * w.TileM);
            In("jointMm", 1000 * w.Joint, 1, 60);
            In("stepCm", 100 * w.Step, 0, 50 * w.BedM);
            In("slant", w.Slant, 0, 0.3f);
            In("chipsMm", 1000 * w.Chips, 0, 30);
            In("raggedMm", 1000 * w.Ragged, 0, 30);
            In("proudMm", 1000 * w.Proud, 0, 50);
            In("facet", w.Facet, 0, 3);
            In("roughness", w.Rough, 0.05f, 1);
            Amp(errors, n + ".jointVary", w.JointVary);
            Amp(errors, n + ".cut", w.Cut);
            Amp(errors, n + ".split", w.Split);
            Amp(errors, n + ".small", w.Small);
            Amp(errors, n + ".tooling", w.Tooling);
            Amp(errors, n + ".grain", w.Grain);
            Amp(errors, n + ".rim", w.Rim);
            Amp(errors, n + ".tone", w.Tone);
            Amp(errors, n + ".warm", w.Warm);
            if (w.Colors == null || w.Colors.Length == 0 || w.Colors.Length > StonePatterns.MaxColors || w.Shares?.Length != w.Colors.Length) errors.Add($"{n}.palette: 1 to {StonePatterns.MaxColors} colours, each with a share");
            if (w.Growths.Length > MasonryPatterns.MaxGrowths) errors.Add($"{n}.growths: at most {MasonryPatterns.MaxGrowths}");
            foreach (var g in w.Growths)
            {
                In("growths.sizeCm", 100 * g.Size, 1, 50);
                Amp(errors, n + ".growths.share", g.Share);
                Amp(errors, n + ".growths.stones", g.Stones);
            }
        }

        static void Amp(List<string> e, string name, float a)
        {
            if (!(a >= 0 && a <= 1)) e.Add($"{name} {a} outside 0..1");
        }

        static void Len(List<string> e, string name, float l)
        {
            if (!(l >= 0.01f && l <= 1000)) e.Add($"{name} {l} outside 0.01..1000");
        }

        static void Depth(List<string> e, string name, float d)
        {
            if (!(d >= 0 && d <= 2)) e.Add($"{name} {d} outside 0..2");
        }
    }

    public readonly struct FaultBlocks
    {
        readonly uint fs, ws;
        readonly float block, wander, throwM, zone;
        public readonly float Dip;

        public FaultBlocks(uint fs, uint ws, float block, float wander, float dip, float throwM, float zone)
        {
            this.fs = fs; this.ws = ws; this.block = block; this.wander = wander; Dip = dip; this.throwM = throwM; this.zone = Math.Max(zone, 1e-4f);
        }

        static float Unit(uint h) => (h >> 8) * (1f / 16777216f);

        void Site(int cx, int cy, out float px, out float py)
        {
            uint h = Noise.Hash(fs, cx, cy);
            px = cx + 0.15f + 0.7f * Unit(h);
            py = cy + 0.15f + 0.7f * Unit(Noise.Hash(h, 1, 7));
        }

        float Plane(int bx, int by, float cx, float cy, float x, float y)
        {
            uint k = Noise.Hash(fs ^ 0x85EBCA6Bu, bx, by);
            float ax = 2f * Unit(Noise.Hash(k, 2, 0)) - 1f, az = 2f * Unit(Noise.Hash(k, 3, 0)) - 1f, len = (float)Math.Sqrt(ax * ax + az * az) + 1e-6f;
            float amt = Dip * (0.25f + 0.75f * Unit(Noise.Hash(k, 4, 0))) / len;
            return throwM * (2f * Unit(k) - 1f) + amt * (ax * (x - cx * block) + az * (y - cy * block));
        }

        public float Offset(float x, float y, out int bx, out int by)
        {
            float wl = 1f / block;
            float gx = (x + wander * Noise.Fbm(ws, x * wl, y * wl, 2)) * wl, gy = (y + wander * Noise.Fbm(ws ^ 0x9E3779B9u, x * wl, y * wl, 2)) * wl;
            int ix = (int)Math.Floor(gx), iy = (int)Math.Floor(gy);
            bx = ix; by = iy;
            float best = float.MaxValue;
            for (int dj = -2; dj <= 2; dj++)
                for (int di = -2; di <= 2; di++)
                {
                    Site(ix + di, iy + dj, out float px, out float py);
                    float d = (float)Math.Sqrt((gx - px) * (gx - px) + (gy - py) * (gy - py));
                    if (d >= best) continue;
                    best = d; bx = ix + di; by = iy + dj;
                }
            float sum = 0, acc = 0;
            for (int dj = -2; dj <= 2; dj++)
                for (int di = -2; di <= 2; di++)
                {
                    Site(ix + di, iy + dj, out float px, out float py);
                    float t = 1f - ((float)Math.Sqrt((gx - px) * (gx - px) + (gy - py) * (gy - py)) - best) / zone;
                    if (t <= 0) continue;
                    float wgt = t * t * (3f - 2f * t);
                    sum += wgt;
                    acc += wgt * Plane(ix + di, iy + dj, px, py, x, y);
                }
            return acc / sum;
        }
    }
}
