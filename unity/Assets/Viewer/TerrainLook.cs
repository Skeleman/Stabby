using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Stabby.World;
using Unity.Collections;
using Unity.Mathematics;
using UnityEngine;
using UnityEngine.Experimental.Rendering;

namespace Stabby.Viewer
{
    public sealed class StrataLook
    {
        public float[] Offsets;
        public float3[] Bands;
        public float[] Hardness;
        public float PeriodM;
        public float[] BedTable;
        public int BedN;
        public uint FaciesSeed;
        public byte[] RockTone, RockMass, Wall;
        public byte[][] GroundIds;
        public ushort[] NoiseG, NoiseV;
        public float[] WaterLevel, WaterAtlas;
        public TileAtlas WaterTiles;
        public BeachCover Beach;
        public CanopyCover Canopy;
        public BareCover Cover;
        public int N, RockToneN, WallN;
        public float CellM;
        public Vector4 Surface, Detail, Wobble, RockA, RockB, RockC, Look, CoatRough, MassKey;
        public Vector4[] Pattern, Tones;
        public Vector4[] CoatA, CoatB;
        public Vector4[] Liquids;
        public Vector4 Tints;
        public Vector4[] Sinter, Walls;
        public Vector4[] VariantA, VariantB;
        public Vector4[] Kit, KitSrgb, Stucco, Grime;
        public Vector4[] RoadA, RoadB, RoadC, RoadD;
    }

    public sealed class BareCover
    {
        public float[] Table;
        public byte[] Atlas;
        public int N, Tile, Across, Per, Side;

        public float At(float gx, float gy)
        {
            float k = Table[TerrainLook.CoverTile(ref gx, ref gy, N, Tile, Across)];
            if (k < 0.5f) return k < -0.5f ? 0 : 1;
            int a = TerrainLook.CoverTexel(k, gx, gy, Tile, Per, Side, out float tx, out float ty);
            return TerrainLook.BareAt(Atlas[a], Atlas[a + 1], Atlas[a + Side], Atlas[a + Side + 1], tx, ty);
        }
    }

    public sealed class BeachCover
    {
        public TileAtlas Tiles;
        public float[] Atlas;

        public BeachCover(GeneratedWorld w, float[] beach)
        {
            Tiles = new TileAtlas(w.Config.Size, w.Config.CellMeters, i => WaterQuery.ShoreTile(0, beach[i]));
            Atlas = new float[Tiles.Side * Tiles.Side];
            Tiles.Fill((at, i) => Atlas[at] = beach[i]);
        }

        public float At(float gx, float gy)
        {
            float k = Tiles.Table[TerrainLook.CoverTile(ref gx, ref gy, Tiles.N, Tiles.Tile, Tiles.Across)];
            if (k < 0.5f) return -k;
            int a = TerrainLook.CoverTexel(k, gx, gy, Tiles.Tile, Tiles.Per, Tiles.Side, out float tx, out float ty);
            return TerrainLook.Bilinear(Atlas[a], Atlas[a + 1], Atlas[a + Tiles.Side], Atlas[a + Tiles.Side + 1], tx, ty);
        }
    }

    public sealed class CanopyCover
    {
        public TileAtlas Tiles;
        public byte[] Atlas;

        public CanopyCover(GeneratedWorld w, byte[] forest)
        {
            Tiles = new TileAtlas(w.Config.Size, w.Config.CellMeters, i => SurfaceDetail.CanopyTile(forest, i));
            Atlas = new byte[Tiles.Side * Tiles.Side * 4];
            Tiles.Fill((at, i) => { for (int c = 0; c < 3; c++) Atlas[4 * at + c] = forest[4 * i + c]; });
        }

        public float At(int x, int y)
        {
            float gx = x, gy = y, k = Tiles.Table[TerrainLook.CoverTile(ref gx, ref gy, Tiles.N, Tiles.Tile, Tiles.Across)];
            if (k < 0.5f) return ((int)-k & 255) + ((int)-k >> 8 & 255);
            int a = 4 * TerrainLook.CoverTexel(k, gx, gy, Tiles.Tile, Tiles.Per, Tiles.Side, out _, out _);
            return Atlas[a] + Atlas[a + 1];
        }
    }

    public sealed class FieldLook : IDisposable
    {
        public int Res, N;
        public float TexelM, CellM;
        public NativeArray<ushort>[] Slopes;
        public NativeArray<float>[] Bed;
        public NativeArray<byte> Biome, PlumeAtlas, BareAtlas;
        public NativeArray<float> StrataOff, PlumeTable, BareTable;
        public TileAtlas PlumeTiles;
        public int BareTile, BareAcross, BarePer, BareSide;
        public Vector4[] Palette, GroundC, GroundP, GroundR, GroundF;
        public Vector4 CaveGround;

        public void Dispose()
        {
            if (Slopes != null) foreach (var m in Slopes) if (m.IsCreated) m.Dispose();
            if (Bed != null) foreach (var m in Bed) if (m.IsCreated) m.Dispose();
            if (Biome.IsCreated) Biome.Dispose();
            if (StrataOff.IsCreated) StrataOff.Dispose();
            if (PlumeAtlas.IsCreated) PlumeAtlas.Dispose();
            if (PlumeTable.IsCreated) PlumeTable.Dispose();
            if (BareAtlas.IsCreated) BareAtlas.Dispose();
            if (BareTable.IsCreated) BareTable.Dispose();
            Slopes = null;
            Bed = null;
        }
    }

    public static class TerrainLook
    {
        public const float BandStepM = 1f;

        public const int FieldTexelsPerCell = 4, FieldMax = 2048;

        public static float FadeScale = 1f;

        static Texture2D strataTexture, bedTexture, patternTexture, forestTexture, canopyTable, canopyTexture, levelTable, levelTexture, rockToneTexture, rockMassTexture, wallTexture, noiseG, noiseV;

        public static CanopyCover Canopy;
        public static int ForestBuilds;
        public static float ForestCellM;

        public static float3 Sand => new float3(0.78f, 0.72f, 0.60f);

        public static float3 ToLinear(float3 c) => math.select(math.pow((c + 0.055f) / 1.055f, 2.4f), c / 12.92f, c <= 0.04045f);

        public static float3 Unpack(uint u) => new float3((u >> 16) & 255, (u >> 8) & 255, u & 255) / 255f;

        public static float4 Shade(float3 biome, float h, float beach, float bare)
        {
            if (h <= 0) return new float4(ToLinear(math.lerp(Sand, Sand * 0.6f, math.saturate(-h / 30f))), 0);
            float shore = math.smoothstep(2.8f, 1.2f, h) * beach;
            var c = math.lerp(biome, Sand, shore);
            return new float4(ToLinear(c), bare * (1 - shore));
        }

        public static int CoverTile(ref float gx, ref float gy, int n, int tile, int across)
        {
            gx = math.clamp(gx, 0, n - 1);
            gy = math.clamp(gy, 0, n - 1);
            int cx = (int)(gx / tile), cy = (int)(gy / tile);
            gx -= cx * tile;
            gy -= cy * tile;
            return cy * across + cx;
        }

        public static int CoverTexel(float k, float lx, float ly, int tile, int per, int side, out float tx, out float ty)
        {
            int s = (int)k - 1, ix = math.min((int)lx, tile - 1), iy = math.min((int)ly, tile - 1);
            tx = lx - ix;
            ty = ly - iy;
            return (s / per * (tile + 1) + iy) * side + s % per * (tile + 1) + ix;
        }

        public static BareCover Cover(GeneratedWorld w, byte[] bare, float[] level)
        {
            int n = w.Config.Size;
            var height = w.Height;
            bool full = bare != null && bare.Length == n * n;
            byte At(int i) => level[i] > height[i] ? (byte)0 : full ? bare[i] : (byte)255;
            var tiles = new TileAtlas(n, w.Config.CellMeters, i => At(i) switch { 255 => 0, 0 => -1, _ => 1 });
            var atlas = new byte[tiles.Side * tiles.Side];
            tiles.Fill((at, i) => atlas[at] = At(i));
            return new BareCover { Table = tiles.Table, Atlas = atlas, N = n, Tile = tiles.Tile, Across = tiles.Across, Per = tiles.Per, Side = tiles.Side };
        }

        public static float BareAt(byte b00, byte b10, byte b01, byte b11, float tx, float ty) => Bilinear(b00, b10, b01, b11, tx, ty) * (1f / 255f);

        static Vector4 Swell(SwellParams p) => new Vector4(p.Height, p.Length, p.ShorePeriod, p.ShoreHeight);

        static Vector4[] KitGrimeSheen(MaterialLibrary lib)
        {
            var g = lib.KitGrime();
            var h = lib.KitSheen();
            var v = new Vector4[g.Length];
            for (int i = 0; i < v.Length; i++) v[i] = new Vector4(g[i], h[i], 0, 0);
            return v;
        }

        static Texture2D NoiseTexture(string name, ushort[] chain)
        {
            var t = new Texture2D(NoiseTextures.Side, NoiseTextures.Side, TextureFormat.RGBAHalf, NoiseTextures.Mips, true) { name = name, wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear };
            for (int k = 0; k < NoiseTextures.Mips; k++) t.SetPixelData(chain, k, NoiseTextures.MipOffset(k));
            t.Apply(false, true);
            return t;
        }

        public static void ApplyStrata(StrataLook s)
        {
            foreach (string _ in StrataSteps(s)) { }
        }

        public static IEnumerable<string> StrataSteps(StrataLook s)
        {
            if (strataTexture == null) strataTexture = new Texture2D(s.Bands.Length, 1, TextureFormat.RGBA32, true, true) { name = "Strata", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            else strataTexture.Reinitialize(s.Bands.Length, 1);
            var px = new Color32[s.Bands.Length];
            for (int k = 0; k < px.Length; k++)
            {
                var c = ToLinear(s.Bands[k]) * 255f;
                px[k] = new Color32((byte)c.x, (byte)c.y, (byte)c.z, (byte)math.round(s.Hardness[k] * 255f));
            }
            strataTexture.SetPixels32(px);
            strataTexture.Apply(true);
            if (patternTexture == null) patternTexture = new Texture2D(s.Bands.Length, 1, TextureFormat.RGBA32, false, true) { name = "RockPattern", wrapModeU = TextureWrapMode.Clamp, wrapModeV = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            else patternTexture.Reinitialize(s.Bands.Length, 1);
            var pp = new Color32[s.Pattern.Length];
            for (int k = 0; k < pp.Length; k++)
            {
                var v = s.Pattern[k] * 255f;
                pp[k] = new Color32((byte)math.round(v.x), (byte)math.round(v.y), (byte)math.round(v.z), (byte)math.round(v.w));
            }
            patternTexture.SetPixels32(pp);
            patternTexture.Apply(false);
            if (bedTexture == null) bedTexture = new Texture2D(s.BedN, 2, TextureFormat.RGBAFloat, false, true) { name = "BedTable", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            else bedTexture.Reinitialize(s.BedN, 2);
            bedTexture.SetPixelData(s.BedTable, 0);
            bedTexture.Apply(false);
            yield return "strata bands";
            yield return "strata coats";
            if (forestTexture != null) UnityEngine.Object.Destroy(forestTexture);
            forestTexture = new Texture2D(s.N, s.N, TextureFormat.Alpha8, s.GroundIds.Length, true) { name = "Forest", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            for (int k = 0; k < s.GroundIds.Length; k++) forestTexture.SetPixelData(s.GroundIds[k], k);
            if (canopyTable != null) UnityEngine.Object.Destroy(canopyTable);
            if (canopyTexture != null) UnityEngine.Object.Destroy(canopyTexture);
            var canopy = s.Canopy.Tiles;
            canopyTable = new Texture2D(canopy.Across, canopy.Across, TextureFormat.RFloat, false, true) { name = "Canopy tiles", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            canopyTable.SetPixelData(canopy.Table, 0);
            canopyTable.Apply(false, true);
            canopyTexture = new Texture2D(canopy.Side, canopy.Side, TextureFormat.RGBA32, false, true) { name = "Canopy", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            canopyTexture.SetPixelData(s.Canopy.Atlas, 0);
            canopyTexture.Apply(false, true);
            Canopy = s.Canopy;
            ForestCellM = s.CellM;
            ForestBuilds++;
            forestTexture.Apply(false, true);
            yield return "strata forest";
            if (rockToneTexture != null) UnityEngine.Object.Destroy(rockToneTexture);
            rockToneTexture = new Texture2D(s.RockToneN, s.RockToneN, TextureFormat.RGBA32, false, true) { name = "RockTones", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            rockToneTexture.SetPixelData(s.RockTone, 0);
            rockToneTexture.Apply(false, true);
            Shader.SetGlobalTexture("_StabbyRockTone", rockToneTexture);
            if (rockMassTexture != null) UnityEngine.Object.Destroy(rockMassTexture);
            rockMassTexture = new Texture2D(s.RockToneN, s.RockToneN, TextureFormat.RG16, false, true) { name = "RockMass", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            rockMassTexture.SetPixelData(s.RockMass, 0);
            rockMassTexture.Apply(false, true);
            Shader.SetGlobalTexture("_StabbyRockMass", rockMassTexture);
            if (wallTexture != null) UnityEngine.Object.Destroy(wallTexture);
            wallTexture = new Texture2D(s.WallN, s.WallN, TextureFormat.RGBA32, false, true) { name = "WallDetail", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            wallTexture.SetPixelData(s.Wall, 0);
            wallTexture.Apply(false, true);
            Shader.SetGlobalTexture("_StabbyWallDetail", wallTexture);
            Shader.SetGlobalVectorArray("_StabbyWall", s.Walls);
            yield return "strata tones";
            if (noiseG == null && s.NoiseG != null)
            {
                noiseG = NoiseTexture("NoiseGradient", s.NoiseG);
                noiseV = NoiseTexture("NoiseValue", s.NoiseV);
            }
            Shader.SetGlobalTexture("_StabbyNoiseG", noiseG);
            Shader.SetGlobalTexture("_StabbyNoiseV", noiseV);
            Shader.SetGlobalVector("_StabbyNoiseTex", new Vector4(NoiseTextures.Cells, 1f / NoiseTextures.Cells, 0.5f / NoiseTextures.Side, NoiseTextures.TexelsPerCell));
            yield return "strata noise";
            Shader.SetGlobalTexture("_StabbyStrata", strataTexture);
            Shader.SetGlobalTexture("_StabbyRockPat", patternTexture);
            Shader.SetGlobalTexture("_StabbyBedTable", bedTexture);
            Shader.SetGlobalInteger("_StabbyFaciesSeed", unchecked((int)s.FaciesSeed));
            Shader.SetGlobalVector("_StabbyFacies", new Vector4(1f / Geology.FaciesM, Geology.FaciesLo, 1f / (Geology.FaciesHi - Geology.FaciesLo), s.BedN));
            Shader.SetGlobalVector("_StabbyBedRun", new Vector4(1f / Geology.RunM, Geology.RunLo, 1f / (Geology.RunHi - Geology.RunLo), 0f));
            Shader.SetGlobalVector("_StabbyMassKey", s.MassKey);
            Shader.SetGlobalTexture("_StabbyForest", forestTexture);
            Shader.SetGlobalTexture("_StabbyCanopyTable", canopyTable);
            Shader.SetGlobalTexture("_StabbyCanopyAtlas", canopyTexture);
            Shader.SetGlobalVector("_StabbyCanopyUV", new Vector4(s.N, s.N - 1, canopy.Tile, canopy.Per));
            Shader.SetGlobalVectorArray("_StabbyTones", s.Tones);
            if (levelTexture != null) UnityEngine.Object.Destroy(levelTexture);
            if (levelTable != null) UnityEngine.Object.Destroy(levelTable);
            var tiles = s.WaterTiles;
            levelTable = new Texture2D(tiles.Across, tiles.Across, TextureFormat.RFloat, false, true) { name = "WaterLevel tiles", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            levelTable.SetPixelData(tiles.Table, 0);
            levelTable.Apply(false, true);
            levelTexture = new Texture2D(tiles.Side, tiles.Side, TextureFormat.RGFloat, false, true) { name = "WaterLevel", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
            levelTexture.SetPixelData(s.WaterAtlas, 0);
            levelTexture.Apply(false, true);
            yield return "strata water level";
            Shader.SetGlobalTexture("_StabbyWaterTable", levelTable);
            Shader.SetGlobalTexture("_StabbyWaterAtlas", levelTexture);
            Shader.SetGlobalVector("_StabbyWaterUV", new Vector4(1f / s.CellM, s.N - 1, tiles.Tile, tiles.Per));
            Shader.SetGlobalFloat("_StabbyStrataPeriod", s.PeriodM);
            Shader.SetGlobalVector("_StabbyCoatUV", new Vector4(1f / (s.CellM * s.N), 0.5f / s.N, 0, 0));
            Shader.SetGlobalVector("_StabbySurface", new Vector4(s.Surface.x * FadeScale, s.Surface.y, s.Surface.z, s.Surface.w));
            Shader.SetGlobalVector("_StabbyDetail", s.Detail);
            Shader.SetGlobalVector("_StabbyStrataWobble", s.Wobble);
            Shader.SetGlobalVector("_StabbyRockA", s.RockA);
            Shader.SetGlobalVector("_StabbyRockB", s.RockB);
            Shader.SetGlobalVector("_StabbyRockC", s.RockC);
            Shader.SetGlobalVector("_StabbyLook", s.Look);
            Shader.SetGlobalVector("_StabbyCoatRough", s.CoatRough);
            Shader.SetGlobalVectorArray("_StabbyCoatA", s.CoatA);
            Shader.SetGlobalVectorArray("_StabbyCoatB", s.CoatB);
            Shader.SetGlobalVectorArray("_StabbyLiquid", s.Liquids);
            Shader.SetGlobalVector("_StabbySwellSea", Swell(WaterSwell.Sea));
            Shader.SetGlobalVector("_StabbySwellLake", Swell(WaterSwell.Lake));
            Shader.SetGlobalVector("_StabbyTintSlot", s.Tints);
            Shader.SetGlobalVector("_StabbySinterA", s.Sinter[0]);
            Shader.SetGlobalVector("_StabbySinterB", s.Sinter[1]);
            Shader.SetGlobalVector("_StabbySinterC", s.Sinter[2]);
            Shader.SetGlobalVector("_StabbyMudSurface", s.Sinter[3]);
            Shader.SetGlobalVector("_StabbyMudClay", s.Sinter[4]);
            Shader.SetGlobalVector("_StabbyMudGrey", s.Sinter[5]);
            Shader.SetGlobalVector("_StabbyPeatWet", s.Sinter[6]);
            Shader.SetGlobalVector("_StabbyPeatDark", s.Sinter[7]);
            Shader.SetGlobalVector("_StabbyPeatFibre", s.Sinter[8]);
            Shader.SetGlobalVectorArray("_StabbyVariantA", s.VariantA);
            Shader.SetGlobalVectorArray("_StabbyVariantB", s.VariantB);
            Shader.SetGlobalVector("_StabbyIce", s.Sinter[9]);
            Shader.SetGlobalVector("_StabbyRoad", s.Sinter[10]);
            Shader.SetGlobalVector("_StabbyRut", s.Sinter[11]);
            Shader.SetGlobalVector("_StabbyObsidian", s.Sinter[12]);
            Shader.SetGlobalVector("_StabbyFertile", s.Sinter[13]);
            Shader.SetGlobalVector("_StabbyFertileDamp", s.Sinter[14]);
            Shader.SetGlobalVectorArray("_StabbyKit", s.Kit);
            Shader.SetGlobalVectorArray("_StabbyKitSrgb", s.KitSrgb);
            Shader.SetGlobalVectorArray("_StabbyStucco", s.Stucco);
            Shader.SetGlobalVectorArray("_StabbyGrime", s.Grime);
            Shader.SetGlobalVectorArray("_StabbyRoadA", s.RoadA);
            Shader.SetGlobalVectorArray("_StabbyRoadB", s.RoadB);
            Shader.SetGlobalVectorArray("_StabbyRoadC", s.RoadC);
            Shader.SetGlobalVectorArray("_StabbyRoadD", s.RoadD);
            Shader.SetGlobalVector("_StabbyRoadHalf", new Vector4(ObjectField.TrailHalfM, ObjectField.RoadHalfM, 0, 0));
        }

        public static float3 Bilinear(float3 a, float3 b, float3 c, float3 d, float tx, float ty) =>
            math.lerp(math.lerp(a, b, tx), math.lerp(c, d, tx), ty);

        public static float Bilinear(float a, float b, float c, float d, float tx, float ty) =>
            math.lerp(math.lerp(a, b, tx), math.lerp(c, d, tx), ty);

        public static float3 BaseColor(GeneratedWorld w, IReadOnlyList<BiomeDef> defs, int i) =>
            w.Sea[i] ? Sand : Unpack(w.Biome != null && w.Biome[i] >= 0 ? defs[w.Biome[i]].Color : NoBiomeSoil);

        public static float3[] BaseColors(GeneratedWorld w, IReadOnlyList<BiomeDef> defs)
        {
            var l = w.Config.LookLayout;
            var colors = new float3[l.Count];
            for (int j = 0; j < l.M; j++)
                for (int k = 0; k < l.M; k++) colors[j * l.M + k] = BaseColor(w, defs, l.Stride * j * l.N + l.Stride * k);
            return colors;
        }

        public static void NodeCell(float g, int stride, int m, out int i0, out float t)
        {
            float u = math.clamp(g / stride, 0, m - 1);
            i0 = math.min((int)u, m - 2);
            t = u - i0;
        }

        public const int PaletteMax = 32;
        public const uint NoBiomeSoil = 0x857560u;

        public static Vector4[] Palette(MaterialLibrary lib, IReadOnlyList<BiomeDef> defs)
        {
            if (defs.Count + 2 > PaletteMax) throw new InvalidOperationException($"{defs.Count} biomes exceed the {PaletteMax - 2} terrain palette slots");
            var table = new Vector4[PaletteMax];
            float3 fallback = Unpack(NoBiomeSoil);
            table[0] = new Vector4(Sand.x, Sand.y, Sand.z, 0);
            for (int k = 1; k < PaletteMax; k++) table[k] = new Vector4(fallback.x, fallback.y, fallback.z, 0);
            for (int b = 0; b < defs.Count; b++)
            {
                var coat = lib?.Find(lib.Surface?.ToneOf(defs[b].Id)?.Coat ?? "");
                float3 c = Unpack(coat != null ? coat.Color : defs[b].Color);
                table[2 + b] = new Vector4(c.x, c.y, c.z, 0);
            }
            return table;
        }

        const int GroundMips = 3;
        const string CaveGroundId = "gravel";

        public static void Ground(MaterialLibrary lib, out Vector4[] c, out Vector4[] p, out Vector4[] r, out Vector4[] f)
        {
            int m = SurfaceDetail.MaxGround;
            c = new Vector4[m];
            p = new Vector4[m];
            r = new Vector4[m];
            f = new Vector4[m];
            var table = lib?.GroundTable();
            for (int i = 0; i < m; i++)
            {
                var mat = table != null && i < table.Count ? table[i] : null;
                var gp = mat?.Ground;
                if (gp == null) { p[i] = new Vector4(-1, 1, 0.85f, 1); r[i] = new Vector4(0, 0, 0.9f, 0); continue; }
                float3 rgb = ToLinear(Unpack(mat.Color));
                int under = gp.Under == null ? 0 : table.FindIndex(u => u.Id == gp.Under) + 1;
                c[i] = new Vector4(rgb.x, rgb.y, rgb.z, gp.Coat + 4 * gp.Family + (gp.BiomeTone ? 16 : 0) + 32 * under);
                p[i] = new Vector4(gp.Grain, gp.Normal, gp.Roughness, gp.Wet);
                r[i] = new Vector4(gp.Rock, 0.1f * gp.CoverOrder, gp.Repose, gp.LeafShare);
                f[i] = new Vector4(gp.FarStreak, gp.FarPatch, gp.Coverage, gp.Edge + 4 * Mathf.Round(gp.Warp * 15) + 64 * Mathf.Round(gp.OwnStone * 15) + 1024 * Mathf.Round(gp.Clods * 15) + 16384 * Mathf.Round(gp.Blocks * 15));
            }
        }

        public static int PaletteSlot(GeneratedWorld w, int i) => BiomeBorder.CellCode(w, i) & (1 << BiomeBorder.SlotBits) - 1;

        public static Vector4[] Tones(SurfaceDetail d, string[] zones)
        {
            var px = d.ZoneTones(zones);
            var t = new Vector4[BiomeBorder.CellCodes];
            for (int z = 0; z < zones.Length; z++) t[BiomeBorder.CodeOf(z)] = new Vector4(px[4 * z], px[4 * z + 1], px[4 * z + 2], px[4 * z + 3]) / 255f;
            return t;
        }

        static NativeArray<T> Native<T>(int length) where T : struct => new NativeArray<T>(length, Allocator.Persistent, NativeArrayOptions.UninitializedMemory);

        public static int FieldRes(int n) => Math.Min(FieldMax, (n - 1) * FieldTexelsPerCell + 1);

        public static float FieldCells(int n) => (n - 1f) / (FieldRes(n) - 1);

        public static FieldLook Field(NativeArray<float> h, GeneratedWorld w, IReadOnlyList<BiomeDef> defs, MaterialLibrary lib, float[] offsets, BareCover cover)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            int res = FieldRes(n);
            float tm = FieldCells(n) * cm;
            var bed = new List<NativeArray<float>> { h };
            var mips = new List<NativeArray<ushort>>();
            var level = default(NativeArray<float2>);
            var biome = default(NativeArray<byte>);
            var strata = default(NativeArray<float>);
            try
            {
                level = Native<float2>(res * res);
                var top = level;
                Parallel.For(0, res, k =>
                {
                    ReadOnlySpan<float> hs = h.AsReadOnlySpan();
                    var ls = top.AsSpan();
                    int k0 = Math.Max(k - 1, 0), k1 = Math.Min(k + 1, res - 1);
                    for (int i = 0; i < res; i++)
                    {
                        int i0 = Math.Max(i - 1, 0), i1 = Math.Min(i + 1, res - 1);
                        ls[k * res + i] = new float2((hs[k * res + i1] - hs[k * res + i0]) / ((i1 - i0) * tm), (hs[k1 * res + i] - hs[k0 * res + i]) / ((k1 - k0) * tm));
                    }
                });
                for (int size = res, prev = res; ; prev = size, size = Math.Max(1, size >> 1))
                {
                    if (size != prev)
                    {
                        int p = prev, cur = size;
                        var src = level;
                        var dst = Native<float2>(cur * cur);
                        Parallel.For(0, cur, k =>
                        {
                            ReadOnlySpan<float2> ss = src.AsReadOnlySpan();
                            var ds = dst.AsSpan();
                            int k0 = Math.Min(2 * k, p - 1), k1 = Math.Min(2 * k + 1, p - 1);
                            for (int i = 0; i < cur; i++)
                            {
                                int i0 = Math.Min(2 * i, p - 1), i1 = Math.Min(2 * i + 1, p - 1);
                                ds[k * cur + i] = 0.25f * (ss[k0 * p + i0] + ss[k0 * p + i1] + ss[k1 * p + i0] + ss[k1 * p + i1]);
                            }
                        });
                        level.Dispose();
                        level = dst;
                    }
                    var px = Native<ushort>(level.Length * 2);
                    mips.Add(px);
                    var lv = level;
                    int side = size;
                    Parallel.For(0, side, k =>
                    {
                        ReadOnlySpan<float2> ls = lv.AsReadOnlySpan();
                        var ps = px.AsSpan();
                        for (int q = k * side, end = q + side; q < end; q++) { ps[2 * q] = (ushort)math.f32tof16(ls[q].x); ps[2 * q + 1] = (ushort)math.f32tof16(ls[q].y); }
                    });
                    if (size == 1) break;
                }
                level.Dispose();
                var palette = Palette(lib, defs);
                Ground(lib, out var gc, out var gpr, out var grr, out var gfr);
                biome = Native<byte>(n * n);
                strata = new NativeArray<float>(offsets, Allocator.Persistent);
                var bo = biome;
                Parallel.For(0, n, y =>
                {
                    var bs = bo.AsSpan();
                    for (int q = y * n, end = q + n; q < end; q++) bs[q] = (byte)BiomeBorder.CellCode(w, q);
                });
                Mips(bed, res);
                var plume = WaterQuery.Plume(w, WaterQuery.Mouths(w));
                var tiles = new TileAtlas(n, cm, i => WaterQuery.PlumeTile(plume, i));
                var plumes = new byte[4 * tiles.Side * tiles.Side];
                tiles.Fill((at, i) => Buffer.BlockCopy(plume, 4 * i, plumes, 4 * at, 4));
                var look = new FieldLook { PlumeTiles = tiles, Res = res, N = n, TexelM = tm, CellM = cm, Slopes = mips.ToArray(), Bed = bed.ToArray(), Biome = biome, StrataOff = strata, Palette = palette, GroundC = gc, GroundP = gpr, GroundR = grr, GroundF = gfr, CaveGround = new Vector4(Math.Max(0, lib?.GroundTable().FindIndex(g => g.Id == CaveGroundId) ?? 0), 0, 0, 0) };
                look.PlumeTable = new NativeArray<float>(tiles.Table, Allocator.Persistent);
                look.PlumeAtlas = new NativeArray<byte>(plumes, Allocator.Persistent);
                look.BareTable = new NativeArray<float>(cover.Table, Allocator.Persistent);
                look.BareAtlas = new NativeArray<byte>(cover.Atlas, Allocator.Persistent);
                look.BareTile = cover.Tile;
                look.BareAcross = cover.Across;
                look.BarePer = cover.Per;
                look.BareSide = cover.Side;
                return look;
            }
            catch
            {
                if (level.IsCreated) level.Dispose();
                new FieldLook { Slopes = mips.ToArray(), Bed = bed.ToArray(), Biome = biome, StrataOff = strata }.Dispose();
                throw;
            }
        }

        static void Mips(List<NativeArray<float>> mips, int res)
        {
            for (int p = res; p > 1;)
            {
                int cur = Math.Max(1, p >> 1), prev = p;
                var src = mips[mips.Count - 1];
                var dst = Native<float>(cur * cur);
                mips.Add(dst);
                Parallel.For(0, cur, k =>
                {
                    ReadOnlySpan<float> ss = src.AsReadOnlySpan();
                    var ds = dst.AsSpan();
                    int k0 = Math.Min(2 * k, prev - 1), k1 = Math.Min(2 * k + 1, prev - 1);
                    for (int i = 0; i < cur; i++)
                    {
                        int i0 = Math.Min(2 * i, prev - 1), i1 = Math.Min(2 * i + 1, prev - 1);
                        ds[k * cur + i] = 0.25f * (ss[k0 * prev + i0] + ss[k0 * prev + i1] + ss[k1 * prev + i0] + ss[k1 * prev + i1]);
                    }
                });
                p = cur;
            }
        }

        public static void CreateField(FieldLook f)
        {
            if (slopeField != null) UnityEngine.Object.Destroy(slopeField);
            if (bedField != null) UnityEngine.Object.Destroy(bedField);
            if (biomeField != null) UnityEngine.Object.Destroy(biomeField);
            if (strataOffField != null) UnityEngine.Object.Destroy(strataOffField);
            if (plumeTable != null) UnityEngine.Object.Destroy(plumeTable);
            if (plumeAtlas != null) UnityEngine.Object.Destroy(plumeAtlas);
            if (bareTable != null) UnityEngine.Object.Destroy(bareTable);
            if (bareAtlas != null) UnityEngine.Object.Destroy(bareAtlas);
            slopeField = Field("Slopes", f.Res, GraphicsFormat.R16G16_SFloat, f.Slopes.Length, FilterMode.Trilinear, 4);
            bedField = Field("Bed", f.Res, GraphicsFormat.R32_SFloat, f.Bed.Length, FilterMode.Trilinear, 1);
            biomeField = Field("Biomes", f.N, GraphicsFormat.R8_UNorm, 1, FilterMode.Point, 1);
            strataOffField = Field("Strata offsets", f.N, GraphicsFormat.R32_SFloat, 1, FilterMode.Bilinear, 1);
            Shader.SetGlobalTexture("_StabbySlope", slopeField);
            Shader.SetGlobalTexture("_StabbyBed", bedField);
            Shader.SetGlobalTexture("_StabbyBiome", biomeField);
            Shader.SetGlobalTexture("_StabbyStrataOff", strataOffField);
            plumeTable = Field("Plume tiles", f.PlumeTiles.Across, GraphicsFormat.R32_SFloat, 1, FilterMode.Point, 1);
            plumeAtlas = Field("Plume atlas", f.PlumeTiles.Side, GraphicsFormat.R8G8B8A8_UNorm, 1, FilterMode.Bilinear, 1);
            Shader.SetGlobalTexture("_StabbyPlumeTable", plumeTable);
            Shader.SetGlobalTexture("_StabbyPlumeAtlas", plumeAtlas);
            bareTable = Field("Bare tiles", f.BareAcross, GraphicsFormat.R32_SFloat, 1, FilterMode.Point, 1);
            bareAtlas = Field("Bare atlas", f.BareSide, GraphicsFormat.R8_UNorm, 1, FilterMode.Bilinear, 1);
            Shader.SetGlobalTexture("_StabbyBareTable", bareTable);
            Shader.SetGlobalTexture("_StabbyBareAtlas", bareAtlas);
        }

        public static void FieldGlobals(FieldLook f)
        {
            Shader.SetGlobalVector("_StabbyFieldUV", new Vector4(1f / (f.TexelM * f.Res), 0.5f / f.Res, 1f / (f.CellM * f.N), 0.5f / f.N));
            Shader.SetGlobalVector("_StabbyPlumeUV", new Vector4(1f / f.CellM, f.N - 1, f.PlumeTiles.Tile, f.PlumeTiles.Per));
            Shader.SetGlobalVector("_StabbyBareUV", new Vector4(1f / f.CellM, f.N - 1, f.BareTile, f.BarePer));
            Shader.SetGlobalVector("_StabbySand", new Vector4(Sand.x, Sand.y, Sand.z, 0));
            Shader.SetGlobalVectorArray("_StabbyBiomeColors", f.Palette);
            Shader.SetGlobalVectorArray("_StabbyGroundC", f.GroundC);
            Shader.SetGlobalVectorArray("_StabbyGroundP", f.GroundP);
            Shader.SetGlobalVectorArray("_StabbyGroundR", f.GroundR);
            Shader.SetGlobalVectorArray("_StabbyGroundF", f.GroundF);
            Shader.SetGlobalVector("_StabbyCaveGround", f.CaveGround);
        }

        public sealed class FieldUpload : IDisposable
        {
            readonly FieldLook f;
            readonly int budget;
            int part, mip, row;
            Texture2D stage;

            public FieldUpload(FieldLook field, int budgetBytes)
            {
                f = field;
                budget = budgetBytes;
            }

            public bool Step()
            {
                if (part == 0)
                {
                    CreateField(f);
                    part = 1;
                    return false;
                }
                if (part == 1 && mip == 0 && row == 0) FieldGlobals(f);
                int spent = 0;
                while (part <= 8)
                {
                    int bytes = part == 1 ? Slice(f.Biome, 1, biomeField, 1)
                        : part == 2 ? Slice(f.Slopes[mip], 2, slopeField, f.Slopes.Length)
                        : part == 3 ? Slice(f.Bed[mip], 1, bedField, f.Bed.Length)
                        : part == 4 ? Slice(f.PlumeTable, 1, plumeTable, 1)
                        : part == 5 ? Slice(f.PlumeAtlas, 4, plumeAtlas, 1)
                        : part == 6 ? Slice(f.BareTable, 1, bareTable, 1)
                        : part == 7 ? Slice(f.BareAtlas, 1, bareAtlas, 1)
                        : Slice(f.StrataOff, 1, strataOffField, 1);
                    if ((spent += bytes) >= budget) return false;
                }
                Dispose();
                return true;
            }

            public void Dispose()
            {
                if (stage != null) UnityEngine.Object.Destroy(stage);
                stage = null;
                f.Dispose();
            }

            int Slice<T>(NativeArray<T> src, int channels, RenderTexture target, int mips) where T : struct
            {
                int bpp = channels * Unity.Collections.LowLevel.Unsafe.UnsafeUtility.SizeOf<T>();
                int w = Math.Max(1, target.width >> mip), rows = Math.Clamp(budget / (w * bpp), 1, w), n = Math.Min(rows, w - row);
                var format = target.graphicsFormat;
                if (stage == null) stage = new Texture2D(w, n, format, TextureCreationFlags.DontInitializePixels) { name = "Field stage" };
                else if (stage.width != w || stage.height != n || stage.graphicsFormat != format) stage.Reinitialize(w, n, format, false);
                stage.SetPixelData(src, 0, row * w * channels);
                stage.Apply(false, false);
                Graphics.CopyTexture(stage, 0, 0, 0, 0, w, n, target, 0, mip, 0, row);
                row += n;
                if (row >= w)
                {
                    row = 0;
                    if (++mip >= mips) { mip = 0; part++; }
                }
                return n * w * bpp;
            }
        }

        static RenderTexture slopeField, bedField, biomeField, strataOffField, plumeTable, plumeAtlas, bareTable, bareAtlas;

        static RenderTexture Field(string name, int res, GraphicsFormat format, int mips, FilterMode filter, int aniso)
        {
            var d = new RenderTextureDescriptor(res, res, format, GraphicsFormat.None) { useMipMap = mips > 1, autoGenerateMips = false, mipCount = mips, msaaSamples = 1 };
            var rt = new RenderTexture(d) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = filter, anisoLevel = aniso };
            rt.Create();
            return rt;
        }

        static Vector4[] WallLook(WallDef d)
        {
            float3 v = ToLinear(Unpack(d.Vein)), o = ToLinear(Unpack(d.Ore)), c = ToLinear(Unpack(d.Crust));
            return new[] { new Vector4(v.x, v.y, v.z, d.VeinWidthM), new Vector4(o.x, o.y, o.z, d.SeepDark), new Vector4(c.x, c.y, c.z, d.CrackDepth) };
        }

        static Vector4 PatternSlot(int[] slots, int kind, float layering) => new Vector4(kind < 0 ? 0 : (slots[kind] + 1) / 255f, layering, 0, 0);

        static byte[] RockTones(GeneratedWorld w, MaterialLibrary lib, byte[] blocks, out int m, out byte[] mass)
        {
            int n = w.Config.Size, f = GeoFields.ToneBlock(n);
            m = n / f;
            if (blocks == null || blocks.Length != m * m * GeoFields.KindCount) blocks = GeoFields.RockBlocks(w);
            var kc = new float3[GeoFields.KindCount];
            for (int k = 0; k < kc.Length; k++) kc[k] = ToLinear(Unpack(lib.RockMaterial((RockKind)k).Color));
            var px = new byte[m * m * 4];
            mass = new byte[m * m * 2];
            float inv = 1f / (f * f);
            for (int p = 0; p < m * m; p++)
            {
                float hard = 0;
                float3 s = 0;
                for (int k = 0; k < kc.Length; k++)
                {
                    float c = blocks[p * GeoFields.KindCount + k];
                    hard += c;
                    s += kc[k] * c;
                }
                int i = 4 * p;
                px[i] = (byte)math.round(math.saturate(s.x * inv) * 255);
                px[i + 1] = (byte)math.round(math.saturate(s.y * inv) * 255);
                px[i + 2] = (byte)math.round(math.saturate(s.z * inv) * 255);
                px[i + 3] = (byte)math.round(hard * inv * 255);
                mass[2 * p] = (byte)math.round(math.saturate(blocks[p * GeoFields.KindCount + (int)RockKind.Granite] * inv) * 255);
                mass[2 * p + 1] = (byte)math.round(math.saturate(blocks[p * GeoFields.KindCount + (int)RockKind.Basalt] * inv) * 255);
            }
            return px;
        }

        public static StrataLook Strata(GeneratedWorld w, MaterialLibrary lib, IReadOnlyList<BiomeDef> defs, float[] offsets = null, FeatureEdit[] edits = null, byte[] rockBlocks = null, byte[] wallField = null)
        {
            var geo = lib.Geology;
            var ids = geo.BedBands(BandStepM);
            var bands = new float3[ids.Length];
            var hard = new float[ids.Length];
            var pattern = new Vector4[ids.Length];
            var slots = RockPatterns.Slots(lib);
            for (int k = 0; k < ids.Length; k++)
            {
                var bed = geo.Beds[ids[k]];
                var st = lib.Strata[bed.Stratum];
                bands[k] = Unpack(st.Color);
                hard[k] = bed.Strength;
                pattern[k] = PatternSlot(slots, st.Rock == null ? -1 : (int)MaterialLibrary.RockOf(st), geo.Formations[bed.Formation].Layering);
            }
            var shift = geo.Shift(BandStepM);
            var cyc = geo.Cycles(BandStepM);
            int bn = ids.Length + 1;
            var table = new float[bn * 8];
            for (int k = 0; k < bn; k++)
            {
                int kk = Math.Min(k, ids.Length - 1);
                var bed = geo.Beds[ids[kk]];
                var f = geo.Formations[bed.Formation];
                table[4 * k] = shift[k];
                table[4 * k + 1] = bed.BottomM;
                table[4 * k + 2] = bed.TopM;
                table[4 * k + 3] = cyc[kk] * 4096 + ids[kk];
                table[4 * (bn + k)] = Math.Min(1f, f.Weathering);
                table[4 * (bn + k) + 1] = f.Layering;
                table[4 * (bn + k) + 2] = geo.Owns(ids[kk]);
            }
            var d = lib.Surface;
            var r = d.Rock;
            float wind = math.radians(d.WindDeg);
            var coatA = new Vector4[d.Coats.Length];
            var coatB = new Vector4[d.Coats.Length];
            var coatR = Vector4.zero;
            for (int k = 0; k < d.Coats.Length; k++)
            {
                var c = d.Coats[k];
                coatA[k] = new Vector4(c.BumpAmp, 0, c.GrainAmp, 0);
                coatB[k] = new Vector4(c.FeatureAmp, 1f / c.FeatureWavelengthM, c.Parallax, c.AlbedoVar);
                coatR[k] = c.Roughness;
            }
            float[] off = offsets, water = null, beach = null;
            byte[] forest = null, rockTone = null, rockMass = null, wall = null;
            int rockN = 0, wallN = 0;
            ushort[] ng = null, nv = null;
            Parallel.Invoke(
                () => off ??= RockMass.Of(w).BandOffsets(lib.Offsets(w)),
                () => rockTone = RockTones(w, lib, rockBlocks, out rockN, out rockMass),
                () => { int ws = WallDetail.Side(w.Config.Size); if (wallField != null && wallField.Length == ws * ws * 4) { wall = wallField; wallN = ws; } else wall = WallDetail.Field(w, out wallN); },
                () => forest = SurfaceDetail.ForestWeights(w, w.Objects, defs),
                () => water = WaterQuery.LevelGrid(w),
                () => beach = WaterQuery.BeachGrid(w),
                () => { ng = NoiseTextures.GradientHalf(); nv = NoiseTextures.ValueHalf(); });
            SurfaceDetail.StackGround(w, edits, forest);
            var groundIds = new List<byte[]> { SurfaceDetail.GroundIds(forest) };
            var mip = forest;
            for (int k = 0, m = w.Config.Size; k < GroundMips && m > 1; k++, m /= 2) groundIds.Add(SurfaceDetail.GroundIds(mip = SurfaceDetail.GroundMip(mip, m)));
            var tiles = new TileAtlas(w.Config.Size, w.Config.CellMeters, i => WaterQuery.ShoreTile(water[i], beach[i]));
            var levels = new float[2 * tiles.Side * tiles.Side];
            tiles.Fill((at, i) => { levels[2 * at] = water[i]; levels[2 * at + 1] = beach[i]; });
            var look = new StrataLook
            {
                Offsets = off, Bands = bands, Hardness = hard, PeriodM = ids.Length * BandStepM, BedTable = table, BedN = bn, FaciesSeed = Geology.FaciesSeed(w.Config.Seed),
                Pattern = pattern, MassKey = new Vector4(slots[(int)RockKind.Granite] + 1, slots[(int)RockKind.Basalt] + 1, 0, 0),
                Canopy = new CanopyCover(w, forest), GroundIds = groundIds.ToArray(), NoiseG = ng, NoiseV = nv, Tones = Tones(d, w.Zones), RockTone = rockTone, RockMass = rockMass, RockToneN = rockN, Wall = wall, WallN = wallN, Walls = WallLook(lib.Walls), WaterLevel = water, Beach = new BeachCover(w, beach), WaterTiles = tiles, WaterAtlas = levels, N = w.Config.Size, CellM = w.Config.CellMeters,
                Surface = new Vector4(d.FadePixels, 1f / d.ParallaxFootprintM, math.sin(wind), math.cos(wind)),
                Detail = new Vector4(1f / lib.Look.DetailWavelengthM, lib.Look.DetailLacunarity, lib.Look.DetailOctaves, lib.Look.DetailGain),
                Wobble = new Vector4(d.StrataWobbleM, 1f / d.StrataWobbleWavelengthM, d.CoatPatchAmp, 1f / d.CoatPatchWavelengthM),
                RockA = new Vector4(r.GrainAmp, 0, r.BumpAmp, 1f / r.BumpWavelengthM),
                RockB = new Vector4(1f / r.BedSpacingM, r.BedDepthM, 1f / r.JointSpacingM, r.JointDepthM),
                RockC = new Vector4(r.Parallax, geo.Layering, float.IsNaN(r.Roughness) ? lib.Look.Roughness : r.Roughness, 0),
                Look = new Vector4(lib.Look.Saturation, lib.Look.Roughness, lib.Look.Specular, lib.Look.RoughnessVar),
                CoatRough = coatR,
                CoatA = coatA, CoatB = coatB,
                Liquids = LiquidLook(lib),
                Tints = TintLook(lib),
                Sinter = SinterLook(lib.Sinter, lib.Mud, lib.Peat, lib.Find("ice"), lib.Find("dirt-road"), lib.Find("rut-dirt"), lib.Find("obsidian"), lib.Find("oasis-grass"), lib.Find("oasis-damp")),
                VariantA = VariantLook(lib, v => new Vector4(v.Normal, v.Relief, v.Roughness, v.PatternIndex)),
                VariantB = VariantLook(lib, v => new Vector4(v.Tint[0], v.Tint[1], v.Tint[2], 0)),
                Kit = KitLook(lib, true),
                KitSrgb = KitLook(lib, false),
                Stucco = StuccoLook(d),
                Grime = KitGrimeSheen(lib),
            };
            RoadLook(w.Objects?.Roads, look);
            return look;
        }

        static void RoadLook(RoadDef rd, StrataLook look)
        {
            Vector4 C(uint c, float w) { var l = ToLinear(Unpack(c)); return new Vector4(l.x, l.y, l.z, w); }
            int n = RoadDef.ClassNames.Length;
            look.RoadA = new Vector4[n]; look.RoadB = new Vector4[n]; look.RoadC = new Vector4[n]; look.RoadD = new Vector4[n];
            for (int c = 0; c < n; c++)
            {
                var sd = rd?.SurfaceOf(c) ?? new RoadSurfaceDef { GroundColor = 0x8a7860u, RutColor = 0x5e5040u, StoneColor = 0x76716au, Wear = 0.6f, Centre = 0.5f, Fray = 0.5f };
                look.RoadA[c] = C(sd.GroundColor, sd.Wear);
                look.RoadB[c] = C(sd.RutColor, sd.Ruts);
                look.RoadC[c] = C(sd.StoneColor, sd.Strength);
                look.RoadD[c] = new Vector4(math.max(sd.PatternIndex, 0), sd.RutSpacingM * 0.5f, sd.Centre, sd.Fray);
            }
        }

        static Vector4[] SinterLook(SinterDef d, MudDef m, PeatDef p, LibraryMaterial ice, LibraryMaterial road, LibraryMaterial rut, LibraryMaterial obsidian, LibraryMaterial fert, LibraryMaterial damp)
        {
            Vector4 C(uint c, float w) { var l = ToLinear(Unpack(c)); return new Vector4(l.x, l.y, l.z, w); }
            return new[] { C(d.White, 0), C(d.Ochre, d.Roughness), C(d.Orange, 0), C(m.Surface, m.Roughness), C(m.Clay, 0), C(m.Grey, 0), C(p.Wet, p.Roughness), C(p.Dark, 0), C(p.Fibre, 0), C(ice?.Color ?? 0xcfe2ecu, ice?.Translucency ?? 0), C(road?.Color ?? 0x8a7860u, 0.85f), C(rut?.Color ?? 0x5e5040u, 0.7f), C(obsidian?.Color ?? 0x17141cu, 0), C(fert?.Color ?? 0x6c8440u, 0.85f), C(damp?.Color ?? 0x4e4a35u, 0.6f) };
        }

        static Vector4[] VariantLook(MaterialLibrary lib, Func<SurfaceVariant, Vector4> pack)
        {
            var packed = new Vector4[SurfaceVariant.Max + 1];
            for (int k = 0; k < SurfaceVariant.Uses.Length; k++) packed[k + 1] = pack(lib.Variant(k));
            return packed;
        }

        static Vector4[] StuccoLook(SurfaceDetail d)
        {
            var v = new Vector4[d.Stucco.Length];
            for (int k = 0; k < v.Length; k++)
            {
                var c = d.Stucco[k];
                v[k] = new Vector4(c.StainAmp, c.GrainAmp, c.TrowelAmp, c.StrawAmp);
            }
            return v;
        }

        static Vector4[] KitLook(MaterialLibrary lib, bool linear)
        {
            var c = lib.KitPalette();
            var v = new Vector4[c.Length];
            for (int i = 0; i < c.Length; i++)
            {
                var u = Unpack(c[i]);
                var l = linear ? ToLinear(u) : u;
                v[i] = new Vector4(l.x, l.y, l.z, 1);
            }
            return v;
        }

        public const int LiquidRows = 10;

        static Vector4 TintLook(MaterialLibrary lib)
        {
            var v = Vector4.zero;
            var slots = lib.TintSlots();
            for (int t = 0; t < slots.Length && t < LiquidDef.TintSlots; t++) v[t] = slots[t];
            return v;
        }

        static Vector4[] LiquidLook(MaterialLibrary lib)
        {
            var v = new Vector4[LiquidDef.Max * LiquidRows];
            for (int i = 0; i < lib.Liquids.Count && i < LiquidDef.Max; i++)
            {
                var w = lib.Liquids[i];
                float3 deep = ToLinear(Unpack(w.DeepColor)), shallow = ToLinear(Unpack(w.ShallowColor)), film = ToLinear(Unpack(w.FilmColor)), glow = ToLinear(Unpack(w.EmissionColor)) * w.Emission, spray = ToLinear(Unpack(w.SprayColor));
                int b = i * LiquidRows;
                v[b] = new Vector4(deep.x, deep.y, deep.z, 1f / w.ClarityM);
                v[b + 1] = new Vector4(shallow.x, shallow.y, shallow.z, 1f / w.ShoreM);
                v[b + 2] = new Vector4(1f / w.WaveScaleM, w.WaveSpeed, w.WaveStrength, w.FoamWidthM);
                v[b + 3] = new Vector4(1f / w.SwellScaleM, w.SwellStrength, 1f / w.BedFieldM, w.OpaqueDepthM > 0 ? 1f / w.OpaqueDepthM : -1f);
                v[b + 4] = new Vector4(w.FlowSpeed, 1f / w.RapidsSlope, w.LakeSwell, w.GroundTint);
                v[b + 5] = new Vector4(w.Opacity, w.Viscosity, w.Bubbles, w.Film);
                v[b + 6] = new Vector4(film.x, film.y, film.z, w.Silt);
                v[b + 7] = new Vector4(w.FallSpeed, w.SheetOpacity, w.Spray, w.Roughness);
                v[b + 8] = new Vector4(glow.x, glow.y, glow.z, w.Froth);
                v[b + 9] = new Vector4(spray.x, spray.y, spray.z, w.SprayAmount);
            }
            return v;
        }
    }
}
