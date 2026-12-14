using System.Runtime.Loader;
using Tsnet.Mlir;

static class NullableNumbers
{
    internal static void Check()
    {
        const string source = """
            module {
              func.func @roundtrip(%input: !tsnet.number) -> !tsnet.number {
                %p = "tsnet.number_payload"(%input) : (!tsnet.number) -> f64
                %d = "tsnet.number_defined"(%input) : (!tsnet.number) -> i1
                %result = "tsnet.number_pack"(%p, %d) : (f64, i1) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func @mixed(%left: !tsnet.number, %right: !tsnet.number) -> !tsnet.number {
                %p = "tsnet.number_payload"(%left) : (!tsnet.number) -> f64
                %d = "tsnet.number_defined"(%right) : (!tsnet.number) -> i1
                %result = "tsnet.number_pack"(%p, %d) : (f64, i1) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func @pack(%input: f64, %defined: i1) -> !tsnet.number {
                %result = "tsnet.number_pack"(%input, %defined) : (f64, i1) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func @projection(%input: f64, %defined: i1) -> f64 {
                %number = "tsnet.number_pack"(%input, %defined) : (f64, i1) -> !tsnet.number
                %payload = "tsnet.number_payload"(%number) : (!tsnet.number) -> f64
                return %payload : f64
              }
              func.func @choose(%input: f64, %defined: i1, %fallback: f64) -> f64 {
                %number = "tsnet.number_pack"(%input, %defined) : (f64, i1) -> !tsnet.number
                %payload = "tsnet.number_payload"(%number) : (!tsnet.number) -> f64
                %result = arith.select %defined, %payload, %fallback : f64
                return %result : f64
              }
              func.func @independent(%input: f64, %defined: i1, %pick: i1, %fallback: f64) -> f64 {
                %number = "tsnet.number_pack"(%input, %defined) : (f64, i1) -> !tsnet.number
                %payload = "tsnet.number_payload"(%number) : (!tsnet.number) -> f64
                %result = arith.select %pick, %payload, %fallback : f64
                return %result : f64
              }
              func.func @present_number(%input: f64) -> !tsnet.number {
                %true = arith.constant true
                %result = "tsnet.number_pack"(%input, %true) : (f64, i1) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func @present_boolean(%input: i1) -> !tsnet.optional_boolean {
                %true = arith.constant true
                %result = "tsnet.boolean_pack"(%input, %true) : (i1, i1) -> !tsnet.optional_boolean
                return %result : !tsnet.optional_boolean
              }
              func.func @missing_payload(%input: f64) -> f64 {
                %false = arith.constant false
                %number = "tsnet.number_pack"(%input, %false) : (f64, i1) -> !tsnet.number
                %payload = "tsnet.number_payload"(%number) : (!tsnet.number) -> f64
                return %payload : f64
              }
            }
            """;
        using var session = new MlirSession();
        string optimized = session.Optimize(source);
        int mixedStart = optimized.IndexOf("@mixed", StringComparison.Ordinal);
        string roundtripBody = optimized[..mixedStart];
        string mixedBody = optimized[mixedStart..optimized.IndexOf("@pack", StringComparison.Ordinal)];
        if (roundtripBody.Contains("tsnet.number_") || !mixedBody.Contains("tsnet.number_pack"))
            throw new Exception("Expected only the repeated packing of the same number to disappear");
        if (session.Optimize(optimized, "builtin.module(tsnet-remove-scalar-repacks)") != optimized)
            throw new Exception("Removing repeated packing did not stabilize");
        string chooseBody = optimized[optimized.IndexOf("@choose", StringComparison.Ordinal)..
            optimized.IndexOf("@independent", StringComparison.Ordinal)];
        if (chooseBody.Contains("tsnet.number_payload") || chooseBody.Contains("tsnet.number_pack"))
            throw new Exception("Selection of a known-present payload did not fold");
        string missingBody = optimized[optimized.IndexOf("@missing_payload", StringComparison.Ordinal)..];
        if (missingBody.Contains("tsnet.number_payload") || missingBody.Contains("tsnet.number_pack"))
            throw new Exception("Known-missing payload did not fold to arithmetic zero");
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
        {
            var context = new AssemblyLoadContext("nullable number ABI", isCollectible: true);
            try
            {
                using var stream = new MemoryStream(session.CompileAssembly(source, "NullableNumbers", pipeline: pipeline));
                var type = context.LoadFromStream(stream).GetType("Program", true)!;
                var roundtrip = type.GetMethod("roundtrip")!.CreateDelegate<Func<double?, double?>>();
                var mixed = type.GetMethod("mixed")!.CreateDelegate<Func<double?, double?, double?>>();
                var pack = type.GetMethod("pack")!.CreateDelegate<Func<double, bool, double?>>();
                var projection = type.GetMethod("projection")!.CreateDelegate<Func<double, bool, double>>();
                var choose = type.GetMethod("choose")!.CreateDelegate<Func<double, bool, double, double>>();
                var independent = type.GetMethod("independent")!.CreateDelegate<Func<double, bool, bool, double, double>>();
                var presentNumber = type.GetMethod("present_number")!.CreateDelegate<Func<double, double?>>();
                var presentBoolean = type.GetMethod("present_boolean")!.CreateDelegate<Func<bool, bool?>>();
                var missingPayload = type.GetMethod("missing_payload")!.CreateDelegate<Func<double, double>>();
                if (roundtrip(null).HasValue) throw new Exception("Missing number became defined");
                if (mixed(3, 7) != 3 || mixed(3, null).HasValue || mixed(null, 7) != 0)
                    throw new Exception("Packing independent payload and presence changed");
                if (presentBoolean(false) != false || presentBoolean(true) != true)
                    throw new Exception("A constant presence flag changed a present boolean");
                foreach (double value in new[] { -0.0, 0.0, 3.5, double.NaN, double.PositiveInfinity })
                {
                    if (BitConverter.DoubleToInt64Bits(roundtrip(value)!.Value) != BitConverter.DoubleToInt64Bits(value) ||
                        BitConverter.DoubleToInt64Bits(pack(value, true)!.Value) != BitConverter.DoubleToInt64Bits(value) ||
                        BitConverter.DoubleToInt64Bits(presentNumber(value)!.Value) != BitConverter.DoubleToInt64Bits(value) ||
                        pack(value, false).HasValue ||
                        BitConverter.DoubleToInt64Bits(choose(value, true, -7)) != BitConverter.DoubleToInt64Bits(value) ||
                        choose(value, false, -7) != -7 || independent(value, false, true, -7) != 0 ||
                        independent(value, true, false, -7) != -7 ||
                        BitConverter.DoubleToInt64Bits(projection(value, true)) != BitConverter.DoubleToInt64Bits(value) ||
                        BitConverter.DoubleToInt64Bits(projection(value, false)) != 0 ||
                        BitConverter.DoubleToInt64Bits(missingPayload(value)) != 0)
                        throw new Exception("Nullable ABI or projection folding changed payload/presence");
                }
            }
            finally { context.Unload(); }
        }
        Console.WriteLine("PASS nullable number ABI, signed zero, missing payload and conditional projection");
    }
}
