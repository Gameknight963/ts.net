using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;

static class Program
{
    sealed class Payload {internal readonly byte[] Bytes = new byte[4097];}
    sealed class Observation {internal bool Called, ReceiverAlive, PayloadAlive;}

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Collect()
    {
        for (int i = 0; i < 3; i++) {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }
    }

    static void Probe(WeakReference receiver, WeakReference payload, Action release, Observation observation)
    {
        release();
        Collect();
        observation.Called = true;
        observation.ReceiverAlive = receiver.IsAlive;
        observation.PayloadAlive = payload.IsAlive;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static (WeakReference Receiver, WeakReference Payload) Prepare(Action<object, object> install,
        Func<object> current, Action release, bool fallback, Observation observation)
    {
        object payload = new Payload();
        var payloadWitness = new WeakReference(payload);
        WeakReference receiverWitness = null;
        object tail = Js.GetUndefined();
        if (fallback) {
            var receiver = new JsDynamicObject();
            var getter = new JsFunction((FunctionBody)(_ => {
                Probe(receiverWitness!, payloadWitness, release, observation);
                return new JsFunction((FunctionBody)(_ => 7d), null, "", 0);
            }), null, "", 0);
            receiver.DefineAccessor("read", getter, 1);
            tail = receiver;
        }
        install(payload, tail);
        receiverWitness = new WeakReference(current());
        return (receiverWitness, payloadWitness);
    }

    static int Main(string[] args)
    {
        try {
            if (args.Length == 0) throw new ArgumentException("Pass the compiled fixture assembly path");
            AssemblyLoadContext.Default.Resolving += (_, name) => name.Name == "Tsnet.Runtime" ? typeof(Js).Assembly : null;
            Type program = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0])).GetType("Program")!;
            program.GetMethod("Body")!.Invoke(null, null);
            if (args.Contains("--require-fused")) {
                var methods = program.Assembly.GetTypes().SelectMany(type => type.GetMethods(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.DeclaredOnly)).ToArray();
                if (methods.Any(method => method.Name.StartsWith("Check_method_array_", StringComparison.Ordinal)))
                    throw new Exception("Method traversal still performs a separate validation pass");
                if (!methods.Any(method => method.Name.StartsWith("Try_element_", StringComparison.Ordinal) &&
                    method.GetParameters().Select(parameter => parameter.ParameterType).SequenceEqual(
                        new[] {typeof(object), typeof(object).MakeByRefType(), typeof(object).MakeByRefType(), typeof(int).MakeByRefType()})))
                    throw new Exception("Missing fused method guard with two layout tokens and a miss limit");
            }
            MethodInfo Find(string name) => program.GetMethods().Single(method => method.Name.StartsWith(name + "_f", StringComparison.Ordinal));
            var installMethod = Find("install");
            Action<object, object> install = (payload, tail) => installMethod.Invoke(null, [payload, tail]);
            var currentMethod = Find("current");
            Func<object> current = () => currentMethod.Invoke(null, null)!;
            var releaseMethod = Find("release");
            Action release = () => releaseMethod.Invoke(null, null);
            bool failed = false;
            string[] modes = args.Contains("--alias") ? ["aliasThrowing"] :
                ["success", "fallback", "throwing", "lateThrowing", "beforeThrowing", "finallyThrowing"];
            foreach (string mode in modes) {
                bool fallback = mode == "fallback", late = mode == "lateThrowing";
                var observation = new Observation();
                var witness = Prepare(install, current, release, fallback, observation);
                bool longLoop = args.Contains("--long");
                int prefix = longLoop ? 64 : 1;
                if (longLoop) Find("expand").Invoke(null, null);
                if (mode.Contains("Throwing", StringComparison.Ordinal) || mode == "throwing")
                    Find("prepareThrow").Invoke(null, [late]);
                Collect();
                if (!witness.Receiver.IsAlive || !witness.Payload.IsAlive)
                    throw new Exception("Live source failed to retain its receiver and factory payload");
                object total;
                if (fallback) total = Find("fallback").Invoke(null, null)!;
                else {
                    var probe = new JsFunction((FunctionBody)(_ => {
                        Probe(witness.Receiver, witness.Payload, release, observation);
                        return Js.GetUndefined();
                    }), null, "", 0);
                    string method = late ? "throwing" : mode;
                    try {
                        total = Find(method).Invoke(null, [probe])!;
                        if (mode == "finallyThrowing") throw new Exception("String length failed to throw");
                    } catch (TargetInvocationException error) when (mode == "finallyThrowing" && error.InnerException is InvalidOperationException) {
                        total = 0d;
                    }
                }
                double expected = fallback ? prefix + 7d : mode == "success" || late ? prefix : 0d;
                if (!Equals(total, expected)) throw new Exception($"Wrong prefix sum: {total}");
                if (!observation.Called) throw new Exception("Native probe did not run");
                Collect();
                bool receiverAfterReturn = witness.Receiver.IsAlive, payloadAfterReturn = witness.Payload.IsAlive;
                Console.WriteLine(JsonSerializer.Serialize(new {
                    mode,
                    receiverDuringProbe = observation.ReceiverAlive,
                    payloadDuringProbe = observation.PayloadAlive,
                    receiverAfterReturn,
                    payloadAfterReturn,
                    tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "default"
                }));
                failed |= receiverAfterReturn || payloadAfterReturn || args.Contains("--require-collected") &&
                    (observation.ReceiverAlive || observation.PayloadAlive);
            }
            return failed ? 1 : 0;
        } catch (Exception error) {Console.Error.WriteLine(error); return 1;}
    }
}
