using System;
using System.Threading.Tasks;

public static class ManagedAwait
{
    // TypeScript suspends at await even when the input has already completed.
    const ConfigureAwaitOptions Suspend = ConfigureAwaitOptions.ForceYielding | ConfigureAwaitOptions.ContinueOnCapturedContext;

    public static async Task<T> Wait<T>(Task<T> input) => await input.ConfigureAwait(Suspend);
    public static async Task Wait(Task input) => await input.ConfigureAwait(Suspend);

    public static async Task<R> Then<T, R>(Task<T> input, Func<T, Task<R>> next) =>
        await next(await input.ConfigureAwait(Suspend)).ConfigureAwait(false);

    public static async Task<R> Then<R>(Task input, Func<Task<R>> next)
    {
        await input.ConfigureAwait(Suspend);
        return await next().ConfigureAwait(false);
    }

    public static async Task ThenVoid<T>(Task<T> input, Func<T, Task> next) =>
        await next(await input.ConfigureAwait(Suspend)).ConfigureAwait(false);

    public static async Task ThenVoid(Task input, Func<Task> next)
    {
        await input.ConfigureAwait(Suspend);
        await next().ConfigureAwait(false);
    }

    public static async Task<T> Using<T>(IAsyncDisposable resource, Func<Task<T>> body)
    {
        Exception failure = null;
        try { return await body(); }
        catch (Exception error) { failure = error; throw; }
        finally { await Dispose(resource, failure); }
    }

    public static async Task Using(IAsyncDisposable resource, Func<Task> body)
    {
        Exception failure = null;
        try { await body(); }
        catch (Exception error) { failure = error; throw; }
        finally { await Dispose(resource, failure); }
    }

    static async Task Dispose(IAsyncDisposable resource, Exception failure)
    {
        try
        {
            Task pending = resource == null ? Task.CompletedTask : resource.DisposeAsync().AsTask();
            await pending.ConfigureAwait(Suspend);
        }
        catch (Exception error) when (failure != null)
        {
            throw new SuppressedError(error, failure);
        }
    }

    public sealed class SuppressedError(Exception error, Exception suppressed)
        : Exception("An error was suppressed during disposal.", error)
    {
        public Exception Error => InnerException;
        public Exception Suppressed => suppressed;
    }

    public static Task<T> Fail<T>(Exception error)
    {
        if (error is not OperationCanceledException canceled) return Task.FromException<T>(error);
        TaskCompletionSource<T> completion = new();
        completion.SetCanceled(canceled.CancellationToken);
        return completion.Task;
    }

    public static Task Fail(Exception error) => Fail<bool>(error);
}
