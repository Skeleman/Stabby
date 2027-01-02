using System;
using System.Collections.Generic;

namespace Stabby.World
{
    public sealed class ObjectKind
    {
        public string Id;
        public int Lods = 3;
        public float[] LodPixels = { 86.4f, 27f };
        public float[] ThinPixels = Array.Empty<float>(), LeafPixels = Array.Empty<float>();
        public float FadePixels = 6.48f;
        public bool Shadows = true;
        public float ShadowPixels = 32.4f;
        public bool Wind, Animated;
        public float SwayPixels = 16.2f, FlutterPixels = 54f, ImpostorPixels;
        public float ShadowCascadePixels = 64.8f;
        public string Light = "point";
        public bool Solid = true;
        public bool Fine;

        public Detail.Rule Rule()
        {
            float near = LodPixels != null && LodPixels.Length > 0 ? LodPixels[0] : FadePixels;
            float mid = LodPixels != null && LodPixels.Length > 1 ? LodPixels[1] : FadePixels;
            var never = new Detail.Thresholds(Detail.Never, Detail.Never, Detail.Never);
            return new Detail.Rule(new Detail.Thresholds(near, mid, FadePixels), ShadowCascadePixels, ShadowPixels,
                Wind ? new Detail.Thresholds(FlutterPixels, FlutterPixels, SwayPixels) : never, never);
        }

        public float[] LeafShares()
        {
            var shares = new float[LeafPixels.Length];
            for (int l = 0; l < shares.Length; l++) shares[l] = LeafPixels[l] / (l < LodPixels.Length ? LodPixels[l] : ImpostorPixels > 0 ? ImpostorPixels : FadePixels);
            return shares;
        }
    }

    public sealed class LightKind
    {
        public string Id;
        public float ShadowedPixels = 432f, UnshadowedPixels = 108f, GlowPixels = 10.8f, Importance = 1f;
        public bool Flame;

        public Detail.Thresholds Thresholds() => new Detail.Thresholds(ShadowedPixels, UnshadowedPixels, GlowPixels);
    }

    public sealed class ObjectPart
    {
        public const int Rock = 0, Log = 1, Stump = 2, Shrub = 3, Broadleaf = 4, Conifer = 5, Wall = 6, Cairn = 7, Reed = 8, Inn = 9, InnYard = 10, Table = 11, Bench = 12, Barrel = 13, Crate = 14, Stall = 15, Well = 16, StoneRing = 17, Tent = 18, FirePit = 19, LogSeat = 20, Campsite = 21, HermitHut = 22, Hermitage = 23, RoadShrine = 24, Wayside = 25, Ruin = 26, HotSpring = 27, Mushroom = 28, FairyRing = 29, Geyser = 30, MudPot = 31, BasaltColumns = 32, Crystals = 33, WolfDen = 34, Dripstone = 35, DripColumn = 36, DungeonCorridor = 37, DungeonRoom = 38, DungeonStairs = 39, DungeonDoor = 40, DungeonPillar = 41, DungeonCollapse = 42, Dungeon = 43, MineTimber = 44, MineRail = 45, MineCart = 46, WallTorch = 47, House = 48, WallHead = 49, Overlook = 50, Bones = 51, SaltTower = 52, Bridge = 53, DatePalm = 54, InnRoadside = 55, FallenTree = 56, Monument = 57, Shipwreck = 58, Watchtower = 59, SunkenTemple = 60, AncientTree = 61, FumaroleField = 62, GreatMushroom = 63, Lodestone = 64, Fern = 65, Wildflowers = 66, PetrifiedForest = 67, BurntCamp = 68, HangingLantern = 69, PostLantern = 70, HandTorch = 71, TownBuilding = 72, PadWork = 73, WaterMill = 74, Quay = 75, TownLandmark = 76, Windmill = 77, AnimalGin = 78, RoadStair = 79, TollHouse = 80, BarrierPole = 81, TownWall = 82, GradeStep = 83, LostCamp = 84, RangerHut = 85, SummitCairn = 86, CastawayWreck = 87, RockSlab = 88, RowHouse = 89, TownGate = 90, BeaconFire = 91, Walkway = 92, Shapes = 93;
        public static readonly string[] ShapeNames = { "rock", "log", "stump", "shrub", "broadleaf", "conifer", "dry-stone-wall", "cairn", "reed", "inn", "inn-yard", "table", "bench", "barrel", "crate", "market-stall", "well", "stone-ring", "tent", "fire-pit", "log-seat", "campsite", "hermit-hut", "hermitage", "road-shrine", "wayside", "ruin", "hot-spring", "mushroom", "fairy-ring", "geyser", "mud-pot", "basalt-columns", "crystal-cluster", "wolf-den", "dripstone", "dripstone-column", "dungeon-corridor", "dungeon-room", "dungeon-stairs", "dungeon-door", "dungeon-pillar", "dungeon-collapse", "dungeon", "mine-timber", "mine-rail", "mine-cart", "wall-torch", "house", "wall-head", "overlook", "bones", "salt-tower", "road-bridge", "date-palm", "inn-roadside", "fallen-tree", "monument", "shipwreck", "watchtower", "sunken-temple", "ancient-tree", "fumarole-field", "great-mushroom", "lodestone", "fern", "wildflowers", "petrified-forest", "burnt-camp", "hanging-lantern", "post-lantern", "hand-torch", "town-building", "pad-work", "water-mill", "quay", "town-landmark", "windmill", "animal-gin", "road-stair", "toll-house", "barrier-pole", "town-wall", "grade-step", "lost-camp", "ranger-hut", "summit-cairn", "castaway-wreck", "rock-slab", "row-house", "town-gate", "beacon-fire", "trail-walkway" };
        public static bool IsTree(int shape) => shape == Broadleaf || shape == Conifer;
        public static bool IsCanopy(int shape) => (shape >= Shrub && shape <= Conifer) || shape == DatePalm;
        public static bool IsFoliage(int shape) => (shape >= Shrub && shape <= Conifer) || shape == Reed || shape == DatePalm || shape == Fern || shape == Wildflowers;
        public static bool IsStructure(int shape) => (shape >= Wall && shape <= Cairn) || (shape >= Inn && shape <= MudPot) || shape == WolfDen || IsFixture(shape) || shape == House || shape == RowHouse || shape == TownBuilding || shape == TownLandmark || shape == PadWork || shape == RoadStair || shape == GradeStep || shape == Walkway || shape == WaterMill || shape == Windmill || shape == AnimalGin || shape == TollHouse || shape == BarrierPole || shape == TownWall || shape == TownGate || shape == Quay || shape == WallHead || shape == Overlook || shape == Bones || shape == SaltTower || shape == Bridge || shape == InnRoadside || shape == FallenTree || shape == Monument || shape == Shipwreck || shape == Watchtower || shape == SunkenTemple || shape == AncientTree || shape == FumaroleField || shape == GreatMushroom || shape == Lodestone || shape == PetrifiedForest || shape == BurntCamp || (shape >= LostCamp && shape <= CastawayWreck) || IsDungeon(shape) || IsMine(shape);
        public static bool Spans(int shape) => shape == Bridge || shape == Walkway || shape == WaterMill || shape == Quay;
        public static bool IsFixture(int shape) => shape == WallTorch || (shape >= HangingLantern && shape <= HandTorch) || shape == BeaconFire;
        public static bool IsDungeon(int shape) => shape >= DungeonCorridor && shape <= Dungeon;
        public static bool IsWalled(int shape) => IsDungeon(shape) || shape == Ruin || shape == Watchtower || shape == SunkenTemple || shape == Windmill || shape == TownWall || shape == TownGate;
        public static bool IsMine(int shape) => shape >= MineTimber && shape <= MineCart;
        public static bool NaturalRock(ObjectPart p) => IsStone(p.Shape) && !IsStructure(p.Shape) && p.Glow <= 0f && p.Translucency <= 0f;
        public static bool IsStone(int shape) => shape == Rock || shape == RockSlab || shape == BasaltColumns || shape == Crystals || shape == Dripstone || shape == DripColumn || IsStructure(shape);
        public const int EndsAuto = 0, EndsTorn = 1, EndsSawn = 2, EndsRooted = 3, EndsSnapped = 4, EndsWorn = 5;
        public static readonly string[] EndNames = { "auto", "torn", "sawn", "rooted", "snapped", "worn" };

        public string Id;
        public int Shape;
        public float OffsetX, OffsetY, OffsetZ;
        public float ScaleX = 1, ScaleY = 1, ScaleZ = 1;
        public int Solid = -1, Shadows = -1;
        public uint Color;
        public float Glow, Translucency;
        public int GlowPattern;
        public bool KeepHue, Rust;
        public bool HasColor, Own, Joined;
        public uint LeafColor;
        public bool HasLeafColor;
        public int Ends;
        public int Trim;
        public TreeForm Form;
        public int Lining;
        public float StepPixels;
        public float[] LeafShares;
        public ObjectPart Lined(int lining) { var p = (ObjectPart)MemberwiseClone(); p.Lining = lining; return p; }
        public float Longest => Math.Max(ScaleX, Math.Max(ScaleY, ScaleZ));
    }

    public sealed class ArchStyle
    {
        public string Id, Name, Stone, Trim, Family;
        public List<string> Biomes = new List<string>();
        public bool Default;
        public uint StoneColor;
    }

    public sealed class ObjectPlacement
    {
        public List<string> Biomes = new List<string>();

        public float ScaleIn(string zone)
        {
            string biome = Stabby.World.Biomes.BiomeOf(zone);
            if (Biomes.Count > 0 && !Biomes.Contains(biome)) return 0f;
            float scale = 1f;
            foreach (var bd in BiomeDensity) if (bd.Biome == biome) scale = bd.Scale;
            if (scale <= 0f || biome.Length == zone.Length) return scale;
            foreach (var bd in BiomeDensity) if (bd.Biome == zone) scale = bd.Scale;
            return scale;
        }
        public float PerHectare;
        public float SlopeMin, SlopeMax = 10f;
        public float HardnessMin, HardnessMax = 1f;
        public float SizeMinM = 1f, SizeMaxM = 1f;
        public int ClusterCount = 1;
        public float ClusterRadiusM;
        public float PatchM, PatchCover = 0.5f, RainMinMm, SoilNeed;

        public float FarShare => (PatchM > 0 ? PatchCover : 1f) * (Stand != null && Stand.Picky ? Stand.Elsewhere : 1f);

        public float RootsIn(float settled) => SoilNeed <= 0 || settled >= 1f ? 1f : Grid.Smoothstep(SoilNeed - 0.12f, SoilNeed + 0.12f, settled);

        public float Sink;
        public float AlignToSlope;
        public float FootRiseM, FootReachM = 12f;
        public float StampFoot = -1f;
        public float FanM;
        public const float FanLeast = 0.7f, FanGrows = 0.6f;
        public float LargestM => FanM > 0 ? SizeMaxM * (FanLeast + FanGrows) : SizeMaxM;
        public float EditMinSizeM;
        public int ChainMin = 1, ChainMax = 1;
        public float ChainCorner, ChainGate;
        public string ChainHead;
        public string Bank;
        public string Oasis;
        public int PerCenote;
        public float PerHundredM;
        public int Discovery;
        public int Cave;
        public bool CaveIce;
        public string Liquid;
        public float SpacingM, Chance = 1f;
        public SiteFit SiteFit;
        public PlantStand Stand;
        public float[] Needs;
        public List<BiomeDensity> BiomeDensity = new List<BiomeDensity>();
    }

    public sealed class SiteFit
    {
        public float ProbeM, ReliefM, FloatM, BuryM;
    }

    public sealed class PlantStand
    {
        public const float AnyCold = -60f, TreeLineSwayC = 1.5f, TreeLineSwayM = 110f;

        public float NearWaterM, HollowM, HollowReachM = 24f, Elsewhere, ColdestC = AnyCold, AlignToWind;

        public bool Picky => NearWaterM > 0 || HollowM > 0;

        public string Fault(ObjectPlacement pl)
        {
            if (pl.PerHectare <= 0 || pl.ChainMax > 1 || pl.EditMinSizeM > 0 || pl.FanM > 0) return "stand belongs to plants spread by perHectare";
            if (NearWaterM < 0 || NearWaterM > 120) return "stand nearWaterM must be 0-120";
            if (HollowM < 0 || HollowM > 10 || HollowReachM < 4 || HollowReachM > 100) return "stand hollowM must be 0-10 and hollowReachM 4-100";
            if (Elsewhere < 0 || Elsewhere >= 1 || (Elsewhere > 0 && !Picky)) return "stand elsewhere must be 0 to below 1 and needs nearWaterM or hollowM";
            if (ColdestC < AnyCold || ColdestC > 30) return "stand coldestC must be " + AnyCold + " to 30";
            if (AlignToWind < 0 || AlignToWind > 1) return "stand alignToWind must be 0-1";
            return Picky || ColdestC > AnyCold || AlignToWind > 0 ? null : "stand sets no condition";
        }
    }

    public sealed class BiomeDensity
    {
        public string Biome;
        public float Scale = 1f;
    }

    public sealed class ObjectLight
    {
        public string Category;
        public uint Color;
        public float Intensity, RangeM, Importance, Flicker, FlickerHz, LiftM, ConeDeg;
        public bool Daylight, Core = true;
    }

    public sealed class ObjectDef
    {
        public string Id, Name, Kind;
        public int Key;
        public uint Color;
        public float Glow, Translucency;
        public int GlowPattern;
        public bool KeepHue, Rust;
        public int Surface;
        public static readonly string[] SurfaceNames = { "", "host", "own" };
        public const int SurfaceHost = 1, SurfaceOwn = 2;
        public int Variants = 1;
        public bool Lined => Parts.Count > 0 && Structures.HasTemplate(Parts[0].Shape);
        public int Meshes => Parts.Count + (Lined ? 1 : 0);
        public string Verb, Style;
        public float ReachM;
        public float[] Grip;
        public List<ObjectPart> Parts = new List<ObjectPart>();
        public ObjectPlacement Placement = new ObjectPlacement();
        public ObjectLight Light;

        public float FootprintRadius()
        {
            float r = 0;
            foreach (var p in Parts)
            {
                float reach = (float)Math.Sqrt(p.OffsetX * p.OffsetX + p.OffsetZ * p.OffsetZ) + 0.5f * Math.Max(p.ScaleX, p.ScaleZ);
                if (reach > r) r = reach;
            }
            return r;
        }

        public float FadeReach(float sizeM, float pixels)
        {
            float r = 0;
            foreach (var p in Parts)
                r = Math.Max(r, Detail.SimulationReach(p.Longest * sizeM, pixels) + (float)Math.Sqrt(p.OffsetX * p.OffsetX + p.OffsetZ * p.OffsetZ) * sizeM);
            return r;
        }
    }

    public sealed class ObjectClasses
    {
        public readonly int[] Def, First;
        public readonly float[] Top, Reach;

        public ObjectClasses(ObjectLibrary lib)
        {
            var def = new List<int>();
            var top = new List<float>();
            var reach = new List<float>();
            First = new int[lib.Objects.Count + 1];
            for (int d = 0; d < lib.Objects.Count; d++)
            {
                var o = lib.Objects[d];
                var kind = lib.KindOf(o);
                int classes = Detail.SizeClasses(o.Placement.SizeMinM, o.Placement.LargestM);
                for (int k = 0; k < classes; k++)
                {
                    float size = Detail.SizeClassTop(o.Placement.SizeMinM, o.Placement.LargestM, classes, k);
                    def.Add(d);
                    top.Add(size);
                    reach.Add(kind == null ? 0f : o.FadeReach(size, kind.FadePixels));
                }
                First[d + 1] = def.Count;
            }
            Def = def.ToArray();
            Top = top.ToArray();
            Reach = reach.ToArray();
        }

        public int Count => Def.Length;

        public int Of(int def, float size)
        {
            int c = First[def], last = First[def + 1] - 1;
            while (c < last && size <= Top[c + 1]) c++;
            return c;
        }
    }

    public sealed class QualityLevel
    {
        public string Id = "";
        public float Scale = 1f, RenderScale = 1f, ShadowScale = 1f, DetailScale = 1f;

        public float ScaleAt(float lines) =>
            Scale <= 1f || lines <= Detail.ReferenceLines ? Scale : 1f + (Scale - 1f) * Detail.ReferenceLines / lines;
    }

    public sealed class QualityDef
    {
        public string Default = "standard";
        public List<QualityLevel> Levels = new List<QualityLevel> { new QualityLevel { Id = "standard" } };

        public QualityLevel Level(string id)
        {
            foreach (var l in Levels) if (l.Id == id) return l;
            return null;
        }

        public QualityLevel Pick(string requested) => Level(requested ?? "") ?? Level(Default) ?? Levels[0];
    }

    public sealed class TownSite
    {
        public const int Market = 0, Lane = 1, Landmark = 2;
        public static readonly string[] PlaceNames = { "market", "lane", "landmark" };
        public string ObjectId;
        public int Place, Min, Max;
    }

    public sealed class TownDistrict
    {
        public const int Market = 0, Residential = 1, Farm = 2, Civic = 3, Craft = 4, Harbour = 5;
        public static readonly string[] RoleNames = { "market", "residential", "farm", "civic", "craft", "harbour" };
        public int Role, FieldsMin, FieldsMax;
        public float FieldM, FieldGapM;
        public string Fence = "";
        public List<TownSite> Pieces = new List<TownSite>();

        public bool Fits(int place) => Role == Civic ? place == TownSite.Landmark : Role == Market ? place == TownSite.Market : (Role == Residential || Role == Craft || Role == Harbour) && place == TownSite.Lane;
    }

    public struct TownFront
    {
        public float GapLoM, GapHiM, SetbackLoM, SetbackHiM, Fill, Yard, Garden;
        public int RowLo, RowHi;
    }

    public sealed class TownWaterfront
    {
        public float SetbackM, ReachM, EdgeM, GoodsM;
        public TownFront Front;
        public List<TownSite> Goods = new List<TownSite>();
    }

    public sealed class TownDef
    {
        public string Id;
        public List<string> Biomes = new List<string>();
        public float SeekM, WaterM, LaneWidthM;
        public float SetbackM, GapM, WallGapM, FieldM, FieldGapM;
        public List<TownFront> Fronts = new List<TownFront>();
        public TownWaterfront Waterfront;
        public List<TownDistrict> Districts = new List<TownDistrict>();
        public List<TownSite> Sites = new List<TownSite>();
        public static readonly string[] TierNames = { "hamlet", "village", "town", "city" };
        public int Tier, Quality, FieldsMin, FieldsMax, Buildings;
        public float[] Rings = Array.Empty<float>();
        public float Share = 1, GateM, WallHeightM, LaneLightM;
        public string Wall = "", Gate = "", LaneLight = "", Fence = "", BedFence = "", YardWall = "";

        public void Resolve()
        {
            Sites.Clear();
            foreach (var d in Districts)
            {
                Sites.AddRange(d.Pieces);
                if (d.Role == TownDistrict.Farm) { Fence = d.Fence; FieldsMin = d.FieldsMin; FieldsMax = d.FieldsMax; FieldM = d.FieldM; FieldGapM = d.FieldGapM; }
            }
        }
    }

    public sealed class RoadSurfaceDef
    {
        public static readonly string[] Patterns = { "dirt", "ruts", "cobbles", "flagstones", "furrows" };
        public string Id = "", Pattern = "dirt", Ground = "", Rut = "", Stone = "";
        public float Strength, Ruts, RutSpacingM, Centre, Fray, Wear;
        public uint GroundColor, RutColor, StoneColor;
        public int PatternIndex => Array.IndexOf(Patterns, Pattern);
    }

    public sealed class RoadDef
    {
        public static readonly string[] ClassNames = { "trail", "road", "lane", "square", "tilled" };
        public string BridgeObject = "";
        public float SpanM, RiverM, ClearM;
        public List<RoadSurfaceDef> Surfaces = new List<RoadSurfaceDef>();
        public string[] Classes = { "", "", "", "", "" };
        public RoadSurfaceDef SurfaceOf(int cls) => Surfaces.Find(s => s.Id == Classes[cls]);
    }

    public sealed class ObjectLibrary
    {
        public List<LightKind> Lights = new List<LightKind>();
        public LightBudget.Caps LightCaps = new LightBudget.Caps(2, 12, 48);
        public List<ObjectKind> Kinds = new List<ObjectKind>();
        public List<TreeForm> TreeForms = new List<TreeForm>();
        public List<ObjectDef> Objects = new List<ObjectDef>();
        public List<int> RetiredKeys = new List<int>();
        [NonSerialized] int[] byKey;
        [NonSerialized] int keyed = -1;
        public TerrainViewDef Terrain = new TerrainViewDef();
        public FoliageDef Foliage = new FoliageDef();
        public QualityDef Quality = new QualityDef();
        public List<ArchStyle> Styles = new List<ArchStyle>();
        public List<TownDef> Towns = new List<TownDef>();
        public RoadDef Roads = new RoadDef();
        public List<PeopleDef> Peoples = new List<PeopleDef>();

        public int StyleFor(string biome, PeopleDef people)
        {
            int style = StyleFor(biome);
            if (people == null || people.Allows(FamilyOf(style))) return style;
            int first = -1;
            for (int k = 0; k < Structures.Styles; k++)
            {
                var st = Styles.Find(s => s.Id == Structures.StyleIds[k]);
                if (st == null || st.Family != people.Family) continue;
                if (st.Default) return k;
                if (first < 0) first = k;
            }
            return first >= 0 ? first : style;
        }

        public int StyleFor(string biome)
        {
            int fallback = Structures.StyleTemperate;
            for (int k = 0; k < Structures.Styles; k++)
            {
                var st = Styles.Find(s => s.Id == Structures.StyleIds[k]);
                if (st == null) continue;
                if (st.Biomes.Contains(biome)) return k;
                if (st.Default) fallback = k;
            }
            return fallback;
        }

        public string FamilyOf(int style) => style < 0 ? null : Styles.Find(s => s.Id == Structures.StyleIds[style])?.Family;

        public ObjectLibrary ScaleDensity(float k)
        {
            if (k != 1f)
                foreach (var d in Objects)
                    if (d.Placement.EditMinSizeM <= 0 && d.Kind != Structure) d.Placement.PerHectare *= k;
            return this;
        }

        public const float CanopyLeastM = 6f;

        public void CanopyHeights(out float broadM, out float needleM)
        {
            float bw = 0, bh = 0, nw = 0, nh = 0;
            foreach (var d in Objects)
                foreach (var p in d.Parts)
                {
                    if (p.Shape != ObjectPart.Broadleaf && p.Shape != ObjectPart.Conifer || d.Placement.SizeMaxM < CanopyLeastM) continue;
                    float w = d.Placement.PerHectare, h = 0.5f * (d.Placement.SizeMinM + d.Placement.SizeMaxM);
                    if (p.Shape == ObjectPart.Broadleaf) { bw += w; bh += w * h; } else { nw += w; nh += w * h; }
                    break;
                }
            broadM = bw > 0 ? bh / bw : 0;
            needleM = nw > 0 ? nh / nw : 0;
        }

        public float FarShadeRange(float pixelsPerMetre, float quality)
        {
            CanopyHeights(out float b, out float n);
            return Detail.Reach(Math.Max(Math.Max(b, n), 1f), Terrain.FarShadePixels / Math.Max(quality, 0.1f), pixelsPerMetre);
        }

        public void Add(ObjectDef d)
        {
            var kind = KindOf(d);
            var steps = kind?.LodPixels;
            foreach (var p in d.Parts)
            {
                p.StepPixels = ObjectPart.IsStructure(p.Shape) && steps != null && steps.Length > 0 ? steps[0] : 0;
                if (ObjectPart.IsTree(p.Shape)) p.LeafShares = kind?.LeafShares();
            }
            Objects.Add(d);
        }

        public ObjectKind KindOf(ObjectDef d)
        {
            foreach (var k in Kinds) if (k.Id == d.Kind) return k;
            return null;
        }

        public LightKind LightNamed(string id)
        {
            foreach (var l in Lights) if (l.Id == id) return l;
            return null;
        }

        [NonSerialized] Dictionary<int, ObjectDef> emitters;

        public ObjectDef EmitterFor(int shape)
        {
            var map = emitters;
            if (map == null)
            {
                map = new Dictionary<int, ObjectDef>();
                foreach (var d in Objects)
                    if (d.Light != null && d.Kind == Structure)
                        foreach (var p in d.Parts) if (!map.ContainsKey(p.Shape)) map[p.Shape] = d;
                emitters = map;
            }
            return map.TryGetValue(shape, out var found) ? found : null;
        }

        public bool PartSolid(ObjectDef d, ObjectPart p) => p.Solid >= 0 ? p.Solid == 1 : KindOf(d).Solid;
        public bool PartShadows(ObjectDef d, ObjectPart p) => p.Shadows >= 0 ? p.Shadows == 1 : KindOf(d).Shadows;

        public float CasterSize(ObjectDef d)
        {
            float s = 0;
            foreach (var p in d.Parts)
                if (PartShadows(d, p)) s = Math.Max(s, p.Longest);
            return s * d.Placement.SizeMaxM;
        }

        public void AddShadows(ref Detail.ShadowSpan span, float pixelsPerMetre, float quality)
        {
            foreach (var d in Objects)
            {
                float size = CasterSize(d);
                if (size > 0) span.Add(size, KindOf(d).Rule(), pixelsPerMetre, quality);
            }
        }

        public static readonly string[] KindNames = { "static", "interactive", "animated", "structure", "undergrowth", "stone" };
        public static readonly string[] Verbs = { "take", "cut" };
        public const string Interactive = "interactive", Structure = "structure";
        public const int MaxDefs = 256;
        public const float MaxDensityScale = 4f;

        public bool IsInteractive(int def) => Objects[def].Kind == Interactive;

        public int IndexOfKey(int key)
        {
            var map = byKey;
            if (map == null || keyed != Objects.Count)
            {
                int top = 0;
                foreach (var o in Objects) top = Math.Max(top, o.Key);
                map = new int[top + 1];
                for (int i = 0; i < map.Length; i++) map[i] = -1;
                for (int i = Objects.Count - 1; i >= 0; i--) if (Objects[i].Key >= 0) map[Objects[i].Key] = i;
                byKey = map;
                keyed = Objects.Count;
            }
            return key >= 0 && key < map.Length ? map[key] : -1;
        }

        public int DefOf(ulong id) => IndexOfKey(ObjectIds.Key(id));

        public static List<string> Validate(ObjectLibrary lib, IReadOnlyList<string> biomeIds = null)
        {
            var errors = new List<string>();
            var lights = new HashSet<string>();
            foreach (var l in lib.Lights)
            {
                if (string.IsNullOrEmpty(l.Id)) errors.Add("light without id");
                else if (!lights.Add(l.Id)) errors.Add("duplicate light " + l.Id);
                if (!(l.GlowPixels > 0 && l.UnshadowedPixels > l.GlowPixels && l.ShadowedPixels > l.UnshadowedPixels)) errors.Add("light " + l.Id + ": shadowedPixels > unshadowedPixels > glowPixels > 0");
                if (!(l.Importance > 0)) errors.Add("light " + l.Id + ": importance > 0");
            }
            var levels = new HashSet<string>();
            if (lib.Quality.Levels.Count == 0) errors.Add("quality: needs a level");
            foreach (var l in lib.Quality.Levels)
            {
                if (string.IsNullOrEmpty(l.Id)) errors.Add("quality level without id");
                else if (!levels.Add(l.Id)) errors.Add("duplicate quality level " + l.Id);
                if (!(l.Scale >= 0.1f && l.Scale <= 8f)) errors.Add("quality " + l.Id + ": scale must be 0.1-8");
                if (!(l.RenderScale >= 0.25f && l.RenderScale <= 1f)) errors.Add("quality " + l.Id + ": renderScale must be 0.25-1");
                if (!(l.ShadowScale >= 0.125f && l.ShadowScale <= 1f)) errors.Add("quality " + l.Id + ": shadowScale must be 0.125-1");
                if (!(l.DetailScale >= l.Scale && l.DetailScale <= 4f)) errors.Add("quality " + l.Id + ": detailScale must be scale-4");
            }
            if (!levels.Contains(lib.Quality.Default ?? "")) errors.Add("quality: default " + lib.Quality.Default + " is not a level");
            if (lib.LightCaps.Shadowed < 0 || lib.LightCaps.Unshadowed < 0 || lib.LightCaps.Glow < 0) errors.Add("lightBudget: caps >= 0");
            var kinds = new HashSet<string>();
            foreach (var k in lib.Kinds)
            {
                if (Array.IndexOf(KindNames, k.Id) < 0) errors.Add("unknown kind " + k.Id);
                else if (!kinds.Add(k.Id)) errors.Add("duplicate kind " + k.Id);
                if (k.Lods < 1 || k.Lods > 4) errors.Add(k.Id + ": lods must be 1-4");
                if (k.LodPixels == null || k.LodPixels.Length != k.Lods - 1) errors.Add(k.Id + ": lodPixels needs lods - 1 entries");
                else for (int i = 0; i < k.LodPixels.Length; i++)
                    if (k.LodPixels[i] <= k.FadePixels || (i > 0 && k.LodPixels[i] >= k.LodPixels[i - 1])) errors.Add(k.Id + ": lodPixels must fall and stay above fadePixels");
                if (k.FadePixels <= 0 || k.FadePixels >= Detail.ReferenceLines) errors.Add(k.Id + ": fadePixels must be above 0, below 1080");
                if (k.ShadowPixels < 0) errors.Add(k.Id + ": shadowPixels below 0");
                if (k.ShadowCascadePixels < k.ShadowPixels) errors.Add(k.Id + ": shadowCascadePixels must not sit below shadowPixels");
                if (k.Wind && !(k.SwayPixels > 0 && k.FlutterPixels > k.SwayPixels)) errors.Add(k.Id + ": flutterPixels must sit above swayPixels above 0");
                if (!lights.Contains(k.Light ?? "")) errors.Add(k.Id + ": light " + k.Light + " is not defined");
                if (k.ImpostorPixels != 0 && (k.ImpostorPixels <= k.FadePixels || k.LodPixels == null || k.LodPixels.Length == 0 || 1.5f * k.ImpostorPixels >= k.LodPixels[k.LodPixels.Length - 1])) errors.Add(k.Id + ": impostorPixels must sit above fadePixels and 1.5x below the last lodPixels");
                if (k.Fine && k.Solid) errors.Add(k.Id + ": fine kinds cannot be solid");
                if (k.ThinPixels != null && k.ThinPixels.Length > 0)
                {
                    if (k.LodPixels == null || k.ThinPixels.Length != k.LodPixels.Length) errors.Add(k.Id + ": thinPixels needs one entry per lodPixels");
                    else for (int i = 0; i < k.ThinPixels.Length; i++)
                        if (k.ThinPixels[i] <= k.LodPixels[i] || (i > 0 && k.ThinPixels[i] > (1f - Detail.Hysteresis) * k.LodPixels[i - 1])) errors.Add(k.Id + ": thinPixels must sit above their lodPixels and below the coarser hold of the tier above");
                }
                if (k.LeafPixels.Length > 0 && k.LodPixels != null)
                {
                    var leaf = k.LeafShares();
                    if (leaf.Length != k.Lods) errors.Add(k.Id + ": leafPixels needs one entry per lod");
                    else for (int i = 0; i < leaf.Length; i++)
                        if (!(leaf[i] > (i > 0 ? leaf[i - 1] : 0) && leaf[i] <= 0.25f)) errors.Add(k.Id + ": leafPixels must be a growing share of the size their tier ends at, at most a quarter");
                }
            }
            var forms = new HashSet<string>();
            foreach (var f in lib.TreeForms)
            {
                f.Validate(errors);
                if (!forms.Add(f.Id)) errors.Add("duplicate tree form " + f.Id);
            }
            var styles = new HashSet<string>();
            foreach (var st in lib.Styles)
            {
                if (string.IsNullOrEmpty(st.Id)) errors.Add("style without id");
                else if (!styles.Add(st.Id)) errors.Add("duplicate style " + st.Id);
                if (!string.IsNullOrEmpty(st.Trim) && Array.IndexOf(MaterialLibrary.KitNames, st.Trim) < 0) errors.Add("style " + st.Id + ": trim " + st.Trim + " is not a kit material");
                if (string.IsNullOrEmpty(st.Family)) errors.Add("style " + st.Id + ": needs a family");
            }
            var styleBiomes = new HashSet<string>();
            int defaults = 0;
            foreach (var id in lib.Styles.Count == 0 ? Array.Empty<string>() : Structures.StyleIds)
            {
                var st = lib.Styles.Find(s => s.Id == id);
                if (st == null) { errors.Add("style " + id + " is missing; every building kit needs one"); continue; }
                if (st.Default) defaults++;
                foreach (var b in st.Biomes) if (!styleBiomes.Add(b)) errors.Add("style " + id + ": biome " + b + " already has a style");
            }
            foreach (var st in lib.Styles)
                if (Array.IndexOf(Structures.StyleIds, st.Id) < 0 && (st.Default || st.Biomes.Count > 0)) errors.Add("style " + st.Id + ": only building kit styles take biomes or default");
            if (lib.Styles.Count > 0 && defaults != 1) errors.Add("exactly one building style must be the default");
            var ids = new HashSet<string>();
            var retired = new HashSet<int>();
            foreach (int k in lib.RetiredKeys)
            {
                if (k < 1 || k > ObjectIds.MaxKey) errors.Add("retired key " + k + " must be 1-" + ObjectIds.MaxKey);
                if (!retired.Add(k)) errors.Add("retired key " + k + " is listed twice");
            }
            var keys = new Dictionary<int, string>();
            foreach (var d in lib.Objects)
            {
                if (string.IsNullOrEmpty(d.Id)) { errors.Add("object without id"); continue; }
                if (!ids.Add(d.Id)) errors.Add("duplicate object id " + d.Id);
                if (d.Key < 1 || d.Key > ObjectIds.MaxKey) errors.Add(d.Id + ": key " + d.Key + " must be 1-" + ObjectIds.MaxKey);
                else if (retired.Contains(d.Key)) errors.Add(d.Id + ": key " + d.Key + " is retired");
                else if (keys.TryGetValue(d.Key, out var had)) errors.Add(d.Id + ": key " + d.Key + " is also " + had);
                else keys[d.Key] = d.Id;
                if (!kinds.Contains(d.Kind ?? "")) errors.Add(d.Id + ": kind " + d.Kind + " is not defined");
                if (d.Variants < 1 || d.Variants > 64) errors.Add(d.Id + ": variants must be 1-64");
                if (d.Parts.Count == 0) errors.Add(d.Id + ": needs at least one part");
                if (d.Kind == Interactive && (Array.IndexOf(Verbs, d.Verb ?? "") < 0 || d.ReachM <= 0 || d.ReachM > 10))
                    errors.Add(d.Id + ": interactive objects need interact verb take/cut and reachM above 0, at most 10");
                if (d.Kind != Interactive && !string.IsNullOrEmpty(d.Verb)) errors.Add(d.Id + ": only interactive objects take interact");
                if (d.Style != null && (!styles.Contains(d.Style) || d.Kind != Structure || string.IsNullOrEmpty(lib.Styles.Find(s => s.Id == d.Style).Stone))) errors.Add(d.Id + ": style " + d.Style + " must name a defined style on a structure");
                foreach (var p in d.Parts)
                {
                    if (p.Shape < 0 || p.Shape >= ObjectPart.Shapes) errors.Add(d.Id + ": part " + p.Id + " has an unknown shape");
                    if (ObjectPart.IsFoliage(p.Shape) && !p.HasLeafColor) errors.Add(d.Id + ": part " + p.Id + " needs a leafMaterial");
                    if (ObjectPart.IsTree(p.Shape) != (p.Form != null)) errors.Add(d.Id + ": part " + p.Id + (p.Form == null ? " needs a tree form" : " is no tree and takes no form"));
                    if (ObjectPart.IsTree(p.Shape) && p.LeafShares?.Length != ObjectFoliage.Levels) errors.Add(d.Id + ": part " + p.Id + " is a tree, so kind " + d.Kind + " needs " + ObjectFoliage.Levels + " leafPixels");
                    if (p.ScaleX <= 0 || p.ScaleY <= 0 || p.ScaleZ <= 0) errors.Add(d.Id + ": part " + p.Id + " scale must be above 0");
                    if (ObjectPart.IsStructure(p.Shape) ? d.Kind != Structure : d.Kind == Structure && !ObjectPart.IsFoliage(p.Shape)) errors.Add(d.Id + ": structure shapes belong only to structure objects, which may add foliage parts");
                    if (ObjectPart.NaturalRock(p) && d.Surface == 0) errors.Add(d.Id + ": part " + p.Id + " is rock and needs surface \"host\" or \"own\"");
                    if (ObjectPart.NaturalRock(p) && d.Surface == ObjectDef.SurfaceHost && (p.HasColor || p.KeepHue || p.Rust)) errors.Add(d.Id + ": part " + p.Id + " takes its surface from its host, so its material has no effect");
                    if (p.Trim < 0 || p.Trim > MaterialLibrary.KitNames.Length) errors.Add(d.Id + ": part " + p.Id + " has an unknown trim");
                    if (p.Ends < 0 || p.Ends >= ObjectPart.EndNames.Length) errors.Add(d.Id + ": part " + p.Id + " has unknown ends");
                    else if (p.Ends != ObjectPart.EndsAuto && p.Shape != ObjectPart.Log && p.Shape != ObjectPart.Stump) errors.Add(d.Id + ": part " + p.Id + " ends belong only to logs and stumps");
                    else if ((p.Ends == ObjectPart.EndsRooted || p.Ends == ObjectPart.EndsWorn) && p.Shape != ObjectPart.Log) errors.Add(d.Id + ": part " + p.Id + " " + ObjectPart.EndNames[p.Ends] + " ends belong only to logs");
                    else if (p.Ends == ObjectPart.EndsSnapped && p.Shape != ObjectPart.Stump) errors.Add(d.Id + ": part " + p.Id + " snapped ends belong only to stumps");
                }
                if (d.Surface < 0 || d.Surface >= ObjectDef.SurfaceNames.Length) errors.Add(d.Id + ": unknown surface");
                else if (d.Surface != 0 && !d.Parts.Exists(ObjectPart.NaturalRock)) errors.Add(d.Id + ": surface belongs only to objects with rock parts");
                if (d.Grip != null && (d.Grip.Length != 3 || !(Math.Abs(d.Grip[0]) <= d.Placement.SizeMaxM && Math.Abs(d.Grip[1]) <= d.Placement.SizeMaxM && Math.Abs(d.Grip[2]) <= d.Placement.SizeMaxM)))
                    errors.Add(d.Id + ": grip needs 3 numbers within the object's size");
                if (d.Light != null)
                {
                    var li = d.Light;
                    if (!lights.Contains(li.Category ?? "")) errors.Add(d.Id + ": light category " + li.Category + " is not defined");
                    if (!(li.Intensity > 0) || !(li.RangeM > 0)) errors.Add(d.Id + ": light needs intensity and radiusM above 0");
                    if (li.Importance < 0) errors.Add(d.Id + ": light importance must not be below 0");
                    if (li.Flicker < 0 || li.Flicker > 1 || (li.Flicker > 0 && !(li.FlickerHz > 0))) errors.Add(d.Id + ": light flicker must be 0-1 and needs flickerHz above 0");
                    if (li.LiftM < 0 || li.LiftM > 20) errors.Add(d.Id + ": light liftM must be 0-20");
                    if (li.ConeDeg < 0 || li.ConeDeg > 150) errors.Add(d.Id + ": light coneDeg must be 0-150");
                    if (d.Kind != Structure && d.Placement.Cave == 0) errors.Add(d.Id + ": lights belong only to structure and cave objects");
                    if (li.Daylight != (d.Placement.Cave == ObjectField.CaveSkylight)) errors.Add(d.Id + ": daylight lights belong to skylight objects and only to them");
                }
                var pl = d.Placement;
                if (pl.PerHectare < 0 || pl.PerHectare > 8000) errors.Add(d.Id + ": perHectare must be 0-8000");
                if (pl.SlopeMax <= pl.SlopeMin || pl.SlopeMin < 0) errors.Add(d.Id + ": slopeMax must exceed slopeMin >= 0");
                if (pl.HardnessMax <= pl.HardnessMin || pl.HardnessMin < 0 || pl.HardnessMax > 1) errors.Add(d.Id + ": hardness range must lie in 0-1 and be increasing");
                if (pl.SizeMinM <= 0 || pl.SizeMaxM < pl.SizeMinM || pl.SizeMaxM > 40) errors.Add(d.Id + ": sizeMinM/sizeMaxM must be increasing, 0-40 m");
                if (pl.ClusterCount < 1 || pl.ClusterCount > 32) errors.Add(d.Id + ": clusterCount must be 1-32");
                if (pl.Oasis != null && ObjectField.OasisKind(pl.Oasis) == 0) errors.Add(d.Id + ": oasis must be palm, reeds, grass or shrub");
                if (pl.ClusterRadiusM < 0 || pl.ClusterRadiusM > 30) errors.Add(d.Id + ": clusterRadiusM must be 0-30");
                if (pl.SoilNeed < 0 || pl.SoilNeed > 0.85f) errors.Add(d.Id + ": soilNeed must be 0-0.85");
                if (pl.PatchM < 0 || pl.PatchM > 200 || pl.PatchCover <= 0 || pl.PatchCover > 1) errors.Add(d.Id + ": patchM must be 0-200 and patchCover above 0, at most 1");
                if (pl.Stand?.Fault(pl) is string misfit) errors.Add(d.Id + ": " + misfit);
                if (pl.Sink < 0 || pl.Sink > 0.9f) errors.Add(d.Id + ": sink must be 0-0.9");
                if (pl.AlignToSlope < 0 || pl.AlignToSlope > 1) errors.Add(d.Id + ": alignToSlope must be 0-1");
                if (d.Kind == Structure && (pl.AlignToSlope != 0 || pl.ClusterCount != 1 || pl.FootRiseM > 0 || pl.EditMinSizeM > 0))
                    errors.Add(d.Id + ": structures stand level, alone, with no footRiseM or editMinSizeM");
                if (pl.ChainMin < 1 || pl.ChainMax < pl.ChainMin || pl.ChainMax > 24) errors.Add(d.Id + ": chainMin/chainMax must be increasing, 1-24");
                if (pl.ChainCorner < 0 || pl.ChainCorner > 1 || pl.ChainGate < 0 || pl.ChainGate > 1) errors.Add(d.Id + ": chainCorner and chainGate must be 0-1");
                if ((pl.ChainMax > 1 || pl.ChainCorner > 0 || pl.ChainGate > 0) && !(d.Kind == Structure && d.Parts.Count == 1 && d.Parts[0].Shape == ObjectPart.Wall))
                    errors.Add(d.Id + ": chains belong only to single-part wall structures");
                if (pl.ChainHead != null && (pl.ChainMax < 2 || !lib.Objects.Exists(h => h.Id == pl.ChainHead && h.Kind == Structure && h.Placement.PerHectare <= 0 && h.Parts.Count == 1 && h.Parts[0].Shape == ObjectPart.WallHead)))
                    errors.Add(d.Id + ": chainHead must name an unplaced wall-head structure, on a chain");
                if (pl.FootRiseM < 0 || pl.FootRiseM > 100) errors.Add(d.Id + ": footRiseM must be 0-100");
                if (pl.FootReachM <= 0 || pl.FootReachM > 60) errors.Add(d.Id + ": footReachM must be above 0, at most 60");
                if (pl.StampFoot != -1f && (pl.StampFoot < 0 || pl.StampFoot > 0.5f || d.Kind != Structure)) errors.Add(d.Id + ": stampFoot must be 0-0.5 and belongs only to structures");
                if (pl.FanM < 0 || pl.FanM > 30 || (pl.FanM > 0 && pl.FootRiseM <= 0)) errors.Add(d.Id + ": fanM must be 0-30 and needs footRiseM");
                if (pl.EditMinSizeM < 0 || pl.EditMinSizeM > 20) errors.Add(d.Id + ": editMinSizeM must be 0-20");
                if (pl.EditMinSizeM > 0 && (d.Parts.Count != 1 || d.Parts[0].Shape != ObjectPart.Rock || pl.ClusterCount != 1 || pl.FootRiseM > 0))
                    errors.Add(d.Id + ": editMinSizeM needs one rock part, no clusters and no footRiseM");
                if (pl.EditMinSizeM > 0 && ObjectField.BoulderSideR * d.FootprintRadius() * pl.EditMinSizeM < 0.75f * NearField.NodeStep(0))
                    errors.Add(d.Id + ": editMinSizeM is too small for boulder edits to mesh at the finest step");
                if (pl.Bank != null && (BankSites.Of(pl.Bank) < 0 || pl.PerHectare > 0 || pl.PerHundredM <= 0 || pl.PerHundredM > 800 || pl.FootRiseM > 0 || pl.EditMinSizeM > 0 || pl.ChainMax > 1 || d.Kind == Structure || pl.Biomes.Count > 0))
                    errors.Add(d.Id + ": bank placement needs a known bank site, perHundredM 0-800, no perHectare, biomes, foot, edits, chains or structures");
                if (pl.CaveIce && pl.Cave != ObjectField.CaveStalactite && pl.Cave != ObjectField.CaveStalagmite) errors.Add(d.Id + ": caveIce belongs only to stalactite and stalagmite placement");
                if (!pl.CaveIce && (pl.Cave == ObjectField.CaveStalactite || pl.Cave == ObjectField.CaveStalagmite) && pl.SizeMaxM > Underground.DripEditM) errors.Add(d.Id + $": dripstone over {Underground.DripEditM:F0} m is cave rock, so sizeMaxM must not pass it");
                if (pl.Bank == null && pl.Cave == 0 && pl.PerHundredM != 0) errors.Add(d.Id + ": perHundredM belongs only to bank and cave placement");
                if (pl.Cave < 0 || (pl.Cave > 0 && (pl.PerHundredM <= 0 || pl.PerHundredM > 200 || pl.PerHectare > 0 || pl.Bank != null || pl.Discovery > 0 || pl.Biomes.Count > 0 || pl.FootRiseM > 0 || pl.EditMinSizeM > 0 || pl.ChainMax > 1 || (d.Kind == Structure) != ObjectField.IsMineKind(pl.Cave))))
                    errors.Add(d.Id + ": cave placement needs a known cave spot, perHundredM 0-200, no perHectare, bank, discovery, biomes, foot, edits or chains, and structures exactly for mine spots");
                if (pl.Discovery < 0 || (pl.Discovery > 0 && (d.Kind != Structure || pl.PerHectare > 0 || pl.Bank != null || pl.SpacingM < 200 || pl.SpacingM > 5000 || pl.Chance <= 0 || pl.Chance > 1)))
                    errors.Add(d.Id + ": discovery placement needs a known discovery, a structure, no perHectare or bank, spacingM 200-5000 and chance above 0, at most 1");
                if (pl.Liquid != null && !ObjectField.Pooled(pl.Discovery)) errors.Add(d.Id + ": liquid belongs only to spring, geyser and mud-pot discoveries");
                foreach (var bd in pl.BiomeDensity)
                {
                    string bb = Biomes.BiomeOf(bd.Biome ?? "");
                    if (bd.Scale < 0 || bd.Scale > MaxDensityScale) errors.Add(d.Id + ": biomeDensity scale must be 0-" + MaxDensityScale);
                    if (pl.Biomes.Count > 0 && !pl.Biomes.Contains(bb)) errors.Add(d.Id + ": biomeDensity " + bd.Biome + " is not in its biomes");
                    if (biomeIds != null && !Contains(biomeIds, bb)) errors.Add(d.Id + ": unknown biome " + bd.Biome);
                }
                if (biomeIds != null)
                    foreach (var b in pl.Biomes)
                        if (!Contains(biomeIds, b)) errors.Add(d.Id + ": unknown biome " + b);
            }
            if (lib.Objects.Count > MaxDefs) errors.Add("at most " + MaxDefs + " object defs");
            lib.Terrain.Validate(errors);
            lib.Foliage.Validate(errors);
            var towns = new HashSet<string>();
            foreach (var t in lib.Towns)
            {
                if (string.IsNullOrEmpty(t.Id) || !towns.Add(t.Id)) errors.Add("town without unique id " + t.Id);
                if (!(t.WaterM > 0 && t.LaneWidthM > 0 && t.SeekM >= 0)) errors.Add("town " + t.Id + ": distances out of range");
                if (biomeIds != null)
                    foreach (var b in t.Biomes)
                        if (!Contains(biomeIds, b)) errors.Add("town " + t.Id + ": unknown biome " + b);
                int markets = 0, farms = 0, civics = 0, harbours = 0;
                foreach (var d in t.Districts)
                {
                    if (d.Role < 0) { errors.Add("town " + t.Id + ": unknown district role"); continue; }
                    string role = TownDistrict.RoleNames[d.Role];
                    if (d.Role == TownDistrict.Market) markets++;
                    if (d.Role == TownDistrict.Farm) farms++;
                    if (d.Role == TownDistrict.Civic) civics++;
                    if (d.Role == TownDistrict.Harbour) harbours++;
                    if (d.Role != TownDistrict.Farm && (d.Fence.Length > 0 || d.FieldsMax != 0 || d.FieldM != 0 || d.FieldGapM != 0)) errors.Add("town " + t.Id + ": fence and fields belong to the farm district, not " + role);
                    foreach (var s in d.Pieces)
                        if (s.Place >= 0 && !d.Fits(s.Place)) errors.Add("town " + t.Id + ": a " + role + " district cannot place " + s.ObjectId + " at " + TownSite.PlaceNames[s.Place]);
                }
                if (markets != 1) errors.Add("town " + t.Id + ": needs exactly one market district");
                if (farms > 1) errors.Add("town " + t.Id + ": at most one farm district");
                if (civics > 1) errors.Add("town " + t.Id + ": at most one civic district");
                if (harbours > 1) errors.Add("town " + t.Id + ": at most one harbour district");
                if (!(t.SetbackM >= 0 && t.GapM >= 0)) errors.Add("town " + t.Id + ": plot spacing out of range");
                foreach (var s in t.Sites)
                {
                    var od = lib.Objects.Find(o => o.Id == s.ObjectId);
                    if (od == null) errors.Add("town " + t.Id + ": unknown object " + s.ObjectId);
                    else if (od.Kind != "structure") errors.Add("town " + t.Id + ": " + s.ObjectId + " is not a structure");
                    if (s.Place < 0) errors.Add("town " + t.Id + ": unknown place for " + s.ObjectId);
                    if (!(s.Min >= 0 && s.Max >= s.Min)) errors.Add("town " + t.Id + ": count out of range for " + s.ObjectId);
                    if (s.Place == TownSite.Landmark && (od == null || od.Parts.Count == 0 || od.Parts[0].Shape != ObjectPart.TownLandmark)) errors.Add("town " + t.Id + ": the landmark place takes a town-landmark object, not " + s.ObjectId);
                }
                if (t.Waterfront != null)
                    foreach (var s in t.Waterfront.Goods)
                    {
                        if (lib.Objects.Find(o => o.Id == s.ObjectId)?.Kind != "structure") errors.Add("town " + t.Id + ": waterfront goods need a structure, not " + s.ObjectId);
                        if (!(s.Min >= 0 && s.Max >= s.Min)) errors.Add("town " + t.Id + ": count out of range for " + s.ObjectId);
                    }
                if (t.Tier < 0) errors.Add("town " + t.Id + ": unknown tier");
                bool rising = true;
                for (int k = 0; k < t.Rings.Length; k++) rising &= t.Rings[k] > (k == 0 ? 0f : t.Rings[k - 1]);
                if (!(t.Buildings > 0) || !rising || t.Fronts.Count != t.Rings.Length + 1) errors.Add("town " + t.Id + ": needs buildings above 0, rings in rising order and one front more than rings");
                if (!(t.Quality >= 0 && t.Share > 0 && t.Share <= 1 && t.FieldsMin >= 0 && t.FieldsMax >= t.FieldsMin)) errors.Add("town " + t.Id + ": tier settings out of range");
                if (!string.IsNullOrEmpty(t.Wall) || t.GateM > 0)
                {
                    var wd = lib.Objects.Find(o => o.Id == t.Wall);
                    if (wd == null || wd.Kind != Structure || wd.Placement.PerHectare > 0) errors.Add("town " + t.Id + ": wall " + t.Wall + " must be a structure placed only by towns");
                    if (!(t.GateM > 0 && t.WallGapM >= 0)) errors.Add("town " + t.Id + ": wall needs gateM above 0, gapM at least 0");
                    if (!(t.WallHeightM > 0)) errors.Add("town " + t.Id + ": wall needs heightM above 0");
                    if (wd != null && (wd.Parts[0].Shape != ObjectPart.TownWall || wd.Variants != Structures.Styles * Structures.TownWallGrades)) errors.Add("town " + t.Id + ": wall " + t.Wall + " needs shape town-wall with one variant per style and grade");
                    var bd = lib.Objects.Find(o => o.Id == t.BedFence);
                    if (bd == null || bd.Kind != Structure || bd.Placement.PerHectare > 0 || t.BedFence == t.Wall) errors.Add("town " + t.Id + ": garden fence " + t.BedFence + " must be a structure of its own placed only by towns");
                    var yd = lib.Objects.Find(o => o.Id == t.YardWall);
                    if (!string.IsNullOrEmpty(t.YardWall) && (yd == null || yd.Kind != Structure || yd.Placement.PerHectare > 0 || yd.Parts[0].Shape != ObjectPart.TownWall || yd.Variants != Structures.Styles || t.YardWall == t.Wall || t.YardWall == t.BedFence)) errors.Add("town " + t.Id + ": yard wall " + t.YardWall + " must be a town-wall structure of its own, one variant per style, placed only by towns");
                    var gd = lib.Objects.Find(o => o.Id == t.Gate);
                    if (!string.IsNullOrEmpty(t.Gate) && (gd == null || gd.Kind != Structure || gd.Placement.PerHectare > 0)) errors.Add("town " + t.Id + ": gate " + t.Gate + " must be a structure placed only by towns");
                }
                if (!string.IsNullOrEmpty(t.Fence) || t.FieldsMax > 0)
                {
                    var fd = lib.Objects.Find(o => o.Id == t.Fence);
                    if (fd == null || fd.Kind != Structure || fd.Placement.PerHectare > 0) errors.Add("town " + t.Id + ": fence " + t.Fence + " must be a structure placed only by towns");
                    if (!(t.FieldM > 0 && t.FieldGapM >= 0)) errors.Add("town " + t.Id + ": farm needs fieldM above 0, gapM at least 0");
                }
                if (!string.IsNullOrEmpty(t.LaneLight) || t.LaneLightM > 0)
                {
                    var ld = lib.Objects.Find(o => o.Id == t.LaneLight);
                    if (ld == null || ld.Kind != Structure || ld.Placement.PerHectare > 0 || !(t.LaneLightM >= 4)) errors.Add("town " + t.Id + ": laneLight " + t.LaneLight + " must be a structure placed only by towns, laneLightM at least 4");
                }
            }
            var rd = lib.Roads;
            for (int i = 0; i < rd.Surfaces.Count; i++)
            {
                var sd = rd.Surfaces[i];
                string at = "roads.surfaces." + sd.Id;
                if (string.IsNullOrEmpty(sd.Id) || rd.Surfaces.FindIndex(o => o.Id == sd.Id) != i) errors.Add(at + ": id missing or duplicated");
                if (sd.PatternIndex < 0) errors.Add(at + ": unknown pattern " + sd.Pattern);
                if ((sd.Pattern == "ruts" || sd.Pattern == "furrows") && !(sd.RutSpacingM > 0 && sd.Ruts > 0)) errors.Add(at + ": ruts need rutSpacingM and ruts above 0");
                if (!(sd.Strength >= 0 && sd.Strength <= 1 && sd.Ruts >= 0 && sd.Ruts <= 1 && sd.Centre >= 0 && sd.Centre <= 1 && sd.Fray >= 0 && sd.Fray <= 1 && sd.Wear >= 0 && sd.Wear <= 1 && sd.RutSpacingM >= 0 && sd.RutSpacingM < 4)) errors.Add(at + ": strengths must be in 0..1, rutSpacingM in 0..4");
            }
            for (int c = 0; c < RoadDef.ClassNames.Length; c++)
                if (rd.Surfaces.Count > 0 && rd.SurfaceOf(c) == null) errors.Add("roads.classes." + RoadDef.ClassNames[c] + ": unknown surface '" + rd.Classes[c] + "'");
            if (!string.IsNullOrEmpty(rd.BridgeObject))
            {
                var bd = lib.Objects.Find(o => o.Id == rd.BridgeObject);
                if (bd == null || bd.Kind != "structure" || bd.Placement.PerHectare > 0 || bd.Placement.SizeMinM != bd.Placement.SizeMaxM || bd.Placement.SizeMinM <= 0) errors.Add("roads: bridge " + rd.BridgeObject + " needs a structure with no perHectare and one size");
                if (!(rd.SpanM > 0 && rd.RiverM > 0 && rd.RiverM < rd.SpanM && rd.ClearM >= 0)) errors.Add("roads: bridge distances out of range");
            }
            return errors;
        }

        static bool Contains(IReadOnlyList<string> list, string s)
        {
            for (int i = 0; i < list.Count; i++) if (list[i] == s) return true;
            return false;
        }

        public static int ShapeOf(string name) => Array.IndexOf(ObjectPart.ShapeNames, name);

        public static int Tri(string value)
        {
            if (string.IsNullOrEmpty(value)) return -1;
            return value == "on" || value == "solid" ? 1 : value == "off" || value == "none" ? 0 : -2;
        }
    }
}
