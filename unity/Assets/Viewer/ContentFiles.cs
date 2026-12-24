using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using Stabby.Content;
using Stabby.World;
using UnityEngine;

namespace Stabby.Viewer
{
    public static class ContentFiles
    {
        public static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, "..", "..", "content"));
        public static string BiomesPath => Path.Combine(Root, "biomes.json");
        public static string MaterialsPath => Path.Combine(Root, "materials.json");
        public static string ObjectsPath => Path.Combine(Root, "objects.json");
        public static string CreaturesPath => Path.Combine(Root, "creatures.json");
        public static string SkyPath => Path.Combine(Root, "sky.json");
        public static string CavesPath => Path.Combine(Root, "caves.json");
        public static string GeologyPath => Path.Combine(Root, "geology.json");
        public static string PeoplesPath => Path.Combine(Root, "peoples.json");

        sealed class Kept<T>
        {
            Tuple<string, T> copy;

            public T Get(Func<T> parse, string of, params string[] files)
            {
                foreach (var f in files)
                {
                    var info = new FileInfo(f);
                    of += $"|{f} {info.LastWriteTimeUtc.Ticks} {info.Length}";
                }
                var had = Volatile.Read(ref copy);
                if (had?.Item1 == of) return had.Item2;
                var made = Tuple.Create(of, parse());
                var first = Interlocked.CompareExchange(ref copy, made, had);
                return first != had && first.Item1 == of ? first.Item2 : made.Item2;
            }
        }

        static readonly Kept<List<BiomeDef>> biomes = new Kept<List<BiomeDef>>();
        static readonly Kept<SkyDef> sky = new Kept<SkyDef>();
        static readonly Kept<CaveLibrary> caves = new Kept<CaveLibrary>();
        static readonly Kept<MaterialLibrary> materials = new Kept<MaterialLibrary>();
        static readonly Kept<ObjectLibrary> objects = new Kept<ObjectLibrary>();
        static readonly Kept<CreatureLibrary> creatures = new Kept<CreatureLibrary>();

        public static List<BiomeDef> Biomes() => biomes.Get(() => ContentLoader.ParseBiomes(File.ReadAllText(BiomesPath), BiomesPath), "", BiomesPath);

        public static SkyDef Sky() => sky.Get(() => ContentLoader.ParseSky(File.ReadAllText(SkyPath), SkyPath), "", SkyPath);

        public static CaveLibrary Caves() => caves.Get(() => ContentLoader.ParseCaves(File.ReadAllText(CavesPath), CavesPath), "", CavesPath);

        public static MaterialLibrary Materials(string path) => materials.Get(() => ContentLoader.ParseMaterials(File.ReadAllText(path), path, ContentLoader.ParseGeology(File.ReadAllText(GeologyPath), GeologyPath)), "", path, GeologyPath);

        public static ObjectLibrary Objects(IReadOnlyList<BiomeDef> defs)
        {
            var ids = Ids(defs);
            return objects.Get(() =>
            {
                var lib = ContentLoader.ParseObjects(File.ReadAllText(ObjectsPath), ids, ObjectsPath, Materials(MaterialsPath)).ScaleDensity(ObjectDensity);
                lib.Peoples = ContentLoader.ParsePeoples(File.ReadAllText(PeoplesPath), ids, lib.Styles, PeoplesPath);
                return lib;
            }, string.Join(" ", ids), ObjectsPath, MaterialsPath, GeologyPath, PeoplesPath);
        }

        public static CreatureLibrary Creatures(IReadOnlyList<BiomeDef> defs)
        {
            var ids = Ids(defs);
            return creatures.Get(() => ContentLoader.ParseCreatures(File.ReadAllText(CreaturesPath), ids, CreaturesPath, Materials(MaterialsPath)), string.Join(" ", ids), CreaturesPath, MaterialsPath, GeologyPath);
        }

        static List<string> Ids(IReadOnlyList<BiomeDef> defs)
        {
            var ids = new List<string>(defs.Count);
            foreach (var d in defs) ids.Add(d.Id);
            return ids;
        }

        static ulong? bakeKey;

        public static ulong BakeKey() => bakeKey ??= GroundBake.KeyOf(Array.ConvertAll(GroundBake.KeyFiles, f => File.ReadAllBytes(Path.Combine(Root, f))), ObjectDensity);

        public static readonly float ObjectDensity = float.TryParse(Environment.GetEnvironmentVariable("STABBY_OBJECT_DENSITY"), System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var k) && k > 0 ? k : 1f;
    }
}
