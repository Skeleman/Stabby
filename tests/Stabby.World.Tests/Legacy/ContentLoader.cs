using System.Globalization;
using System.Text.Json;
using Stabby.World;

namespace Stabby.World.Tests.Legacy;

public static class ContentLoader
{
    public const int BiomeSchemaVersion = 1;
    public const int MaterialSchemaVersion = 8;

    sealed class MaterialFile
    {
        public int SchemaVersion { get; set; }
        public float OffsetAmplitudeM { get; set; }
        public float OffsetWavelengthM { get; set; }
        public float TiltPerKm { get; set; }
        public float FaultSpacingM { get; set; }
        public float FaultThrowM { get; set; }
        public float FaultWanderM { get; set; }
        public float FaultZoneM { get; set; }
        public float BlockDipPerKm { get; set; }
        public float KitLightnessCap { get; set; }
        public float GroundLightnessCap { get; set; }
        public SurfaceEntry? Surface { get; set; }
        public List<LiquidEntry> Liquids { get; set; } = new();
        public SinterEntry? Sinter { get; set; }
        public MudEntry? Mud { get; set; }
        public PeatEntry? Peat { get; set; }
        public WallEntry? Walls { get; set; }
        public List<SurfaceVariantEntry> Variants { get; set; } = new();
        public WakeEntry Wakes { get; set; } = new();
        public LookEntry? Look { get; set; }
        public List<StratumEntry> Strata { get; set; } = new();
        public List<MaterialEntry> Materials { get; set; } = new();
        public Dictionary<string, List<string>> Kit { get; set; } = new();
    }

    sealed class MaterialEntry
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Color { get; set; } = "";
        public float Glow { get; set; }
        public float Translucency { get; set; }
        public float Grime { get; set; }
        public float Sheen { get; set; } = 1;
        public float JointM { get; set; }
        public float BedM { get; set; }
        public string GlowPattern { get; set; } = "facet";
        public bool KeepHue { get; set; }
        public bool Rust { get; set; }
        public GroundProfileEntry? Ground { get; set; }
        public Dictionary<string, float>? Pattern { get; set; }
        public StonesEntry? Stones { get; set; }
        public DaubEntry? Daub { get; set; }
        public MasonryEntry? Masonry { get; set; }
        public WoodEntry? Wood { get; set; }
    }

    sealed class GroundProfileEntry
    {
        public string Grain { get; set; } = "";
        public float Normal { get; set; } = 1;
        public float Roughness { get; set; } = 0.85f;
        public float Wet { get; set; } = 1;
        public float Rock { get; set; }
        public string Coat { get; set; } = "soil";
        public string Family { get; set; } = "";
        public int CoverOrder { get; set; }
        public float Coverage { get; set; } = 1;
        public string Edge { get; set; } = "soft";
        public float LeafShare { get; set; }
        public float Warp { get; set; }
        public float OwnStone { get; set; }
        public float Clods { get; set; } = 1;
        public float Blocks { get; set; }
        public string? Under { get; set; }
        public bool BiomeTone { get; set; }
        public float Repose { get; set; } = 0.9f;
        public float[]? Far { get; set; }
        public StonesEntry? Stones { get; set; }
    }

    sealed class LaidEntry
    {
        public float[]? SizeCm { get; set; }
        public float MeanCm { get; set; } = 20;
        public float GapCm { get; set; } = 2;
        public float SinkCm { get; set; } = 2;
        public float Dome { get; set; } = 0.15f;
        public float Spread { get; set; } = 0.1f;
        public List<StoneColourEntry> Patches { get; set; } = new();
    }

    sealed class StonesEntry
    {
        public float TileM { get; set; } = 1;
        public float[]? SizeCm { get; set; }
        public float Round { get; set; }
        public float Fines { get; set; } = 0.3f;
        public float Relief { get; set; } = 1;
        public float Gap { get; set; } = 1;
        public string FinesColor { get; set; } = "#807060";
        public float[]? Roughness { get; set; }
        public float FinesRoughness { get; set; } = 0.85f;
        public List<StoneColourEntry> Palette { get; set; } = new();
        public LaidEntry? Laid { get; set; }
    }

    sealed class WoodEntry
    {
        public string Kind { get; set; } = "";
        public float TileM { get; set; } = 2;
        public float WideM { get; set; } = 1;
        public float LineMm { get; set; } = 7;
        public float Lines { get; set; } = 0.5f;
        public float Fibre { get; set; } = 0.3f;
        public float BendMm { get; set; } = 10;
        public float Blotch { get; set; } = 0.15f;
        public float Band { get; set; } = 0.1f;
        public float CracksPerM2 { get; set; } = 10;
        public float CrackMm { get; set; } = 5;
        public float CrackDeepMm { get; set; } = 3;
        public float Checks { get; set; } = 0.5f;
        public float KnotsPerM2 { get; set; } = 3;
        public float KnotMm { get; set; } = 20;
        public float RidgeMm { get; set; } = 0.4f;
        public float BoardCm { get; set; } = 24;
        public float BoardLongM { get; set; } = 2.7f;
        public float GapMm { get; set; } = 4;
        public float Tone { get; set; } = 0.1f;
        public WoodAdzeEntry? Adze { get; set; }
        public WoodCharEntry? Char { get; set; }
    }

    sealed class WoodAdzeEntry
    {
        public float LongCm { get; set; } = 8;
        public float WideCm { get; set; } = 17;
        public float DeepMm { get; set; } = 4;
        public float Edge { get; set; } = 0.3f;
    }

    sealed class WoodCharEntry
    {
        public float[]? CellCm { get; set; }
        public float CrackMm { get; set; } = 4;
        public float DeepMm { get; set; } = 5;
        public float Ash { get; set; } = 0.3f;
    }

    sealed class MasonryEntry
    {
        public string Kind { get; set; } = "";
        public float TileM { get; set; } = 2;
        public float BedM { get; set; } = 1;
        public float WaverMm { get; set; } = 10;
        public float[]? HeightCm { get; set; }
        public float[]? LengthCm { get; set; }
        public float JointMm { get; set; } = 10;
        public float JointVary { get; set; } = 0.5f;
        public float Slant { get; set; } = 0.05f;
        public float Cut { get; set; } = 0.1f;
        public float ChipsMm { get; set; } = 5;
        public float RaggedMm { get; set; } = 3;
        public float Small { get; set; }
        public float StepCm { get; set; }
        public float Split { get; set; }
        public float ProudMm { get; set; } = 10;
        public float Facet { get; set; } = 0.5f;
        public float Tooling { get; set; } = 0.5f;
        public float Grain { get; set; } = 0.1f;
        public float Rim { get; set; } = 0.1f;
        public float Tone { get; set; } = 0.1f;
        public float Warm { get; set; } = 0.05f;
        public float Roughness { get; set; } = 0.75f;
        public List<StoneColourEntry> Palette { get; set; } = new();
        public string Mortar { get; set; } = "#6a6761";
        public List<MasonryGrowthEntry> Growths { get; set; } = new();
    }

    sealed class MasonryGrowthEntry
    {
        public string Color { get; set; } = "#808080";
        public float Share { get; set; } = 0.1f;
        public float SizeCm { get; set; } = 5;
        public float Stones { get; set; } = 0.5f;
    }

    sealed class DaubEntry
    {
        public float TileM { get; set; } = 2;
        public float Grain { get; set; } = 0.05f;
        public float Tone { get; set; } = 0.05f;
        public float WaveMm { get; set; } = 0.5f;
        public float Pits { get; set; } = 0.5f;
        public float Roughness { get; set; } = 0.8f;
        public DaubStrawEntry? Straw { get; set; }
        public DaubPatchesEntry? Patches { get; set; }
        public DaubCracksEntry? Cracks { get; set; }
    }

    sealed class DaubStrawEntry
    {
        public float PerM2 { get; set; } = 400;
        public float[]? LengthCm { get; set; }
        public float[]? WidthMm { get; set; }
        public float Bent { get; set; } = 0.3f;
        public float Buried { get; set; } = 0.4f;
        public float ReliefMm { get; set; } = 0.6f;
        public List<StoneColourEntry> Palette { get; set; } = new();
    }

    sealed class DaubPatchesEntry
    {
        public float Share { get; set; } = 0.08f;
        public float SizeCm { get; set; } = 12;
        public float DepthMm { get; set; } = 1;
        public float Ragged { get; set; } = 0.5f;
        public float Soft { get; set; } = 0.1f;
        public float Grain { get; set; } = 0.05f;
        public float? Roughness { get; set; }
        public float PlateCm { get; set; }
    }

    sealed class DaubCracksEntry
    {
        public float CellCm { get; set; } = 35;
        public float WidthMm { get; set; } = 1;
        public float Stretch { get; set; } = 1;
        public float Share { get; set; } = 0.5f;
        public float Dark { get; set; } = 0.7f;
    }

    sealed class StoneColourEntry
    {
        public string Color { get; set; } = "#808080";
        public float Share { get; set; } = 1;
    }

    sealed class LookEntry
    {
        public float NoiseContrast { get; set; }
        public float AlbedoVar { get; set; }
        public float DetailWavelengthM { get; set; }
        public float DetailLacunarity { get; set; }
        public int DetailOctaves { get; set; }
        public float DetailGain { get; set; }
        public float Saturation { get; set; }
        public float Roughness { get; set; }
        public float Specular { get; set; }
        public float RoughnessVar { get; set; }
    }

    sealed class MudEntry
    {
        public string Surface { get; set; } = "";
        public string Clay { get; set; } = "";
        public string Grey { get; set; } = "";
        public float Roughness { get; set; }
    }

    sealed class WakeEntry
    {
        public float FadePixels { get; set; } = 4f;
        public float FullPixels { get; set; } = 12f;
        public float RingAmplitude { get; set; } = 1f;
        public float VAmplitude { get; set; } = 1f;
        public float NormalStrength { get; set; } = 1.5f;
        public float RefSpeedMps { get; set; } = 1.6f;
        public float RefSizeM { get; set; } = 1.2f;
        public float SpeedExponent { get; set; } = 0.5f;
        public float SizeExponent { get; set; } = 0.5f;
        public float MaxGain { get; set; } = 3f;
        public float SpeedSmoothS { get; set; } = 0.25f;
        public float TrailLifeS { get; set; } = 2.5f;
        public float TrailSpacingM { get; set; } = 0.25f;
        public int TrailPoints { get; set; } = 24;
        public float TrailLengthM { get; set; } = 8f;
        public float CreatureMinGain { get; set; } = 2f;
        public float IdleAmplitudeM { get; set; } = 0.03f;
        public float IdleWidthM { get; set; } = 0.3f;
        public float IdleWavelengthM { get; set; } = 0.9f;
        public float IdleReachM { get; set; } = 4f;
        public float IdlePeriodS { get; set; } = 2.6f;
    }

    sealed class SurfaceVariantEntry
    {
        public string Id { get; set; } = "";
        public string Pattern { get; set; } = "";
        public float Normal { get; set; }
        public float Relief { get; set; }
        public float Roughness { get; set; }
        public float[] Tint { get; set; } = Array.Empty<float>();
    }

    sealed class WallEntry
    {
        public string Vein { get; set; } = "";
        public string Ore { get; set; } = "";
        public string Crust { get; set; } = "";
        public float VeinWidthM { get; set; }
        public float SeepDark { get; set; }
        public float CrackDepth { get; set; }
    }

    sealed class PeatEntry
    {
        public string Wet { get; set; } = "";
        public string Dark { get; set; } = "";
        public string Fibre { get; set; } = "";
        public float Roughness { get; set; }
    }

    sealed class SinterEntry
    {
        public string White { get; set; } = "";
        public string Ochre { get; set; } = "";
        public string Orange { get; set; } = "";
        public float Roughness { get; set; }
    }

    sealed class FallEntry
    {
        public string Spray { get; set; } = "";
        public float Speed { get; set; }
        public float SheetOpacity { get; set; }
        public string SprayColor { get; set; } = "#ffffff";
        public float SprayAmount { get; set; }
        public float Froth { get; set; }
    }

    sealed class LiquidEntry
    {
        public string Id { get; set; } = "";
        public string DeepColor { get; set; } = "";
        public string ShallowColor { get; set; } = "";
        public string FilmColor { get; set; } = "";
        public string EmissionColor { get; set; } = "";
        public float Silt { get; set; }
        public float Opacity { get; set; }
        public float Viscosity { get; set; }
        public float Bubbles { get; set; }
        public float Film { get; set; }
        public float Emission { get; set; }
        public float Roughness { get; set; }
        public float GroundTint { get; set; }
        public FallEntry? Fall { get; set; }
        public float ClarityM { get; set; }
        public float ShoreM { get; set; }
        public float OpaqueDepthM { get; set; } = 0.25f;
        public float FoamWidthM { get; set; }
        public float WaveScaleM { get; set; }
        public float WaveSpeed { get; set; }
        public float WaveStrength { get; set; }
        public float SwellScaleM { get; set; }
        public float SwellStrength { get; set; }
        public float LakeSwell { get; set; }
        public float FlowSpeed { get; set; }
        public float RapidsSlope { get; set; }
        public float BedFieldM { get; set; }
        public List<string>? Biomes { get; set; }
    }

    sealed class SurfaceEntry
    {
        public float FadePixels { get; set; }
        public float ParallaxFootprintM { get; set; }
        public float WindDeg { get; set; }
        public float StrataWobbleM { get; set; }
        public float StrataWobbleWavelengthM { get; set; }
        public float CoatPatchAmp { get; set; }
        public float CoatPatchWavelengthM { get; set; }
        public RockEntry? Rock { get; set; }
        public CoatsEntry? Coats { get; set; }
        public ShoreEntry? Shore { get; set; }
        public LitterEntry? Litter { get; set; }
        public EruptedEntry? Erupted { get; set; }
        public StuccosEntry? Stucco { get; set; }
        public List<ToneEntry> Tones { get; set; } = new();
        public List<GroundEntry> Ground { get; set; } = new();
        public List<GroundLayerEntry> Bed { get; set; } = new();
    }

    sealed class StuccosEntry
    {
        public StuccoEntry? Plaster { get; set; }
        public StuccoEntry? Adobe { get; set; }
    }

    sealed class StuccoEntry
    {
        public float StainAmp { get; set; }
        public float GrainAmp { get; set; }
    }

    sealed class RockEntry
    {
        public float GrainAmp { get; set; }
        public float BumpAmp { get; set; }
        public float BumpWavelengthM { get; set; }
        public float BedSpacingM { get; set; }
        public float BedDepthM { get; set; }
        public float JointSpacingM { get; set; }
        public float JointDepthM { get; set; }
        public float Parallax { get; set; }
        public float? Roughness { get; set; }
    }

    sealed class ShoreEntry
    {
        public string Material { get; set; } = "";
        public string Gravel { get; set; } = "";
        public float AboveWaterM { get; set; } = 2.2f;
    }

    sealed class EruptedEntry
    {
        public string Lava { get; set; } = "";
        public string OldLava { get; set; } = "";
        public string Ash { get; set; } = "";
        public string Scoria { get; set; } = "";
        public float[] OldSlope { get; set; } = { 0.1f, 0.5f };
    }

    sealed class LitterEntry
    {
        public string Needle { get; set; } = "";
        public string Leaf { get; set; } = "";
        public float Cue { get; set; } = 0.45f;
    }

    sealed class CoatsEntry
    {
        public CoatEntry? Grass { get; set; }
        public CoatEntry? Soil { get; set; }
        public CoatEntry? Sand { get; set; }
        public CoatEntry? Snow { get; set; }
    }

    sealed class ToneEntry
    {
        public string Biome { get; set; } = "";
        public string Tone { get; set; } = "";
        public float Mottle { get; set; }
        public string Coat { get; set; } = "";
    }

    sealed class CoatEntry
    {
        public string Material { get; set; } = "";
        public List<string> Biomes { get; set; } = new();
        public float BumpAmp { get; set; }
        public float? GrainAmp { get; set; }
        public float FeatureAmp { get; set; }
        public float FeatureWavelengthM { get; set; }
        public float Parallax { get; set; }
        public float? AlbedoVar { get; set; }
        public float? Roughness { get; set; }
    }

    sealed class StratumEntry
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string? Color { get; set; }
        public string? Rock { get; set; }
        public float ThicknessM { get; set; }
        public float Hardness { get; set; }
    }

    sealed class GroundEntry
    {
        public string Biome { get; set; } = "";
        public List<GroundLayerEntry> Layers { get; set; } = new();
    }

    sealed class GroundLayerEntry
    {
        public string Material { get; set; } = "";
        public float[]? Slope { get; set; }
        public float[]? AboveWaterM { get; set; }
        public float[]? Forest { get; set; }
        public float[]? AltitudeM { get; set; }
        public float[]? Rest { get; set; }
    }

    sealed class BiomeFile
    {
        public int SchemaVersion { get; set; }
        public List<BiomeEntry> Biomes { get; set; } = new();
    }

    sealed class BiomeEntry
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public float TempMinC { get; set; }
        public float TempMaxC { get; set; }
        public float PrecipMinMm { get; set; }
        public float PrecipMaxMm { get; set; }
        public string Color { get; set; } = "#ff00ff";
        public float? HeightMinM { get; set; }
        public float? HeightMaxM { get; set; }
        public float? WaterWithinM { get; set; }
        public float? WaterRiseM { get; set; }
        public float? CoastWithinM { get; set; }
        public string? Relief { get; set; }
        public List<string> Tags { get; set; } = new();
        public List<VariantEntry> Variants { get; set; } = new();
    }

    sealed class VariantEntry
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public float Weight { get; set; }
        public float Wet { get; set; }
        public float Slope { get; set; }
        public float High { get; set; }
        public float Fertile { get; set; }
        public float Soil { get; set; }
        public float Flood { get; set; }
        public string? Relief { get; set; }
        public Dictionary<string, float>? Rock { get; set; }
    }

    static readonly JsonSerializerOptions Options = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        UnmappedMemberHandling = System.Text.Json.Serialization.JsonUnmappedMemberHandling.Disallow,
    };

    public static string FindContentRoot(string start)
    {
        for (var d = new DirectoryInfo(start); d != null; d = d.Parent)
            if (File.Exists(Path.Combine(d.FullName, "content", "biomes.json")))
                return Path.Combine(d.FullName, "content");
        throw new DirectoryNotFoundException("content/biomes.json not found above " + start);
    }

    public static List<BiomeDef> LoadBiomes(string contentRoot)
    {
        var path = Path.Combine(contentRoot, "biomes.json");
        var file = JsonSerializer.Deserialize<BiomeFile>(File.ReadAllText(path), Options)
                   ?? throw new InvalidDataException(path + " is empty");
        if (file.SchemaVersion != BiomeSchemaVersion)
            throw new InvalidDataException($"{path}: schemaVersion {file.SchemaVersion}, expected {BiomeSchemaVersion}");
        var defs = file.Biomes.Select(b => new BiomeDef
        {
            Id = b.Id, Name = b.Name,
            TempMinC = b.TempMinC, TempMaxC = b.TempMaxC,
            PrecipMinMm = b.PrecipMinMm, PrecipMaxMm = b.PrecipMaxMm,
            HeightMinM = b.HeightMinM ?? float.NaN, HeightMaxM = b.HeightMaxM ?? float.NaN,
            WaterWithinM = b.WaterWithinM ?? float.NaN, WaterRiseM = b.WaterRiseM ?? float.NaN, CoastWithinM = b.CoastWithinM ?? float.NaN,
            Color = uint.Parse(b.Color.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            ReliefKind = Array.IndexOf(Relief.Names, b.Relief ?? ""), Tags = b.Tags,
            Variants = b.Variants.Select(v => new BiomeVariant { ReliefKind = v.Relief == null ? -1 : Array.IndexOf(Relief.Names, v.Relief) is int r && r >= 0 ? r : -2, Id = v.Id, Name = v.Name, Weight = v.Weight, Wet = v.Wet, Slope = v.Slope, High = v.High, Fertile = v.Fertile, Soil = v.Soil, Flood = v.Flood, Rock = v.Rock == null ? null : GeoFields.KindNames.Select(k => v.Rock.TryGetValue(k, out var r) ? r : 0f).ToArray() }).ToList(),
        }).ToList();
        var errors = Biomes.Validate(defs);
        if (errors.Count > 0) throw new InvalidDataException(path + ": " + string.Join("; ", errors));
        return defs;
    }

    public static MaterialLibrary LoadMaterials(string contentRoot)
    {
        var path = Path.Combine(contentRoot, "materials.json");
        var file = JsonSerializer.Deserialize<MaterialFile>(File.ReadAllText(path), Options)
                   ?? throw new InvalidDataException(path + " is empty");
        if (file.SchemaVersion != MaterialSchemaVersion)
            throw new InvalidDataException($"{path}: schemaVersion {file.SchemaVersion}, expected {MaterialSchemaVersion}");
        var lib = new MaterialLibrary
        {
            KitLightnessCap = file.KitLightnessCap, GroundLightnessCap = file.GroundLightnessCap, OffsetAmplitudeM = file.OffsetAmplitudeM, OffsetWavelengthM = file.OffsetWavelengthM, TiltPerKm = file.TiltPerKm, FaultSpacingM = file.FaultSpacingM, FaultThrowM = file.FaultThrowM, FaultWanderM = file.FaultWanderM, FaultZoneM = file.FaultZoneM, BlockDipPerKm = file.BlockDipPerKm,
            Surface = file.Surface == null ? null! : Surface(file.Surface),
            Liquids = file.Liquids.Select(l => Liquid(l, path)).ToList(),
            Sinter = file.Sinter == null ? null! : new SinterDef
            {
                White = Hex(file.Sinter.White, path, "sinter.white"), Ochre = Hex(file.Sinter.Ochre, path, "sinter.ochre"), Orange = Hex(file.Sinter.Orange, path, "sinter.orange"),
                Roughness = file.Sinter.Roughness,
            },
            Mud = file.Mud == null ? null! : new MudDef
            {
                Surface = Hex(file.Mud.Surface, path, "mud.surface"),
                Clay = Hex(file.Mud.Clay, path, "mud.clay"), Grey = Hex(file.Mud.Grey, path, "mud.grey"), Roughness = file.Mud.Roughness,
            },
            Peat = file.Peat == null ? null! : new PeatDef
            {
                Wet = Hex(file.Peat.Wet, path, "peat.wet"), Dark = Hex(file.Peat.Dark, path, "peat.dark"),
                Fibre = Hex(file.Peat.Fibre, path, "peat.fibre"), Roughness = file.Peat.Roughness,
            },
            Walls = file.Walls == null ? null! : new WallDef
            {
                Vein = Hex(file.Walls.Vein, path, "walls.vein"), Ore = Hex(file.Walls.Ore, path, "walls.ore"), Crust = Hex(file.Walls.Crust, path, "walls.crust"),
                VeinWidthM = file.Walls.VeinWidthM, SeepDark = file.Walls.SeepDark, CrackDepth = file.Walls.CrackDepth,
            },
            Variants = file.Variants.Select(v => new SurfaceVariant { Id = v.Id, Pattern = v.Pattern, Normal = v.Normal, Relief = v.Relief, Roughness = v.Roughness, Tint = v.Tint }).ToList(),
            Wakes = new WakeDef
            {
                FadePixels = file.Wakes.FadePixels, FullPixels = file.Wakes.FullPixels, RingAmplitude = file.Wakes.RingAmplitude, VAmplitude = file.Wakes.VAmplitude, NormalStrength = file.Wakes.NormalStrength,
                RefSpeedMps = file.Wakes.RefSpeedMps, RefSizeM = file.Wakes.RefSizeM, SpeedExponent = file.Wakes.SpeedExponent, SizeExponent = file.Wakes.SizeExponent,
                MaxGain = file.Wakes.MaxGain, SpeedSmoothS = file.Wakes.SpeedSmoothS,
                TrailLifeS = file.Wakes.TrailLifeS, TrailSpacingM = file.Wakes.TrailSpacingM, TrailPoints = file.Wakes.TrailPoints,
                TrailLengthM = file.Wakes.TrailLengthM, CreatureMinGain = file.Wakes.CreatureMinGain,
                IdleAmplitudeM = file.Wakes.IdleAmplitudeM, IdleWidthM = file.Wakes.IdleWidthM, IdleWavelengthM = file.Wakes.IdleWavelengthM, IdleReachM = file.Wakes.IdleReachM, IdlePeriodS = file.Wakes.IdlePeriodS,
            },
            Look = file.Look == null ? null! : new LookDef
            {
                NoiseContrast = file.Look.NoiseContrast, AlbedoVar = file.Look.AlbedoVar, DetailWavelengthM = file.Look.DetailWavelengthM, DetailLacunarity = file.Look.DetailLacunarity, DetailOctaves = file.Look.DetailOctaves, DetailGain = file.Look.DetailGain,
                Saturation = file.Look.Saturation, Roughness = file.Look.Roughness, Specular = file.Look.Specular, RoughnessVar = file.Look.RoughnessVar,
            },
            Strata = file.Strata.Select(s => new StratumDef
            {
                Id = s.Id, Name = s.Name, ThicknessM = s.ThicknessM, Hardness = s.Hardness, Rock = s.Rock,
                Color = s.Color == null && s.Rock != null ? 0u : uint.Parse((s.Color ?? "#ff00ff").TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture),
            }).ToList(),
            Materials = file.Materials.Select(m => new LibraryMaterial { Stones = StonesOf(m.Stones, path), Daub = DaubOf(m.Daub, path), Masonry = MasonryOf(m.Masonry, path), Wood = WoodOf(m.Wood), Id = m.Id, Name = m.Name, Color = Hex(m.Color, path, "materials.color"), Glow = m.Glow, Translucency = m.Translucency, Grime = m.Grime, Sheen = m.Sheen, JointM = m.JointM, BedM = m.BedM, GlowPattern = Array.IndexOf(LibraryMaterial.GlowPatterns, m.GlowPattern), KeepHue = m.KeepHue, Rust = m.Rust, Ground = m.Ground == null ? null : new GroundProfile { Grain = Array.IndexOf(GroundProfile.Grains, m.Ground.Grain), Normal = m.Ground.Normal, Roughness = m.Ground.Roughness, Wet = m.Ground.Wet, Rock = m.Ground.Rock, Coat = Array.IndexOf(SurfaceDetail.CoatKinds, m.Ground.Coat), Family = Array.IndexOf(GroundProfile.Families, m.Ground.Family), CoverOrder = m.Ground.CoverOrder, Coverage = m.Ground.Coverage, Edge = Array.IndexOf(GroundProfile.Edges, m.Ground.Edge), LeafShare = m.Ground.LeafShare, OwnStone = m.Ground.OwnStone, Clods = m.Ground.Clods, Blocks = m.Ground.Blocks, Warp = m.Ground.Warp, Under = m.Ground.Under, BiomeTone = m.Ground.BiomeTone, Repose = m.Ground.Repose, FarStreak = m.Ground.Far?[0] ?? 0.3f, FarPatch = m.Ground.Far?[1] ?? 0.4f, Stones = StonesOf(m.Ground.Stones, path) }, Pattern = m.Pattern == null ? null : Array.ConvertAll(LibraryMaterial.PatternNames, k => m.Pattern.TryGetValue(k, out var v) ? v : 0) }).ToList(),
        };
        foreach (var name in MaterialLibrary.KitNames)
            if (file.Kit.TryGetValue(name, out var ids)) lib.Kit[name] = ids;
        foreach (var name in file.Kit.Keys)
            if (!lib.Kit.ContainsKey(name)) lib.Kit[name] = file.Kit[name];
        var geologyErrors = new List<string>();
        Stabby.Content.ContentLoader.LoadGeology(contentRoot).ApplyTo(lib, geologyErrors);
        if (geologyErrors.Count > 0) throw new InvalidDataException(path + ": " + string.Join("; ", geologyErrors));
        lib.StrataAroundRocks();
        lib.FillCoats();
        var errors = MaterialLibrary.Validate(lib);
        if (errors.Count > 0) throw new InvalidDataException(path + ": " + string.Join("; ", errors));
        return lib;
    }

    static LiquidDef Liquid(LiquidEntry e, string path) => new LiquidDef
    {
        Id = e.Id,
        DeepColor = Hex(e.DeepColor, path, e.Id + ".deepColor"), ShallowColor = Hex(e.ShallowColor, path, e.Id + ".shallowColor"),
        FilmColor = Hex(e.FilmColor, path, e.Id + ".filmColor"), EmissionColor = Hex(e.EmissionColor, path, e.Id + ".emissionColor"),
        Silt = e.Silt, Opacity = e.Opacity, Viscosity = e.Viscosity, Bubbles = e.Bubbles, Film = e.Film, Emission = e.Emission, Roughness = e.Roughness, GroundTint = e.GroundTint,
        Spray = e.Fall == null ? -1 : Array.IndexOf(LiquidDef.SprayNames, e.Fall.Spray),
        FallSpeed = e.Fall?.Speed ?? 0, SheetOpacity = e.Fall?.SheetOpacity ?? 0,
        SprayColor = e.Fall == null ? 0 : Hex(e.Fall.SprayColor, path, e.Id + ".fall.sprayColor"), SprayAmount = e.Fall?.SprayAmount ?? 0, Froth = e.Fall?.Froth ?? 0,
        ClarityM = e.ClarityM, ShoreM = e.ShoreM, FoamWidthM = e.FoamWidthM, OpaqueDepthM = e.OpaqueDepthM,
        WaveScaleM = e.WaveScaleM, WaveSpeed = e.WaveSpeed, WaveStrength = e.WaveStrength,
        SwellScaleM = e.SwellScaleM, SwellStrength = e.SwellStrength, LakeSwell = e.LakeSwell,
        FlowSpeed = e.FlowSpeed, RapidsSlope = e.RapidsSlope, BedFieldM = e.BedFieldM,
        Biomes = e.Biomes ?? new List<string>(),
    };

    static StoneBed? StonesOf(StonesEntry? s, string path)
    {
        if (s == null) return null;
        var b = new StoneBed { TileM = s.TileM, Round = s.Round, Fines = s.Fines, Relief = s.Relief, Gap = s.Gap, FinesColor = Hex(s.FinesColor, path, "materials.stones.finesColor"), FinesRough = s.FinesRoughness };
        if (s.SizeCm != null && s.SizeCm.Length == 2) { b.SizeMin = s.SizeCm[0] / 100f; b.SizeMax = s.SizeCm[1] / 100f; }
        if (s.Roughness != null && s.Roughness.Length == 2) { b.RoughLo = s.Roughness[0]; b.RoughHi = s.Roughness[1]; }
        b.Colors = s.Palette.Select(c => Hex(c.Color, path, "materials.stones.palette")).ToArray();
        b.Shares = s.Palette.Select(c => c.Share).ToArray();
        if (s.Laid is not { } l) return b;
        b.Laid = new LaidStones { Mean = l.MeanCm / 100f, Gap = l.GapCm / 100f, Sink = l.SinkCm / 100f, Dome = l.Dome, Spread = l.Spread, Patches = l.Patches.Select(c => Hex(c.Color, path, "materials.stones.laid.patches")).ToArray(), PatchShares = l.Patches.Select(c => c.Share).ToArray() };
        if (l.SizeCm is { Length: 2 } z) { b.Laid.SizeMin = z[0] / 100f; b.Laid.SizeMax = z[1] / 100f; }
        return b;
    }

    static Wood? WoodOf(WoodEntry? s)
    {
        if (s == null) return null;
        var w = new Wood
        {
            Kind = Array.IndexOf(Wood.Kinds, s.Kind), TileM = s.TileM, WideM = s.WideM, Line = s.LineMm / 1000f, Lines = s.Lines, Fibre = s.Fibre, Bend = s.BendMm / 1000f, Blotch = s.Blotch, Band = s.Band,
            Cracks = s.CracksPerM2, CrackWidth = s.CrackMm / 1000f, CrackDepth = s.CrackDeepMm / 1000f, Checks = s.Checks, Knots = s.KnotsPerM2, KnotSize = s.KnotMm / 1000f, Ridge = s.RidgeMm / 1000f,
            BoardM = s.BoardCm / 100f, BoardLongM = s.BoardLongM, GapM = s.GapMm / 1000f, Tone = s.Tone,
            Adze = s.Adze == null ? null : new WoodAdze { Pitch = s.Adze.LongCm / 100f, Wide = s.Adze.WideCm / 100f, Depth = s.Adze.DeepMm / 1000f, Edge = s.Adze.Edge },
            Charred = s.Char == null ? null : new WoodChar { CrackWidth = s.Char.CrackMm / 1000f, Depth = s.Char.DeepMm / 1000f, Ash = s.Char.Ash },
        };
        if (s.Char?.CellCm is { Length: 2 } c) { w.Charred!.CellMin = c[0] / 100f; w.Charred.CellMax = c[1] / 100f; }
        return w;
    }

    static Masonry? MasonryOf(MasonryEntry? s, string path)
    {
        if (s == null) return null;
        var w = new Masonry
        {
            Kind = Array.IndexOf(Masonry.Kinds, s.Kind), TileM = s.TileM, BedM = s.BedM, Waver = s.WaverMm / 1000f, Joint = s.JointMm / 1000f, JointVary = s.JointVary, Slant = s.Slant, Cut = s.Cut, Chips = s.ChipsMm / 1000f, Ragged = s.RaggedMm / 1000f, Small = s.Small, Step = s.StepCm / 100f, Split = s.Split,
            Proud = s.ProudMm / 1000f, Facet = s.Facet, Tooling = s.Tooling, Grain = s.Grain, Rim = s.Rim, Tone = s.Tone, Warm = s.Warm, Rough = s.Roughness,
            Colors = s.Palette.Select(c => Hex(c.Color, path, "materials.masonry.palette")).ToArray(), Shares = s.Palette.Select(c => c.Share).ToArray(), Mortar = Hex(s.Mortar, path, "materials.masonry.mortar"),
            Growths = s.Growths.Select(g => new MasonryGrowth { Color = Hex(g.Color, path, "materials.masonry.growths"), Share = g.Share, Size = g.SizeCm / 100f, Stones = g.Stones }).ToArray(),
        };
        if (s.HeightCm is { Length: 2 } h) { w.HeightMin = h[0] / 100f; w.HeightMax = h[1] / 100f; }
        if (s.LengthCm is { Length: 2 } l) { w.LengthMin = l[0] / 100f; w.LengthMax = l[1] / 100f; }
        return w;
    }

    static Daub? DaubOf(DaubEntry? s, string path)
    {
        if (s == null) return null;
        var d = new Daub { TileM = s.TileM, Grain = s.Grain, Tone = s.Tone, Wave = s.WaveMm / 1000f, Pits = s.Pits, Rough = s.Roughness };
        if (s.Straw is { } w)
        {
            d.Straw = new DaubStraw { PerM2 = w.PerM2, Bent = w.Bent, Buried = w.Buried, Relief = w.ReliefMm / 1000f, Colors = w.Palette.Select(c => Hex(c.Color, path, "materials.daub.straw.palette")).ToArray(), Shares = w.Palette.Select(c => c.Share).ToArray() };
            if (w.LengthCm is { Length: 2 } l) { d.Straw.LengthMin = l[0] / 100f; d.Straw.LengthMax = l[1] / 100f; }
            if (w.WidthMm is { Length: 2 } t) { d.Straw.WidthMin = t[0] / 1000f; d.Straw.WidthMax = t[1] / 1000f; }
        }
        if (s.Patches is { } p)
            d.Patches = new DaubPatches { Share = p.Share, Size = p.SizeCm / 100f, Depth = p.DepthMm / 1000f, Ragged = p.Ragged, Soft = p.Soft, Grain = p.Grain, Rough = p.Roughness ?? s.Roughness, Plate = p.PlateCm / 100f };
        if (s.Cracks is { } c)
            d.Cracks = new DaubCracks { Cell = c.CellCm / 100f, Width = c.WidthMm / 1000f, Stretch = c.Stretch, Share = c.Share, Dark = c.Dark };
        return d;
    }

    static uint Hex(string s, string path, string field) =>
        s.Length == 7 && s[0] == '#' && uint.TryParse(s.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)
            ? v : throw new InvalidDataException($"{path}: {field} '{s}' is not #rrggbb");

    static SurfaceDetail Surface(SurfaceEntry e)
    {
        var d = new SurfaceDetail
        {
            FadePixels = e.FadePixels, ParallaxFootprintM = e.ParallaxFootprintM, WindDeg = e.WindDeg,
            StrataWobbleM = e.StrataWobbleM, StrataWobbleWavelengthM = e.StrataWobbleWavelengthM,
            CoatPatchAmp = e.CoatPatchAmp, CoatPatchWavelengthM = e.CoatPatchWavelengthM,
            Rock = e.Rock == null ? null! : new RockSurface
            {
                GrainAmp = e.Rock.GrainAmp,
                BumpAmp = e.Rock.BumpAmp, BumpWavelengthM = e.Rock.BumpWavelengthM,
                BedSpacingM = e.Rock.BedSpacingM, BedDepthM = e.Rock.BedDepthM,
                JointSpacingM = e.Rock.JointSpacingM, JointDepthM = e.Rock.JointDepthM,
                Parallax = e.Rock.Parallax, Roughness = e.Rock.Roughness ?? float.NaN,
            },
        };
        if (e.Shore != null) { d.ShoreMaterial = e.Shore.Material; d.ShoreGravel = e.Shore.Gravel; d.ShoreAboveWaterM = e.Shore.AboveWaterM; }
        if (e.Litter != null) { d.NeedleLitter = e.Litter.Needle; d.LeafLitter = e.Litter.Leaf; d.LitterCue = e.Litter.Cue; }
        if (e.Erupted != null) { d.FreshLava = e.Erupted.Lava; d.OldLava = e.Erupted.OldLava; d.AshGround = e.Erupted.Ash; d.ScoriaGround = e.Erupted.Scoria; d.EruptedSlope = e.Erupted.OldSlope; }
        var coats = new[] { e.Coats?.Grass, e.Coats?.Soil, e.Coats?.Sand, e.Coats?.Snow };
        for (int k = 0; k < coats.Length; k++)
        {
            var c = coats[k];
            d.Coats[k] = c == null ? null! : new CoatDef
            {
                Id = SurfaceDetail.CoatKinds[k], Material = c.Material, Biomes = c.Biomes,
                BumpAmp = c.BumpAmp,
                GrainAmp = c.GrainAmp ?? float.NaN,
                FeatureAmp = c.FeatureAmp, FeatureWavelengthM = c.FeatureWavelengthM,
                Parallax = c.Parallax, AlbedoVar = c.AlbedoVar ?? float.NaN, Roughness = c.Roughness ?? float.NaN,
            };
        }
        var stucco = new[] { e.Stucco?.Plaster, e.Stucco?.Adobe };
        for (int k = 0; k < stucco.Length; k++)
        {
            var c = stucco[k];
            d.Stucco[k] = c == null ? null! : new StuccoDef { Id = SurfaceDetail.StuccoKinds[k], StainAmp = c.StainAmp, GrainAmp = c.GrainAmp };
        }
        foreach (var t in e.Tones)
            d.Tones.Add(new BiomeTone { Biome = t.Biome, Tone = uint.Parse(t.Tone.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture), Mottle = t.Mottle, Coat = t.Coat });
        foreach (var g in e.Ground)
        {
            var list = new GroundList { Biome = g.Biome };
            foreach (var l in g.Layers) list.Layers.Add(Layer(l));
            d.Ground.Add(list);
        }
        foreach (var l in e.Bed) d.Bed.Add(Layer(l));
        return d;

        static GroundLayer Layer(GroundLayerEntry l) => new() { Material = l.Material, Slope = l.Slope, AboveWaterM = l.AboveWaterM, Forest = l.Forest, AltitudeM = l.AltitudeM, Rest = l.Rest };
    }

    public const int ObjectSchemaVersion = 8;

    sealed class FormReader : TreeFields
    {
        readonly Stack<JsonElement> open = new();
        readonly List<string> errors;

        FormReader(List<string> errors) => this.errors = errors;

        public static TreeForm Read(JsonElement e, List<string> errors)
        {
            var form = new TreeForm { Id = e.GetProperty("id").GetString()! };
            var r = new FormReader(errors);
            r.open.Push(e);
            form.Visit(r);
            return form;
        }

        static float[] Numbers(JsonElement e) => e.ValueKind == JsonValueKind.Array ? e.EnumerateArray().Select(v => v.GetSingle()).ToArray() : new[] { e.GetSingle() };

        public override bool Open(string name, bool present, bool required)
        {
            if (!open.Peek().TryGetProperty(name, out var e)) return false;
            open.Push(e);
            return true;
        }

        public override void Close() => open.Pop();
        protected override float[] Values(string name, float[] now) => Numbers(open.Peek().GetProperty(name));
        protected override List<float[]> Rows(string name, List<float[]> now) => open.Peek().GetProperty(name).EnumerateArray().Select(Numbers).ToList();
        protected override string Word(string name, string now) => open.Peek().GetProperty(name).GetString()!;
        protected override void Fault(string name, string need) => errors.Add(name + " " + need);
    }

    sealed class ObjectFile
    {
        public int SchemaVersion { get; set; }
        public List<LightEntry> Lights { get; set; } = new();
        public BudgetEntry LightBudget { get; set; } = new();
        public List<KindEntry> Kinds { get; set; } = new();
        public List<StyleEntry> Styles { get; set; } = new();
        public List<int> RetiredKeys { get; set; } = new();
        public List<JsonElement> TreeForms { get; set; } = new();
        public List<ObjectEntry> Objects { get; set; } = new();
        public TerrainEntry? Terrain { get; set; }
        public FoliageEntry? Foliage { get; set; }
        public QualityEntry? Quality { get; set; }
        public List<TownEntry> Towns { get; set; } = new();
        public RoadsEntry? Roads { get; set; }
    }

    sealed class RoadsEntry
    {
        public BridgeEntry? Bridge { get; set; }
        public List<RoadSurfaceEntry> Surfaces { get; set; } = new();
        public Dictionary<string, string>? Classes { get; set; }
    }

    sealed class RoadSurfaceEntry
    {
        public string Id { get; set; } = "";
        public string Pattern { get; set; } = "dirt";
        public float Strength { get; set; }
        public float Ruts { get; set; }
        public float RutSpacingM { get; set; }
        public float Centre { get; set; }
        public float Fray { get; set; }
        public float Wear { get; set; }
        public string Ground { get; set; } = "";
        public string Rut { get; set; } = "";
        public string Stone { get; set; } = "";
    }

    sealed class BridgeEntry
    {
        public string Object { get; set; } = "";
        public float SpanM { get; set; }
        public float RiverWidthM { get; set; }
        public float ClearM { get; set; }
    }

    sealed class TownEntry
    {
        public string Id { get; set; } = "";
        public List<string> Biomes { get; set; } = new();
        public float SeekM { get; set; }
        public float WaterM { get; set; }
        public string Tier { get; set; } = "village";
        public int Quality { get; set; }
        public float Share { get; set; } = 1;
        public TownSizeEntry? Size { get; set; }
        public TownStreetsEntry? Streets { get; set; }
        public TownPlotsEntry? Plots { get; set; }
        public TownWallEntry? Wall { get; set; }
        public List<TownDistrictEntry> Districts { get; set; } = new();
    }

    sealed class TownSizeEntry
    {
        public int Buildings { get; set; }
        public float[] Rings { get; set; } = System.Array.Empty<float>();
    }

    sealed class TownStreetsEntry
    {
        public float WidthM { get; set; }
        public string Light { get; set; } = "";
        public float LightM { get; set; }
    }

    sealed class TownPlotsEntry
    {
        public float SetbackM { get; set; }
        public float GapM { get; set; }
        public List<TownFrontEntry> Fronts { get; set; } = new();
        public TownWaterfrontEntry? Waterfront { get; set; }
    }

    sealed class TownWaterfrontEntry
    {
        public float SetbackM { get; set; }
        public float ReachM { get; set; }
        public float EdgeM { get; set; }
        public float GoodsM { get; set; }
        public List<TownSiteEntry> Goods { get; set; } = new();
        public TownFrontEntry Front { get; set; } = new();
    }

    sealed class TownFrontEntry
    {
        public float[] GapM { get; set; } = Array.Empty<float>();
        public float[] SetbackM { get; set; } = Array.Empty<float>();
        public float Fill { get; set; }
        public float Yard { get; set; }
        public float Garden { get; set; }
        public int[] Rows { get; set; } = { 1, 1 };
    }

    sealed class TownWallEntry
    {
        public string Object { get; set; } = "";
        public string Gate { get; set; } = "";
        public float GateM { get; set; }
        public float GapM { get; set; }
        public float HeightM { get; set; }
        public string Beds { get; set; } = "";
        public string Yard { get; set; } = "";
    }

    sealed class TownDistrictEntry
    {
        public string Role { get; set; } = "";
        public string Fence { get; set; } = "";
        public float[]? Fields { get; set; }
        public float FieldM { get; set; }
        public float GapM { get; set; }
        public List<TownSiteEntry> Pieces { get; set; } = new();
    }

    sealed class TownSiteEntry
    {
        public string Object { get; set; } = "";
        public string Place { get; set; } = "";
        public float[]? Count { get; set; }
    }

    sealed class QualityEntry
    {
        public string Default { get; set; } = "";
        public List<QualityLevelEntry> Levels { get; set; } = new();
    }

    sealed class QualityLevelEntry
    {
        public string Id { get; set; } = "";
        public float Scale { get; set; }
        public float RenderScale { get; set; } = 1f;
        public float ShadowScale { get; set; } = 1f;
        public float? DetailScale { get; set; }
    }

    sealed class TerrainEntry
    {
        public float QuadPixels { get; set; } = new TerrainViewDef().QuadPixels;
        public float ContactPixels { get; set; } = new TerrainViewDef().ContactPixels;
        public float ContactTexelPixels { get; set; } = new TerrainViewDef().ContactTexelPixels;
        public float MistFadePixels { get; set; } = new TerrainViewDef().MistFadePixels;
        public float MistFullPixels { get; set; } = new TerrainViewDef().MistFullPixels;
        public float SteamFadePixels { get; set; } = new TerrainViewDef().SteamFadePixels;
        public float SteamFullPixels { get; set; } = new TerrainViewDef().SteamFullPixels;
        public float ColumnFadePixels { get; set; } = new TerrainViewDef().ColumnFadePixels;
        public float ColumnFullPixels { get; set; } = new TerrainViewDef().ColumnFullPixels;
        public float ShadowTexels { get; set; } = new TerrainViewDef().ShadowTexels;
        public float FarShadePixels { get; set; } = new TerrainViewDef().FarShadePixels;
        public float RiverPixels { get; set; } = new TerrainViewDef().RiverPixels;
        public float GroundOncePixels { get; set; } = new TerrainViewDef().GroundOncePixels;
        public float CurtainFadePixels { get; set; } = new TerrainViewDef().CurtainFadePixels;
        public float CurtainFullPixels { get; set; } = new TerrainViewDef().CurtainFullPixels;
        public float LipPixels { get; set; } = new TerrainViewDef().LipPixels;
        public float SwellFadePixels { get; set; } = new TerrainViewDef().SwellFadePixels;
        public float SwellFullPixels { get; set; } = new TerrainViewDef().SwellFullPixels;
        public float StonePlainPixels { get; set; } = new TerrainViewDef().StonePlainPixels;
        public float StoneFullPixels { get; set; } = new TerrainViewDef().StoneFullPixels;
    }

    sealed class FoliageEntry
    {
        public WindEntry Wind { get; set; } = new();
        public GrassEntry Grass { get; set; } = new();
    }

    sealed class WindEntry
    {
        static readonly WindDef D = new();
        public float DirectionDeg { get; set; } = D.DirectionDeg;
        public float Strength { get; set; } = D.Strength;
        public float GustStrength { get; set; } = D.GustStrength;
        public float GustScaleM { get; set; } = D.GustScaleM;
        public float GustSpeed { get; set; } = D.GustSpeed;
        public float SwayHz { get; set; } = D.SwayHz;
        public float Calm { get; set; } = D.Calm;
        public float Storm { get; set; } = D.Storm;
        public float DriftDeg { get; set; } = D.DriftDeg;
        public float SpeedMs { get; set; } = D.SpeedMs;
    }

    sealed class GrassEntry
    {
        static readonly GrassDef D = new();
        public float PerM2 { get; set; } = D.PerM2;
        public float NearPixels { get; set; } = D.NearPixels;
        public float ReachPixels { get; set; } = D.ReachPixels;
        public float ThinPow { get; set; } = D.ThinPow;
        public float Widen { get; set; } = D.Widen;
        public float WidthMaxM { get; set; } = D.WidthMaxM;
        public float Lod1Pixels { get; set; } = D.Lod1Pixels;
        public float Lod2Pixels { get; set; } = D.Lod2Pixels;
        public float HeightMinM { get; set; } = D.HeightMinM;
        public float HeightMaxM { get; set; } = D.HeightMaxM;
        public float WidthM { get; set; } = D.WidthM;
        public float Bend { get; set; } = D.Bend;
        public float TipLight { get; set; } = D.TipLight;
        public float Translucency { get; set; } = D.Translucency;
        public float CoatMin { get; set; } = D.CoatMin;
        public float SlopeMax { get; set; } = D.SlopeMax;
        public int MaxBlades { get; set; } = D.MaxBlades;
        public float ClumpM { get; set; } = D.ClumpM;
        public float Clump { get; set; } = D.Clump;
        public float ClumpPixels { get; set; } = D.ClumpPixels;
        public float[] Tuft { get; set; } = D.Tuft;
        public float SpreadM { get; set; } = D.SpreadM;
    }

    sealed class LightEntry
    {
        public string Id { get; set; } = "";
        public float ShadowedPixels { get; set; }
        public float UnshadowedPixels { get; set; }
        public float GlowPixels { get; set; }
        public float Importance { get; set; }
        public bool Flame { get; set; }
    }

    sealed class BudgetEntry
    {
        public int Shadowed { get; set; }
        public int Unshadowed { get; set; }
        public int Glow { get; set; }
    }

    sealed class KindEntry
    {
        public string Id { get; set; } = "";
        public int Lods { get; set; }
        public float[] LodPixels { get; set; } = Array.Empty<float>();
        public float[]? ThinPixels { get; set; }
        public float FadePixels { get; set; }
        public bool Shadows { get; set; }
        public float ShadowPixels { get; set; }
        public float ShadowCascadePixels { get; set; }
        public string Light { get; set; } = "";
        public bool Wind { get; set; }
        public float SwayPixels { get; set; } = 16.2f;
        public float FlutterPixels { get; set; } = 54f;
        public float ImpostorPixels { get; set; }
        public bool Animated { get; set; }
        public bool Solid { get; set; }
        public bool Fine { get; set; }
    }

    sealed class StyleEntry
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Stone { get; set; } = "";
        public string Trim { get; set; } = "";
        public string Family { get; set; } = "";
        public List<string> Biomes { get; set; } = new();
        public bool Default { get; set; }
    }

    sealed class ObjectEntry
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Material { get; set; } = "";
        public string? Style { get; set; }
        public string Surface { get; set; } = "";
        public int Variants { get; set; } = 1;
        public int Key { get; set; }
        public InteractEntry? Interact { get; set; }
        public ObjectLightEntry? Light { get; set; }
        public float[]? Grip { get; set; }
        public List<PartEntry> Parts { get; set; } = new();
        public PlacementEntry Placement { get; set; } = new();
    }

    sealed class ObjectLightEntry
    {
        public string Category { get; set; } = "";
        public string Material { get; set; } = "";
        public float Intensity { get; set; }
        public float RadiusM { get; set; }
        public float Importance { get; set; }
        public float Flicker { get; set; }
        public float FlickerHz { get; set; }
        public float LiftM { get; set; }
        public float ConeDeg { get; set; }
        public bool Daylight { get; set; }
        public bool Core { get; set; } = true;
    }

    sealed class InteractEntry
    {
        public string Verb { get; set; } = "";
        public float ReachM { get; set; }
    }

    sealed class PartEntry
    {
        public string Id { get; set; } = "";
        public string Shape { get; set; } = "";
        public float[]? Offset { get; set; }
        public float[]? Scale { get; set; }
        public string Solid { get; set; } = "";
        public string Shadows { get; set; } = "";
        public string? Material { get; set; }
        public string? LeafMaterial { get; set; }
        public string Ends { get; set; } = "auto";
        public string Form { get; set; } = "";
        public bool Joined { get; set; }
    }

    sealed class PlacementEntry
    {
        public List<string> Biomes { get; set; } = new();
        public float PerHectare { get; set; }
        public float SlopeMin { get; set; }
        public float SlopeMax { get; set; } = 10f;
        public float HardnessMin { get; set; }
        public float HardnessMax { get; set; } = 1f;
        public float SizeMinM { get; set; } = 1f;
        public float SizeMaxM { get; set; } = 1f;
        public int ClusterCount { get; set; } = 1;
        public float ClusterRadiusM { get; set; }
        public float PatchM { get; set; }
        public float PatchCover { get; set; } = 0.5f;
        public float SoilNeed { get; set; }
        public float RainMinMm { get; set; }
        public float Sink { get; set; }
        public float AlignToSlope { get; set; }
        public float FootRiseM { get; set; }
        public float FootReachM { get; set; } = 12f;
        public float StampFoot { get; set; } = -1f;
        public float FanM { get; set; }
        public float EditMinSizeM { get; set; }
        public int ChainMin { get; set; } = 1;
        public int ChainMax { get; set; } = 1;
        public float ChainCorner { get; set; }
        public float ChainGate { get; set; }
        public string? ChainHead { get; set; }
        public string? Bank { get; set; }
        public float PerHundredM { get; set; }
        public string? Discovery { get; set; }
        public string? Cave { get; set; }
        public bool CaveIce { get; set; }
        public string? Liquid { get; set; }
        public string? Oasis { get; set; }
        public int PerCenote { get; set; }
        public float SpacingM { get; set; }
        public float Chance { get; set; } = 1f;
        public List<BiomeDensityEntry> BiomeDensity { get; set; } = new();
        public SiteFitEntry? SiteFit { get; set; }
        public StandEntry? Stand { get; set; }
        public Dictionary<string, float>? Needs { get; set; }
    }

    sealed class StandEntry
    {
        public float NearWaterM { get; set; }
        public float HollowM { get; set; }
        public float HollowReachM { get; set; } = 24f;
        public float Elsewhere { get; set; }
        public float ColdestC { get; set; } = PlantStand.AnyCold;
        public float AlignToWind { get; set; }
    }

    sealed class SiteFitEntry
    {
        public float ProbeM { get; set; }
        public float ReliefM { get; set; }
        public float FloatM { get; set; }
        public float BuryM { get; set; }
    }

    sealed class BiomeDensityEntry
    {
        public string Biome { get; set; } = "";
        public float Scale { get; set; } = 1f;
    }

    static uint Hex(string s) => uint.Parse(s.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

    public static ObjectLibrary LoadObjects(string contentRoot, IReadOnlyList<string>? biomeIds = null)
    {
        var path = Path.Combine(contentRoot, "objects.json");
        var file = JsonSerializer.Deserialize<ObjectFile>(File.ReadAllText(path), Options)
                   ?? throw new InvalidDataException(path + " is empty");
        if (file.SchemaVersion != ObjectSchemaVersion)
            throw new InvalidDataException($"{path}: schemaVersion {file.SchemaVersion}, expected {ObjectSchemaVersion}");
        var errors = new List<string>();
        var lib = new ObjectLibrary();
        var materials = LoadMaterials(contentRoot);
        uint Mat(string id) => materials.Find(id)?.Color ?? 0;
        float Glow(string id) => materials.Find(id ?? "")?.Glow ?? 0f;
        float Translucency(string id) => materials.Find(id ?? "")?.Translucency ?? 0f;
        bool KeepHue(string id) => materials.Find(id ?? "")?.KeepHue ?? false;
        bool Rust(string id) => materials.Find(id ?? "")?.Rust ?? false;
        int Pattern(string id) => materials.Find(id ?? "")?.GlowPattern ?? 0;
        foreach (var l in file.Lights)
            lib.Lights.Add(new LightKind { Id = l.Id, ShadowedPixels = l.ShadowedPixels, UnshadowedPixels = l.UnshadowedPixels, GlowPixels = l.GlowPixels, Importance = l.Importance, Flame = l.Flame });
        lib.LightCaps = new LightBudget.Caps(file.LightBudget.Shadowed, file.LightBudget.Unshadowed, file.LightBudget.Glow);
        foreach (var k in file.Kinds)
            lib.Kinds.Add(new ObjectKind
            {
                Id = k.Id, Lods = k.Lods, LodPixels = k.LodPixels, ThinPixels = k.ThinPixels ?? Array.Empty<float>(), FadePixels = k.FadePixels,
                Shadows = k.Shadows, ShadowPixels = k.ShadowPixels, ShadowCascadePixels = k.ShadowCascadePixels, Light = k.Light, Wind = k.Wind, SwayPixels = k.SwayPixels, FlutterPixels = k.FlutterPixels, ImpostorPixels = k.ImpostorPixels, Animated = k.Animated, Solid = k.Solid, Fine = k.Fine,
            });
        foreach (var st in file.Styles)
            lib.Styles.Add(new ArchStyle { Id = st.Id, Name = st.Name, Stone = st.Stone, Trim = st.Trim, StoneColor = Mat(st.Stone), Family = st.Family, Biomes = st.Biomes, Default = st.Default });
        lib.RetiredKeys.AddRange(file.RetiredKeys);
        foreach (var f in file.TreeForms) lib.TreeForms.Add(FormReader.Read(f, errors));
        foreach (var o in file.Objects)
        {
            var style = o.Style == null ? null : lib.Styles.Find(st => st.Id == o.Style);
            var def = new ObjectDef { Id = o.Id, Key = o.Key, Name = o.Name, Kind = o.Kind, Color = style != null ? style.StoneColor : Mat(o.Material), Glow = o.Style == null ? Glow(o.Material) : 0, Translucency = o.Style == null ? Translucency(o.Material) : 0, GlowPattern = o.Style == null ? Pattern(o.Material) : 0, KeepHue = o.Style == null && KeepHue(o.Material), Rust = o.Style == null && Rust(o.Material), Variants = o.Variants, Verb = o.Interact?.Verb, ReachM = o.Interact?.ReachM ?? 0, Style = o.Style, Grip = o.Grip, Surface = Math.Max(0, Array.IndexOf(ObjectDef.SurfaceNames, o.Surface)) };
            int trim = style == null ? 0 : Array.IndexOf(MaterialLibrary.KitNames, style.Trim) + 1;
            if (o.Light != null)
                def.Light = new ObjectLight { Category = o.Light.Category, Color = Mat(o.Light.Material), Intensity = o.Light.Intensity, RangeM = o.Light.RadiusM, Importance = o.Light.Importance, Flicker = o.Light.Flicker, FlickerHz = o.Light.FlickerHz, LiftM = o.Light.LiftM, ConeDeg = o.Light.ConeDeg, Daylight = o.Light.Daylight, Core = o.Light.Core };
            foreach (var p in o.Parts)
            {
                if ((p.Offset != null && p.Offset.Length != 3) || (p.Scale != null && p.Scale.Length != 3))
                    errors.Add(o.Id + ": part " + p.Id + " offset/scale need 3 numbers");
                var part = new ObjectPart
                {
                    Id = p.Id, Shape = ObjectLibrary.ShapeOf(p.Shape),
                    Solid = ObjectLibrary.Tri(p.Solid), Shadows = ObjectLibrary.Tri(p.Shadows),
                    HasColor = p.Material != null, Joined = p.Joined, Own = p.Material != null || def.Surface == ObjectDef.SurfaceOwn, Color = p.Material != null ? Mat(p.Material) : def.Color, Glow = p.Material != null ? Glow(p.Material) : def.Glow, Translucency = p.Material != null ? Translucency(p.Material) : def.Translucency, GlowPattern = p.Material != null ? Pattern(p.Material) : def.GlowPattern, KeepHue = p.Material != null ? KeepHue(p.Material) : def.KeepHue, Rust = p.Material != null ? Rust(p.Material) : def.Rust,
                    HasLeafColor = p.LeafMaterial != null, LeafColor = p.LeafMaterial != null ? Mat(p.LeafMaterial) : 0, Trim = trim,
                };
                part.Ends = Array.IndexOf(ObjectPart.EndNames, p.Ends);
                part.Form = lib.TreeForms.Find(f => f.Id == p.Form)!;
                if (part.Ends < 0) errors.Add(o.Id + ": part " + p.Id + " has unknown ends \"" + p.Ends + "\"");
                if (part.Solid < -1 || part.Shadows < -1) errors.Add(o.Id + ": part " + p.Id + " solid/shadows must be \"\", \"on\" or \"off\"");
                if (p.Offset is { Length: 3 }) { part.OffsetX = p.Offset[0]; part.OffsetY = p.Offset[1]; part.OffsetZ = p.Offset[2]; }
                if (p.Scale is { Length: 3 }) { part.ScaleX = p.Scale[0]; part.ScaleY = p.Scale[1]; part.ScaleZ = p.Scale[2]; }
                def.Parts.Add(part);
            }
            var pl = o.Placement;
            def.Placement = new ObjectPlacement
            {
                Biomes = pl.Biomes, PerHectare = pl.PerHectare, SlopeMin = pl.SlopeMin, SlopeMax = pl.SlopeMax,
                HardnessMin = pl.HardnessMin, HardnessMax = pl.HardnessMax, SizeMinM = pl.SizeMinM, SizeMaxM = pl.SizeMaxM,
                ClusterCount = pl.ClusterCount, ClusterRadiusM = pl.ClusterRadiusM, PatchM = pl.PatchM, PatchCover = pl.PatchCover, RainMinMm = pl.RainMinMm, SoilNeed = pl.SoilNeed, Sink = pl.Sink, AlignToSlope = pl.AlignToSlope,
                FootRiseM = pl.FootRiseM, FootReachM = pl.FootReachM, StampFoot = pl.StampFoot, FanM = pl.FanM, EditMinSizeM = pl.EditMinSizeM,
                ChainMin = pl.ChainMin, ChainMax = pl.ChainMax, ChainCorner = pl.ChainCorner, ChainGate = pl.ChainGate, ChainHead = pl.ChainHead, Bank = pl.Bank, PerHundredM = pl.PerHundredM,
                Discovery = Landmarks.IdOf(pl.Discovery ?? ""), Cave = Array.IndexOf(ObjectField.CaveNames, pl.Cave ?? ""), CaveIce = pl.CaveIce, Liquid = pl.Liquid, Oasis = pl.Oasis, PerCenote = pl.PerCenote, SpacingM = pl.SpacingM, Chance = pl.Chance,
                BiomeDensity = pl.BiomeDensity.Select(b => new BiomeDensity { Biome = b.Biome, Scale = b.Scale }).ToList(),
                SiteFit = pl.SiteFit == null ? null : new SiteFit { ProbeM = pl.SiteFit.ProbeM, ReliefM = pl.SiteFit.ReliefM, FloatM = pl.SiteFit.FloatM, BuryM = pl.SiteFit.BuryM },
                Stand = pl.Stand == null ? null : new PlantStand { NearWaterM = pl.Stand.NearWaterM, HollowM = pl.Stand.HollowM, HollowReachM = pl.Stand.HollowReachM, Elsewhere = pl.Stand.Elsewhere, ColdestC = pl.Stand.ColdestC, AlignToWind = pl.Stand.AlignToWind },
                Needs = pl.Needs == null ? null : ObjectField.NeedNames.Select(k => pl.Needs.TryGetValue(k, out var v) ? v : 0f).ToArray(),
            };
            lib.Add(def);
        }
        foreach (var t in file.Towns)
        {
            var town = new TownDef { Id = t.Id, Biomes = t.Biomes, SeekM = t.SeekM, WaterM = t.WaterM, Tier = Array.IndexOf(TownDef.TierNames, t.Tier), Quality = t.Quality, Share = t.Share };
            if (t.Size is { } size) { town.Buildings = size.Buildings; town.Rings = size.Rings; }
            if (t.Streets is { } st)
            {
                town.LaneWidthM = st.WidthM; town.LaneLight = st.Light; town.LaneLightM = st.LightM;
            }
            else errors.Add("town " + town.Id + ": needs streets");
            if (t.Plots is { } pl)
            {
                town.SetbackM = pl.SetbackM; town.GapM = pl.GapM;
                TownFront Front(TownFrontEntry f) => new TownFront { RowLo = f.Rows[0], RowHi = f.Rows[1], GapLoM = f.GapM[0], GapHiM = f.GapM[1], SetbackLoM = f.SetbackM[0], SetbackHiM = f.SetbackM[1], Fill = f.Fill, Yard = f.Yard, Garden = f.Garden };
                foreach (var f in pl.Fronts) town.Fronts.Add(Front(f));
                if (pl.Waterfront is { } wf)
                {
                    town.Waterfront = new TownWaterfront { SetbackM = wf.SetbackM, ReachM = wf.ReachM, EdgeM = wf.EdgeM, GoodsM = wf.GoodsM, Front = Front(wf.Front) };
                    foreach (var g in wf.Goods) town.Waterfront.Goods.Add(new TownSite { ObjectId = g.Object, Place = TownSite.Lane, Min = (int)g.Count![0], Max = (int)g.Count[1] });
                }
            }
            else errors.Add("town " + town.Id + ": needs plots");
            if (t.Wall is { } wl) { town.Wall = wl.Object; town.GateM = wl.GateM; town.WallGapM = wl.GapM; town.Gate = wl.Gate; town.WallHeightM = wl.HeightM; town.BedFence = wl.Beds; town.YardWall = wl.Yard; }
            foreach (var d in t.Districts)
            {
                var district = new TownDistrict { Role = Array.IndexOf(TownDistrict.RoleNames, d.Role), Fence = d.Fence, FieldM = d.FieldM, FieldGapM = d.GapM };
                if (d.Fields is { Length: 2 }) { district.FieldsMin = (int)d.Fields[0]; district.FieldsMax = (int)d.Fields[1]; }
                else if (d.Fields != null) errors.Add("town " + town.Id + ": fields needs 2 numbers");
                foreach (var p in d.Pieces)
                {
                    var count = p.Count is { Length: 2 } ? p.Count : new float[] { 0, 0 };
                    if (p.Count is not { Length: 2 } && p.Object != "house") errors.Add("town " + town.Id + ": count needs 2 numbers");
                    district.Pieces.Add(new TownSite { ObjectId = p.Object, Place = Array.IndexOf(TownSite.PlaceNames, p.Place), Min = (int)count[0], Max = (int)count[1] });
                }
                town.Districts.Add(district);
            }
            town.Resolve();
            lib.Towns.Add(town);
        }
        if (file.Roads?.Bridge is { } rb) lib.Roads = new RoadDef { BridgeObject = rb.Object, SpanM = rb.SpanM, RiverM = rb.RiverWidthM, ClearM = rb.ClearM };
        foreach (var e in file.Roads?.Surfaces ?? new())
            lib.Roads.Surfaces.Add(new RoadSurfaceDef { Id = e.Id, Pattern = e.Pattern, Strength = e.Strength, Ruts = e.Ruts, RutSpacingM = e.RutSpacingM, Centre = e.Centre, Fray = e.Fray, Wear = e.Wear, Ground = e.Ground, Rut = e.Rut, Stone = e.Stone, GroundColor = Mat(e.Ground), RutColor = Mat(e.Rut), StoneColor = Mat(e.Stone) });
        if (file.Roads?.Classes is { } rc)
            for (int c = 0; c < RoadDef.ClassNames.Length; c++) lib.Roads.Classes[c] = rc.TryGetValue(RoadDef.ClassNames[c], out var v) ? v : "";
        if (file.Terrain != null) lib.Terrain = new TerrainViewDef { QuadPixels = file.Terrain.QuadPixels, ContactPixels = file.Terrain.ContactPixels, ContactTexelPixels = file.Terrain.ContactTexelPixels, MistFadePixels = file.Terrain.MistFadePixels, MistFullPixels = file.Terrain.MistFullPixels, SteamFadePixels = file.Terrain.SteamFadePixels, SteamFullPixels = file.Terrain.SteamFullPixels, ColumnFadePixels = file.Terrain.ColumnFadePixels, ColumnFullPixels = file.Terrain.ColumnFullPixels, ShadowTexels = file.Terrain.ShadowTexels, FarShadePixels = file.Terrain.FarShadePixels, RiverPixels = file.Terrain.RiverPixels, GroundOncePixels = file.Terrain.GroundOncePixels, CurtainFadePixels = file.Terrain.CurtainFadePixels, CurtainFullPixels = file.Terrain.CurtainFullPixels, LipPixels = file.Terrain.LipPixels, SwellFadePixels = file.Terrain.SwellFadePixels, SwellFullPixels = file.Terrain.SwellFullPixels, StonePlainPixels = file.Terrain.StonePlainPixels, StoneFullPixels = file.Terrain.StoneFullPixels };
        if (file.Foliage != null)
        {
            var g = file.Foliage.Grass;
            var w = file.Foliage.Wind;
            lib.Foliage = new FoliageDef
            {
                Wind = new WindDef
                {
                    DirectionDeg = w.DirectionDeg, Strength = w.Strength, GustStrength = w.GustStrength,
                    GustScaleM = w.GustScaleM, GustSpeed = w.GustSpeed, SwayHz = w.SwayHz, Calm = w.Calm, Storm = w.Storm, DriftDeg = w.DriftDeg, SpeedMs = w.SpeedMs,
                },
                Grass = new GrassDef
                {
                    PerM2 = g.PerM2, NearPixels = g.NearPixels, ReachPixels = g.ReachPixels, ThinPow = g.ThinPow, Widen = g.Widen, WidthMaxM = g.WidthMaxM,
                    Lod1Pixels = g.Lod1Pixels, Lod2Pixels = g.Lod2Pixels, HeightMinM = g.HeightMinM, HeightMaxM = g.HeightMaxM,
                    WidthM = g.WidthM, Bend = g.Bend, TipLight = g.TipLight, Translucency = g.Translucency,
                    CoatMin = g.CoatMin, SlopeMax = g.SlopeMax, MaxBlades = g.MaxBlades,
                    ClumpM = g.ClumpM, Clump = g.Clump, ClumpPixels = g.ClumpPixels, Tuft = g.Tuft, SpreadM = g.SpreadM,
                },
            };
        }
        if (file.Quality != null) lib.Quality = new QualityDef { Default = file.Quality.Default, Levels = file.Quality.Levels.Select(l => new QualityLevel { Id = l.Id, Scale = l.Scale, RenderScale = l.RenderScale, ShadowScale = l.ShadowScale, DetailScale = l.DetailScale ?? l.Scale }).ToList() };
        errors.AddRange(ObjectLibrary.Validate(lib, biomeIds));
        if (errors.Count > 0) throw new InvalidDataException(path + ": " + string.Join("; ", errors));
        lib.Peoples = Stabby.Content.ContentLoader.LoadPeoples(contentRoot, biomeIds, lib.Styles);
        return lib;
    }

    public static WorldSketch LoadSketch(string contentRoot, string relativePath, WorldConfig c) =>
        SketchFile.Read(File.ReadAllText(Path.Combine(contentRoot, relativePath)), c);
}
