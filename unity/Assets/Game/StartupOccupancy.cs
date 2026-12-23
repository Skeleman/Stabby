using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace Stabby.Game
{
    public static class StartupOccupancy
    {
        const int StepMs = 100, CapSeconds = 180, TailSeconds = 30, ScanSteps = 10;
        const double ShownBusySeconds = 0.05;
        const uint SnapThread = 4, QueryLimited = 0x0800;

        sealed class Track
        {
            public IntPtr Handle;
            public ulong Last;
            public string Name;
            public readonly List<(int Step, ulong Cycles)> Busy = new List<(int, ulong)>();
        }

        [StructLayout(LayoutKind.Sequential)]
        struct ThreadEntry
        {
            public uint Size, Usage, ThreadId, OwnerId;
            public int BasePri, DeltaPri;
            public uint Flags;
        }

        [DllImport("kernel32.dll")] static extern IntPtr CreateToolhelp32Snapshot(uint flags, uint pid);
        [DllImport("kernel32.dll")] static extern bool Thread32First(IntPtr snap, ref ThreadEntry e);
        [DllImport("kernel32.dll")] static extern bool Thread32Next(IntPtr snap, ref ThreadEntry e);
        [DllImport("kernel32.dll")] static extern IntPtr OpenThread(uint access, bool inherit, uint tid);
        [DllImport("kernel32.dll")] static extern bool CloseHandle(IntPtr h);
        [DllImport("kernel32.dll")] static extern bool QueryThreadCycleTime(IntPtr h, out ulong cycles);
        [DllImport("kernel32.dll")] static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] static extern bool QueryProcessCycleTime(IntPtr h, out ulong cycles);
        [DllImport("kernel32.dll")] static extern bool GetProcessTimes(IntPtr h, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("kernel32.dll")] static extern int GetThreadDescription(IntPtr h, out IntPtr text);
        [DllImport("kernel32.dll")] static extern IntPtr LocalFree(IntPtr p);

        static readonly object gate = new object();
        static readonly Dictionary<uint, Track> tracks = new Dictionary<uint, Track>();
        static readonly List<(double T, uint Tid, string Name)> marks = new List<(double, uint, string)>();
        static readonly List<double> stepEnds = new List<double>();
        static Thread sampler;
        static long origin;
        static double originS, endS;
        static ulong cycles0, cpu0;
        static uint mainTid, pid;
        static string folder;
        static bool running;
        static double sampleSum, sampleMax;

        public static bool Running => sampler != null;
        public static string Written { get; private set; }

        public static void Begin(float realtimeSinceStartup)
        {
            if (Environment.OSVersion.Platform != PlatformID.Win32NT) return;
            if (Environment.GetEnvironmentVariable("STABBY_CAPTURE_ONLY") != "startup") return;
            try
            {
                lock (gate)
                {
                    Close();
                    lock (marks) marks.Clear();
                    stepEnds.Clear();
                    sampleSum = sampleMax = 0;
                    Written = null;
                    pid = (uint)Process.GetCurrentProcess().Id;
                    mainTid = GetCurrentThreadId();
                    origin = Stopwatch.GetTimestamp();
                    originS = realtimeSinceStartup;
                    endS = originS + CapSeconds;
                    string log = UnityEngine.Application.consoleLogPath;
                    folder = string.IsNullOrEmpty(log) ? UnityEngine.Application.persistentDataPath : Path.GetDirectoryName(log);
                    ProcessCost(out cycles0, out cpu0);
                    running = true;
                }
                Stabby.World.LoadTimes.Observer = Mark;
                UnityEngine.Application.quitting -= Quit;
                UnityEngine.Application.quitting += Quit;
                sampler = new Thread(Loop) { IsBackground = true, Name = "startup occupancy", Priority = ThreadPriority.AboveNormal };
                sampler.Start();
            }
            catch (Exception e)
            {
                running = false;
                sampler = null;
                UnityEngine.Debug.LogWarning("startup occupancy off: " + e.Message);
            }
        }

        public static void Mark(string name)
        {
            if (!running) return;
            uint tid = GetCurrentThreadId();
            lock (marks) if (running) marks.Add((Now(), tid, name));
        }

        public static void Finish(string name)
        {
            if (!running) return;
            Mark(name);
            endS = Now() + TailSeconds;
        }

        static void Quit()
        {
            lock (gate) if (running) Stop();
        }

        static void Loop()
        {
            while (sampler == Thread.CurrentThread)
            {
                Thread.Sleep(StepMs);
                Tick();
            }
        }

        static void ProcessCost(out ulong cycles, out ulong cpu100ns)
        {
            var me = GetCurrentProcess();
            QueryProcessCycleTime(me, out cycles);
            GetProcessTimes(me, out _, out _, out long kernel, out long user);
            cpu100ns = (ulong)(kernel + user);
        }

        static double Now() => originS + (Stopwatch.GetTimestamp() - origin) / (double)Stopwatch.Frequency;

        static void Tick()
        {
            lock (gate)
            {
                if (!running) return;
                try
                {
                    long t0 = Stopwatch.GetTimestamp();
                    Sample();
                    double ms = (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
                    sampleSum += ms;
                    sampleMax = Math.Max(sampleMax, ms);
                    if (Now() > endS) Stop();
                }
                catch (Exception e)
                {
                    UnityEngine.Debug.LogWarning("startup occupancy stopped: " + e.Message);
                    Stop();
                }
            }
        }

        static void Sample()
        {
            int step = stepEnds.Count;
            stepEnds.Add(Now());
            if (step % ScanSteps != 0)
            {
                foreach (var t in tracks.Values)
                {
                    if (!QueryThreadCycleTime(t.Handle, out ulong c)) continue;
                    if (c > t.Last) t.Busy.Add((step, c - t.Last));
                    t.Last = c;
                }
                return;
            }
            var snap = CreateToolhelp32Snapshot(SnapThread, 0);
            if (snap == new IntPtr(-1)) return;
            try
            {
                var e = new ThreadEntry { Size = (uint)Marshal.SizeOf<ThreadEntry>() };
                for (bool ok = Thread32First(snap, ref e); ok; ok = Thread32Next(snap, ref e))
                {
                    if (e.OwnerId != pid) continue;
                    if (!tracks.TryGetValue(e.ThreadId, out var t))
                    {
                        var h = OpenThread(QueryLimited, false, e.ThreadId);
                        if (h == IntPtr.Zero) continue;
                        QueryThreadCycleTime(h, out ulong first);
                        tracks[e.ThreadId] = new Track { Handle = h, Last = step == 0 ? first : 0 };
                        if (step == 0) continue;
                        t = tracks[e.ThreadId];
                    }
                    if (!QueryThreadCycleTime(t.Handle, out ulong c)) continue;
                    if (c > t.Last) t.Busy.Add((step, c - t.Last));
                    t.Last = c;
                }
            }
            finally { CloseHandle(snap); }
        }

        static string NameOf(uint tid, Track t)
        {
            if (tid == mainTid) return "main";
            string name = null;
            try
            {
                if (GetThreadDescription(t.Handle, out IntPtr p) >= 0 && p != IntPtr.Zero)
                {
                    name = Marshal.PtrToStringUni(p);
                    LocalFree(p);
                }
            }
            catch (EntryPointNotFoundException) { }
            name = string.IsNullOrEmpty(name) ? "thread" : name.Replace(',', ' ');
            return $"{name} {tid}";
        }

        static void Stop()
        {
            running = false;
            Stabby.World.LoadTimes.Observer = null;
            try { Write(); }
            catch (Exception e) { UnityEngine.Debug.LogWarning("startup occupancy not written: " + e.Message); }
            Close();
            sampler = null;
        }

        static void Close()
        {
            foreach (var t in tracks.Values) CloseHandle(t.Handle);
            tracks.Clear();
        }

        static void Write()
        {
            int steps = stepEnds.Count;
            ProcessCost(out ulong cycles1, out ulong cpu1);
            double perSecond = cpu1 > cpu0 ? (cycles1 - cycles0) / ((cpu1 - cpu0) * 1e-7) : 1;
            var shown = new List<(string Name, double[] Busy)>();
            var cores = new double[steps];
            foreach (var kv in tracks)
            {
                var row = new double[steps];
                double sum = 0;
                foreach (var (s, c) in kv.Value.Busy)
                {
                    double dt = s == 0 ? StepMs / 1000.0 : stepEnds[s] - stepEnds[s - 1];
                    double b = Math.Min(1.0, c / perSecond / dt);
                    row[s] = b;
                    cores[s] += b;
                    sum += b * dt;
                }
                if (kv.Key == mainTid || sum >= ShownBusySeconds) shown.Add((NameOf(kv.Key, kv.Value), row));
            }
            shown.Sort((a, b) => a.Name == "main" ? -1 : b.Name == "main" ? 1 : string.CompareOrdinal(a.Name, b.Name));
            var at = new string[steps];
            List<(double T, uint Tid, string Name)> seen;
            lock (marks) seen = new List<(double, uint, string)>(marks);
            foreach (var m in seen)
            {
                int s = stepEnds.BinarySearch(m.T);
                if (s < 0) s = ~s;
                if (s >= steps) s = steps - 1;
                string label = m.Tid == mainTid ? m.Name : $"{m.Name}@{m.Tid}";
                at[s] = at[s] == null ? label : at[s] + ";" + label;
            }
            var sb = new StringBuilder();
            sb.Append($"# startup occupancy: busy share of each thread per {StepMs} ms step, {Environment.ProcessorCount} logical cores, {perSecond / 1e9:F2} G cycles per busy second, t is seconds since start\n");
            sb.Append("t,mark,cores busy");
            foreach (var c in shown) sb.Append(',').Append(c.Name);
            sb.Append('\n');
            for (int s = 0; s < steps; s++)
            {
                sb.Append(stepEnds[s].ToString("F2")).Append(',').Append(at[s] ?? "").Append(',').Append(cores[s].ToString("F2"));
                foreach (var c in shown) sb.Append(',').Append(c.Busy[s].ToString("F2"));
                sb.Append('\n');
            }
            string path = Path.Combine(folder, "startup-occupancy.csv");
            File.WriteAllText(path, sb.ToString());
            Written = path;
            UnityEngine.Debug.Log($"startup occupancy: {steps} steps, {shown.Count} threads shown, sample {sampleSum / Math.Max(1, steps):F2} ms mean {sampleMax:F2} ms max, written to {path}");
        }
    }
}
