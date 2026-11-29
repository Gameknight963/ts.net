using System.Runtime.Loader;
using Tsnet.Mlir;

static class FunctionValues
{
    const string Adapter = "func.func private @adapter(%env: !tsnet.value, %receiver: !tsnet.value, %args: !tsnet.value) -> !tsnet.value { return %receiver : !tsnet.value }";
    static string Source(string attributes = "callee = @adapter, name = \"callable\", length = 1 : i32, source = \"function callable(){}\", ordinary = false") =>
        "module { " + Adapter + " func.func @create(%env: !tsnet.value) -> !tsnet.value { " +
        "%first = \"tsnet.make_function\"(%env) {" + attributes + "} : (!tsnet.value) -> !tsnet.value " +
        "%second = \"tsnet.make_function\"(%env) {" + attributes + "} : (!tsnet.value) -> !tsnet.value return %second : !tsnet.value } }";
    internal static void Check()
    {
        using var session = new MlirSession();
        var snapshot = session.OptimizeSnapshot(Source());
        if (snapshot.Functions.Length != 2 || snapshot.Functions.SelectMany(f => f.Blocks).SelectMany(b => b.Operations)
            .Count(op => op.Name == "tsnet.make_function") != 2)
            throw new Exception("Callable identity allocation or referenced private adapter was removed");
        var context = new AssemblyLoadContext("function value ABI", isCollectible: true);
        try
        {
            using var stream = new MemoryStream(session.CompileAssembly(Source(), "FunctionValues"));
            var create = context.LoadFromStream(stream).GetType("Program", true)!.GetMethod("create")!.CreateDelegate<Func<object, object>>();
            var first = (JsFunction)create(Js.Undefined);
            var second = (JsFunction)create(Js.Undefined);
            var receiver = new JsDynamicObject();
            if (ReferenceEquals(first, second) || !ReferenceEquals(first.InvokeWithReceiver(receiver, []), receiver) ||
                first.InvokeMethodNumber0(3.0) != 3 || first.InvokeMethodNumber1(4.0, 99) != 4 || first.InvokeMethodNumber2(5.0, 1, 2) != 5 ||
                !ReferenceEquals(first.Invoke([]), Js.Undefined) || first.GetSourceText() != "function callable(){}" ||
                !Js.Equal(first.Get("length"), 1.0))
                throw new Exception("Callable identity, receiver, metadata or typed receiver entry failed");
            try { first.Construct([]); throw new Exception("Arrow callable was constructible"); }
            catch (InvalidOperationException) { }
        }
        finally { context.Unload(); }
        foreach (string attributes in new[] {
            "callee = @missing, name = \"x\", length = 0 : i32, source = \"x\", ordinary = false",
            "callee = @adapter, name = \"x\", length = -1 : i32, source = \"x\", ordinary = false",
            "callee = @adapter, name = \"x\", length = 0 : i64, source = \"x\", ordinary = false",
            "callee = @adapter, name = \"x\", length = 0 : i32, source = \"x\", ordinary = 0 : i32",
            "callee = @adapter, name = \"x\", length = 0 : i32, source = \"x\", ordinary = false, extra = true"
        })
        {
            try { session.Optimize(Source(attributes)); throw new Exception("Malformed function creation accepted"); }
            catch (MlirException) { }
        }
        Console.WriteLine("PASS function value identity, private adapter retention, receiver ABI and metadata verification");
    }
}
