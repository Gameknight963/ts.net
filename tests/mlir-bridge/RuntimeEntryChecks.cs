using System.Runtime.Loader;
using Tsnet.Mlir;

public static class RuntimeEntrySupport
{
    internal static readonly List<string> Events = [];
    internal static bool Fail;

    public static void Body()
    {
        Events.Add("body");
        Js.CallFunction(Js.BuiltinNamespace("queueMicrotask"), [new JsFunction((FunctionBody)(_ => {
            Events.Add("job");
            if (Fail) throw new InvalidOperationException("runtime entry test failure");
            return Js.Undefined;
        }), null, "test job", 0)]);
        if (Fail)
            Js.CallFunction(Js.BuiltinNamespace("queueMicrotask"), [new JsFunction((FunctionBody)(_ => {
                Events.Add("leftover job"); return Js.Undefined;
            }), null, "leftover job", 0)]);
    }
}

static class RuntimeEntryChecks
{
    internal static void Check()
    {
        const string source = "module { func.func private @body() func.func @entry() { func.call @body() : () -> () return } }";
        using var session = new MlirSession();
        var bindings = new Dictionary<string, MlirExternalBinding> {
            ["body"] = new("MlirBridge.Tests", "", "RuntimeEntrySupport", "Body")
        };
        foreach (bool useRuntimeEntry in new[] { false, true })
        {
            var context = new AssemblyLoadContext("runtime entry", isCollectible: true);
            try
            {
                using var stream = new MemoryStream(session.CompileAssembly(source, "RuntimeEntry", bindings,
                    entryFunction: "entry", useRuntimeEntry: useRuntimeEntry));
                var run = context.LoadFromStream(stream).EntryPoint!.CreateDelegate<Func<int>>();
                RuntimeEntrySupport.Events.Clear();
                if (run() != 0) throw new Exception("Entry returned failure");
                string expected = useRuntimeEntry ? "body,job" : "body";
                if (string.Join(',', RuntimeEntrySupport.Events) != expected) throw new Exception("Wrong entry scheduling");
                // Also clear the deliberately undrained job in the raw entry case.
                Js.Run(() => { });
                if (!useRuntimeEntry) continue;
                var previousError = Console.Error;
                using var error = new StringWriter();
                try
                {
                    Console.SetError(error);
                    RuntimeEntrySupport.Fail = true;
                    if (run() != 1 || !error.ToString().Contains("runtime entry test failure"))
                        throw new Exception("Job exception did not produce a failing entry status");
                }
                finally { RuntimeEntrySupport.Fail = false; Console.SetError(previousError); }
                RuntimeEntrySupport.Events.Clear();
                if (Js.Run(() => { }) != 0 || RuntimeEntrySupport.Events.Count != 0)
                    throw new Exception("Failed entry left queued work behind");
            }
            finally { context.Unload(); }
        }
        try
        {
            session.CompileAssembly(source, "MissingEntry", bindings, useRuntimeEntry: true);
            throw new Exception("Runtime entry accepted a missing body");
        }
        catch (InvalidDataException) { }
        Console.WriteLine("PASS runtime entry drains jobs, reports failures and preserves raw entry mode");
    }
}
