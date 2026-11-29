using System.Reflection;
using System.Runtime.Loader;
using Tsnet.Mlir;

public static class GeneratedClassStorage
{
    static int effects;
    static string effectValue = null!;
    static readonly object marker = new();
    public static string Effect() { effects++; return effectValue; }
    public static object Fake(string name, object fields, object constructor, object parent, bool derived,
        string source, int count, int references, string k0, string k1, string k2, string k3) => marker;

    const string Declarations = """
        func.func private @layout(!tsnet.string,!tsnet.value,!tsnet.value,!tsnet.value,i1,!tsnet.string,i32,i32,!tsnet.string,!tsnet.string,!tsnet.string,!tsnet.string) -> !tsnet.value
        func.func private @undefined() -> !tsnet.value
        func.func private @effect() -> !tsnet.string
        """;
    static string Function(string name = "create", string count = "%three", string references = "%six", string key = "%k0",
        string k0 = "value", string k1 = "name", string k2 = "enabled", string lastKey = "%ignored", int mask = 6) => $$"""
        func.func @{{name}}(%fields: !tsnet.value,%count: i32,%references: i32,%key: !tsnet.string) -> !tsnet.value {
          %name = "tsnet.string_constant"() {value = "Small"} : () -> !tsnet.string
          %source = "tsnet.string_constant"() {value = "class Small {}"} : () -> !tsnet.string
          %k0 = "tsnet.string_constant"() {value = "{{k0}}"} : () -> !tsnet.string
          %k1 = "tsnet.string_constant"() {value = "{{k1}}"} : () -> !tsnet.string
          %k2 = "tsnet.string_constant"() {value = "{{k2}}"} : () -> !tsnet.string
          %k3 = "tsnet.string_constant"() {value = "fourth"} : () -> !tsnet.string
          %three = arith.constant 3 : i32
          %six = arith.constant {{mask}} : i32
          %four = arith.constant 4 : i32
          %one = arith.constant 1 : i32
          %two = arith.constant 2 : i32
          %zero = arith.constant 0 : i32
          %negative = arith.constant -1 : i32
          %five = arith.constant 5 : i32
          %badmask = arith.constant 8 : i32
          %no = arith.constant false
          %undefined = func.call @undefined() : () -> !tsnet.value
          %ignored = func.call @effect() : () -> !tsnet.string
          %result = func.call @layout(%name,%fields,%undefined,%undefined,%no,%source,{{count}},{{references}},{{key}},%k1,%k2,{{lastKey}}) : (!tsnet.string,!tsnet.value,!tsnet.value,!tsnet.value,i1,!tsnet.string,i32,i32,!tsnet.string,!tsnet.string,!tsnet.string,!tsnet.string) -> !tsnet.value
          return %result : !tsnet.value
        }
        """;
    static object Fields(params (string Key, object Value)[] values) => Js.MlirFunction(static (env, receiver, _) => {
        foreach (var (key, value) in ((string Key, object Value)[])env)
            if (value is double number) Js.DefineClassNumberField(receiver, key, number);
            else Js.DefineClassField(receiver, key, value);
        return Js.Undefined;
    }, values, "fields", 0, "", false);
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    static object ObjectCall(string method, params object[] args)
    {
        object ns = Js.BuiltinNamespace("Object"); return Js.CallMethod(Js.Get(ns, method), ns, args);
    }

    internal static void Check()
    {
        using var session = new MlirSession();
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline }) {
            var bindings = new Dictionary<string, MlirExternalBinding> {
                ["layout"] = new("Tsnet.Runtime", "", "Js", "MlirCreateClassFields"),
                ["undefined"] = new("Tsnet.Runtime", "", "Js", "GetUndefined"),
                ["effect"] = new("MlirBridge.Tests", "", "GeneratedClassStorage", "Effect")
            };
            void WithModule(string body, bool specialized, Action<Type> check, bool fake = false)
            {
                var context = new AssemblyLoadContext("generated class storage", isCollectible: true);
                try {
                    var selected = new Dictionary<string, MlirExternalBinding>(bindings);
                    if (fake) selected["layout"] = new("MlirBridge.Tests", "", "GeneratedClassStorage", "Fake");
                    var bytes = session.CompileAssembly("module {\n" + Declarations + "\n" + body + "\n}", "GeneratedClassStorage", selected, pipeline);
                    var assembly = context.LoadFromStream(new MemoryStream(bytes));
                    var layouts = assembly.GetTypes().Where(t => t.Name.StartsWith("__class_storage", StringComparison.Ordinal)).ToArray();
                    Require(layouts.Length == (specialized ? 1 : 0), "Class layout specialization boundary changed");
                    if (specialized) Require(layouts[0].IsSealed && layouts[0].BaseType == typeof(JsNumericClassInstance) &&
                        layouts[0].GetInterfaces().All(i => i.Name != "IStoredClassInstance"), "Generated storage used an identity-unsafe interface");
                    check(assembly.GetType("Program", true)!);
                } finally { context.Unload(); }
            }
            Func<object, int, int, string, object> Create(Type type, string name = "create") =>
                type.GetMethod(name)!.CreateDelegate<Func<object, int, int, string, object>>();
            WithModule(Function() + Function("again"), true, type => {
                effects = 0; effectValue = null!; // Unused metadata is evaluated but not validated.
                var fields = Fields(("value", 3d), ("name", "item"), ("enabled", true));
                var a = (JsClassFunction)Create(type)(fields, 0, 0, null!);
                var b = (JsClassFunction)Create(type, "again")(fields, 0, 0, null!);
                var first = (JsNumericClassInstance)a.Construct0(); var second = (JsNumericClassInstance)b.Construct0();
                Require(effects == 2 && first.GetType() == second.GetType() && !ReferenceEquals(a, b) &&
                    Js.InstanceOf(first, a) && !Js.InstanceOf(first, b), "Shared layout lost effects or JS owner identity");
                Require(first.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly).Length == 3,
                    "Generated storage still carries spare fields");
                a.Prototype.Set("extra", "a"); b.Prototype.Set("extra", "b");
                Require(Equals(first.Get("extra"), "a") && Equals(second.Get("extra"), "b"), "Prototype ownership changed");
                Require(Equals(Js.CallMethod0(a.Get("toString"), a), "class Small {}"), "Class source changed");
                first.Set("name", null); first.Set("enabled", Js.Undefined);
                Require(first.Get("name") == null && ReferenceEquals(first.Get("enabled"), Js.Undefined), "Null and undefined merged");
                first.Set("value", "changed");
                Require(Equals(first.Get("value"), "changed") && first.Get("name") == null &&
                    ReferenceEquals(first.Get("enabled"), Js.Undefined) && second.GetNumberProperty("value") == 3, "Materialization or instance isolation failed");
                Require(first.GetType().GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
                    .Where(f => f.FieldType == typeof(object)).All(f => f.GetValue(first) == null), "Materialized fields retain stale references");
                Require(second.DeleteOwn("value") && !second.HasOwn("value") && Equals(second.Get("name"), "item"), "Deleted field copy failed");
                var descriptor = new JsDynamicObject(); descriptor.Set("value", "descriptor"); descriptor.Set("writable", true);
                ObjectCall("defineProperty", second, "name", descriptor);
                Require(Equals(second.Get("name"), "descriptor"), "Descriptor materialization failed");
                var frozen = (JsNumericClassInstance)a.Construct0(); ObjectCall("freeze", frozen);
                bool threw = false; try { frozen.Set("name", "changed"); } catch { threw = true; }
                Require(threw && Equals(frozen.Get("name"), "item"), "Frozen storage changed");
            });
            for (int mask = 0; mask < 16; mask++) {
                int kinds = mask;
                WithModule(Function(count: "%four", lastKey: "%k3", mask: kinds), true, type => {
                    string[] keys = ["value", "name", "enabled", "fourth"];
                    var values = keys.Select((key, i) => (key, (kinds & (1 << i)) == 0 ? (object)(i + 1d) : "reference" + i)).ToArray();
                    var a = (JsClassFunction)Create(type)(Fields(values), 0, 0, null!);
                    var instance = (JsNumericClassInstance)a.Construct0();
                    foreach (var (key, value) in values) Require(Equals(instance.Get(key), value), "Mixed field layout changed a value");
                    for (int i = 0; i < keys.Length; i++) {
                        object value = (kinds & (1 << i)) == 0 ? (object)(10d + i) : false;
                        instance.Set(keys[i], value);
                        Require(Equals(instance.Get(keys[i]), value), "Mixed field layout changed a write");
                    }
                });
            }
            foreach (string body in new[] { Function(count: "%count"), Function(references: "%references"), Function(key: "%key") })
                WithModule(body, false, type => {
                    effects = 0;
                    var a = (JsClassFunction)Create(type)(Fields(("value", 3d), ("name", "item"), ("enabled", true)), 3, 6, "value");
                    Require(effects == 1 && ((JsClassInstance)a.Construct0()).GetNumberProperty("value") == 3, "Dynamic metadata fallback failed");
                });
            foreach (string body in new[] { Function(count: "%zero"), Function(count: "%negative"), Function(count: "%five"),
                Function(references: "%badmask"), Function(k1: "value"), Function(key: "%key") })
                WithModule(body, false, type => {
                    effects = 0; bool threw = false;
                    try { Create(type)(Fields(), 3, 6, null!); } catch (ArgumentException) { threw = true; }
                    Require(threw && effects == 1, "Invalid layout changed runtime failure or operand effects");
                });
            foreach (var field in new[] { (Encoded: "", Name: ""), (Encoded: "a\\00b", Name: "a\0b"),
                (Encoded: "\\ED\\A0\\80", Name: "\ud800") })
                WithModule(Function(count: "%one", references: "%zero", k0: field.Encoded), true, type => {
                    var a = (JsClassFunction)Create(type)(Fields((field.Name, 7d)), 0, 0, null!);
                    Require(((JsClassInstance)a.Construct0()).GetNumberProperty(field.Name) == 7, "WTF-8/empty property name changed");
                });
            WithModule(Function(count: "%two", references: "%zero", k0: "\\F0\\9F\\98\\80", k1: "\\ED\\A0\\BD\\ED\\B8\\80"), false, type => {
                bool threw = false; try { Create(type)(Fields(), 0, 0, null!); } catch (ArgumentException) { threw = true; }
                Require(threw, "Equivalent UTF-16 name encodings bypassed duplicate validation");
            });
            WithModule(Function("create", "%one", "%zero", k0: "\\F0\\9F\\98\\80") +
                Function("again", "%one", "%zero", k0: "\\ED\\A0\\BD\\ED\\B8\\80"), true, type => {
                var fields = Fields(("\ud83d\ude00", 7d));
                var a = (JsClassFunction)Create(type)(fields, 0, 0, null!);
                var b = (JsClassFunction)Create(type, "again")(fields, 0, 0, null!);
                Require(a.Construct0().GetType() == b.Construct0().GetType(), "Equivalent decoded layouts did not share storage");
            });
            WithModule(Function(count: "%two", references: "%zero", k0: "\\C3\\A9", k1: "e\\CC\\81"), true, type => {
                var a = (JsClassFunction)Create(type)(Fields(("é", 7d), ("e\u0301", 9d)), 0, 0, null!);
                var instance = (JsNumericClassInstance)a.Construct0();
                Require(instance.GetNumberProperty("é") == 7 && instance.GetNumberProperty("e\u0301") == 9, "Property matching stopped being ordinal");
            });
            WithModule(Function(), false, type => Require(ReferenceEquals(Create(type)(Fields(), 0, 0, null!), marker),
                "Intrinsic used a different external binding"), fake: true);
        }
        Console.WriteLine("PASS generated class fields, runtime layout fallbacks, operand effects, UTF-16 names and class identity");
    }
}
