using System.Runtime.Loader;

static class AsyncChecks
{
    internal static void Check(string path)
    {
        var context = new AssemblyLoadContext("async rejection boundaries", isCollectible: true);
        try
        {
            var type = context.LoadFromAssemblyPath(Path.GetFullPath(path)).GetType("Program", true)!;
            JsFunction Factory(string name)
            {
                var method = type.GetMethods().Single(m => m.Name.StartsWith(name + "_f", StringComparison.Ordinal));
                return (JsFunction)(method.GetParameters().Length == 0 ? method.CreateDelegate<Func<object>>()()
                    : method.CreateDelegate<Func<object, object>>()(Js.MlirFrameCreate(Js.Undefined)));
            }
            var number = Factory("makeNumber");
            var results = new List<(bool Rejected, object Value)>();
            void Observe(JsFunction function, params object[] arguments)
            {
                object promise = function.Invoke(arguments); // A synchronous throw fails this check.
                if (!Js.InstanceOf(promise, Js.BuiltinNamespace("Promise"))) throw new Exception("Async callable did not return a Promise");
                object Record(bool rejected, object[] values) { results.Add((rejected, values[0])); return Js.Undefined; }
                Js.CallMethod(Js.Get(promise, "then"), promise, [
                    new JsFunction((FunctionBody)(values => Record(false, values)), null!, "fulfilled", 1),
                    new JsFunction((FunctionBody)(values => Record(true, values)), null!, "rejected", 1)]);
            }
            if (Js.Run(() =>
            {
                Observe(number, 5.0);
                Observe(number, "wrong");
                Observe(Factory("makeDefault"));
                Observe(Factory("makePattern"), (object)null!);
                Observe(Factory("makeReturn"));
            }) != 0) throw new Exception("Async boundary jobs failed");
            if (results.Count != 5 || results.Count(r => !r.Rejected && Js.Equal(r.Value, 5.0)) != 1 ||
                results.Count(r => r.Rejected && r.Value is string value && value == "bad default") != 1 ||
                results.Count(r => r.Rejected && Js.Get(r.Value, "name") is string name && name == "TypeError") != 3)
                throw new Exception("Argument/default/destructuring/assertion rejection boundaries failed");
            try { number.Construct([]); throw new Exception("Async function was constructable"); }
            catch (InvalidOperationException) { }
        }
        finally { context.Unload(); }
        Console.WriteLine("PASS async argument/default/destructuring/assertion errors reject without synchronous throws");
    }
}
