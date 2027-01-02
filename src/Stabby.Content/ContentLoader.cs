using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using Stabby.World;

namespace Stabby.Content
{
    public static class ContentLoader
    {
        public const int BiomeSchemaVersion = 1;
        public const int MaterialSchemaVersion = 8;
        public const int GeologySchemaVersion = 1;
        public const int ObjectSchemaVersion = 8;
        public const int CreatureSchemaVersion = 2;
        public const int SkySchemaVersion = 2;
        public const int CaveSchemaVersion = 1;
        public const int PeopleSchemaVersion = 1;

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
            return ParseBiomes(File.ReadAllText(path), path);
        }

        public static MaterialLibrary LoadMaterials(string contentRoot)
        {
            var path = Path.Combine(contentRoot, "materials.json");
            return ParseMaterials(File.ReadAllText(path), path, LoadGeology(contentRoot));
        }

        public static GeologyLibrary LoadGeology(string contentRoot)
        {
            var path = Path.Combine(contentRoot, "geology.json");
            return ParseGeology(File.ReadAllText(path), path);
        }

        public static GeologyLibrary ParseGeology(string json, string source)
        {
            var root = Root(json, source, GeologySchemaVersion);
            var g = new GeologyLibrary();
            foreach (var f in root.Objects("formations", true))
            {
                var d = new FormationDef
                {
                    Id = f.String("id", ""), Name = f.String("name", ""), Cycles = f.Int("cycles", 0), CycleVary = f.Float("cycleVary", 0), Layering = f.Float("layering", 0),
                    FractureSpacingM = f.Float("fractureSpacingM", 0), FractureStrikeDeg = f.Float("fractureStrikeDeg", 0), FractureSpread = f.Float("fractureSpread", 0),
                    Weathering = f.Float("weathering", 0), Permeability = f.Float("permeability", 0), WeathersTo = f.String("weathersTo", null),
                };
                foreach (var m in f.Objects("members", true))
                {
                    d.Members.Add(new MemberDef { Stratum = m.String("stratum", ""), ThicknessM = m.Float("thicknessM", 0), Strength = m.Float("strength", 0) });
                    m.End();
                }
                g.Formations.Add(d);
                f.End();
            }
            foreach (var c in root.Objects("columns", true))
            {
                g.Columns.Add(new ColumnDef { Id = c.String("id", ""), BaseM = c.Float("baseM", 0), Formations = c.Strings("formations", new List<string>()) });
                c.End();
            }
            root.End();
            Check(GeologyLibrary.Validate(g), source);
            return g;
        }

        public static ObjectLibrary LoadObjects(string contentRoot, IReadOnlyList<string> biomeIds = null)
        {
            var path = Path.Combine(contentRoot, "objects.json");
            var lib = ParseObjects(File.ReadAllText(path), biomeIds, path, LoadMaterials(contentRoot));
            lib.Peoples = LoadPeoples(contentRoot, biomeIds, lib.Styles);
            return lib;
        }

        public static List<PeopleDef> LoadPeoples(string contentRoot, IReadOnlyList<string> biomeIds, IReadOnlyList<ArchStyle> styles)
        {
            var path = Path.Combine(contentRoot, "peoples.json");
            return ParsePeoples(File.ReadAllText(path), biomeIds, styles, path);
        }

        public static List<PeopleDef> ParsePeoples(string json, IReadOnlyList<string> biomeIds, IReadOnlyList<ArchStyle> styles, string source)
        {
            var root = Root(json, source, PeopleSchemaVersion);
            var list = new List<PeopleDef>();
            foreach (var k in root.Objects("peoples", true))
            {
                var d = new PeopleDef { Id = k.String("id", ""), Name = k.String("name", ""), About = k.String("about", ""), Habitat = k.String("habitat", PeopleDef.Surface), Family = k.String("family", "") };
                foreach (var b in k.Objects("biomes", true))
                {
                    string id = b.String("id", "");
                    if (d.Biomes.ContainsKey(id)) throw new InvalidDataException(source + ": " + d.Id + " lists biome " + id + " twice");
                    d.Biomes[id] = b.Float("weight", 0);
                    b.End();
                }
                d.Families = k.Strings("families", new List<string>());
                var hh = k.Object("household");
                if (hh != null)
                {
                    var size = hh.Floats("size", null);
                    if (size != null && size.Length != 2) throw new InvalidDataException(source + ": " + d.Id + " household size needs 2 numbers");
                    if (size != null) { d.HouseholdMin = (int)size[0]; d.HouseholdMax = (int)size[1]; }
                    d.Partnered = hh.Float("partnered", d.Partnered);
                    d.Elders = hh.Float("elders", d.Elders);
                    hh.End();
                }
                var nm = k.Object("names");
                if (nm != null)
                {
                    d.GivenNames = nm.Strings("given", new List<string>());
                    d.FamilyNames = nm.Strings("family", new List<string>());
                    d.KeepOwnName = nm.Float("keepOwn", 0);
                    nm.End();
                }
                k.End();
                list.Add(d);
            }
            root.End();
            Check(PeopleDef.Validate(list, biomeIds, styles), source);
            return list;
        }

        public static CreatureLibrary LoadCreatures(string contentRoot, IReadOnlyList<string> biomeIds = null)
        {
            var path = Path.Combine(contentRoot, "creatures.json");
            return ParseCreatures(File.ReadAllText(path), biomeIds, path, LoadMaterials(contentRoot));
        }

        public static SkyDef LoadSky(string contentRoot)
        {
            var path = Path.Combine(contentRoot, "sky.json");
            return ParseSky(File.ReadAllText(path), path);
        }

        public static CaveLibrary LoadCaves(string contentRoot)
        {
            var path = Path.Combine(contentRoot, "caves.json");
            return ParseCaves(File.ReadAllText(path), path);
        }

        public static CaveLibrary ParseCaves(string json, string source)
        {
            var root = Root(json, source, CaveSchemaVersion);
            var l = new CaveLibrary { Chance = root.Float("chance", 0), CrystalChance = root.Float("crystalChance", 0), IceChance = root.Float("iceChance", 0), IceMaxTempC = root.Float("iceMaxTempC", 0), ObsidianChance = root.Float("obsidianChance", 0), ObsidianMinTempC = root.Float("obsidianMinTempC", 0), ObsidianMaxRainMm = root.Float("obsidianMaxRainMm", 0) };
            var cell = Pair(root, "crystalCell", DefaultCell, source);
            l.CellMin = cell[0];
            l.CellMax = cell[1];
            var lights = root.Object("lights");
            if (lights != null)
            {
                l.LightChance = lights.Float("chance", 0);
                l.LightMost = lights.Int("most", 0);
                l.SkylightChance = lights.Float("skylightChance", 0);
                l.SkylightDepthM = lights.Float("skylightDepthM", l.SkylightDepthM);
                l.SkylightRadiusM = lights.Float("skylightRadiusM", l.SkylightRadiusM);
                lights.End();
            }
            foreach (var k in root.Objects("classes", true))
            {
                var nodes = Pair(k, "nodes", null, source);
                var radius = Pair(k, "radius", null, source);
                var edge = Pair(k, "edge", null, source);
                var chamber = Pair(k, "chamber", DefaultChamber, source);
                var hall = Pair(k, "hall", DefaultHall, source);
                var bridge = Pair(k, "bridge", DefaultBridge, source);
                l.Classes.Add(new CaveClass
                {
                    Id = k.String("id", ""), Fallback = k.String("fallback", ""), Weight = k.Float("weight", 0),
                    MinNodes = (int)nodes[0], MaxNodes = (int)nodes[1], Loops = k.Int("loops", 0), Entrances = k.Int("entrances", 1), Bridges = k.Int("bridges", 0),
                    RadiusMin = radius[0], RadiusMax = radius[1], EdgeMin = edge[0], EdgeMax = edge[1], Turn = k.Float("turn", 0),
                    ChamberChance = k.Float("chamberChance", 0), ChamberMin = chamber[0], ChamberMax = chamber[1],
                    HallMin = hall[0], HallMax = hall[1], BridgeMin = bridge[0], BridgeMax = bridge[1],
                    Warp = k.Float("warp", 0), Lumps = k.Float("lumps", 0), RoomLumps = k.Float("roomLumps", 0),
                });
                k.End();
            }
            root.End();
            Check(CaveLibrary.Validate(l), source);
            return l;
        }

        static readonly float[] DefaultChamber = { 18f, 28f }, DefaultHall = { 0f, 0f }, DefaultBridge = { 9f, 12f }, DefaultCell = { 14f, 22f };

        static float[] Pair(Json j, string key, float[] fallback, string source)
        {
            var f = j.Floats(key, fallback);
            if (f == null || f.Length != 2) throw new InvalidDataException(source + ": " + key + " must be [min, max]");
            return f;
        }

        public static SkyDef ParseSky(string json, string source)
        {
            var root = Root(json, source, SkySchemaVersion);
            var d = new SkyDef
            {
                DayLengthS = root.Float("dayLengthS", 0), StartHour = root.Float("startHour", 0),
                Sun = Orbit(root.Object("sun")), Moon = Orbit(root.Object("moon")),
                MoonColor = Color(root, "moonColor", source), MoonIntensity = root.Float("moonIntensity", 0),
                MoonSwitchHeight = root.Float("moonSwitchHeight", 0), MoonFadeHeight = root.Float("moonFadeHeight", 0),
                MoonCycleDays = root.Float("moonCycleDays", 0), MoonStartPhase = root.Float("moonStartPhase", 0),
                NewMoonLight = root.Float("newMoonLight", 0), NewMoonAmbient = root.Float("newMoonAmbient", 0),
                MoonGlow = root.Float("moonGlow", 0), StarBrightness = root.Float("starBrightness", 0),
                Clouds = Clouds(root.Objects("clouds", true)), Weather = Weather(root.Object("weather"), source),
            };
            foreach (var s in root.Objects("stops", true))
            {
                d.Stops.Add(new SkyStop
                {
                    SunHeight = s.Float("sunHeight", 0), Sky = Color(s, "sky", source), Zenith = Color(s, "zenith", source), Glow = Color(s, "glow", source), AmbientSky = Color(s, "ambientSky", source),
                    AmbientGround = Color(s, "ambientGround", source), Sun = Color(s, "sun", source), SunIntensity = s.Float("sunIntensity", 0),
                });
                s.End();
            }
            root.End();
            Check(SkyDef.Validate(d), source);
            return d;
        }

        static List<CloudDef> Clouds(List<Json> layers)
        {
            var list = new List<CloudDef>();
            foreach (var o in layers)
            {
                list.Add(new CloudDef
                {
                    Kind = o.String("kind", ""), Density = o.Float("density", -1), HeightM = o.Float("heightM", 0), ThicknessM = o.Float("thicknessM", 0),
                    ScaleM = o.Float("scaleM", 0), WindDirDeg = o.Float("windDirDeg", -1), WindSpeedMs = o.Float("windSpeedMs", -1), Churn = o.Float("churn", -1),
                    CoverClear = o.Float("coverClear", -1), CoverOvercast = o.Float("coverOvercast", -1), FogBandM = o.Float("fogBandM", 0),
                    VeilScaleM = o.Float("veilScaleM", 0), VeilFloor = o.Float("veilFloor", 0),
                });
                o.End();
            }
            return list;
        }

        static WeatherDef Weather(Json o, string source)
        {
            if (o == null) return null;
            var w = new WeatherDef
            {
                SpellS = o.Float("spellS", 0), CoverMin = o.Float("coverMin", -1), CoverMax = o.Float("coverMax", -1), WetFrom = o.Float("wetFrom", -1),
                SnowBelowC = o.Float("snowBelowC", -99), SleetBandC = o.Float("sleetBandC", 0), MinPx = o.Float("minPx", 0),
                OvercastSun = o.Float("overcastSun", -1), OvercastSky = o.Float("overcastSky", -1),
                Rain = Precip(o.Object("rain"), source), Snow = Precip(o.Object("snow"), source),
            };
            o.End();
            return w;
        }

        static PrecipLook Precip(Json o, string source)
        {
            if (o == null) return null;
            var p = new PrecipLook
            {
                Count = o.Int("count", -1), FallMs = o.Float("fallMs", 0), LengthM = o.Float("lengthM", 0), WidthM = o.Float("widthM", 0),
                SwayM = o.Float("swayM", -1), Alpha = o.Float("alpha", -1), Color = Color(o, "color", source),
            };
            o.End();
            return p;
        }

        static Orbit Orbit(Json o)
        {
            if (o == null) return null;
            var r = new Orbit { NoonElevationDeg = o.Float("noonElevationDeg", 0), NoonAzimuthDeg = o.Float("noonAzimuthDeg", 0), HourOffset = o.Float("hourOffset", 0) };
            o.End();
            return r;
        }

        static Rgb Color(Json j, string key, string source)
        {
            var f = j.Floats(key, null);
            if (f == null || f.Length != 3) throw new InvalidDataException(source + ": " + key + " must be [r, g, b]");
            return new Rgb(f[0], f[1], f[2]);
        }

        public static WorldSketch LoadSketch(string contentRoot, string relativePath, WorldConfig c) =>
            SketchFile.Read(File.ReadAllText(Path.Combine(contentRoot, relativePath)), c);

        static Json Root(string json, string source, int schemaVersion)
        {
            var root = Json.Parse(json, source);
            if (root.IsNull) throw new InvalidDataException(source + " is empty");
            int v = root.Int("schemaVersion", 0);
            if (v != schemaVersion)
                throw new InvalidDataException(source + ": schemaVersion " + v + ", expected " + schemaVersion);
            return root;
        }

        static void Check(List<string> errors, string source)
        {
            if (errors.Count > 0) throw new InvalidDataException(source + ": " + string.Join("; ", errors));
        }

        static float Nan(Json j, string key) => j.FloatOrNull(key) ?? float.NaN;

        static uint Hex(string s) => uint.Parse(s.TrimStart('#'), NumberStyles.HexNumber, CultureInfo.InvariantCulture);

        static uint Hex(string s, string path, string field) =>
            s.Length == 7 && s[0] == '#' && uint.TryParse(s.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var v)
                ? v : throw new InvalidDataException(path + ": " + field + " '" + s + "' is not #rrggbb");

        public static List<BiomeDef> ParseBiomes(string json, string source)
        {
            var root = Root(json, source, BiomeSchemaVersion);
            var defs = new List<BiomeDef>();
            foreach (var b in root.Objects("biomes"))
            {
                defs.Add(new BiomeDef
                {
                    Id = b.String("id", ""), Name = b.String("name", ""),
                    TempMinC = b.Float("tempMinC", 0), TempMaxC = b.Float("tempMaxC", 0),
                    PrecipMinMm = b.Float("precipMinMm", 0), PrecipMaxMm = b.Float("precipMaxMm", 0),
                    Color = Hex(b.String("color", "#ff00ff")),
                    HeightMinM = Nan(b, "heightMinM"), HeightMaxM = Nan(b, "heightMaxM"),
                    WaterWithinM = Nan(b, "waterWithinM"), WaterRiseM = Nan(b, "waterRiseM"), CoastWithinM = Nan(b, "coastWithinM"),
                    ReliefKind = Array.IndexOf(Relief.Names, b.String("relief", "")), Tags = b.Strings("tags", new List<string>()),
                });
                foreach (var v in b.Objects("variants"))
                {
                    var variant = new BiomeVariant
                    {
                        Id = v.String("id", ""), Name = v.String("name", ""), Weight = v.Float("weight", 0),
                        Wet = v.Float("wet", 0), Slope = v.Float("slope", 0), High = v.Float("high", 0),
                        Fertile = v.Float("fertile", 0), Soil = v.Float("soil", 0), Flood = v.Float("flood", 0),
                        ReliefKind = v.Has("relief") ? Array.IndexOf(Relief.Names, v.String("relief", "")) is int r && r >= 0 ? r : -2 : -1,
                    };
                    var rock = v.Object("rock");
                    if (rock != null)
                    {
                        variant.Rock = new float[GeoFields.KindNames.Length];
                        for (int k = 0; k < variant.Rock.Length; k++) variant.Rock[k] = rock.Float(GeoFields.KindNames[k], 0);
                        rock.End();
                    }
                    defs[defs.Count - 1].Variants.Add(variant);
                    v.End();
                }
                b.End();
            }
            root.End();
            Check(Biomes.Validate(defs), source);
            return defs;
        }

        public static MaterialLibrary ParseMaterials(string json, string source, GeologyLibrary geology)
        {
            var root = Root(json, source, MaterialSchemaVersion);
            var lib = new MaterialLibrary
            {
                OffsetAmplitudeM = root.Float("offsetAmplitudeM", 0),
                OffsetWavelengthM = root.Float("offsetWavelengthM", 0),
                TiltPerKm = root.Float("tiltPerKm", 0),
                FaultSpacingM = root.Float("faultSpacingM", 0),
                FaultThrowM = root.Float("faultThrowM", 0),
                FaultWanderM = root.Float("faultWanderM", 0),
                FaultZoneM = root.Float("faultZoneM", 0),
                BlockDipPerKm = root.Float("blockDipPerKm", 0),
                KitLightnessCap = root.Float("kitLightnessCap", 0),
                GroundLightnessCap = root.Float("groundLightnessCap", 0),
            };
            var surface = root.Object("surface");
            lib.Surface = surface == null ? null : Surface(surface);
            foreach (var l in root.Objects("liquids")) lib.Liquids.Add(Liquid(l, source));
            var look = root.Object("look");
            lib.Look = look == null ? null : new LookDef
            {
                NoiseContrast = look.Float("noiseContrast", 0), AlbedoVar = look.Float("albedoVar", 0),
                DetailWavelengthM = look.Float("detailWavelengthM", 0), DetailLacunarity = look.Float("detailLacunarity", 0),
                DetailOctaves = look.Int("detailOctaves", 0), DetailGain = look.Float("detailGain", 0), Saturation = look.Float("saturation", 0),
                Roughness = look.Float("roughness", 0), Specular = look.Float("specular", 0), RoughnessVar = look.Float("roughnessVar", 0),
            };
            look?.End();
            var sinter = root.Object("sinter");
            lib.Sinter = sinter == null ? null : new SinterDef
            {
                White = Hex(sinter.String("white", ""), source, "sinter.white"), Ochre = Hex(sinter.String("ochre", ""), source, "sinter.ochre"),
                Orange = Hex(sinter.String("orange", ""), source, "sinter.orange"), Roughness = sinter.Float("roughness", 0),
            };
            sinter?.End();
            var mud = root.Object("mud");
            lib.Mud = mud == null ? null : new MudDef
            {
                Surface = Hex(mud.String("surface", ""), source, "mud.surface"),
                Clay = Hex(mud.String("clay", ""), source, "mud.clay"), Grey = Hex(mud.String("grey", ""), source, "mud.grey"), Roughness = mud.Float("roughness", 0),
            };
            mud?.End();
            var peat = root.Object("peat");
            lib.Peat = peat == null ? null : new PeatDef
            {
                Wet = Hex(peat.String("wet", ""), source, "peat.wet"), Dark = Hex(peat.String("dark", ""), source, "peat.dark"),
                Fibre = Hex(peat.String("fibre", ""), source, "peat.fibre"), Roughness = peat.Float("roughness", 0),
            };
            peat?.End();
            var walls = root.Object("walls");
            lib.Walls = walls == null ? null : new WallDef
            {
                Vein = Hex(walls.String("vein", ""), source, "walls.vein"), Ore = Hex(walls.String("ore", ""), source, "walls.ore"),
                Crust = Hex(walls.String("crust", ""), source, "walls.crust"), VeinWidthM = walls.Float("veinWidthM", 0),
                SeepDark = walls.Float("seepDark", -1), CrackDepth = walls.Float("crackDepth", -1),
            };
            walls?.End();
            foreach (var v in root.Objects("variants"))
            {
                lib.Variants.Add(new SurfaceVariant
                {
                    Id = v.String("id", ""), Pattern = v.String("pattern", ""), Normal = v.Float("normal", 0), Relief = v.Float("relief", 0),
                    Roughness = v.Float("roughness", 0), Tint = v.Floats("tint", Array.Empty<float>()),
                });
                v.End();
            }
            var wakes = root.Object("wakes");
            if (wakes != null)
            {
                var w0 = new WakeDef();
                lib.Wakes = new WakeDef
                {
                    FadePixels = wakes.Float("fadePixels", w0.FadePixels), FullPixels = wakes.Float("fullPixels", w0.FullPixels),
                    RingAmplitude = wakes.Float("ringAmplitude", w0.RingAmplitude), VAmplitude = wakes.Float("vAmplitude", w0.VAmplitude), NormalStrength = wakes.Float("normalStrength", w0.NormalStrength),
                    RefSpeedMps = wakes.Float("refSpeedMps", w0.RefSpeedMps), RefSizeM = wakes.Float("refSizeM", w0.RefSizeM),
                    SpeedExponent = wakes.Float("speedExponent", w0.SpeedExponent), SizeExponent = wakes.Float("sizeExponent", w0.SizeExponent),
                    MaxGain = wakes.Float("maxGain", w0.MaxGain), SpeedSmoothS = wakes.Float("speedSmoothS", w0.SpeedSmoothS),
                    TrailLifeS = wakes.Float("trailLifeS", w0.TrailLifeS), TrailSpacingM = wakes.Float("trailSpacingM", w0.TrailSpacingM), TrailPoints = wakes.Int("trailPoints", w0.TrailPoints),
                    TrailLengthM = wakes.Float("trailLengthM", w0.TrailLengthM), CreatureMinGain = wakes.Float("creatureMinGain", w0.CreatureMinGain),
                    IdleAmplitudeM = wakes.Float("idleAmplitudeM", w0.IdleAmplitudeM), IdleWidthM = wakes.Float("idleWidthM", w0.IdleWidthM), IdleWavelengthM = wakes.Float("idleWavelengthM", w0.IdleWavelengthM),
                    IdleReachM = wakes.Float("idleReachM", w0.IdleReachM), IdlePeriodS = wakes.Float("idlePeriodS", w0.IdlePeriodS),
                };
                wakes.End();
            }
            var strata = new List<StratumDef>();
            foreach (var s in root.Objects("strata"))
            {
                strata.Add(new StratumDef
                {
                    Id = s.String("id", ""), Name = s.String("name", ""),
                    Color = s.Has("color") || !s.Has("rock") ? Hex(s.String("color", "#ff00ff")) : 0u,
                    Rock = s.Has("rock") ? s.String("rock", "") : null,
                });
                s.End();
            }
            lib.Strata = strata;
            foreach (var m in root.Objects("materials"))
            {
                lib.Materials.Add(new LibraryMaterial { Stones = StoneBedOf(m.Object("stones")), Daub = DaubOf(m.Object("daub")), Masonry = MasonryOf(m.Object("masonry")), Wood = WoodOf(m.Object("wood")), Id = m.String("id", ""), Name = m.String("name", ""), Color = Hex(m.String("color", "#ff00ff")), Glow = m.Float("glow", 0), JointM = m.Float("jointM", 0), BedM = m.Float("bedM", 0), Translucency = m.Float("translucency", 0), Grime = m.Float("grime", 0), Sheen = m.Float("sheen", 1), GlowPattern = Array.IndexOf(LibraryMaterial.GlowPatterns, m.String("glowPattern", "facet")), KeepHue = m.Bool("keepHue", false), Rust = m.Bool("rust", false), Ground = GroundProfileOf(m.Object("ground")), Pattern = PatternOf(m.Object("pattern")) });
                m.End();
            }
            var kit = root.Object("kit");
            if (kit != null)
            {
                foreach (var name in MaterialLibrary.KitNames)
                    if (kit.Has(name)) lib.Kit[name] = kit.Strings(name, new List<string>());
                kit.End();
            }
            root.End();
            var errors = new List<string>();
            geology.ApplyTo(lib, errors);
            Check(errors, source);
            lib.StrataAroundRocks();
            lib.FillCoats();
            Check(MaterialLibrary.Validate(lib), source);
            return lib;
        }

        static float[] PatternOf(Json g) => g == null ? null : Array.ConvertAll(LibraryMaterial.PatternNames, k => g.Float(k, 0));

        static GroundProfile GroundProfileOf(Json g)
        {
            if (g == null) return null;
            var p = new GroundProfile { Grain = Array.IndexOf(GroundProfile.Grains, g.String("grain", "")), Normal = g.Float("normal", 1), Roughness = g.Float("roughness", 0.85f), Wet = g.Float("wet", 1), Rock = g.Float("rock", 0), Coat = Array.IndexOf(SurfaceDetail.CoatKinds, g.String("coat", "soil")), Repose = g.Float("repose", 0.9f),
                Family = Array.IndexOf(GroundProfile.Families, g.String("family", "")), CoverOrder = g.Int("coverOrder", 0), Coverage = g.Float("coverage", 1), Edge = Array.IndexOf(GroundProfile.Edges, g.String("edge", "soft")),
                LeafShare = g.Float("leafShare", 0), OwnStone = g.Float("ownStone", 0), Clods = g.Float("clods", 1), Blocks = g.Float("blocks", 0), Warp = g.Float("warp", 0), Under = g.String("under", null), BiomeTone = g.Bool("biomeTone", false) };
            var far = g.Floats("far", null);
            if (far != null && far.Length == 2) { p.FarStreak = far[0]; p.FarPatch = far[1]; }
            p.Stones = StoneBedOf(g.Object("stones"));
            g.End();
            return p;
        }

        static StoneBed StoneBedOf(Json s)
        {
            if (s == null) return null;
            var b = new StoneBed { TileM = s.Float("tileM", 1), Round = s.Float("round", 0), Fines = s.Float("fines", 0.3f), Relief = s.Float("relief", 1), Gap = s.Float("gap", 1), FinesColor = Hex(s.String("finesColor", "#807060")), FinesRough = s.Float("finesRoughness", 0.85f) };
            var size = s.Floats("sizeCm", null);
            if (size != null && size.Length == 2) { b.SizeMin = size[0] / 100f; b.SizeMax = size[1] / 100f; }
            var rough = s.Floats("roughness", null);
            if (rough != null && rough.Length == 2) { b.RoughLo = rough[0]; b.RoughHi = rough[1]; }
            (b.Colors, b.Shares) = Shares(s.Objects("palette"));
            b.Laid = LaidOf(s.Object("laid"));
            s.End();
            return b;
        }

        static LaidStones LaidOf(Json s)
        {
            if (s == null) return null;
            var l = new LaidStones { Mean = s.Float("meanCm", 20) / 100f, Gap = s.Float("gapCm", 2) / 100f, Sink = s.Float("sinkCm", 2) / 100f, Dome = s.Float("dome", 0.15f), Spread = s.Float("spread", 0.1f) };
            var size = s.Floats("sizeCm", null);
            if (size != null && size.Length == 2) { l.SizeMin = size[0] / 100f; l.SizeMax = size[1] / 100f; }
            (l.Patches, l.PatchShares) = Shares(s.Objects("patches"));
            s.End();
            return l;
        }

        static Daub DaubOf(Json s)
        {
            if (s == null) return null;
            var d = new Daub { TileM = s.Float("tileM", 2), Grain = s.Float("grain", 0.05f), Tone = s.Float("tone", 0.05f), Wave = s.Float("waveMm", 0.5f) / 1000f, Pits = s.Float("pits", 0.5f), Rough = s.Float("roughness", 0.8f) };
            if (s.Object("straw") is Json w)
            {
                var t = d.Straw = new DaubStraw { PerM2 = w.Float("perM2", 400), Bent = w.Float("bent", 0.3f), Buried = w.Float("buried", 0.4f), Relief = w.Float("reliefMm", 0.6f) / 1000f };
                var size = w.Floats("lengthCm", null);
                if (size != null && size.Length == 2) { t.LengthMin = size[0] / 100f; t.LengthMax = size[1] / 100f; }
                size = w.Floats("widthMm", null);
                if (size != null && size.Length == 2) { t.WidthMin = size[0] / 1000f; t.WidthMax = size[1] / 1000f; }
                (t.Colors, t.Shares) = Shares(w.Objects("palette"));
                w.End();
            }
            if (s.Object("patches") is Json p)
            {
                d.Patches = new DaubPatches { Share = p.Float("share", 0.08f), Size = p.Float("sizeCm", 12) / 100f, Depth = p.Float("depthMm", 1) / 1000f, Ragged = p.Float("ragged", 0.5f), Soft = p.Float("soft", 0.1f), Grain = p.Float("grain", 0.05f), Rough = p.Float("roughness", d.Rough), Plate = p.Float("plateCm", 0) / 100f };
                p.End();
            }
            if (s.Object("cracks") is Json c)
            {
                d.Cracks = new DaubCracks { Cell = c.Float("cellCm", 35) / 100f, Width = c.Float("widthMm", 1) / 1000f, Stretch = c.Float("stretch", 1), Share = c.Float("share", 0.5f), Dark = c.Float("dark", 0.7f) };
                c.End();
            }
            s.End();
            return d;
        }

        static Wood WoodOf(Json s)
        {
            if (s == null) return null;
            var w = new Wood
            {
                Kind = Array.IndexOf(Wood.Kinds, s.String("kind", "")), TileM = s.Float("tileM", 2), WideM = s.Float("wideM", 1), Line = s.Float("lineMm", 7) / 1000f, Lines = s.Float("lines", 0.5f), Fibre = s.Float("fibre", 0.3f),
                Bend = s.Float("bendMm", 10) / 1000f, Blotch = s.Float("blotch", 0.15f), Band = s.Float("band", 0.1f), Cracks = s.Float("cracksPerM2", 10), CrackWidth = s.Float("crackMm", 5) / 1000f, CrackDepth = s.Float("crackDeepMm", 3) / 1000f,
                Checks = s.Float("checks", 0.5f), Knots = s.Float("knotsPerM2", 3), KnotSize = s.Float("knotMm", 20) / 1000f, Ridge = s.Float("ridgeMm", 0.4f) / 1000f,
                BoardM = s.Float("boardCm", 24) / 100f, BoardLongM = s.Float("boardLongM", 2.7f), GapM = s.Float("gapMm", 4) / 1000f, Tone = s.Float("tone", 0.1f),
            };
            var a = s.Object("adze");
            if (a != null)
            {
                w.Adze = new WoodAdze { Pitch = a.Float("longCm", 8) / 100f, Wide = a.Float("wideCm", 17) / 100f, Depth = a.Float("deepMm", 4) / 1000f, Edge = a.Float("edge", 0.3f) };
                a.End();
            }
            var c = s.Object("char");
            if (c != null)
            {
                w.Charred = new WoodChar { CrackWidth = c.Float("crackMm", 4) / 1000f, Depth = c.Float("deepMm", 5) / 1000f, Ash = c.Float("ash", 0.3f) };
                var size = c.Floats("cellCm", null);
                if (size != null && size.Length == 2) { w.Charred.CellMin = size[0] / 100f; w.Charred.CellMax = size[1] / 100f; }
                c.End();
            }
            s.End();
            return w;
        }

        static Masonry MasonryOf(Json s)
        {
            if (s == null) return null;
            var w = new Masonry
            {
                Kind = Array.IndexOf(Masonry.Kinds, s.String("kind", "")), TileM = s.Float("tileM", 2), BedM = s.Float("bedM", 1), Waver = s.Float("waverMm", 10) / 1000f,
                Joint = s.Float("jointMm", 10) / 1000f, JointVary = s.Float("jointVary", 0.5f), Slant = s.Float("slant", 0.05f), Cut = s.Float("cut", 0.1f), Chips = s.Float("chipsMm", 5) / 1000f, Ragged = s.Float("raggedMm", 3) / 1000f, Small = s.Float("small", 0), Step = s.Float("stepCm", 0) / 100f, Split = s.Float("split", 0),
                Proud = s.Float("proudMm", 10) / 1000f, Facet = s.Float("facet", 0.5f), Tooling = s.Float("tooling", 0.5f), Grain = s.Float("grain", 0.1f), Rim = s.Float("rim", 0.1f), Tone = s.Float("tone", 0.1f), Warm = s.Float("warm", 0.05f), Rough = s.Float("roughness", 0.75f),
                Mortar = Hex(s.String("mortar", "#6a6761")),
            };
            var size = s.Floats("heightCm", null);
            if (size != null && size.Length == 2) { w.HeightMin = size[0] / 100f; w.HeightMax = size[1] / 100f; }
            size = s.Floats("lengthCm", null);
            if (size != null && size.Length == 2) { w.LengthMin = size[0] / 100f; w.LengthMax = size[1] / 100f; }
            (w.Colors, w.Shares) = Shares(s.Objects("palette"));
            w.Growths = s.Objects("growths").ConvertAll(g =>
            {
                var d = new MasonryGrowth { Color = Hex(g.String("color", "#808080")), Share = g.Float("share", 0.1f), Size = g.Float("sizeCm", 5) / 100f, Stones = g.Float("stones", 0.5f) };
                g.End();
                return d;
            }).ToArray();
            s.End();
            return w;
        }

        static (uint[] Colors, float[] Shares) Shares(List<Json> list)
        {
            var colors = new uint[list.Count];
            var shares = new float[list.Count];
            for (int i = 0; i < list.Count; i++)
            {
                colors[i] = Hex(list[i].String("color", "#808080"));
                shares[i] = list[i].Float("share", 1);
                list[i].End();
            }
            return (colors, shares);
        }

        static LiquidDef Liquid(Json e, string path)
        {
            string id = e.String("id", "");
            var w = new LiquidDef
            {
                Id = id,
                DeepColor = Hex(e.String("deepColor", ""), path, id + ".deepColor"),
                ShallowColor = Hex(e.String("shallowColor", ""), path, id + ".shallowColor"),
                FilmColor = Hex(e.String("filmColor", ""), path, id + ".filmColor"),
                EmissionColor = Hex(e.String("emissionColor", ""), path, id + ".emissionColor"),
                ClarityM = e.Float("clarityM", 0), ShoreM = e.Float("shoreM", 0), FoamWidthM = e.Float("foamWidthM", 0), OpaqueDepthM = e.Float("opaqueDepthM", 0.25f),
                WaveScaleM = e.Float("waveScaleM", 0), WaveSpeed = e.Float("waveSpeed", 0), WaveStrength = e.Float("waveStrength", 0),
                SwellScaleM = e.Float("swellScaleM", 0), SwellStrength = e.Float("swellStrength", 0), LakeSwell = e.Float("lakeSwell", 0),
                FlowSpeed = e.Float("flowSpeed", 0), RapidsSlope = e.Float("rapidsSlope", 0), BedFieldM = e.Float("bedFieldM", 0),
                Silt = e.Float("silt", 0), Opacity = e.Float("opacity", 0), Viscosity = e.Float("viscosity", 0), Bubbles = e.Float("bubbles", 0),
                Film = e.Float("film", 0), Emission = e.Float("emission", 0), Roughness = e.Float("roughness", 0), GroundTint = e.Float("groundTint", 0),
                Biomes = e.Strings("biomes", new List<string>()),
            };
            var f = e.Object("fall");
            if (f != null)
            {
                w.Spray = Array.IndexOf(LiquidDef.SprayNames, f.String("spray", ""));
                w.FallSpeed = f.Float("speed", 0);
                w.SheetOpacity = f.Float("sheetOpacity", 0);
                w.SprayColor = Hex(f.String("sprayColor", ""), path, id + ".fall.sprayColor");
                w.SprayAmount = f.Float("sprayAmount", 0);
                w.Froth = f.Float("froth", 0);
                f.End();
            }
            else w.Spray = -1;
            e.End();
            return w;
        }

        static SurfaceDetail Surface(Json e)
        {
            var d = new SurfaceDetail
            {
                FadePixels = e.Float("fadePixels", 0), ParallaxFootprintM = e.Float("parallaxFootprintM", 0), WindDeg = e.Float("windDeg", 0),
                StrataWobbleM = e.Float("strataWobbleM", 0), StrataWobbleWavelengthM = e.Float("strataWobbleWavelengthM", 0),
                CoatPatchAmp = e.Float("coatPatchAmp", 0), CoatPatchWavelengthM = e.Float("coatPatchWavelengthM", 0),
            };
            var r = e.Object("rock");
            if (r != null)
            {
                d.Rock = new RockSurface
                {
                    GrainAmp = r.Float("grainAmp", 0),
                    BumpAmp = r.Float("bumpAmp", 0), BumpWavelengthM = r.Float("bumpWavelengthM", 0),
                    BedSpacingM = r.Float("bedSpacingM", 0), BedDepthM = r.Float("bedDepthM", 0),
                    JointSpacingM = r.Float("jointSpacingM", 0), JointDepthM = r.Float("jointDepthM", 0),
                    Parallax = r.Float("parallax", 0), Roughness = Nan(r, "roughness"),
                };
                r.End();
            }
            else d.Rock = null;
            var shore = e.Object("shore");
            if (shore != null) { d.ShoreMaterial = shore.String("material", ""); d.ShoreGravel = shore.String("gravel", ""); d.ShoreAboveWaterM = shore.Float("aboveWaterM", 2.2f); shore.End(); }
            var litter = e.Object("litter");
            if (litter != null) { d.NeedleLitter = litter.String("needle", ""); d.LeafLitter = litter.String("leaf", ""); d.LitterCue = litter.Float("cue", 0.45f); litter.End(); }
            var erupted = e.Object("erupted");
            if (erupted != null)
            {
                d.FreshLava = erupted.String("lava", ""); d.OldLava = erupted.String("oldLava", ""); d.AshGround = erupted.String("ash", ""); d.ScoriaGround = erupted.String("scoria", "");
                d.EruptedSlope = erupted.Floats("oldSlope", d.EruptedSlope);
                erupted.End();
            }
            var coats = e.Object("coats");
            for (int k = 0; k < SurfaceDetail.CoatKinds.Length; k++)
            {
                var c = coats?.Object(SurfaceDetail.CoatKinds[k]);
                if (c == null) { d.Coats[k] = null; continue; }
                d.Coats[k] = new CoatDef
                {
                    Id = SurfaceDetail.CoatKinds[k], Material = c.String("material", ""), Biomes = c.Strings("biomes", new List<string>()),
                    BumpAmp = c.Float("bumpAmp", 0),
                    GrainAmp = Nan(c, "grainAmp"),
                    FeatureAmp = c.Float("featureAmp", 0), FeatureWavelengthM = c.Float("featureWavelengthM", 0),
                    Parallax = c.Float("parallax", 0), AlbedoVar = Nan(c, "albedoVar"), Roughness = Nan(c, "roughness"),
                };
                c.End();
            }
            coats?.End();
            var stucco = e.Object("stucco");
            for (int k = 0; k < SurfaceDetail.StuccoKinds.Length; k++)
            {
                var c = stucco?.Object(SurfaceDetail.StuccoKinds[k]);
                if (c == null) { d.Stucco[k] = null; continue; }
                d.Stucco[k] = new StuccoDef
                {
                    Id = SurfaceDetail.StuccoKinds[k],
                    StainAmp = c.Float("stainAmp", 0), GrainAmp = c.Float("grainAmp", 0),
                };
                c.End();
            }
            stucco?.End();
            foreach (var t in e.Objects("tones"))
            {
                string b = t.String("biome", "");
                d.Tones.Add(new BiomeTone { Biome = b, Tone = Hex(t.String("tone", ""), "materials.json", "surface.tones." + b + ".tone"), Mottle = t.Float("mottle", 0), Coat = t.String("coat", "") });
                t.End();
            }
            foreach (var g in e.Objects("ground"))
            {
                var list = new GroundList { Biome = g.String("biome", "") };
                foreach (var l in g.Objects("layers")) list.Layers.Add(Layer(l));
                d.Ground.Add(list);
                g.End();
            }
            foreach (var l in e.Objects("bed")) d.Bed.Add(Layer(l));
            e.End();
            return d;

            static GroundLayer Layer(Json l)
            {
                var layer = new GroundLayer
                {
                    Material = l.String("material", ""),
                    Slope = l.Floats("slope", null), AboveWaterM = l.Floats("aboveWaterM", null),
                    Forest = l.Floats("forest", null), AltitudeM = l.Floats("altitudeM", null), Rest = l.Floats("rest", null),
                };
                l.End();
                return layer;
            }
        }

        public static ObjectLibrary ParseObjects(string json, IReadOnlyList<string> biomeIds, string source, MaterialLibrary materials)
        {
            var root = Root(json, source, ObjectSchemaVersion);
            var errors = new List<string>();
            var lib = new ObjectLibrary();
            var budget = root.Object("lightBudget");
            if (budget != null)
            {
                lib.LightCaps = new LightBudget.Caps(budget.Int("shadowed", -1), budget.Int("unshadowed", -1), budget.Int("glow", -1));
                budget.End();
            }
            foreach (var l in root.Objects("lights"))
            {
                lib.Lights.Add(new LightKind
                {
                    Id = l.String("id", ""), ShadowedPixels = l.Float("shadowedPixels", 0), UnshadowedPixels = l.Float("unshadowedPixels", 0), GlowPixels = l.Float("glowPixels", 0),
                    Importance = l.Float("importance", 0), Flame = l.Bool("flame", false),
                });
                l.End();
            }
            foreach (var k in root.Objects("kinds"))
            {
                lib.Kinds.Add(new ObjectKind
                {
                    Id = k.String("id", ""), Lods = k.Int("lods", 0), LodPixels = k.Floats("lodPixels", Array.Empty<float>()), ThinPixels = k.Floats("thinPixels", Array.Empty<float>()),
                    FadePixels = k.Float("fadePixels", 0), Shadows = k.Bool("shadows", false), ShadowPixels = k.Float("shadowPixels", 0),
                    ShadowCascadePixels = k.Float("shadowCascadePixels", 0), Light = k.String("light", ""),
                    Wind = k.Bool("wind", false), SwayPixels = k.Float("swayPixels", 16.2f), FlutterPixels = k.Float("flutterPixels", 54f),
                    ImpostorPixels = k.Float("impostorPixels", 0), Animated = k.Bool("animated", false), Solid = k.Bool("solid", false), Fine = k.Bool("fine", false),
                });
                k.End();
            }
            foreach (var st in root.Objects("styles"))
            {
                string sid = st.String("id", ""), stone = st.String("stone", "");
                var sm = stone == "" ? null : materials?.Find(stone);
                if (stone != "" && sm == null) errors.Add("styles." + sid + ".stone: unknown material \"" + stone + "\"");
                lib.Styles.Add(new ArchStyle
                {
                    Id = sid, Name = st.String("name", ""), Stone = stone, Trim = st.String("trim", ""), StoneColor = sm?.Color ?? 0,
                    Family = st.String("family", ""), Biomes = st.Strings("biomes", new List<string>()), Default = st.Bool("default", false),
                });
                st.End();
            }
            foreach (float k in root.Floats("retiredKeys", Array.Empty<float>()))
            {
                if (k != Math.Floor(k)) errors.Add("retiredKeys: " + k + " is not a whole number");
                lib.RetiredKeys.Add((int)k);
            }
            foreach (var f in root.Objects("treeForms", true)) lib.TreeForms.Add(TreeFormReader.Read(f, errors));
            foreach (var o in root.Objects("objects"))
            {
                lib.Add(Object(o, errors, materials, lib.Styles, lib.TreeForms));
                o.End();
            }
            foreach (var t in root.Objects("towns"))
            {
                var town = new TownDef
                {
                    Id = t.String("id", ""), Biomes = t.Strings("biomes", new List<string>()), SeekM = t.Float("seekM", 0), WaterM = t.Float("waterM", 0),
                    Tier = Array.IndexOf(TownDef.TierNames, t.String("tier", "village")), Quality = t.Int("quality", 0), Share = t.Float("share", 1),
                };
                var size = t.Object("size");
                if (size != null)
                {
                    town.Buildings = size.Int("buildings", 0); town.Rings = size.Floats("rings", Array.Empty<float>());
                    size.End();
                }
                var streets = t.Object("streets");
                if (streets == null) errors.Add("town " + town.Id + ": needs streets");
                else
                {
                    town.LaneWidthM = streets.Float("widthM", 0);
                    town.LaneLight = streets.String("light", ""); town.LaneLightM = streets.Float("lightM", 0);
                    streets.End();
                }
                var plots = t.Object("plots");
                if (plots == null) errors.Add("town " + town.Id + ": needs plots");
                else
                {
                    town.SetbackM = plots.Float("setbackM", 0); town.GapM = plots.Float("gapM", 0);
                    foreach (var f in plots.Objects("fronts")) if (Front(f, town.Id, errors, out var row)) town.Fronts.Add(row);
                    var water = plots.Object("waterfront");
                    if (water != null)
                    {
                        town.Waterfront = new TownWaterfront { SetbackM = water.Float("setbackM", 0), ReachM = water.Float("reachM", 0), EdgeM = water.Float("edgeM", 0), GoodsM = water.Float("goodsM", 0) };
                        foreach (var g in water.Objects("goods"))
                        {
                            var count = g.Floats("count", new float[] { 1, 1 });
                            town.Waterfront.Goods.Add(new TownSite { ObjectId = g.String("object", ""), Place = TownSite.Lane, Min = (int)count[0], Max = (int)count[1] });
                            g.End();
                        }
                        if (town.Waterfront.Goods.Count > 0 && !(town.Waterfront.GoodsM > 0 && town.Waterfront.EdgeM > 0)) errors.Add("town " + town.Id + ": waterfront goods need a goodsM and an edgeM above 0");
                        var row = water.Object("front");
                        if (row == null) errors.Add("town " + town.Id + ": a waterfront needs a front");
                        else if (Front(row, town.Id, errors, out var front)) town.Waterfront.Front = front;
                        if (!(town.Waterfront.SetbackM > 0) || !(town.Waterfront.ReachM > 0) || !(town.Waterfront.EdgeM >= 0)) errors.Add("town " + town.Id + ": a waterfront needs a setbackM and reachM above 0 and an edgeM of 0 or more");
                        water.End();
                    }
                    if (town.Fronts.Count == 0) errors.Add("town " + town.Id + ": needs fronts, one row per quarter from the centre out");
                    plots.End();
                }
                var wall = t.Object("wall");
                if (wall != null)
                {
                    town.Wall = wall.String("object", ""); town.GateM = wall.Float("gateM", 0); town.WallGapM = wall.Float("gapM", 0); town.Gate = wall.String("gate", ""); town.WallHeightM = wall.Float("heightM", 0); town.BedFence = wall.String("beds", ""); town.YardWall = wall.String("yard", "");
                    wall.End();
                }
                foreach (var d in t.Objects("districts"))
                {
                    var district = new TownDistrict
                    {
                        Role = Array.IndexOf(TownDistrict.RoleNames, d.String("role", "")),
                        Fence = d.String("fence", ""), FieldM = d.Float("fieldM", 0), FieldGapM = d.Float("gapM", 0),
                    };
                    var fields = d.Floats("fields", null);
                    if (fields != null && fields.Length == 2) { district.FieldsMin = (int)fields[0]; district.FieldsMax = (int)fields[1]; }
                    else if (fields != null) errors.Add("town " + town.Id + ": fields needs 2 numbers");
                    foreach (var s in d.Objects("pieces"))
                    {
                        var count = s.Floats("count", null);
                        string piece = s.String("object", "");
                        bool fills = count == null && district.Role == TownDistrict.Residential && lib.Objects.Find(o => o.Id == piece)?.Parts is { Count: > 0 } shell && shell[0].Shape == ObjectPart.House;
                        if (!fills && (count == null || count.Length != 2)) errors.Add("town " + town.Id + ": count needs 2 numbers");
                        if (count == null || count.Length != 2) count = new float[] { 0, 0 };
                        district.Pieces.Add(new TownSite { ObjectId = piece, Place = Array.IndexOf(TownSite.PlaceNames, s.String("place", "")), Min = (int)count[0], Max = (int)count[1] });
                        s.End();
                    }
                    town.Districts.Add(district);
                    d.End();
                }
                town.Resolve();
                lib.Towns.Add(town);
                t.End();
            }
            var roads = root.Object("roads");
            if (roads != null)
            {
                var rd = lib.Roads = new RoadDef();
                var bridge = roads.Object("bridge");
                if (bridge != null)
                {
                    rd.BridgeObject = bridge.String("object", "");
                    rd.SpanM = bridge.Float("spanM", 0);
                    rd.RiverM = bridge.Float("riverWidthM", 0);
                    rd.ClearM = bridge.Float("clearM", 0);
                    bridge.End();
                }
                foreach (var sj in roads.Objects("surfaces"))
                {
                    var sd = new RoadSurfaceDef
                    {
                        Id = sj.String("id", ""), Pattern = sj.String("pattern", "dirt"),
                        Strength = sj.Float("strength", 0), Ruts = sj.Float("ruts", 0), RutSpacingM = sj.Float("rutSpacingM", 0),
                        Centre = sj.Float("centre", 0), Fray = sj.Float("fray", 0), Wear = sj.Float("wear", 0),
                        Ground = sj.String("ground", ""), Rut = sj.String("rut", ""), Stone = sj.String("stone", ""),
                    };
                    string at = "roads.surfaces." + sd.Id;
                    sd.GroundColor = Material(sj, "ground", at, materials, errors);
                    sd.RutColor = Material(sj, "rut", at, materials, errors);
                    sd.StoneColor = Material(sj, "stone", at, materials, errors);
                    rd.Surfaces.Add(sd);
                    sj.End();
                }
                var classes = roads.Object("classes");
                if (classes != null)
                {
                    for (int c = 0; c < RoadDef.ClassNames.Length; c++) rd.Classes[c] = classes.String(RoadDef.ClassNames[c], "");
                    classes.End();
                }
                roads.End();
            }
            var terrain = root.Object("terrain");
            if (terrain != null)
            {
                var t0 = new TerrainViewDef();
                lib.Terrain = new TerrainViewDef
                {
                    QuadPixels = terrain.Float("quadPixels", t0.QuadPixels), ContactPixels = terrain.Float("contactPixels", t0.ContactPixels),
                    ContactTexelPixels = terrain.Float("contactTexelPixels", t0.ContactTexelPixels),
                    MistFadePixels = terrain.Float("mistFadePixels", t0.MistFadePixels), MistFullPixels = terrain.Float("mistFullPixels", t0.MistFullPixels),
                    SteamFadePixels = terrain.Float("steamFadePixels", t0.SteamFadePixels), SteamFullPixels = terrain.Float("steamFullPixels", t0.SteamFullPixels),
                    ColumnFadePixels = terrain.Float("columnFadePixels", t0.ColumnFadePixels), ColumnFullPixels = terrain.Float("columnFullPixels", t0.ColumnFullPixels),
                    ShadowTexels = terrain.Float("shadowTexels", t0.ShadowTexels), FarShadePixels = terrain.Float("farShadePixels", t0.FarShadePixels),
                    RiverPixels = terrain.Float("riverPixels", t0.RiverPixels), GroundOncePixels = terrain.Float("groundOncePixels", t0.GroundOncePixels),
                    CurtainFadePixels = terrain.Float("curtainFadePixels", t0.CurtainFadePixels), CurtainFullPixels = terrain.Float("curtainFullPixels", t0.CurtainFullPixels),
                    LipPixels = terrain.Float("lipPixels", t0.LipPixels), SwellFadePixels = terrain.Float("swellFadePixels", t0.SwellFadePixels), SwellFullPixels = terrain.Float("swellFullPixels", t0.SwellFullPixels),
                    StonePlainPixels = terrain.Float("stonePlainPixels", t0.StonePlainPixels), StoneFullPixels = terrain.Float("stoneFullPixels", t0.StoneFullPixels),
                };
                terrain.End();
            }
            var quality = root.Object("quality");
            if (quality != null)
            {
                var q = new QualityDef { Default = quality.String("default", ""), Levels = new List<QualityLevel>() };
                foreach (var l in quality.Objects("levels"))
                {
                    float scale = l.Float("scale", 0);
                    q.Levels.Add(new QualityLevel { Id = l.String("id", ""), Scale = scale, DetailScale = l.Float("detailScale", scale), RenderScale = l.Float("renderScale", 1), ShadowScale = l.Float("shadowScale", 1) });
                    l.End();
                }
                lib.Quality = q;
                quality.End();
            }
            var foliage = root.Object("foliage");
            if (foliage != null)
            {
                lib.Foliage = new FoliageDef { Wind = Wind(foliage.Object("wind")), Grass = Grass(foliage.Object("grass")) };
                foliage.End();
            }
            root.End();
            materials?.TownGroundContrast(lib.Roads, lib.Towns, errors);
            errors.AddRange(ObjectLibrary.Validate(lib, biomeIds));
            Check(errors, source);
            return lib;
        }

        public static CreatureLibrary ParseCreatures(string json, IReadOnlyList<string> biomeIds, string source, MaterialLibrary materials)
        {
            var root = Root(json, source, CreatureSchemaVersion);
            var errors = new List<string>();
            var lib = new CreatureLibrary();
            var zero = new float[3];
            foreach (var p in root.Objects("parts", true))
            {
                var part = new CreaturePartDef { Id = p.String("id", "") };
                string role = p.String("role", "");
                part.Role = Array.IndexOf(CreaturePartDef.RoleNames, role);
                foreach (var s in p.Objects("segments", true))
                {
                    var radius = s.Floats("radius", null);
                    if (radius == null || radius.Length != 2) { errors.Add(part.Id + ": radius needs 2 numbers"); radius = new float[] { 0, 0 }; }
                    string tone = s.String("tone", "base");
                    var idle = s.Floats("idle", zero);
                    var reach = s.Floats("reach", idle);
                    var push = s.Floats("push", idle);
                    var lift = s.Floats("lift", idle);
                    part.Segments.Add(new CreatureSegmentDef
                    {
                        Length = s.Float("length", 0), RadiusStart = radius[0], RadiusEnd = radius[1], Flatten = s.Float("flatten", 1), Cap = s.Float("cap", 1),
                        Tone = Array.IndexOf(CreatureSegmentDef.ToneNames, tone),
                        Belly = s.Float("belly", 0), Rump = s.Float("rump", 0), Tip = s.Float("tip", 0),
                        Idle = idle, Reach = reach, Push = push, Lift = lift,
                        RunReach = s.Floats("runReach", reach), RunPush = s.Floats("runPush", push), RunLift = s.Floats("runLift", lift),
                        Alert = s.Floats("alert", idle), Graze = s.Floats("graze", idle),
                    });
                    s.End();
                }
                var chain = p.Object("chain");
                if (chain != null)
                {
                    var radius = chain.Floats("radius", null);
                    if (radius == null || radius.Length != 2) { errors.Add(part.Id + ": chain radius needs 2 numbers"); radius = new float[] { 0, 0 }; }
                    int count = (int)chain.Float("count", 0);
                    if (count < 1 || count > CreaturePartDef.ChainMax) errors.Add(part.Id + ": chain count out of 1.." + CreaturePartDef.ChainMax);
                    else part.AddChain(count, chain.Float("length", 0), radius[0], radius[1], chain.Float("flatten", 1),
                        Array.IndexOf(CreatureSegmentDef.ToneNames, chain.String("tone", "base")), chain.Floats("idle", zero));
                    chain.End();
                }
                var wing = p.Object("wing");
                if (wing != null)
                {
                    var chord = wing.Floats("chord", null);
                    if (chord == null || chord.Length != 2) { errors.Add(part.Id + ": wing chord needs 2 numbers"); chord = new float[] { 0, 0 }; }
                    int count = (int)wing.Float("count", 0);
                    int covering = Array.IndexOf(CreaturePartDef.CoveringNames, wing.String("covering", ""));
                    if (covering < 0) errors.Add(part.Id + ": wing covering must be feather or membrane");
                    else if (count < 2 || count > CreaturePartDef.WingMax) errors.Add(part.Id + ": wing count out of 2.." + CreaturePartDef.WingMax);
                    else part.AddWing(count, wing.Float("span", 0), chord[0], chord[1], covering, wing.Float("thickness", covering == CreaturePartDef.Feather ? 0.18f : 0.06f),
                        Array.IndexOf(CreatureSegmentDef.ToneNames, wing.String("tone", "base")), wing.Float("fold", 1), wing.Float("sweep", 0), wing.Float("open", 0.5f));
                    wing.End();
                }
                var curl = p.Object("curl");
                if (curl != null)
                {
                    part.CurlBias = curl.Float("bias", 0) * CreatureBody.Radians;
                    part.CurlSwing = curl.Float("swing", 0) * CreatureBody.Radians;
                    part.CurlSpeed = curl.Float("speed", 0);
                    part.CurlWave = curl.Float("wave", 0);
                    part.CurlRun = curl.Float("run", 0) * CreatureBody.Radians;
                    curl.End();
                }
                lib.Parts.Add(part);
                p.End();
            }
            foreach (var b in root.Objects("bodies", true))
            {
                string id = b.String("id", "");
                var def = new CreatureDef
                {
                    Id = id, Name = b.String("name", ""), Biomes = b.Strings("biomes", new List<string>()),
                    Length = b.Float("length", 0), Radius = b.Float("radius", 0), Taper = b.Float("taper", 1), Flatten = b.Float("flatten", 1),
                    Haunch = b.Float("haunch", 0), Waist = b.Float("waist", 0), Hump = b.Float("hump", 0),
                    WalkSpeed = b.Float("walkSpeed", 0), MaxSlope = b.Float("maxSlope", 0), Jitter = b.Float("jitter", 0),
                };
                var coat = b.Object("materials");
                if (coat == null) errors.Add(id + ": materials missing");
                else
                {
                    def.Base = Coat(coat, "base", id, materials, errors);
                    def.Accent = Coat(coat, "accent", id, materials, errors);
                    def.Dark = Coat(coat, "dark", id, materials, errors);
                    coat.End();
                }
                var size = b.Floats("size", null);
                if (size == null || size.Length != 2) errors.Add(id + ": size needs 2 numbers");
                else { def.SizeMin = size[0]; def.SizeMax = size[1]; }
                var herd = b.Floats("herd", null);
                if (herd == null || herd.Length != 2) errors.Add(id + ": herd needs 2 numbers");
                else { def.HerdMin = (int)herd[0]; def.HerdMax = (int)herd[1]; }
                def.HerdChance = b.Float("herdChance", -1);
                def.YoungShare = b.Float("youngShare", 0);
                def.YoungSize = b.Float("youngSize", 1);
                var tint = b.Object("coat");
                if (tint != null)
                {
                    def.CoatShade = tint.Float("shade", def.CoatShade);
                    def.CoatWarm = tint.Float("warm", def.CoatWarm);
                    def.AccentShade = tint.Float("accent", def.AccentShade);
                    def.DarkShade = tint.Float("dark", def.DarkShade);
                    tint.End();
                }
                var detail = b.Object("detail");
                if (detail == null) errors.Add(id + ": detail missing");
                else
                {
                    def.SpawnPixels = detail.Float("spawnPixels", def.SpawnPixels);
                    def.FadePixels = detail.Float("fadePixels", def.FadePixels);
                    def.ShadowPixels = detail.Float("shadowPixels", def.ShadowPixels);
                    def.ShadowCascadePixels = detail.Float("shadowCascadePixels", def.ShadowCascadePixels);
                    def.AnimPixels = detail.Float("animPixels", def.AnimPixels);
                    def.ThinkPixels = detail.Float("thinkPixels", def.ThinkPixels);
                    def.IkPixels = detail.Float("ikPixels", def.IkPixels);
                    def.LowPixels = detail.Float("lowPixels", def.LowPixels);
                    def.SkinPixels = detail.Float("skinPixels", def.SkinPixels);
                    detail.End();
                }
                var wary = b.Object("wary");
                if (wary == null) errors.Add(id + ": wary missing");
                else
                {
                    def.AlertPixels = wary.Float("alertPixels", def.AlertPixels);
                    def.FleePixels = wary.Float("fleePixels", def.FleePixels);
                    def.CalmPixels = wary.Float("calmPixels", def.CalmPixels);
                    def.RunSpeed = wary.Float("runSpeed", def.RunSpeed);
                    def.RunStride = wary.Float("runStride", def.RunStride);
                    def.Dart = wary.Float("dart", def.Dart);
                    wary.End();
                }
                var drives = b.Object("drives");
                if (drives != null)
                {
                    def.Drives.Hunger = Drive(drives.Object("hunger"), def.Drives.Hunger);
                    def.Drives.Thirst = Drive(drives.Object("thirst"), def.Drives.Thirst);
                    def.Drives.Rest = Drive(drives.Object("rest"), def.Drives.Rest);
                    drives.End();
                }
                var hand = b.Object("hand");
                if (hand != null)
                {
                    def.HandParent = hand.String("parent", "");
                    def.HandSocket = hand.Floats("socket", Array.Empty<float>());
                    hand.End();
                }
                foreach (var t in b.Objects("torso"))
                {
                    def.Torso.Add(new CreatureTorsoDef
                    {
                        Length = t.Float("length", 0), Radius = t.Float("radius", 0), Taper = t.Float("taper", 1), Flatten = t.Float("flatten", 1),
                        Haunch = t.Float("haunch", 0), Waist = t.Float("waist", 0), Hump = t.Float("hump", 0),
                        Socket = t.Floats("socket", zero), Direction = t.Floats("direction", zero),
                    });
                    t.End();
                }
                foreach (var s in b.Objects("slots", true))
                {
                    float phase = s.Float("phase", 0), mirrorPhase = s.Float("mirrorPhase", 0);
                    def.Slots.Add(new CreatureSlot
                    {
                        Part = s.String("part", ""), Parent = s.String("parent", null), Segment = s.Int("segment", 0),
                        Socket = s.Floats("socket", Array.Empty<float>()), Direction = s.Floats("direction", zero),
                        Mirror = s.Bool("mirror", false), Phase = phase, MirrorPhase = mirrorPhase,
                        RunPhase = s.Float("runPhase", phase), RunMirrorPhase = s.Float("runMirrorPhase", mirrorPhase), Scale = s.Float("scale", 1),
                        Adult = s.Bool("adult", false),
                    });
                    s.End();
                }
                lib.Bodies.Add(def);
                b.End();
            }
            root.End();
            errors.AddRange(CreatureLibrary.Validate(lib, biomeIds));
            Check(errors, source);
            return lib;
        }

        static DriveDef Drive(Json d, DriveDef fallback)
        {
            if (d == null) return fallback;
            var r = DriveDef.Of(d.Float("fillSeconds", fallback.Fill), d.Float("threshold", fallback.Threshold), d.Float("sateSeconds", fallback.Sate));
            d.End();
            return r;
        }

        static uint Coat(Json coat, string tone, string id, MaterialLibrary materials, List<string> errors)
        {
            string name = coat.String(tone, "");
            var m = materials?.Find(name);
            if (m == null) { errors.Add(id + ".materials." + tone + ": unknown material \"" + name + "\""); return 0; }
            return m.Color;
        }

        static uint Material(Json j, string field, string where, MaterialLibrary materials, List<string> errors)
        {
            string name = j.String(field, "");
            var m = materials?.Find(name);
            if (m == null) { errors.Add(where + "." + field + ": unknown material \"" + name + "\""); return 0; }
            return m.Color;
        }

        static float Glow(Json j, string field, MaterialLibrary materials) => materials?.Find(j.String(field, ""))?.Glow ?? 0f;
        static bool Front(Json f, string town, List<string> errors, out TownFront front)
        {
            float[] gap = f.Floats("gapM", null), setback = f.Floats("setbackM", null), rows = f.Floats("rows", null);
            float fill = f.Float("fill", 0), yard = f.Float("yard", 0), garden = f.Float("garden", 0);
            f.End();
            front = default;
            if (gap == null || gap.Length != 2 || setback == null || setback.Length != 2 || !(gap[0] >= 0) || !(gap[1] >= gap[0]) || !(setback[0] >= 0) || !(setback[1] >= setback[0]) || !(fill > 0) || fill > 4 || !(yard >= 0) || yard > 1 || !(garden >= 0) || garden > 1)
            {
                errors.Add("town " + town + ": a front needs a rising gapM pair, a rising setbackM pair a fill in 0..4, and yard and garden in 0..1");
                return false;
            }
            if (rows != null && (rows.Length != 2 || !(rows[0] >= 1) || !(rows[1] >= rows[0]) || rows[0] % 1 != 0 || rows[1] % 1 != 0))
            {
                errors.Add("town " + town + ": the rows of a front are a rising pair of whole numbers from 1");
                return false;
            }
            front = new TownFront { RowLo = rows == null ? 1 : (int)rows[0], RowHi = rows == null ? 1 : (int)rows[1], GapLoM = gap[0], GapHiM = gap[1], SetbackLoM = setback[0], SetbackHiM = setback[1], Fill = fill, Yard = yard, Garden = garden };
            return true;
        }

        static float Translucency(Json j, string field, MaterialLibrary materials) => materials?.Find(j.String(field, ""))?.Translucency ?? 0f;

        static bool KeepHue(Json j, string field, MaterialLibrary materials) => materials?.Find(j.String(field, ""))?.KeepHue ?? false;

        static bool Rust(Json j, string field, MaterialLibrary materials) => materials?.Find(j.String(field, ""))?.Rust ?? false;

        static int GlowPattern(Json j, string field, MaterialLibrary materials) => materials?.Find(j.String(field, ""))?.GlowPattern ?? 0;

        static void InlineColor(Json j, string field, string where, List<string> errors)
        {
            if (j.String(field, null) != null) errors.Add(where + ": inline \"" + field + "\"; name a materials.json material instead");
        }

        static ObjectDef Object(Json o, List<string> errors, MaterialLibrary materials, List<ArchStyle> styles, List<TreeForm> forms)
        {
            string id = o.String("id", "");
            InlineColor(o, "color", id, errors);
            string styleId = o.String("style", null);
            var style = styleId == null ? null : styles.Find(s => s.Id == styleId);
            if (styleId != null && o.String("material", null) != null) errors.Add(id + ": give \"material\" or \"style\", not both");
            var def = new ObjectDef { Id = id, Key = o.Int("key", 0), Name = o.String("name", ""), Kind = o.String("kind", ""), Variants = o.Int("variants", 1), Style = styleId };
            string surface = o.String("surface", "");
            def.Surface = Math.Max(0, Array.IndexOf(ObjectDef.SurfaceNames, surface));
            if (def.Surface == 0 && surface.Length > 0) errors.Add(id + ": unknown surface \"" + surface + "\"");
            bool host = def.Surface == ObjectDef.SurfaceHost;
            if (host && o.String("material", null) != null) errors.Add(id + ": takes its surface from its host, so \"material\" has no effect");
            if (styleId == null && !host)
            {
                def.Color = Material(o, "material", id, materials, errors);
                def.Glow = Glow(o, "material", materials);
                def.Translucency = Translucency(o, "material", materials);
                def.GlowPattern = GlowPattern(o, "material", materials);
                def.KeepHue = KeepHue(o, "material", materials);
                def.Rust = Rust(o, "material", materials);
            }
            else if (style != null) def.Color = style.StoneColor;
            int trim = style == null ? 0 : Array.IndexOf(MaterialLibrary.KitNames, style.Trim) + 1;
            def.Grip = o.Floats("grip", null);
            var interact = o.Object("interact");
            if (interact != null)
            {
                def.Verb = interact.String("verb", "");
                def.ReachM = interact.Float("reachM", 0);
                interact.End();
            }
            var light = o.Object("light");
            if (light != null)
            {
                def.Light = new ObjectLight
                {
                    Category = light.String("category", ""), Color = Material(light, "material", id + ".light", materials, errors),
                    Intensity = light.Float("intensity", 0), RangeM = light.Float("radiusM", 0), Importance = light.Float("importance", 0),
                    Flicker = light.Float("flicker", 0), FlickerHz = light.Float("flickerHz", 0), LiftM = light.Float("liftM", 0), ConeDeg = light.Float("coneDeg", 0),
                    Daylight = light.Bool("daylight", false), Core = light.Bool("core", true),
                };
                light.End();
            }
            foreach (var p in o.Objects("parts"))
            {
                string pid = p.String("id", "");
                var offset = p.Floats("offset", null);
                var scale = p.Floats("scale", null);
                if ((offset != null && offset.Length != 3) || (scale != null && scale.Length != 3))
                    errors.Add(id + ": part " + pid + " offset/scale need 3 numbers");
                InlineColor(p, "color", id + ": part " + pid, errors);
                InlineColor(p, "leafColor", id + ": part " + pid, errors);
                bool color = p.String("material", null) != null, leaf = p.String("leafMaterial", null) != null;
                var part = new ObjectPart
                {
                    Id = pid, Shape = ObjectLibrary.ShapeOf(p.String("shape", "")),
                    Solid = ObjectLibrary.Tri(p.String("solid", "")), Shadows = ObjectLibrary.Tri(p.String("shadows", "")),
                    HasColor = color, Joined = p.Bool("joined", false), Own = color || def.Surface == ObjectDef.SurfaceOwn, Color = color ? Material(p, "material", id + ".parts." + pid, materials, errors) : def.Color,
                    Glow = color ? Glow(p, "material", materials) : def.Glow, GlowPattern = color ? GlowPattern(p, "material", materials) : def.GlowPattern,
                    Translucency = color ? Translucency(p, "material", materials) : def.Translucency,
                    KeepHue = color ? KeepHue(p, "material", materials) : def.KeepHue,
                    Rust = color ? Rust(p, "material", materials) : def.Rust,
                    HasLeafColor = leaf, LeafColor = leaf ? Material(p, "leafMaterial", id + ".parts." + pid, materials, errors) : 0, Trim = trim,
                };
                materials?.StoneContrast(part.Shape, def.Variants, materials.Find(color ? p.String("material", "") : style != null ? style.Stone : o.String("material", "")), id, errors);
                string ends = p.String("ends", "auto");
                part.Ends = Array.IndexOf(ObjectPart.EndNames, ends);
                if (part.Ends < 0) errors.Add(id + ": part " + pid + " has unknown ends \"" + ends + "\"");
                string form = p.String("form", "");
                part.Form = forms.Find(f => f.Id == form);
                if (part.Form == null && form != "") errors.Add(id + ": part " + pid + " has unknown form \"" + form + "\"");
                if (part.Solid < -1 || part.Shadows < -1) errors.Add(id + ": part " + pid + " solid/shadows must be \"\", \"on\" or \"off\"");
                if (offset != null && offset.Length == 3) { part.OffsetX = offset[0]; part.OffsetY = offset[1]; part.OffsetZ = offset[2]; }
                if (scale != null && scale.Length == 3) { part.ScaleX = scale[0]; part.ScaleY = scale[1]; part.ScaleZ = scale[2]; }
                def.Parts.Add(part);
                p.End();
            }
            var pl = o.Object("placement");
            if (pl != null)
            {
                def.Placement = new ObjectPlacement
                {
                    Biomes = pl.Strings("biomes", new List<string>()), PerHectare = pl.Float("perHectare", 0),
                    SlopeMin = pl.Float("slopeMin", 0), SlopeMax = pl.Float("slopeMax", 10f),
                    HardnessMin = pl.Float("hardnessMin", 0), HardnessMax = pl.Float("hardnessMax", 1f),
                    SizeMinM = pl.Float("sizeMinM", 1f), SizeMaxM = pl.Float("sizeMaxM", 1f),
                    ClusterCount = pl.Int("clusterCount", 1), ClusterRadiusM = pl.Float("clusterRadiusM", 0), PatchM = pl.Float("patchM", 0), PatchCover = pl.Float("patchCover", 0.5f), RainMinMm = pl.Float("rainMinMm", 0), SoilNeed = pl.Float("soilNeed", 0),
                    Sink = pl.Float("sink", 0), AlignToSlope = pl.Float("alignToSlope", 0),
                    FootRiseM = pl.Float("footRiseM", 0), FootReachM = pl.Float("footReachM", 12f), StampFoot = pl.Float("stampFoot", -1f), FanM = pl.Float("fanM", 0), EditMinSizeM = pl.Float("editMinSizeM", 0),
                    ChainMin = pl.Int("chainMin", 1), ChainMax = pl.Int("chainMax", 1),
                    ChainCorner = pl.Float("chainCorner", 0), ChainGate = pl.Float("chainGate", 0), ChainHead = pl.String("chainHead", null),
                    Bank = pl.String("bank", null), Oasis = pl.String("oasis", null), PerCenote = pl.Int("perCenote", 0), PerHundredM = pl.Float("perHundredM", 0),
                    Discovery = Landmarks.IdOf(pl.String("discovery", "")), Cave = Array.IndexOf(ObjectField.CaveNames, pl.String("cave", "")), CaveIce = pl.Bool("caveIce", false), Liquid = pl.String("liquid", null), SpacingM = pl.Float("spacingM", 0), Chance = pl.Float("chance", 1f),
                };
                foreach (var b in pl.Objects("biomeDensity"))
                {
                    def.Placement.BiomeDensity.Add(new BiomeDensity { Biome = b.String("biome", ""), Scale = b.Float("scale", 1f) });
                    b.End();
                }
                var sf = pl.Object("siteFit");
                if (sf != null)
                {
                    def.Placement.SiteFit = new SiteFit { ProbeM = sf.Float("probeM", 0), ReliefM = sf.Float("reliefM", 0), FloatM = sf.Float("floatM", 0), BuryM = sf.Float("buryM", 0) };
                    sf.End();
                }
                var st = pl.Object("stand");
                if (st != null)
                {
                    def.Placement.Stand = new PlantStand
                    {
                        NearWaterM = st.Float("nearWaterM", 0), HollowM = st.Float("hollowM", 0), HollowReachM = st.Float("hollowReachM", 24f), Elsewhere = st.Float("elsewhere", 0),
                        ColdestC = st.Float("coldestC", PlantStand.AnyCold), AlignToWind = st.Float("alignToWind", 0),
                    };
                    st.End();
                }
                var nd = pl.Object("needs");
                if (nd != null)
                {
                    var needs = new float[ObjectField.NeedNames.Length];
                    for (int k = 0; k < needs.Length; k++) needs[k] = nd.Float(ObjectField.NeedNames[k], 0);
                    nd.End();
                    def.Placement.Needs = needs;
                }
                pl.End();
            }
            return def;
        }

        static WindDef Wind(Json w)
        {
            var d = new WindDef();
            if (w == null) return d;
            var r = new WindDef
            {
                DirectionDeg = w.Float("directionDeg", d.DirectionDeg), Strength = w.Float("strength", d.Strength),
                GustStrength = w.Float("gustStrength", d.GustStrength), GustScaleM = w.Float("gustScaleM", d.GustScaleM),
                GustSpeed = w.Float("gustSpeed", d.GustSpeed), SwayHz = w.Float("swayHz", d.SwayHz),
                Calm = w.Float("calm", d.Calm), Storm = w.Float("storm", d.Storm), DriftDeg = w.Float("driftDeg", d.DriftDeg), SpeedMs = w.Float("speedMs", d.SpeedMs),
            };
            w.End();
            return r;
        }

        static GrassDef Grass(Json g)
        {
            var d = new GrassDef();
            if (g == null) return d;
            var r = new GrassDef
            {
                PerM2 = g.Float("perM2", d.PerM2), NearPixels = g.Float("nearPixels", d.NearPixels), ReachPixels = g.Float("reachPixels", d.ReachPixels),
                ThinPow = g.Float("thinPow", d.ThinPow), Widen = g.Float("widen", d.Widen), WidthMaxM = g.Float("widthMaxM", d.WidthMaxM),
                Lod1Pixels = g.Float("lod1Pixels", d.Lod1Pixels), Lod2Pixels = g.Float("lod2Pixels", d.Lod2Pixels),
                HeightMinM = g.Float("heightMinM", d.HeightMinM), HeightMaxM = g.Float("heightMaxM", d.HeightMaxM),
                WidthM = g.Float("widthM", d.WidthM), Bend = g.Float("bend", d.Bend), TipLight = g.Float("tipLight", d.TipLight),
                Translucency = g.Float("translucency", d.Translucency), CoatMin = g.Float("coatMin", d.CoatMin),
                SlopeMax = g.Float("slopeMax", d.SlopeMax), MaxBlades = g.Int("maxBlades", d.MaxBlades),
                ClumpM = g.Float("clumpM", d.ClumpM), Clump = g.Float("clump", d.Clump), ClumpPixels = g.Float("clumpPixels", d.ClumpPixels),
                Tuft = g.Floats("tuft", d.Tuft), SpreadM = g.Float("spreadM", d.SpreadM),
            };
            g.End();
            return r;
        }
    }
}
