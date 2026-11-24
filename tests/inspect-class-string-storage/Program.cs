using System.Reflection;
using System.Runtime.CompilerServices;

static class Program
{
    static void Equal(object actual, object expected) {
        if (!Equals(actual, expected)) throw new Exception($"Expected {expected}, got {actual}");
    }
    static object Owner(object value) => typeof(TsObject)
        .GetProperty("ClassOwner", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(value)!;
    static string Keys(object value) {
        var keys = (JsArray)Js.ObjectKeys(value);
        return string.Join(",", Enumerable.Range(0, (int)keys.Length()).Select(i => (string)keys.ElementAt((uint)i)));
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static (object Root, WeakReference Deleted, WeakReference Retained) Prepare(MethodInfo constructor, object owner) {
        string text = new('x', 4097);
        object retained = new JsDynamicObject();
        var deletedWitness = new WeakReference(text);
        var retainedWitness = new WeakReference(retained);
        object root = constructor.Invoke(null, new[] {owner, text, "valid", null, Js.GetUndefined(), retained})!;
        Js.DeleteProperty(root, "first");
        return (root, deletedWitness, retainedWitness);
    }
    static void Main(string[] args) {
        try {
            _ = typeof(Js).Assembly;
            var assembly = Assembly.LoadFile(Path.GetFullPath(args[0]));
            Type program = assembly.GetType("Program")!;
            var output = Console.Out;
            try { Console.SetOut(TextWriter.Null); program.GetMethod("Body")!.Invoke(null, null); }
            finally { Console.SetOut(output); }
            MethodInfo Method(string name) => program.GetMethods().Single(m => m.Name.StartsWith(name + "_f", StringComparison.Ordinal));
            object ordinary = Method("create").Invoke(null, null)!;
            var fields = ordinary.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
            if (fields.Count(f => f.FieldType == typeof(string)) != 5)
                throw new Exception("Declared string fields are not stored as CLR strings");
            var constructor = ordinary.GetType().GetMethods(BindingFlags.Static | BindingFlags.Public)
                .Single(m => m.Name.StartsWith("Construct_", StringComparison.Ordinal) && m.GetParameters().Length == 6);
            object owner = Owner(ordinary), first = new JsDynamicObject(), last = new JsDynamicObject();
            object mixed = constructor.Invoke(null, new[] {owner, first, "valid", null, Js.GetUndefined(), last})!;
            Equal(Js.Get(mixed, "first"), first); Equal(Js.Get(mixed, "second"), "valid");
            Equal(Js.Get(mixed, "nullable"), null); Equal(Js.Get(mixed, "missing"), Js.GetUndefined());
            Equal(Js.Get(mixed, "last"), last); Equal(Js.Get(mixed, "value"), 7d);
            Equal(Keys(mixed), "first,second,nullable,missing,last,value");
            if (fields.Where(f => f.FieldType == typeof(string)).Any(f => f.GetValue(mixed) != null))
                throw new Exception("Materialization left stale string references");
            Js.Set(mixed, "first", "recovered"); Equal(Js.Get(mixed, "first"), "recovered");
            Equal(Keys(mixed), "first,second,nullable,missing,last,value");

            object captured = Method("captured").Invoke(null, new object[] {"one", "two", "three"})!;
            var factory = captured.GetType().GetMethod("CreateInitialized", BindingFlags.Static | BindingFlags.Public)
                ?? throw new Exception("Captured field factory was not emitted");
            object capturedMixed = factory.Invoke(null, new[] {Owner(captured), first, null, Js.GetUndefined()})!;
            Equal(Js.Get(capturedMixed, "first"), first); Equal(Js.Get(capturedMixed, "second"), null);
            Equal(Js.Get(capturedMixed, "third"), Js.GetUndefined());
            Equal(Keys(capturedMixed), "first,second,third");
            Equal(Js.Get(Method("defaults").Invoke(null, new[] {Js.GetUndefined()})!, "first"), "default");
            Equal(Js.Get(Method("defaults").Invoke(null, new object[] {null})!, "first"), null);

            var lifetime = Prepare(constructor, owner);
            for (int i = 0; i < 3; i++) {
                GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true);
                GC.WaitForPendingFinalizers();
            }
            if (lifetime.Deleted.IsAlive || !lifetime.Retained.IsAlive)
                throw new Exception("Deleted typed string was retained or a live property was lost");
            GC.KeepAlive(lifetime.Root);
            Console.WriteLine("PASS typed string slots, raw construction replay, key order, null/undefined and reference cleanup");
        } catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
    }
}
