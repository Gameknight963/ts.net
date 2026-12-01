using System.Reflection;
using System.Runtime.Loader;
using Tsnet.Mlir;

public static class ValueNumber2Functions
{
    static object lastEnvironment = null!, lastReceiver = null!, lastFirst = null!;
    static double? lastSecond, result;
    static int calls;
    public static double? Record(object environment, object receiver, object first, double? second)
    {
        calls++; lastEnvironment = environment; lastReceiver = receiver; lastFirst = first; lastSecond = second;
        return result;
    }
    public static object General(object environment, object receiver, object arguments) =>
        Js.BoxNumber(Record(environment, receiver, Js.MlirArgument(arguments, 0), Js.MlirCheckedNumber(Js.MlirArgument(arguments, 1))));
    sealed class DifferentTyped(object value) : JsFunction(null, null, "host", 2)
    {
        internal readonly List<object[]> Arguments = [];
        public override object Invoke(object[] arguments) { Arguments.Add(arguments); return value; }
        public override object InvokeWithReceiver(object receiver, object[] arguments) { Arguments.Add(arguments); return value; }
        public override double? InvokeValueNumber(object receiver, object first, double? second, bool isMethod) => 99;
    }
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    static void Invalid(Action action)
    {
        try { action(); } catch (InvalidCastException) { return; }
        throw new Exception("Wrong numeric value accepted");
    }
    internal static void Check()
    {
        const string source = """
            module {
              func.func private @record(!tsnet.value,!tsnet.value,!tsnet.value,!tsnet.number) -> !tsnet.number
              func.func private @general_record(!tsnet.value,!tsnet.value,!tsnet.value) -> !tsnet.value
              func.func private @general(%e: !tsnet.value,%r: !tsnet.value,%a: !tsnet.value) -> !tsnet.value {
                %v = func.call @general_record(%e,%r,%a) : (!tsnet.value,!tsnet.value,!tsnet.value) -> !tsnet.value
                return %v : !tsnet.value
              }
              func.func private @typed(%e: !tsnet.value,%r: !tsnet.value,%a: !tsnet.value,%b: !tsnet.number) -> !tsnet.number {
                %v = func.call @record(%e,%r,%a,%b) : (!tsnet.value,!tsnet.value,!tsnet.value,!tsnet.number) -> !tsnet.number
                return %v : !tsnet.number
              }
              func.func private @wrong(%e: !tsnet.value,%r: !tsnet.value,%a: !tsnet.value,%b: !tsnet.number) -> !tsnet.value { return %a : !tsnet.value }
              func.func @create(%e: !tsnet.value) -> !tsnet.value {
                %f = "tsnet.make_function"(%e) {callee = @general, value_number2_callee = @typed, name = "pair", length = 2 : i32, source = "pair source", ordinary = true} : (!tsnet.value) -> !tsnet.value
                return %f : !tsnet.value
              }
            }
            """;
        using var session = new MlirSession();
        var bindings = new Dictionary<string, MlirExternalBinding> {
            ["record"] = new("MlirBridge.Tests", "", "ValueNumber2Functions", "Record"),
            ["general_record"] = new("MlirBridge.Tests", "", "ValueNumber2Functions", "General")
        };
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline }) {
            var context = new AssemblyLoadContext("value number pair", isCollectible: true);
            try {
                var type = context.LoadFromStream(new MemoryStream(session.CompileAssembly(source, "ValueNumber2", bindings, pipeline))).GetType("Program", true)!;
                var create = type.GetMethod("create")!.CreateDelegate<Func<object, object>>();
                object environment = new(), receiver = new(), first = new();
                var function = (JsFunction)create(environment);
                var other = (JsFunction)create(new object());
                Require(!ReferenceEquals(function, other) && !ReferenceEquals(function.Get("prototype"), other.Get("prototype")), "Function or prototype identity shared");
                var delegates = new List<FieldInfo>();
                for (var t = function.GetType(); t != null; t = t.BaseType)
                    delegates.AddRange(t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(f => typeof(Delegate).IsAssignableFrom(f.FieldType)));
                Require(delegates.Count == 2 && delegates.All(f => ReferenceEquals(f.GetValue(function), f.GetValue(other))), "Stateless adapters were not cached");
                result = -0d; calls = 0;
                var value = Js.MlirInvokeValueNumber(function, receiver, first, -0d, true);
                Require(value.HasValue && BitConverter.DoubleToInt64Bits(value.Value) == long.MinValue &&
                    calls == 1 && ReferenceEquals(lastEnvironment, environment) && ReferenceEquals(lastReceiver, receiver) &&
                    ReferenceEquals(lastFirst, first) && BitConverter.DoubleToInt64Bits(lastSecond!.Value) == long.MinValue, "Typed pair changed values or context");
                Js.MlirInvokeValueNumber(function, receiver, first, null, false);
                Require(lastSecond == null && ReferenceEquals(lastReceiver, Js.Undefined), "Undefined parameter or free receiver changed");
                function.InvokeValuePairNumber(receiver, first, -0d, true);
                Require(ReferenceEquals(lastReceiver, receiver) && BitConverter.DoubleToInt64Bits(lastSecond!.Value) == long.MinValue,
                    "Boxed typed call changed its receiver or number");
                Invalid(() => function.InvokeValuePairNumber(receiver, first, null!, true));
                Require(function.InvokeWithReceiver(receiver, [first, 3d, "extra"]) is double && lastSecond == 3 && ReferenceEquals(lastReceiver, receiver), "General adapter lost arguments or receiver");
                function.Invoke([first]); Require(lastSecond == null, "Missing second argument lost undefined");
                Invalid(() => function.Invoke([first, "bad"]));
                result = double.NaN; Require(double.IsNaN(Js.MlirInvokeValueNumber(function, receiver, first, 1, true)!.Value), "NaN result changed");
                result = null; Require(Js.MlirInvokeValueNumber(function, receiver, first, 1, true) == null && ReferenceEquals(function.Invoke([first, 1d]), Js.Undefined), "Undefined result changed");
                result = 7;
                var bound = Js.CallMethod(function.Get("bind"), function, [receiver]);
                Require(Js.MlirInvokeValueNumber(bound, Js.Undefined, first, 2, false) == 7 && ReferenceEquals(lastReceiver, receiver), "Bound fallback lost receiver");
                var handler = new JsDynamicObject();
                handler.Set("apply", new JsFunction((FunctionBody)(static _ => 12d), null, "apply", 3));
                var proxy = ((JsFunction)Js.BuiltinNamespace("Proxy")).Construct([function, handler]);
                Require(Js.MlirInvokeValueNumber(proxy, receiver, first, 2, true) == 12, "Proxy trap bypassed");
                Require(function.GetSourceText() == "pair source" && Equals(function.Get("name"), "pair") && Equals(function.Get("length"), 2d), "Function metadata changed");
            } finally { context.Unload(); }
        }
        var host = new DifferentTyped(4d);
        Require(Js.MlirInvokeValueNumber(host, new object(), null!, 1, true) == 4 && Js.MlirInvokeValueNumber(host, Js.Undefined, null!, 2, false) == 4 &&
            host.Arguments.Count == 2 && !ReferenceEquals(host.Arguments[0], host.Arguments[1]) && Equals(host.Arguments[0][1], 1d), "Fallback trusted typed override or reused argument buffers");
        Invalid(() => Js.MlirInvokeValueNumber(new DifferentTyped(null!), Js.Undefined, null!, 1, false));
        var indexOf = Js.Get("abc", "indexOf");
        Require(Js.MlirInvokeValueNumber(indexOf, "abc", "b", 0, true) == 1, "Native string method fallback changed");
        foreach (string callee in new[] { "@missing", "@record", "@general", "@wrong", "7 : i32" }) {
            try { session.OptimizeSnapshot(source.Replace("value_number2_callee = @typed", "value_number2_callee = " + callee)); throw new Exception("Invalid pair adapter accepted"); }
            catch (MlirException) { }
        }
        foreach (string extra in new[] { ", number1_callee = @general", ", unknown = 1 : i32" }) {
            try { session.OptimizeSnapshot(source.Replace("value_number2_callee = @typed", "value_number2_callee = @typed" + extra)); throw new Exception("Invalid pair metadata accepted"); }
            catch (MlirException) { }
        }
        Console.WriteLine("PASS two-argument numeric callbacks, cached adapters, exact generic fallback and invalid IR");
    }
}
