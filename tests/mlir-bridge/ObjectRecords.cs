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
        CheckPlainRecord(session);
        CheckTypedRecordList(session);
        CheckRecursiveRecordList(session);
        CheckRecursiveRecordMap(session);
        CheckTypedCaptureMethods(session);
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

    static void CheckRecursiveRecordList(MlirSession session)
    {
        const string fields = "{children = \"self_list\", parent = \"self\", value = f64}";
        const string record = "!tsnet.clr_record<" + fields + ">";
        const string list = "!tsnet.clr_record_list<" + fields + ">";
        const string source = $$"""
            module {
              func.func private @append_child(%root: {{record}}, %child: {{record}}) {
                %children = "tsnet.clr_record_read"(%root) {field = "children"} : ({{record}}) -> {{list}}
                "tsnet.clr_list_append"(%children, %child) : ({{list}}, {{record}}) -> ()
                "tsnet.clr_record_write"(%child, %root) {field = "parent"} : ({{record}}, {{record}}) -> ()
                return
              }
              func.func @build() -> {{record}} {
                %root = "tsnet.clr_record_new"() : () -> {{record}}
                %children = "tsnet.clr_list_new"() : () -> {{list}}
                "tsnet.clr_record_write"(%root, %children) {field = "children"} : ({{record}}, {{list}}) -> ()
                %child = "tsnet.clr_record_new"() : () -> {{record}}
                func.call @append_child(%root, %child) : ({{record}}, {{record}}) -> ()
                return %root : {{record}}
              }
            }
            """;
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
        {
            var context = new AssemblyLoadContext("RecursiveRecordList", true);
            try
            {
                var bytes = session.CompileAssembly(source, "RecursiveRecordList", pipeline: pipeline, noDynamic: true);
                var assembly = context.LoadFromStream(new MemoryStream(bytes));
                var build = assembly.GetType("Program", true)!.GetMethod("build")!;
                var type = build.ReturnType;
                var children = type.GetField("children")!;
                var parent = type.GetField("parent")!;
                Require(children.FieldType == typeof(List<>).MakeGenericType(type) && parent.FieldType == type,
                    "Recursive records lost their CLR list or parent type");
                var root = build.Invoke(null, null)!;
                var entries = (System.Collections.IList)children.GetValue(root)!;
                Require(entries.Count == 1 && children.GetValue(entries[0]) == null &&
                    ReferenceEquals(parent.GetValue(entries[0]), root), "Recursive records lost child or parent identity");
            }
            finally { context.Unload(); }
        }
    }

    static void CheckRecursiveRecordMap(MlirSession session)
    {
        const string fields = "{children = \"self_ordered_map\", value = f64}";
        const string record = "!tsnet.clr_record<" + fields + ">";
        const string map = "!tsnet.clr_ordered_record_map<" + fields + ">";
        const string source = $$"""
            module {
              func.func @new_entry() -> {{record}} {
                %entry = "tsnet.clr_record_new"() : () -> {{record}}
                return %entry : {{record}}
              }
              func.func @share_children(%one: {{record}}, %two: {{record}}) {
                %children = "tsnet.clr_record_map_new"() : () -> {{map}}
                "tsnet.clr_record_write"(%one, %children) {field = "children"} : ({{record}}, {{map}}) -> ()
                "tsnet.clr_record_write"(%two, %children) {field = "children"} : ({{record}}, {{map}}) -> ()
                return
              }
              func.func @insert(%owner: {{record}}, %key: !tsnet.string, %child: {{record}}) {
                %children = "tsnet.clr_record_read"(%owner) {field = "children"} : ({{record}}) -> {{map}}
                "tsnet.clr_record_map_write"(%children, %key, %child) : ({{map}}, !tsnet.string, {{record}}) -> ()
                return
              }
              func.func @read(%owner: {{record}}, %key: !tsnet.string) -> {{record}} {
                %children = "tsnet.clr_record_read"(%owner) {field = "children"} : ({{record}}) -> {{map}}
                %child = "tsnet.clr_record_map_read"(%children, %key) : ({{map}}, !tsnet.string) -> {{record}}
                return %child : {{record}}
              }
              func.func @keys(%owner: {{record}}) -> !tsnet.string_array {
                %children = "tsnet.clr_record_read"(%owner) {field = "children"} : ({{record}}) -> {{map}}
                %keys = "tsnet.clr_record_map_keys"(%children) : ({{map}}) -> !tsnet.string_array
                return %keys : !tsnet.string_array
              }
            }
            """;
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
        {
            var context = new AssemblyLoadContext("RecursiveRecordMap", true);
            try
            {
                var bytes = session.CompileAssembly(source, "RecursiveRecordMap", pipeline: pipeline, noDynamic: true);
                var program = context.LoadFromStream(new MemoryStream(bytes)).GetType("Program", true)!;
                var newEntry = program.GetMethod("new_entry")!;
                var children = newEntry.ReturnType.GetField("children")!;
                Require(children.FieldType == typeof(OrderedDictionary<,>).MakeGenericType(typeof(string), newEntry.ReturnType),
                    "Recursive record map lost its CLR element type");
                var one = newEntry.Invoke(null, null)!;
                var two = newEntry.Invoke(null, null)!;
                var leaf = newEntry.Invoke(null, null)!;
                Require(children.GetValue(leaf) == null, "An unset child map must be null");
                program.GetMethod("share_children")!.Invoke(null, [one, two]);
                var insert = program.GetMethod("insert")!;
                foreach (string key in new[] { "z", "3", "1", "a" }) insert.Invoke(null, [one, key, leaf]);
                insert.Invoke(null, [two, "z", two]);
                var read = program.GetMethod("read")!;
                Require(ReferenceEquals(read.Invoke(null, [one, "z"]), two) &&
                    ReferenceEquals(read.Invoke(null, [two, "a"]), leaf) && read.Invoke(null, [two, "missing"]) == null,
                    "Recursive record map changed shared map identity or missing keys");
                var keys = (TypedStringArray)program.GetMethod("keys")!.Invoke(null, [two])!;
                Require(Enumerable.Range(0, 4).Select(index => TypedStringArray.At(keys, index))
                    .SequenceEqual(new[] { "1", "3", "z", "a" }) && TypedStringArray.At(keys, 4) == null,
                    "Recursive record map did not preserve TypeScript key enumeration order");
            }
            finally { context.Unload(); }
        }
        foreach (string wrongMap in new[] { "!tsnet.clr_record_map<" + fields + ">", "!tsnet.clr_ordered_record_map<{other = f64}>" })
        {
            try
            {
                session.OptimizeSnapshot(source.Replace(map, wrongMap));
                throw new Exception("Accepted an incompatible recursive map field");
            }
            catch (MlirException) { }
        }
    }

    static void CheckTypedCaptureMethods(MlirSession session)
    {
        const string record = "!tsnet.clr_record<{value = f64}>";
        const string source = $$"""
            module {
              func.func private @read_capture(%capture: {{record}}) -> !tsnet.number {
                %value = "tsnet.clr_record_read"(%capture) {field = "value"} : ({{record}}) -> f64
                %present = arith.constant true
                %result = "tsnet.number_pack"(%value, %present) : (f64, i1) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func private @ignore_capture(%capture: {{record}}) -> !tsnet.number {
                %value = arith.constant 42.0 : f64
                %present = arith.constant true
                %result = "tsnet.number_pack"(%value, %present) : (f64, i1) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func @fresh(%value: f64) -> !tsnet.number {
                %capture = "tsnet.clr_record_new"() : () -> {{record}}
                "tsnet.clr_record_write"(%capture, %value) {field = "value"} : ({{record}}, f64) -> ()
                %callback = "tsnet.clr_number_delegate"(%capture) {callee = @read_capture} : ({{record}}) -> !tsnet.clr_number_delegate
                %result = "tsnet.clr_number_delegate_call"(%callback) : (!tsnet.clr_number_delegate) -> !tsnet.number
                return %result : !tsnet.number
              }
              func.func @possibly_null(%input: {{record}}) -> !tsnet.number {
                %capture = "tsnet.clr_record_new"() : () -> {{record}}
                %fresh = "tsnet.clr_number_delegate"(%capture) {callee = @ignore_capture} : ({{record}}) -> !tsnet.clr_number_delegate
                %unused = "tsnet.clr_number_delegate_call"(%fresh) : (!tsnet.clr_number_delegate) -> !tsnet.number
                %callback = "tsnet.clr_number_delegate"(%input) {callee = @ignore_capture} : ({{record}}) -> !tsnet.clr_number_delegate
                %result = "tsnet.clr_number_delegate_call"(%callback) : (!tsnet.clr_number_delegate) -> !tsnet.number
                return %result : !tsnet.number
              }
            }
            """;
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
        {
            var context = new AssemblyLoadContext("TypedCaptureMethods", true);
            try
            {
                var bytes = session.CompileAssembly(source, "TypedCaptureMethods", pipeline: pipeline, noDynamic: true);
                var assembly = context.LoadFromStream(new MemoryStream(bytes));
                var program = assembly.GetType("Program", true)!;
                var maybeNull = program.GetMethod("possibly_null")!;
                var captureType = maybeNull.GetParameters()[0].ParameterType;
                var instance = captureType.GetMethod("read_capture", BindingFlags.Instance | BindingFlags.NonPublic);
                Require(instance?.GetParameters().Length == 0, "Fresh capture did not become the CLR receiver");
                var fresh = program.GetMethod("fresh")!.CreateDelegate<Func<double, double?>>();
                Require(fresh(13) == 13 && fresh(-16) == -16, "Instance delegate read the wrong capture");
                Require(program.GetMethod("ignore_capture", BindingFlags.Static | BindingFlags.NonPublic) != null &&
                    Equals(maybeNull.Invoke(null, [null]), 42d), "A potentially null capture lost the static delegate fallback");
            }
            finally { context.Unload(); }
        }
    }

    static void CheckTypedRecordList(MlirSession session)
    {
        const string source = """
            module {
              func.func @make(%value: f64) -> !tsnet.clr_record<{value = f64}> {
                %entry = "tsnet.clr_record_new"() : () -> !tsnet.clr_record<{value = f64}>
                "tsnet.clr_record_write"(%entry, %value) {field = "value"} : (!tsnet.clr_record<{value = f64}>, f64) -> ()
                return %entry : !tsnet.clr_record<{value = f64}>
              }
              func.func @build(%value: f64) -> !tsnet.clr_record_list<{value = f64}> {
                %entries = "tsnet.clr_list_new"() : () -> !tsnet.clr_record_list<{value = f64}>
                %entry = func.call @make(%value) : (f64) -> !tsnet.clr_record<{value = f64}>
                "tsnet.clr_list_append"(%entries, %entry) : (!tsnet.clr_record_list<{value = f64}>, !tsnet.clr_record<{value = f64}>) -> ()
                return %entries : !tsnet.clr_record_list<{value = f64}>
              }
              func.func @reserve() -> !tsnet.clr_record_list<{value = f64}> {
                %entries = "tsnet.clr_list_new"() {capacity = 12 : i32} : () -> !tsnet.clr_record_list<{value = f64}>
                return %entries : !tsnet.clr_record_list<{value = f64}>
              }
              func.func @build_rows(%value: f64) -> !tsnet.clr_list<!tsnet.clr_record_list<{value = f64}>> {
                %rows = "tsnet.clr_list_new"() : () -> !tsnet.clr_list<!tsnet.clr_record_list<{value = f64}>>
                %entry = func.call @build(%value) : (f64) -> !tsnet.clr_record_list<{value = f64}>
                "tsnet.clr_list_append"(%rows, %entry) : (!tsnet.clr_list<!tsnet.clr_record_list<{value = f64}>>, !tsnet.clr_record_list<{value = f64}>) -> ()
                return %rows : !tsnet.clr_list<!tsnet.clr_record_list<{value = f64}>>
              }
              func.func @read_row(%rows: !tsnet.clr_list<!tsnet.clr_record_list<{value = f64}>>, %index: i32) -> !tsnet.clr_record_list<{value = f64}> {
                %row = "tsnet.clr_list_read"(%rows, %index) {null_on_missing = true} : (!tsnet.clr_list<!tsnet.clr_record_list<{value = f64}>>, i32) -> !tsnet.clr_record_list<{value = f64}>
                return %row : !tsnet.clr_record_list<{value = f64}>
              }
              func.func @build_table(%value: f64) -> !tsnet.clr_record<{rows = !tsnet.clr_list<!tsnet.clr_record_list<{value = f64}>>}> {
                %table = "tsnet.clr_record_new"() : () -> !tsnet.clr_record<{rows = !tsnet.clr_list<!tsnet.clr_record_list<{value = f64}>>}>
                %rows = func.call @build_rows(%value) : (f64) -> !tsnet.clr_list<!tsnet.clr_record_list<{value = f64}>>
                "tsnet.clr_record_write"(%table, %rows) {field = "rows"} : (!tsnet.clr_record<{rows = !tsnet.clr_list<!tsnet.clr_record_list<{value = f64}>>}>, !tsnet.clr_list<!tsnet.clr_record_list<{value = f64}>>) -> ()
                return %table : !tsnet.clr_record<{rows = !tsnet.clr_list<!tsnet.clr_record_list<{value = f64}>>}>
              }
              func.func @build_array(%value: f64) -> memref<1x!tsnet.clr_record<{value = f64}>> {
                %zero = arith.constant 0 : index
                %array = memref.alloc() : memref<1x!tsnet.clr_record<{value = f64}>>
                %entry = func.call @make(%value) : (f64) -> !tsnet.clr_record<{value = f64}>
                memref.store %entry, %array[%zero] : memref<1x!tsnet.clr_record<{value = f64}>>
                return %array : memref<1x!tsnet.clr_record<{value = f64}>>
              }
              func.func @count(%entries: !tsnet.clr_record_list<{value = f64}>) -> i32 {
                %count = "tsnet.clr_list_count"(%entries) : (!tsnet.clr_record_list<{value = f64}>) -> i32
                return %count : i32
              }
              func.func @copy(%entries: !tsnet.clr_record_list<{value = f64}>) -> !tsnet.clr_record_list<{value = f64}> {
                %copy = "tsnet.clr_list_copy"(%entries) : (!tsnet.clr_record_list<{value = f64}>) -> !tsnet.clr_record_list<{value = f64}>
                return %copy : !tsnet.clr_record_list<{value = f64}>
              }
              func.func @read(%entries: !tsnet.clr_record_list<{value = f64}>, %index: i32) -> f64 {
                %entry = "tsnet.clr_list_read"(%entries, %index) : (!tsnet.clr_record_list<{value = f64}>, i32) -> !tsnet.clr_record<{value = f64}>
                %value = "tsnet.clr_record_read"(%entry) {field = "value"} : (!tsnet.clr_record<{value = f64}>) -> f64
                return %value : f64
              }
            }
            """;
        foreach (string pipeline in new[] { "builtin.module()", MlirSession.DefaultPipeline })
        {
            var context = new AssemblyLoadContext("TypedRecordList", true);
            try
            {
                var assembly = context.LoadFromStream(new MemoryStream(session.CompileAssembly(source, "TypedRecordList", pipeline: pipeline)));
                var program = assembly.GetType("Program", true)!;
                var make = program.GetMethod("make")!;
                var build = program.GetMethod("build")!;
                var reserved = (System.Collections.IList)program.GetMethod("reserve")!.Invoke(null, null)!;
                Require(reserved.Count == 0 && Equals(reserved.GetType().GetProperty("Capacity")!.GetValue(reserved), 12),
                    "Reserved storage changed the list length or capacity");
                var record = make.ReturnType;
                var field = record.GetField("value")!;
                Require(record.BaseType == typeof(object) && field.FieldType == typeof(double) &&
                    build.ReturnType == typeof(List<>).MakeGenericType(record),
                    "Record and list signatures lost their CLR types across calls");
                var buildRows = program.GetMethod("build_rows")!;
                var readRow = program.GetMethod("read_row")!;
                Require(buildRows.ReturnType == typeof(List<>).MakeGenericType(build.ReturnType) &&
                    readRow.ReturnType == build.ReturnType, "Nested list lost its inner CLR type");
                var rows = (System.Collections.IList)buildRows.Invoke(null, [42d])!;
                Require(rows.Count == 1 && ReferenceEquals(rows[0], readRow.Invoke(null, [rows, 0])) &&
                    readRow.Invoke(null, [rows, -1]) == null && readRow.Invoke(null, [rows, 1]) == null,
                    "Reading a nested list lost row identity or missing-index behavior");
                var table = program.GetMethod("build_table")!.Invoke(null, [5d])!;
                var tableRows = table.GetType().GetField("rows")!;
                Require(tableRows.FieldType == buildRows.ReturnType &&
                    tableRows.GetValue(table) is System.Collections.IList { Count: 1 },
                    "A nested list field lost its CLR type or stored row");
                object entries = build.Invoke(null, [-0d])!;
                var list = (System.Collections.IList)entries;
                var read = program.GetMethod("read")!;
                Require(Equals(program.GetMethod("count")!.Invoke(null, [entries]), 1) &&
                    BitConverter.DoubleToInt64Bits((double)read.Invoke(null, [entries, 0])!) == long.MinValue,
                    "Typed list changed a record or signed zero");
                field.SetValue(list[0], 19d);
                Require(Equals(read.Invoke(null, [entries, 0]), 19d), "Typed reads lost record identity");
                var copy = (System.Collections.IList)program.GetMethod("copy")!.Invoke(null, [entries])!;
                Require(!ReferenceEquals(list, copy) && copy.Count == 1 && ReferenceEquals(list[0], copy[0]),
                    "Copying a typed list must create a distinct list of the same records");
                list.Clear();
                Require(copy.Count == 1 && Equals(read.Invoke(null, [copy, 0]), 19d),
                    "Changing the original list affected its copy");
                var buildArray = program.GetMethod("build_array")!;
                var array = (Array)buildArray.Invoke(null, [23d])!;
                Require(buildArray.ReturnType == record.MakeArrayType() && Equals(field.GetValue(array.GetValue(0)), 23d),
                    "A record memref lost its CLR array type");
            }
            finally { context.Unload(); }
        }
        try
        {
            session.OptimizeSnapshot(source.Replace("field = \"value\"", "field = \"missing\""));
            throw new Exception("Accepted an unknown field on a typed record");
        }
        catch (MlirException) { }
        string incompatibleRow = source
            .Replace("""%entry = func.call @build(%value) : (f64) -> !tsnet.clr_record_list<{value = f64}>""",
                """%entry = "tsnet.clr_list_new"() : () -> !tsnet.clr_record_list<{different = f64}>""")
            .Replace("""(%rows, %entry) : (!tsnet.clr_list<!tsnet.clr_record_list<{value = f64}>>, !tsnet.clr_record_list<{value = f64}>)""",
                """(%rows, %entry) : (!tsnet.clr_list<!tsnet.clr_record_list<{value = f64}>>, !tsnet.clr_record_list<{different = f64}>)""");
        try
        {
            session.OptimizeSnapshot(incompatibleRow);
            throw new Exception("Accepted an incompatible row in a nested CLR list");
        }
        catch (MlirException) { }
    }

    static void CheckPlainRecord(MlirSession session)
    {
        const string source = """
            module {
              func.func private @layout(i32,!tsnet.string,!tsnet.string,!tsnet.string,!tsnet.string) -> !tsnet.value
              func.func private @initialize(!tsnet.value,i32,!tsnet.string,!tsnet.value)
              func.func private @box(f64) -> !tsnet.value
              func.func private @box_optional(!tsnet.number) -> !tsnet.value
              func.func private @array() -> !tsnet.value
              func.func private @append(!tsnet.value,!tsnet.value)
              func.func private @index(!tsnet.value,!tsnet.number) -> !tsnet.value
              func.func @read(%number: f64, %optional: !tsnet.number, %second: i1) -> !tsnet.number {
                %both = arith.constant 2 : i32
                %zero = arith.constant 0 : i32
                %one = arith.constant 1 : i32
                %x = "tsnet.string_constant"() {value = "x"} : () -> !tsnet.string
                %y = "tsnet.string_constant"() {value = "y"} : () -> !tsnet.string
                %empty = "tsnet.string_constant"() {value = ""} : () -> !tsnet.string
                %record = func.call @layout(%both,%x,%y,%empty,%empty) : (i32,!tsnet.string,!tsnet.string,!tsnet.string,!tsnet.string) -> !tsnet.value
                %a = func.call @box(%number) : (f64) -> !tsnet.value
                %b = func.call @box_optional(%optional) : (!tsnet.number) -> !tsnet.value
                func.call @initialize(%record,%zero,%x,%a) : (!tsnet.value,i32,!tsnet.string,!tsnet.value) -> ()
                func.call @initialize(%record,%one,%y,%b) : (!tsnet.value,i32,!tsnet.string,!tsnet.value) -> ()
                %first = "tsnet.record_number_read"(%record,%x) : (!tsnet.value,!tsnet.string) -> !tsnet.number
                %last = "tsnet.record_number_read"(%record,%y) : (!tsnet.value,!tsnet.string) -> !tsnet.number
                %result = arith.select %second, %last, %first : !tsnet.number
                return %result : !tsnet.number
              }
              func.func @list(%number: f64) -> !tsnet.number {
                %one = arith.constant 1 : i32
                %zero = arith.constant 0 : i32
                %negative_zero = arith.constant -0.0 : f64
                %present = arith.constant true
                %x = "tsnet.string_constant"() {value = "x"} : () -> !tsnet.string
                %empty = "tsnet.string_constant"() {value = ""} : () -> !tsnet.string
                %entries = func.call @array() : () -> !tsnet.value
                %record = func.call @layout(%one,%x,%empty,%empty,%empty) : (i32,!tsnet.string,!tsnet.string,!tsnet.string,!tsnet.string) -> !tsnet.value
                %boxed = func.call @box(%number) : (f64) -> !tsnet.value
                func.call @initialize(%record,%zero,%x,%boxed) : (!tsnet.value,i32,!tsnet.string,!tsnet.value) -> ()
                func.call @append(%entries,%record) : (!tsnet.value,!tsnet.value) -> ()
                %key = "tsnet.number_pack"(%negative_zero,%present) : (f64,i1) -> !tsnet.number
                %entry = func.call @index(%entries,%key) : (!tsnet.value,!tsnet.number) -> !tsnet.value
                %result = "tsnet.record_number_read"(%entry,%x) : (!tsnet.value,!tsnet.string) -> !tsnet.number
                return %result : !tsnet.number
              }
            }
            """;
        var bindings = new Dictionary<string, MlirExternalBinding> {
            ["layout"] = new("Tsnet.Runtime", "", "Js", "MlirObjectFields"),
            ["initialize"] = new("Tsnet.Runtime", "", "Js", "MlirInitializeObjectField"),
            ["box"] = new("Tsnet.Runtime", "", "Js", "MlirBoxNumber"),
            ["box_optional"] = new("Tsnet.Runtime", "", "Js", "BoxNumber"),
            ["array"] = new("Tsnet.Runtime", "", "Js", "MlirArray"),
            ["append"] = new("Tsnet.Runtime", "", "Js", "ArrayAppend"),
            ["index"] = new("Tsnet.Runtime", "", "Js", "IndexGetNumberKey")
        };
        var context = new AssemblyLoadContext("PlainRecords", true);
        try
        {
            var assembly = context.LoadFromStream(new MemoryStream(session.CompileAssembly(source, "PlainRecords", bindings)));
            var record = assembly.GetTypes().Single(type => type.Name.StartsWith("__record", StringComparison.Ordinal) &&
                type.GetField("y") != null);
            Require(record.BaseType == typeof(object) && record.GetField("x")?.FieldType == typeof(double) &&
                record.GetField("y")?.FieldType == typeof(double?), "Confined numeric record did not use plain CLR fields");
            var read = assembly.GetType("Program", true)!.GetMethod("read")!.CreateDelegate<Func<double, double?, bool, double?>>();
            Require(BitConverter.DoubleToInt64Bits(read(-0d, 23, false)!.Value) == long.MinValue &&
                read(3, null, true) == null && double.IsNaN(read(3, double.NaN, true)!.Value),
                "Plain CLR record changed a numeric or missing value");
            var list = assembly.GetType("Program", true)!.GetMethod("list")!;
            var storage = list.GetMethodBody()!.LocalVariables.Select(local => local.LocalType)
                .Single(type => type.IsSZArray);
            Require(storage.GetElementType()?.GetField("x")?.FieldType == typeof(double) &&
                Equals(list.Invoke(null, [23d]), 23d), "A contained array literal lost its typed storage or signed-zero index");
        }
        finally { context.Unload(); }
    }
}
