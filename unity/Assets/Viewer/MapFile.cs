using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using Stabby.World;

namespace Stabby.Viewer
{
    public sealed class MapFileException : Exception
    {
        public MapFileException(string message) : base(message) { }
    }

    public static class MapFile
    {
        static string Baked(string name) => Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "..", "out", "maps", name));

        static string Source(string name) => Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "..", "..", "src", name));

        public static string PathFor(ulong seed, int size) => Baked($"seed{seed}-{size}{DensitySuffix}.stabbymap");

        public static string MeshBakePath => Baked(MeshBake.FileName);

        static List<(string, byte[])> WorldSources()
        {
            var dir = Source("Stabby.World");
            if (!Directory.Exists(dir)) return null;
            var files = new List<(string, byte[])>();
            foreach (var f in Directory.GetFiles(dir, "*.cs")) files.Add((Path.GetFileName(f), File.ReadAllBytes(f)));
            return files;
        }

        public static ulong? MeshCodeKey() => WorldSources() is { } files ? MeshBake.CodeKey(files) : (ulong?)null;

        public static ulong? ViewKey() => WorldSources() is { } files ? ViewBake.KeyOf(ContentFiles.BakeKey(), files) : (ulong?)null;

        public static MeshBake OpenMeshBake(ulong? code)
        {
            try { return File.Exists(MeshBakePath) ? MeshBake.Open(File.OpenRead(MeshBakePath), code) : null; }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { return null; }
        }

        public static PartShapes MeshShapes(ObjectLibrary lib)
        {
            using var bake = OpenMeshBake(MeshCodeKey());
            return MeshBake.Shapes(bake, lib);
        }

        public static void SaveMeshBake(ulong? code, IReadOnlyList<PackedPart> parts) => Save(MeshBakePath, "object mesh bake", s =>
        {
            using var old = OpenMeshBake(code);
            MeshBake.Write(s, code ?? old?.Code ?? 0, parts, old);
        });

        static ulong? TextureCodeKey() => Directory.Exists(Source("Stabby.World")) ? SurfaceTextures.CodeKey(f => File.ReadAllBytes(Source(f))) : (ulong?)null;

        static ulong MaterialsKey() => WorldFile.ContentHash(File.ReadAllBytes(ContentFiles.MaterialsPath));

        public static bool LoadTextures(IReadOnlyList<SurfaceTexture> all, Func<int, PixelSpan> into)
        {
            try
            {
                if (!File.Exists(Baked(SurfaceTextures.FileName))) return false;
                using var s = File.OpenRead(Baked(SurfaceTextures.FileName));
                return SurfaceTextures.Read(s, TextureCodeKey(), MaterialsKey(), all, into);
            }
            catch (Exception e) when (e is IOException || e is FormatException || e is UnauthorizedAccessException) { return false; }
        }

        public static bool ReadOrComputeTextures(IReadOnlyList<SurfaceTexture> all, Func<int, PixelSpan> into) => SurfaceTextures.Held(LoadTextures(all, into), all, into);

        public static void SaveTextures(IReadOnlyList<SurfaceTexture> all, Func<int, PixelSpan> pixels) =>
            Save(Baked(SurfaceTextures.FileName), "texture bake", s => SurfaceTextures.Write(s, TextureCodeKey() ?? 0, MaterialsKey(), all, pixels));

        static void Save(string path, string what, Action<Stream> write)
        {
            var tmp = path + ".tmp";
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                using (var s = File.Create(tmp)) write(s);
                if (File.Exists(path)) File.Delete(path);
                File.Move(tmp, path);
            }
            catch (Exception e) when (e is IOException || e is UnauthorizedAccessException) { UnityEngine.Debug.LogWarning(what + " not saved: " + e.Message); }
        }

        static string DensitySuffix => ContentFiles.ObjectDensity == 1f ? "" : "-d" + ContentFiles.ObjectDensity.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture);

        public static ulong ContentHash() => WorldFile.ContentHash(File.ReadAllBytes(ContentFiles.BiomesPath), File.ReadAllBytes(ContentFiles.MaterialsPath), File.ReadAllBytes(ContentFiles.GeologyPath));

        public static string BakeCommand(WorldConfig c, string path) =>
            $"dotnet run -c Release --project tools/Stabby.Cli -- bake --seed {c.Seed} --size {c.Size}{(ContentFiles.ObjectDensity == 1f ? "" : " --density " + ContentFiles.ObjectDensity.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture))} --out \"{path}\"";

        public static string Unbaked(string path, WorldConfig c)
        {
            if (!File.Exists(path)) return "no map file";
            try
            {
                var bytes = File.ReadAllBytes(path);
                int f = WorldFile.VersionOf(bytes), v = WorldFile.GeneratorVersionOf(bytes);
                if (f != WorldFile.Version) return $"map file format v{f}, this build reads v{WorldFile.Version}";
                if (v != WorldConfig.GeneratorVersion) return $"map file from generator {v}, this build runs {WorldConfig.GeneratorVersion}";
                if (WorldFile.ContentHashOf(bytes) != ContentHash()) return "map file baked from other biomes.json, materials.json or geology.json";
                var w = WorldFile.Read(bytes, ContentFiles.Biomes(), ContentFiles.Materials(ContentFiles.MaterialsPath));
                if (w.Config.Seed != c.Seed || w.Config.Size != c.Size) return "map file has another seed or size";
                if (w.Bake == null || !w.Bake.Raised) return "map file has no baked mound";
                if (w.Bake.Ground == null || w.Bake.Ground.Key != ContentFiles.BakeKey()) return "map file has no current ground bake";
                return null;
            }
            catch (Exception e) when (e is FormatException || e is IOException) { return $"map file unreadable: {e.Message}"; }
        }

        public static (GeneratedWorld, string) LoadOrGenerate(string path, WorldConfig c, IReadOnlyList<BiomeDef> defs, MaterialLibrary materials, bool save)
        {
            var sw = Stopwatch.StartNew();
            var times = new LoadTimes();
            string why = "no map file";
            ulong hash = ContentHash();
            times.Mark("content hash");
            if (File.Exists(path))
            {
                try
                {
                    var bytes = File.ReadAllBytes(path);
                    times.Mark("file read");
                    int f = WorldFile.VersionOf(bytes), v = WorldFile.GeneratorVersionOf(bytes);
                    if (f != WorldFile.Version) why = $"map file format v{f}, this build reads v{WorldFile.Version}";
                    else if (v != WorldConfig.GeneratorVersion) why = $"map file from generator {v}, this build runs {WorldConfig.GeneratorVersion}";
                    else if (WorldFile.ContentHashOf(bytes) != hash) why = "map file baked from other biomes.json, materials.json or geology.json";
                    else
                    {
                        times.Mark("version and hash checks");
                        var w = WorldFile.Read(bytes, defs, materials, times);
                        if (w.Config.Seed == c.Seed && w.Config.Size == c.Size)
                        {
                            w.SketchOnDemand(true);
                            return (w, $"loaded map file in {sw.ElapsedMilliseconds} ms ({times} ms)");
                        }
                        why = "map file has another seed or size";
                    }
                }
                catch (Exception e) when (e is FormatException || e is IOException) { why = $"map file unreadable: {e.Message}"; }
            }
            if (!UnityEngine.Application.isEditor) throw new MapFileException($"{why}: {path}. Bake it with: {BakeCommand(c, path)}");
            var raw = WorldGenerator.Generate(c, defs, materials);
            var file = WorldFile.Write(raw, hash);
            var g = WorldFile.Read(file, defs, materials);
            g.Objects = raw.Objects;
            g.Caves = raw.Caves;
            g.SketchOnDemand(true);
            string note = $"generated in {sw.ElapsedMilliseconds} ms ({why})";
            if (!save) return (g, note);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            File.WriteAllBytes(path + ".tmp", file);
            if (File.Exists(path)) File.Delete(path);
            File.Move(path + ".tmp", path);
            return (g, note + ", saved map file");
        }
    }
}
