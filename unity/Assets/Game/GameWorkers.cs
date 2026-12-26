using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using Stabby.World;
using Unity.Entities;
using Unity.Jobs.LowLevel.Unsafe;
using Unity.Mathematics;
using UnityEngine;
using Debug = UnityEngine.Debug;
using ThreadPriority = System.Threading.ThreadPriority;

namespace Stabby.Game
{
    public static class GameWorkers
    {
        const float AfterReadySeconds = 20, PlaySeconds = 20, PlayThreadSeconds = 5;

        static readonly ConcurrentQueue<BlobAssetReference<GroundData>> retired = new ConcurrentQueue<BlobAssetReference<GroundData>>();
        static ThreadPriority priority;
        static float longestMs, spentMs, readyAt, reportedAt;
        static int jobs = math.max(1, System.Environment.ProcessorCount - 1), poolBusy, cuts, reports, frames, slow, timed, untimed, noGpu;
        const int LateFrames = 10;
        static readonly FrameTiming[] timing = new FrameTiming[1], late = new FrameTiming[LateFrames];
        static readonly Queue<(int frame, float ms, int until)> hitches = new Queue<(int, float, int)>();
        static ulong timedTo;
        static float3 splitSum, splitWorst;
        static float presentMs;

        public static int Count { get; private set; } = jobs;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void Begin()
        {
            jobs = math.max(1, JobsUtility.JobWorkerCount);
            int own = math.max(1, jobs - 1);
            priority = ThreadPriority.Normal;
            foreach (var part in (GraphicsSwitches.Arg("workers", "STABBY_WORKERS") ?? "").Split(','))
                if (int.TryParse(part, out int n)) own = math.clamp(n, 0, 64);
                else if (System.Enum.TryParse(part, true, out ThreadPriority p) && p <= ThreadPriority.Normal) priority = p;
            Count = own > 0 ? own : jobs;
            var threads = new WorkThreads(own, priority);
            Workers.Own = threads;
            Application.quitting += threads.Close;
        }

        public static int InFlight(bool ready, float loading, float postReady) => math.clamp((int)math.ceil(jobs * (ready ? postReady : loading)), 1, Count);

        public static int Share(int meshing)
        {
            var own = Workers.Own;
            if (own == null || own.Count == 0) return Count;
            int half = (Count + 1) / 2, left = math.max(half, Count - own.Wanted);
            own.Allowed = math.max(half, Count - meshing);
            return left;
        }

        public static void Retire(BlobAssetReference<GroundData> blob)
        {
            retired.Enqueue(blob);
            Flush();
        }

        public static void Flush()
        {
            if (Workers.Own != null && Workers.Own.Open > 0) return;
            while (retired.TryDequeue(out var b)) if (b.IsCreated) b.Dispose();
        }

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Cut(bool less) { if (less) cuts++; }

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Frame(float ms)
        {
            frames++;
            spentMs += ms;
            if (ms > 33f) slow++;
            longestMs = math.max(longestMs, ms);
            Split();
            ThreadPool.GetMaxThreads(out int all, out _);
            ThreadPool.GetAvailableThreads(out int free, out _);
            poolBusy = math.max(poolBusy, all - free);
            float now = Time.realtimeSinceStartup;
            if (reports == 0 && GameStatus.WorldReady)
            {
                readyAt = now;
                Report("while loading");
            }
            else if (reports == 1 && now - readyAt >= AfterReadySeconds) Report($"in the {AfterReadySeconds} s after ready");
            else if (reports > 1 && now - reportedAt >= PlaySeconds) Report($"in {now - reportedAt:F0} s of play", PlayThreadSeconds);
        }

        static void Split()
        {
            FrameTimingManager.CaptureFrameTimings();
            if (hitches.Count > 0) HitchSplit();
            if (FrameTimingManager.GetLatestTimings(1, timing) == 0) { untimed++; return; }
            var t = timing[0];
            var split = (float3)new double3(t.cpuMainThreadFrameTime, t.cpuRenderThreadFrameTime, t.gpuFrameTime);
            splitSum += split;
            splitWorst = math.max(splitWorst, split);
            presentMs += (float)t.cpuMainThreadPresentWaitTime;
            timed++;
            if (split.z <= 0f) noGpu++;
        }

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
        public static void Hitch(int frame, float ms) => hitches.Enqueue((frame, ms, Time.frameCount + LateFrames));

        static void HitchSplit()
        {
            var (frame, ms, until) = hitches.Peek();
            for (int i = (int)FrameTimingManager.GetLatestTimings(LateFrames, late) - 1; i >= 0; i--)
            {
                var t = late[i];
                if (t.frameStartTimestamp <= timedTo || math.abs(t.cpuFrameTime - ms) > 0.1f * ms) continue;
                timedTo = t.frameStartTimestamp;
                hitches.Dequeue();
                Debug.Log($"Hitch split at frame {frame}, {t.cpuFrameTime:F0} ms: main thread {t.cpuMainThreadFrameTime:F1} ms, waited {t.cpuMainThreadPresentWaitTime:F1} ms for present, render thread {t.cpuRenderThreadFrameTime:F1} ms, GPU {(t.gpuFrameTime > 0 ? $"{t.gpuFrameTime:F1} ms" : "not timed")}");
                return;
            }
            if (Time.frameCount < until) return;
            hitches.Dequeue();
            Debug.Log($"Hitch split at frame {frame}: no timing of {ms:F0} ms came in {LateFrames} frames");
        }

        static void Report(string when, float least = 0)
        {
            reports++;
            reportedAt = Time.realtimeSinceStartup;
            var split = splitSum / math.max(1, new float3(timed, timed, timed - noGpu));
            Debug.Log($"frame split {when}: main thread average {split.x:F2} ms, worst {splitWorst.x:F1}; render thread average {split.y:F2} ms, worst {splitWorst.y:F1}; GPU average {split.z:F2} ms, worst {splitWorst.z:F1}; main thread waited {presentMs / math.max(1, timed):F2} ms a frame for present; {timed} frames timed, {untimed} not, {noGpu} without a GPU time");
            (splitSum, splitWorst, presentMs, timed, untimed, noGpu) = (0, 0, 0, 0, 0, 0);
            if (Workers.Own == null) return;
            var kinds = Workers.Own.Drain(out int atOnce).OrderByDescending(e => e.Value.Ticks).ToList();
            double s = 1.0 / Stopwatch.Frequency;
            if (kinds.Sum(e => e.Value.Ticks) * s >= least)
            {
                string text = $"workers {when}: {(Workers.Own.Count > 0 ? $"{Workers.Own.Count} own threads at {priority}" : "no own threads")}, {kinds.Sum(e => e.Value.Ticks) * s:F1} thread s in {kinds.Sum(e => e.Value.Pieces)} pieces, at most {atOnce} at once, {kinds.Sum(e => e.Value.Waits)} waits, chunk builds held back in {cuts} frames; .NET pool at most {poolBusy} threads busy; {frames} frames, average {spentMs / math.max(1, frames):F2} ms, {slow} over 33 ms, longest {longestMs:F0} ms";
                foreach (var (name, t) in kinds.Select(e => (e.Key, e.Value)))
                    text += $"\n  {name}: {t.Ticks * s:F2} thread s, {t.Starts} runs, {t.Pieces} pieces, longest {t.Longest * s:F2} s, {t.Waits} waits, {t.WaitTicks * s:F2} s in all, longest {t.LongestWait * s:F2} s";
                Debug.Log(text);
            }
            (longestMs, spentMs, frames, slow, poolBusy, cuts) = (0, 0, 0, 0, 0, 0);
        }
    }
}
