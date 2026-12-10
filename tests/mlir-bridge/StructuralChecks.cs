using System.Reflection;
using System.Runtime.Loader;
using System.Text.Json;
using Tsnet.Mlir;

public static class TestSupport
{
    static readonly double[] data = Enumerable.Range(0, 10000).Select(i => (double)i).ToArray();
    public static double[] Data() => data;
    public static bool Equal(string? a, string? b) => string.Equals(a, b, StringComparison.Ordinal);
    public static double Length(string text) => text.Length;
    public static void FailAfterReplacement() => throw new InvalidOperationException("after replacement");
}

static class StructuralChecks
{
    static void Require(bool value, string message) { if (!value) throw new Exception(message); }
    static void Same(double actual, double expected)
        => Require(double.IsNaN(expected) ? double.IsNaN(actual) :
            BitConverter.DoubleToInt64Bits(actual) == BitConverter.DoubleToInt64Bits(expected), $"{actual:R} != {expected:R}");
    static T Bind<T>(Type type, string name) where T : Delegate
        => type.GetMethod(name, BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic)!.CreateDelegate<T>();
    static void Execute(byte[] assembly, Action<Type> verify)
    {
        var context = new AssemblyLoadContext("MLIR correctness", isCollectible: true);
        try { using var stream = new MemoryStream(assembly); verify(context.LoadFromStream(stream).GetType("Program", true)!); }
        finally { context.Unload(); }
    }
    static readonly Dictionary<string, MlirExternalBinding> Bindings = new()
    {
        ["data"] = new("MlirBridge.Tests", "", "TestSupport", "Data"),
        ["text_equal"] = new("MlirBridge.Tests", "", "TestSupport", "Equal"),
        ["text_length"] = new("MlirBridge.Tests", "", "TestSupport", "Length")
    };
    static void CheckFixture(string name, Type program)
    {
        Same(Bind<Func<double>>(program, "work")(), name switch { "fast" => 4999950000, "slow" => 975000, _ => 4999500000 });
        if (name == "fast")
        {
            var kernel = Bind<Func<double, double, double>>(program, "kernel");
            foreach (double count in new[] { double.NaN, double.NegativeInfinity, -1, -0.0, 0, .5, 1, 1.5, 10 })
                foreach (double offset in new[] { -0.0, 0, 2.5, -10, double.NaN, double.PositiveInfinity })
                {
                    double expected = offset;
                    for (double i = 0; i < count; i++) expected += i;
                    Same(kernel(count, offset), expected);
                }
        }
        else if (name == "slow")
        {
            string[] keys = ["zero", "one", "two", "three", "four", "five", "six", "seven", "eight", "nine", "ten", "eleven", "twelve", "thirteen", "fourteen", "fifteen"];
            var transition = Bind<Func<string?, string>>(program, "transition");
            foreach (string? key in keys.Concat(new string?[] { "", "unknown", "ZERO", "😀", "\ud800", "ze\0ro", null }))
            {
                int index = Array.IndexOf(keys, key);
                Require(transition(key) == (index < 0 ? "zero" : keys[(index + 1) % keys.Length]), "String switch mismatch");
            }
        }
        else
        {
            var sum = Bind<Func<double[], long, double>>(program, "sum");
            foreach (double[] data in new[] { Array.Empty<double>(), new[] { -0.0 }, new[] { 1.5, -2.5, 4.0 }, new[] { double.NaN, 1 }, new[] { double.PositiveInfinity, double.NegativeInfinity } })
                foreach (long passes in new long[] { -1, 0, 1, 2, 5 })
                {
                    double expected = 0;
                    for (long pass = 0; pass < passes; pass++) foreach (double value in data) expected += value;
                    Same(sum(data, passes), expected);
                }
        }
    }
    static void Reject(MlirSession session, string source, bool allowUnknown = false, bool allowParseFailure = false)
    {
        try { session.CompileAssembly(source, "Rejected", pipeline: "builtin.module()", allowUnregisteredDialects: allowUnknown); }
        catch (InvalidDataException) { return; }
        catch (MlirException error) when (error.Status == 7 || (allowParseFailure && error.Status == 2)) { return; }
        throw new Exception("Unsupported emission was accepted");
    }

    delegate void ReplaceArray(ref byte[] current, byte[] replacement);

    static void ArrayReferences(MlirSession session)
    {
        const string source = """
            module {
              func.func private @fail()
              func.func @replace(%slot: memref<1x!tsnet.uint8_array, "tsnet.byref">, %replacement: !tsnet.uint8_array) {
                %zero = arith.constant 0 : index
                memref.store %replacement, %slot[%zero] : memref<1x!tsnet.uint8_array, "tsnet.byref">
                return
              }
              func.func @replace_and_fail(%slot: memref<1x!tsnet.uint8_array, "tsnet.byref">, %replacement: !tsnet.uint8_array) {
                func.call @replace(%slot, %replacement) : (memref<1x!tsnet.uint8_array, "tsnet.byref">, !tsnet.uint8_array) -> ()
                func.call @fail() : () -> ()
                return
              }
              func.func @round_trip(%original: !tsnet.uint8_array, %replacement: !tsnet.uint8_array) -> !tsnet.uint8_array {
                %zero = arith.constant 0 : index
                %slot = "tsnet.local"() : () -> memref<1x!tsnet.uint8_array, "tsnet.byref">
                memref.store %original, %slot[%zero] : memref<1x!tsnet.uint8_array, "tsnet.byref">
                func.call @replace(%slot, %replacement) : (memref<1x!tsnet.uint8_array, "tsnet.byref">, !tsnet.uint8_array) -> ()
                %result = memref.load %slot[%zero] : memref<1x!tsnet.uint8_array, "tsnet.byref">
                return %result : !tsnet.uint8_array
              }
            }
            """;
        var bindings = new Dictionary<string, MlirExternalBinding>
        {
            ["fail"] = new("MlirBridge.Tests", "", "TestSupport", "FailAfterReplacement")
        };
        foreach (var pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
            Execute(session.CompileAssembly(source, "ArrayReferences", bindings: bindings, pipeline: pipeline), program =>
            {
                byte[] original = [1], replacement = [2, 3];
                var roundTrip = Bind<Func<byte[], byte[], byte[]>>(program, "round_trip");
                Require(ReferenceEquals(roundTrip(original, replacement), replacement), "Replacement lost across the byref call");
                var failing = Bind<ReplaceArray>(program, "replace_and_fail");
                try
                {
                    failing(ref original, replacement);
                    throw new Exception("Expected replace_and_fail to throw");
                }
                catch (InvalidOperationException error) when (error.Message == "after replacement")
                {
                    Require(ReferenceEquals(original, replacement), "Replacement lost before throw");
                }
            });

        Reject(session, """
            module {
              func.func @escape(%slot: memref<1x!tsnet.uint8_array, "tsnet.byref">) -> memref<1x!tsnet.uint8_array, "tsnet.byref"> {
                return %slot : memref<1x!tsnet.uint8_array, "tsnet.byref">
              }
            }
            """);
        Reject(session, """
            module {
              func.func @nonzero(%slot: memref<1x!tsnet.uint8_array, "tsnet.byref">, %index: index) -> !tsnet.uint8_array {
                %result = memref.load %slot[%index] : memref<1x!tsnet.uint8_array, "tsnet.byref">
                return %result : !tsnet.uint8_array
              }
            }
            """);
    }

    public static void Run(string fixtures, string? output)
    {
        using var session = new MlirSession();
        ArrayReferences(session);
        var metrics = new List<object>();
        var cold = session.OptimizeSnapshotMeasured("module { func.func @warmup() { return } }");
        metrics.Add(new { phase = "first snapshot in this process", cold.Metrics });
        foreach (string name in new[] { "fast", "slow", "middle" })
        {
            string source = File.ReadAllText(Path.Combine(fixtures, name + ".mlir"));
            foreach (bool optimized in new[] { false, true })
            {
                string pipeline = optimized ? MlirSession.DefaultPipeline : "builtin.module()";
                var measured = session.OptimizeSnapshotMeasured(source, pipeline, name == "slow");
                metrics.Add(new { name, optimized, measured.Metrics });
                Require(measured.Module.Functions.Length != 0, "Snapshot lost functions");
                byte[] assembly = session.CompileAssembly(source, $"MLIR_{name}_{optimized}", Bindings, pipeline, name == "slow");
                Execute(assembly, program => CheckFixture(name, program));
                if (output != null) File.WriteAllBytes(Path.Combine(output, $"{name}-{(optimized ? "After" : "Before")}.dll"), assembly);
                Console.WriteLine($"PASS {name} {(optimized ? "optimized" : "unoptimized")} structural snapshot to IL");
            }
        }
        // A snapshot must remain valid after its native module is replaced and
        // its session disposed. No borrowed handles may leak through the DTO.
        MlirModuleSnapshot retained;
        using (var temporary = new MlirSession())
        {
            retained = temporary.OptimizeSnapshot("module { func.func @old() { return } }");
            temporary.OptimizeSnapshot("module { func.func @new() { return } }");
        }
        Require(retained.Functions.Single().NameHex == Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes("old")).ToLowerInvariant(), "Snapshot lifetime failure");

        // Both conditional edges target the same block with different values;
        // the backedge swaps block arguments and therefore needs parallel copies.
        const string swaps = """
            module {
              func.func @swap(%condition: i1) -> index {
                %zero = arith.constant 0 : index
                %one = arith.constant 1 : index
                %two = arith.constant 2 : index
                cf.cond_br %condition, ^loop(%one, %two, %zero, %two : index, index, index, index), ^loop(%two, %one, %zero, %one : index, index, index, index)
              ^loop(%a: index, %b: index, %i: index, %carry: index):
                %again = arith.cmpi slt, %i, %one : index
                cf.cond_br %again, ^body, ^done(%a, %carry : index, index)
              ^body:
                %next = arith.addi %i, %one : index
                cf.br ^loop(%b, %a, %next, %carry : index, index, index, index)
              ^done(%swapped: index, %unchanged: index):
                %result = arith.addi %swapped, %unchanged : index
                return %result : index
              }
              func.func @duplicate(%source: index) -> index {
                cf.br ^done(%source, %source : index, index)
              ^done(%left: index, %right: index):
                %sum = arith.addi %left, %right : index
                return %sum : index
              }
              func.func @large() -> index {
                %value = arith.constant 4294967297 : index
                return %value : index
              }
              func.func @truth() -> i1 {
                %value = arith.constant true
                return %value : i1
              }
              func.func @read(%data: memref<?xf64>, %index: index) -> f64 {
                %value = memref.load %data[%index] : memref<?xf64>
                return %value : f64
              }
              func.func @wrap() -> i64 {
                %max = arith.constant 9223372036854775807 : i64
                %one = arith.constant 1 : i64
                %result = arith.addi %max, %one : i64
                return %result : i64
              }
            }
            """;
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
            Execute(session.CompileAssembly(swaps, "BranchCopies", pipeline: pipeline), program =>
            {
                var swap = Bind<Func<bool, long>>(program, "swap");
                Require(swap(true) == 4 && swap(false) == 2, "Branch parallel copies/edge arguments failed");
                var duplicate = Bind<Func<long, long>>(program, "duplicate");
                Require(duplicate(23) == 46, "Branch copies lost a repeated source");
                if (pipeline == "builtin.module()")
                    Require(duplicate.Method.GetMethodBody()!.LocalVariables.Count == 4, "Independent copies used scratch locals");
                Require(Bind<Func<long>>(program, "large")() == 4294967297, "Index truncated to int32");
                Require(Bind<Func<bool>>(program, "truth")(), "i1 true bits were sign-extended");
                Require(Bind<Func<long>>(program, "wrap")() == long.MinValue, "i64 wraparound changed");
                var read = Bind<Func<double[], long, double>>(program, "read");
                Same(read([42], 0), 42);
                try { read([42], 4294967296); throw new Exception("Array index truncated"); }
                catch (OverflowException) { }
            });
        foreach (ulong bits in new ulong[] { 0, 0x8000000000000000, 0x3ff0000000000000, 0x7ff0000000000000, 0xfff0000000000000, 0x7ff8000000001234 })
        {
            string source = $"module {{ func.func @bits() -> f64 {{ %n = arith.constant 0x{bits:X16} : f64 return %n : f64 }} }}";
            Execute(session.CompileAssembly(source, "DoubleBits"), program =>
                Require(unchecked((ulong)BitConverter.DoubleToInt64Bits(Bind<Func<double>>(program, "bits")())) == bits, "Floating bits changed"));
        }
        Execute(session.CompileAssembly("module { func.func @text() -> !poc.string { %s = \"poc.string\"() {value = \"雪 // text\\00\"} : () -> !poc.string return %s : !poc.string } }",
            "StringBytes", allowUnregisteredDialects: true), program =>
            Require(Bind<Func<string>>(program, "text")() == "雪 // text\0", "String bytes changed"));
        string[] predicates = ["false", "oeq", "ogt", "oge", "olt", "ole", "one", "ord", "ueq", "ugt", "uge", "ult", "ule", "une", "uno", "true"];
        string comparisons = "module {" + string.Join("\n", predicates.Select((p, i) =>
            $"func.func @compare{i}(%a:f64,%b:f64)->i1 {{ %r=arith.cmpf {p}, %a, %b : f64 return %r : i1 }}")) + "}";
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
            Execute(session.CompileAssembly(comparisons, "Comparisons", pipeline: pipeline), program =>
            {
                double[] numbers = [-0.0, 0, 1, -1, double.NaN, double.PositiveInfinity, double.NegativeInfinity];
                for (int i = 0; i < predicates.Length; i++)
                {
                    var compare = Bind<Func<double, double, bool>>(program, "compare" + i);
                    foreach (double x in numbers) foreach (double y in numbers)
                    {
                        bool unordered = double.IsNaN(x) || double.IsNaN(y);
                        bool expected = i switch
                        {
                            0 => false, 1 => x == y, 2 => x > y, 3 => x >= y, 4 => x < y, 5 => x <= y,
                            6 => !unordered && x != y, 7 => !unordered, 8 => unordered || x == y,
                            9 => unordered || x > y, 10 => unordered || x >= y, 11 => unordered || x < y,
                            12 => unordered || x <= y, 13 => x != y, 14 => unordered, _ => true
                        };
                        Require(compare(x, y) == expected, "Floating comparison mismatch: " + predicates[i]);
                    }
                }
            });
        Reject(session, "module { func.func @bad(%x: f64) -> f64 { %r = arith.remf %x, %x : f64 return %r : f64 } }");
        Reject(session, "module { func.func @bad(%x: f64) -> f64 { %r = arith.addf %x, %x fastmath<fast> : f64 return %r : f64 } }");
        Reject(session, "module { func.func @bad(%x: i64) -> i64 { %r = arith.addi %x, %x overflow<nsw> : i64 return %r : i64 } }");
        Reject(session, "module { func.func @bad(%x: f64) -> f64 { %r = arith.addf %x, %x {tsnet.unhandled = true} : f64 return %r : f64 } }");
        Reject(session, "module { func.func @bad(%x: memref<4xf64, strided<[2], offset: 0>>) { return } }");
        Reject(session, "module { func.func @bad(%x: memref<4x!tsnet.collection_view>) { return } }", allowParseFailure: true);
        Reject(session, "module attributes {tsnet.index_bits = 32 : i32} { func.func @bad() { return } }");
        Reject(session, "module { func.func @bad() { \"poc.region\"() ({ \"poc.yield\"() : () -> () }) : () -> () return } }", allowUnknown: true);
        Reject(session, "module { func.func @bad() -> !poc.string { %s = \"poc.string\"() {value = \"\\FF\"} : () -> !poc.string return %s : !poc.string } }", allowUnknown: true);
        Reject(session, "module { func.func @bad() -> !poc.string { %s = \"poc.string\"() <{unhandled = true}> {value = \"x\"} : () -> !poc.string return %s : !poc.string } }", allowUnknown: true);
        if (output != null) File.WriteAllText(Path.Combine(output, "snapshot-metrics.json"), JsonSerializer.Serialize(metrics, new JsonSerializerOptions { WriteIndented = true }));
        Console.WriteLine("PASS structural ownership, branch copies, constants, index width and unsupported cases");
    }
}
