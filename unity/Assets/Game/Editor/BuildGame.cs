using System.IO;
using System.Linq;
using Stabby.Content;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

namespace Stabby.Game.Editor
{
    public static class BuildGame
    {
        static readonly string[] RuntimeShaders =
        {
            "Universal Render Pipeline/Lit", "Stabby/Creature", "Stabby/Foliage", "Stabby/GrassBlade",
            "Stabby/Object", "Stabby/FallMist", "Stabby/VertexLit", "Stabby/Water", "Stabby/Sky", "Stabby/Glow", "Stabby/Flame", "Stabby/Precip"
        };

        const string TrialMark = "Library/stabby-trials.txt";

        static BuildOptions TrialOptions()
        {
            bool trials = DebugKeywordStrip.Trials.Length > 0, clean = trials || File.Exists(TrialMark);
            if (trials) File.WriteAllText(TrialMark, string.Join(",", DebugKeywordStrip.Trials));
            if (clean) Debug.Log($"[BuildGame] trial keywords {(trials ? string.Join(", ", DebugKeywordStrip.Trials) : "none, the build before had some")}: building without the cache");
            return clean ? BuildOptions.CleanBuildCache : BuildOptions.None;
        }

        static void Record(string folder)
        {
            if (DebugKeywordStrip.Trials.Length == 0) File.Delete(TrialMark);
            var build = new BenchBuild { Commit = System.Environment.GetEnvironmentVariable("STABBY_COMMIT") ?? "", Trials = DebugKeywordStrip.Kept.Keys.ToList() };
            File.WriteAllText(Path.Combine(folder, BenchBuild.File), build + "\n");
            foreach (string trial in DebugKeywordStrip.Trials)
                if (DebugKeywordStrip.Kept.TryGetValue(trial, out int variants)) Debug.Log($"[BuildGame] kept {variants} variants of {trial}");
                else Debug.LogWarning($"[BuildGame] no shader in the build has the trial keyword {trial}");
        }

        static void KeepRuntimeShaders()
        {
            const string dir = "Assets/Resources/BuildShaders";
            System.IO.Directory.CreateDirectory(dir);
            foreach (var name in RuntimeShaders)
            {
                var path = $"{dir}/{name.Replace('/', '_').Replace(' ', '_')}.mat";
                if (AssetDatabase.LoadAssetAtPath<Material>(path) == null)
                    AssetDatabase.CreateAsset(new Material(Shader.Find(name)), path);
            }
            AssetDatabase.SaveAssets();
        }

        public static void Windows()
        {
            KeepRuntimeShaders();
            bool dev = System.Environment.GetEnvironmentVariable("STABBY_DEV") == "1";
            bool autoConnect = System.Environment.GetEnvironmentVariable("STABBY_PROFILER_CONNECT") == "1";
            var options = new BuildPlayerOptions
            {
                scenes = new[] { "Assets/Scenes/Game.unity" },
                locationPathName = "../play/game/Stabby.exe",
                target = BuildTarget.StandaloneWindows64,
                options = (dev ? BuildOptions.Development : BuildOptions.None) | (dev && autoConnect ? BuildOptions.ConnectWithProfiler : BuildOptions.None) | TrialOptions()
            };
            var report = BuildPipeline.BuildPlayer(options);
            if (report.summary.result == BuildResult.Succeeded)
            {
                if (dev) Record(Path.GetDirectoryName(options.locationPathName));
                else File.Delete(TrialMark);
            }
            Debug.Log($"[BuildGame] {(dev ? "development " : "")}{report.summary.result} {report.summary.totalSize / (1024 * 1024)} MB in {report.summary.totalTime}");
            EditorApplication.Exit(report.summary.result == BuildResult.Succeeded ? 0 : 1);
        }
    }
}
