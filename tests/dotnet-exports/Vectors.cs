using System;
using System.Linq;
using System.Reflection.Emit;

namespace Example;

public enum HighBit : uint { Set = 0x80000000 }

public interface IAccumulator
{
    int Total { get; set; }
    void Add(int amount);
}

public struct Accumulator : IAccumulator
{
    public int Sum;
    int IAccumulator.Total { get => Sum; set => Sum = value; }
    void IAccumulator.Add(int amount) => Sum += amount;
}

public interface IReader
{
    int Count(string label);
}

public class BaseReader : IReader
{
    int IReader.Count(string label) => label.Length;
}

public sealed class VectorReader : BaseReader
{
    public int Count(Meter[] meters) => meters.Length;
}

public class Parent
{
    public int Count;
    public Parent(int initial) => Count = initial;
    public Parent(double initial) => Count = (int)initial + 100;
    public Parent(string text) => Count = text.Length + 10;
    public virtual int Value() => Count;
    public int Read() => Value();
}

public class FixedParent() : Parent(0)
{
    public sealed override int Value() => Count;
}

public class Values(string label, params int[] items)
{
    public readonly int[] Items = items;
    public readonly string Label = label;
    public int Tag { get; init; }
}

public class Series
{
    public readonly string Kind;
    public Series(params int[] items) => Kind = "int";
    public Series(params double[] items) => Kind = "double";
}

public class Choices<T>
{
    public virtual T Choose(T item) => item;
    public virtual int Choose(int item) => item;
}

public abstract class BaseBox<T>(T item) : IBox<T>
{
    public T Value { get; set; } = item;
    public T Code { get; init; }
    public abstract T Read();
}

public interface IIdentify
{
    int Identify();
}

public class Mixed
{
    public readonly int Code;
    public Mixed(string name) => Code = name.Length;
    protected Mixed(int code) => Code = code;
    protected Mixed() => Code = 99;
}

public abstract class Host : IIdentify
{
    protected int Identify() => 1;
    int IIdentify.Identify() => 2;
    protected int count;
    public int Score { get; protected set; }
    protected abstract int Transform(int input);
    protected int Offset(int value) => value + 1;
    protected int Select(int value) => value + 2;
    public int Select(double value) => (int)value + 100;
    public int Run(int input) => Transform(input);
}

public abstract class Source
{
    protected Source(int count) => Count = count;
    public int Count;
    public abstract int Value { get; set; }
    public abstract int Read();
    public int Run() => Read() + Value;
}

public abstract class Intermediate : Source
{
    protected Intermediate(int count) : base(count) { }
    public override int Read() => Count;
}

public static class Vectors
{
    delegate ref MeterValue Slot(Device device);
    delegate ref readonly MeterValue ViewSlot(Device device);
    delegate MeterValue Step(MeterValue input, ref MeterValue output);
    delegate int ReadMeter(in MeterValue input);
    delegate int Observe<T>(in T input, ref T alias);

    static void CheckReadonlyReceivers(Type api)
    {
        Observe<MeterValue> observe = api.GetMethod("observe").CreateDelegate<Observe<MeterValue>>();
        Observe<MeterValue> copy = api.GetMethod("observeCopy").CreateDelegate<Observe<MeterValue>>();
        Observe<Reading> nested = api.GetMethod("observeNested").CreateDelegate<Observe<Reading>>();
        Observe<Money> money = api.GetMethod("observeMoney").CreateDelegate<Observe<Money>>();
        Func<Device, int> view = api.GetMethod("observeView").CreateDelegate<Func<Device, int>>();
        MeterValue first = new(20);
        MeterValue second = first;
        MeterValue control = first;
        Reading reading = new() { Meter = first };
        Device device = new() { Current = reading };
        Money original = new(20);
        if (observe(in first, ref first) != Reference(in control, ref control) || first.Value != 21 ||
            copy(in second, ref second) != 20 || second.Value != 21 ||
            nested(in reading, ref reading) != 21 || reading.Meter.Value != 21 ||
            view(device) != 21 || device.Reads != 2 || money(in original, ref original) != 52)
            throw new Exception("Incorrect readonly receiver or argument evaluation order");
        if (IlInstructions.Read(observe.Method.GetMethodBody().GetILAsByteArray()).Any(i => i.Code == OpCodes.Ldobj) ||
            !IlInstructions.Read(copy.Method.GetMethodBody().GetILAsByteArray()).Any(i => i.Code == OpCodes.Ldobj))
            throw new Exception("Only the mutable member requires a defensive copy");

        static int Reference(in MeterValue input, ref MeterValue alias) => input.Observe(alias.Increment());
    }

    static void CheckBoxes(Type api)
    {
        Signal.Check(api.Assembly.GetType("Config.Signals", true));
        Type boxes = api.Assembly.GetType("Config.Boxes", true);
        Func<string, Parent> makeChild = boxes.GetMethod("makeChild").CreateDelegate<Func<string, Parent>>();
        Parent child = makeChild("test");
        Func<int, Contracts.Container<int>> counted = boxes.GetMethod("counted").CreateDelegate<Func<int, Contracts.Container<int>>>();
        Contracts.Container<int> counter = counted(9);
        if (counter.Get() != 10 || counter.Get(0) != 10 || counter.GetType().BaseType.BaseType != typeof(Contracts.Container<int>))
            throw new Exception("Incorrect generic base dispatch");
        Type alias = api.Assembly.GetType("Config.Alias", true);
        if (alias.GetConstructors().Length != 1 || alias.GetConstructor([typeof(string)]) == null ||
            alias.GetConstructor(System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance,
                null, [typeof(int)], null)?.IsFamily != true)
            throw new Exception("Incorrect visibility for mixed constructor overloads");
        Type workerType = api.Assembly.GetType("Config.Worker", true);
        Host worker = (Host)Activator.CreateInstance(workerType);
        System.Reflection.MethodInfo transform = workerType.GetMethod("Transform",
            System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        if (transform == null || !transform.IsFamily || transform.GetBaseDefinition().DeclaringType != typeof(Host) ||
            worker.Run(3) != 6 || worker.Score != 3 || ((IIdentify)worker).Identify() != 2)
            throw new Exception("Incorrect protected override");
        int[] items = [5, 7];
        foreach (string name in new[] { "ListBase", "ListChild" })
        {
            Type list = api.Assembly.GetType("Config." + name, true);
            System.Reflection.ConstructorInfo constructor = list.GetConstructor([typeof(string), typeof(int[])]);
            if (constructor == null || !constructor.GetParameters()[1].IsDefined(typeof(ParamArrayAttribute), false))
                throw new Exception("Missing params metadata on " + name);
            Values values = (Values)constructor.Invoke(["test", items]);
            if (!ReferenceEquals(values.Items, items) || values.Label != "test")
                throw new Exception("Forwarded params must preserve array identity");
        }
        Type marker = typeof(System.Diagnostics.CodeAnalysis.SetsRequiredMembersAttribute);
        foreach (string name in new[] { "Unnamed", "Inherited", "Named", "NamedChild" })
        {
            Type type = api.Assembly.GetType("Config." + name, true);
            bool setsName = name is "Named" or "NamedChild";
            if (type.GetConstructors().Length != 1 || type.GetConstructors()[0].IsDefined(marker, false) != setsName)
                throw new Exception("Incorrect required member metadata on " + name);
        }
        Func<string> initialized = boxes.GetMethod("initialized").CreateDelegate<Func<string>>();
        if (initialized() != "fivenext" || NamedItem.Trace != 233)
            throw new Exception("Incorrect base initializer order or count");
        Type resultType = api.Assembly.GetType("Config.Result", true);
        BaseBox<int> result = (BaseBox<int>)resultType.GetConstructor([typeof(int)]).Invoke([17]);
        if (result.Read() != 18 || result.Code != 16 || ((IBox<int>)result).Value != 17)
            throw new Exception("Incorrect generic abstract implementation");
        Type fixedType = api.Assembly.GetType("Config.Fixed", true);
        object flipped = fixedType.GetConstructor([typeof(int), typeof(string)]).Invoke([12, "data"]);
        if ((int)fixedType.GetMethod("Read").Invoke(flipped, null) != 12 || (string)fixedType.GetField("Right").GetValue(flipped) != "data")
            throw new Exception("Reordered generic base arguments");
        Type forwarded = api.Assembly.GetType("Config.Forwarded", true);
        foreach ((Type type, object input, int expected) in new (Type, object, int)[]
            { (typeof(int), 7, 7), (typeof(double), 7.5, 107), (typeof(string), "test", 14) })
        {
            Parent instance = (Parent)forwarded.GetConstructor([type]).Invoke([input]);
            if (instance.Count != expected || instance.Value() != expected + 1)
                throw new Exception("Incorrect forwarded constructor or initializer order");
        }
        Func<int, Source> makeSource = boxes.GetMethod("makeSource").CreateDelegate<Func<int, Source>>();
        Source dataSource = makeSource(7);
        if (dataSource.Run() != 21) throw new Exception("Missing inherited abstract implementation");
        dataSource.Value = 4;
        if (dataSource.Run() != 15 || dataSource.Count != 7)
            throw new Exception("Missing abstract property setter");
        if (child.Count != 14 || child.Value() != 16 || child.Read() != 16 ||
            child.GetType().GetMethod("Value").GetBaseDefinition().DeclaringType != typeof(Parent))
            throw new Exception("Incorrect imported base constructor or override");
        Func<int, IBox<int>> makeView = boxes.GetMethod("makeView").CreateDelegate<Func<int, IBox<int>>>();
        IBox<int> exported = makeView(5);
        if (exported.Value != 6 || exported.GetType().FullName != "Config.IntBox")
            throw new Exception("Incorrect imported interface implementation");
        exported.Value = 12;
        if (exported.Value != 12) throw new Exception("Incorrect interface setter");
        Func<int, Box<int>> wrap = boxes.GetMethod("wrap").CreateDelegate<Func<int, Box<int>>>();
        Func<Box<double>, string> replace = boxes.GetMethod("replace").CreateDelegate<Func<Box<double>, string>>();
        Func<Box<int>, Box<Box<int>>> nested = boxes.GetMethod("nested").CreateDelegate<Func<Box<int>, Box<Box<int>>>>();
        Func<int, Pair<int, string>> pair = boxes.GetMethod("pair").CreateDelegate<Func<int, Pair<int, string>>>();
        Action<Box<MeterValue>> change = boxes.GetMethod("change").CreateDelegate<Action<Box<MeterValue>>>();
        Func<BookShelf, Contracts.Container<Box<string>>> asBase = boxes.GetMethod("asBase")
            .CreateDelegate<Func<BookShelf, Contracts.Container<Box<string>>>>();
        Func<ValueBox, int> project = boxes.GetMethod("project").MakeGenericMethod(typeof(ValueBox))
            .CreateDelegate<Func<ValueBox, int>>();
        Func<Square, int> draw = boxes.GetMethod("draw").MakeGenericMethod(typeof(Square))
            .CreateDelegate<Func<Square, int>>();
        if (project(new(8)) != 8 || draw(new(4)) != 16)
            throw new Exception("Lost type constraints of a constructed local");
        Func<Box<int>, IBox<int>> asView = boxes.GetMethod("asView").CreateDelegate<Func<Box<int>, IBox<int>>>();
        Func<IProducer<Unit>, IProducer<Contracts.Shape>> widen = boxes.GetMethod("widen")
            .CreateDelegate<Func<IProducer<Unit>, IProducer<Contracts.Shape>>>();
        Func<ISink<Contracts.Shape>, ISink<Unit>> narrow = boxes.GetMethod("narrow")
            .CreateDelegate<Func<ISink<Contracts.Shape>, ISink<Unit>>>();
        Producer<Unit> source = new(new Unit());
        Sink<Contracts.Shape> sink = new();
        narrow(sink).Accept(source.Produce());
        if (!ReferenceEquals(widen(source), source) || !ReferenceEquals(sink.Last, widen(source).Produce()))
            throw new Exception("Generic variance changed the producer or its result");
        System.Reflection.MethodInfo increment = boxes.GetMethod("increment");
        Func<ValueBox, int> incrementCopy = increment.MakeGenericMethod(typeof(ValueBox)).CreateDelegate<Func<ValueBox, int>>();
        ValueBox value = new(14);
        Func<Box<string>, string> read = boxes.GetMethod("read").MakeGenericMethod(typeof(Box<string>), typeof(string))
            .CreateDelegate<Func<Box<string>, string>>();
        if (increment.GetGenericArguments()[0].GetGenericParameterConstraints().Single() != typeof(IBox<int>) ||
            incrementCopy(value) != 15 || value.Value != 14 || read(new("hi")) != "hi")
            throw new Exception("Incorrect constructed interface constraint");
        Box<int> box = new(40);
        if (!ReferenceEquals(asView(box), box) || box.Value != 41)
            throw new Exception("Generic interface conversion lost identity or mutation");
        BookShelf shelf = new();
        Contracts.Container<Box<string>> parent = asBase(shelf);
        if (parent != shelf || parent.Get().Value != "updated!")
            throw new Exception("Generic base conversion lost identity or virtual dispatch");
        Box<int> wrapped = wrap(8);
        Box<double> fractional = new(0);
        Box<MeterValue> meter = new(new(4));
        change(meter);
        if (wrapped.Value != 9 || wrapped.Field != 9 || nested(wrapped).Value != wrapped || wrapped.Value != 10 ||
            replace(fractional) != "updated" || fractional.Value != 1.25 || meter.Field.Value != 5 || meter.Value.Value != 4 ||
            pair(7) is not { First: 8, Second: "two" })
            throw new Exception("Incorrect generic class or struct call");
    }

    static void CheckStructs(Type api)
    {
        System.Reflection.MethodInfo accumulate = api.GetMethod("accumulate");
        Func<Accumulator, int, int> updateSum = accumulate.CreateDelegate<Func<Accumulator, int, int>>();
        OpCode[] interfaceCalls = IlInstructions.Read(accumulate.GetMethodBody().GetILAsByteArray())
            .Select(instruction => instruction.Code).ToArray();
        if (updateSum(new() { Sum = 3 }, 4) != 9 || interfaceCalls.Count(code => code == OpCodes.Constrained) != 3 ||
            interfaceCalls.Contains(OpCodes.Box))
            throw new Exception("Struct interface calls lost the receiver");
        System.Reflection.MethodInfo method = api.GetMethod("step");
        Func<Money, Money, Money> sum = api.GetMethod("combine").CreateDelegate<Func<Money, Money, Money>>();
        Func<Money, Money, Money> checkedSum = api.GetMethod("checkedSum").CreateDelegate<Func<Money, Money, Money>>();
        Func<bool> convert = api.GetMethod("convert").CreateDelegate<Func<bool>>();
        Func<int, int> add = api.GetMethod("implicit").CreateDelegate<Func<int, int>>();
        Func<int> order = api.GetMethod("order").CreateDelegate<Func<int>>();
        if (add(39) != 42 || order() != 1242 || Receipt.Order != 1234)
            throw new Exception("Incorrect implicit operator or argument evaluation order");
        Func<int> overloads = api.GetMethod("overloads").CreateDelegate<Func<int>>();
        Type copy = api.Assembly.GetType("Config.CopyBill", true);
        if (copy.GetConstructor([typeof(Receipt)]) == null || copy.GetConstructor([typeof(string)]) == null ||
            copy.GetConstructor([typeof(int)]) != null || overloads() != 11 || Receipt.Order != 2345)
            throw new Exception("Incorrect conversion through an overload or a forwarded constructor");
        byte[] addBody = add.Method.GetMethodBody().GetILAsByteArray();
        if (IlInstructions.Read(addBody).Where(i => i.Code == OpCodes.Call)
            .Count(i => add.Method.Module.ResolveMethod(BitConverter.ToInt32(addBody, i.Operand)).Name == "op_Implicit") != 3)
            throw new Exception("Expected one implicit call per converted argument");
        if (!convert() || sum(int.MaxValue, 1).Cents != int.MinValue || checkedSum(2, 3).Cents != 5)
            throw new Exception("Incorrect operator or conversion");
        try
        {
            checkedSum(int.MaxValue, 1);
            throw new Exception("Expected checked operator overflow");
        }
        catch (OverflowException) { }
        byte[] conversion = convert.Method.GetMethodBody().GetILAsByteArray();
        Type[] results = IlInstructions.Read(conversion).Where(i => i.Code == OpCodes.Call)
            .Select(i => convert.Method.Module.ResolveMethod(BitConverter.ToInt32(conversion, i.Operand)))
            .OfType<System.Reflection.MethodInfo>().Where(m => m.Name == "op_Explicit").Select(m => m.ReturnType).ToArray();
        if (!results.SequenceEqual(new Type[] { typeof(int), typeof(uint), typeof(Contracts.Amount), typeof(Amount) }))
            throw new Exception("Conversion alias did not call the original CLR operator");
        Step step = method.CreateDelegate<Step>();
        ReadMeter read = api.GetMethod("readOnly").CreateDelegate<ReadMeter>();
        Func<int, int> constructed = api.GetMethod("constructed").CreateDelegate<Func<int, int>>();
        Func<int> defaults = api.GetMethod("defaults").CreateDelegate<Func<int>>();
        if (defaults() != 18 || !IlInstructions.Read(defaults.Method.GetMethodBody().GetILAsByteArray()).Any(i => i.Code == OpCodes.Initobj))
            throw new Exception("Expected explicit and implicit struct constructors");
        Func<Reading[], Device, int> nested = api.GetMethod("nested").CreateDelegate<Func<Reading[], Device, int>>();
        Reading[] items = [new() { Meter = new(7) }];
        Device device = new();
        Func<Device, int> access = api.GetMethod("access").CreateDelegate<Func<Device, int>>();
        if (access(device) != 3 || device.Reads != 4 || device.Current.Meter.Value != 2 || device.Current.Meter.Count != 2)
            throw new Exception("Struct ref results must preserve aliases and copy readonly receivers");
        Slot slot = api.GetMethod("slot").CreateDelegate<Slot>();
        ViewSlot view = api.GetMethod("viewSlot").CreateDelegate<ViewSlot>();
        ref readonly MeterValue live = ref view(device);
        slot(device).Count = 19;
        if (live.Count != 19 || device.Reads != 6) throw new Exception("Returned struct references lost their alias");
        Device.Shared = new(0);
        if (nested(items, device) != 1 || items[0].Meter.Value != 8 || items[0].Meter.Count != 10 ||
            device.Current.Meter.Value != 6 || Device.Shared.Count != 1 || device.Original.Value != 11)
            throw new Exception("Incorrect mutation of a struct element or field");
        OpCode[] addresses = IlInstructions.Read(nested.Method.GetMethodBody().GetILAsByteArray()).Select(i => i.Code).ToArray();
        if (!addresses.Contains(OpCodes.Ldelema) || !addresses.Contains(OpCodes.Ldflda) || !addresses.Contains(OpCodes.Ldsflda))
            throw new Exception("Expected direct managed addresses");
        Action<MeterValue[]> outOfRange = api.GetMethod("outOfRange").CreateDelegate<Action<MeterValue[]>>();
        Device.Calls = 0;
        try
        {
            outOfRange([new(1)]);
            throw new Exception("Expected a bounds check on the struct receiver");
        }
        catch (IndexOutOfRangeException) when (Device.Calls == 0) { }

        MeterValue input = new(20);
        MeterValue output = new(10);
        if (step(input, ref output).Value != 20 || output.Count != 21 || output.Value != 8 ||
            read(in input) != 21 || input.Value != 20 || constructed(10) != 18)
            throw new Exception("Incorrect struct mutation or copy");
        OpCode[] instructions = IlInstructions.Read(method.GetMethodBody().GetILAsByteArray()).Select(i => i.Code).ToArray();
        if (!instructions.Contains(OpCodes.Stfld) || !instructions.Contains(OpCodes.Call) ||
            instructions.Contains(OpCodes.Box) || instructions.Contains(OpCodes.Callvirt))
            throw new Exception("Expected unboxed struct receiver");
    }

    delegate T AdvanceRef<T>(ref T value);
    delegate double ReadIn<T>(in T value);
    public static Access[] Permissions() => [Access.Read];
    public static int Combine(params Access[] flags) => (int)(flags[0] | flags[1]);
    public static int Change(params int[] values) => ++values[0];
    public static int Total(params byte[] values) => values.Sum(value => (int)value);
    public static int SelectWidth(params byte[] values) => 8;
    public static int SelectWidth(params int[] values) => 32;
    public static int SelectWidth(double[] values) => 64;
    public static int Rows(params int[][] rows) => ++rows[0][0] + rows[1].Length;
    public static int ReadAll(params Meter[] meters) => meters.Sum(meter => meter.Value);
    public static byte[] Bytes() => [255];
    public static sbyte[] Signed() => [-128];
    public static short[] Shorts() => [32767];
    public const uint Maximum = uint.MaxValue;
    public static uint[] Unsigned() => [0u];
    public static string Signedness(int value) => "signed";
    public static string Signedness(uint value) => "unsigned";
    public static HighBit[] HighBits() => [HighBit.Set];
    public static float Fraction { get; set; }
    public static float[] Singles() => [0f];
    public static string Precision(double value) => "double";
    public static string Precision(float value) => "float";
    public static float Sum(params float[] values) => values.Sum();
    public static float Scale(float value = 0.25f) => value * 2;
    public static char[] Units() => ['\uffff'];
    public static string Kind(ushort value) => "ushort";
    public static string Kind(char value) => "char";
    public static int Code(char value = '\udfff') => value;
    public static ushort[] Words() => [0];
    public static T TopLeft<T>(T[,] items) => items[0, 0];
    public static T[] FirstRow<T>(T[][] rows) => rows[0];
    public static T[] Collect<T>(params T[] items) => items;
    public static int[] Numbers() => [1, 2, 3];
    public static int[][] Grid() => [[1], [2, 3]];
    public static int[,] Matrix() => new int[,] { { 1, 2, 3 }, { 4, 5, 6 } };
    public static int ReadMatrix(int[,] matrix) => matrix[1, 0];
    public static int[][,] Matrices() => [Matrix()];
    public static int[,][] Cells() => new int[,][] { { new[] { 10 }, new[] { 20, 30 } } };
    public static double[] Fractions() => [1.25, 2.5];
    public static string[] Labels() => ["one", "two"];
    public static bool[] Flags() => [false, true];
    public static string Kind(int[] numbers) => "int";
    public static string Kind(double[] numbers) => "double";
    public static bool Same(int[] first, int[] second) => ReferenceEquals(first, second);
    public static DerivedMeter[] Meters() => [new DerivedMeter { Value = 12 }];
    public static Meter[][] MeterRows() => [Meters()];
    public static Meter[,] MeterGrid() => new Meter[,] { { new Meter { Value = 5 } } };
    public static int Read(Meter[] meters) => meters[0].Value;

    public static void CheckCovariance(string path)
    {
        Type api = System.Reflection.Assembly.LoadFrom(path).GetType("Config.Meters", true);
        CheckStructs(api);
        CheckReadonlyReceivers(api);
        SpanTests.Check(api.Assembly);
        ExceptionTests.Check(api.Assembly);
        ResourceTests.Check(api.Assembly);
        AttributeTests.Check(api.Assembly);
        CheckBoxes(api);
        System.Reflection.MethodInfo forward = api.GetMethod("forward");
        Type[] parameters = forward.GetGenericArguments();
        if (parameters[0].GetGenericParameterConstraints().Length != 0 ||
            !parameters[1].GetGenericParameterConstraints().SequenceEqual(new[] { typeof(Meter), typeof(Contracts.IValue) }))
            throw new Exception("Incorrect generic constraints");
        Func<string, DerivedMeter, DerivedMeter> relay = forward.MakeGenericMethod(typeof(string), typeof(DerivedMeter))
            .CreateDelegate<Func<string, DerivedMeter, DerivedMeter>>();
        DerivedMeter input = new();
        if (relay("test", input) != input) throw new Exception("Constrained forwarding lost identity");
        try
        {
            forward.MakeGenericMethod(typeof(string), typeof(Similar));
            throw new Exception("CLR accepted an unrelated type");
        }
        catch (ArgumentException) { }
        Func<DerivedMeter, Meter> update = api.GetMethod("update").MakeGenericMethod(typeof(DerivedMeter))
            .CreateDelegate<Func<DerivedMeter, Meter>>();
        Func<DerivedMeter, double> readInterface = api.GetMethod("readInterface").MakeGenericMethod(typeof(DerivedMeter))
            .CreateDelegate<Func<DerivedMeter, double>>();
        Func<Square, double> area = api.GetMethod("area").MakeGenericMethod(typeof(Square)).CreateDelegate<Func<Square, double>>();
        if (update(input) != input || input.Count != 3 || input.Value != 1 || readInterface(input) != 2 ||
            area(new Square(3)) != 9)
            throw new Exception("Generic member access lost the receiver or dispatched incorrectly");
        Func<Cell, Cell> bump = api.GetMethod("bump").MakeGenericMethod(typeof(Cell)).CreateDelegate<Func<Cell, Cell>>();
        if (bump(new Cell { Value = 8 }).Value != 9)
            throw new Exception("Lost a mutable struct indexer update");
        System.Reflection.MethodInfo advance = api.GetMethod("advance");
        Func<MeterValue, MeterValue, MeterValue> advanceValue = advance.MakeGenericMethod(typeof(MeterValue))
            .CreateDelegate<Func<MeterValue, MeterValue, MeterValue>>();
        Func<Meter, Meter, Meter> advanceReference = advance.MakeGenericMethod(typeof(Meter))
            .CreateDelegate<Func<Meter, Meter, Meter>>();
        Func<MeterValue, MeterValue> snapshot = api.GetMethod("snapshot").MakeGenericMethod(typeof(MeterValue))
            .CreateDelegate<Func<MeterValue, MeterValue>>();
        MeterValue original = new() { Value = 8 };
        foreach (string method in new string[] { "advance", "advanceRef", "readIn" })
        {
            byte[] body = api.GetMethod(method).GetMethodBody().GetILAsByteArray();
            OpCode[] codes = IlInstructions.Read(body).Select(instruction => instruction.Code).ToArray();
            if (codes.Contains(OpCodes.Ldnull) || !codes.Contains(OpCodes.Constrained))
                throw new Exception($"Expected typed receiver storage and constrained calls in {method}");
        }
        AdvanceRef<MeterValue> advanceRef = api.GetMethod("advanceRef").MakeGenericMethod(typeof(MeterValue))
            .CreateDelegate<AdvanceRef<MeterValue>>();
        ReadIn<MeterValue> readIn = api.GetMethod("readIn").MakeGenericMethod(typeof(MeterValue))
            .CreateDelegate<ReadIn<MeterValue>>();
        MeterValue writable = original;
        if (advanceRef(ref writable).Value != 10 || writable.Value != 10 || readIn(in writable) != 11 || writable.Value != 10)
            throw new Exception("Constrained ref and in receivers require different storage");
        Meter left = new();
        Meter right = new();
        if (advanceValue(original, original).Value != 10 || original.Value != 8 || snapshot(original).Value != 8 ||
            advanceReference(left, right) != left || left.Value != 1 || right.Value != 100)
            throw new Exception("Constrained call changed value or receiver identity");
        System.Reflection.MethodInfo rebind = api.GetMethod("rebind");
        System.Reflection.MethodInfo copyUpdate = api.GetMethod("copyAndUpdate");
        Func<MeterValue, MeterValue, MeterValue> rebindStruct = rebind.MakeGenericMethod(typeof(MeterValue))
            .CreateDelegate<Func<MeterValue, MeterValue, MeterValue>>();
        Func<MeterValue, MeterValue, MeterValue> copyStruct = copyUpdate.MakeGenericMethod(typeof(MeterValue))
            .CreateDelegate<Func<MeterValue, MeterValue, MeterValue>>();
        Func<Meter, Meter, Meter> rebindClass = rebind.MakeGenericMethod(typeof(Meter))
            .CreateDelegate<Func<Meter, Meter, Meter>>();
        Func<Meter, Meter, Meter> copyClass = copyUpdate.MakeGenericMethod(typeof(Meter))
            .CreateDelegate<Func<Meter, Meter, Meter>>();
        if (rebindStruct(original, default).Value != 3 || copyStruct(original, default).Value != 10 ||
            rebindClass(left, right) != right || left.Value != 3 || copyClass(left, right) != right ||
            left.Value != 5 || right.Value != 100)
            throw new Exception("Argument reassignment changed the wrong receiver");
        Func<Wide, WideMask[], Wide> wide = api.GetMethod("wideEnum").CreateDelegate<Func<Wide, WideMask[], Wide>>();
        WideMask[] masks = [WideMask.High];
        if (wide(Wide.Precise, masks) != Wide.Precise || masks[0] != WideMask.All || wide(Wide.Zero, masks) != Wide.Min)
            throw new Exception("Incorrect wide enum identity, comparison or constant");
        Func<HighBit, HighBit> highBit = api.GetMethod("highBit").CreateDelegate<Func<HighBit, HighBit>>();
        if (highBit((HighBit)uint.MaxValue) != (HighBit)uint.MaxValue || highBit(0) != HighBit.Set)
            throw new Exception("UInt32 enum was compared as a signed value");
        Func<Access[], Access, Access> swap = api.GetMethod("swapAccess").CreateDelegate<Func<Access[], Access, Access>>();
        Access[] permissions = Permissions();
        if (swap(permissions, Access.All) != Access.Read || permissions[0] != Access.All)
            throw new Exception("Enum vector identity lost");
        Func<Small[], Signed[,], Signed> copy = api.GetMethod("copyEnum").CreateDelegate<Func<Small[], Signed[,], Signed>>();
        Small[] small = [Small.Zero];
        Signed[,] grid = new Signed[1, 1];
        if (copy(small, grid) != Example.Signed.Min || small[0] != Small.Max || grid[0, 0] != Example.Signed.Min)
            throw new Exception("Enum array conversion failed");
        Func<Meter[], Meter, Meter> replace = api.GetMethod("replace").CreateDelegate<Func<Meter[], Meter, Meter>>();
        Func<DerivedMeter[], Meter[]> widen = api.GetMethod("widen").CreateDelegate<Func<DerivedMeter[], Meter[]>>();
        DerivedMeter[] items = Meters();
        Action<DerivedMeter[][], Meter[]> put = api.GetMethod("putRow").CreateDelegate<Action<DerivedMeter[][], Meter[]>>();
        DerivedMeter[][] rows = [Meters()];
        put(rows, items);
        try { put(rows, [new Meter()]); throw new Exception("Invalid row replacement succeeded"); }
        catch (ArrayTypeMismatchException) { }
        if (rows[0] != items) throw new Exception("Row identity lost");
        Action<DerivedMeter[,][], Meter[]> putCell = api.GetMethod("putCell").CreateDelegate<Action<DerivedMeter[,][], Meter[]>>();
        DerivedMeter[,][] cells = new DerivedMeter[1, 1][];
        putCell(cells, items);
        try { putCell(cells, [new Meter()]); throw new Exception("Invalid cell replacement succeeded"); }
        catch (ArrayTypeMismatchException) { }
        if (cells[0, 0] != items) throw new Exception("Cell identity lost");
        putCell(cells, null);
        if (cells[0, 0] != null) throw new Exception("Null store failed");
        try { putCell(new DerivedMeter[0, 1][], [new Meter()]); throw new Exception("Invalid index accepted"); }
        catch (IndexOutOfRangeException) { }
        Action<Meter[,,][], Meter[]> put3D = api.GetMethod("put3D").CreateDelegate<Action<Meter[,,][], Meter[]>>();
        Action<Meter[,,,][], Meter[]> put4D = api.GetMethod("put4D").CreateDelegate<Action<Meter[,,,][], Meter[]>>();
        DerivedMeter[,,][] cube = new DerivedMeter[1, 2, 1][];
        DerivedMeter[,,,][] block = new DerivedMeter[2, 1, 1, 1][];
        put3D(cube, items);
        put4D(block, items);
        try { put3D(cube, [new Meter()]); throw new Exception("Invalid 3D store"); }
        catch (ArrayTypeMismatchException) { }
        try { put4D(block, [new Meter()]); throw new Exception("Invalid 4D store"); }
        catch (ArrayTypeMismatchException) { }
        if (cube[0, 1, 0] != items || block[1, 0, 0, 0] != items) throw new Exception("Incorrect array coordinates");
        DerivedMeter first = items[0];
        DerivedMeter next = new();
        if (!ReferenceEquals(widen(items), items) || replace(items, next) != first || items[0] != next)
            throw new Exception("Reference vector identity lost");
        try { replace(items, new Meter()); throw new Exception("Invalid array store succeeded"); }
        catch (ArrayTypeMismatchException) { }
        if (items[0] != next) throw new Exception("Failed store changed the vector");
    }

    public static void Check()
    {
        byte[] bytes = Bytes();
        sbyte[] signed = Signed();
        short[] shorts = Shorts();
        uint[] unsigned = Unsigned();
        if (Config.Vectors.divideUnsigned(uint.MaxValue, 2) != int.MaxValue ||
            Config.Vectors.unsignedRemainder(unsigned) != uint.MaxValue % 7 || unsigned[0] != uint.MaxValue)
            throw new Exception("Lost unsigned arithmetic or default");
        try { Config.Vectors.divideUnsigned(1, 0); throw new Exception("Expected unsigned division by zero"); }
        catch (DivideByZeroException) { }
        float[] singles = Singles();
        float delta = Config.Vectors.roundSingle(singles, 16777216);
        if (delta != 0 || singles[0] != 16777216 || Config.Vectors.roundSingle(singles) != 2 ||
            singles[0] != 1.125f || typeof(Config.Vectors).GetMethod("roundSingle").ReturnType != typeof(float))
            throw new Exception("Single precision or signature mismatch");
        char[] units = Units();
        char previous = Config.Vectors.codeUnit(units);
        if (previous != '\uffff' || units[0] != '\ud800' ||
            typeof(Config.Vectors).GetMethod("codeUnit").GetParameters()[1].DefaultValue is not '\ud800')
            throw new Exception("Lost a UTF-16 code unit or char default");
        ushort[] words = Words();
        if (Config.Vectors.wrap(bytes, signed, shorts, words) != 0 || bytes[0] != 0 ||
            signed[0] != 127 || shorts[0] != -32768 || words[0] != 65535)
            throw new Exception("Incorrect integer array overflow");
        byte[,] gridBytes = new byte[1, 1];
        if (Config.Vectors.fill(gridBytes, [[-1]]) != 254 || gridBytes[0, 0] != 255)
            throw new Exception("Incorrect nested integer array value");
        int[][,] matrices = Matrices();
        int[,][] cells = Cells();
        int[] original = cells[0, 1];
        if (Config.Vectors.exchange(matrices, cells) != original || cells[0, 1] != cells[0, 0] || matrices[0][1, 2] != 20)
            throw new Exception("Mixed array shape or identity lost");
        int[,] matrix = Matrix();
        if (Config.Vectors.copyLast(matrix) != 4 || matrix[1, 0] != 4)
            throw new Exception("Incorrect rectangular array addressing");
        string[,,] labels3D = new string[1, 1, 2];
        labels3D[0, 0, 0] = "hi";
        if (Config.Vectors.labels(labels3D) != labels3D || labels3D[0, 0, 1] != "hi!")
            throw new Exception("Incorrect three-dimensional array mutation");
        try { Config.Vectors.copyLast(new int[1, 3]); throw new Exception("Missing rectangular bounds check"); }
        catch (IndexOutOfRangeException) { }
        int[][] grid = Grid();
        int[] row = [10];
        int[] selected = Config.Vectors.replaceRow(grid, row);
        if (selected != grid[1] || selected[0] != 6 || grid[0] != row || Config.Vectors.label([[], ["test"]]) != "test")
            throw new Exception("Jagged vector mutation or selection failed");
        int[] values = [1, 2, int.MaxValue];
        if (!ReferenceEquals(values, Config.Vectors.bump(values)) || values is not [2, 3, int.MinValue])
            throw new Exception("Integer vector identity or write failed");
        values[0] = int.MaxValue;
        if (Config.Vectors.increment(values, 0) != int.MinValue || values[0] != int.MinValue)
            throw new Exception("Integer vector update did not wrap");
        try { Config.Vectors.increment(values, values.Length); throw new Exception("Missing CLR bounds check"); }
        catch (IndexOutOfRangeException) { }
        double[] numbers = Fractions();
        bool[] flags = Flags();
        string[] labels = Labels();
        Config.Vectors.assign(numbers, flags, labels);
        if (numbers[0] != 3.75 || !flags[0] || labels[0] != "one!")
            throw new Exception("Array mutation failed");
    }
}
