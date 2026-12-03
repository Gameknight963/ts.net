using System.Reflection;
using System.Runtime.Loader;
using Tsnet.Mlir;

public static class Number0Functions
{
    static object lastEnvironment = null!, lastReceiver = null!;
    static double? result;
    static int calls;
    public static double? Record(object environment, object receiver)
    {
        calls++; lastEnvironment = environment; lastReceiver = receiver; return result;
    }
    sealed class DifferentNumericVirtual(object value) : JsMethodFunction(null, null, "different", 0)
    {
        public override object InvokeWithReceiver(object receiver, object[] arguments) => value;
        public override double? InvokeMethodNumber0(object receiver) => 99;
    }
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Invalid(Action action)
    {
        try { action(); throw new Exception("Strict numeric result accepted null"); }
        catch (InvalidCastException) { }
    }
    internal static void Check()
    {
        const string source = """
            module {
              func.func private @record(!tsnet.value,!tsnet.value) -> !tsnet.number
              func.func private @adapter(%e: !tsnet.value,%r: !tsnet.value) -> !tsnet.number {
                %n = func.call @record(%e,%r) : (!tsnet.value,!tsnet.value) -> !tsnet.number
                return %n : !tsnet.number
              }
              func.func private @wrong(%e: !tsnet.value,%r: !tsnet.value) -> !tsnet.value { return %e : !tsnet.value }
              func.func @create(%e: !tsnet.value) -> !tsnet.value {
                %f = "tsnet.make_number0_function"(%e) {callee = @adapter, name = "zero", length = 0 : i32, source = "source text", ordinary = false} : (!tsnet.value) -> !tsnet.value
                return %f : !tsnet.value
              }
            }
            """;
        using var session = new MlirSession();
        var bindings = new Dictionary<string, MlirExternalBinding> {
            ["record"] = new("MlirBridge.Tests", "", "Number0Functions", "Record")
        };
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline }) {
            var context = new AssemblyLoadContext("number0 functions", isCollectible: true);
            try {
                var type = context.LoadFromStream(new MemoryStream(session.CompileAssembly(source, "Number0Functions", bindings, pipeline))).GetType("Program", true)!;
                var create = type.GetMethod("create")!.CreateDelegate<Func<object, object>>();
                object environment = new(), receiver = new();
                var function = (JsFunction)create(environment);
                Require(!ReferenceEquals(function, create(environment)) && function is not INumberArgumentFunction,
                    "Numeric zero-parameter functions lost identity or used receiverless dispatch");
                int delegates = 0;
                for (var t = function.GetType(); t != null; t = t.BaseType)
                    delegates += t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                        .Count(f => typeof(Delegate).IsAssignableFrom(f.FieldType));
                Require(delegates == 1, "Numeric zero-parameter function stored a second delegate");
                result = -0d; calls = 0;
                var number = Js.MlirInvokeMethodNumber0(function, receiver);
                Require(number.HasValue && BitConverter.DoubleToInt64Bits(number.Value) == long.MinValue &&
                    calls == 1 && ReferenceEquals(lastEnvironment, environment) && ReferenceEquals(lastReceiver, receiver), "Typed numeric call changed its payload/environment/receiver");
                foreach (var arguments in new[] { Array.Empty<object>(), new object[] { "not a number" }, new object[] { false, null!, "ignored" } }) {
                    object boxed = function.InvokeWithReceiver(receiver, arguments);
                    Require(boxed is double value && BitConverter.DoubleToInt64Bits(value) == long.MinValue &&
                        ReferenceEquals(lastReceiver, receiver), "General numeric call validated ignored arguments or lost its result");
                }
                function.InvokeReceiverArgument1(receiver, null!);
                Require(ReferenceEquals(lastReceiver, receiver), "Single argument changed the receiver");
                function.InvokeArgument1("ignored"); Require(ReferenceEquals(lastReceiver, Js.Undefined), "Free call lost undefined receiver");
                function.InvokeContinuation(false); Require(ReferenceEquals(lastReceiver, Js.Undefined), "Continuation lost undefined receiver");
                Js.MlirInvokeNumber0(function); Require(ReferenceEquals(lastReceiver, Js.Undefined), "Typed free call lost undefined receiver");
                result = double.NaN; Require(double.IsNaN(Js.MlirInvokeNumber0(function)!.Value), "NaN result changed");
                result = null; Require(Js.MlirInvokeNumber0(function) == null && ReferenceEquals(function.Invoke([]), Js.Undefined), "Undefined result became null");
                Require(function.GetSourceText() == "source text" && Equals(function.Get("name"), "zero") && Equals(function.Get("length"), 0d), "Function metadata changed");
                result = 7;
                var bound = Js.CallMethod(function.Get("bind"), function, [receiver, "ignored"]);
                Require(Js.MlirInvokeNumber0(bound) == 7 && ReferenceEquals(lastReceiver, receiver), "Bound fallback lost receiver");
                var handler = new JsDynamicObject();
                handler.Set("apply", new JsFunction((FunctionBody)(static _ => 12d), null, "apply", 3));
                var proxy = ((JsFunction)Js.BuiltinNamespace("Proxy")).Construct([function, handler]);
                Require(Js.MlirInvokeMethodNumber0(proxy, receiver) == 12, "Proxy apply trap bypassed");
                handler.Set("apply", new JsFunction((FunctionBody)(static _ => null!), null, "apply", 3));
                Invalid(() => Js.MlirInvokeNumber0(proxy));
                var ordinary = (JsFunction)Js.MlirFunctionNumber0(Record, environment, "Constructor", 0, "", true);
                Js.EnableNewTarget(ordinary);
                var instance = ordinary.Construct0();
                Require(ReferenceEquals(Js.ResolveThis(lastReceiver), instance) && ReferenceEquals(Js.NewTarget(lastReceiver), ordinary) &&
                    Js.InstanceOf(instance, ordinary), "Numeric function construction lost instance/new.target");
            } finally { context.Unload(); }
        }
        var different = new DifferentNumericVirtual(1d);
        Require(Js.MlirInvokeNumber0(different) == 1 && Js.MlirInvokeMethodNumber0(different, new object()) == 1,
            "Fallback started trusting a numeric virtual instead of ordinary invocation");
        var nullResult = new DifferentNumericVirtual(null!);
        Invalid(() => Js.MlirInvokeNumber0(nullResult)); Invalid(() => Js.MlirInvokeMethodNumber0(nullResult, Js.Undefined));
        foreach (string callee in new[] { "@missing", "@record", "@wrong", "7 : i32" }) {
            try { session.OptimizeSnapshot(source.Replace("callee = @adapter", "callee = " + callee)); throw new Exception("Invalid numeric zero-parameter adapter accepted"); }
            catch (MlirException) { }
        }
        foreach (var edit in new[] {
            ("length = 0 : i32", "length = -1 : i32"),
            ("ordinary = false", "ordinary = false, unknown = 1 : i32"),
            ("ordinary = false", "ordinary = false, field = 1 : i32"),
            ("ordinary = false", "ordinary = true, field = \"value\"")
        }) {
            try { session.OptimizeSnapshot(source.Replace(edit.Item1, edit.Item2)); throw new Exception("Invalid numeric function metadata accepted"); }
            catch (MlirException) { }
        }
        Console.WriteLine("PASS zero-parameter numeric functions, ignored arguments, receiver/constructor metadata and exact generic fallbacks");
    }
}
