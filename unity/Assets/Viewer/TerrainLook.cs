using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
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
        public byte[] RockTone, RockMass, Wall;
        public LevelAtlas Ground;
        public ushort[] NoiseG, NoiseV;
        public bool NoiseRead;
        public float[] WaterAtlas;
        public TileAtlas WaterTiles;
        public BeachCover Beach;
        public CanopyCover Canopy;
        public BareCover Cover;
        public int N, RockToneN, WallN;
        public float CellM, CanopyCellM;
        public Vector4 Surface, Detail, Wobble, RockA, RockB, RockC, Look, CoatRough, MassKey;
        public Vector4[] Pattern, Tones;
        public Vector4[] CoatA, CoatB;
        public Vector4[] Liquids;
        public Vector4 Tints;
        public Vector4[] Sinter, Walls;
        public Vector4[] VariantA, VariantB;
        public Vector4[] Kit, KitSrgb, Stucco, Daub, Grime, Masonry, MasonryB, MasonryC, Wood, WoodB, WoodC;
        public Vector4[] RoadA, RoadB, RoadC, RoadD, RoadStone;
    }

    public sealed class BareCover
    {
        public float[] Table;
        public byte[] Atlas;
        public int N, Tile, Across, Per, Side;

        public BareCover(TileAtlas water, float[] levels, float[] height, byte[] bare)
        {
            var t = ViewBake.Bare(water, levels, height, bare, out Atlas);
            (Table, N, Tile, Across, Per, Side) = (t.Table, t.N, t.Tile, t.Across, t.Per, t.Side);
        }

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

        public BeachCover(TileAtlas water, float[] levels) => Tiles = ViewBake.Beach(water, levels, out Atlas);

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

        public CanopyCover(TileAtlas tiles, byte[] atlas) => (Tiles, Atlas) = (tiles, atlas);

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
        public LevelAtlas Biome;
        public NativeArray<byte> BiomeAtlas, PlumeAtlas, BareAtlas;
        public NativeArray<float> StrataOff, BiomeTable, PlumeTable, BareTable;
        public TileAtlas PlumeTiles;
        public int BareTile, BareAcross, BarePer, BareSide;
        public Vector4[] Palette, GroundC, GroundP, GroundR, GroundF;
        public Vector4 ShoreKinds, CaveGround;

        public void Dispose()
        {
            if (Slopes != null) foreach (var m in Slopes) if (m.IsCreated) m.Dispose();
            if (Bed != null) foreach (var m in Bed) if (m.IsCreated) m.Dispose();
            if (BiomeAtlas.IsCreated) BiomeAtlas.Dispose();
            if (BiomeTable.IsCreated) BiomeTable.Dispose();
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
        public const float CoverSlope = 14, CoverLie = 3, CoverHeld = 0.8f, CoverFade = 0.25f;

        public static float FadeScale = 1f, ObjectFadeScale = 1f, NearScale = 1f;

        static Texture2D strataTexture, patternTexture, groundTable, groundTexture, canopyTable, canopyTexture, levelTable, levelTexture, rockToneTexture, rockMassTexture, wallTexture, noiseG, noiseV;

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
            yield return "strata bands";
            yield return "strata coats";
            if (groundTable != null) UnityEngine.Object.Destroy(groundTable);
            if (groundTexture != null) UnityEngine.Object.Destroy(groundTexture);
            var g = s.Ground;
            groundTable = new Texture2D(g.Across, g.Across * g.Levels.Length, TextureFormat.RFloat, false, true) { name = "Ground tiles", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            groundTable.SetPixelData(g.Table, 0);
            groundTexture = new Texture2D(g.Width, g.Height, TextureFormat.R8, false, true) { name = "Ground", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Point };
            groundTexture.SetPixelData(g.Atlas, 0);
            var levels = new Vector4[GroundMips + 2];
            for (int k = 0; k < g.Levels.Length; k++) levels[k] = new Vector4(g.At[k].x, g.At[k].y, g.Levels[k].Tile, g.Levels[k].Per);
            levels[GroundMips + 1] = new Vector4(1f / g.Width, 1f / g.Height, g.Levels.Length - 1, g.Across);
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
            ForestCellM = s.CanopyCellM;
            ForestBuilds++;
            groundTable.Apply(false, true);
            groundTexture.Apply(false, true);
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
            Shader.SetGlobalVector("_StabbyMassKey", s.MassKey);
            Shader.SetGlobalTexture("_StabbyGroundTable", groundTable);
            Shader.SetGlobalTexture("_StabbyGroundAtlas", groundTexture);
            Shader.SetGlobalVectorArray("_StabbyGroundLv", levels);
            Shader.SetGlobalTexture("_StabbyCanopyTable", canopyTable);
            Shader.SetGlobalTexture("_StabbyCanopyAtlas", canopyTexture);
            Shader.SetGlobalVector("_StabbyCanopyUV", new Vector4(s.N * s.CellM / s.CanopyCellM, canopy.N - 1, canopy.Tile, canopy.Per));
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
            Shader.SetGlobalVector("_StabbyCoatUV", new Vector4(1f / (s.CellM * s.N), 0.5f / s.N, s.N, 0));
            Shader.SetGlobalVector("_StabbySurface", new Vector4(s.Surface.x * FadeScale, s.Surface.y, s.Surface.z, s.Surface.w));
            Shader.SetGlobalFloat("_StabbyObjectFade", s.Surface.x * ObjectFadeScale);
            Shader.SetGlobalFloat("_StabbyPaveFade", Mathf.Min(1f, ObjectFadeScale / FadeScale));
            Shader.SetGlobalVector("_StabbyDetail", s.Detail);
            Shader.SetGlobalVector("_StabbyStrataWobble", s.Wobble);
            Shader.SetGlobalVector("_StabbyRockA", s.RockA);
            Shader.SetGlobalVector("_StabbyRockB", s.RockB);
            Shader.SetGlobalVector("_StabbyRockC", s.RockC);
            Shader.SetGlobalVector("_StabbyLook", s.Look);
            Shader.SetGlobalVector("_StabbyCoatRough", s.CoatRough);
            Shader.SetGlobalVector("_StabbyCoverHold", new Vector4(CoverSlope, CoverLie, CoverHeld, 1 / CoverFade));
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
            Shader.SetGlobalVectorArray("_StabbyDaub", s.Daub);
            Shader.SetGlobalVectorArray("_StabbyMasonry", s.Masonry);
            Shader.SetGlobalVectorArray("_StabbyMasonryB", s.MasonryB);
            Shader.SetGlobalVectorArray("_StabbyMasonryC", s.MasonryC);
            Shader.SetGlobalVectorArray("_StabbyWood", s.Wood);
            Shader.SetGlobalVectorArray("_StabbyWoodB", s.WoodB);
            Shader.SetGlobalVectorArray("_StabbyWoodC", s.WoodC);
            Shader.SetGlobalVector("_StabbyMasonryLedge", new Vector4(Masonry.StepLow, Masonry.StepHigh, Masonry.StepMid, 0));
            Shader.SetGlobalVectorArray("_StabbyGrime", s.Grime);
            Shader.SetGlobalVectorArray("_StabbyRoadA", s.RoadA);
            Shader.SetGlobalVectorArray("_StabbyRoadB", s.RoadB);
            Shader.SetGlobalVectorArray("_StabbyRoadC", s.RoadC);
            Shader.SetGlobalVectorArray("_StabbyRoadD", s.RoadD);
            Shader.SetGlobalVectorArray("_StabbyRoadStone", s.RoadStone);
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

        public const int GroundMips = 3;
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
                if (gp != null && gp.BiomeTone && gp.Coat == SurfaceDetail.Sand && lib.Find(lib.Surface?.ShoreMaterial ?? "") is { Ground: not null } shore) gp = (mat = shore).Ground;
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

        public static FieldLook Field(NativeArray<float> h, TileAtlas heightTiles, float[] heights, GeneratedWorld w, IReadOnlyList<BiomeDef> defs, MaterialLibrary lib, float[] offsets, BareCover cover, TileAtlas plumeTiles, byte[] plume)
        {
            int n = w.Config.Size;
            float cm = w.Config.CellMeters;
            int res = ViewBake.FieldRes(n);
            float tm = ViewBake.FieldCells(n) * cm;
            var bed = new List<NativeArray<float>> { h };
            var mips = new List<NativeArray<ushort>>();
            var level = default(NativeArray<float2>);
            var strata = default(NativeArray<float>);
            try
            {
                heightTiles?.Fill((at, i) => h[i] = heights[at]);
                level = Native<float2>(res * res);
                var top = level;
                Workers.For(0, res, k =>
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
                        Workers.For(0, cur, k =>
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
                    Workers.For(0, side, k =>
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
                strata = new NativeArray<float>(offsets, Allocator.Persistent);
                var biome = BiomeBorder.Codes(w);
                Mips(bed, res);
                var look = new FieldLook { PlumeTiles = plumeTiles, Res = res, N = n, TexelM = tm, CellM = cm, Slopes = mips.ToArray(), Bed = bed.ToArray(), Biome = biome, StrataOff = strata, Palette = palette, GroundC = gc, GroundP = gpr, GroundR = grr, GroundF = gfr, ShoreKinds = ShoreKinds(lib), CaveGround = new Vector4(Math.Max(0, lib?.GroundTable().FindIndex(g => g.Id == CaveGroundId) ?? 0), 0, 0, 0) };
                look.BiomeTable = new NativeArray<float>(biome.Table, Allocator.Persistent);
                look.BiomeAtlas = new NativeArray<byte>(biome.Atlas, Allocator.Persistent);
                look.PlumeTable = new NativeArray<float>(plumeTiles.Table, Allocator.Persistent);
                look.PlumeAtlas = new NativeArray<byte>(plume, Allocator.Persistent);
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
                new FieldLook { Slopes = mips.ToArray(), Bed = bed.ToArray(), StrataOff = strata }.Dispose();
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
                Workers.For(0, cur, k =>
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
            if (biomeTable != null) UnityEngine.Object.Destroy(biomeTable);
            if (biomeAtlas != null) UnityEngine.Object.Destroy(biomeAtlas);
            if (strataOffField != null) UnityEngine.Object.Destroy(strataOffField);
            if (plumeTable != null) UnityEngine.Object.Destroy(plumeTable);
            if (plumeAtlas != null) UnityEngine.Object.Destroy(plumeAtlas);
            if (bareTable != null) UnityEngine.Object.Destroy(bareTable);
            if (bareAtlas != null) UnityEngine.Object.Destroy(bareAtlas);
            slopeField = Field("Slopes", f.Res, GraphicsFormat.R16G16_SFloat, f.Slopes.Length, FilterMode.Trilinear, 4);
            bedField = Field("Bed", f.Res, GraphicsFormat.R32_SFloat, f.Bed.Length, FilterMode.Trilinear, 1);
            biomeTable = Field("Biome tiles", f.Biome.Across, GraphicsFormat.R32_SFloat, 1, FilterMode.Point, 1);
            biomeAtlas = Field("Biomes", f.Biome.Width, GraphicsFormat.R8_UNorm, 1, FilterMode.Point, 1);
            strataOffField = Field("Strata offsets", f.N, GraphicsFormat.R32_SFloat, 1, FilterMode.Bilinear, 1);
            Shader.SetGlobalTexture("_StabbySlope", slopeField);
            Shader.SetGlobalTexture("_StabbyBed", bedField);
            Shader.SetGlobalTexture("_StabbyBiomeTable", biomeTable);
            Shader.SetGlobalTexture("_StabbyBiomeAtlas", biomeAtlas);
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

        static Vector4 ShoreKinds(MaterialLibrary lib)
        {
            var k = SurfaceDetail.ShoreKinds(lib);
            return new Vector4(k[0], k[1], k[2], k[3]);
        }

        public static void FieldGlobals(FieldLook f)
        {
            Shader.SetGlobalVector("_StabbyFieldUV", new Vector4(1f / (f.TexelM * f.Res), 0.5f / f.Res, 1f / (f.CellM * f.N), 0.5f / f.N));
            Shader.SetGlobalVector("_StabbyBiomeUV", new Vector4(f.N, 1f / f.Biome.Width, f.Biome.Levels[0].Tile, f.Biome.Levels[0].Per));
            Shader.SetGlobalVector("_StabbyPlumeUV", new Vector4(1f / f.CellM, f.N - 1, f.PlumeTiles.Tile, f.PlumeTiles.Per));
            Shader.SetGlobalVector("_StabbyBareUV", new Vector4(1f / f.CellM, f.N - 1, f.BareTile, f.BarePer));
            Shader.SetGlobalVector("_StabbySand", new Vector4(Sand.x, Sand.y, Sand.z, 0));
            Shader.SetGlobalVectorArray("_StabbyBiomeColors", f.Palette);
            Shader.SetGlobalVectorArray("_StabbyGroundC", f.GroundC);
            Shader.SetGlobalVectorArray("_StabbyGroundP", f.GroundP);
            Shader.SetGlobalVectorArray("_StabbyGroundR", f.GroundR);
            Shader.SetGlobalVectorArray("_StabbyGroundF", f.GroundF);
            Shader.SetGlobalVector("_StabbyCaveGround", f.CaveGround);
            Shader.SetGlobalVector("_StabbyShoreKinds", f.ShoreKinds);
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
                while (part <= 9)
                {
                    int bytes = part == 1 ? Slice(f.BiomeAtlas, 1, biomeAtlas, 1)
                        : part == 2 ? Slice(f.Slopes[mip], 2, slopeField, f.Slopes.Length)
                        : part == 3 ? Slice(f.Bed[mip], 1, bedField, f.Bed.Length)
                        : part == 4 ? Slice(f.PlumeTable, 1, plumeTable, 1)
                        : part == 5 ? Slice(f.PlumeAtlas, 4, plumeAtlas, 1)
                        : part == 6 ? Slice(f.BareTable, 1, bareTable, 1)
                        : part == 7 ? Slice(f.BareAtlas, 1, bareAtlas, 1)
                        : part == 8 ? Slice(f.BiomeTable, 1, biomeTable, 1)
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

        static RenderTexture slopeField, bedField, biomeTable, biomeAtlas, strataOffField, plumeTable, plumeAtlas, bareTable, bareAtlas;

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

        public static StrataLook Strata(GeneratedWorld w, MaterialLibrary lib, ViewBake view, byte[] bare, float[] offsets = null, FeatureEdit[] edits = null, byte[] rockBlocks = null, byte[] wallField = null)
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
            float[] off = offsets;
            byte[] wall = null, rockTone = null, rockMass = null;
            LevelAtlas ground = null;
            BeachCover beach = null;
            BareCover cover = null;
            int wallN = 0, rockN = w.Config.Size / GeoFields.ToneBlock(w.Config.Size);
            ushort[] ng = new ushort[NoiseTextures.MipOffset(NoiseTextures.Mips)], nv = new ushort[ng.Length];
            bool noiseRead = false;
            var water = new TileAtlas(w.Config.Size, w.Config.CellMeters, view.WaterTable);
            Workers.Invoke(
                () => off ??= RockMass.Of(w).BandOffsets(lib.Offsets(w)),
                () => rockTone = SurfaceDetail.RockTones(rockBlocks?.Length == rockN * rockN * GeoFields.KindCount ? rockBlocks : GeoFields.RockBlocks(w), w.Config.Size, lib, out rockMass),
                () => { int ws = WallDetail.Side(w.Config.Size); if (wallField != null && wallField.Length == ws * ws * 4) { wall = wallField; wallN = ws; } else wall = WallDetail.Field(w, out wallN); },
                () => ground = SurfaceDetail.GroundTiles(w, edits, GroundMips),
                () => beach = new BeachCover(water, view.Water),
                () => cover = new BareCover(water, view.Water, w.Height, bare),
                () => noiseRead = MapFile.ReadOrComputeTextures(SurfaceTextures.Noise(), i => () => MemoryMarshal.Cast<ushort, uint>(i == 0 ? ng : nv)));
            var look = new StrataLook
            {
                Offsets = off, Bands = bands, Hardness = hard, PeriodM = geo.SpanM,
                Pattern = pattern, MassKey = new Vector4(slots[(int)RockKind.Granite] + 1, slots[(int)RockKind.Basalt] + 1, 0, 0),
                Canopy = new CanopyCover(ViewBake.CanopyTiles(w.Config, view.CanopyTable), view.Canopy), Ground = ground, NoiseG = ng, NoiseV = nv, NoiseRead = noiseRead, Tones = Tones(d, w.Zones), RockTone = rockTone, RockMass = rockMass, RockToneN = rockN, Wall = wall, WallN = wallN, Walls = WallLook(lib.Walls), Beach = beach, Cover = cover, WaterTiles = water, WaterAtlas = view.Water, N = w.Config.Size, CellM = w.Config.CellMeters, CanopyCellM = w.Config.ReferenceCellMeters,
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
                Daub = DaubLook(lib),
                Grime = KitGrimeSheen(lib),
            };
            RoadLook(w.Objects?.Roads, lib, look);
            MasonryLook(lib, look);
            WoodLook(lib, look);
            return look;
        }

        public static Vector4 StoneLook(List<LibraryMaterial> beds, LibraryMaterial m)
        {
            var s = StonePatterns.Look(beds, m);
            return new Vector4(s.Slot, s.PerM, s.TopM, s.Slope);
        }

        static void RoadLook(RoadDef rd, MaterialLibrary lib, StrataLook look)
        {
            Vector4 C(uint c, float w) { var l = ToLinear(Unpack(c)); return new Vector4(l.x, l.y, l.z, w); }
            int n = RoadDef.ClassNames.Length;
            look.RoadA = new Vector4[n]; look.RoadB = new Vector4[n]; look.RoadC = new Vector4[n]; look.RoadD = new Vector4[n]; look.RoadStone = new Vector4[n];
            var beds = StonePatterns.Beds(lib);
            for (int c = 0; c < n; c++)
            {
                var sd = rd?.SurfaceOf(c) ?? new RoadSurfaceDef { GroundColor = 0x8a7860u, RutColor = 0x5e5040u, StoneColor = 0x76716au, Wear = 0.6f, Centre = 0.5f, Fray = 0.5f };
                look.RoadA[c] = C(sd.GroundColor, sd.Wear);
                look.RoadB[c] = C(sd.RutColor, sd.Ruts);
                look.RoadC[c] = C(sd.StoneColor, sd.Strength);
                look.RoadD[c] = new Vector4(math.max(sd.PatternIndex, 0), sd.RutSpacingM * 0.5f, sd.Centre, sd.Fray);
                if (sd.Strength > 0) look.RoadStone[c] = StoneLook(beds, lib.Find(sd.Stone));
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
            for (int k = 0; k < v.Length; k++) v[k] = new Vector4(d.Stucco[k].StainAmp, d.Stucco[k].GrainAmp, 0, 0);
            return v;
        }

        static void MasonryLook(MaterialLibrary lib, StrataLook look)
        {
            int n = Masonry.Kinds.Length;
            var beds = StonePatterns.Beds(lib);
            look.Masonry = new Vector4[n]; look.MasonryB = new Vector4[n]; look.MasonryC = new Vector4[n];
            for (int k = 0; k < n; k++)
            {
                var m = lib.Wall(k);
                var w = m.Masonry;
                float rows = math.round(w.TileM / w.BedM), sum = 0;
                float3 mean = 0;
                for (int i = 0; i < w.Colors.Length; i++) { mean += w.Shares[i] * (float3)ToLinear(Unpack(w.Colors[i])); sum += w.Shares[i]; }
                mean /= math.max(sum, 1e-6f);
                look.Masonry[k] = StoneLook(beds, m);
                look.MasonryB[k] = new Vector4(rows / w.TileM, w.Waver, w.Step / w.BedM, 1 / rows);
                look.MasonryC[k] = new Vector4(mean.x, mean.y, mean.z, w.Rough);
            }
        }

        static void WoodLook(MaterialLibrary lib, StrataLook look)
        {
            int n = Wood.Kinds.Length + 1;
            var beds = StonePatterns.Beds(lib);
            look.Wood = new Vector4[n]; look.WoodB = new Vector4[n]; look.WoodC = new Vector4[n];
            for (int k = 0; k < n; k++)
            {
                bool burnt = k == Wood.Kinds.Length;
                var m = lib.Timber(burnt ? Wood.Hewn : k);
                var w = m.Wood;
                var (from, share) = WoodPatterns.Strip(w, burnt);
                var s = StoneLook(beds, m);
                look.Wood[k] = new Vector4(s.x, 1 / (w.WideM * share), 1 / w.TileM, s.w);
                look.WoodB[k] = new Vector4(from, share, 1 / w.BoardM, w.BoardLongM);
                look.WoodC[k] = new Vector4(w.GapM, 1 / WoodPatterns.Mean, w.Tone, 0);
            }
        }

        static Vector4[] DaubLook(MaterialLibrary lib)
        {
            var beds = StonePatterns.Beds(lib);
            return Array.ConvertAll(SurfaceDetail.StuccoKinds, k => StoneLook(beds, lib.Find(lib.Kit[k][0])));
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
