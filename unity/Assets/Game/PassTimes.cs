using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using System.Collections.Generic;
using System.Linq;
using Unity.Profiling;
using Unity.Profiling.LowLevel;
using Unity.Profiling.LowLevel.Unsafe;
#endif

namespace Stabby.Game
{
    public sealed class PassTimes : MonoBehaviour
    {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
        const double LeastMs = 0.05;
        const int Frames = 64;
        static PassTimes live;
        readonly Dictionary<string, ProfilerRecorder> passes = new();
        float next;

        public static void Begin()
        {
            if (live != null || !Application.isPlaying) return;
            if (!SystemInfo.supportsGpuRecorder) { Debug.Log("Pass times: this graphics device or player has no GPU recorder"); return; }
            live = new GameObject("pass times").AddComponent<PassTimes>();
            DontDestroyOnLoad(live.gameObject);
            Debug.Log("Pass times on");
        }

        void Open()
        {
            var handles = new List<ProfilerRecorderHandle>();
            ProfilerRecorderHandle.GetAvailable(handles);
            foreach (var handle in handles)
            {
                var d = ProfilerRecorderHandle.GetDescription(handle);
                if ((d.Flags & MarkerFlags.SampleGPU) == 0 || passes.ContainsKey(d.Name)) continue;
                passes[d.Name] = ProfilerRecorder.StartNew(d.Category, d.Name, Frames, ProfilerRecorderOptions.GpuRecorder | ProfilerRecorderOptions.SumAllSamplesInFrame);
            }
        }

        public static void End()
        {
            if (live == null) return;
            Destroy(live.gameObject);
            UnityEngine.Profiling.Profiler.enabled = false;
        }

        public static bool On => live != null;

        public static string Read() => live == null ? "" : string.Join(";", live.Costs().Select(p => $"{p.Name.Replace(',', ' ').Replace(';', ' ')} {p.Ms.ToString("F2", System.Globalization.CultureInfo.InvariantCulture)}"));

        List<(string Name, double Ms)> Costs() => passes.Select(p => (Name: p.Key, Ms: Mean(p.Value))).Where(p => p.Ms >= LeastMs).OrderByDescending(p => p.Ms).ToList();

        static double Mean(ProfilerRecorder recorder)
        {
            double sum = 0;
            int frames = 0;
            for (int i = 0, n = Mathf.Min(recorder.Count, recorder.Capacity); i < n; i++)
            {
                long ns = recorder.GetSample(i).Value;
                if (ns > 0) { sum += ns / 1e6; frames++; }
            }
            return frames > 0 ? sum / frames : 0;
        }

        void Update()
        {
            if (!GameStatus.WorldReady || Time.realtimeSinceStartup < next) return;
            next = Time.realtimeSinceStartup + 1f;
            UnityEngine.Profiling.Profiler.enabled = true;
            if (passes.Count > 0)
            {
                var ms = Costs().ConvertAll(p => $"{p.Name} {p.Ms:F2}");
                Debug.Log($"Pass times, GPU ms a frame: {(ms.Count > 0 ? string.Join(", ", ms) : $"none from {passes.Count} markers")}");
            }
            Open();
        }

        void OnDestroy()
        {
            foreach (var recorder in passes.Values) recorder.Dispose();
            passes.Clear();
            live = null;
        }
#else
        public static void Begin() => Debug.Log("Pass times need a development build");
#endif
    }
}
