using System.Reflection;
using System.Runtime.Loader;
using Tsnet.Mlir;

public static class Value1Functions
{
    static object lastEnvironment = null!, lastReceiver = null!;
    static int calls;
    public static object Record(object environment, object receiver, object value)
    {
        calls++; lastEnvironment = environment; lastReceiver = receiver; return value;
    }
    public static object General(object environment, object receiver, object arguments) =>
        Record(environment, receiver, Js.MlirArgument(arguments, 0));
    public static object Numeric(object environment, object receiver, double? value) => Record(environment, receiver, Js.BoxNumber(value));
    public static object GeneralNumeric(object environment, object receiver, object arguments) =>
        Numeric(environment, receiver, Js.MlirCheckedNumber(Js.MlirArgument(arguments, 0)));
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    internal static void Check()
    {
        const string source = """
            module {
              func.func private @record(!tsnet.value,!tsnet.value,!tsnet.value) -> !tsnet.value
              func.func private @general_record(!tsnet.value,!tsnet.value,!tsnet.value) -> !tsnet.value
              func.func private @numeric_record(!tsnet.value,!tsnet.value,!tsnet.number) -> !tsnet.value
              func.func private @general_numeric(!tsnet.value,!tsnet.value,!tsnet.value) -> !tsnet.value
              func.func private @general(%e: !tsnet.value,%r: !tsnet.value,%a: !tsnet.value) -> !tsnet.value {
                %v = func.call @general_record(%e,%r,%a) : (!tsnet.value,!tsnet.value,!tsnet.value) -> !tsnet.value
                return %v : !tsnet.value
              }
              func.func private @typed(%e: !tsnet.value,%r: !tsnet.value,%a: !tsnet.value) -> !tsnet.value {
                %v = func.call @record(%e,%r,%a) : (!tsnet.value,!tsnet.value,!tsnet.value) -> !tsnet.value
                return %v : !tsnet.value
              }
              func.func private @number_general(%e: !tsnet.value,%r: !tsnet.value,%a: !tsnet.value) -> !tsnet.value {
                %v = func.call @general_numeric(%e,%r,%a) : (!tsnet.value,!tsnet.value,!tsnet.value) -> !tsnet.value
                return %v : !tsnet.value
              }
              func.func private @number_typed(%e: !tsnet.value,%r: !tsnet.value,%a: !tsnet.number) -> !tsnet.value {
                %v = func.call @numeric_record(%e,%r,%a) : (!tsnet.value,!tsnet.value,!tsnet.number) -> !tsnet.value
                return %v : !tsnet.value
              }
              func.func @create(%e: !tsnet.value) -> !tsnet.value {
                %f = "tsnet.make_function"(%e) {callee = @general, value1_callee = @typed, name = "value", length = 1 : i32, source = "value source", ordinary = true} : (!tsnet.value) -> !tsnet.value
                return %f : !tsnet.value
              }
              func.func @create_number(%e: !tsnet.value) -> !tsnet.value {
                %f = "tsnet.make_function"(%e) {callee = @number_general, number1_callee = @number_typed, name = "number", length = 1 : i32, source = "number source", ordinary = false} : (!tsnet.value) -> !tsnet.value
                return %f : !tsnet.value
              }
            }
            """;
        using var session = new MlirSession();
        var bindings = new Dictionary<string, MlirExternalBinding> {
            ["record"] = new("MlirBridge.Tests", "", "Value1Functions", "Record"),
            ["general_record"] = new("MlirBridge.Tests", "", "Value1Functions", "General"),
            ["numeric_record"] = new("MlirBridge.Tests", "", "Value1Functions", "Numeric"),
            ["general_numeric"] = new("MlirBridge.Tests", "", "Value1Functions", "GeneralNumeric")
        };
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline }) {
            var context = new AssemblyLoadContext("value1 functions", isCollectible: true);
            try {
                var type = context.LoadFromStream(new MemoryStream(session.CompileAssembly(source, "Value1", bindings, pipeline))).GetType("Program", true)!;
                var create = type.GetMethod("create")!.CreateDelegate<Func<object, object>>();
                object environment = new(), receiver = new();
                var function = (JsFunction)create(environment);
                var other = (JsFunction)create(new object());
                Require(!ReferenceEquals(function, other) && !ReferenceEquals(function.Get("prototype"), other.Get("prototype")), "Function identity shared");
                var fields = new List<FieldInfo>();
                for (var t = function.GetType(); t != null; t = t.BaseType)
                    fields.AddRange(t.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Where(f => typeof(Delegate).IsAssignableFrom(f.FieldType)));
                Require(fields.Count == 2 && fields.All(f => ReferenceEquals(f.GetValue(function), f.GetValue(other))), "Value/general body cache changed");
                object[] inputs = [Js.Undefined, null!, new object(), new object[] {1d}, new JsArray(0), new JsFunction(null, null, "input", 0), "text", false, -0d, double.NaN];
                foreach (object value in inputs) {
                    calls = 0;
                    Require(ReferenceEquals(function.InvokeReceiverArgument1(receiver, value), value) && calls == 1 &&
                        ReferenceEquals(lastEnvironment, environment) && ReferenceEquals(lastReceiver, receiver), "Raw single value changed or was interpreted as arguments");
                    Require(ReferenceEquals(function.InvokeArgument1(value), value) && ReferenceEquals(lastReceiver, Js.Undefined), "Free value call changed receiver");
                    Require(ReferenceEquals(function.InvokeContinuation(value), value) && ReferenceEquals(lastReceiver, Js.Undefined), "Continuation changed value or receiver");
                    Require(ReferenceEquals(function.Invoke([value, "extra"]), value), "General extra-argument fallback changed value");
                }
                Require(ReferenceEquals(function.Invoke([]), Js.Undefined), "Missing first argument changed");
                Require(function.GetSourceText() == "value source" && Equals(function.Get("name"), "value") && Equals(function.Get("length"), 1d), "Function metadata changed");
                var numeric = (JsFunction)type.GetMethod("create_number")!.Invoke(null, [environment])!;
                Require(Equals(numeric.InvokeContinuation(4d), 4d) && ReferenceEquals(lastReceiver, Js.Undefined), "Numeric continuation changed");
                Require(ReferenceEquals(numeric.InvokeContinuation(Js.Undefined), Js.Undefined), "Missing numeric continuation changed");
                calls = 0;
                try { numeric.InvokeContinuation("bad"); throw new Exception("Invalid numeric continuation accepted"); }
                catch (InvalidCastException) { }
                Require(calls == 0, "Invalid numeric continuation entered body");
            } finally { context.Unload(); }
        }
        foreach (string callee in new[] { "@missing", "@record", "@number_typed", "7 : i32" }) {
            try { session.OptimizeSnapshot(source.Replace("value1_callee = @typed", "value1_callee = " + callee)); throw new Exception("Invalid value adapter accepted"); }
            catch (MlirException) { }
        }
        foreach (string extra in new[] { ", number1_callee = @number_typed", ", value_number2_callee = @number_typed", ", unknown = 1 : i32" }) {
            try { session.OptimizeSnapshot(source.Replace("value1_callee = @typed", "value1_callee = @typed" + extra)); throw new Exception("Invalid value metadata accepted"); }
            catch (MlirException) { }
        }
        Console.WriteLine("PASS single-value functions, opaque array values, cached adapters and checked continuations");
    }
}
