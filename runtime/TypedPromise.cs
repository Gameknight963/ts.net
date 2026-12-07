using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

public sealed class TypedPromise<T>
{
    bool settled;
    T value;
    Exception error;
    TypedPromiseRuntime.Job firstReaction;
    List<TypedPromiseRuntime.Job> laterReactions;
    bool handled;
    TypedPromiseRuntime.Rejection unhandled;

    internal static TypedPromise<T> Resolve(T value) => new() { settled = true, value = value };

    internal static TypedPromise<T> Create(Action<Action<T>> executor)
    {
        var promise = new TypedPromise<T>();
        try { executor(promise.Fulfill); }
        catch (Exception failure) { promise.Reject(failure); }
        return promise;
    }

    internal TypedPromise<TResult> Then<TResult>(Func<T, TResult> continuation)
    {
        var next = new TypedPromise<TResult>();
        Subscribe(new ThenJob<TResult>(this, next, continuation));
        return next;
    }

    sealed class ThenJob<TResult>(TypedPromise<T> source, TypedPromise<TResult> next, Func<T, TResult> continuation)
        : TypedPromiseRuntime.Job
    {
        internal override void Run()
        {
            if (source.error != null) next.Reject(source.error);
            else
            {
                try { next.Fulfill(continuation(source.value)); }
                catch (Exception failure) { next.Reject(failure); }
            }
        }
    }

    internal static TypedPromise<TBuffer> All<TBuffer>(List<TypedPromise<T>> promises, TBuffer values, Action<TBuffer, int, T> store)
    {
        int remaining = promises.Count;
        if (remaining == 0) return TypedPromise<TBuffer>.Resolve(values);
        var combined = new TypedPromise<TBuffer>();
        var state = new AllState<TBuffer>(combined, remaining, values, store);
        for (int i = 0; i < remaining; i++)
            promises[i].Subscribe(new AllJob<TBuffer>(promises[i], state, i));
        return combined;
    }

    sealed class AllState<TBuffer>(TypedPromise<TBuffer> combined, int remaining, TBuffer values, Action<TBuffer, int, T> store)
    {
        internal void Complete(TypedPromise<T> source, int index)
        {
            if (source.error != null)
            {
                combined.Reject(source.error);
                return;
            }
            store(values, index, source.value);
            if (--remaining == 0) combined.Fulfill(values);
        }
    }

    sealed class AllJob<TBuffer>(TypedPromise<T> source, AllState<TBuffer> state, int index) : TypedPromiseRuntime.Job
    {
        internal override void Run() => state.Complete(source, index);
    }

    void Subscribe(TypedPromiseRuntime.Job reaction)
    {
        handled = true;
        if (unhandled != null)
        {
            unhandled.Error = null;
            unhandled = null;
        }
        if (settled) TypedPromiseRuntime.Enqueue(reaction);
        else if (firstReaction == null) firstReaction = reaction;
        else (laterReactions ??= []).Add(reaction);
    }

    void Fulfill(T result)
    {
        if (settled) return;
        value = result;
        Settle();
    }

    void Reject(Exception failure)
    {
        if (settled) return;
        error = failure;
        if (!handled) unhandled = TypedPromiseRuntime.Unhandled(failure);
        Settle();
    }

    void Settle()
    {
        settled = true;
        var first = firstReaction;
        var later = laterReactions;
        firstReaction = null;
        laterReactions = null;
        if (first != null) TypedPromiseRuntime.Enqueue(first);
        if (later != null)
            foreach (var reaction in later) TypedPromiseRuntime.Enqueue(reaction);
    }
}

public static class TypedPromiseRuntime
{
    internal abstract class Job
    {
        internal abstract void Run();
    }

    internal sealed class Rejection(Exception error)
    {
        internal Exception Error = error;
    }

    sealed class Jobs
    {
        internal readonly Queue<Job> Queue = [];
        internal readonly List<Rejection> Errors = [];
    }

    [ThreadStatic] static Jobs jobs;
    static Jobs Current => jobs ??= new();

    public static TypedPromise<double?> ResolveNumber(double? value) => TypedPromise<double?>.Resolve(value);
    public static TypedPromise<double?> CreateNumber(Action<Action<double?>> executor) => TypedPromise<double?>.Create(executor);

    public static TypedPromise<double?> ThenNumber(TypedPromise<double?> promise, Func<double?, double?> continuation) =>
        promise.Then(continuation);

    public static TypedPromise<TypedNumberArray> AllNumbers(List<TypedPromise<double?>> promises) =>
        TypedPromise<double?>.All(promises, TypedNumberArray.Create(promises.Count),
            static (values, index, value) => TypedNumberArray.Write(values, index, value));

    public static TypedPromise<double?> ThenNumberArray(TypedPromise<TypedNumberArray> promise, Func<TypedNumberArray, double?> continuation) =>
        promise.Then(continuation);

    public static void ThenNumberDiscarded(TypedPromise<double?> promise, Action<double?> continuation)
    {
        promise.Then(value =>
        {
            continuation(value);
            return default(ValueTuple);
        });
    }

    internal static void Enqueue(Job reaction) => Current.Queue.Enqueue(reaction);

    internal static Rejection Unhandled(Exception failure)
    {
        var rejection = new Rejection(failure);
        Current.Errors.Add(rejection);
        return rejection;
    }

    public static int Run(Action body)
    {
        var previous = jobs;
        jobs = null;
        try
        {
            body();
            if (jobs != null)
            {
                while (jobs.Queue.TryDequeue(out var reaction)) reaction.Run();
                foreach (var rejection in jobs.Errors)
                    if (rejection.Error is {} error) ExceptionDispatchInfo.Capture(error).Throw();
            }
            return 0;
        }
        catch (Exception failure)
        {
            Console.Error.WriteLine(failure);
            return 1;
        }
        finally
        {
            jobs = previous;
        }
    }
}
