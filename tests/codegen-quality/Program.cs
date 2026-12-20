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
            if (args[0] == "parity") return ParityCommand.Run(args[1..]);
            if (args[0] == "self-test") return QualitySelfTests.Run();
            if (args[0] == "inspect" && args.Length == 2) { Inspect(args[1]); return 0; }
            bool verify = args[0] == "verify";
            if (verify ? args.Length != 4 : args[0] != "measure" || args.Length != 5)
                throw new ArgumentException("verify ASSEMBLY|reference CASE EXPECTED, or measure ASSEMBLY|reference CASE EXPECTED BATCH");
            double expected = double.Parse(args[3], CultureInfo.InvariantCulture);
            int batch = verify ? 1 : int.Parse(args[4], CultureInfo.InvariantCulture);
            if (batch < 1) throw new ArgumentException("Batch must be positive");
            Func<double> work = args[1] == "reference" ? args[2] switch {
                "copywithin" => References.CopyWithin,
                "argumentcalls" => References.ArgumentCalls,
                "tokencallbacks" => References.TokenCallbacks,
                "literalrecords" => References.LiteralRecords,
                "recordarrayloops" => References.RecordArrayLoops,
                "mappedrecordnumbers" => References.MappedRecordNumbers,
                "mixedarrayliterals" => References.MixedArrayLiterals,
                "typedstores" => References.TypedStores,
                "integerarraycopies" => References.IntegerArrayCopies,
                "bytearrayparameters" => References.ByteArrayParameters,
                "bytearraywindows" => References.ByteArrayWindows,
                "numbercalls" => References.NumberCalls,
                "capturefields" => References.CaptureFields,
                "arraystores" => References.ArrayStores,
                "objects" => References.Objects,
                "escapingobjects" => References.EscapingObjects,
                "classstringwrites" => References.ClassStringWrites,
                "classreferencewrites" => References.ClassReferenceWrites,
                "classmethodreads" => References.ClassMethodReads,
                "privatemethods" => References.PrivateMethods,
                "indexdispatch" => References.IndexDispatch,
                "inheritedproperties" => References.InheritedProperties,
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

            if (verify) { Check(work(), expected); Console.WriteLine(expected.ToString("R", CultureInfo.InvariantCulture)); return 0; }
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
            .Single(m => m.Name.StartsWith("work_f", StringComparison.Ordinal) &&
                int.TryParse(m.Name.AsSpan("work_f".Length), NumberStyles.None, CultureInfo.InvariantCulture, out _));
        var runtime = AssemblyLoadContext.Default.LoadFromAssemblyPath(
            Path.Combine(Path.GetDirectoryName(Path.GetFullPath(path))!, "Tsnet.Runtime.dll"));
        var drain = runtime.GetType("Js", throwOnError: true)!
            .GetMethod("DrainPromiseJobs", BindingFlags.Static | BindingFlags.NonPublic)!
            .CreateDelegate<Action>();
        var run = runtime.GetType("Js", throwOnError: true)!
            .GetMethod("Run", BindingFlags.Static | BindingFlags.Public, [typeof(Action)])!
            .CreateDelegate<Func<Action, int>>();
        bool typedPromise = method.ReturnType.IsGenericType && method.ReturnType.Assembly == runtime &&
            method.ReturnType.GetGenericTypeDefinition().FullName == "TypedPromise`1" &&
            method.ReturnType.GetGenericArguments().Single() == typeof(double?);
        if (typedPromise)
            run = runtime.GetType("TypedPromiseRuntime", throwOnError: true)!
                .GetMethod("Run", BindingFlags.Static | BindingFlags.Public, [typeof(Action)])!
                .CreateDelegate<Func<Action, int>>();
        object? environment = null;
        TextWriter output = Console.Out;
        try {
            Console.SetOut(TextWriter.Null);
            var initialize = program.GetMethod("__tsnet_initialize", BindingFlags.Static | BindingFlags.Public);
            if (initialize?.ReturnType == typeof(void))
            {
                var setup = initialize.CreateDelegate<Action>();
                if (typedPromise)
                {
                    if (run(setup) != 0) throw new InvalidOperationException("Generated promise initialization failed");
                }
                else setup();
            }
            else
            {
                Action setup;
                if (initialize is not null)
                {
                    var create = initialize.CreateDelegate<Func<object>>();
                    setup = () => environment = create();
                }
                else setup = program.GetMethod("Body", BindingFlags.Static | BindingFlags.Public)!.CreateDelegate<Action>();
                if (run(setup) != 0) throw new InvalidOperationException("Generated program initialization failed");
            }
        } finally { Console.SetOut(output); }

        T Bind<T>() where T : Delegate {
            var parameters = method.GetParameters();
            if (parameters.Length == 0) return method.CreateDelegate<T>();
            if (parameters.Length == 1 && parameters[0].ParameterType == typeof(object) && environment is not null)
                return method.CreateDelegate<T>(environment);
            throw new NotSupportedException("Unexpected work parameter signature");
        }
        if (method.ReturnType == typeof(double)) return Bind<Func<double>>();
        if (method.ReturnType == typeof(double?)) {
            var invoke = Bind<Func<double?>>();
            return () => invoke() ?? throw new InvalidOperationException("Undefined benchmark result");
        }
        if (typedPromise)
        {
            var invoke = Bind<Func<object>>();
            var value = method.ReturnType.GetField("value", BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new MissingFieldException("TypedPromise.value");
            object? result = null;
            Action evaluate = () => result = invoke();
            return () => {
                if (run(evaluate) != 0 || value.GetValue(result) is not double number)
                    throw new InvalidOperationException("Typed promise did not finish with a number");
                return number;
            };
        }
        if (method.ReturnType != typeof(object)) throw new NotSupportedException("Unexpected work return type");
        var call = Bind<Func<object>>();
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
