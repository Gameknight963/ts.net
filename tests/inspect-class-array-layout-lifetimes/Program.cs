using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.Json;

static class Program
{
    sealed class Payload { internal readonly byte[] Bytes = new byte[4097]; }
    sealed class Observation { internal bool Called, Alive; }

    [MethodImpl(MethodImplOptions.NoInlining)]
    static void Collect()
    {
        for (int i = 0; i < 3; i++) {
            GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
            GC.WaitForPendingFinalizers();
        }
    }

    static void Probe(WeakReference witness, Action release, Observation result)
    {
        release();
        Collect();
        result.Called = true;
        result.Alive = witness.IsAlive;
    }

    // The payload, instance, class and factory closure cannot escape this
    // native setup frame except through the generated program's source array.
    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference Prepare(Action<object, object> install, Action release,
        string mode, Observation observation)
    {
        object payload = new Payload();
        var witness = new WeakReference(payload);
        object tail = Js.GetUndefined();
        if (mode != "success") {
            var receiver = new JsDynamicObject();
            var setter = new JsFunction((FunctionBody)(_ => {
                Probe(witness, release, observation);
                return mode == "readFallback" ? "tail" : Js.GetUndefined();
            }), null, "", 1);
            receiver.DefineAccessor("name", setter, mode == "readFallback" ? 1 : 2);
            tail = receiver;
        }
        install(payload, tail);
        return witness;
    }

    static int Main(string[] args)
    {
        try {
            if (args.Length == 0) throw new ArgumentException("Pass the compiled fixture assembly path");
            AssemblyLoadContext.Default.Resolving += (_, name) => name.Name == "Tsnet.Runtime" ? typeof(Js).Assembly : null;
            Type program = AssemblyLoadContext.Default.LoadFromAssemblyPath(Path.GetFullPath(args[0])).GetType("Program")!;
            program.GetMethod("Body")!.Invoke(null, null);
            MethodInfo Find(string name) => program.GetMethods().Single(method => method.Name.StartsWith(name + "_f", StringComparison.Ordinal));
            var installMethod = Find("install");
            Action<object, object> install = (payload, tail) => installMethod.Invoke(null, new[] {payload, tail});
            var releaseMethod = Find("release");
            Action release = () => releaseMethod.Invoke(null, null);
            var successMethod = Find("success");
            Action<object> success = probe => successMethod.Invoke(null, new[] {probe});
            var fallbackMethod = Find("fallback");
            Action fallback = () => fallbackMethod.Invoke(null, null);
            var readFallbackMethod = Find("readFallback");
            bool failed = false;
            foreach (string mode in new[] {"success", "fallback", "readFallback"}) {
                var observation = new Observation();
                WeakReference witness = Prepare(install, release, mode, observation);
                Collect();
                if (!witness.IsAlive) throw new Exception("Live source failed to retain its factory capture");
                if (mode == "readFallback") {
                    object total = readFallbackMethod.Invoke(null, null)!;
                    if (!Equals(total, 11d)) throw new Exception($"Read fallback replayed or skipped a prefix: {total}");
                }
                else if (mode == "fallback") fallback();
                else {
                    var probe = new JsFunction((FunctionBody)(_ => {
                        Probe(witness, release, observation);
                        return Js.GetUndefined();
                    }), null, "", 0);
                    success(probe);
                }
                if (!observation.Called) throw new Exception("Native probe did not run");
                Collect();
                bool aliveAfterReturn = witness.IsAlive;
                Console.WriteLine(JsonSerializer.Serialize(new {
                    mode,
                    aliveDuringProbe = observation.Alive,
                    aliveAfterReturn,
                    tieredCompilation = Environment.GetEnvironmentVariable("DOTNET_TieredCompilation") ?? "default"
                }));
                failed |= aliveAfterReturn || observation.Alive && (mode == "readFallback" || args.Contains("--require-collected"));
            }
            // Cold write loops already retain their last receiver until return.
            return failed ? 1 : 0;
        } catch (Exception error) {Console.Error.WriteLine(error); return 1;}
    }
}
