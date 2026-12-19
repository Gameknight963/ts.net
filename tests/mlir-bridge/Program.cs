using Tsnet.Mlir;

if (args.SequenceEqual(new[] { "--check-typed-only" }))
{
    try { TypedCodeChecks.Check(); }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    return;
}

if (args.SequenceEqual(new[] { "--check-object-records" }))
{
    try { ObjectRecords.Check(); }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    return;
}

if (args.SequenceEqual(new[] { "--check-value1-functions" }))
{
    try { Value1Functions.Check(); }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    return;
}

if (args.SequenceEqual(new[] { "--check-value-number2-functions" }))
{
    try { ValueNumber2Functions.Check(); }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    return;
}

if (args.SequenceEqual(new[] { "--check-number0-functions" }))
{
    try { Number0Functions.Check(); }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    return;
}

if (args.SequenceEqual(new[] { "--check-class-storage" }))
{
    try { GeneratedClassStorage.Check(); }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    return;
}

if (args.SequenceEqual(new[] { "--check-array-push" }))
{
    try { ArrayPushChecks.Check(); }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    return;
}

if (args.Length == 2 && args[0] == "--check-numeric-stores")
{
    try { NumericStoreChecks.Check(args[1]); }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    return;
}

if (args.SequenceEqual(new[] { "--check-numeric-adapters" }))
{
    try { NumericAdapters.Check(); }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    return;
}

if (args.Length == 2 && args[0] is "--check-unary-array-callbacks" or "--check-unary-array-predicates")
{
    try { ArrayCallbackChecks.Check(args[1], predicates: args[0] == "--check-unary-array-predicates"); }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    return;
}

if (args.Length == 2 && args[0] == "--check-packed-numeric-pairs")
{
    try { ArrayCallbackChecks.CheckPackedPairs(args[1]); }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    return;
}

if (args.SequenceEqual(new[] { "--check-source-locations" }))
{
    try { SourceLocations.Check(); }
    catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    return;
}

if (args.Length == 2 && args[0] == "--check-numeric-properties")
{
    try { NumericPropertyChecks.Check(args[1]); }
    catch (Exception error) { Console.Error.WriteLine(error.Message); Environment.ExitCode = 1; }
    return;
}

if (args.SequenceEqual(new[] { "--check-scalar-projection-loops" }))
{
    try { ScalarProjectionLoops.Check(); }
    catch (Exception error) { Console.Error.WriteLine(error.Message); Environment.ExitCode = 1; }
    return;
}

if (args.Length == 1 && args[0] == "--check-empty-cycle")
{
    try { EmptyCycles.Child(); }
    catch (Exception error) { Console.Error.WriteLine(error.Message); Environment.ExitCode = 1; }
    return;
}
if (args.Length == 2 && args[0] == "--check-async")
{
    AsyncChecks.Check(args[1]); return;
}
if (args.Length == 2 && args[0] == "--check-private")
{
    PrivateChecks.Check(args[1]); return;
}
if (args.Length == 2 && args[0] == "--check-classes")
{
    ClassChecks.Check(args[1]); return;
}
if (args.Length == 2 && args[0] == "--check-any")
{
    AnyChecks.Check(args[1]); return;
}
if (args.Length == 2 && args[0] == "--check-capture-boundaries")
{
    CaptureChecks.Boundaries(args[1]); return;
}
if (args.Length == 2 && args[0] == "--check-capture-roots")
{
    CaptureChecks.Roots(args[1]); return;
}
if (args.Length == 2 && args[0] == "--check-assertions")
{
    AssertionChecks.Check(args[1]);
    return;
}

if (args.Length == 2 && args[0] == "--check-parameters")
{
    ParameterChecks.Check(args[1]);
    return;
}

if (args.Length == 3 && args[0] == "--check-defined-loop")
{
    using var optimizer = new MlirSession();
    var snapshot = optimizer.OptimizeSnapshot(File.ReadAllText(args[1]));
    var function = snapshot.Functions.Single(f => System.Text.Encoding.UTF8.GetString(Convert.FromHexString(f.NameHex))
        .StartsWith(args[2] + "_f", StringComparison.Ordinal));
    var operations = function.Blocks.SelectMany(b => b.Operations).ToArray();
    if (operations.Any(o => o.Name.StartsWith("tsnet.string_pack", StringComparison.Ordinal) ||
        o.Name.StartsWith("tsnet.string_payload", StringComparison.Ordinal) || o.Name.StartsWith("tsnet.string_defined", StringComparison.Ordinal) ||
        o.Name.StartsWith("tsnet.boolean_", StringComparison.Ordinal) || o.Name is "tsnet.local" or "ub.poison" || o.Name.StartsWith("memref.", StringComparison.Ordinal)))
        throw new Exception("Defined scalar loop retained optional wrappers or local allocations");
    Console.WriteLine("PASS defined string/bool loop lost optional wrappers and local allocations");
    return;
}

if (args.Length is 3 or 4 && args[0] == "--optimize")
{
    using var optimizer = new MlirSession();
    string pipeline = args.Length == 3 ? MlirSession.DefaultPipeline :
        args[3] == "typed" ? MlirSession.TypedDefaultPipeline : args[3];
    File.WriteAllText(args[2], optimizer.Optimize(File.ReadAllText(args[1]), pipeline));
    return;
}

const string simple = "module { func.func @answer() -> i32 { %a = arith.constant 20 : i32 %b = arith.addi %a, %a : i32 return %b : i32 } }";
static void Require(bool condition, string message)
{
    if (!condition) throw new Exception(message);
}
static MlirException Reject(MlirSession session, string source, string pipeline = MlirSession.DefaultPipeline)
{
    try { session.Optimize(source, pipeline); }
    catch (MlirException error)
    {
        Require(error.Status != 0, "Missing failure status");
        Require(!string.IsNullOrWhiteSpace(error.Diagnostics), "Missing diagnostics");
        Require(session.Optimize(simple).Contains("40 : i32"), "Session failed to recover");
        return error;
    }
    throw new Exception("Invalid input was accepted");
}

using (var session = new MlirSession())
{
    string folded = session.Optimize(simple);
    Require(folded.Contains("40 : i32"), "Constant folding failed: " + folded);
    Require(Reject(session, "module { broken }").Diagnostics.Contains(":1:"), "Missing diagnostic location");
    Reject(session, "module { func.func @bad() -> i32 { return } }");
    Reject(session, simple, "builtin.module(not-a-real-pass)");
    Reject(session, simple, "func.func(canonicalize)");
    Reject(session, simple + "\0");
    Reject(session, simple, MlirSession.DefaultPipeline + "\0");
    var unicodeError = Reject(session, "module { func.func @bad() { func.call @\"é\"() : () -> () return } }");
    Require(unicodeError.Diagnostics.Contains("é"), "UTF-8 diagnostics were corrupted: " + unicodeError.Diagnostics);
    Require(session.Optimize("module { \"poc.marker\"() : () -> () }",
        allowUnregisteredDialects: true).Contains("poc.marker"), "Unknown dialect option lost");
    Reject(session, "module { \"poc.marker\"() : () -> () }");
}
for (int i = 0; i < 50; i++)
{
    using var session = new MlirSession();
    Require(session.Optimize(simple).Contains("40 : i32"), "Repeated ownership failed");
}
Parallel.For(0, 12, _ =>
{
    using var session = new MlirSession();
    Require(session.Optimize(simple).Contains("40 : i32"), "Parallel contexts interfered");
});
using (var shared = new MlirSession())
{
    Parallel.For(1, 25, number =>
    {
        string source = simple.Replace("20", number.ToString(System.Globalization.CultureInfo.InvariantCulture));
        Require(shared.Optimize(source).Contains($"{number * 2} : i32"), "Shared session mixed up outputs");
    });
}
for (int i = 0; i < 20; i++)
{
    var session = new MlirSession();
    var use = Task.Run(() =>
    {
        try { session.Optimize(simple); }
        catch (ObjectDisposedException) { }
    });
    session.Dispose();
    use.GetAwaiter().GetResult();
    session.Dispose();
    try { session.Optimize(simple); throw new Exception("Disposed session accepted work"); }
    catch (ObjectDisposedException) { }
}

{
    string fixtures = args.Length > 0 ? Path.GetFullPath(args[0]) : Path.Combine(AppContext.BaseDirectory, "fixtures");
    string? output = args.Length > 1 ? Path.GetFullPath(args[1]) : null;
    if (output != null) Directory.CreateDirectory(output);
    using var session = new MlirSession();
    foreach (string name in new[] { "fast", "slow", "middle" })
    {
        string result = session.Optimize(File.ReadAllText(Path.Combine(fixtures, name + ".mlir")),
            // These checked-in outputs were captured from the pinned CLI
            // with this exact pipeline. Default-pipeline execution is checked
            // separately below against the workload results.
            pipeline: "builtin.module(inline,sroa,mem2reg,canonicalize,cse,symbol-dce)",
            allowUnregisteredDialects: name == "slow");
        if (output != null) File.WriteAllText(Path.Combine(output, name + ".mlir"), result);
        string expected = File.ReadAllText(Path.Combine(fixtures, name + "-after.mlir"));
        Require(result.Replace("\r\n", "\n").Trim() == expected.Replace("\r\n", "\n").Trim(),
            name + " differs from the pinned CLI output");
        Console.WriteLine("PASS " + name + " native output matches CLI");
    }
    StructuralChecks.Run(fixtures, output);
}
Console.WriteLine("PASS MLIR parsing, diagnostics, failure recovery, ownership and concurrent disposal");
ScalarSlots.Check();
SourceLocations.Check();
NumericAdapters.Check();
NumberResultFunctions.Check();
NumericArrayWrites.Check();
NumericArrayConstructors.Check();
Number0Functions.Check();
ValueNumber2Functions.Check();
Value1Functions.Check();
ArrayPushChecks.Check();
GeneratedClassStorage.Check();
ObjectRecords.Check();
ValueSlots.Check();
NullableNumbers.Check();
ScalarProjectionLoops.Check();
OptionalPrimitives.Check();
IntegerComparisons.Check();
StringQueries.Check();
RuntimeEntryChecks.Check();
FunctionValues.Check();
NativeInputs.Check();
ClassFieldStorage.Check();
CaptureChecks.RuntimeCells();
ExceptionRegions.Check();
try { UsingChecks.Check(); }
catch (Exception error) { Console.Error.WriteLine(error.Message); Environment.ExitCode = 1; }
try { EmptyCycles.Check(); }
catch (Exception error) { Console.Error.WriteLine(error.Message); Environment.ExitCode = 1; }
