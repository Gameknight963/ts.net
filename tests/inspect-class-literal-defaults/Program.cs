using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

static class Program
{
    static void Equal(object actual, object expected) {
        if (!Equals(actual, expected)) throw new Exception($"Expected {expected}, got {actual}");
    }
    static FieldInfo Slot(object instance, string name) {
        Type type = instance.GetType();
        int index = (int)type.GetMethod("NumericFieldIndex", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(instance, new object[] {name})!;
        return type.GetField("field_" + index, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly);
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static (object Instance, WeakReference Witness) Prepare(MethodInfo create) {
        string value = new('x', 4097);
        object instance = create.Invoke(null, new object[] {value})!;
        var witness = new WeakReference(value);
        Js.Set(instance, "tag", "changed");
        ((TsObject)instance).DeleteOwn("other");
        return (instance, witness);
    }
    static void Main(string[] args) {
        try {
            for (int fixture = 0; fixture < args.Length; fixture++) {
                var context = new AssemblyLoadContext("literal-default-" + fixture, isCollectible: true);
                context.Resolving += (_, name) => name.Name == "Tsnet.Runtime" ? typeof(Js).Assembly : null;
                Type program = context.LoadFromAssemblyPath(Path.GetFullPath(args[fixture])).GetType("Program")!;
                TextWriter output = Console.Out;
                try {Console.SetOut(TextWriter.Null); program.GetMethod("Body")!.Invoke(null, null);}
                finally {Console.SetOut(output);}
                if (fixture == 0) {
                    var create = program.GetMethods().Single(m => m.Name.StartsWith("create_f", StringComparison.Ordinal));
                    object first = create.Invoke(null, new object[] {1d})!, second = create.Invoke(null, new object[] {2d})!;
                    if (Slot(first, "tag") != null || Slot(first, "value") == null || Slot(first, "enabled") != null)
                        throw new Exception("Literal field was retained or mutable value storage was removed");
                    Js.Set(first, "tag", new string("item".ToCharArray()));
                    Equal(Js.Get(first, "tag"), "item");
                    Js.Set(first, "tag", Js.GetUndefined()); Equal(Js.Get(first, "tag"), Js.GetUndefined());
                    Js.Set(first, "tag", "item"); Equal(Js.Get(first, "tag"), "item");
                    Js.Set(first, "tag", "changed"); Equal(Js.Get(first, "tag"), "changed"); Equal(Js.Get(second, "tag"), "item");
                    Js.Set(second, "tag", null); Equal(Js.Get(second, "tag"), null);
                    Js.Set(second, "enabled", Js.GetUndefined()); Equal(Js.Get(second, "enabled"), Js.GetUndefined());
                    Js.Set(second, "enabled", true); Equal(Js.Get(second, "enabled"), true);
                    Js.Set(second, "enabled", false); Equal(Js.Get(second, "enabled"), false);
                    var createDisabled = program.GetMethods().Single(m => m.Name.StartsWith("createDisabled_f", StringComparison.Ordinal));
                    object disabled = createDisabled.Invoke(null, null)!;
                    if (Slot(disabled, "active") != null) throw new Exception("False literal retained a physical field");
                    Equal(Js.Get(disabled, "active"), false);
                    Js.Set(disabled, "active", Js.GetUndefined()); Equal(Js.Get(disabled, "active"), Js.GetUndefined());
                    Js.Set(disabled, "active", false); Equal(Js.Get(disabled, "active"), false);
                    Js.Set(disabled, "active", true); Equal(Js.Get(disabled, "active"), true);
                    var reference = program.GetMethods().Single(m => m.Name.StartsWith("createReference_f", StringComparison.Ordinal));
                    object mixed = reference.Invoke(null, new object[] {"other"})!;
                    if (Slot(mixed, "tag") != null || Slot(mixed, "other") == null)
                        throw new Exception("Class storage did not distinguish default and mutable strings");
                    var lifetime = Prepare(reference);
                    for (int i = 0; i < 3; i++) {GC.Collect(GC.MaxGeneration, GCCollectionMode.Forced, blocking: true, compacting: true); GC.WaitForPendingFinalizers();}
                    if (lifetime.Witness.IsAlive) throw new Exception("Materialization retained a deleted physical reference");
                    GC.KeepAlive(lifetime.Instance);
                } else {
                    var create = program.GetMethods().Single(m => m.Name.StartsWith("createForWrite_f", StringComparison.Ordinal));
                    object instance = create.Invoke(null, null)!;
                    if (Slot(instance, "tag") == null) throw new Exception("Written field lost physical storage");
                }
                context.Unload();
            }
            Console.WriteLine("PASS literal and mutable class storage, fallback values, isolation and reference lifetime");
        } catch (Exception error) {Console.Error.WriteLine(error); Environment.ExitCode = 1;}
    }
}
