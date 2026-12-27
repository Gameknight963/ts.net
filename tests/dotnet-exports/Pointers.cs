using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;

namespace Example;

[StructLayout(LayoutKind.Explicit, Size = 24)]
public struct Sample
{
    [FieldOffset(0)] public int Code;
    [FieldOffset(8)] public Reading Reading;
    public static string Name = "ignored static reference";
}

public struct NamedSample(string label)
{
    public readonly string Label => label;
}

public struct ManagedSample
{
    public NamedSample Item;
}

public struct Storage<TUnused, TValue>
{
    public TValue Value;
}

public struct Reordered<T, U>
{
    public Storage<U, T> Item;
}

public struct HiddenReference<T>(T value, string label)
{
    public T Value = value;
    public readonly string Name => label;
}

public static unsafe class Buffers
{
    unsafe delegate Sample* Copy(Sample* input);
    unsafe delegate Storage<string, int>* Advance(Storage<string, int>* items);
    unsafe delegate int Edit(Config.CellPair<int>* input, Reordered<int, string>* output);

    internal static void CheckSamples(string path)
    {
        Type samples = Assembly.LoadFrom(path).GetType("Config.Samples", true);
        Advance advance = samples.GetMethod("advanceStorage").CreateDelegate<Advance>();
        Storage<string, int>* items = stackalloc Storage<string, int>[2];
        items[1].Value = 7;
        if (advance(items) != items + 1 || items[1].Value != 8)
            throw new Exception("Incorrect generic pointer return");
        MethodInfo editMethod = samples.GetMethod("edit");
        Edit edit = editMethod.CreateDelegate<Edit>();
        Config.CellPair<int>* cells = stackalloc Config.CellPair<int>[2];
        cells[0] = new(new(1), new(2));
        cells[1] = new(new(3), new(4));
        Reordered<int, string> output = default;
        if (edit(cells, &output) != 4 || cells[1].Right.Value != 42 || cells[0].Right.Value != 2 ||
            output.Item.Value != 42 || editMethod.GetParameters()[0].ParameterType != typeof(Config.CellPair<int>*))
            throw new Exception("Incorrect generic struct pointer round trip");
        MethodInfo method = samples.GetMethod("copy");
        Copy copy = method.CreateDelegate<Copy>();
        Sample* values = stackalloc Sample[3];
        values[0] = new Sample { Code = 20, Reading = new Reading { Meter = new MeterValue(10) } };
        values[2] = new Sample { Code = 99 };
        if (copy(values) != values + 1 || values[1].Code != 21 || values[1].Reading.Meter.Value != 11 ||
            values[0].Code != 20 || values[0].Reading.Meter.Value != 10 || values[2].Code != 99)
            throw new Exception("Incorrect struct pointer stride or mutation");
        OpCode[] body = IlInstructions.Read(method.GetMethodBody().GetILAsByteArray()).Select(i => i.Code).ToArray();
        if (!body.Contains(OpCodes.Sizeof) || !body.Contains(OpCodes.Ldobj) || !body.Contains(OpCodes.Stobj) ||
            body.Contains(OpCodes.Box)) throw new Exception("Expected typed struct pointer operations");
    }

    public static Sample* AllocateSamples()
    {
        Sample* values = (Sample*)NativeMemory.AllocZeroed(3, (nuint)sizeof(Sample));
        values[0].Code = 42;
        values[0].Reading.Meter.Value = 7;
        return values;
    }
    public static void FreeSamples(Sample* values) => NativeMemory.Free(values);

    public static Storage<T, int>* NextStorage<T>(Storage<T, int>* input) => input + 1;

    public static int Calls { get; private set; }
    public static int* Allocate() => (int*)NativeMemory.AllocZeroed(4, sizeof(int));
    public static void Free(int* buffer) => NativeMemory.Free(buffer);
    public static Small* AllocateFlags() => (Small*)NativeMemory.AllocZeroed(2, sizeof(Small));
    public static void FreeFlags(Small* flags) => NativeMemory.Free(flags);
    public static int* Observe(int* buffer)
    {
        Calls++;
        return buffer;
    }

    internal static void Check()
    {
        Type marker = typeof(System.Runtime.CompilerServices.IsReadOnlyAttribute);
        Config.Mutable mutable = new(7);
        Config.Stamp stamp = new(14);
        Config.Snapshot snapshot = new(mutable, new());
        if (!typeof(Config.Stamp).IsDefined(marker) || !typeof(Config.Stamp).GetField("Value").IsInitOnly ||
            !typeof(Config.Mutable).GetMethod("Read").IsDefined(marker) ||
            typeof(Config.Mutable).GetMethod("Increment").IsDefined(marker) ||
            mutable.OnCopy() != 8 || mutable.Value != 7 || snapshot.Next() != 8 || snapshot.Item.Value != 7 ||
            snapshot.Update() != 1 || snapshot.Target.Count != 1 ||
            Config.Geometry.readSame(in mutable, ref mutable) != 8 || mutable.Value != 8 ||
            Read(in stamp, ref stamp) != 17)
            throw new Exception("Incorrect exported readonly struct semantics");

        static int Read(in Config.Stamp source, ref Config.Stamp alias) => source.Read(Replace(ref alias));
        static int Replace(ref Config.Stamp alias) { alias = new(17); return 0; }

        Config.Cell<string> message = new("start");
        Config.Cell<int> cell = new(3);
        Config.CellPair<int>* groups = stackalloc Config.CellPair<int>[] { new(cell, cell), new(cell, cell) };
        if (message.Change("finish") != "start" || message.Value != "finish" ||
            Config.Geometry.change(cell, 7).Value != 7 || cell.Value != 3 ||
            Config.Geometry.changeCellPair(groups, 8) != 3 || groups[1].Right.Value != 8 ||
            groups[0].Right.Value != 3 || groups[1].Left.Value != 3 ||
            typeof(Config.Cell<>).GetField("Value").FieldType != typeof(Config.Cell<>).GetGenericArguments()[0])
            throw new Exception("Incorrect generic struct layout or copy");

        Config.Message[] messages = [new(new string('x', 27), 42)];
        Config.Message copy = messages[0];
        messages[0].Text = "changed";
        GC.Collect();
        if (!typeof(Config.Message).IsExplicitLayout || copy.Text != new string('x', 27) ||
            messages[0].Text != "changed" || copy.Code != 42 || messages[0].Code != 42 ||
            typeof(Config.Message).GetField("Code").GetCustomAttribute<FieldOffsetAttribute>()?.Value != 8)
            throw new Exception("Incorrect reference or offset in an explicit layout");

        Config.Packet* packets = stackalloc Config.Packet[] { new(3), new(4), new(5) };
        if (sizeof(Config.Packet) != 16 || sizeof(Config.Packed) != 5 ||
            Marshal.OffsetOf<Config.Packed>("Code").ToInt32() != 1 ||
            !typeof(Config.Packet).IsExplicitLayout || Marshal.OffsetOf<Config.Packet>("Alias").ToInt32() != 8 ||
            Config.Geometry.update(packets) != 11 || packets[1].Code != 8 || packets[1].Alias != 8 ||
            packets[0].Code != 7 || packets[2].Tag != 5 || packets[2].Code != 7)
            throw new Exception("Incorrect struct field layout, overlap or pointer stride");

        Config.Point original = new(3, 4);
        Config.Point shifted = Config.Geometry.shifted(original, 10);
        if (original.Sum != 7 || shifted.Sum != 17) throw new Exception("Struct argument was not copied");
        shifted.First = 6;
        Config.Segment line = new(original, shifted);
        line.Offset(2);
        if (line.Start.Sum != 9 || line.End.Sum != 12 || shifted.Sum != 10)
            throw new Exception("Incorrect nested struct mutation");
        Config.IPoint boxed = original;
        boxed.Add(5);
        if (boxed.Sum != 12 || original.Sum != 7) throw new Exception("Incorrect boxed interface mutation");
        MethodInfo separate = typeof(Config.Geometry).GetMethod("separate");
        if (Config.Geometry.separate(original) != 1407 ||
            IlInstructions.Read(separate.GetMethodBody().GetILAsByteArray()).Count(i => i.Code == OpCodes.Box) != 2)
            throw new Exception("Expected two independent boxes and one shared interface reference");
        Config.Point[] points = [original];
        if (Config.Geometry.adjust(points) != 12 || points[0].X != 8)
            throw new Exception("Incorrect struct array mutation");
        Config.Point* pair = stackalloc Config.Point[] { original, shifted };
        if (Config.Geometry.sample(pair) != 11 || pair[0].X != 3 || pair[1].X != 7 ||
            !typeof(Config.Point).IsLayoutSequential || sizeof(Config.Segment) != 16 ||
            typeof(Config.Geometry).GetMethod("sample").GetParameters()[0].ParameterType != typeof(Config.Point*))
            throw new Exception("Incorrect published struct layout or pointer access");
        MethodInfo add = typeof(Config.Point).GetMethod("Add");
        OpCode[] addBody = IlInstructions.Read(add.GetMethodBody().GetILAsByteArray()).Select(i => i.Code).ToArray();
        if (!addBody.Contains(OpCodes.Stfld) || addBody.Contains(OpCodes.Box))
            throw new Exception("Expected a direct struct field write");

        int* numbers = stackalloc int[] { 10, 20, 30 };
        if (Config.Pointers.next(numbers + 1, -1) != numbers || numbers[0] != 11 ||
            Config.Pointers.previous(numbers + 2, 1) != numbers + 1 || numbers[1] != 27 || numbers[2] != 30)
            throw new Exception("Incorrect pointer offset or mutation");
        Config.IAdvance advance = new Config.Advance();
        if (advance.Step(numbers) != numbers + 1 || numbers[1] != 29)
            throw new Exception("Incorrect virtual pointer call");
        byte* bytes = stackalloc byte[] { 1, 2, 3, 4 };
        Config.Pointers.fill(bytes + 1, 2, 255);
        if (bytes[0] != 1 || bytes[1] != 255 || bytes[2] != 255 || bytes[3] != 4)
            throw new Exception("Incorrect byte pointer writes");

        uint* bits = stackalloc uint[] { 1, uint.MaxValue };
        char* units = stackalloc char[] { 'A', 'x' };
        float* single = stackalloc float[] { 1.25f, 0 };
        bool* flags = stackalloc bool[] { true, true };
        double* values = stackalloc double[] { 0.75, 0 };
        Config.Pointers.widths(bits, units, single, flags, values);
        if (bits[1] != 0 || units[1] != 'B' || single[1] != 1.5f || flags[1] || values[1] != 1.5)
            throw new Exception("Incorrect pointer element size");

        nuint* native = stackalloc nuint[] { nuint.MaxValue, 0 };
        Config.Pointers.native(native);
        if (native[1] != (nuint)nint.MaxValue) throw new Exception("Incorrect native pointer access");

        long* signed = stackalloc long[] { long.MinValue, 0 };
        ulong* high = stackalloc ulong[] { ulong.MaxValue, 0 };
        Config.Pointers.wide(signed, high);
        if (signed[1] != long.MaxValue || high[1] != long.MaxValue)
            throw new Exception("Incorrect 64-bit pointer access");

        MethodInfo next = typeof(Config.Pointers).GetMethod("next");
        OpCode[] instructions = IlInstructions.Read(next.GetMethodBody().GetILAsByteArray()).Select(i => i.Code).ToArray();
        if (next.ReturnType != typeof(int*) || next.GetParameters()[0].ParameterType != typeof(int*) ||
            !instructions.Contains(OpCodes.Ldind_I4) || !instructions.Contains(OpCodes.Stind_I4) ||
            instructions.Contains(OpCodes.Box) || instructions.Contains(OpCodes.Newobj))
            throw new Exception("Expected direct CLR pointer access");
    }
}
