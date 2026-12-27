using System;
using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using System.Reflection.Emit;

namespace Example;

public static class SequenceTests
{
    private sealed class Sequence(params int[] items) : IEnumerable<int>
    {
        public int Acquisitions;
        public int Releases;
        public int Reads;

        public string GetEnumerator() => throw new Exception("Wrong enumerator");
        IEnumerator IEnumerable.GetEnumerator() => throw new Exception("Used non-generic overload");

        IEnumerator<int> IEnumerable<int>.GetEnumerator()
        {
            Acquisitions++;
            return new Cursor(this, items);
        }

        private sealed class Cursor(Sequence owner, int[] values) : IEnumerator<int>
        {
            private int index = -1;
            public int Current
            {
                get
                {
                    owner.Reads++;
                    return values[index] == int.MinValue ? throw new Failure("current") : values[index];
                }
            }
            object IEnumerator.Current => throw new Exception("Boxed Current");
            public void Dispose() => owner.Releases++;
            public bool MoveNext() => ++index < values.Length;
            public void Reset() => throw new NotSupportedException();
        }
    }

    static void CheckCallbacks(Type api)
    {
        Func<IEnumerable<int>, List<Func<int>>> callbacks = api.GetMethod("callbacks")
            .CreateDelegate<Func<IEnumerable<int>, List<Func<int>>>>();
        Func<IEnumerable<int>, List<Func<int>>> shared = api.GetMethod("shared")
            .CreateDelegate<Func<IEnumerable<int>, List<Func<int>>>>();
        Func<IEnumerable<int>, List<Func<int>>> mixed = api.GetMethod("mixed")
            .CreateDelegate<Func<IEnumerable<int>, List<Func<int>>>>();
        Func<IEnumerable<int>, IEnumerable<int>, List<Func<int>>> nested = api.GetMethod("nested")
            .CreateDelegate<Func<IEnumerable<int>, IEnumerable<int>, List<Func<int>>>>();

        int[] items = [1, 9];
        List<Func<int>> pair = callbacks(items);
        if (pair[0]() != 2 || pair[1]() != 2 || pair[3]() != 9 || pair[2]() != 10 || pair[1]() != 2 ||
            !ReferenceEquals(pair[0].Target, pair[1].Target) || ReferenceEquals(pair[0].Target, pair[2].Target))
            throw new Exception("Callbacks must share the binding within each iteration");
        List<Func<int>> observers = shared(items);
        if (observers[0]() != 10 || observers[1]() != 10 || !ReferenceEquals(observers[0].Target, observers[1].Target))
            throw new Exception("Outer-only callback retained an iteration");
        List<Func<int>> combined = mixed(items);
        if (combined[0]() != 1 || combined[1]() != 10 || combined[0]() != 12 || mixed(items)[0]() != 1)
            throw new Exception("Incorrect captures of both the item and the running total");
        List<Func<int>> grid = nested(items, items);
        if (grid[0]() != 1 || grid[1]() != 2 || grid[2]() != 10 || grid[3]() != 11 ||
            grid[4]() != 11 || grid[5]() != 10) throw new Exception("Incorrect nested loop captures");
    }

    public static void Check(Assembly library)
    {
        Type api = library.GetType("Jobs.Sequences", true);
        CheckCallbacks(api);
        Func<int[], int[], int> scan = api.GetMethod("scan").CreateDelegate<Func<int[], int[], int>>();
        if (scan([3, -2, 5, 0, 90], [12]) != 8 || scan([], [4]) != 0)
            throw new Exception("Vector iteration must retain the original array");
        byte[] scanBody = scan.Method.GetMethodBody().GetILAsByteArray();
        HashSet<OpCode> ops = [];
        foreach ((OpCode op, int offset) in IlInstructions.Read(scanBody)) ops.Add(op);
        if (!ops.Contains(OpCodes.Ldlen) || !(ops.Contains(OpCodes.Ldelem_I4) || ops.Contains(OpCodes.Ldelem)) ||
            ops.Contains(OpCodes.Box) || ops.Contains(OpCodes.Callvirt))
            throw new Exception("Expected indexed vector iteration");
        Func<IDisposable[], int> releaseVector = api.GetMethod("releaseVector").CreateDelegate<Func<IDisposable[], int>>();
        Lease.Order = 0;
        if (releaseVector([new Lease(3), new Lease(1), new Lease(2)]) != 2 || Lease.Order != 31)
            throw new Exception("Vector iteration must dispose the current item on break");
        Lease.Order = 0;
        try { releaseVector([new Lease(1), new Lease(9), new Lease(2)]); throw new Exception("Break swallowed cleanup failure"); }
        catch (Failure error) when (error.Message == "cleanup" && Lease.Order == 19) { }
        Func<string[], string, string> head = api.GetMethod("firstVector").MakeGenericMethod(typeof(string))
            .CreateDelegate<Func<string[], string, string>>();
        Func<string[], string> text = api.GetMethod("text").CreateDelegate<Func<string[], string>>();
        if (head(["a", "b"], "z") != "a" || head([], "z") != "z" || text(["a", null, "", "b"]) != "a!b")
            throw new Exception("Incorrect generic or nullable vector elements");
        Func<int[], List<Func<int>>> vectorCallbacks = api.GetMethod("vectorCallbacks").CreateDelegate<Func<int[], List<Func<int>>>>();
        List<Func<int>> actions = vectorCallbacks([3, 7]);
        if (actions[0]() != 4 || actions[1]() != 8 || actions[0]() != 5)
            throw new Exception("Vector callbacks must retain separate iteration variables");
        Func<IEnumerable<int>, int> sum = api.GetMethod("sum").CreateDelegate<Func<IEnumerable<int>, int>>();
        Func<IEnumerable<int>, int> first = api.GetMethod("first").CreateDelegate<Func<IEnumerable<int>, int>>();
        Func<IEnumerable<string>, string, string> pick = api.GetMethod("pick").MakeGenericMethod(typeof(string))
            .CreateDelegate<Func<IEnumerable<string>, string, string>>();
        Func<IEnumerable<int>, IEnumerable<int>> identity = api.GetMethod("identity").MakeGenericMethod(typeof(int))
            .CreateDelegate<Func<IEnumerable<int>, IEnumerable<int>>>();
        if (pick(["a", "b"], "c") != "a" || pick([], "c") != "c") throw new Exception("Generic iteration");
        Sequence source = new(3, -2, 5, 0, 10);
        if (!ReferenceEquals(source, identity(source)) || source.Acquisitions != 0)
            throw new Exception("Sequence copied or consumed early");
        byte[] body = sum.Method.GetMethodBody().GetILAsByteArray();
        HashSet<MethodBase> calls = [];
        foreach ((OpCode code, int offset) in IlInstructions.Read(body))
        {
            if (code == OpCodes.Box) throw new Exception("Boxed iteration");
            if (code == OpCodes.Callvirt) calls.Add(sum.Method.Module.ResolveMethod(BitConverter.ToInt32(body, offset)));
        }
        if (!calls.Contains(typeof(IEnumerable<int>).GetMethod("GetEnumerator")) ||
            !calls.Contains(typeof(IEnumerator<int>).GetProperty("Current").GetMethod) ||
            !calls.Contains(typeof(IEnumerator).GetMethod("MoveNext")) ||
            !calls.Contains(typeof(IDisposable).GetMethod("Dispose")))
            throw new Exception("Missing typed enumeration calls");
        if (sum(source) != 8 || source.Acquisitions != 1 || source.Reads != 4 || source.Releases != 1)
            throw new Exception("Incorrect break or continue in managed iteration");
        if (first(source) != 3 || source.Acquisitions != 2 || source.Reads != 5 || source.Releases != 2)
            throw new Exception("Missing cleanup on return");
        Sequence empty = new();
        if (first(empty) != -1 || empty.Releases != 1 || empty.Reads != 0)
            throw new Exception("Empty sequence");
        Func<IEnumerable<IDisposable>, int> release = api.GetMethod("releaseAll")
            .CreateDelegate<Func<IEnumerable<IDisposable>, int>>();
        Lease.Order = 0;
        if (release([new Lease(1), new Lease(2)]) != 2 || Lease.Order != 12)
            throw new Exception("Iteration resources were not released in order");
        Lease.Order = 0;
        try { release([new Lease(3), new Lease(9), new Lease(4)]); throw new Exception("Expected failed cleanup"); }
        catch (Failure error) when (error.Message == "cleanup")
        {
            if (Lease.Order != 39) throw new Exception("Iteration continued after cleanup failed");
        }
        Sequence broken = new(int.MinValue);
        try { sum(broken); throw new Exception("Expected Current to throw"); }
        catch (Failure error) when (error.Message == "current")
        {
            if (broken.Releases != 1) throw new Exception("Missing cleanup on exception");
        }
    }
}
