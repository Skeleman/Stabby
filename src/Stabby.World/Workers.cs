using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Stabby.World
{
    public static class Workers
    {
        static readonly ParallelOptions Pool = new ParallelOptions();

        public static WorkThreads Own { get; set; }

        static ParallelOptions Options => WorkThreads.Current ?? Own?.Unnamed ?? Pool;

        public static Task Run(string name, Action f) => Own?.Run(name, f) ?? Task.Run(f);

        public static Task RunLast(string name, Action f) => Own?.RunLast(name, f) ?? Task.Run(f);

        public static Task<T> Run<T>(string name, Func<T> f) => Own?.Run(name, f) ?? Task.Run(f);

        public static Task<T> Run<T>(string name, Func<Task<T>> f) => Own?.Run(name, f) ?? Task.Run(f);

        public static void For(int from, int to, Action<int> body) => Parallel.For(from, to, Options, body);

        public static void For(int from, int to, int most, Action<int> body) => Parallel.For(from, to, new ParallelOptions { TaskScheduler = Options.TaskScheduler, MaxDegreeOfParallelism = Math.Max(1, most) }, body);

        public static void For(int from, int to, Action<int, ParallelLoopState> body) => Parallel.For(from, to, Options, body);

        public static void For<T>(int from, int to, Func<T> init, Func<int, ParallelLoopState, T, T> body, Action<T> done) => Parallel.For(from, to, Options, init, body, done);

        public static void Invoke(params Action[] parts) => Parallel.Invoke(Options, parts);
    }

    public sealed class WorkTally
    {
        public long Starts, Pieces, Ticks, Longest, Waits, WaitTicks, LongestWait;
    }

    public sealed class WorkThreads
    {
        sealed class Kind : TaskScheduler
        {
            readonly WorkThreads all;
            public readonly LinkedList<Piece> Queue;
            public readonly ParallelOptions Options;
            public WorkTally Tally = new WorkTally();

            public Kind(WorkThreads all, LinkedList<Piece> queue)
            {
                (this.all, Queue) = (all, queue);
                Options = new ParallelOptions { TaskScheduler = this };
            }

            public override int MaximumConcurrencyLevel => all.Count > 0 ? all.Count : int.MaxValue;

            public bool Execute(Task t) => TryExecuteTask(t);

            protected override void QueueTask(Task t) => all.Queue(new Piece(this, t));

            protected override bool TryDequeue(Task t) => all.Take(this, t) != null;

            protected override bool TryExecuteTaskInline(Task t, bool queued)
            {
                if (!queued && Current == this) return TryExecuteTask(t);
                var p = queued && all.Count > 0 ? all.Take(this, t) : new Piece(this, t);
                return p != null && all.Execute(p);
            }

            protected override IEnumerable<Task> GetScheduledTasks() => all.Waiting(this);
        }

        sealed class Piece
        {
            public readonly Kind Kind;
            public readonly Task Task;
            public long Queued;

            public Piece(Kind kind, Task task)
            {
                (Kind, Task) = (kind, task);
                Clock(ref Queued);
            }
        }

        [ThreadStatic] static long nested;

        readonly object gate = new object();
        readonly LinkedList<Piece> queue = new LinkedList<Piece>(), last = new LinkedList<Piece>();
        readonly Dictionary<string, Kind> kinds = new Dictionary<string, Kind>();
        readonly Thread[] threads;
        int allowed, busy, pooled, most, open;
        bool closed;

        public WorkThreads(int count, ThreadPriority priority)
        {
            threads = new Thread[Math.Max(0, count)];
            allowed = Math.Max(1, threads.Length);
            for (int k = 0; k < threads.Length; k++)
            {
                string name = "work " + (k + 1);
                threads[k] = new Thread(() => Loop(name)) { IsBackground = true, Priority = priority };
                threads[k].Start();
            }
        }

        public static ParallelOptions Current => (TaskScheduler.Current as Kind)?.Options;

        public ParallelOptions Unnamed => Of("unnamed", queue).Options;
        public int Count => threads.Length;
        public int Open => Volatile.Read(ref open);
        public int Wanted => Volatile.Read(ref busy) + queue.Count + last.Count;

        public int Allowed
        {
            get => Volatile.Read(ref allowed);
            set
            {
                int next = Math.Max(1, Math.Min(threads.Length, value));
                if (next == Allowed) return;
                lock (gate)
                {
                    if (next > allowed) Monitor.PulseAll(gate);
                    allowed = next;
                }
            }
        }

        public Task Run(string name, Action f) => Start(Of(name, queue), f);

        public Task RunLast(string name, Action f) => Start(Of(name, last), f);

        Task Start(Kind k, Action f)
        {
            Interlocked.Increment(ref open);
            return Task.Factory.StartNew(_ => { try { f(); } finally { Interlocked.Decrement(ref open); } }, this, CancellationToken.None, TaskCreationOptions.DenyChildAttach, k);
        }

        public Task<T> Run<T>(string name, Func<T> f)
        {
            Interlocked.Increment(ref open);
            return Task.Factory.StartNew(_ => { try { return f(); } finally { Interlocked.Decrement(ref open); } }, this, CancellationToken.None, TaskCreationOptions.DenyChildAttach, Of(name, queue));
        }

        public Task<T> Run<T>(string name, Func<Task<T>> f)
        {
            Interlocked.Increment(ref open);
            return Task.Factory.StartNew(async _ => { try { return await f(); } finally { Interlocked.Decrement(ref open); } }, this, CancellationToken.None, TaskCreationOptions.DenyChildAttach, Of(name, queue)).Unwrap();
        }

        public void Close()
        {
            lock (gate)
            {
                closed = true;
                allowed = Math.Max(1, threads.Length);
                Monitor.PulseAll(gate);
            }
        }

        public Dictionary<string, WorkTally> Drain(out int atOnce)
        {
            var all = new Dictionary<string, WorkTally>();
            lock (gate)
            {
                (atOnce, most) = (most, busy + pooled);
                foreach (var e in kinds)
                    if (e.Value.Tally.Pieces > 0) (all[e.Key], e.Value.Tally) = (e.Value.Tally, new WorkTally());
            }
            return all;
        }

        Kind Of(string name, LinkedList<Piece> at)
        {
            lock (gate)
            {
                if (!kinds.TryGetValue(name, out var k)) kinds[name] = k = new Kind(this, at);
                return k;
            }
        }

        void Queue(Piece p)
        {
            lock (gate)
                if (threads.Length > 0 && !closed)
                {
                    p.Kind.Queue.AddLast(p);
                    Monitor.Pulse(gate);
                    return;
                }
            ThreadPool.UnsafeQueueUserWorkItem(x => OnPool((Piece)x), p);
        }

        Piece Take(Kind k, Task t)
        {
            lock (gate)
                for (var n = k.Queue.Last; n != null; n = n.Previous)
                    if (n.Value.Task == t) { k.Queue.Remove(n); return n.Value; }
            return null;
        }

        Task[] Waiting(Kind k)
        {
            lock (gate) return k.Queue.Where(p => p.Kind == k).Select(p => p.Task).ToArray();
        }

        void Loop(string name)
        {
            Thread.CurrentThread.Name = name;
            for (bool held = false; ; held = true)
            {
                Piece p;
                lock (gate)
                {
                    if (held) busy--;
                    while (busy >= allowed || queue.Count + last.Count == 0)
                    {
                        if (closed && queue.Count + last.Count == 0) return;
                        Monitor.Wait(gate);
                    }
                    var next = queue.Count > 0 ? queue : last;
                    p = next.First.Value;
                    next.RemoveFirst();
                    busy++;
                    Peak();
                }
                Execute(p);
            }
        }

        void OnPool(Piece p)
        {
            Peak(1);
            Execute(p);
            Peak(-1);
        }

        bool Execute(Piece p)
        {
            long from = 0, outer = 0;
            Begin(ref from, ref outer);
            bool ran = p.Kind.Execute(p.Task);
            End(p, from, outer, ran);
            return ran;
        }

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD"), Conditional("STABBY_COUNTERS")]
        void Peak(int pool = 0)
        {
            lock (gate)
            {
                pooled += pool;
                most = Math.Max(most, busy + pooled);
            }
        }

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD"), Conditional("STABBY_COUNTERS")]
        static void Clock(ref long at) => at = Stopwatch.GetTimestamp();

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD"), Conditional("STABBY_COUNTERS")]
        static void Begin(ref long from, ref long outer)
        {
            (outer, nested) = (nested, 0);
            from = Stopwatch.GetTimestamp();
        }

        [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD"), Conditional("STABBY_COUNTERS")]
        void End(Piece p, long from, long outer, bool ran)
        {
            long spent = Stopwatch.GetTimestamp() - from, own = spent - nested, waited = from - p.Queued;
            nested = outer + spent;
            if (!ran) return;
            lock (gate)
            {
                var t = p.Kind.Tally;
                t.Pieces++;
                t.Ticks += own;
                t.Longest = Math.Max(t.Longest, own);
                if (p.Task.AsyncState != this) return;
                t.Starts++;
                if (waited * 1000 < Stopwatch.Frequency) return;
                t.Waits++;
                t.WaitTicks += waited;
                t.LongestWait = Math.Max(t.LongestWait, waited);
            }
        }
    }
}
