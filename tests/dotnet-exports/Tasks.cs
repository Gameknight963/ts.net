using System;
using System.IO;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Threading.Tasks;

namespace Example;

public static class TaskTests
{
    private sealed class Deferred : IAsyncDisposable
    {
        public readonly TaskCompletionSource Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public ValueTask DisposeAsync() => new(Completion.Task);
    }

    private sealed class Pump : SynchronizationContext
    {
        public SendOrPostCallback Callback;
        public object State;
        public override void Post(SendOrPostCallback callback, object state)
        {
            Callback = callback;
            State = state;
        }
    }

    static async Task CheckAsyncExports(Type api)
    {
        Func<Task<int>, int, Task<int>> add = api.GetMethod("addAsync").CreateDelegate<Func<Task<int>, int, Task<int>>>();
        Func<Task<int>, Task<int>, Task<int>, int, Task<int>> sumThree = api.GetMethod("sumAsync")
            .CreateDelegate<Func<Task<int>, Task<int>, Task<int>, int, Task<int>>>();
        Func<Task<int>, Task<int>> chain = api.GetMethod("chainAsync").CreateDelegate<Func<Task<int>, Task<int>>>();
        Func<Task, int, Task<int>> after = api.GetMethod("afterAsync").CreateDelegate<Func<Task, int, Task<int>>>();
        Func<Task<int>, Task> consume = api.GetMethod("consumeAsync").CreateDelegate<Func<Task<int>, Task>>();
        Func<ValueTask<int>, Task<int>> read = api.GetMethod("readAsync").CreateDelegate<Func<ValueTask<int>, Task<int>>>();
        Func<IAsyncDisposable, Task> dispose = api.GetMethod("disposeAsync").CreateDelegate<Func<IAsyncDisposable, Task>>();
        Func<Exception, Task<int>> fail = api.GetMethod("throwAsync").CreateDelegate<Func<Exception, Task<int>>>();
        Type helper = Assembly.LoadFrom(Path.Combine(Path.GetDirectoryName(api.Assembly.Location), "Tsnet.Runtime.dll")).GetType("ManagedAwait", true);
        RequireCall(add.Method, helper, "Then");
        RequireCall(read.Method, typeof(ValueTask<int>), "AsTask");
        RequireCall(read.Method, helper, "Wait");

        TaskCompletionSource<int> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<int> sum = add(pending.Task, 20);
        if (sum.IsCompleted || await add(pending.Task, -2).WaitAsync(TimeSpan.FromSeconds(5)) != -1)
            throw new Exception("Incorrect async prefix");
        pending.SetResult(20);
        if (await sum.WaitAsync(TimeSpan.FromSeconds(5)) != 42 || await read(new(23)) != 23)
            throw new Exception("Incorrect async continuation or capture");
        if (await chain(Task.FromResult(37)) != 42) throw new Exception("Awaiting another export");
        Func<Func<int>> counters = api.GetMethod("makeCounters").CreateDelegate<Func<int, Func<Func<int>>>>()(10);
        Func<int> left = counters();
        Func<int> right = counters();
        if (left() != 12 || right() != 13 || left() != 15) throw new Exception("Nested delegate storage");
        TaskCompletionSource<int> last = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<int> total = sumThree(Task.FromResult(11), Task.FromResult(20), last.Task, 1);
        if (total.IsCompleted) throw new Exception("Did not wait for third task");
        last.SetResult(10);
        if (await total.WaitAsync(TimeSpan.FromSeconds(5)) != 42) throw new Exception("Nested async capture");
        await consume(Task.FromResult(4));

        Pump pump = new();
        SynchronizationContext previous = SynchronizationContext.Current;
        Task<int> scheduled;
        SynchronizationContext.SetSynchronizationContext(pump);
        try { scheduled = after(Task.CompletedTask, 19); }
        finally { SynchronizationContext.SetSynchronizationContext(previous); }
        if (scheduled.IsCompleted || pump.Callback == null) throw new Exception("Completed await did not suspend");
        pump.Callback(pump.State);
        if (await scheduled.WaitAsync(TimeSpan.FromSeconds(5)) != 19) throw new Exception("Incorrect scheduled result");

        Deferred resource = new();
        Task cleanup = dispose(resource);
        if (cleanup.IsCompleted) throw new Exception("Premature ValueTask completion");
        resource.Completion.SetResult();
        await cleanup.WaitAsync(TimeSpan.FromSeconds(5));

        Failure error = new("original");
        foreach (Task<int> faulted in new Task<int>[] { fail(error), add(Task.FromException<int>(error), 2),
            sumThree(Task.FromResult(1), Task.FromException<int>(error), pending.Task, 0) })
        {
            try { await faulted; throw new Exception("Lost task exception"); }
            catch (Failure caught) when (ReferenceEquals(caught, error)) { }
        }
        using CancellationTokenSource source = new();
        source.Cancel();
        foreach (Task<int> canceled in new Task<int>[] { fail(new OperationCanceledException(source.Token)), add(Task.FromCanceled<int>(source.Token), 0) })
        {
            try { await canceled; throw new Exception("Lost cancellation"); }
            catch (OperationCanceledException caught) when (canceled.IsCanceled && caught.CancellationToken == source.Token) { }
        }
    }

    public static async Task Check(Assembly library)
    {
        Type api = library.GetType("Jobs.Api", true);
        await CheckAsyncExports(api);
        Func<int, CancellationToken, Task> delay = api.GetMethod("delay").CreateDelegate<Func<int, CancellationToken, Task>>();
        Func<int, Task<int>> task = api.GetMethod("task").CreateDelegate<Func<int, Task<int>>>();
        Func<ValueTask<int>, Task<int>> convert = api.GetMethod("convert").CreateDelegate<Func<ValueTask<int>, Task<int>>>();
        Func<Task<int>, int> read = api.GetMethod("read").CreateDelegate<Func<Task<int>, int>>();
        Action<Task<int>, Action> ready = api.GetMethod("onReady").CreateDelegate<Action<Task<int>, Action>>();
        Func<IAsyncDisposable, ValueTask> dispose = api.GetMethod("dispose").CreateDelegate<Func<IAsyncDisposable, ValueTask>>();

        RequireCall(delay.Method, typeof(Task), "Delay");
        RequireCall(ready.Method, typeof(TaskAwaiter<int>), "OnCompleted");
        RequireCall(dispose.Method, typeof(IAsyncDisposable), "DisposeAsync");

        if (await task(42) != 42 || await convert(new(6)) != 6)
            throw new Exception("Completed task result");
        TaskCompletionSource<int> pending = new(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<int> result = convert(new(pending.Task));
        if (!ReferenceEquals(result, pending.Task)) throw new Exception("Task identity lost");
        TaskCompletionSource<int> callback = new(TaskCreationOptions.RunContinuationsAsynchronously);
        ready(result, () => callback.SetResult(read(result)));
        if (callback.Task.IsCompleted) throw new Exception("Premature continuation");
        pending.SetResult(9);
        if (await callback.Task.WaitAsync(TimeSpan.FromSeconds(5)) != 9) throw new Exception("Incorrect continuation result");

        using CancellationTokenSource source = new();
        Task waiting = delay(Timeout.Infinite, source.Token);
        if (waiting.IsCompleted) throw new Exception("Task.Delay completed early");
        source.Cancel();
        try { await waiting.WaitAsync(TimeSpan.FromSeconds(5)); throw new Exception("No cancellation"); }
        catch (OperationCanceledException error) when (error.CancellationToken == source.Token && waiting.IsCanceled) { }

        Failure failure = new("task");
        try { read(Task.FromException<int>(failure)); throw new Exception("Missing fault"); }
        catch (Failure error) when (ReferenceEquals(error, failure)) { }

        Deferred deferred = new();
        ValueTask cleanup = dispose(deferred);
        if (cleanup.IsCompleted) throw new Exception("Premature disposal");
        deferred.Completion.SetResult();
        await cleanup;

        Type owner = library.GetType("Jobs.AsyncOwner", true);
        IAsyncDisposable resource = (IAsyncDisposable)Activator.CreateInstance(owner);
        await using (resource)
            if ((bool)owner.GetField("Closed").GetValue(resource)) throw new Exception("Already disposed");
        if (!(bool)owner.GetField("Closed").GetValue(resource)) throw new Exception("Missing async cleanup");
    }

    static void RequireCall(MethodInfo method, Type declaringType, string name)
    {
        byte[] body = method.GetMethodBody().GetILAsByteArray();
        foreach ((OpCode code, int offset) in IlInstructions.Read(body))
        {
            if (code != OpCodes.Call && code != OpCodes.Callvirt) continue;
            MethodBase target = method.Module.ResolveMethod(BitConverter.ToInt32(body, offset));
            if (target.DeclaringType == declaringType && target.Name == name) return;
        }
        throw new Exception($"Missing call to {declaringType}.{name} in {method.Name}");
    }
}
