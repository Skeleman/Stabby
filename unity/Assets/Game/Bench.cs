using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Stabby.Content;
using Stabby.World;
using Unity.Profiling;
#endif

namespace Stabby.Game
{
    public sealed class Bench : MonoBehaviour
    {
        public const string TrialPrefix = "STABBY_TRIAL_";
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        const int Finished = 0, BadFile = 2, NoWorld = 3, Broken = 4, SteadyFrames = 30, PassFrames = 90;
        const float PassSeconds = 3f, SteadySeconds = 1f;
        const string Header = "view,repeat,settled,settle_s,frames,frame_ms_mean,frame_ms_median,frame_ms_p95,cpu_main_ms_mean,cpu_main_ms_median,cpu_main_ms_p95,cpu_render_ms_mean,cpu_render_ms_median,cpu_render_ms_p95,gpu_ms_mean,gpu_ms_median,gpu_ms_p95,gpu_passes,triangles,draw_calls,instance_draws,instances_visible,width,height,quality,render_scale,vsync,off,keywords,generator,seed,size,commit,gpu,note";

        sealed class Stop : Exception
        {
            public readonly int Code;
            public Stop(int code, string message) : base(message) => Code = code;
        }

        sealed class Files
        {
            public BenchFile Asked;
            public BenchBuild Build = new BenchBuild();
        }

        string input, output;
        IEnumerator run;
        Files files;
        int unsettled;
        public static int Rows { get; private set; }
        public static int? Ended { get; private set; }
        readonly List<Material> switched = new List<Material>();
        readonly FrameTiming[] timing = new FrameTiming[1];

        public static void Begin()
        {
            string file = GraphicsSwitches.Arg("bench", "STABBY_BENCH");
            if (string.IsNullOrEmpty(file)) return;
            var bench = new GameObject("bench").AddComponent<Bench>();
            DontDestroyOnLoad(bench.gameObject);
            bench.input = file;
            bench.output = GraphicsSwitches.Arg("bench-out", "STABBY_BENCH_OUT");
            if (string.IsNullOrEmpty(bench.output)) bench.output = Path.Combine(Path.GetDirectoryName(Application.consoleLogPath) ?? "", $"bench-{DateTime.Now:yyyyMMdd-HHmmss}.csv");
            bench.run = bench.Run();
        }

        void Update()
        {
            if (run == null) return;
            try
            {
                if (run.MoveNext()) return;
                Quit(Finished, $"{Rows} rows in {output}, {unsettled} of them not settled");
            }
            catch (Stop e) { Quit(e.Code, e.Message); }
            catch (Exception e) { Quit(Broken, e.ToString()); }
        }

        void Quit(int code, string why)
        {
            run = null;
            Ended = code;
            if (code == Finished) Debug.Log($"Bench finished: {why}");
            else Debug.LogError($"Bench stopped with exit code {code}: {why}");
            Application.Quit(code);
        }

        static Files Load(string file, string built)
        {
            var files = new Files { Asked = BenchFile.Parse(File.ReadAllText(file), Path.GetFileName(file)) };
            if (File.Exists(built)) files.Build = BenchBuild.Parse(File.ReadAllText(built), BenchBuild.File);
            return files;
        }

        static IEnumerator Until(Task task, int code)
        {
            while (!task.IsCompleted) yield return null;
            if (task.IsFaulted) throw new Stop(code, task.Exception.InnerException?.Message ?? task.Exception.Message);
        }

        void Check(BenchView view)
        {
            foreach (string layer in view.Off)
            {
                if (!GraphicsSwitches.Layer(layer, GraphicsSwitches.Listed(layer))) throw new Stop(BadFile, $"view {view.Name}: '{layer}' is not a layer that can be turned off while the game runs");
            }
            foreach (string keyword in view.Keywords)
                if (!keyword.StartsWith(TrialPrefix, StringComparison.Ordinal) || !files.Build.Trials.Contains(keyword))
                    throw new Stop(BadFile, $"view {view.Name}: this build does not hold the shader keyword '{keyword}'; it holds {(files.Build.Trials.Count == 0 ? "no trial keywords" : string.Join(", ", files.Build.Trials))}");
        }

        IEnumerator Run()
        {
            string built = Path.Combine(Path.GetDirectoryName(Application.dataPath) ?? "", BenchBuild.File), from = input, to = output;
            var read = Workers.Run("bench file", () => Load(from, built));
            for (var w = Until(read, BadFile); w.MoveNext();) yield return null;
            files = read.Result;
            var asked = files.Asked;
            foreach (var view in asked.Views) Check(view);
            var head = Workers.Run("bench file", () => File.WriteAllText(to, Header + "\n"));
            for (var w = Until(head, BadFile); w.MoveNext();) yield return null;
            Debug.Log($"Bench: {asked.Views.Count} views, {asked.Repeats} repeats, {asked.Frames} frames each, into {to}");
            while (!GameStatus.WorldReady || Camera.main == null)
            {
                if (GameStatus.Failure != null) throw new Stop(NoWorld, "the world did not load: " + GameStatus.Failure);
                if (Time.realtimeSinceStartup > asked.LoadSeconds) throw new Stop(NoWorld, $"the world was not ready after {asked.LoadSeconds:F0} s");
                yield return null;
            }
            Application.targetFrameRate = -1;
            if (GraphicsSwitches.Arg("vsync", "STABBY_VSYNC") == null) QualitySettings.vSyncCount = 0;
            FixedView.PinClock(true);
            FixedView.PinDryWeather(true);
            for (int repeat = 1; repeat <= asked.Repeats; repeat++)
                foreach (var view in asked.Views)
                    for (var w = Measure(view, repeat); w.MoveNext();) yield return null;
        }

        static ViewPose PoseOf(BenchView v)
        {
            if (v.Walk != null) return new ViewPose { Name = v.Name, OverGround = true, At = new Vector3(v.Walk[0], v.Up, v.Walk[1]), Rotation = Quaternion.Euler(v.Down, v.Heading, 0) };
            var eye = new Vector3(v.Eye[0], v.Eye[1], v.Eye[2]);
            return new ViewPose { Name = v.Name, At = eye, Rotation = Quaternion.LookRotation(new Vector3(v.LookAt[0], v.LookAt[1], v.LookAt[2]) - eye) };
        }

        void Switch(BenchView view, bool on)
        {
            foreach (string layer in view.Off) GraphicsSwitches.Layer(layer, on || GraphicsSwitches.Listed(layer));
            if (!on)
            {
                foreach (string keyword in view.Keywords)
                {
                    Shader.DisableKeyword(keyword);
                    foreach (var m in switched) if (m != null) m.DisableKeyword(keyword);
                }
                switched.Clear();
                return;
            }
            if (view.Keywords.Count == 0) return;
            foreach (string keyword in view.Keywords) Shader.EnableKeyword(keyword);
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m.shader == null) continue;
                var known = view.Keywords.Where(k => m.shader.keywordSpace.FindKeyword(k).isValid).ToList();
                foreach (string keyword in known) m.EnableKeyword(keyword);
                if (known.Count > 0) switched.Add(m);
            }
        }

        static void Fail()
        {
            if (GameStatus.Failure != null) throw new Stop(Broken, GameStatus.Failure);
        }

        IEnumerator Measure(BenchView view, int repeat)
        {
            var asked = files.Asked;
            PoseWarpSystem.Ask(PoseOf(view));
            while (PoseWarpSystem.Asked) yield return null;
            if (PoseWarpSystem.Refused != null)
            {
                Debug.LogWarning($"Bench view {view.Name}: {PoseWarpSystem.Refused}");
                for (var w = Write(view, repeat, false, 0, null, 0, 0, "", PoseWarpSystem.Refused); w.MoveNext();) yield return null;
                yield break;
            }
            Camera.main.fieldOfView = FixedView.FieldOfView;
            Switch(view, true);
            for (var w = FixedView.ShowHour(view.Hour, view.Moon); w.MoveNext();) yield return null;
            float since = Time.realtimeSinceStartup, steadySince = since;
            int steady = 0;
            var state = default(ViewSettling);
            bool settled = false;
            while (!settled && Time.realtimeSinceStartup - since < asked.SettleSeconds)
            {
                yield return null;
                Fail();
                state = FixedView.Settling(Camera.main);
                steady = state.Done ? steady + 1 : 0;
                if (steady < 2) steadySince = Time.realtimeSinceStartup;
                settled = steady >= SteadyFrames && Time.realtimeSinceStartup - steadySince >= SteadySeconds;
            }
            float took = Time.realtimeSinceStartup - since;
            string note = switched.Count > 0 ? $"keywords on in {switched.Count} materials" : view.Keywords.Count > 0 ? "keywords on in no material" : "";
            if (!settled)
            {
                note += (note.Length > 0 ? "; " : "") + "never settled: " + state;
                Debug.LogWarning($"Bench view {view.Name} did not settle in {asked.SettleSeconds:F0} s: {state}");
            }
            for (float until = Time.realtimeSinceStartup + asked.WarmUp; Time.realtimeSinceStartup < until;) yield return null;
            var samples = new List<double>[4];
            for (int i = 0; i < samples.Length; i++) samples[i] = new List<double>(asked.Frames);
            for (int k = 0; k < asked.Frames; k++)
            {
                yield return null;
                samples[0].Add(Time.unscaledDeltaTime * 1000.0);
                if (FrameTimingManager.GetLatestTimings(1, timing) == 0) continue;
                samples[1].Add(timing[0].cpuMainThreadFrameTime);
                samples[2].Add(timing[0].cpuRenderThreadFrameTime);
                if (timing[0].gpuFrameTime > 0) samples[3].Add(timing[0].gpuFrameTime);
            }
            Fail();
            bool kept = PassTimes.On;
            if (!kept) PassTimes.Begin();
            long triangles, draws;
            using (var tris = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Triangles Count"))
            using (var calls = ProfilerRecorder.StartNew(ProfilerCategory.Render, "Draw Calls Count"))
            {
                float until = Time.realtimeSinceStartup + PassSeconds;
                for (int k = 0; k < PassFrames || Time.realtimeSinceStartup < until; k++) yield return null;
                (triangles, draws) = (tris.LastValue, calls.LastValue);
            }
            string passes = PassTimes.Read();
            if (!kept) PassTimes.End();
            for (var w = Write(view, repeat, settled, took, samples, triangles, draws, passes, note); w.MoveNext();) yield return null;
            Switch(view, false);
        }

        static string N(double v) => v.ToString("0.###", CultureInfo.InvariantCulture);

        static string Of(List<double> xs)
        {
            if (xs == null || xs.Count == 0) return ",,";
            var a = xs.OrderBy(x => x).ToArray();
            return $"{N(a.Average())},{N(FixedView.Tail(a, 0.5))},{N(FixedView.Tail(a, 0.95))}";
        }

        static string Cell(string text) => text.Replace(',', ' ').Replace('\n', ' ').Replace('"', '\'');

        IEnumerator Write(BenchView view, int repeat, bool settled, float took, List<double>[] samples, long triangles, long draws, string passes, string note)
        {
            Rows++;
            if (!settled) unsettled++;
            string times = string.Join(",", Enumerable.Range(0, 4).Select(i => Of(samples?[i])));
            string row = string.Join(",", view.Name, repeat, settled ? 1 : 0, N(took), samples?[0].Count ?? 0, times, passes, triangles, draws, ObjectViewSystem.InstanceDraws, ObjectViewSystem.InstancesVisible,
                Camera.main.pixelWidth, Camera.main.pixelHeight, GameSettings.GraphicsLevel, N(GraphicsSwitches.RenderScale), QualitySettings.vSyncCount, string.Join(" ", view.Off), string.Join(" ", view.Keywords),
                WorldConfig.GeneratorVersion, GameSettings.ActiveSeed, GameSettings.Size, files.Build.Commit, Cell(SystemInfo.graphicsDeviceName), Cell(note));
            Debug.Log($"Bench {view.Name} {repeat}: {row}");
            string to = output;
            var write = Workers.Run("bench file", () => File.AppendAllText(to, row + "\n"));
            for (var w = Until(write, Broken); w.MoveNext();) yield return null;
        }
#else
        public static void Begin()
        {
            if (!string.IsNullOrEmpty(GraphicsSwitches.Arg("bench", "STABBY_BENCH"))) Debug.Log("The bench needs a development build");
        }
#endif
    }
}
