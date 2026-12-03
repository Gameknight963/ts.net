using System.Runtime.Loader;
using Tsnet.Mlir;

static class OptionalPrimitives
{
    internal static void Check()
    {
        const string source = """
            module {
              func.func private @require_string(%payload: !tsnet.string, %flag: i1) -> !tsnet.string
              func.func @bool_roundtrip(%input: !tsnet.optional_boolean) -> !tsnet.optional_boolean {
                %p = "tsnet.boolean_payload"(%input) : (!tsnet.optional_boolean) -> i1
                %d = "tsnet.boolean_defined"(%input) : (!tsnet.optional_boolean) -> i1
                %r = "tsnet.boolean_pack"(%p, %d) : (i1, i1) -> !tsnet.optional_boolean
                return %r : !tsnet.optional_boolean
              }
              func.func @bool_projection(%input: i1, %flag: i1) -> i1 {
                %v = "tsnet.boolean_pack"(%input, %flag) : (i1, i1) -> !tsnet.optional_boolean
                %r = "tsnet.boolean_payload"(%v) : (!tsnet.optional_boolean) -> i1
                return %r : i1
              }
              func.func @string_roundtrip(%input: !tsnet.optional_string) -> !tsnet.optional_string {
                %p = "tsnet.string_payload"(%input) : (!tsnet.optional_string) -> !tsnet.string
                %d = "tsnet.string_defined"(%input) : (!tsnet.optional_string) -> i1
                %r = "tsnet.string_pack"(%p, %d) : (!tsnet.string, i1) -> !tsnet.optional_string
                return %r : !tsnet.optional_string
              }
              func.func @string_projection(%input: !tsnet.string, %flag: i1) -> !tsnet.string {
                %v = "tsnet.string_pack"(%input, %flag) : (!tsnet.string, i1) -> !tsnet.optional_string
                %r = "tsnet.string_payload"(%v) : (!tsnet.optional_string) -> !tsnet.string
                return %r : !tsnet.string
              }
              func.func @false_bool(%input: i1) -> i1 {
                %flag = arith.constant false
                %v = "tsnet.boolean_pack"(%input, %flag) : (i1, i1) -> !tsnet.optional_boolean
                %r = "tsnet.boolean_payload"(%v) : (!tsnet.optional_boolean) -> i1
                return %r : i1
              }
              func.func @false_string(%input: !tsnet.string) -> !tsnet.string {
                %flag = arith.constant false
                %v = "tsnet.string_pack"(%input, %flag) : (!tsnet.string, i1) -> !tsnet.optional_string
                %r = "tsnet.string_payload"(%v) : (!tsnet.optional_string) -> !tsnet.string
                return %r : !tsnet.string
              }
              func.func @length(%input: !tsnet.optional_string, %take: i1) -> f64 {
                cf.cond_br %take, ^yes, ^no
              ^yes:
                %payload = "tsnet.string_payload"(%input) : (!tsnet.optional_string) -> !tsnet.string
                %defined = "tsnet.string_defined"(%input) : (!tsnet.optional_string) -> i1
                %checked = func.call @require_string(%payload, %defined) : (!tsnet.string, i1) -> !tsnet.string
                %length = "tsnet.string_length"(%checked) : (!tsnet.string) -> f64
                return %length : f64
              ^no:
                %none = arith.constant -1.0 : f64
                return %none : f64
              }
              func.func @unused_length(%input: !tsnet.optional_string) {
                %payload = "tsnet.string_payload"(%input) : (!tsnet.optional_string) -> !tsnet.string
                %defined = "tsnet.string_defined"(%input) : (!tsnet.optional_string) -> i1
                %checked = func.call @require_string(%payload, %defined) : (!tsnet.string, i1) -> !tsnet.string
                %length = "tsnet.string_length"(%checked) : (!tsnet.string) -> f64
                return
              }
            }
            """;
        using var session = new MlirSession();
        string optimized = session.Optimize(source);
        string booleanRoundtrip = optimized[optimized.IndexOf("@bool_roundtrip", StringComparison.Ordinal)..optimized.IndexOf("@bool_projection", StringComparison.Ordinal)];
        string stringRoundtripBody = optimized[optimized.IndexOf("@string_roundtrip", StringComparison.Ordinal)..optimized.IndexOf("@string_projection", StringComparison.Ordinal)];
        if (booleanRoundtrip.Contains("tsnet.boolean_") || !stringRoundtripBody.Contains("tsnet.string_payload"))
            throw new Exception("Expected boolean repacking to disappear and string validation to remain");
        string folded = optimized[optimized.IndexOf("@false_bool", StringComparison.Ordinal)..optimized.IndexOf("@length", StringComparison.Ordinal)];
        if (folded.Contains("tsnet.boolean_") || folded.Contains("tsnet.string_pack") || folded.Contains("tsnet.string_payload"))
            throw new Exception("Known missing bool/string payloads did not materialize constants");
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
        {
            var context = new AssemblyLoadContext("optional primitive ABI", isCollectible: true);
            try
            {
                var bindings = new Dictionary<string, MlirExternalBinding> {
                    ["require_string"] = new("Tsnet.Runtime", "", "Js", "MlirRequireString")
                };
                using var stream = new MemoryStream(session.CompileAssembly(source, "OptionalPrimitives", bindings, pipeline: pipeline));
                var type = context.LoadFromStream(stream).GetType("Program", true)!;
                var boolRoundtrip = type.GetMethod("bool_roundtrip")!.CreateDelegate<Func<bool?, bool?>>();
                var boolProjection = type.GetMethod("bool_projection")!.CreateDelegate<Func<bool, bool, bool>>();
                var stringRoundtrip = type.GetMethod("string_roundtrip")!.CreateDelegate<Func<object, object>>();
                var stringProjection = type.GetMethod("string_projection")!.CreateDelegate<Func<string, bool, string>>();
                var falseBool = type.GetMethod("false_bool")!.CreateDelegate<Func<bool, bool>>();
                var falseString = type.GetMethod("false_string")!.CreateDelegate<Func<string, string>>();
                var length = type.GetMethod("length")!.CreateDelegate<Func<object, bool, double>>();
                var unused = type.GetMethod("unused_length")!.CreateDelegate<Action<object>>();
                foreach (bool? value in new bool?[] { true, false, null })
                    if (boolRoundtrip(value) != value) throw new Exception("Optional bool ABI lost value/presence");
                foreach (bool value in new[] { true, false })
                    if (boolProjection(value, true) != value || boolProjection(value, false) || falseBool(value))
                        throw new Exception("Optional bool projection changed");
                foreach (string value in new[] { "", "hello", "\ud800\0x", "😀", new string('x', 300) })
                    if (!ReferenceEquals(stringRoundtrip(value), value) || stringProjection(value, true) != value ||
                        stringProjection(value, false) != "" || falseString(value) != "")
                        throw new Exception("Optional string ABI/projection changed");
                if (!ReferenceEquals(stringRoundtrip(Js.Undefined), Js.Undefined))
                    throw new Exception("Optional string ABI lost singleton identity");
                if (length(Js.Undefined, false) != -1 || length("hello", true) != 5 || length("", true) != 0)
                    throw new Exception("Length changed or throwing guard moved onto skipped path");
                foreach (Action action in new Action[] { () => length(Js.Undefined, true), () => unused(Js.Undefined) })
                {
                    try { action(); throw new Exception("Missing string length did not throw"); }
                    catch (InvalidOperationException error) when (error.Message.Contains("undefined")) { }
                }
            }
            finally { context.Unload(); }
        }
        foreach (string invalid in new[] {
            "module {func.func @bad(%v:i1)->!tsnet.optional_boolean {%x=\"tsnet.boolean_pack\"(%v): (i1)->!tsnet.optional_boolean return %x:!tsnet.optional_boolean}}",
            "module {func.func @bad(%v:!tsnet.optional_string)->f64 {%x=\"tsnet.string_payload\"(%v):(!tsnet.optional_string)->f64 return %x:f64}}"
        })
        {
            try { session.Optimize(invalid); throw new Exception("Malformed optional operation accepted"); }
            catch (MlirException) { }
        }
        // These are compiler obligations. An unused result must not hide a
        // false/unknown obligation through DCE or an optimistic loop backedge.
        const string unusedProof = "module {func.func @proof(%flag:i1) { %s=\"tsnet.string_constant\"(){value=\"x\"}:()->!tsnet.string %v=\"tsnet.proven_string\"(%s,%flag):(!tsnet.string,i1)->!tsnet.string return }}";
        foreach (string input in new[] { unusedProof, unusedProof.Replace("%flag:i1", "").Replace("%s=", "%flag=arith.constant false %s=") })
        {
            try { session.CompileAssembly(input, "UnresolvedProof"); throw new Exception("Unresolved unused proof was erased"); }
            catch (MlirStringRepresentationException) { }
        }
        string trueProof = unusedProof.Replace("%flag:i1", "").Replace("%s=", "%flag=arith.constant true %s=");
        session.CompileAssembly(trueProof, "TrueProof");
        if (!ReferenceEquals(Js.MlirCheckedString(Js.Undefined), Js.Undefined) ||
            Js.MlirCheckedNumber(Js.Undefined).HasValue || Js.MlirCheckedBoolean(Js.Undefined).HasValue)
            throw new Exception("Checked primitive result changed undefined to null/defined");
        foreach (Action action in new Action[] {
            () => Js.MlirCheckedString(null!), () => Js.MlirCheckedString(double.NaN),
            () => Js.MlirCheckedNumber(null!), () => Js.MlirCheckedNumber("text"),
            () => Js.MlirCheckedBoolean(null!), () => Js.MlirCheckedBoolean(0.0)
        })
        {
            try { action(); throw new Exception("Incompatible checked primitive result was accepted"); }
            catch (InvalidCastException) { }
        }
        const string loopProof = """
            module {
              func.func @loop(%initial: i1) {
                %s = "tsnet.string_constant"() {value="x"} : () -> !tsnet.string
                %true = arith.constant true
                cf.br ^loop(%initial : i1)
              ^loop(%flag: i1):
                %unused = "tsnet.proven_string"(%s, %flag) : (!tsnet.string, i1) -> !tsnet.string
                cf.br ^loop(%true : i1)
              }
            }
            """;
        try { session.CompileAssembly(loopProof, "CircularProof"); throw new Exception("Loop proved its own initial obligation from backedge"); }
        catch (MlirStringRepresentationException) { }
        Console.WriteLine("PASS optional bool/string ABI, singleton identity, canonical payloads and projection folds");
    }
}
