using System.Runtime.CompilerServices;

// Target-quality references. These intentionally use ordinary .NET storage;
// preserving the tested TypeScript behavior is the compiler's responsibility.
// Promise continuations are explicitly queued and drained on one thread.
static class References
{
    sealed class Point(double value)
    {
        internal double Value = value;
        internal string Name = "item";
        internal bool Enabled = true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double Objects()
    {
        var points = new List<Point>(100000);
        for (int i = 0; i < 100000; i++) points.Add(new Point(i));
        double sum = 0;
        for (int i = 0; i < points.Count; i++)
            sum += points[i].Value + points[i].Name.Length + (points[i].Enabled ? 1 : 0);
        return sum;
    }

    sealed class NumberPoint(double value) {internal double Value = value;}
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double Constructors()
    {
        double total = 0;
        for (int i = 0; i < 100000; i++) {
            var item = new NumberPoint(i);
            total += item.Value;
        }
        return total;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double Closures()
    {
        var callbacks = new List<Func<double>>();
        for (int i = 0; i < 100000; i++) {
            double captured = i;
            callbacks.Add(() => captured);
        }
        double sum = 0;
        for (int i = 0; i < callbacks.Count; i++) sum += callbacks[i]();
        return sum;
    }

    static class StoredCallbacks
    {
        internal static readonly Func<double>[] Values = Create();
        static Func<double>[] Create()
        {
            var values = new Func<double>[100000];
            for (int i = 0; i < 100000; i++) {
                double captured = i;
                values[i] = () => captured;
            }
            return values;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double CallbackCalls()
    {
        var callbacks = StoredCallbacks.Values;
        double sum = 0;
        for (int i = 0; i < callbacks.Length; i++) sum += callbacks[i]();
        return sum;
    }

    sealed class QueuedScheduler : TaskScheduler
    {
        readonly Queue<Task> jobs = new();
        protected override IEnumerable<Task> GetScheduledTasks() => jobs;
        protected override void QueueTask(Task task) => jobs.Enqueue(task);
        protected override bool TryExecuteTaskInline(Task task, bool previouslyQueued) => false;
        internal void Drain() { while (jobs.TryDequeue(out var task)) TryExecuteTask(task); }
    }

    static readonly QueuedScheduler scheduler = new();
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double Promises()
    {
        var source = new TaskCompletionSource<double>();
        var values = new Task<double>[10000];
        for (int i = 0; i < values.Length; i++) {
            double captured = i;
            values[i] = source.Task.ContinueWith(value => value.Result + captured,
                CancellationToken.None, TaskContinuationOptions.None, scheduler);
        }
        source.SetResult(1);
        var result = Task.WhenAll(values).ContinueWith(values => {
            double sum = 0;
            foreach (double value in values.Result) sum += value;
            return sum;
        }, CancellationToken.None, TaskContinuationOptions.None, scheduler);
        scheduler.Drain();
        return result.GetAwaiter().GetResult();
    }
}
