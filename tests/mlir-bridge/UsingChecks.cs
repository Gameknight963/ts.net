static class UsingChecks
{
    static object Helper(string name, params object[] values) => ((JsFunction)Js.BuiltinNamespace(name)).Invoke(values);
    static JsFunction Function(FunctionBody body) => new(body, null!, "", 0);
    internal static void Check()
    {
        foreach (bool asynchronousMethod in new[] { false, true })
        {
            var events = new List<string>();
            if (Js.Run(() =>
            {
                object state = Helper("__usingStack");
                JsDynamicObject Resource(string symbol, FunctionBody body)
                {
                    var resource = new JsDynamicObject();
                    resource.Set(Js.PropertyKey(Js.Get(Js.BuiltinNamespace("Symbol"), symbol)), Function(body));
                    return resource;
                }
                Helper("__usingAddAsync", state, Resource("dispose", _ => { events.Add("first"); return Js.Undefined; }));
                Helper("__usingAddAsync", state, Resource(asynchronousMethod ? "asyncDispose" : "dispose", _ =>
                {
                    events.Add("second");
                    ((JsFunction)Js.BuiltinNamespace("queueMicrotask")).Invoke([Function(_ => { events.Add("queued"); return Js.Undefined; })]);
                    throw Js.MakeThrown("dispose-error");
                }));
                object promise = Helper("__usingDisposeAsync", state);
                Js.CallMethod(Js.Get(promise, "then"), promise, [Js.Undefined,
                    Function(values => { events.Add(Js.Text(values[0])); return Js.Undefined; })]);
            }) != 0) throw new Exception("Disposal jobs failed");
            string expected = asynchronousMethod ? "second|first|queued|dispose-error" : "second|queued|first|dispose-error";
            if (string.Join("|", events) != expected) throw new Exception("Async disposal ordering mismatch: " + string.Join("|", events));
        }
        var nullishEvents = new List<string>();
        if (Js.Run(() =>
        {
            object state = Helper("__usingStack"); Helper("__usingAddAsync", state, Js.Undefined);
            object promise = Helper("__usingDisposeAsync", state);
            Js.CallMethod(Js.Get(promise, "then"), promise, [Function(_ => { nullishEvents.Add("disposed"); return Js.Undefined; })]);
            ((JsFunction)Js.BuiltinNamespace("queueMicrotask")).Invoke([Function(_ => { nullishEvents.Add("queued"); return Js.Undefined; })]);
        }) != 0 || string.Join("|", nullishEvents) != "queued|disposed")
            throw new Exception("Nullish await-using resource lost its async boundary");
        object throwing = Helper("__usingStack"); Helper("__usingError", throwing, Js.Undefined);
        try { Helper("__usingDispose", throwing); throw new Exception("Thrown undefined was lost"); }
        catch (JsThrownException error) when (ReferenceEquals(Js.CaughtValue(error), Js.Undefined)) { }
        Console.WriteLine("PASS synchronous fallback versus async disposer errors, nullish boundary and thrown undefined");
    }
}
