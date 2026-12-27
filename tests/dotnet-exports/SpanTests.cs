using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Linq;

namespace Example;

public static class SpanTests
{
    delegate Span<int> Bump(Span<int> buffer);
    delegate int Sum(ReadOnlySpan<int> buffer);

    public static void Check(Assembly assembly)
    {
        Type api = assembly.GetType("Config.Windows", true);
        Bump bump = api.GetMethod("bump").CreateDelegate<Bump>();
        Sum sum = api.GetMethod("sum").CreateDelegate<Sum>();
        Func<int[], int> array = api.GetMethod("array").CreateDelegate<Func<int[], int>>();
        Span<int> data = stackalloc int[] { 2, 5, 9 };
        Span<int> tail = bump(data);
        if (tail.Length != 2 || data[1] != 6 || sum(tail) != 15 || sum(data) != 17 || sum(default) != 0)
            throw new Exception("Incorrect span mutation or slice");
        tail[1] = 11;
        if (data[2] != 11) throw new Exception("Lost span alias");
        int[] heap = [1, 2, 3];
        if (array(heap) != 7 || heap[1] != 3) throw new Exception("Incorrect array-backed span");
        try
        {
            bump(data[..1]);
            throw new Exception("Missing span bounds check");
        }
        catch (IndexOutOfRangeException) {}
        OpCode[] body = IlInstructions.Read(bump.Method.GetMethodBody().GetILAsByteArray()).Select(i => i.Code).ToArray();
        if (!body.Contains(OpCodes.Ldind_I4) || !body.Contains(OpCodes.Stind_I4) ||
            body.Contains(OpCodes.Box) || body.Contains(OpCodes.Newarr))
            throw new Exception("Expected direct CLR span reads and writes");
    }
}
