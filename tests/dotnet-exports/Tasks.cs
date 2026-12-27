using System;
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

    public static async Task Check(Assembly library)
    {
        Type api = library.GetType("Jobs.Api", true);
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
