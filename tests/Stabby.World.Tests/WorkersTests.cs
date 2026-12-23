using Stabby.World;
using Xunit;

namespace Stabby.World.Tests;

[Trait("Area", "Tools")]
public class WorkersTests
{
    int inside, most, cells;

    void Cell(int k)
    {
        int now = Interlocked.Increment(ref inside), seen;
        while (now > (seen = Volatile.Read(ref most)) && Interlocked.CompareExchange(ref most, now, seen) != seen) { }
        Thread.SpinWait(2000);
        Interlocked.Increment(ref cells);
        Interlocked.Decrement(ref inside);
    }

    static void RunAndWait(WorkThreads own, Action f) => own.Run("inner", f).Wait();

    [Theory]
    [InlineData(1, 1)]
    [InlineData(4, 4)]
    [InlineData(4, 2)]
    public async Task NestedWorkFinishesWithinTheThreadCount(int threads, int allowed)
    {
        var go = new SemaphoreSlim(0);
        var own = new WorkThreads(threads, ThreadPriority.Normal) { Allowed = allowed };
        try
        {
            var runs = Enumerable.Range(0, 8).Select(r => own.Run("loops", () => Workers.For(0, 6, i => Workers.For(0, 6, Cell))))
                .Concat(Enumerable.Range(0, 4).Select(r => own.Run("waits", () => RunAndWait(own, () => Workers.Invoke(() => Cell(0), () => Workers.For(0, 5, Cell))))));
            await Task.WhenAll(runs.ToArray()).WaitAsync(TimeSpan.FromSeconds(8));
            Assert.Equal(8 * 36 + 4 * 6, cells);
            Assert.InRange(most, 1, allowed);
            Assert.Equal(0, own.Open);
            Assert.True(SpinWait.SpinUntil(() => own.Wanted == 0, 2000));
            var tally = own.Drain(out int atOnce);
            Assert.InRange(atOnce, 1, allowed);
            Assert.Equal((8, 4, 4), (tally["loops"].Starts, tally["waits"].Starts, tally["inner"].Starts));
            for (int k = 0; k < allowed; k++) _ = own.Run("held", () => go.Wait(8000));
            var order = new List<string>();
            var last = own.RunLast("last", () => { order.Add("last"); Workers.For(0, 6, Cell); });
            var first = own.Run("first", () => order.Add("first"));
            go.Release();
            await Task.WhenAll(first, last).WaitAsync(TimeSpan.FromSeconds(8));
            Assert.Equal(["first", "last"], order);
        }
        finally
        {
            go.Release(allowed);
            own.Close();
        }
    }
}
