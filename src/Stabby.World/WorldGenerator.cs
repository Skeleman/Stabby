using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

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
        public bool[] Sea;
        public float[] Height;
        public ClimateField Climate;
        [NonSerialized] public byte[] Weather;
        [NonSerialized] public GeoFields Geo;
        public Hydrology Water;
        public int[] Biome;
        public string[] BiomeIds;
        public byte[] Variant, Rest, Ground;
        public string[] ZoneIds;
        public string[] Zones => ZoneIds ?? (ZoneIds = Stabby.World.Biomes.ZoneIds(BiomeIds, null));
        public MaterialLibrary Materials;
        public ObjectLibrary Objects;
        public CaveLibrary Caves;
        public IReadOnlyList<BiomeDef> Biomes;
        public WorldBake Bake;
        public int HeightScale = -1;
        public List<VolcanoSketch> Cones;
        public List<MesaSketch> MesaShapes;
        public List<RockBody> RockBodies;
        public RockMass Rock;
        [NonSerialized] public float[] Undercut;

        [NonSerialized] public bool IsShed;
        [NonSerialized] public NearView Near;

        public float HeightOf(int i)
        {
            var h = Height;
            return h != null ? h[i] : Near.Height(i);
        }

        public float Surface(int i) => Water.Surface(i, Sea[i], HeightOf(i));

        public void Shed()
        {
            IsShed = true;
            if (Weather == null && Climate != null) Weather = ObjectField.WeatherGrid(this);
            if (Climate != null) Climate = new ClimateField { PrecipitationMm = Climate.PrecipitationMm };
            if (Water != null) Water.ShedGrids();
            Bake = null;
        }

        public void SketchInBackground(bool runtime = false)
        {
            var c = Config;
            var cones = Cones;
            var mesas = MesaShapes;
            var l = new Lazy<WorldSketch>(() =>
            {
                var s = WorldSketch.Generate(c);
                if (cones != null) s.Volcanoes.AddRange(cones);
                if (mesas != null) s.Mesas.AddRange(mesas);
                if (!runtime) return s;
                s.Land = null; s.Uplift = null; s.Landmark = null; s.Valley = null; s.Coast = null;
                s.ValleyRun = null; s.Cliff = null; s.Beach = null; s.Plateau = null;
                return s;
            }, LazyThreadSafetyMode.ExecutionAndPublication);
            sketch = null;
            later = l;
            Task.Run(() => l.Value);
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
            f.Bs(Sea); f.Fs(Height);
            f.Fs(Climate.TemperatureC); f.Fs(Climate.PrecipitationMm);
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
            f.Is(Biome);
            if (BiomeIds == null) f.Mix(0);
            else { f.Mix((ulong)BiomeIds.Length); foreach (var id in BiomeIds) f.S(id); }
            f.Is(Variant);
            f.Is(Rest);
            f.Is(Ground);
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
        public static GeneratedWorld Generate(WorldConfig c, IReadOnlyList<BiomeDef> biomes, MaterialLibrary materials, WorldSketch sketch = null, Action<string> stage = null, ObjectLibrary objects = null, CaveLibrary caves = null)
        {
            sketch = sketch ?? WorldSketch.Generate(c);
            stage?.Invoke("sketch");
            var sea = Erosion.SeaOf(sketch.Land);
            var h = Erosion.InitialHeight(c, sketch);
            bool terrainOnly = c.UniformRainMm > 0;
            var rocks = RockMass.Place(c, materials, sketch, h);
            var rock = new RockMass(c, 1, rocks, materials);
            var sed = new Sediment(h.Length);
            var cut = new float[h.Length];
            var raised = Array.Empty<float>();
            Erosion.Run(c, sketch, materials, rocks, rock, h, (rc, rh, rs) => (terrainOnly ? ClimateField.Uniform(rc, rh, rc.UniformRainMm) : ClimateField.Compute(rc, rh, rs)), sed, cut, lh =>
            {
                Mesas.Raise(c, sketch, sea, lh, terrainOnly ? ClimateField.Uniform(c, lh, c.UniformRainMm) : ClimateField.Compute(c, lh, sea));
                raised = new float[sketch.Mesas.Count];
                for (int k = 0; k < raised.Length; k++) raised[k] = lh[Mesas.Centre(c, sketch.Mesas[k])];
                RockMass.MesaCaps(c, sketch, rocks);
                return rock = new RockMass(c, 1, rocks, materials) { Years = rock.Years };
            });
            for (int k = 0; k < raised.Length; k++)
            {
                var m = sketch.Mesas[k];
                float up = h[Mesas.Centre(c, m)] - raised[k];
                m.Top += up; m.Base += up; m.Hi += up;
            }
            sed.Top = (float[])h.Clone();
            Erosion.FlattenTableland(c, sketch, h);
            Erosion.CarveLakes(c, sketch, h);
            var raw = terrainOnly ? ClimateField.Uniform(c, h, c.UniformRainMm) : ClimateField.Compute(c, h, sea);
            Volcanoes.RaiseBig(c, sketch, sea, h);
            Volcanoes.Raise(c, sketch, sea, h, raw, biomes);
            Glacial.Raise(c, sketch, sea, h, raw);
            stage?.Invoke("erosion");
            var climate = terrainOnly ? ClimateField.Uniform(c, h, c.UniformRainMm) : ClimateField.Compute(c, h, sea);
            stage?.Invoke("climate");
            Erosion.DeepenNearShore(c, sea, h);
            var water = Hydrology.Build(c, h, sea, climate.PrecipitationMm, sketch.Landmark, rock);
            stage?.Invoke("hydrology");

            var w = new GeneratedWorld { Config = c, Sketch = sketch, Sea = sea, Height = h, Climate = climate, Water = water, RockBodies = rocks, Rock = rock, Materials = materials, Objects = objects, Caves = caves, Biomes = biomes, Rest = sed.Grades(c.Size, h, sea), Undercut = cut };
            if (terrainOnly) { WorldChunks.Quantise(w); return w; }
            var wet = new bool[h.Length];
            for (int i = 0; i < h.Length; i++) wet[i] = sea[i] || water.LakeId[i] >= 0;
            w.Biome = Biomes.Classify(c, biomes, climate, h, sea, water, wet);
            w.BiomeIds = new string[biomes.Count];
            for (int b = 0; b < biomes.Count; b++) w.BiomeIds[b] = biomes[b].Id;
            Biomes.ApplyRegions(c, biomes, sketch, wet, w.Biome);
            WorldChunks.Quantise(w);
            w.Variant = Biomes.Variants(c, biomes, climate, w.Height, w.Biome, new GeoFields(w));
            w.ZoneIds = Biomes.ZoneIds(w.BiomeIds, biomes);
            w.Ground = SurfaceDetail.GroundIndices(w);
            stage?.Invoke("biomes");
            return w;
        }
    }
}
