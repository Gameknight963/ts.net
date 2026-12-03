using System.Reflection;
using System.Runtime.Loader;
using Tsnet.Mlir;

public static class ObjectRecords
{
    static readonly object marker = new();
    static int effects;
    public static string Effect() { effects++; return "unused"; }
    public static object Fake(int count, string first, string second, string third, string fourth) => marker;
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    static string Function(string count = "%two", string first = "%first", string firstName = "first", string secondName = "second", string padding = "%empty") => $$"""
        func.func @create(%count: i32, %key: !tsnet.string) -> !tsnet.value {
          %two = arith.constant 2 : i32
          %zero = arith.constant 0 : i32
          %five = arith.constant 5 : i32
          %first = "tsnet.string_constant"() {value = "{{firstName}}"} : () -> !tsnet.string
          %second = "tsnet.string_constant"() {value = "{{secondName}}"} : () -> !tsnet.string
          %empty = "tsnet.string_constant"() {value = ""} : () -> !tsnet.string
          %effect = func.call @effect() : () -> !tsnet.string
          %result = func.call @layout({{count}},{{first}},%second,%empty,{{padding}}) : (i32,!tsnet.string,!tsnet.string,!tsnet.string,!tsnet.string) -> !tsnet.value
          return %result : !tsnet.value
        }
        """;
    internal static void Check()
    {
        var numericSource = new JsDynamicObject();
        numericSource.DefineOwn("number", 0d);
        Require(numericSource.TrySetNumberProperty("number", 1) &&
            numericSource.TrySetNumberProperty("number", 2), "Could not create a mutable numeric property");
        var numericCopy = new JsDynamicObject();
        Js.ObjectSpread(numericCopy, numericSource);
        numericSource.TrySetNumberProperty("number", 3);
        Require(numericCopy.GetNumberProperty("number") == 2, "Spread shared a mutable numeric property");
        numericCopy.TrySetNumberProperty("number", 4);
        Require(numericSource.GetNumberProperty("number") == 3, "Copied property changed its source");

        using var session = new MlirSession();
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline }) {
            void CheckModule(string function, bool specialized, Action<Func<int, string, object>> check, bool fake = false)
            {
                var context = new AssemblyLoadContext("ObjectRecords", true);
                try {
                    var bindings = new Dictionary<string, MlirExternalBinding> {
                        ["layout"] = fake ? new("MlirBridge.Tests", "", "ObjectRecords", "Fake") : new("Tsnet.Runtime", "", "Js", "MlirObjectFields"),
                        ["effect"] = new("MlirBridge.Tests", "", "ObjectRecords", "Effect")
                    };
                    string source = "module { func.func private @layout(i32,!tsnet.string,!tsnet.string,!tsnet.string,!tsnet.string) -> !tsnet.value\nfunc.func private @effect() -> !tsnet.string\n" + function + "\n}";
                    var assembly = context.LoadFromStream(new MemoryStream(session.CompileAssembly(source, "ObjectRecords", bindings, pipeline)));
                    var program = assembly.GetType("Program", true)!;
                    Require(program.GetFields(BindingFlags.Static | BindingFlags.NonPublic).Count(field => field.Name.StartsWith("__object_layout", StringComparison.Ordinal)) == (specialized ? 1 : 0), "Object layout specialization boundary changed");
                    check(program.GetMethod("create")!.CreateDelegate<Func<int, string, object>>());
                } finally { context.Unload(); }
            }
            CheckModule(Function(padding: "%effect"), true, create => {
                effects = 0;
                var first = (TsObject)create(0, "ignored");
                var second = (TsObject)create(0, "ignored");
                Require(effects == 2, "Unused layout operands lost their effects");
                Require(first is JsNumericClassInstance && first is not JsDynamicObject && !ReferenceEquals(first, second), "Literal instances or specialization changed");
                var layout = first.GetType().GetField("Layout", BindingFlags.Instance | BindingFlags.NonPublic)!;
                Require(ReferenceEquals(layout.GetValue(first), layout.GetValue(second)), "Object layout is not shared");
                object[] values = [Js.Undefined, null!, 3d, -0d, double.NaN, "text", true, new object(), new object[] { 1d }];
                foreach (object value in values) {
                    var record = (TsObject)create(0, "ignored");
                    Js.MlirInitializeObjectField(record, 0, "first", value);
                    Js.MlirInitializeObjectField(record, 1, "second", marker);
                    Require(ReferenceEquals(record.Get("first"), value) && record.HasOwn("first") && ReferenceEquals(record.Get("second"), marker), "Literal changed raw field identity");
                    record.Set("first", Js.Undefined);
                    Require(ReferenceEquals(record.Get("first"), Js.Undefined) && record.HasOwn("first"), "Undefined field became absent");
                    record.Set("first", null!);
                    Require(record.Get("first") == null, "Null field became undefined");
                    record.Set("first", 9d);
                    Require(record.GetNumberProperty("first") == 9 && ReferenceEquals(record.Get("second"), marker), "Numeric mutation lost materialized fields");
                    Require(layout.GetValue(record) != null, "Materialization changed layout identity");
                    Require(record.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                        .Where(field => field.FieldType == typeof(object)).All(field => field.GetValue(record) == null), "Materialized record retains slot values");
                }
                Js.MlirInitializeObjectField(first, 0, "first", "own");
                Js.MlirInitializeObjectField(first, 1, "second", marker);
                Js.MlirInitializeObjectField(first, 3, "other", "fallback");
                Require(Equals(first.Get("other"), "fallback") && Equals(first.Get("first"), "own"), "Mismatched initialization did not materialize safely");
                var prototype = new JsDynamicObject();
                prototype.DefineAccessor("inherited", Js.MlirFunction(static (_, receiver, _) => Js.Get(receiver, "marker"), Js.Undefined, "get inherited", 0, "", false), 1);
                var ns = Js.BuiltinNamespace("Object");
                Js.CallMethod(Js.Get(ns, "setPrototypeOf"), ns, [second, prototype]);
                var receiver = new JsDynamicObject(); receiver.DefineOwn("marker", marker);
                Require(ReferenceEquals(second.GetWithReceiver("inherited", receiver), marker), "Inherited getter lost its receiver");
            });
            foreach (string function in new[] { Function(count: "%count"), Function(first: "%key"), Function(count: "%zero"), Function(count: "%five"), Function(secondName: "first"), Function(firstName: "\\F0\\90\\80\\80", secondName: "\\ED\\A0\\80\\ED\\B0\\80") })
                CheckModule(function, false, create => Require(create(2, "dynamic") is JsDynamicObject, "Nonconstant or duplicate layout lost the general path"));
            CheckModule(Function(), false, create => Require(ReferenceEquals(create(0, "ignored"), marker), "Specialization ignored external binding"), fake: true);
        }
        Console.WriteLine("PASS shared literal object layouts, raw values, mutation fallback and specialization boundaries");
    }
}
