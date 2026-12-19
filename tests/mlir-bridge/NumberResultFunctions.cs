using System.Reflection;
using System.Runtime.Loader;
using Tsnet.Mlir;

public static class NumberResultFunctions
{
    static object lastEnvironment = null!, lastReceiver = null!;
    static object[] lastArguments = null!;
    static double? lastNumber, result;
    static int typedCalls, generalCalls;
    public static double? Record(object environment, object receiver, double? value)
    {
        typedCalls++; lastEnvironment = environment; lastReceiver = receiver; lastNumber = value;
        return result;
    }
    public static object General(object environment, object receiver, object arguments)
    {
        generalCalls++; lastEnvironment = environment; lastReceiver = receiver; lastArguments = (object[])arguments;
        lastNumber = Js.MlirCheckedNumber(Js.MlirArgument(arguments, 0));
        return Js.BoxNumber(result);
    }
    sealed class DifferentEntry(object result) : JsFunction(null, null, "host", 1)
    {
        internal readonly List<object[]> Arguments = [];
        internal object Receiver = null!;
        public override object Invoke(object[] arguments) => InvokeWithReceiver(Js.Undefined, arguments);
        public override object InvokeWithReceiver(object receiver, object[] arguments)
        { Receiver = receiver; Arguments.Add(arguments); return result; }
        public override object InvokeReceiverNumber1(object receiver, double? value) => throw new Exception("Host numeric override trusted");
    }
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Invalid(Action action)
    {
        try { action(); } catch (InvalidCastException) { return; }
        throw new Exception("Invalid numeric value accepted");
    }
    internal static void Check()
    {
        CheckIntegerWorkers();
        CheckDoubleWorkers();
        const string source = """
            module {
              func.func private @record(!tsnet.value,!tsnet.value,!tsnet.number) -> !tsnet.number
              func.func private @record_general(!tsnet.value,!tsnet.value,!tsnet.value) -> !tsnet.value
              func.func private @typed(%e: !tsnet.value,%r: !tsnet.value,%v: !tsnet.number) -> !tsnet.number {
                %n = func.call @record(%e,%r,%v) : (!tsnet.value,!tsnet.value,!tsnet.number) -> !tsnet.number
                return %n : !tsnet.number
              }
              func.func private @general(%e: !tsnet.value,%r: !tsnet.value,%a: !tsnet.value) -> !tsnet.value {
                %v = func.call @record_general(%e,%r,%a) : (!tsnet.value,!tsnet.value,!tsnet.value) -> !tsnet.value
                return %v : !tsnet.value
              }
              func.func private @wrong(%e: !tsnet.value,%r: !tsnet.value,%v: !tsnet.number) -> i1 {
                %b = arith.constant false
                return %b : i1
              }
              func.func @create(%e: !tsnet.value) -> !tsnet.value {
                %f = "tsnet.make_function"(%e) {callee = @general, number1_callee = @typed, name = "numeric", length = 1 : i32, source = "number source", ordinary = true} : (!tsnet.value) -> !tsnet.value
                return %f : !tsnet.value
              }
              func.func @probe(%f: !tsnet.value) -> !tsnet.value {
                %e = "tsnet.known_closure_environment"(%f) {adapter = @typed} : (!tsnet.value) -> !tsnet.value
                return %e : !tsnet.value
              }
              func.func private @value_typed(%e: !tsnet.value,%r: !tsnet.value,%v: !tsnet.value) -> !tsnet.value {
                return %v : !tsnet.value
              }
              func.func @create_value(%e: !tsnet.value) -> !tsnet.value {
                %f = "tsnet.make_function"(%e) {callee = @general, value1_callee = @value_typed, name = "value", length = 1 : i32, source = "", ordinary = false} : (!tsnet.value) -> !tsnet.value
                return %f : !tsnet.value
              }
              func.func @probe_value(%f: !tsnet.value) -> !tsnet.value {
                %e = "tsnet.known_closure_environment"(%f) {adapter = @value_typed} : (!tsnet.value) -> !tsnet.value
                return %e : !tsnet.value
              }
              func.func @probe_general(%f: !tsnet.value) -> !tsnet.value {
                %e = "tsnet.known_closure_environment"(%f) {adapter = @general} : (!tsnet.value) -> !tsnet.value
                return %e : !tsnet.value
              }
            }
            """;
        using var session = new MlirSession();
        var bindings = new Dictionary<string, MlirExternalBinding> {
            ["record"] = new("MlirBridge.Tests", "", "NumberResultFunctions", "Record"),
            ["record_general"] = new("MlirBridge.Tests", "", "NumberResultFunctions", "General")
        };
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline }) {
            var context = new AssemblyLoadContext("numeric results", isCollectible: true);
            try {
                var type = context.LoadFromStream(new MemoryStream(session.CompileAssembly(source, "NumberResults", bindings, pipeline))).GetType("Program", true)!;
                var create = type.GetMethod("create")!.CreateDelegate<Func<object, object>>();
                var probe = type.GetMethod("probe")!.CreateDelegate<Func<object, object>>();
                object environment = new(), receiver = new();
                var function = (JsFunction)create(environment);
                object otherEnvironment = new();
                var other = (JsFunction)create(otherEnvironment);
                Require(ReferenceEquals(probe(function), environment) && ReferenceEquals(probe(other), otherEnvironment),
                    "Adapter guard reused the environment of another closure");
                Require(probe(Js.MlirFunctionNumberToNumber(General, Record, environment, "different", 1, "", false)) == null,
                    "Adapter guard accepted a different delegate with the same signature");
                var createValue = type.GetMethod("create_value")!.CreateDelegate<Func<object, object>>();
                var probeValue = type.GetMethod("probe_value")!.CreateDelegate<Func<object, object>>();
                var probeGeneral = type.GetMethod("probe_general")!.CreateDelegate<Func<object, object>>();
                var valueFunction = (JsFunction)createValue(environment);
                Require(ReferenceEquals(probeValue(valueFunction), environment) &&
                    ReferenceEquals(probeValue(createValue(otherEnvironment)), otherEnvironment) &&
                    probeGeneral(valueFunction) == null && probe(valueFunction) == null && probeValue(function) == null,
                    "Value adapter guard accepted a different delegate or returned the wrong environment");
                Require(ReferenceEquals(valueFunction.InvokeArgument1(receiver), receiver), "Value adapter lost argument identity");
                Require(!ReferenceEquals(function, other) && !ReferenceEquals(function.Get("prototype"), other.Get("prototype")), "Function/prototype identity shared");
                var delegates = new List<FieldInfo>();
                for (var t = function.GetType(); t != null; t = t.BaseType)
                    delegates.AddRange(t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(f => typeof(Delegate).IsAssignableFrom(f.FieldType)));
                Require(delegates.Count == 2 && delegates.All(f => ReferenceEquals(f.GetValue(function), f.GetValue(other))), "Typed/general adapter cache changed");
                result = -0d; typedCalls = generalCalls = 0;
                var value = Js.MlirInvokeNumber1(function, -0d);
                Require(value.HasValue && BitConverter.DoubleToInt64Bits(value.Value) == long.MinValue &&
                    BitConverter.DoubleToInt64Bits(lastNumber!.Value) == long.MinValue && typedCalls == 1 && generalCalls == 0 &&
                    ReferenceEquals(lastReceiver, Js.Undefined) && ReferenceEquals(lastEnvironment, environment), "Typed call changed values or context");
                result = null;
                Require(Js.MlirInvokeMethodNumber1(function, receiver, null) == null && lastNumber == null && ReferenceEquals(lastReceiver, receiver), "Nullable method call changed");
                Require(ReferenceEquals(Js.MlirCallFunctionNumber1(function, null), Js.Undefined), "Boxed numeric result lost undefined");
                result = double.NaN;
                Require(double.IsNaN((double)Js.MlirCallMethodNumber1(function, receiver, -0d)) && ReferenceEquals(lastReceiver, receiver), "Boxed numeric method changed");
                Require(double.IsNaN((double)function.InvokeReceiverNumber1(receiver, 2)), "Virtual boxed numeric entry changed");
                function.InvokeReceiverArgument1(receiver, Js.Undefined);
                Require(lastNumber == null, "Boxed numeric argument lost undefined");
                foreach (object invalid in new object[] { "bad", false, null! }) Invalid(() => function.InvokeReceiverArgument1(receiver, invalid));
                result = 7;
                function.InvokeWithReceiver(receiver, [3d, "extra"]);
                Require(generalCalls == 1 && lastArguments.Length == 2 && lastNumber == 3 && ReferenceEquals(lastReceiver, receiver), "General arity/receiver lost");
                function.Invoke([]);
                Require(generalCalls == 2 && lastNumber == null && lastArguments.Length == 0, "Missing argument fallback changed");
                object instance = function.Construct([5d]);
                Require(generalCalls == 3 && ReferenceEquals(lastReceiver, instance) && lastNumber == 5, "Constructor bypassed general adapter");
                object bound = Js.CallMethod(function.Get("bind"), function, [receiver]);
                Require(Js.MlirInvokeNumber1(bound, 2) == 7 && ReferenceEquals(lastReceiver, receiver), "Bound fallback lost receiver");
                var handler = new JsDynamicObject();
                handler.Set("apply", new JsFunction((FunctionBody)(static _ => 12d), null, "apply", 3));
                object proxy = ((JsFunction)Js.BuiltinNamespace("Proxy")).Construct([function, handler]);
                Require(probe(proxy) == null && probe(bound) == null, "Adapter guard bypassed proxy or bound semantics");
                Require(Js.MlirInvokeMethodNumber1(proxy, receiver, 2) == 12, "Proxy trap bypassed");
                Require(function.GetSourceText() == "number source" && Equals(function.Get("name"), "numeric") && Equals(function.Get("length"), 1d), "Function metadata changed");
            } finally { context.Unload(); }
        }
        var host = new DifferentEntry(4d);
        object hostReceiver = new();
        Require(Js.MlirInvokeNumber1(host, null) == 4 && ReferenceEquals(host.Receiver, Js.Undefined) &&
            ReferenceEquals(host.Arguments[0][0], Js.Undefined), "Free fallback lost undefined");
        Require(Js.MlirInvokeMethodNumber1(host, hostReceiver, -0d) == 4 && ReferenceEquals(host.Receiver, hostReceiver) &&
            BitConverter.DoubleToInt64Bits((double)host.Arguments[1][0]) == long.MinValue && !ReferenceEquals(host.Arguments[0], host.Arguments[1]), "Method fallback changed arguments");
        foreach (object invalid in new object[] { "bad", false, null! }) Invalid(() => Js.MlirInvokeNumber1(new DifferentEntry(invalid), 1));
        object oldShape = Js.MlirFunctionNumber1(General, static (_, _, _) => 5d, new object(), "old", 1, "old source", false);
        Require(Js.MlirInvokeNumber1(oldShape, 1) == 5, "Existing object-result numeric adapter lost its typed input entry");
        object badOldShape = Js.MlirFunctionNumber1(General, static (_, _, _) => "bad", new object(), "old", 1, "old source", false);
        Invalid(() => Js.MlirInvokeMethodNumber1(badOldShape, hostReceiver, 1));
        foreach (string callee in new[] { "@missing", "@record", "@general", "@wrong", "7 : i32" }) {
            try { session.OptimizeSnapshot(source.Replace("number1_callee = @typed", "number1_callee = " + callee)); throw new Exception("Invalid numeric result adapter accepted"); }
            catch (MlirException) { }
            if (callee != "@general") {
                try { session.OptimizeSnapshot(source.Replace("adapter = @typed", "adapter = " + callee)); throw new Exception("Invalid known closure adapter accepted"); }
                catch (MlirException) { }
            }
        }
        Console.WriteLine("PASS typed numeric callback results, cached adapters, nullable values and exact general fallbacks");
    }

    static void CheckDoubleWorkers()
    {
        const string source = """
            module {
              func.func @adjust(%environment: !tsnet.value, %number: !tsnet.number) -> !tsnet.number {
                %value = "tsnet.number_payload"(%number) : (!tsnet.number) -> f64
                %present = "tsnet.number_defined"(%number) : (!tsnet.number) -> i1
                %ten = arith.constant 10.0 : f64
                %above = arith.cmpf ogt, %value, %ten : f64
                %subtract = arith.andi %above, %present : i1
                cf.cond_br %subtract, ^change, ^keep
              ^change:
                %two = arith.constant 2.0 : f64
                %difference = arith.subf %value, %two : f64
                %true = arith.constant true
                %result = "tsnet.number_pack"(%difference, %true) : (f64, i1) -> !tsnet.number
                return %result : !tsnet.number
              ^keep:
                return %number : !tsnet.number
              }
              func.func @present(%environment: !tsnet.value, %value: f64) -> !tsnet.number {
                %true = arith.constant true
                %number = "tsnet.number_pack"(%value, %true) : (f64, i1) -> !tsnet.number
                %result = func.call @adjust(%environment, %number) : (!tsnet.value, !tsnet.number) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func @maybe(%environment: !tsnet.value, %value: !tsnet.number) -> !tsnet.number {
                %result = func.call @adjust(%environment, %value) : (!tsnet.value, !tsnet.number) -> !tsnet.number
                return %result : !tsnet.number
              }
            }
            """;
        using var session = new MlirSession();
        const string pipeline = "builtin.module(tsnet-integer-results,canonicalize)";
        string specialized = session.Optimize(source, pipeline);
        Require(specialized.Contains("func.func private @adjust_f64(%arg0: f64) -> f64") &&
            specialized.Contains("call @adjust_f64(") && specialized.Contains("call @adjust(") &&
            session.Optimize(specialized, pipeline) == specialized, "Present number calls lost their specialized or nullable entry");

        var context = new AssemblyLoadContext("double workers", isCollectible: true);
        try {
            var program = context.LoadFromStream(new MemoryStream(session.CompileAssembly(source, "DoubleWorkers", pipeline: pipeline)))
                .GetType("Program", true)!;
            var present = program.GetMethod("present")!.CreateDelegate<Func<object, double, double?>>();
            var maybe = program.GetMethod("maybe")!.CreateDelegate<Func<object, double?, double?>>();
            object environment = new();
            Require(present(environment, 13) == 11 && present(environment, 7) == 7 &&
                present(environment, double.PositiveInfinity) == double.PositiveInfinity &&
                double.IsNaN(present(environment, double.NaN)!.Value) &&
                BitConverter.DoubleToInt64Bits(present(environment, -0d)!.Value) == long.MinValue &&
                maybe(environment, null) is null && maybe(environment, 13) == 11,
                "Double worker changed a result or lost undefined");
        } finally { context.Unload(); }
        Console.WriteLine("PASS ordinary double calls and nullable number fallbacks");
    }

    static void CheckIntegerWorkers()
    {
        const string source = """
            module {
              func.func @signed(%value: i32, %positive: i1) -> !tsnet.number {
                cf.cond_br %positive, ^keep, ^negate
              ^keep:
                %left = arith.sitofp %value : i32 to f64
                %true = arith.constant true
                %first = "tsnet.number_pack"(%left, %true) : (f64, i1) -> !tsnet.number
                return %first : !tsnet.number
              ^negate:
                %zero = arith.constant 0 : i32
                %negative = arith.subi %zero, %value : i32
                %right = arith.sitofp %negative : i32 to f64
                %present = arith.constant true
                %second = "tsnet.number_pack"(%right, %present) : (f64, i1) -> !tsnet.number
                return %second : !tsnet.number
              }
              func.func @direct(%value: i32, %positive: i1) -> !tsnet.number {
                %result = func.call @signed(%value, %positive) : (i32, i1) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func @unsigned(%value: i32) -> !tsnet.number {
                %number = arith.uitofp %value : i32 to f64
                %true = arith.constant true
                %result = "tsnet.number_pack"(%number, %true) : (f64, i1) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func @optional(%value: i32, %present: i1) -> !tsnet.number {
                %number = arith.sitofp %value : i32 to f64
                %result = "tsnet.number_pack"(%number, %present) : (f64, i1) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func @other(%value: i32, %present: i1) -> !tsnet.number {
                %outside = func.call @unsigned(%value) : (i32) -> !tsnet.number
                %result = func.call @optional(%value, %present) : (i32, i1) -> !tsnet.number
                return %result : !tsnet.number
              }
            }
            """;
        using var session = new MlirSession();
        const string pipeline = "builtin.module(tsnet-integer-results,canonicalize)";
        string specialized = session.Optimize(source, pipeline);
        Require(specialized.Contains("func.func private @signed_i32(") &&
            specialized.Contains("call @signed_i32(") && !specialized.Contains("call @signed(") &&
            !specialized.Contains("@unsigned_i32") && !specialized.Contains("@optional_i32") &&
            session.Optimize(specialized, pipeline) == specialized, "Integer result workers changed ABI or failed to stabilize");
        const string nestedScope = """
              func.func @nested_scope() {
                builtin.module {
                  func.func private @signed(i32, i1) -> !tsnet.number
                  func.func @call_nested(%value: i32, %positive: i1) -> !tsnet.number {
                    %result = func.call @signed(%value, %positive) : (i32, i1) -> !tsnet.number
                    return %result : !tsnet.number
                  }
                }
                return
              }

            """;
        string scoped = session.Optimize(source.Insert(source.LastIndexOf('}'), nestedScope), pipeline);
        Require(scoped.Contains("call @signed_i32(") && scoped.Contains("call @signed("),
            "Integer result specialization rewrote a call to a shadowed symbol");
        var context = new AssemblyLoadContext("integer results", isCollectible: true);
        try {
            var program = context.LoadFromStream(new MemoryStream(session.CompileAssembly(source, "IntegerResults", pipeline: pipeline)))
                .GetType("Program", true)!;
            foreach (string name in new[] { "signed", "direct" }) {
                var call = program.GetMethod(name)!.CreateDelegate<Func<int, bool, double?>>();
                Require(call(51, true) == 51 && call(51, false) == -51 && call(int.MinValue, true) == int.MinValue,
                    "Integer result changed sign, value or public signature");
            }
            var unsigned = program.GetMethod("unsigned")!.CreateDelegate<Func<int, double?>>();
            var optional = program.GetMethod("other")!.CreateDelegate<Func<int, bool, double?>>();
            Require(unsigned(-1) == uint.MaxValue && optional(8, false) == null && optional(8, true) == 8,
                "Integer-result specialization changed the unsigned or missing-value ABI");
        } finally { context.Unload(); }
        Console.WriteLine("PASS integer results in direct calls, original signatures and numeric fallbacks");
    }
}
