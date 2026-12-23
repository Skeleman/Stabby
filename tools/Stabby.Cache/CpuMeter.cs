using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Stabby.Cache;

public sealed class CpuMeter
{
    static readonly AsyncLocal<CpuMeter?> Flow = new(Switched);
    static readonly double PerSecond = CyclesPerSecond();
    [ThreadStatic] static CpuMeter? on;
    [ThreadStatic] static ulong since;
    long cycles;

    public static CpuMeter? Current { get => Flow.Value; set => Flow.Value = value; }

    public double Seconds
    {
        get
        {
            Charge();
            return Interlocked.Read(ref cycles) / PerSecond;
        }
    }

    public void Add(TimeSpan t) => Interlocked.Add(ref cycles, (long)(t.TotalSeconds * PerSecond));

    static void Switched(AsyncLocalValueChangedArgs<CpuMeter?> to)
    {
        Charge();
        on = to.CurrentValue;
    }

    static void Charge()
    {
        ulong now = Cycles();
        if (on != null) Interlocked.Add(ref on.cycles, (long)(now - since));
        since = now;
    }

    static ulong Cycles() => OperatingSystem.IsWindows() && QueryThreadCycleTime(GetCurrentThread(), out ulong c) ? c : (ulong)Stopwatch.GetTimestamp();

    static double CyclesPerSecond()
    {
        double best = 0;
        for (int k = 0; k < 20; k++)
        {
            ulong from = Cycles();
            long start = Stopwatch.GetTimestamp();
            while (Stopwatch.GetElapsedTime(start).TotalMilliseconds < 1) { }
            best = Math.Max(best, (Cycles() - from) / Stopwatch.GetElapsedTime(start).TotalSeconds);
        }
        return best;
    }

    [DllImport("kernel32.dll")]
    static extern IntPtr GetCurrentThread();

    [DllImport("kernel32.dll")]
    static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
}
