using System;
using System.Collections.Generic;
using System.Runtime.ExceptionServices;

public sealed class TypedPromise<T>
{
    bool settled;
    T value;
    Exception error;
    List<Action> reactions;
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
        Subscribe(() =>
        {
            if (error != null) next.Reject(error);
            else
            {
                try { next.Fulfill(continuation(value)); }
                catch (Exception failure) { next.Reject(failure); }
            }
        });
        return next;
    }

    internal static TypedPromise<TBuffer> All<TBuffer>(List<TypedPromise<T>> promises, TBuffer values, Action<TBuffer, int, T> store)
    {
        int remaining = promises.Count;
        if (remaining == 0) return TypedPromise<TBuffer>.Resolve(values);
        var combined = new TypedPromise<TBuffer>();
        for (int i = 0; i < promises.Count; i++)
        {
            int index = i;
            var promise = promises[i];
            promise.Subscribe(() =>
            {
                if (promise.error != null)
                {
                    combined.Reject(promise.error);
                    return;
                }
                store(values, index, promise.value);
                if (--remaining == 0) combined.Fulfill(values);
            });
        }
        return combined;
    }

    void Subscribe(Action reaction)
    {
        handled = true;
        if (unhandled != null)
        {
            unhandled.Error = null;
            unhandled = null;
        }
        if (settled) TypedPromiseRuntime.Enqueue(reaction);
        else (reactions ??= []).Add(reaction);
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
        var pending = reactions;
        reactions = null;
        if (pending == null) return;
        foreach (var reaction in pending) TypedPromiseRuntime.Enqueue(reaction);
    }
}

public static class TypedPromiseRuntime
{
    internal sealed class Rejection(Exception error)
    {
        internal Exception Error = error;
    }

    sealed class Jobs
    {
        internal readonly Queue<Action> Queue = [];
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

    internal static void Enqueue(Action reaction) => Current.Queue.Enqueue(reaction);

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
                while (jobs.Queue.TryDequeue(out var reaction)) reaction();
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
