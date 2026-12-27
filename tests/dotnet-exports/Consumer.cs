using System;
using MyLib;
using Numbers = Lib.Math;

namespace Example
{
    public sealed class Entries : IEntries
    {
        public string Last = "";
        [System.Runtime.CompilerServices.IndexerName("Entry")]
        public string this[string name] => name + "!";
        [System.Runtime.CompilerServices.IndexerName("Entry")]
        public string this[int index] => "entry" + index;
        [System.Runtime.CompilerServices.IndexerName("Entry")]
        public string this[int a, int b] { set => Last = value + (a + b); }
    }

    public struct ReadingTicket : MyLib.IReading, ITicket
    {
        public int Value { get; set; }
        public readonly int Id => 3;
        public readonly int Changes => 0;
    }

    public class ManagedStore<T>(T value) : IStore<T>
    {
        public T Value { get; private set; } = value;
        public T Replace(T item)
        {
            T previous = Value;
            Value = item;
            return previous;
        }
        public U Project<U>(T item, U result) => Equals(item, Value) ? result : throw new ArgumentException();
    }

    public sealed class CounterStore(ICounter value) : ManagedStore<ICounter>(value), INamedStore<ICounter>
    {
        public INamedRead<U> EchoRead<U>(INamedRead<U> source) where U : MyLib.Labels.INamed => source;
        public ICounter Find(string name) => name == "first" ? Value : throw new ArgumentException();
    }

    public sealed class ManagedCounter : MyLib.ICounter
    {
        public string Name => "test";
        public int Value { get; set; }
        public int Add(int amount) => Value += amount;
        public int Add(string label) => Value += label.Length;
        public MyLib.ICounter Self() => this;
        public T Echo<T>(T item) => item;
        public T Keep<T>(T item) where T : MyLib.Labels.INamed => item;
    }
}

public sealed class GlobalContainer
{
    public sealed class Box(int value) { public int Value => value; }
    public int Read(Box box) => box.Value;
}

namespace Contracts
{
    public readonly struct Amount(int value)
    {
        public int Value { get; } = value;
    }

    public class Container<T>(T item)
    {
        public T Item { get; set; } = item;
        public virtual T Get() => Item;
        public T Get(int index) => index == 0 ? Get() : throw new IndexOutOfRangeException();
    }

    public interface IText { string Read(); }
    public interface ICaption : IText { }

    public interface ICells { int this[int key] { get; set; } }
    public interface ITable : ICells { }

    public interface IValue
    {
        int Value { get; set; }
    }

    public interface IMeasurement : IValue
    {
        int Read();
        int Double() => Read() * 2;
    }

    public abstract class Shape
    {
        public int Scale { get; set; } = 2;
        public abstract int Area();
        public int Area(int extra) => Area() + extra;
        public int Scaled() => Area() * Scale;
    }
}

namespace Example
{
    public readonly struct Amount(int value)
    {
        public int Value { get; } = value;
    }

    public class Shelf<T>(T item) : Contracts.Container<Box<T>>(new Box<T>(item))
    {
        public T Read() => Get().Value;
    }

    public sealed class BookShelf() : Shelf<string>("book")
    {
        public string Get(string prefix) => prefix + Read();
        public override Box<string> Get() => new(Item.Value + "!");
    }

    public interface IBox<T>
    {
        T Value { get; set; }
    }

    public struct ValueBox(int value) : IBox<int>
    {
        public int Value { get; set; } = value;
    }

    public sealed class Projection<T, U> where T : IBox<U>
    {
        public U Get(T box) => box.Value;
    }

    public sealed class Drawing<T> where T : Contracts.Shape
    {
        public int Size(T shape) => shape.Area();
    }

    public sealed class Empty<T> { }
    public sealed class Factory<T> where T : new()
    {
        public T Make() => new T();
    }
    public sealed class RefHolder<T>(T item) where T : class
    {
        public T Item { get; } = item;
    }
    public sealed class ValueHolder<T>(T item) where T : struct
    {
        public T Item { get; } = item;
    }

    public interface IProducer<out T> { T Produce(); }
    public interface ISink<in T> { void Accept(T value); }
    public sealed class Producer<T>(T item) : IProducer<T>
    {
        public T Produce() => item;
    }
    public sealed class Sink<T> : ISink<T>
    {
        public T Last { get; private set; }
        public void Accept(T value) => Last = value;
    }
    public sealed class Shapes : IProducer<Unit>, IProducer<Contracts.Shape>
    {
        Unit IProducer<Unit>.Produce() => new();
        Contracts.Shape IProducer<Contracts.Shape>.Produce() => new Square(3);
    }

    public interface IReader<T>
    {
        T Load();
    }

    public interface IFolder<T> : IReader<Box<T>> { }

    public sealed class Folder<T>(T item) : IFolder<T>
    {
        Box<T> IReader<Box<T>>.Load() => new(item);
    }

    public sealed class TwoReaders : IReader<string>, IReader<int>
    {
        string IReader<string>.Load() => "alpha";
        int IReader<int>.Load() => 17;
    }

    public interface IStock
    {
        Box<int> Count { get; }
    }

    public sealed class Stock : IStock
    {
        public int Count => 10;
        Box<int> IStock.Count => new(11);
        public IStock View() => this;
    }

    public static class Inventory
    {
        public static U ValueOf<T, U>(T item) where T : IBox<U> => item.Value;
        public static Box<int>[] Items() => [new(23)];
        public static IBox<int> AsInterface(Box<int> box) => box;
        public static void Replace(ref Box<int> box) => box = new(77);
    }

    public sealed class Box<T>(T value) : IBox<T>
    {
        public T Value { get; set; } = value;
        public T Field = value;
        public Pair<T, U> Wrap<U>(U other) => new(Value, other);
        public U Unwrap<U>(Pair<T, U> pair) => pair.Second;
        public Pair<U, T>[] Reverse<U>(U other) => [new(other, Field)];
        public void Read(out T item) => item = Value;
        public U Replace<U>(T next, U result)
        {
            Value = next;
            return result;
        }
    }

    public struct Pair<T, U>(T first, U second)
    {
        public T First = first;
        public U Second = second;
    }

    public readonly struct Money(int cents)
    {
        public int Cents { get; } = cents;
        public int Observe(int _) => Cents;
        public static int Replace(ref Money alias) { alias = new(52); return 0; }
        public static Money operator +(Money a, Money b) => new(unchecked(a.Cents + b.Cents));
        public static Money operator checked +(Money a, Money b) => new(checked(a.Cents + b.Cents));
        public static implicit operator Money(int value) => new(value);
        public static explicit operator int(Money value) => value.Cents;
        public static explicit operator uint(Money value) => unchecked((uint)value.Cents);
        public static explicit operator checked uint(Money value) => checked((uint)value.Cents);
        public static explicit operator Amount(Money value) => new(value.Cents);
        public static explicit operator Contracts.Amount(Money value) => new(value.Cents * 2);
        public static int op_ExplicitToInt32(Money value) => -1;
    }

    public sealed class SourceUnit
    {
        public static implicit operator TargetUnit(SourceUnit value) => new();
    }

    public sealed class TargetUnit
    {
        public static implicit operator TargetUnit(SourceUnit value) => new();
        public static int Read(TargetUnit input) => 1;
    }

    public class @class(int value)
    {
        public static @class @new(int @in) => new(@in);
        public int @default() => value;
        public int constructor() => value + 1;
        public sealed class @enum { public int Value => 7; }
    }

    public class @class<T> { public T Echo(T item) => item; }
    public sealed class _class() : @class(4) { }

    public static class @return
    {
        public static int @switch(this @class item) => item.@default() + 2;
    }

    public class Invoice
    {
        public Invoice(Receipt receipt) { Total = receipt.Value; }
        public Invoice(string text) { Total = text.Length; }
        public int Total { get; }
    }

    public sealed class Receipt(int value)
    {
        public static int Order;
        public int Value { get; } = value;
        public static int Next(int step) { Order = Order * 10 + step; return step; }
        public static implicit operator Receipt(int step) => new(Next(step + 1));
        public static int Read(Receipt first, Receipt second) => first.Value + second.Value;
        public static int Exact(Receipt value) => -1;
        public static int Exact(int value) => value;
        public static int Ambiguous(Receipt value) => value.Value;
        public static int Ambiguous(Money value) => value.Cents;
        public static int Select(Receipt value) => value.Value;
        public static int Select(string value) => value.Length;
        public static T Tag<T>(Receipt value, T tag) => tag;
        public static int AmountOnly(Amount value) => value.Value;
    }

    public sealed class Signals
    {
        public volatile int Value;
        public static volatile bool Done;
        public int Normal;
        public int Snapshot() => Done ? Value + Normal : -1;
    }

    public static class Initialization
    {
        public static int Calls;
        public static double tick() => System.Threading.Interlocked.Increment(ref Calls);
    }

    public sealed class Narrow
    {
        public byte Value { get; set; }
        public const ushort Maximum = ushort.MaxValue;
        public static short Sum(sbyte first, ushort second = 32768) => unchecked((short)(first + second));
        public static int Ambiguous(byte value) => value + 10;
        public static int Ambiguous(short value) => value + 20;
    }

    public class NumericBase
    {
        public string Which(int value) => "int";
        public string Inspect(int value) => "base";
    }

    public sealed class PartialIndex
    {
        private int stored;
        public int this[int key] => 19;
        public int this[double key] { get => stored; set => stored = value; }
    }

    public sealed class MixedIndex
    {
        private string text = "first";
        private bool flag;
        public string this[int key] { get => text; set => text = value; }
        public bool this[double key] { get => flag; set => flag = value; }
    }

    public sealed class Numeric : NumericBase
    {
        private int integral;
        private int floating;
        public Numeric(int value) { integral = value; }
        public Numeric(double value) { floating = (int)value; }
        public int this[int index] { get => integral; set => integral = value; }
        public int this[double index] { get => floating; set => floating = value; }
        public T Lookup<T>(string key) where T : NumericBase, new() => new T();
        public NumericBase Lookup(string key) => this;
        public static int Read(string key) => 42;
        public static string Read<T>(string key) => "generic";
        public static int Mode<T>(string key) => 1;
        public static int Mode(string key) => 2;
        public int Count(int[] items) => items.Length;
        public int Count<T>(params int[] items) => items.Length + 1;
        public string Which(double value) => "double";
        public bool Inspect(double value) => value > 0;
        public static string Pick(int value) => "integer";
        public static bool Pick(double value) => value > 0;
        public static int Mixed(int a, double b) => 1;
        public static int Mixed(double a, int b) => 2;
        public static string Series(string prefix, params int[] values) => prefix + "i" + values.Length;
        public static string Series(string prefix, params double[] values) => prefix + "d" + values.Length;
    }

    public sealed class Batch(params string[] names)
    {
        public string Names => string.Join("/", names);
        public int Score(int start, params int[] values)
        {
            foreach (int value in values) start = start * 10 + value;
            return start;
        }
        public static bool First(params bool[] values) => values[0];
        public static double Last(params double[] values) => values[^1];
        public static string Select(params string[] values) => "many";
        public static string Select(string value) => "one";
        public static string Kind(params int[] numbers) => "number";
        public static string Kind(params string[] names) => "string";
    }

    [Flags]
    public enum Access { None = 0, Read = 1, Write = 2, All = -1 }
    public enum Small : byte { Zero, Max = 255 }
    public enum Signed : short { Min = -32768 }
    public enum Wide : long { Zero, Min = long.MinValue, Precise = 9_007_199_254_740_993 }
    public enum WideMask : ulong { High = 1UL << 63, All = ulong.MaxValue }
    public enum OtherWide : long { Zero }

    public class Policy
    {
        public Access Mode => Access.Read;
        public int Count => 12;
        public static int Scale(int input) => input * 2;
    }

    public sealed class NamedPolicy : Policy
    {
        public new string Mode => "read";
    }

    public sealed class ScaledPolicy : Policy
    {
        public static string Scale(string input) => input + input;
    }

    public sealed class Settings
    {
        public static Signed Minimum(Signed value = Signed.Min) => value;
        public static int Number(Small value) => (int)value;
        public Access Mode { get; set; }
        public Access Combine(Access other = Access.Write) => Mode | other;
        public static int Ambiguous(Access mode) => 1;
        public static int Ambiguous(int number) => 2;
    }

    public class NumericReader { public int Read() => 17; }
    public sealed class Reader : NumericReader, Contracts.ICaption
    {
        string Contracts.IText.Read() => "seventeen";
    }

    public struct Cell : Contracts.ITable
    {
        public int Value;
        int Contracts.ICells.this[int key]
        {
            get => Value + key;
            set => Value = value - key;
        }
    }

    public class Table : Contracts.ITable
    {
        readonly int[] values = [3, 5, 7];
        public int this[int key] { get => values[key]; set => values[key] = value; }
        public int this[string key] => values[key.Length];
        public int this[int left, int right] => values[left] + values[right];
        public int Visits { get; private set; }
        public Table Visit() { Visits++; return this; }
    }

    public sealed class ReadOnlyTable
    {
        public string this[int key] => key == 0 ? "zero" : "other";
    }

    public struct Reading
    {
        public MeterValue Meter;
    }

    public sealed class Device
    {
        public Reading Current;
        public int Reads;
        public ref MeterValue Slot
        {
            get { Reads++; return ref Current.Meter; }
        }
        public ref readonly MeterValue View
        {
            get { Reads++; return ref Current.Meter; }
        }
        public ref MeterValue GetSlot() => ref Slot;
        public static MeterValue Shared;
        public readonly MeterValue Original = new(11);
        public static int Calls;
        public static int Observe() => ++Calls;
    }

    public struct Dimensions
    {
        public Dimensions() => Height = 11;
        public int Height;
        public int Width { get; init; }
    }

    public struct MeterValue : Contracts.IMeasurement
    {
        public MeterValue(int value) => Value = value;
        public int Count;
        public int Increment() => ++Value;
        public void Increase(int amount) => Value += amount;
        public readonly int Total() => Count + Value;
        public readonly int Observe(int _) => Value;
        public int ObserveMutable(int _) => Value;
        public static MeterValue[] Pair(MeterValue first, MeterValue second) => [first, second];
        public int Value { get; set; }
        int Contracts.IMeasurement.Read() => ++Value;
    }

    public class Meter : Contracts.IMeasurement
    {
        public int Count;
        public int Value { get; set; }
        int Contracts.IMeasurement.Read() => Value + 1;
        public int Read() => -1;
    }

    public sealed class DerivedMeter : Meter { }

    public class Square(int side) : Contracts.Shape
    {
        public override int Area() => side * side;
    }

    public sealed class Unit() : Square(1);

    public sealed class Holder(Counter counter)
    {
        public Counter Current { get; set; } = counter;
        public static Holder Create(Counter value) => new(value);
    }

    public sealed class Counter
    {
        public const Counter Empty = null;
        public const int Limit = int.MaxValue;
        public const bool Enabled = true;
        public static int Total { get; set; } = 5;
        public static readonly int Default = 7;
        public readonly int Start;
        public int Calls;
        public int Value { get; set; }
        public bool Changed => Value != Start;
        public Counter() : this(0) { }
        public Counter(int start) { Start = Value = start; }
        public Counter Add(int amount) { Calls++; Value += amount; return this; }
        public void Reset() { Value = Start; }
        public static int Twice(int x) => x * 2;
    }

    public sealed class Options(int start = 7)
    {
        public double Scale(double factor = 1.5, bool invert = false) => start * (invert ? -factor : factor);
    }

    public sealed class OptionalOnly(int value = 0) { public int Value => value; }
    public sealed class Similar { public int Value { get; set; } }
    public static class Library
    {
        public static int Rename(int @default, int _default) => @default + _default;
        public class Box(int value) { public int Value => value; }
        public sealed class SpecialBox(int value) : Box(value);
        private sealed class Hidden { public int Value => 0; }
        public static Box Create(int value) => new SpecialBox(value);
        public static string Format(string prefix, string suffix = "!") => prefix + suffix;
        public static int Exact(int value) => value;
        public static int Exact(int value, int delta = 3) => value + delta;
        public static int Conflict(int value = 1) => value;
        public static int Conflict(bool flag = false) => flag ? 2 : 3;
        public static int Caller([System.Runtime.CompilerServices.CallerLineNumber] int line = 0) => line;
        public const string Label = "a\"b\\c\u03bb";
        public const string Absent = null;
        public const object Nothing = null;
        public const double Ratio = 1.25;
        public static class Nested
        {
            public const int Offset = -4;
            public static int Read() => Count;
        }
        public static int Count = 10;
        public static int Current { get => Count; set => Count = value; }
        public static void Print(string text) => Console.WriteLine(text);
        public static string Describe(string value) => "text " + value;
        public static string Describe(int value) => "integer " + value;
        public static T Choose<T>(bool first, T a, T b) => first ? a : b;
        public static int Ambiguous(int value) => value;
        public static double Ambiguous(double value) => value;
        public static T Keep<T>(T value, int ignored) => value;
        public static T Restricted<T>(T value) where T : struct => value;
        public static T Reference<T>(T value) where T : class => value;
        public static T Make<T>() where T : new() => new();
        public static int Measure<T>(T value) where T : class, Contracts.IValue => value.Value;
        public static T AsMeter<T>(T value) where T : Meter => value;
    }
}

internal sealed class CustomDerived(int input) : Derived(input)
{
    public override int Value() => base.Value() + start;
}

internal static class Consumer
{
    static void Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "samples")
        {
            Example.Buffers.CheckSamples(args[1]);
            return;
        }
        if (args.Length == 2 && args[0] == "scalars")
        {
            Type api = System.Reflection.Assembly.LoadFrom(args[1]).GetType("Config.Scalars", true);
            Example.TaskTests.Check(api.Assembly).GetAwaiter().GetResult();
            Example.SequenceTests.Check(api.Assembly);
            Example.TypeTokenTests.Check(api.Assembly);
            Example.ObjectTests.Check(api.Assembly);
            Type owned = api.Assembly.GetType("Resources.Owned", true);
            IDisposable resource = (IDisposable)Activator.CreateInstance(owned);
            if (owned.GetInterfaceMap(typeof(IDisposable)).TargetMethods[0].Name != "Dispose")
                throw new Exception("Missing CLR Dispose implementation");
            using (resource)
                if ((bool)owned.GetField("Closed").GetValue(resource)) throw new Exception("Already closed");
            if (!(bool)owned.GetField("Closed").GetValue(resource)) throw new Exception("Resource still open");
            Func<int, Func<int, string>, Action<string>, string> format =
                api.GetMethod("format").CreateDelegate<Func<int, Func<int, string>, Action<string>, string>>();
            Func<Func<int, int>> doubling = api.GetMethod("doubling").CreateDelegate<Func<Func<int, int>>>();
            Func<Func<int, int>> absolute = api.GetMethod("absolute").CreateDelegate<Func<Func<int, int>>>();
            if (absolute()(-42) != 42 || absolute().Method != typeof(Math).GetMethod("Abs", [typeof(int)]))
                throw new Exception("Incorrect Math.Abs overload");
            if (doubling()(21) != 42) throw new Exception("Incorrect Func construction");
            string observed = "";
            if (format(42, value => "x" + value, text => observed += text) != "x42" || observed != "x42")
                throw new Exception("Incorrect Func or Action callback");
            Func<int, System.Collections.Generic.List<int>> numbers =
                api.GetMethod("numbers").CreateDelegate<Func<int, System.Collections.Generic.List<int>>>();
            if (numbers(17) is not [18]) throw new Exception("Incorrect generic List<int> result");
            Func<int, bool, int?> maybe = api.GetMethod("maybe").CreateDelegate<Func<int, bool, int?>>();
            Func<int?, int> fallback = api.GetMethod("fallback").CreateDelegate<Func<int?, int>>();
            if (maybe(0, true) != 0 || maybe(2, false) != null || fallback(null) != 27 || fallback(11) != 11)
                throw new Exception("Incorrect CLR nullable value");
            Func<decimal, decimal> add = api.GetMethod("plusOne").CreateDelegate<Func<decimal, decimal>>();
            Func<Half, Half> positive = api.GetMethod("positive").CreateDelegate<Func<Half, Half>>();
            if (add(9007199254740993.25m) != 9007199254740994.25m || positive((Half)(-2.5)) != (Half)2.5)
                throw new Exception("Incorrect Decimal or Half signature or arithmetic");
            return;
        }
        if (args.Length == 2 && args[0] == "vectors")
        {
            Example.Vectors.CheckCovariance(args[1]);
            return;
        }
        if (args.Length == 2 && args[0] == "volatile")
        {
            VolatileFields.Check(args[1]);
            return;
        }
        if (args.Length == 2)
        {
            System.Reflection.Assembly state = System.Reflection.Assembly.LoadFrom(args[0]);
            Func<double> read = state.GetType("State.View", true).GetMethod("read").CreateDelegate<Func<double>>();
            Func<double, double> add = state.GetType("State.Counter", true).GetMethod("add").CreateDelegate<Func<double, double>>();
            if (Example.Initialization.Calls != 0) throw new Exception("Reflection ran module code");
            System.Threading.Tasks.Parallel.For(0, 16, (int index) =>
            {
                if (read() != 43) throw new Exception("Observed partial module state");
            });
            if (add(5) != 48 || read() != 48 || Example.Initialization.Calls != 2)
                throw new Exception("Expected shared state initialized once");
            System.Reflection.Assembly cycle = System.Reflection.Assembly.LoadFrom(args[1]);
            Func<double> early = cycle.GetType("Cycle.View", true).GetMethod("read").CreateDelegate<Func<double>>();
            for (int i = 0; i < 2; i++)
            {
                try { early(); throw new Exception("Expected an early module read to fail"); }
                catch (TypeInitializationException error) when (error.InnerException?.Message.Contains("before initialization") == true) { }
            }
            Func<double> failedField = cycle.GetType("Cycle.Partial", true).GetProperty("Value").GetMethod.CreateDelegate<Func<double>>();
            try { failedField(); throw new Exception("Static field leaked partial initialization"); }
            catch (TypeInitializationException error) when (error.InnerException?.Message.Contains("before initialization") == true) { }
            if (Example.Initialization.Calls != 3) throw new Exception("Failed initializer was retried");
            return;
        }
        if (args.Length == 1)
        {
            Type operations = System.Reflection.Assembly.LoadFrom(args[0]).GetType("Example.Operations", true);
            Func<Example.Small, Example.Small> advance = operations.GetMethod("advance").CreateDelegate<Func<Example.Small, Example.Small>>();
            if (advance(Example.Small.Max) != Example.Small.Zero) throw new Exception("Byte enum did not wrap");
            Func<byte, byte> next = operations.GetMethod("next").CreateDelegate<Func<byte, byte>>();
            Func<ushort, short> signed = operations.GetMethod("signed").CreateDelegate<Func<ushort, short>>();
            if (next(255) != 0 || next(3) != 4 || signed(65535) != -1)
                throw new Exception("Narrow integer signatures or wraparound changed");
            Func<Example.Access, Example.Access> allowRead = operations.GetMethod("allowRead").CreateDelegate<Func<Example.Access, Example.Access>>();
            if (allowRead(Example.Access.Write) != (Example.Access.Read | Example.Access.Write))
                throw new Exception("Enum export lost a flag");
            Action<Example.Counter, bool> change = operations.GetMethod("change").CreateDelegate<Action<Example.Counter, bool>>();
            Example.Counter counter = new(7);
            change(counter, false);
            if (counter.Value != 8) throw new Exception("void export lost a mutation");
            change(counter, true);
            if (counter.Value != 7) throw new Exception("void return skipped its expression");
            counter.Value = 0;
            change(counter, false);
            if (counter.Value != 0) throw new Exception("void export ignored early return");
            Func<Example.Meter> selection = operations.GetMethod("selection").CreateDelegate<Func<Example.Meter>>();
            Example.Meter selected = selection();
            if (selected.Value != 16 || !ReferenceEquals(selection(), selected))
                throw new Exception("Repeated module declarations lost the selected reference");
            return;
        }
        if (Registry.Count != 5 || Registry.Initial != 8 || typeof(Registry).GetProperty("Initial").CanWrite)
            throw new Exception("Incorrect static field initialization");
        Registry.Count = 12;
        if (Registry.Advance() != 13 || new Registry().Snapshot != 13 || Registry.Count != 13 || Registry.Initial != 8)
            throw new Exception("Static field initializers must run exactly once");
        if (Sequence.Current != 7 || !typeof(Sequence).GetProperty("Current").GetMethod.IsStatic ||
            !typeof(Sequence).GetProperty("Current").SetMethod.IsStatic || !typeof(Sequence).GetMethod("Create").IsStatic)
            throw new Exception("Incorrect static member metadata or module initialization");
        Sequence.Current = 10;
        Sequence first = Sequence.Create();
        if (first.Value != 10 || first.Next().Value != 11 || Sequence.Current != 12 ||
            Totals.resetSequence(18).Value != 18 || Sequence.Current != 19)
            throw new Exception("Static calls used inconsistent storage");
        object token = new();
        Example.Vectors.Check();
        Example.References.Check();
        Example.Buffers.Check();
        Example.WideNumbers.Check();
        System.Reflection.NullabilityInfoContext nullability = new();
        System.Reflection.MethodInfo relay = typeof(Config.Values).GetMethod("relay");
        Config.Key originalKey = new("key");
        Config.OptionalBox<Config.Key> optionalBox = new(null);
        if (nullability.Create(relay.ReturnParameter).ReadState != System.Reflection.NullabilityState.Nullable ||
            nullability.Create(relay.GetParameters()[0]).ReadState != System.Reflection.NullabilityState.Nullable ||
            Config.Values.relay<Config.Key>(null) != null || Config.Values.relay(originalKey) != originalKey ||
            optionalBox.read() != null) throw new Exception("Incorrect nullable generic parameter");
        optionalBox.value = originalKey;
        if (!optionalBox.present() || optionalBox.read() != originalKey) throw new Exception("Generic field lost the original reference");
        optionalBox.clear();
        if (optionalBox.present() || optionalBox.read() != null || Config.Values.maybe<Config.Key>() != null ||
            !Config.Values.missing<Config.Key>()) throw new Exception("Incorrect generic null assignment or default");
        System.Reflection.ParameterInfo keyParameter = typeof(Config.Values).GetMethod("hasKey").GetParameters()[0];
        if (!keyParameter.IsOptional || !keyParameter.HasDefaultValue || keyParameter.DefaultValue != null || !Config.Values.optional() ||
            !Config.Values.keyDefault() || !Config.Values.noValues() || Config.Values.label() != "missing" ||
            Config.Values.hasKey() || !Config.Values.hasKey(new Config.Key("a")) ||
            !Config.Values.empty() || Config.Values.empty([1])) throw new Exception("Incorrect null defaults");
        if (!Config.Values.local() || Config.Values.add(6) != 3 || Config.Values.text() != "" ||
            Config.Values.text(flag: true) != "set" || Config.Values.scale() != 3 ||
            Config.Values.choose(token, new object()) != token)
            throw new Exception("Incorrect exported defaults");
        if (typeof(Config.Values).GetMethod("scale").GetParameters()[0].DefaultValue is not byte defaultByte || defaultByte != 2 ||
            typeof(Config.Values).GetMethod("add").GetParameters()[1].DefaultValue is not int defaultInt || defaultInt != -3)
            throw new Exception("Incorrect exported constant types");
        if (3.plus(4) != 7 || token.keep() != token || MyLib.Numbers.plus(1, 2) != 3)
            throw new Exception("Incorrect extension method result");
        Type marker = typeof(System.Runtime.CompilerServices.ExtensionAttribute);
        Type container = typeof(MyLib.Numbers);
        if (container.Assembly.GetCustomAttributes(marker, false).Length != 1 ||
            container.GetCustomAttributes(marker, false).Length != 1 ||
            !container.GetMethod("plus").IsDefined(marker, false) ||
            !container.GetMethod("keep").IsDefined(marker, false) ||
            container.GetMethod("select", [typeof(int)]).IsDefined(marker, false))
            throw new Exception("Incorrect extension attributes");
        const int limit = MyLib.Numbers.Limit + 1;
        const ulong flag = MyLib.Numbers.Flag;
        const char letter = MyLib.Numbers.Letter;
        const MyLib.Mode mode = MyLib.Numbers.DefaultMode;
        CheckLiteral("Limit", limit - 1);
        CheckLiteral("Flag", flag);
        CheckLiteral("Letter", letter);
        CheckLiteral("Size", byte.MaxValue);
        CheckLiteral("Minimum", short.MinValue);
        CheckLiteral("Scale", 1.25f);
        CheckLiteral("Name", "hello");
        CheckLiteral("Enabled", true);
        if (limit != 43 || flag != ulong.MaxValue || letter != 'A' || mode != MyLib.Mode.Warm ||
            MyLib.Numbers.Math.Pi != 3.125 || container.GetField("DefaultMode").FieldType != typeof(MyLib.Mode))
            throw new Exception("Incorrect exported constant");

        void CheckLiteral<T>(string name, T expected)
        {
            System.Reflection.FieldInfo field = container.GetField(name);
            if (!field.IsLiteral || field.FieldType != typeof(T) || !Equals(field.GetRawConstantValue(), expected))
                throw new Exception("Incorrect literal field " + name);
        }

        Cell<int> cell = Totals.cell(7);
        ISlot<int> slot = cell;
        if (slot.Replace(9) != 7 || slot.Value != 9 || Totals.projectCell(cell, 11) != "cell" || cell.Value != 11 ||
            cell.Copy().Replace(25) != 11 || cell.Value != 11 || typeof(Cell<int>).GetProperty("Value").PropertyType != typeof(int))
            throw new Exception("Incorrect generic receiver, method or constructor");
        Cell<string> textCell = new("before");
        if (textCell.Project("after", 38) != 38 || textCell.Value != "after")
            throw new Exception("Type and method generic parameters overlapped");
        int[] values = [17];
        Cells<int> cells = new(values);
        if (cells.Replace(18) != 17 || values[0] != 18 || new Cells<string>(["hi"]).Replace("bye") != "hi")
            throw new Exception("Incorrect generic element access");
        Leaf leaf = new(4, "test");
        Leaf generated = Totals.leaf();
        if (leaf.Count != 4 || leaf.Name != "test" || leaf.More != 5 || leaf.Last != 6 || generated.Last != 3 || generated.Count != 1 ||
            typeof(Leaf).GetConstructor([typeof(int), typeof(string)]).GetParameters()[1].Name != "Name" ||
            typeof(Leaf).GetField("Count").DeclaringType != typeof(Raw) ||
            typeof(RestrictedChild).GetConstructors().Length != 0 || new PublicChild(27).Code != 27)
            throw new Exception("Incorrect inherited constructor or initialization order");
        Basis custom = new CustomDerived(3);
        if (custom.Value() != 16 || custom.Score != 18)
            throw new Exception("C# override through TypeScript base failed");
        Derived derived = new(3);
        Basis basis = derived;
        if (derived.Twice != 8 || basis.Value() != 12 || basis.Score != 14 || derived.Compare() != 8 ||
            Totals.derived(1).Value() != 6 || typeof(Derived).BaseType != typeof(Basis) ||
            typeof(Derived).GetMethod("Value").GetBaseDefinition().DeclaringType != typeof(Basis))
            throw new Exception("Incorrect base constructor, method override or dispatch");
        Wallet wallet = Wallet.Open(10);
        const System.Reflection.BindingFlags hidden = System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance;
        if (wallet.Add(3) != 13 || Wallet.Opened != 1 || typeof(Wallet).GetConstructors().Length != 0 ||
            !typeof(Wallet).GetField("balance", hidden).IsPrivate || !typeof(Wallet).GetMethod("Increase", hidden).IsPrivate ||
            !typeof(Wallet).GetMethod("Read", hidden).IsFamily || !typeof(Wallet).GetProperty("Value").SetMethod.IsPrivate ||
            typeof(Wallet).GetProperty("opened") != null)
            throw new Exception("Incorrect CLR member visibility");
        wallet.Reset();
        if (wallet.Value != 0) throw new Exception("Private setter failed");
        Choice key = new(false);
        IChooser<int> chooser = key;
        Example.ReadingTicket measurement = new() { Value = 41 };
        Measured<Example.ReadingTicket> sample = new(measurement);
        if (sample.Get().Value != 41 || typeof(Measured<>).GetGenericArguments()[0].GetGenericParameterConstraints()[0] != typeof(IReading))
            throw new Exception("Missing class constraint");
        if (sample.Set(4) != 4 || sample.Item.Value != 4 || sample.Both(new Gauge()) != 16 || sample.Item.Value != 6)
            throw new Exception("Incorrect constrained struct field call");
        sample.Update();
        if (sample.Visits != 1 || sample.Item.Value != 7)
            throw new Exception("Generic field update lost its receiver");
        Frozen<Example.ReadingTicket> frozen = new(measurement);
        if (frozen.Set(5) != 41 || frozen.Item.Value != 41 || new Frozen<Gauge>(new Gauge()).Set(5) != 10)
            throw new Exception("Incorrect readonly generic receiver");
        sample.ReplaceDuringWrite(new Example.ReadingTicket { Value = 7 });
        if (sample.Item.Value != 12) throw new Exception("Struct setter lost the field address");
        Gauge original = new();
        Gauge replacement = new();
        Measured<Gauge> holder = new(original);
        holder.ReplaceDuringWrite(replacement);
        if (original.Raw != 12 || holder.Item != replacement || replacement.Raw != 1)
            throw new Exception("Class setter did not retain the evaluated receiver");
        if (Choice.Read(chooser.Keep(12, "reading", measurement)) != 41)
            throw new Exception("Constrained generic member lost a value type argument");
        Gauge gauge = new();
        if (chooser.Pick("left", "right") != "right" || Totals.choose(key, gauge) != 13 ||
            Choice.Read(gauge) != 2 || typeof(Choice).GetMethod("Keep").GetGenericArguments()[1].GetGenericParameterConstraints().Length != 2)
            throw new Exception("Incorrect generic member or constraint");
        key.UseFirst = true;
        if (key.Pick(11, 9) != 11 || Totals.choose(key, gauge) != 2)
            throw new Exception("Generic method lost the receiver");
        IReading reading = gauge;
        if (Totals.adjustGauge(gauge) != 10 || gauge.Raw != 5 || reading.Changes != 2)
            throw new Exception("Compound property update evaluated the receiver or setter incorrectly");
        reading.Value = 8;
        if (gauge.Value != 16 || gauge.Changes != 3 || typeof(Gauge).GetProperty("Reset").CanRead ||
            typeof(Gauge).GetProperty("Changes").CanWrite || !typeof(Gauge).GetProperty("Value").SetMethod.IsSpecialName)
            throw new Exception("Incorrect CLR property accessors");
        gauge.Reset = 1;
        if (reading.Value != 2) throw new Exception("Setter-only property did not run");
        Ticket firstTicket = new();
        Ticket secondTicket = new();
        ITicket ticket = firstTicket;
        if (typeof(Ticket).GetProperty("Id").CanWrite || ticket.Id != 1 || firstTicket.Next != 2 || secondTicket.Id != 2)
            throw new Exception("Instance field initializers ran out of order");
        Position position = Totals.position("east");
        if (position.Name != "east" || position.X != 12 || position.Initial != 10 ||
            !typeof(Position).GetField("Name").IsInitOnly || !typeof(Position).GetField("Initial").IsInitOnly ||
            !typeof(Defaults).GetField("Twice").IsInitOnly || typeof(Position).GetField("X").IsInitOnly)
            throw new Exception("Incorrect parameter property or field initializer");
        position.X += 4;
        if (position.X != 16 || position.Initial != 10) throw new Exception("Incorrect parameter property mutation");
        Total total = new(5);
        IAdder adder = total;
        if (adder.Add(3) != 8 || total.Twice(4) != 16 || total.Value != 16)
            throw new Exception("Incorrect CLR instance dispatch");
        adder.Offset = 2;
        if (total.Offset != 2 || total.Add(1) != 19) throw new Exception("Incorrect interface property storage");
        total.Offset = 0;
        total.Value = 10;
        if (Totals.change(adder, 2) != 12 || total.Value != 12 || Totals.create(7).Value != 7 ||
            typeof(Total).BaseType != typeof(object) || typeof(Total).GetField("Value").FieldType != typeof(int) ||
            typeof(Total).GetMethod("Add").GetParameters().Length != 1)
            throw new Exception("Incorrect exported class");
        int received = 0;
        Notify notify = (int amount) => received += amount;
        notify += (int amount) => received *= amount;
        Transform<int, string> transform = (int value) => "input=" + value;
        if (Callbacks.apply(transform, 13) != "input=13" || !ReferenceEquals(Callbacks.send(notify, 4), notify) ||
            received != 16 || typeof(Notify).BaseType != typeof(MulticastDelegate) ||
            typeof(Transform<,>).GetMethod("Invoke").GetParameters()[0].Name != "value")
            throw new Exception("Incorrect delegate signature, identity or multicast behavior");
        SingleChannel channel = new((int value) => "fallback");
        IChannel<int> source = channel;
        source.Changed += transform;
        if (channel.Fire(42) != "input=42") throw new Exception("Incorrect interface subscription");
        channel.Changed -= transform;
        if (channel.Fire(42) != "fallback" || typeof(SingleChannel).GetEvent("Other") != null ||
            typeof(IChannel<int>).GetEvent("Changed").EventHandlerType != typeof(Transform<int, string>))
            throw new Exception("Incorrect removal or event metadata");
        Distance shortPath = 2;
        Distance longPath = 40;
        Distance maximumDistance = int.MaxValue;
        if ((int)(shortPath + longPath) != 42 || (double)shortPath != 2.5 || (-shortPath).Value != -2 ||
            !(shortPath < longPath) || !(longPath > shortPath) ||
            unchecked(maximumDistance + shortPath).Value != int.MinValue + 1 || checked(maximumDistance + shortPath).Value != int.MaxValue ||
            typeof(Distance).GetMethod("op_Modulus").IsSpecialName || !typeof(Distance).GetMethod("op_Addition").IsSpecialName)
            throw new Exception("Incorrect user-defined operators");
        Grid grid = new();
        IGrid<int> view = grid;
        view[1, 2] = 10;
        if (grid[1, 2]++ != 10 || grid.Value != 8 || view[2, 3] != 13)
            throw new Exception("Incorrect two-key indexer");
        Offset offset = new(5);
        offset[1] += 3;
        if (offset.Value != 8 || offset[2] != 10) throw new Exception("Incorrect indexer update");
        Example.Entries entries = new();
        IEntries keys = entries;
        keys[2, 3] = "written";
        if (entries.Last != "written5" || keys[4] != "entry4" || keys["a"] != "a!" ||
            typeof(IEntries).GetDefaultMembers().Length != 3)
            throw new Exception("Incorrect indexer overloads");
        Example.ManagedCounter managedCounter = new();
        if (Counters.bump(managedCounter, 2) != 6 || managedCounter.Value != 6 || Counters.label(managedCounter) != 10 ||
            !ReferenceEquals(Counters.asNamed(managedCounter), managedCounter) ||
            typeof(ICounter).GetProperty("Value").PropertyType != typeof(int) ||
            typeof(MyLib.Labels.INamed).GetProperty("Name").CanWrite ||
            !typeof(ICounter).GetMethod("Self").IsAbstract)
            throw new Exception("Incorrect exported interface dispatch");
        Example.ManagedStore<int> store = new(7);
        if (Counters.update(store) != 7 || store.Value != 8 || Counters.project(store) != "ok" ||
            Counters.readName(new Example.CounterStore(managedCounter)) != "test" ||
            typeof(INamedStore<>).GetGenericArguments()[0].GetGenericParameterConstraints()[0] != typeof(MyLib.Labels.INamed))
            throw new Exception("Incorrect generic interface dispatch");
        Func<MyLib.Mode, MyLib.Mode> echoMode = Controls.echo;
        if (Enum.GetUnderlyingType(typeof(MyLib.Mode)) != typeof(int) ||
            Enum.GetUnderlyingType(typeof(Controls.Bits)) != typeof(uint) ||
            Enum.GetNames<MyLib.Mode>().Length != 4 || echoMode(MyLib.Mode.Alias) != MyLib.Mode.Hot ||
            (int)Controls.echo() != -2 || (int)echoMode(MyLib.Mode.Cold) != -2 || (int)Controls.warm() != -1 || (uint)Controls.bit() != 0x80000000u)
            throw new Exception("Incorrect exported enum signatures or values");
        Func<int, int> integer = MyLib.Numbers.select;
        Func<double, double> floating = MyLib.Numbers.select;
        if (integer(1) != 11 || floating(1) != 21) throw new Exception("Incorrect numeric export overload");
        Guid[] ids = [Guid.Empty, Guid.Empty];
        Guid id = Guid.NewGuid();
        string[] texts = ["one", "two"];
        if (MyLib.Generic.first(texts) != "one" || MyLib.Generic.first(new int[] { 5 }) != 5 ||
            MyLib.Generic.replaceSecond("test", ids, id) != id || ids[1] != id ||
            MyLib.Generic.replaceSecond(1, texts, "changed") != "changed" || texts[1] != "changed")
            throw new Exception("Generic array access failed");
        if (MyLib.Generic.selectLocal(false, Guid.Empty, Guid.AllBitsSet) != Guid.AllBitsSet ||
            MyLib.Generic.selectLocal(true, "first", "second") != "first" ||
            MyLib.Generic.identity(42) != 42 || MyLib.Generic.identity(token) != token ||
            MyLib.Generic.relay(token) != token || MyLib.Generic.echo("test") != "test" || MyLib.Generic.invert(true) ||
            MyLib.Generic.second(3, "text") != "text" || MyLib.Generic.pick(false, 1, 2) != 2 ||
            MyLib.Generic.pick(true, token, new object()) != token)
            throw new Exception("Generic method lost its value");
        Type nested = typeof(MyLib.Calc.Arithmetic.More);
        if (!nested.IsNestedPublic || nested.DeclaringType != typeof(MyLib.Calc.Arithmetic) ||
            nested.FullName != "MyLib.Calc+Arithmetic+More")
            throw new Exception("Unexpected CLR nesting");
        if (MyLib.Calc.Arithmetic.More.cube(3) != 27 || MyLib.Calc.Arithmetic.square(3) != 9 ||
            MyLib.Tools.Calc.Arithmetic.negate(3) != -3)
            throw new Exception("Unexpected nested method result");
        MyLib.@class keyword = new(12);
        if (keyword.Value != 12 || keyword.GetType().FullName != "MyLib.class")
            throw new Exception("Expected unescaped CLR names");
        int sum = Numbers.add(b: 1, a: int.MaxValue);
        int difference = Numbers.subtract(3, 5);
        int product = Numbers.multiply(int.MaxValue, int.MaxValue);
        int quotient = Numbers.quotient(-17, 5);
        int remainder = Numbers.remainder(-17, 5);
        double increment = Numbers.increment(int.MaxValue);
        double local = Numbers.local(int.MaxValue, 0);
        double mixed = Numbers.mixed(int.MaxValue, 0.5);
        double scaled = MyLib.Calc.scale(2.5, 1.5);
        int twice = Lib.Main.twice(11);
        if (sum != int.MinValue || difference != -2 || product != 1 || quotient != -3 ||
            remainder != -2 || increment != int.MinValue || local != -2 ||
            mixed != 2147483647.5 || scaled != 3.75 || twice != 22)
            throw new Exception("CLR arithmetic differs from C#");
        try { Numbers.quotient(1, 0); throw new Exception("Expected division by zero"); }
        catch (DivideByZeroException) { }
        try { Numbers.quotient(int.MinValue, -1); throw new Exception("Expected division overflow"); }
        catch (OverflowException) { }
        Console.WriteLine("PASS C# calls to TypeScript");
    }
}
