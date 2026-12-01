using System.Runtime.Loader;
using Tsnet.Mlir;

public static class NumericAdapters
{
    static object lastEnvironment = null!, lastReceiver = null!, lastArguments = null!;
    static double? lastNumber;
    static int numericCalls, generalCalls;
    public static object Numeric(object environment, object receiver, double? value)
    {
        numericCalls++; lastEnvironment = environment; lastReceiver = receiver; lastNumber = value; return environment;
    }
    public static object General(object environment, object receiver, object arguments)
    {
        generalCalls++; lastEnvironment = environment; lastReceiver = receiver; lastArguments = arguments; return environment;
    }
    sealed class DifferentNumericEntry() : JsFunction(null, null, "host", 1), INumberArgumentFunction
    {
        internal object Receiver = null!;
        internal readonly List<object[]> Arguments = [];
        public override object Invoke(object[] arguments) { Receiver = Js.Undefined; Arguments.Add(arguments); return arguments[0]; }
        public override object InvokeWithReceiver(object receiver, object[] arguments) { Receiver = receiver; Arguments.Add(arguments); return arguments[0]; }
        public object InvokeNumberArgument(double? value) => throw new Exception("Receiverless numeric entry used");
        public override object InvokeReceiverNumber1(object receiver, double? value) => throw new Exception("Custom numeric entry used");
    }
    internal static void Check()
    {
        const string source = """
            module {
              func.func private @record(!tsnet.value,!tsnet.value,!tsnet.number) -> !tsnet.value
              func.func private @record_general(!tsnet.value,!tsnet.value,!tsnet.value) -> !tsnet.value
              func.func private @numeric(%e: !tsnet.value,%r: !tsnet.value,%n: !tsnet.number) -> !tsnet.value {
                %v = func.call @record(%e,%r,%n) : (!tsnet.value,!tsnet.value,!tsnet.number) -> !tsnet.value
                return %v : !tsnet.value
              }
              func.func private @general(%e: !tsnet.value,%r: !tsnet.value,%a: !tsnet.value) -> !tsnet.value {
                %v = func.call @record_general(%e,%r,%a) : (!tsnet.value,!tsnet.value,!tsnet.value) -> !tsnet.value
                return %v : !tsnet.value
              }
              func.func @create(%environment: !tsnet.value) -> !tsnet.value {
                %f = "tsnet.make_function"(%environment) {callee = @general, number1_callee = @numeric, name = "numeric", length = 1 : i32, ordinary = false, source = "source text"} : (!tsnet.value) -> !tsnet.value
                return %f : !tsnet.value
              }
            }
            """;
        using var session = new MlirSession();
        var bindings = new Dictionary<string, MlirExternalBinding> {
            ["record"] = new("MlirBridge.Tests", "", "NumericAdapters", "Numeric"),
            ["record_general"] = new("MlirBridge.Tests", "", "NumericAdapters", "General")
        };
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline }) {
            var context = new AssemblyLoadContext("numeric adapters", isCollectible: true);
            try {
                var type = context.LoadFromStream(new MemoryStream(session.CompileAssembly(source, "NumericAdapters", bindings, pipeline))).GetType("Program", true)!;
                var create = type.GetMethod("create")!.CreateDelegate<Func<object, object>>();
                object environment = new(), receiver = new();
                var function = (JsFunction)create(environment);
                if (ReferenceEquals(function, create(environment)) || function is INumberArgumentFunction)
                    throw new Exception("Numeric adapter lost fresh identity or used a receiverless interface");
                numericCalls = generalCalls = 0;
                function.InvokeReceiverNumber1(receiver, -0.0);
                if (numericCalls != 1 || generalCalls != 0 || !ReferenceEquals(lastEnvironment, environment) ||
                    !ReferenceEquals(lastReceiver, receiver) || BitConverter.DoubleToInt64Bits(lastNumber!.Value) != long.MinValue)
                    throw new Exception("Numeric entry lost environment, receiver or signed zero");
                function.InvokeReceiverArgument1(receiver, Js.Undefined);
                if (lastNumber.HasValue || numericCalls != 2) throw new Exception("Undefined numeric input lost its presence flag");
                function.InvokeArgument1(2.5);
                if (!ReferenceEquals(lastReceiver, Js.Undefined) || lastNumber != 2.5 || numericCalls != 3)
                    throw new Exception("Free single-value entry lost its undefined receiver");
                function.InvokeWithReceiver(receiver, new object[] { 3.0, 4.0 });
                if (generalCalls != 1 || numericCalls != 3 || ((object[])lastArguments).Length != 2 || !ReferenceEquals(lastReceiver, receiver))
                    throw new Exception("General call did not preserve all arguments and receiver");
                function.InvokeReceiver0(receiver);
                if (generalCalls != 2 || ((object[])lastArguments).Length != 0) throw new Exception("Zero-argument fallback lost");
                foreach (object invalid in new object[] { "bad", false, null! }) {
                    try { function.InvokeReceiverArgument1(receiver, invalid); throw new Exception("Invalid numeric argument accepted"); }
                    catch (InvalidCastException) { }
                }
                if (numericCalls != 3 || function.GetSourceText() != "source text") throw new Exception("Checked entry or source metadata changed");
                Js.MlirCallFunctionNumber1(function, -0.0);
                if (numericCalls != 4 || generalCalls != 2 || !ReferenceEquals(lastReceiver, Js.Undefined) ||
                    BitConverter.DoubleToInt64Bits(lastNumber!.Value) != long.MinValue)
                    throw new Exception("Typed free call lost signed zero or receiver");
                Js.MlirCallMethodNumber1(function, receiver, null);
                if (numericCalls != 5 || lastNumber.HasValue || !ReferenceEquals(lastReceiver, receiver))
                    throw new Exception("Typed method call lost undefined or receiver");
            } finally { context.Unload(); }
        }
        var host = new DifferentNumericEntry();
        object hostReceiver = new();
        Js.MlirCallFunctionNumber1(host, null);
        if (!ReferenceEquals(host.Receiver, Js.Undefined) || !ReferenceEquals(host.Arguments[0][0], Js.Undefined))
            throw new Exception("General free-call fallback changed");
        Js.MlirCallMethodNumber1(host, hostReceiver, -0.0);
        if (!ReferenceEquals(host.Receiver, hostReceiver) || host.Arguments[1].Length != 1 ||
            BitConverter.DoubleToInt64Bits((double)host.Arguments[1][0]) != long.MinValue || ReferenceEquals(host.Arguments[0], host.Arguments[1]))
            throw new Exception("General method fallback lost receiver, signed zero or fresh arguments");
        foreach (string target in new[] { "@missing", "@general", "7 : i32" }) {
            try { session.OptimizeSnapshot(source.Replace("number1_callee = @numeric", "number1_callee = " + target)); throw new Exception("Malformed numeric adapter accepted"); }
            catch (MlirException) { }
        }
        Console.WriteLine("PASS numeric adapters, receiver/environment identity, checked inputs and general arity fallbacks");
    }
}
