using System.Runtime.CompilerServices;

// Target-quality references. These intentionally use ordinary .NET storage;
// preserving the tested TypeScript behavior is the compiler's responsibility.
// Promise continuations are explicitly queued and drained on one thread.
static class References
{
    static Func<double, double> MakeCaptureFields(byte[] data)
    {
        int shift1 = 1, shift2 = 2, mask = 31;
        return index => (data[(int)index] ^ (data[(int)index + 1] << shift1) ^ (data[(int)index + 2] << shift2)) & mask;
    }
    static readonly Func<double, double> captureFields = MakeCaptureFields([5, 9, 13, 17, 21, 25, 29, 33]);
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double CaptureFields()
    {
        double sum = 0;
        for (int i = 0; i < 100000; i++) sum += captureFields(i & 3);
        return sum;
    }
    static Func<double, double> MakeNumberCallback(double basis) => value => value + basis;
    static readonly Func<double, double> numberCallback = MakeNumberCallback(7);
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double NumberCalls()
    {
        double sum = 0;
        for (int i = 0; i < 100000; i++) sum += numberCallback(i);
        return sum;
    }
    static readonly byte[] byteParameterValues = CreateByteParameterValues();
    static byte[] CreateByteParameterValues()
    {
        var bytes = new byte[65536];
        for (int i = 0; i < bytes.Length; ++i) bytes[i] = (byte)(i * 253 + (i >>> 8));
        return bytes;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double ByteArrayParameters()
    {
        byte[] bytes = byteParameterValues;
        int count = 0;
        for (int i = 0; i < bytes.Length; ++i)
            if ((bytes[i] & 16) != 0) ++count;
        return count;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double ByteArrayWindows()
    {
        byte[] bytes = byteParameterValues;
        double sum = 0;
        for (int i = 0; i + 2 < bytes.Length; ++i)
            sum += bytes[i] ^ (bytes[i + 1] << 3) ^ (bytes[i + 2] << 6);
        return sum;
    }
    static readonly uint[] typedStoreValues = new uint[16384];
    static readonly ushort[] integerCopySource = CreateIntegerCopySource();
    static readonly ushort[] integerCopyTarget = new ushort[16384];
    static readonly double[] arrayStoreValues = new double[16384];
    static ushort[] CreateIntegerCopySource()
    {
        var values = new ushort[16384];
        for (int i = 0; i < values.Length; i++) values[i] = unchecked((ushort)(i * 17));
        return values;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double IntegerArrayCopies()
    {
        var source = integerCopySource;
        var target = integerCopyTarget;
        double total = 0;
        for (int pass = 0; pass < 20; pass++) {
            for (int i = 0; i < target.Length; i++) {
                int key = (i + pass * 97) & 32767;
                target[i] = key < source.Length ? source[key] : (ushort)0;
            }
            total += target[0] + target[target.Length >> 1] + target[target.Length - 1];
        }
        return total;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double TypedStores()
    {
        var data = typedStoreValues;
        int length = data.Length;
        double total = 0;
        for (int pass = 0; pass < 20; pass++) {
            for (int i = 0; i < length; i++) data[i] = (uint)(i * 17 + pass);
            total += data[0] + data[length >> 1] + data[length - 1];
        }
        return total;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double ArrayStores()
    {
        var data = arrayStoreValues;
        int length = data.Length;
        double total = 0;
        for (int pass = 0; pass < 20; pass++) {
            for (int i = 0; i < length; i++) data[i] = i * 17 + pass;
            total += data[0] + data[length >> 1] + data[length - 1];
        }
        return total;
    }
    sealed class LiteralToken(string type, string raw, string text)
    {
        internal string Type = type, Raw = raw, Text = text;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double LiteralRecords()
    {
        var tokens = new List<LiteralToken>(100000);
        for (int i = 0; i < 100000; i++)
            tokens.Add(new((i & 1) != 0 ? "text" : "strong", "source", "body"));
        double total = 0;
        for (int i = 0; i < tokens.Count; i++) {
            var token = tokens[i];
            total += token.Type.Length + token.Raw.Length + token.Text.Length;
        }
        return total;
    }
    sealed class ArgumentItem { internal double Value = 7; }
    sealed class LoopEntry(double value) { internal double Value = value; }
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double RecordArrayLoops()
    {
        var entries = new List<LoopEntry> {
            new(2), new(3), new(4), new(5), new(6), new(7), new(8), new(9)
        };
        double total = 0;
        for (int pass = 0; pass < 25000; pass++)
            for (int index = 0; index < entries.Count; index++)
                total += entries[index].Value;
        return total;
    }
    static readonly ArgumentItem argumentItem = new();
    static readonly Func<ArgumentItem, double, double> argumentCallback = static (item, value) => item.Value + value;
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double ArgumentCalls()
    {
        double sum = 0;
        for (int i = 0; i < 100000; i++) sum += argumentCallback(argumentItem, i);
        return sum;
    }
    sealed class Token(string kind, string raw)
    {
        internal readonly string Kind = kind, Raw = raw;
    }
    static readonly Token[] tokens = [new("space", " "), new("text", "word"), new("strong", "**x**"), new("text", "hello")];
    static readonly Func<Token, Token?> selectToken = static token => token.Kind == "space" ? null : token;
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double TokenCallbacks()
    {
        double total = 0;
        for (int i = 0; i < 100000; i++) {
            var token = tokens[i & 3];
            var selected = selectToken(token);
            if (selected is not null) {
                if (!ReferenceEquals(selected, token)) throw new Exception("Callback changed token identity");
                total += selected.Raw.Length;
            }
        }
        return total;
    }
    static readonly double[] copyValues = Enumerable.Range(0, 10000).Select(i => (double)i).ToArray();
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double CopyWithin()
    {
        copyValues[0] = 0;
        double total = 0;
        for (int pass = 0; pass < 1000; pass++) {
            copyValues[0]++;
            Array.Copy(copyValues, 0, copyValues, 5000, 5000);
            total += copyValues[5000];
        }
        return total;
    }
    static readonly double[] joinValues = Enumerable.Range(0, 10000).Select(i => (double)(i % 100)).ToArray();
    static readonly string expectedJoin = string.Join(',', joinValues);
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double NumericJoin()
    {
        double total = 0;
        for (int j = 0; j < 20; j++) {
            string text = string.Join(',', joinValues);
            if (text != expectedJoin) throw new Exception("join mismatch");
            total += text.Length + text[0] + text[^1];
        }
        return total;
    }
    static string Transition(string key) => key switch {
        "zero" => "one", "one" => "two", "two" => "three", "three" => "four",
        "four" => "five", "five" => "six", "six" => "seven", "seven" => "eight",
        "eight" => "nine", "nine" => "ten", "ten" => "eleven", "eleven" => "twelve",
        "twelve" => "thirteen", "thirteen" => "fourteen", "fourteen" => "fifteen", "fifteen" => "zero", _ => "zero"
    };
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double StringSwitch()
    {
        string key = "zero"; double total = 0;
        for (int i = 0; i < 200000; i++) {key = Transition(key);total += key.Length;}
        return total;
    }
    sealed class Point(double value)
    {
        internal double Value = value;
        internal string Name = "item";
        internal bool Enabled = true;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double Objects()
    {
        var points = new List<Point>(100000);
        for (int i = 0; i < 100000; i++) points.Add(new Point(i));
        double sum = 0;
        for (int i = 0; i < points.Count; i++)
            sum += points[i].Value + points[i].Name.Length + (points[i].Enabled ? 1 : 0);
        return sum;
    }

    static List<Point> retainedPoints = [];
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double EscapingObjects()
    {
        var points = new List<Point>(100000);
        for (int i = 0; i < 100000; i++) points.Add(new Point(i));
        retainedPoints = points;
        double sum = 0;
        for (int i = 0; i < points.Count; i++)
            sum += points[i].Value + points[i].Name.Length + (points[i].Enabled ? 1 : 0);
        return sum;
    }

    static class StoredClassPoints
    {
        internal static readonly Point[] Values = Create();
        static Point[] Create()
        {
            var points = new Point[100000];
            for (int i = 0; i < points.Length; i++) points[i] = new Point(i);
            return points;
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double ClassStringWrites()
    {
        var points = StoredClassPoints.Values;
        for (int i = 0; i < points.Length; i++) points[i].Name = "changed";
        double sum = 0;
        for (int i = 0; i < points.Length; i++) sum += points[i].Name.Length;
        return sum;
    }

    sealed record ReferencePayload(string Text);
    sealed class ReferenceItem
    {
        internal ReferencePayload Payload = new("");
    }
    static class StoredReferenceItems
    {
        internal static readonly ReferencePayload Short = new("abc");
        internal static readonly ReferencePayload Long = new("abcde");
        internal static readonly ReferenceItem[] Values = Create();
        static ReferenceItem[] Create()
        {
            var values = new ReferenceItem[100000];
            for (int i = 0; i < values.Length; i++) values[i] = new ReferenceItem();
            return values;
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double ClassReferenceWrites()
    {
        var items = StoredReferenceItems.Values;
        for (int i = 0; i < items.Length; i++)
            items[i].Payload = (i & 1) == 0 ? StoredReferenceItems.Short : StoredReferenceItems.Long;
        double total = 0;
        for (int i = 0; i < items.Length; i++) total += items[i].Payload.Text.Length;
        return total;
    }

    sealed class MethodItem(double value)
    {
        internal double Value = value;
        internal double Read() => Value;
    }
    static class StoredMethodItems
    {
        internal static readonly MethodItem[] Values = Create();
        static MethodItem[] Create()
        {
            var values = new MethodItem[100000];
            for (int i = 0; i < values.Length; i++) values[i] = new MethodItem(1);
            return values;
        }
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double ClassMethodReads()
    {
        var values = StoredMethodItems.Values;
        double sum = 0;
        for (int i = 0; i < values.Length; i++) sum += values[i].Read();
        return sum;
    }

    sealed class PrivateMethodItem
    {
        int First() => 2;
        int Second() => 3;
        internal int Read() => First() + Second();
    }

    static List<PrivateMethodItem> retainedPrivateMethodItems = [];

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double PrivateMethods()
    {
        List<PrivateMethodItem> items = [];
        for (int i = 0; i < 10000; i++) items.Add(new PrivateMethodItem());
        retainedPrivateMethodItems = items;
        double total = 0;
        for (int i = 0; i < items.Count; i++) total += items[i].Read();
        return total;
    }

    class InheritedValue { internal readonly double Inherited = 7; }
    sealed class SmallDerivedValue(int first) : InheritedValue
    {
        internal readonly int First = first;
        internal readonly int Second = 2;
        internal readonly int Third = 3;
    }

    static class StoredInheritedValues
    {
        internal static readonly SmallDerivedValue[] Values =
            Enumerable.Range(0, 1000).Select(i => new SmallDerivedValue(i)).ToArray();
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double InheritedProperties()
    {
        var values = StoredInheritedValues.Values;
        double sum = 0;
        for (int repeat = 0; repeat < 100; repeat++)
            for (int i = 0; i < values.Length; i++) sum += values[i].Inherited;
        return sum;
    }

    sealed class TextItem(string name) {internal string Name = name;}
    sealed class IndexItem { internal readonly double Value = 3; }
    sealed record IndexRecord(double Value);
    static class IndexReceivers
    {
        internal static readonly object[] Values = Create();
        static object[] Create()
        {
            var receivers = new object[3000];
            for (int i = 0; i < receivers.Length; i += 3) {
                receivers[i] = new IndexItem();
                receivers[i + 1] = new IndexRecord(5);
                receivers[i + 2] = new double[] { 7 };
            }
            return receivers;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double IndexDispatch()
    {
        var receivers = IndexReceivers.Values;
        double sum = 0;
        for (int repeat = 0; repeat < 20; repeat++) {
            for (int i = 0; i < receivers.Length; i += 3) {
                sum += ((IndexItem)receivers[i]).Value;
                sum += ((IndexRecord)receivers[i + 1]).Value;
                sum += ((double[])receivers[i + 2])[0];
            }
        }
        return sum;
    }

    static class StoredTextItems
    {
        internal static readonly string[] Names = Enumerable.Repeat("value", 100000).ToArray();
        internal static TextItem[] Output = [];
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double StringConstructors()
    {
        var names = StoredTextItems.Names;
        var output = new TextItem[100000];
        StoredTextItems.Output = output;
        for (int i = 0; i < 100000; i++) output[i] = new TextItem(names[i]);
        double sum = 0;
        for (int i = 0; i < output.Length; i++) sum += output[i].Name.Length;
        return sum;
    }

    sealed class NumberPoint(double value) {internal double Value = value;}
    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double Constructors()
    {
        double total = 0;
        for (int i = 0; i < 100000; i++) {
            var item = new NumberPoint(i);
            total += item.Value;
        }
        return total;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double Closures()
    {
        var callbacks = new List<Func<double>>();
        for (int i = 0; i < 100000; i++) {
            double captured = i;
            callbacks.Add(() => captured);
        }
        double sum = 0;
        for (int i = 0; i < callbacks.Count; i++) sum += callbacks[i]();
        return sum;
    }

    static class StoredCallbacks
    {
        internal static readonly Func<double>[] Values = Create();
        static Func<double>[] Create()
        {
            var values = new Func<double>[100000];
            for (int i = 0; i < 100000; i++) {
                double captured = i;
                values[i] = () => captured;
            }
            return values;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double CallbackCalls()
    {
        var callbacks = StoredCallbacks.Values;
        double sum = 0;
        for (int i = 0; i < callbacks.Length; i++) sum += callbacks[i]();
        return sum;
    }

    sealed class QueuedScheduler : TaskScheduler
    {
        readonly Queue<Task> jobs = new();
        protected override IEnumerable<Task> GetScheduledTasks() => jobs;
        protected override void QueueTask(Task task) => jobs.Enqueue(task);
        protected override bool TryExecuteTaskInline(Task task, bool previouslyQueued) => false;
        internal void Drain() { while (jobs.TryDequeue(out var task)) TryExecuteTask(task); }
    }

    static readonly QueuedScheduler scheduler = new();
    static class NumericMap
    {
        internal static readonly Dictionary<double, double> Values = Enumerable.Range(0, 10000)
            .ToDictionary(i => (double)i, i => (double)i + 1);
    }

    static void VisitNumericMap(Action<double, double> action)
    {
        foreach (var pair in NumericMap.Values) action(pair.Value, pair.Key);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double MapForEach()
    {
        double total = 0;
        for (int pass = 0; pass < 10; pass++)
            foreach (var pair in NumericMap.Values) total += pair.Value + pair.Key;
        return total;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double MapForEachCallbacks()
    {
        double total = 0;
        for (int pass = 0; pass < 10; pass++) VisitNumericMap((value, key) => total += value + key);
        return total;
    }

    static class NumericSet
    {
        internal static readonly HashSet<double> Values = Enumerable.Range(0, 10000).Select(i => (double)i).ToHashSet();
    }

    static void VisitNumericSet(Action<double, double> action)
    {
        foreach (double value in NumericSet.Values) action(value, value);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double SetForEach()
    {
        double total = 0;
        for (int pass = 0; pass < 10; pass++)
            foreach (double value in NumericSet.Values) total += value + value;
        return total;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double SetForEachCallbacks()
    {
        double total = 0;
        for (int pass = 0; pass < 10; pass++) VisitNumericSet((value, key) => total += value + key);
        return total;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double MapLifecycle()
    {
        var map = new Dictionary<double, double>();
        for (int i = 0; i < 10000; i++) map[i] = i + 1;
        double total = 0;
        for (int i = 0; i < 10000; i++) total += map[i];
        for (int i = 0; i < 10000; i += 2) map.Remove(i);
        return total + map.Count;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double Promises()
    {
        var source = new TaskCompletionSource<double>();
        var values = new Task<double>[10000];
        for (int i = 0; i < values.Length; i++) {
            double captured = i;
            values[i] = source.Task.ContinueWith(value => value.Result + captured,
                CancellationToken.None, TaskContinuationOptions.None, scheduler);
        }
        source.SetResult(1);
        var result = Task.WhenAll(values).ContinueWith(values => {
            double sum = 0;
            foreach (double value in values.Result) sum += value;
            return sum;
        }, CancellationToken.None, TaskContinuationOptions.None, scheduler);
        scheduler.Drain();
        return result.GetAwaiter().GetResult();
    }

    sealed class MappedHunk(double count, string[] lines)
    {
        internal readonly double Count = count;
        internal readonly string[] Lines = lines;
    }

    sealed class MappedPatch(List<MappedHunk> hunks)
    {
        internal readonly List<MappedHunk> Hunks = hunks;
    }

    static readonly MappedPatch mappedPatch = CreateMappedPatch();

    static MappedPatch CreateMappedPatch()
    {
        var hunks = new List<MappedHunk>(1000);
        for (int i = 0; i < 1000; i++) hunks.Add(new MappedHunk(i + 1, ["a"]));
        return new MappedPatch(hunks);
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double MappedRecordNumbers()
    {
        double total = 0;
        for (int pass = 0; pass < 50; pass++)
        {
            var mapped = new List<MappedHunk>(mappedPatch.Hunks.Count);
            foreach (var hunk in mappedPatch.Hunks)
            {
                var lines = new string[hunk.Lines.Length];
                for (int index = 0; index < lines.Length; index++) lines[index] = hunk.Lines[index] + "!";
                mapped.Add(new MappedHunk(hunk.Count, lines));
            }
            foreach (var hunk in mapped) total += hunk.Count;
        }
        return total;
    }

    readonly record struct PathSegment(string? Text, double Number);

    static double ReadPath(PathSegment[] path)
    {
        double total = 0;
        foreach (var segment in path)
            total += segment.Text is string text ? text.Length : segment.Number;
        return total;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static double MixedArrayLiterals()
    {
        double total = 0;
        for (int i = 0; i < 50000; i++)
        {
            total += ReadPath([new("tasks", 0), new(null, 1), new("command", 0)]);
            total += ReadPath([new("compilerOptions", 0), new("target", 0)]);
            total += ReadPath([new("include", 0), new(null, 0)]);
            total += ReadPath([new("tasks", 0), new(null, 5), new("command", 0)]);
        }
        return total;
    }
}
