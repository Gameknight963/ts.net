using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.Loader;
using System.Text.Json;

static class Program
{
    static int Main(string[] args)
    {
        try {
            QualityProcess.PreventErrorDialogs();
            if (args.Length == 0 || args[0] is "--help" or "help") { QualityCommand.Help(); return 0; }
            if (args[0] == "check") return QualityCommand.Run(args[1..]);
            if (args[0] == "self-test") return QualitySelfTests.Run();
            if (args[0] == "inspect" && args.Length == 2) { Inspect(args[1]); return 0; }
            if (args[0] != "measure" || args.Length != 5)
                throw new ArgumentException("measure ASSEMBLY|reference CASE EXPECTED BATCH");
            double expected = double.Parse(args[3], CultureInfo.InvariantCulture);
            int batch = int.Parse(args[4], CultureInfo.InvariantCulture);
            if (batch < 1) throw new ArgumentException("Batch must be positive");
            Func<double> work = args[1] == "reference" ? args[2] switch {
                "objects" => References.Objects,
                "escapingobjects" => References.EscapingObjects,
                "classstringwrites" => References.ClassStringWrites,
                "classmethodreads" => References.ClassMethodReads,
                "stringconstructors" => References.StringConstructors,
                "constructors" => References.Constructors,
                "closures" => References.Closures,
                "callbackcalls" => References.CallbackCalls,
                "mapforeach" => References.MapForEach,
                "mapforeach-callback" => References.MapForEachCallbacks,
                "setforeach" => References.SetForEach,
                "setforeach-callback" => References.SetForEachCallbacks,
                "maplifecycle" => References.MapLifecycle,
                "promises" => References.Promises,
                "numericjoin" => References.NumericJoin,
                "stringswitch" => References.StringSwitch,
                _ => throw new ArgumentException("Unknown reference case")
            } : LoadWork(args[1]);

            var warm = Stopwatch.StartNew();
            while (warm.Elapsed.TotalSeconds < 1) Check(work(), expected);
            double[] samples = new double[7];
            for (int sample = 0; sample < samples.Length; sample++) {
                double sum = 0;
                long start = Stopwatch.GetTimestamp();
                for (int i = 0; i < batch; i++) sum += work();
                samples[sample] = Stopwatch.GetElapsedTime(start).TotalMilliseconds / batch;
                Check(sum, expected * batch);
            }
            long[] allocations = new long[5];
            for (int i = 0; i < allocations.Length; i++) {
                long before = GC.GetAllocatedBytesForCurrentThread();
                double result = work();
                allocations[i] = GC.GetAllocatedBytesForCurrentThread() - before;
                Check(result, expected);
            }
            Console.WriteLine(JsonSerializer.Serialize(new {
                samplesMs = samples, allocationBytes = allocations, result = expected
            }));
            return 0;
        } catch (Exception error) {
            Console.Error.WriteLine(error);
            return 1;
        }
    }

    static void Check(double actual, double expected)
    {
        if (actual != expected) throw new InvalidOperationException($"Result {actual:R}, expected {expected:R}");
    }

    static Assembly Load(string path)
    {
        path = Path.GetFullPath(path);
        AssemblyLoadContext.Default.Resolving += (context, name) => {
            string dependency = Path.Combine(Path.GetDirectoryName(path)!, name.Name + ".dll");
            return File.Exists(dependency) ? context.LoadFromAssemblyPath(dependency) : null;
        };
        return AssemblyLoadContext.Default.LoadFromAssemblyPath(path);
    }

    static Func<double> LoadWork(string path)
    {
        var assembly = Load(path);
        var program = assembly.GetType("Program", throwOnError: true)!;
        var method = program.GetMethods(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static)
            .Single(m => m.Name.StartsWith("work_f", StringComparison.Ordinal));
        var runtime = AssemblyLoadContext.Default.LoadFromAssemblyPath(
            Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "Tsnet.Runtime.dll"));
        var drain = runtime.GetType("Js", throwOnError: true)!
            .GetMethod("DrainPromiseJobs", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<Action>();
        TextWriter output = Console.Out;
        try {
            Console.SetOut(TextWriter.Null);
            program.GetMethod("Body", BindingFlags.Static | BindingFlags.Public)!.Invoke(null, null);
            drain();
        } finally { Console.SetOut(output); }

        if (method.ReturnType == typeof(double)) return method.CreateDelegate<Func<double>>();
        if (method.ReturnType == typeof(double?)) {
            var invoke = method.CreateDelegate<Func<double?>>();
            return () => invoke() ?? throw new InvalidOperationException("Undefined benchmark result");
        }
        if (method.ReturnType != typeof(object)) throw new NotSupportedException("Unexpected work return type");
        var call = method.CreateDelegate<Func<object>>();
        FieldInfo? resultField = null;
        return () => {
            object promise = call();
            drain();
            resultField ??= promise.GetType().GetField("Result", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingFieldException("Promise.Result");
            return resultField.GetValue(promise) is double result ? result
                : throw new InvalidOperationException("Promise did not finish with a number");
        };
    }

    static void Inspect(string path)
    {
        var assembly = Load(path);
        var codes = typeof(OpCodes).GetFields(BindingFlags.Public | BindingFlags.Static)
            .Where(f => f.FieldType == typeof(OpCode)).Select(f => (OpCode)f.GetValue(null)!)
            .ToDictionary(c => unchecked((ushort)c.Value));
        var methods = new List<object>();
        foreach (var method in assembly.GetTypes().SelectMany(t => t.GetMethods(
                     BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly))) {
            if (!method.Name.StartsWith("work_f", StringComparison.Ordinal) &&
                !method.Name.StartsWith("Sum_class_array_", StringComparison.Ordinal) &&
                !method.Name.StartsWith("transition_f", StringComparison.Ordinal) &&
                !method.Name.StartsWith("Write_class_array_", StringComparison.Ordinal)) continue;
            var body = method.GetMethodBody()!;
            byte[] il = body.GetILAsByteArray()!;
            var instructions = new List<object>();
            for (int offset = 0; offset < il.Length;) {
                int start = offset;
                ushort key = il[offset++];
                if (key == 0xfe) key = (ushort)(0xfe00 | il[offset++]);
                OpCode op = codes[key];
                int size = op.OperandType switch {
                    OperandType.InlineNone => 0,
                    OperandType.ShortInlineBrTarget or OperandType.ShortInlineI or OperandType.ShortInlineVar => 1,
                    OperandType.InlineVar => 2,
                    OperandType.InlineI8 or OperandType.InlineR => 8,
                    OperandType.InlineSwitch => 4 + 4 * BitConverter.ToInt32(il, offset),
                    _ => 4
                };
                string? operand = size == 0 ? null : Convert.ToHexString(il.AsSpan(offset, size));
                if (op.OperandType is OperandType.InlineMethod or OperandType.InlineField or OperandType.InlineType or OperandType.InlineTok) {
                    try { operand = method.Module.ResolveMember(BitConverter.ToInt32(il, offset))?.ToString(); }
                    catch (ArgumentException) { }
                }
                instructions.Add(new { offset = start, opcode = op.Name, operand });
                offset += size;
            }
            methods.Add(new { type = method.DeclaringType!.FullName, method = method.Name,
                ilBytes = il.Length, maxStack = body.MaxStackSize,
                locals = body.LocalVariables.Select(v => v.LocalType.ToString()).ToArray(), instructions });
        }
        Console.WriteLine(JsonSerializer.Serialize(new { assembly = assembly.GetName().Name, methods }));
    }
}
