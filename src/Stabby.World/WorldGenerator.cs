using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace Stabby.World
{
    public sealed class GeneratedWorld
    {
        public WorldConfig Config;
        WorldSketch sketch;
        Lazy<WorldSketch> later;
        public WorldSketch Sketch
        {
            get { var l = later; return sketch ?? (l == null ? null : sketch = l.Value); }
            set { sketch = value; later = null; }
        }
        public CellBits Sea;
        public float[] Height;
        public ClimateNodes Climate;
        [NonSerialized] public byte[] Weather;
        [NonSerialized] public GeoFields Geo;
        [NonSerialized] object fieldGate;
        [NonSerialized] float[] seaCells;
        public Hydrology Water;
        public NodeGrid<int> Biome;
        public string[] BiomeIds;
        public NodeGrid<byte> Variant;
        public SparseBytes Rest, Ground, Loose;
        [NonSerialized] public CellMap Shore;
        public string[] ZoneIds;
        public string[] Zones => ZoneIds ?? (ZoneIds = Stabby.World.Biomes.ZoneIds(BiomeIds, null));
        public MaterialLibrary Materials;
        public ObjectLibrary Objects;
        public CaveLibrary Caves;
        public IReadOnlyList<BiomeDef> Biomes;
        public WorldBake Bake;
        public int HeightScale = -1;
        public List<VolcanoSketch> Cones;
        public List<EruptionLayers> Erupted;
        public List<MesaSketch> MesaShapes;
        public List<MoraineSketch> MoraineShapes;
        public List<RockBody> RockBodies;
        public RockMass Rock;
        public int[] UndercutCells;
        public float[] UndercutM;
        public Fall[] Falls;
        public ErosionLedger Ledger;
        [NonSerialized] public int RockFalls, RockFallM3;

        [NonSerialized] public bool IsShed;
        [NonSerialized] public NearView Near;

        public float HeightOf(int i)
        {
            var h = Height;
            return h != null ? h[i] : Near.Height(i);
        }

        public float Surface(int i) => Water.Surface(i, Sea[i], HeightOf(i));

        public float TemperatureAt(float xM, float zM, float heightM)
        {
            var l = Climate.TemperatureC.Layout;
            float cell = Config.CellMeters * l.Stride;
            float gx = Math.Max(0, Math.Min(l.M - 1, xM / cell)), gz = Math.Max(0, Math.Min(l.M - 1, zM / cell));
            int x0 = (int)gx, z0 = (int)gz, x1 = Math.Min(l.M - 1, x0 + 1), z1 = Math.Min(l.M - 1, z0 + 1);
            float near = SeaLevelC(x0, z0) + (SeaLevelC(x1, z0) - SeaLevelC(x0, z0)) * (gx - x0);
            float far = SeaLevelC(x0, z1) + (SeaLevelC(x1, z1) - SeaLevelC(x0, z1)) * (gx - x0);
            return near + (far - near) * (gz - z0) - ClimateField.CoolingC(Config, heightM);
        }

        float SeaLevelC(int x, int z)
        {
            var t = Climate.TemperatureC;
            int cell = (z * t.Layout.N + x) * t.Layout.Stride;
            return t.Nodes[z * t.Layout.M + x] + ClimateField.CoolingC(Config, HeightOf(cell));
        }

        internal object FieldGate => Volatile.Read(ref fieldGate) ?? Interlocked.CompareExchange(ref fieldGate, new object(), null) ?? fieldGate;

        public float SeaDistanceM(int i) => SeaCells()[i] * Config.CellMeters;

        public float ShoreM(int i)
        {
            var shore = Shore ?? (IsShed ? ShoreMap() : null);
            if (shore == null) return SeaDistanceM(i);
            return shore.TryGet(i, out int bits) ? BitConverter.Int32BitsToSingle(bits) : Sea[i] ? 0 : WaterQuery.BeachFarM;
        }

        CellMap ShoreMap()
        {
            lock (FieldGate) return Shore ??= ShoreCells();
        }

        internal void SeaChanged()
        {
            seaCells = null;
            Shore = null;
            if (IsShed) Shore = ShoreCells();
        }

        public CellMap ShoreCells()
        {
            if (Shore != null) return Shore;
            var cells = new List<int>();
            var bits = new List<int>();
            var coast = SeaCells();
            for (int i = 0; i < Sea.Length; i++)
            {
                float d = coast[i] * Config.CellMeters;
                if (Sea[i] || d >= WaterQuery.BeachFarM) continue;
                cells.Add(i);
                bits.Add(BitConverter.SingleToInt32Bits(d));
            }
            return CellMap.Build(Config.Size, cells, bits);
        }

        internal float[] SeaCells()
        {
            var d = Volatile.Read(ref seaCells);
            if (d != null) return d;
            lock (FieldGate)
            {
                if (seaCells != null) return seaCells;
                var land = new bool[Sea.Length];
                for (int i = 0; i < land.Length; i++) land[i] = !Sea[i];
                var cells = WorldSketch.CoastDistance(Config.Size, land);
                Fallbacks.Add(Fallbacks.CoastTransforms);
                if (!IsShed) seaCells = cells;
                return cells;
            }
        }

        public void Shed()
        {
            Shore = ShoreCells();
            IsShed = true;
            seaCells = null;
            if (Weather == null && Climate != null) Weather = ObjectField.WeatherGrid(this);
            if (Water != null) Water.ShedGrids();
            Bake = null;
        }

        public GeneratedWorld ReadyToPlace(ObjectLibrary objects, CaveLibrary caves)
        {
            Objects = objects;
            Caves = caves;
            SketchInBackground();
            return this;
        }

        public void SketchInBackground(bool runtime = false)
        {
            GenerationOnly.Ran("GeneratedWorld.SketchInBackground");
            SketchOnDemand(runtime);
            var l = later;
            Workers.Run("sketch", () => l.Value);
        }

        public void SketchOnDemand(bool runtime = false)
        {
            var c = Config;
            var cones = Cones;
            var mesas = MesaShapes;
            var moraines = MoraineShapes;
            var l = new Lazy<WorldSketch>(() =>
            {
                var s = WorldSketch.Generate(c);
                if (cones != null) s.Volcanoes.AddRange(cones);
                if (mesas != null) s.Mesas.AddRange(mesas);
                if (moraines != null) s.Moraines.AddRange(moraines);
                if (!runtime) return s;
                s.Land = null; s.Uplift = null; s.LandShare = null; s.Landmark = null; s.Valley = null; s.Coast = null;
                s.ValleyRun = null; s.Cliff = null; s.Beach = null; s.Plateau = null;
                return s;
            }, LazyThreadSafetyMode.ExecutionAndPublication);
            sketch = null;
            later = l;
        }

        public ulong Fingerprint()
        {
            var f = new Fnv();
            f.Mix(OutputFingerprint());
            var k = Sketch;
            if (k == null) { f.Mix(0); return f.H; }
            f.Mix((ulong)k.Size);
            Masses(f, k.Landmasses); Masses(f, k.Islets); Masses(f, k.Lakes);
            f.Mix((ulong)k.Ranges.Count);
            foreach (var r in k.Ranges) { f.Fs(r.X); f.Fs(r.Y); f.F(r.Strength); f.F(r.Width); }
            f.Mix((ulong)k.Corridors.Count);
            foreach (var r in k.Corridors) { f.Fs(r.X); f.Fs(r.Y); f.F(r.Width); }
            f.Mix((ulong)k.Regions.Count);
            foreach (var r in k.Regions) { f.S(r.Biome); f.F(r.X); f.F(r.Y); f.F(r.Radius); }
            f.Mix((ulong)k.Landmarks.Count);
            foreach (var r in k.Landmarks) { f.S(r.Kind); f.F(r.X); f.F(r.Y); }
            f.Mix((ulong)k.Shores.Count);
            foreach (var r in k.Shores) { f.Mix(r.Cliff ? 1UL : 2UL); f.F(r.X); f.F(r.Y); f.F(r.Radius); }
            f.Mix((ulong)k.Highlands.Count);
            foreach (var r in k.Highlands) { f.Mix(r.Plateau ? 1UL : 2UL); f.F(r.X); f.F(r.Y); f.F(r.Radius); }
            f.Mix((ulong)k.Hotspots.Count);
            foreach (var r in k.Hotspots) { f.Mix((ulong)r.Kind + 1); f.F(r.X); f.F(r.Y); f.F(r.Radius); }
            f.Bs(k.Land); f.Fs(k.Uplift); f.Bs(k.Landmark); f.Fs(k.Valley); f.Fs(k.Coast);
            f.Fs(k.ValleyRun); f.Fs(k.Cliff); f.Fs(k.Beach); f.Fs(k.Plateau);
            return f.H;
        }

        public ulong OutputFingerprint()
        {
            var f = new Fnv();
            f.Mix(WorldConfig.GeneratorVersion);
            f.Mix(Config.Seed); f.Mix((ulong)Config.Size); f.F(Config.CellMeters);
            f.Bs(Sea?.Dense()); f.Fs(Height);
            f.Fs(Climate.TemperatureC.Nodes); f.Fs(Climate.PrecipitationMm.Nodes);
            f.Mix(WorldChunks.Checksum(WaterBlock.Write(this)));
            f.Mix((ulong)Water.Lakes.Count);
            foreach (var l in Water.Lakes) { f.F(l.Level); f.Mix((ulong)l.Outlet); f.Mix((ulong)l.Cells.Count); f.F(l.Mix.A); f.F(l.Mix.B); f.F(l.Mix.C); }
            f.Mix((ulong)Water.Rivers.Count);
            foreach (var r in Water.Rivers)
            {
                f.Mix((ulong)r.Cells.Count);
                for (int k = 0; k < r.Cells.Count; k++) { f.Mix((ulong)r.Cells[k]); f.F(r.Surface[k]); f.F(r.Width[k]); f.F(r.Depth[k]); f.F(r.X[k]); f.F(r.Y[k]); }
                f.Mix((ulong)r.Mix.Count);
                foreach (var m in r.Mix) { f.F(m.A); f.F(m.B); f.F(m.C); }
                f.Mix((ulong)r.Falls.Count);
                foreach (var fl in r.Falls)
                {
                    f.Mix((ulong)fl.K); f.F(fl.LipY); f.F(fl.BaseY); f.F(fl.PoolRadius); f.F(fl.PoolCentre);
                    if (fl.LipPts == null) f.Mix(0); else f.Fs(fl.LipPts);
                }
            }
            f.Is(Biome?.Nodes);
            if (BiomeIds == null) f.Mix(0);
            else { f.Mix((ulong)BiomeIds.Length); foreach (var id in BiomeIds) f.S(id); }
            f.Is(Variant?.Nodes);
            f.Is(Rest?.Dense());
            f.Is(Loose?.Dense());
            f.Is(Ground?.Dense());
            if (ZoneIds == null) f.Mix(0);
            else { f.Mix((ulong)ZoneIds.Length); foreach (var id in ZoneIds) f.S(id); }
            return f.H;
        }

        static void Masses(Fnv f, List<LandmassSketch> list)
        {
            f.Mix((ulong)list.Count);
            foreach (var m in list)
            {
                f.F(m.X); f.F(m.Y); f.F(m.Radius);
                f.Mix((ulong)m.Lobes.Count);
                foreach (var l in m.Lobes) { f.F(l.X); f.F(l.Y); f.F(l.Radius); }
            }
        }

        sealed class Fnv
        {
            public ulong H = 14695981039346656037UL;
            public void Mix(ulong v) { H ^= v; H *= 1099511628211UL; }
            public void F(float v) => Mix((ulong)BitConverter.SingleToInt32Bits(v));
            public void S(string v) { if (v == null) { Mix(0); return; } Mix((ulong)v.Length + 1); foreach (char c in v) Mix(c); }
            public void Fs(float[] a) { if (a == null) { Mix(0); return; } Mix((ulong)a.Length + 1); foreach (float v in a) F(v); }
            public void Is(byte[] a) { if (a == null) { Mix(0); return; } Mix((ulong)a.Length + 1); foreach (byte v in a) Mix(v); }
            public void Is(int[] a) { if (a == null) { Mix(0); return; } Mix((ulong)a.Length + 1); foreach (int v in a) Mix((ulong)v); }
            public void Bs(bool[] a) { if (a == null) { Mix(0); return; } Mix((ulong)a.Length + 1); foreach (bool v in a) Mix(v ? 1UL : 2UL); }
        }
    }

    public static class WorldGenerator
    {
        public static GeneratedWorld Generate(WorldConfig c, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, WorldSketch sketch = null, Action<string> stage = null, ObjectLibrary objects = null, CaveLibrary caves = null, ErosionLedger ledger = null)
        {
            GenerationOnly.Ran("WorldGenerator.Generate");
            Fallbacks.Staged(ref stage);
            sketch = sketch ?? WorldSketch.Generate(c);
            stage?.Invoke("sketch");
            var sea = Erosion.SeaOf(sketch.Land);
            var h = Erosion.InitialHeight(c, sketch);
            bool terrainOnly = c.UniformRainMm > 0;
            var rocks = RockMass.Place(c, materials, sketch, h, biomes);
            var rock = new RockMass(c, 1, rocks, materials, sketch.Structure);
            var sed = new Sediment(h.Length);
            var belts = new ClimateBelts(c, sketch.Land);
            Func<WorldConfig, float[], bool[], ClimateField> weather = (rc, rh, rs) => terrainOnly ? ClimateField.Uniform(rc, rh, rc.UniformRainMm) : ClimateField.Compute(rc, rh, rs, belts);
            Volcanoes.Place(c, sketch, sea, h, rh => weather(c, rh, sea), biomes);
            var till = Erosion.Run(c, sketch, materials, rocks, rock, sea, h, weather, sed, ledger);
            sed.Top = (float[])h.Clone();
            Erosion.CarveLakes(c, sketch, sea, h);
            if (till != null) Glacial.Silt(c, sketch, sea, h, sed, till);
            stage?.Invoke("erosion");
            var climate = terrainOnly ? ClimateField.Uniform(c, h, c.UniformRainMm) : ClimateField.Compute(c, h, sea, belts);
            stage?.Invoke("climate");
            return Settle(c, sketch, sea, h, climate, rocks, rock, sed, biomes, materials, objects, caves, ledger, stage, terrainOnly, -1);
        }

        public static GeneratedWorld Authored(WorldConfig c, float[] height, bool[] sea, float rainMm, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, string biome = null, ObjectLibrary objects = null, CaveLibrary caves = null, IEnumerable<RegionSketch> regions = null, IEnumerable<RockBody> bodies = null)
        {
            int cells = c.Size * c.Size;
            var land = new bool[cells];
            for (int i = 0; i < cells; i++) land[i] = !sea[i];
            var sketch = new WorldSketch { Size = c.Size, Land = land, Landmark = new bool[cells], Uplift = new float[cells], Valley = new float[cells], Coast = new float[cells], ValleyRun = new float[cells], Cliff = new float[cells], Beach = new float[cells], Plateau = new float[cells] };
            if (regions != null) sketch.Regions.AddRange(regions);
            var h = (float[])height.Clone();
            var rocks = new List<RockBody>();
            if (bodies != null) rocks.AddRange(bodies);
            var rock = new RockMass(c, 1, rocks, materials, sketch.Structure);
            rock.Eruptions = new Eruptions(c, 1, sketch.Volcanoes, rock, sea);
            var sed = new Sediment(cells) { Top = (float[])h.Clone() };
            int id = -1;
            for (int b = 0; b < biomes.Count && biome != null; b++) if (biomes[b].Id == biome) id = b;
            if (biome != null && id < 0) throw new ArgumentException("unknown biome " + biome);
            return Settle(c, sketch, sea, h, ClimateField.Uniform(c, h, rainMm), rocks, rock, sed, biomes, materials, objects, caves, null, null, c.UniformRainMm > 0, id);
        }

        static GeneratedWorld Settle(WorldConfig c, WorldSketch sketch, bool[] sea, float[] h, ClimateField climate, List<RockBody> rocks, RockMass rock, Sediment sed, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, ObjectLibrary objects, CaveLibrary caves, ErosionLedger ledger, Action<string> stage, bool terrainOnly, int biome)
        {
            var craters = Volcanoes.Measure(c, sketch, h, rock.Eruptions);
            var water = Hydrology.Build(c, h, sea, climate.PrecipitationMm, sketch.Landmark, craters, rock);
            rock.Erupted = rock.Eruptions.Pack(h);
            rock.Eruptions = null;
            stage?.Invoke("hydrology");

            var w = new GeneratedWorld { Config = c, Sketch = sketch, Sea = CellBits.Of(sea), Height = h, Climate = ClimateNodes.Sample(c, climate), Water = water, RockBodies = rocks, Rock = rock, Erupted = rock.Erupted, Materials = materials, Objects = objects, Caves = caves, Biomes = biomes, Rest = SparseBytes.Of(sed.Grades(c.Size, h, sea), c.Size, c.CellMeters), Loose = SparseBytes.Of(Regolith.Codes(sed, sea), c.Size, c.CellMeters), UndercutCells = sed.UndercutCells, UndercutM = sed.UndercutM, Falls = sed.Falls, Ledger = ledger };
            if (terrainOnly) { WorldChunks.Quantise(w); return w; }
            var wet = new bool[h.Length];
            for (int i = 0; i < h.Length; i++) wet[i] = sea[i] || water.LakeId[i] >= 0;
            var fineBiome = biome >= 0 ? Enumerable.Repeat(biome, h.Length).ToArray() : Biomes.Classify(c, biomes, climate, h, sea, water, wet);
            w.BiomeIds = new string[biomes.Count];
            for (int b = 0; b < biomes.Count; b++) w.BiomeIds[b] = biomes[b].Id;
            Biomes.ApplyRegions(c, biomes, sketch, wet, fineBiome);
            var zoneSrc = c.ZoneLayout.Sources(i => fineBiome[i] >= 0);
            w.Biome = c.ZoneLayout.Sample(fineBiome, zoneSrc);
            WorldChunks.Quantise(w);
            w.Variant = c.ZoneLayout.Sample(Biomes.Variants(c, biomes, climate, w.Height, fineBiome, new GeoFields(w)), zoneSrc);
            w.ZoneIds = Biomes.ZoneIds(w.BiomeIds, biomes);
            w.Ground = SparseBytes.Of(SurfaceDetail.GroundIndices(w), c.Size, c.CellMeters);
            stage?.Invoke("biomes");
            return w;
        }
    }
}
