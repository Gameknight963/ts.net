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

    public static Task<T> Fail<T>(Exception error)
    {
        if (error is not OperationCanceledException canceled) return Task.FromException<T>(error);
        TaskCompletionSource<T> completion = new();
        completion.SetCanceled(canceled.CancellationToken);
        return completion.Task;
    }

    public static Task Fail(Exception error) => Fail<bool>(error);
}
