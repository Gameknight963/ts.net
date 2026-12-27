using System;
using System.Reflection;
using System.Reflection.Emit;
using System.Linq;

namespace Example;

public struct LocalBuffer
{
    public int Value;

    [System.Diagnostics.CodeAnalysis.UnscopedRef]
    public Span<int> View() => new(ref Value);
}

public ref struct Window(Span<int> data)
{
    private Span<int> items = data;
    public readonly int Count => items.Length;
    public readonly void Set(int i, int value) => items[i] = value;
    public readonly int Get(int i) => items[i];
    public void Reset([System.Diagnostics.CodeAnalysis.UnscopedRef] ref int value) => items = new Span<int>(ref value);
}

public static class SpanTests
{
    delegate Span<int> Bump(Span<int> buffer);
    delegate Span<int> Single(ref int value);
    delegate ReadOnlySpan<int> Observe(in int value);
    delegate Window Wrap(Span<int> items);
    delegate int Change(Span<int> items);
    delegate int Edit(Window items);
    delegate int Sum(ReadOnlySpan<int> buffer);
    delegate ref int Item(Span<int> buffer);
    delegate ref readonly int View(ReadOnlySpan<int> buffer);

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
        Item next = api.GetMethod("next").CreateDelegate<Item>();
        View view = api.GetMethod("view").CreateDelegate<View>();
        ref readonly int observed = ref view(tail);
        next(data) = 32;
        if (observed != 32 || data[1] != 32 || !view.Method.ReturnType.IsByRef ||
            !view.Method.ReturnParameter.GetRequiredCustomModifiers().Contains(typeof(System.Runtime.InteropServices.InAttribute)))
            throw new Exception("Expected an alias of the span element");
        Single single = api.GetMethod("single").CreateDelegate<Single>();
        Observe observe = api.GetMethod("observe").CreateDelegate<Observe>();
        Func<int, int> local = api.GetMethod("local").CreateDelegate<Func<int, int>>();
        int cell = 12;
        ReadOnlySpan<int> original = observe(in cell);
        single(ref cell)[0] = 19;
        if (cell != 19 || original.Length != 1 || original[0] != 19 || !observe.Method.GetParameters()[0].IsIn ||
            local(8) != 9) throw new Exception("Incorrect single-element span alias");
        Wrap wrap = api.GetMethod("wrap").CreateDelegate<Wrap>();
        Edit edit = api.GetMethod("edit").CreateDelegate<Edit>();
        Window window = wrap(data);
        if (edit(window) != data.Length || data[0] != 3 || window.Get(0) != 3 ||
            !wrap.Method.ReturnType.IsByRefLike) throw new Exception("Incorrect imported ref struct alias");
        Type buffer = assembly.GetType("Config.BufferView", true);
        Change change = api.GetMethod("change").CreateDelegate<Change>();
        if (!buffer.IsByRefLike || !buffer.IsDefined(typeof(System.Runtime.CompilerServices.IsReadOnlyAttribute)) ||
            buffer.GetField("items", BindingFlags.Instance | BindingFlags.NonPublic)?.FieldType != typeof(Span<int>) ||
            change(data) != 3 || data[1] != 21) throw new Exception("Incorrect exported ref struct");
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
