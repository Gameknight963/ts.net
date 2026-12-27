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

    public static void Check(Assembly library)
    {
        Type api = library.GetType("Jobs.Sequences", true);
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
