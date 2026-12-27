using System.Text;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

using static CompilerFunctions;

// Straight lowering only. Mutable bindings are entry-block allocas; MLIR's
// existing promotion passes construct SSA and optimize them.
internal sealed partial class MlirFrontend(Compiler compiler, bool generalStrings = false, bool noDynamic = false,
    IReadOnlyDictionary<int, int> recordListPatterns = null,
    List<MlirFunctionVariants.ClassMethodVariant> classVariants = null)
{
    IReadOnlyDictionary<int, int> RecordListPatterns => recordListPatterns;
    Compiler Source => compiler;
    bool GeneralStrings => generalStrings;
    bool NoDynamic => noDynamic;
    const string NumericMapStorage = MlirCapturePlan.NumericMapStorage;
    readonly Dictionary<int, Node> functions = [];
    readonly HashSet<int> adapters = [];
    readonly HashSet<int> compatibilityBooleanParameters = [];
    readonly HashSet<int> voidBodies = [];
    readonly MlirCapturePlan captures = MlirCapturePlan.Create(compiler, typedModuleStorage: noDynamic, classVariants: classVariants);
    readonly HashSet<int> numericCells = [];
    readonly Dictionary<int, PrivateClassArrayPlan> packedArrays = [];
    readonly Dictionary<int, int> numberFieldMethods = [];
    readonly StringBuilder module = new();
    void PlanNumberFieldMethods()
    {
        for (int id = 1; id <= compiler.node_store.count(); id++) {
            var klass = get_node(id, compiler);
            if (klass.kind != NodeKind.ClassValue) continue;
            for (int child = klass.children; child != 0; child = get_node(child, compiler).next) {
                var method = get_node(child, compiler);
                if (method.kind != NodeKind.Property || method.constant || method.name == 0 || method.right != 0 ||
                    method.third != 0 || method.fourth != 0) continue;
                int entry = scalar_field_function(method.left, compiler);
                if (entry == 0) continue;
                var function = get_node(entry, compiler);
                if (function.third != 0 || !Number0Adapter(function) ||
                    function.fourth == 0 || get_node(function.fourth, compiler).constant) continue;
                int name = SimpleNumberFieldMethod(function, compiler, requireResolveThis: true);
                if (name != 0) {
                    numberFieldMethods.TryAdd(function.symbol, name);
                    RecordNumberFieldProjection(klass, method, function, name);
                }
            }
        }
    }
    internal string Lower(string assemblyName = "Program")
    {
        foreach ((int symbol, string signature) in compiler.DotnetTypes)
            if (MlirClrType.ByRefLike(signature, compiler.DotnetClasses) &&
                (captures.Captured.Contains(symbol) || captures.HasStaticBinding(symbol)))
                throw new CompilationException("A ref struct cannot be captured or stored in a static field");
        // A lexical frame is a general value in every function signature and in module initialization.
        // Reject before emitting typed delegates whose signatures cannot carry that frame.
        if (NoDynamic && captures.Enabled)
        {
            string[] names = captures.Captured.Select(symbol =>
            {
                string name = Text(get_symbol(symbol, compiler).name);
                string storage = captures.StaticBindings.GetValueOrDefault(symbol) ??
                    captures.TypedArrayBindings.GetValueOrDefault(symbol) ?? "untyped";
                string readers = string.Join(", ", captures.LocalArrowReadersOf(symbol).Select(reader =>
                    $"{Text(get_symbol(reader, compiler).name)}{(captures.LocalArrowFunctions.ContainsKey(reader) ? " (typed)" : " (untyped)")}"));
                return readers.Length == 0 ? $"{name} ({storage})" : $"{name} ({storage}), read by {readers}";
            }).Where(name => name.Length != 0).Distinct().Take(8).ToArray();
            string[] arrows = captures.ModuleArrows.Keys.Select(symbol => Text(get_symbol(symbol, compiler).name))
                .Where(name => name.Length != 0).Distinct().Take(8).ToArray();
            string detail = names.Length == 0 ? "" : $" Captured bindings: {string.Join("; ", names)}.";
            if (arrows.Length != 0) detail += $" Typed module arrows: {string.Join(", ", arrows)}.";
            throw new MlirTypedRejectionException(
                "Dynamic code is disabled. This program requires a runtime lexical frame." + detail);
        }

        PlanConstantCaptures();
        PlanLoopConstReads();
        PlanNumberFieldMethods();
        PlanPrivateMethodCalls();
        PlanDirectClassConstruction();
        PlanIntegerLoops();
        PlanClrListCapacities();
        bool Local(int symbol) => !captures.Captured.Contains(symbol) && !captures.HasStaticBinding(symbol) &&
            !captures.LocalArrowCells.ContainsKey(symbol) &&
            captures.Bindings.TryGetValue(symbol, out var binding) &&
            !binding.IsVar && !binding.IsParameter && !binding.Storage.constant;
        // The array binding itself may be const. Counter and accumulator
        // writability are checked by the source operations in the plan.
        foreach (var plan in FindPrivateClassArrays(compiler, null, symbol => Local(symbol) ||
            !captures.Captured.Contains(symbol) && !captures.PlainClasses.ModuleLists.Contains(symbol) &&
            captures.Bindings.TryGetValue(symbol, out var binding) &&
            binding.Storage.constant && get_type(binding.Storage.type, compiler).kind == TypeKind.Array)) {
            var construction = get_node(plan.Construction, compiler);
            int symbol = construction.left == 0 ? 0 : get_node(construction.left, compiler).symbol;
            if (construction.kind == NodeKind.Object ||
                (captures.Bindings.TryGetValue(symbol, out var target) && !target.IsVar && !target.IsParameter))
                packedArrays.Add(plan.Creation, plan);
        }
        numericCells.UnionWith(captures.Scopes.Values.SelectMany(s => s.Values)
            .GroupBy(b => b.Storage.symbol).Where(g => g.All(b => StorageType(b.Storage) == "f64")).Select(g => g.Key));
        if (!generalStrings && captures.Scopes.Values.SelectMany(s => s.Values).Any(n => get_type(n.Storage.type, compiler).kind == TypeKind.String))
            throw new MlirStringRepresentationException("Captured string bindings need general value storage");
        if (captures.Enabled) adapters.UnionWith(captures.RootFunctions.Keys);
        for (int id = 1; id <= compiler.node_store.count(); id++)
        {
            Node node = get_node(id, compiler);
            if (node.kind == NodeKind.Variable && node.constant && compiler.DotnetOwners.ContainsKey(node.symbol))
                constantDeclarations.Add(node.symbol, node);
            if (node.kind == NodeKind.FunctionValue && !captures.PlainClasses.Methods.Contains(node.symbol) &&
                !captures.InlinedPrivateArrowFunctions.Contains(node.symbol) &&
                !captures.ModuleArrowBindings.ContainsKey(node.symbol) &&
                !captures.LocalArrowFunctions.ContainsKey(node.symbol) &&
                !captures.ImmediateArrows.ContainsKey(node.symbol) &&
                !captures.PlainClasses.ErasedFunctions.Contains(node.symbol) && !captures.NumericCollectionVisitorFunctions.Contains(node.symbol) && !captures.TypedClosures.ContainsKey(node.symbol) &&
                !captures.TypedCallbackTargets.Contains(node.symbol) && !captures.StoredClosureResults.ContainsKey(node.symbol) &&
                !captures.NumberPromiseHandlers.Contains(node.symbol) && !captures.NumberPromiseExecutors.ContainsKey(node.symbol) &&
                !captures.TypedScheduledCallbacks.Contains(node.symbol)) adapters.Add(node.symbol);
        }
        for (int id = compiler.functions; id != 0; id = get_node(id, compiler).next)
        {
            Node f = get_node(id, compiler);
            if (captures.PlainClasses.ErasedFunctions.Contains(f.symbol) || captures.NumericCollectionVisitorFunctions.Contains(f.symbol) || captures.StoredClosureResults.ContainsKey(f.symbol)) continue;
            if (f.left == 0 || !SupportedType(f.type) || f.constant && f.third == 0 && f.right == 0)
                throw Error(f, "Unsupported function form or value type");
            if (f.right != 0)
            {
                var marker = get_node(f.right, compiler);
                bool supported = (Op(marker) is "async" or "async class definition" or "async module") && marker.name == 0 ||
                    (Op(marker) is "generator" or "generator class definition") && (Text(marker.name) is "generator" or "async generator");
                if (marker.kind != NodeKind.Undefined || !supported || marker.left != 0 || marker.right != 0 || marker.third != 0 || marker.fourth != 0 || marker.children != 0)
                    throw Error(f, "Unsupported suspending function marker");
            }
            if (f.internal_continuation && (f.right != 0 || f.third != 0 || f.fourth != 0))
                throw Error(f, "An internal continuation must be an ordinary synchronous callback");
            if (f.fourth != 0)
            {
                var receiver = get_node(f.fourth, compiler);
                if (f.fourth != f.children || receiver.kind != NodeKind.Variable || receiver.left != 0 || receiver.right != 0 ||
                    receiver.third != 0 || receiver.fourth != 0 || receiver.children != 0 || receiver.symbol == 0 ||
                    get_type(receiver.type, compiler).kind != TypeKind.Any || Op(receiver) != "this" ||
                    receiver.name != 0 && Text(receiver.name) != "arguments receiver")
                    throw Error(f, "Unsupported hidden receiver form");
            }
            if (f.third != 0 && (get_node(f.third, compiler).kind != NodeKind.Undefined || Op(get_node(f.third, compiler)) != "function prototype"))
                throw Error(f, "Unsupported function marker");
            functions.Add(f.symbol, f);
            foreach (var p in Parameters(f))
            {
                if (!SupportedType(p.type) || p.right != 0 && get_node(p.right, compiler).kind != NodeKind.Destructure || p.fourth != 0 || p.children != 0)
                    throw Error(p, "Unsupported parameter type or binding pattern");
                if (p.third != 0 && (get_node(p.third, compiler).kind != NodeKind.Array || Op(get_node(p.third, compiler)) != "rest" || p.next != 0 || p.left != 0))
                    throw Error(p, "Unsupported rest parameter form");
            }
        }
        // A runtime caller can pass a value outside the declared Boolean type.
        // Preserve it across the adapter and the function's direct call ABI.
        if (!NoDynamic)
            foreach (int symbol in adapters)
                foreach (var parameter in SourceParameters(functions[symbol]))
                    if (get_type(parameter.type, compiler).kind == TypeKind.Boolean)
                        compatibilityBooleanParameters.Add(parameter.symbol);
        var linkedClasses = captures.PlainClasses.LinkedClassLayouts;
        var attachments = captures.PlainClasses.ListAttachmentFields;
        if (linkedClasses.Count == 0 && attachments.Count == 0) module.AppendLine("module {");
        else
        {
            module.AppendLine("module attributes {tsnet.class_layouts = {");
            module.AppendLine(string.Join(",\n", linkedClasses.OrderBy(entry => entry.Value)
                .Select(entry => $"  class{entry.Value} = !tsnet.clr_record<{PlainClassFields(entry.Key)}>")
                .Concat(attachments.OrderBy(entry => entry.Key).Select(entry =>
                    $"  {MlirPlainClasses.AttachedListName(entry.Key)} = !tsnet.clr_record<{{{string.Join(", ", PlainClassFieldDeclarations(entry.Value))}}}>"))));
            if (attachments.Count != 0)
            {
                module.AppendLine("}, tsnet.class_list_bases = {");
                module.AppendLine(string.Join(",\n", attachments.Keys.Order().Select(symbol =>
                    $"  {MlirPlainClasses.AttachedListName(symbol)} = {PlainClassType(captures.PlainClasses.ListAttachmentElements[symbol], list: true)}")));
            }
            module.AppendLine("} } {");
        }
        DeclareClrCalls(assemblyName);
        if (captures.NumberPromiseResolves.Count != 0 || captures.NumberPromiseConstructors.Count != 0 || captures.NumberPromiseAll.Count != 0)
        {
            module.AppendLine($"  func.func private @__tsnet_typed_promise_resolve(!tsnet.number) -> {NumberPromiseType}");
            module.AppendLine($"  func.func private @__tsnet_typed_promise_then({NumberPromiseType}, {NumberUnaryDelegateType}) -> {NumberPromiseType}");
            module.AppendLine($"  func.func private @__tsnet_typed_promise_create({NumberExecutorType}) -> {NumberPromiseType}");
            module.AppendLine($"  func.func private @__tsnet_typed_promise_all({NumberPromiseListType}) -> {NumberArrayPromiseType}");
            module.AppendLine($"  func.func private @__tsnet_typed_promise_then_array({NumberArrayPromiseType}, {NumberArrayDelegateType}) -> {NumberPromiseType}");
            module.AppendLine($"  func.func private @__tsnet_typed_promise_then_discarded({NumberPromiseType}, {NumberResolverType})");
        }
        if (captures.TypedScheduledCalls.Values.Any(call => call.TimeoutDelay == null))
            module.AppendLine($"  func.func private @__tsnet_typed_microtask_enqueue({ScheduledActionType})");
        if (captures.TypedScheduledCalls.Values.Any(call => call.TimeoutDelay != null))
            module.AppendLine($"  func.func private @__tsnet_typed_timeout_enqueue({ScheduledActionType}, f64)");
        module.AppendLine("  func.func private @__tsnet_log(%value: f64)");
        module.AppendLine("  func.func private @__tsnet_clock_now() -> f64");
        DeclareTypedDateHelpers();
        module.AppendLine("  func.func private @__tsnet_log_boolean(%value: i1)");
        module.AppendLine("  func.func private @__tsnet_log_string(%value: !tsnet.string)");
        module.AppendLine("  func.func private @__tsnet_log_optional_number(%value: !tsnet.number)");
        module.AppendLine("  func.func private @__tsnet_log_optional_boolean(%value: !tsnet.optional_boolean)");
        module.AppendLine($"  func.func private @__tsnet_join_strings(!tsnet.string, {ConsoleStrings}) -> !tsnet.string");
        module.AppendLine("  func.func private @__tsnet_console_number_text(f64) -> !tsnet.string");
        module.AppendLine("  func.func private @__tsnet_log_value(%value: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_check_initialized(i1)");
        if ((captures.PlainClasses.NullableListReads.Count != 0 || captures.PlainClasses.RecursiveRecordReads.Count != 0 ||
                captures.PlainClasses.NullableRowResultCalls.Count != 0 ||
                captures.PlainClasses.NullableRecordBindings.Count != 0) &&
                captures.PlainClasses.Writes.Count != 0 ||
            captures.MissingRegExpValues.Count != 0 && captures.RegExpWrites.Count != 0)
            module.AppendLine("  func.func private @__tsnet_require_field_receiver(i1, !tsnet.string)");
        module.AppendLine("  func.func private @__tsnet_require_property_receiver(i1, !tsnet.string)");
        module.AppendLine($"  func.func private @__tsnet_new_uint32_array(i32) -> {Uint32ArrayStorage}");
        module.AppendLine($"  func.func private @__tsnet_new_uint32_array_number(f64) -> {Uint32ArrayStorage}");
        module.AppendLine($"  func.func private @__tsnet_uint32_array_length({Uint32ArrayStorage}) -> f64");
        module.AppendLine($"  func.func private @__tsnet_read_uint32_array({Uint32ArrayStorage}, f64) -> !tsnet.number");
        module.AppendLine($"  func.func private @__tsnet_read_uint32_array_at({Uint32ArrayStorage}, i32) -> !tsnet.number");
        module.AppendLine($"  func.func private @__tsnet_write_uint32_array({Uint32ArrayStorage}, f64, f64)");
        module.AppendLine($"  func.func private @__tsnet_write_uint32_array_at({Uint32ArrayStorage}, i32, f64)");
        DeclareOwnedArrayHelpers();
        DeclareTextDecoderHelpers();
        DeclareCodeUnitHelpers();
        DeclareTextEncoderHelper();
        DeclareTypedErrors();
        DeclareTupleMapHelpers();
        module.AppendLine($"  func.func private @__tsnet_new_numeric_array(!tsnet.number) -> {NumericArrayStorage}");
        module.AppendLine($"  func.func private @__tsnet_missing_numeric_array() -> {NumericArrayStorage}");
        module.AppendLine($"  func.func private @__tsnet_numeric_array_is_missing({NumericArrayStorage}) -> i1");
        module.AppendLine($"  func.func private @__tsnet_numeric_array_length({NumericArrayStorage}) -> f64");
        if (captures.StoredClosureLists.Count != 0)
        {
            module.AppendLine($"  func.func private @__tsnet_call_stored_closure({NumericArrayStorage}, !tsnet.number) -> f64");
            module.AppendLine($"  func.func private @__tsnet_sum_stored_closures({NumericArrayStorage}, !tsnet.number) -> !tsnet.number");
        }
        module.AppendLine($"  func.func private @__tsnet_read_numeric_array({NumericArrayStorage}, !tsnet.number) -> !tsnet.number");
        module.AppendLine($"  func.func private @__tsnet_read_numeric_bits({NumericArrayStorage}, !tsnet.number) -> i32");
        module.AppendLine($"  func.func private @__tsnet_read_numeric_bits_at({NumericArrayStorage}, i32) -> i32");
        module.AppendLine($"  func.func private @__tsnet_write_numeric_array({NumericArrayStorage}, !tsnet.number, !tsnet.number)");
        module.AppendLine($"  func.func private @__tsnet_new_bit_array() -> {MlirCapturePlan.BitArrayStorage}");
        module.AppendLine($"  func.func private @__tsnet_bit_array_length({MlirCapturePlan.BitArrayStorage}) -> f64");
        module.AppendLine($"  func.func private @__tsnet_read_bit_array({MlirCapturePlan.BitArrayStorage}, !tsnet.number) -> i32");
        module.AppendLine($"  func.func private @__tsnet_read_bit_array_at({MlirCapturePlan.BitArrayStorage}, i32) -> i32");
        module.AppendLine($"  func.func private @__tsnet_write_bit_array({MlirCapturePlan.BitArrayStorage}, !tsnet.number, i32)");
        module.AppendLine($"  func.func private @__tsnet_write_bit_array_at({MlirCapturePlan.BitArrayStorage}, i32, i32)");
        module.AppendLine($"  func.func private @__tsnet_probe_dense_numeric_write({NumericArrayStorage}, i32) -> memref<?xf64>");
        module.AppendLine($"  func.func private @__tsnet_fill_numeric_array({NumericArrayStorage}, !tsnet.number) -> {NumericArrayStorage}");
        module.AppendLine($"  func.func private @__tsnet_push_numeric_array({NumericArrayStorage}, !tsnet.number) -> f64");
        module.AppendLine($"  func.func private @__tsnet_pop_numeric_array({NumericArrayStorage}) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_record_list_at_index(!tsnet.number, i32) -> i32");
        module.AppendLine($"  func.func private @__tsnet_join_numeric_array({NumericArrayStorage}, !tsnet.string) -> !tsnet.string");
        module.AppendLine($"  func.func private @__tsnet_index_of_numeric_array({NumericArrayStorage}, !tsnet.number, !tsnet.number) -> f64");
        module.AppendLine($"  func.func private @__tsnet_copy_within_numeric_array({NumericArrayStorage}, !tsnet.number, !tsnet.number, !tsnet.number) -> {NumericArrayStorage}");
        DeclareStringArrays();
        DeclareNumberStringArrays();
        DeclarePrimitiveValues();
        DeclareStringOrByteViews();
        module.AppendLine("  func.func private @__tsnet_check_numeric_array_length(f64) -> f64");
        module.AppendLine("  func.func private @__tsnet_debugger()");
        module.AppendLine("  func.func private @__tsnet_box_number(%value: f64) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_box_nullable(%value: !tsnet.number) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_box_optional_boolean(%value: !tsnet.optional_boolean) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_box_optional_string(%value: !tsnet.optional_string) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_require_string(%payload: !tsnet.string, %defined: i1) -> !tsnet.string");
        module.AppendLine("  func.func private @__tsnet_string_dispatch_length(!tsnet.string) -> i32");
        module.AppendLine("  func.func private @__tsnet_string_dispatch_character(!tsnet.string, i32) -> i32");
        module.AppendLine("  func.func private @__tsnet_array() -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_numeric_array_literal() -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_append_literal_number(!tsnet.value, f64)");
        module.AppendLine("  func.func private @__tsnet_frame_cache_const(%frame: !tsnet.value, %symbol: i32, %slot: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_const_cache_miss(!tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_probe_object_keys_length(i32, !tsnet.value) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_frame_read_cached_const(%cached: !tsnet.value, %frame: !tsnet.value, %symbol: i32, %slot: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_can_pack_push(%array: !tsnet.value, %count: f64) -> i1");
        module.AppendLine("  func.func private @__tsnet_guard_promise_then(!tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_promise_then_guarded(!tsnet.value, !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_can_pack_class(%class: !tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_packed_loop_limit(%limit: f64) -> i32");
        module.AppendLine("  func.func private @__tsnet_fresh_function_field(%name: !tsnet.string) -> i1");
        module.AppendLine("  func.func private @__tsnet_object() -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_object_fields(%count: i32, %first: !tsnet.string, %second: !tsnet.string, %third: !tsnet.string, %fourth: !tsnet.string) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_initialize_object_field(%target: !tsnet.value, %index: i32, %key: !tsnet.string, %value: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_create_class(%name: !tsnet.string, %fields: !tsnet.value, %constructor: !tsnet.value, %parent: !tsnet.value, %derived: i1, %source: !tsnet.string) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_create_class_fields(%name: !tsnet.string, %fields: !tsnet.value, %constructor: !tsnet.value, %parent: !tsnet.value, %derived: i1, %source: !tsnet.string, %count: i32, %references: i32, %key0: !tsnet.string, %key1: !tsnet.string, %key2: !tsnet.string, %key3: !tsnet.string) -> !tsnet.value");
        const string classLayoutArgs = "i32, i32, !tsnet.string, !tsnet.string, !tsnet.string, !tsnet.string, i32, !tsnet.string, !tsnet.string, !tsnet.string, !tsnet.string";
        module.AppendLine($"  func.func private @__tsnet_create_class_with_defaults(!tsnet.string, !tsnet.value, !tsnet.value, !tsnet.value, i1, !tsnet.string, {classLayoutArgs}) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_class_method(%class: !tsnet.value, %key: !tsnet.string, %method: !tsnet.value, %static: i1, %mode: i32)");
        module.AppendLine("  func.func private @__tsnet_class_field(%receiver: !tsnet.value, %key: !tsnet.string, %value: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_class_number_field(%receiver: !tsnet.value, %key: !tsnet.string, %value: !tsnet.number)");
        module.AppendLine("  func.func private @__tsnet_initialize_class(%receiver: !tsnet.value, %fields: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_super_base(%home: !tsnet.value, %receiver: !tsnet.value, %static: i1) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_super_constructor(%receiver: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_super_call(%receiver: !tsnet.value, %constructor: !tsnet.value, %arguments: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_super_initializer(%receiver: !tsnet.value, %callback: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_object_home(%function: !tsnet.value, %home: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_name_function(%function: !tsnet.value, %key: !tsnet.string) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_define_accessor(%receiver: !tsnet.value, %key: !tsnet.string, %function: !tsnet.value, %mode: i32)");
        module.AppendLine("  func.func private @__tsnet_private_member(%name: !tsnet.string, %kind: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_caught(%exception: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_rethrow(%exception: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_iteration_start(%source: !tsnet.value, %keys: i1) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_iteration_next(%state: !tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_iteration_value(%state: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_iteration_close(%state: !tsnet.value, %throwing: i1)");
        module.AppendLine("  func.func private @__tsnet_destructure_start(%source: !tsnet.value, %object: i1) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_destructure_read(%state: !tsnet.value, %key: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_destructure_skip(%state: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_destructure_rest(%state: !tsnet.value, %target: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_destructure_close(%state: !tsnet.value, %throwing: i1)");
        module.AppendLine("  func.func private @__tsnet_delete(%receiver: !tsnet.value, %key: !tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_delete_super(%key: !tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_async_function(%arg0: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_async_await(%arg0: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_async_await_continue(%arg0: !tsnet.value, %arg1: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_async_resume(%arg0: !tsnet.value, %arg1: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_async_try(%arg0: !tsnet.value, %arg1: !tsnet.value, %arg2: !tsnet.value, %arg3: !tsnet.value, %arg4: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_async_try_end(%arg0: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_async_iterator_try(%arg0: !tsnet.value, %arg1: !tsnet.value, %arg2: !tsnet.value, %arg3: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_async_iteration_close(%arg0: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_async_destructure_close(%arg0: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_for_await_next(%arg0: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_for_await_accept(%arg0: !tsnet.value, %arg1: !tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_for_await_needs_close(%arg0: !tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_for_await_close(%arg0: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_require_iterator_result(%arg0: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_generator_function(%function: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_async_generator_function(%function: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_generator_create(%start: !tsnet.value, %async: i1) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_generator_yield(%value: !tsnet.value, %next: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_generator_delegate(%source: !tsnet.value, %next: !tsnet.value, %async: i1) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_using_stack() -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_using_add(%state: !tsnet.value, %value: !tsnet.value, %async: i1) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_using_error(%state: !tsnet.value, %error: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_using_dispose(%state: !tsnet.value, %async: i1) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_define_private(%class: !tsnet.value, %name: !tsnet.string, %kind: i32, %function: !tsnet.value, %existing: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_initialize_private(%receiver: !tsnet.value, %member: !tsnet.value, %value: !tsnet.value, %mode: i32, %name: i1)");
        module.AppendLine("  func.func private @__tsnet_private_get(%receiver: !tsnet.value, %member: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_private_set(%receiver: !tsnet.value, %member: !tsnet.value, %value: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_private_has(%member: !tsnet.value, %receiver: !tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_define_auto(%class: !tsnet.value, %key: !tsnet.string, %static: i1) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_initialize_auto(%receiver: !tsnet.value, %slot: !tsnet.value, %value: !tsnet.value, %name: i1)");
        module.AppendLine("  func.func private @__tsnet_assign_auto(%receiver: !tsnet.value, %slot: !tsnet.value, %value: !tsnet.value, %name: i1)");
        module.AppendLine("  func.func private @__tsnet_initialize_enum(%value: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_seal_namespace(%value: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_define_own(%target: !tsnet.value, %key: !tsnet.string, %value: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_property_key(%key: !tsnet.value) -> !tsnet.string");
        module.AppendLine("  func.func private @__tsnet_object_spread(%target: !tsnet.value, %source: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_literal_prototype(%target: !tsnet.value, %prototype: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_builtin(%name: !tsnet.string) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_builtin_by_id(%id: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_error_constructor(%name: !tsnet.string) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_function_arguments(%target: !tsnet.value, %arguments: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_call_arguments_new(%length: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_call_arguments_store(%arguments: !tsnet.value, %index: i32, %value: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_function_packed_arguments(%target: !tsnet.value, %arguments: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_method_packed_arguments(%target: !tsnet.value, %receiver: !tsnet.value, %arguments: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_construct_packed_arguments(%target: !tsnet.value, %arguments: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_log_packed_arguments(%arguments: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_function0(%target: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_fixed_number_function(f64, !tsnet.string, !tsnet.string) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_try_sum_pure_array(!tsnet.value, f64, i1) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_try_sum_class_string_lengths(!tsnet.value, !tsnet.string, !tsnet.number) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_try_write_class_strings(!tsnet.value, !tsnet.string, !tsnet.string) -> i1");
        module.AppendLine("  func.func private @__tsnet_class_array_storage(!tsnet.value) -> memref<?x!tsnet.value>");
        module.AppendLine("  func.func private @__tsnet_guard_push_string_args(!tsnet.value, !tsnet.value, f64) -> memref<?x!tsnet.value>");
        module.AppendLine("  func.func private @__tsnet_has_class_array_storage(memref<?x!tsnet.value>) -> i1");
        module.AppendLine("  func.func private @__tsnet_class_array_length(!tsnet.value) -> i32");
        module.AppendLine($"  func.func private @__tsnet_check_class_row(!tsnet.value, i32, i32, i32, {classLayoutArgs}) -> i1");
        module.AppendLine("  func.func private @__tsnet_class_projection_method(!tsnet.value, !tsnet.value, !tsnet.string, !tsnet.string) -> !tsnet.value");
        module.AppendLine($"  func.func private @__tsnet_check_numeric_class_method(!tsnet.value, !tsnet.value, !tsnet.string, !tsnet.string, i32, {classLayoutArgs}) -> !tsnet.value");
        module.AppendLine($"  func.func private @__tsnet_sum_numeric_class_method(memref<?x!tsnet.value>, i32, f64, !tsnet.string, !tsnet.string, i32, {classLayoutArgs}) -> !tsnet.number");
        module.AppendLine($"  func.func private @__tsnet_sum_class_string_slots(!tsnet.value, !tsnet.number, !tsnet.string, i32, {classLayoutArgs}) -> !tsnet.number");
        module.AppendLine($"  func.func private @__tsnet_write_class_literal_string_array(memref<?x!tsnet.value>, i32, !tsnet.string, !tsnet.string, i32, {classLayoutArgs}) -> i1");
        const string projectionArgs = "(!tsnet.value, i32, " + classLayoutArgs + ")";
        module.AppendLine($"  func.func private @__tsnet_project_class_number{projectionArgs} -> f64");
        module.AppendLine($"  func.func private @__tsnet_project_class_string{projectionArgs} -> !tsnet.string");
        module.AppendLine($"  func.func private @__tsnet_project_class_boolean{projectionArgs} -> i1");
        module.AppendLine("  func.func private @__tsnet_guard_array_append(!tsnet.value, f64) -> i1");
        module.AppendLine("  func.func private @__tsnet_array_append_guarded(!tsnet.value, !tsnet.value) -> f64");
        module.AppendLine("  func.func private @__tsnet_function_number0(%target: !tsnet.value) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_method_number0(%target: !tsnet.value, %receiver: !tsnet.value) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_function1(%target: !tsnet.value, %argument: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_function_number1(%target: !tsnet.value, %argument: !tsnet.number) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_method_number1(%target: !tsnet.value, %receiver: !tsnet.value, %argument: !tsnet.number) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_method_number_result1(%target: !tsnet.value, %receiver: !tsnet.value, %argument: !tsnet.number) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_method_argument_number(%target: !tsnet.value, %receiver: !tsnet.value, %argument: !tsnet.value) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_construct0(%target: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_construct_argument(%target: !tsnet.value, %argument: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_class_string_argument(!tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_construct_scalar_fields(!tsnet.value, i32, i32, f64, f64, f64, f64, !tsnet.value, !tsnet.value, !tsnet.value, !tsnet.value) -> !tsnet.value");
        module.AppendLine($"  func.func private @__tsnet_construct_with_defaults(!tsnet.value, f64, f64, f64, f64, !tsnet.value, !tsnet.value, !tsnet.value, !tsnet.value, {classLayoutArgs}) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_construct_number1(%target: !tsnet.value, %argument: !tsnet.number) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_construct_numeric_array0(%target: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_construct_numeric_array1(%target: !tsnet.value, %argument: !tsnet.number) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_construct_arguments(%target: !tsnet.value, %arguments: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_instanceof(%value: !tsnet.value, %target: !tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_log_arguments(%arguments: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_array_append(%array: !tsnet.value, %value: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_array_hole(%array: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_array_spread(%array: !tsnet.value, %source: !tsnet.value, %extra: i32)");
        module.AppendLine("  func.func private @__tsnet_index_get(%receiver: !tsnet.value, %key: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_index_get_number_key(%receiver: !tsnet.value, %key: !tsnet.number) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_index_get_number(%receiver: !tsnet.value, %key: !tsnet.number) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_increment_number_index(!tsnet.value, !tsnet.number)");
        module.AppendLine("  func.func private @__tsnet_try_move_number_index(!tsnet.value, i32, !tsnet.value, i32, i32) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_probe_byte_read_buffer(!tsnet.value) -> memref<?xi8>");
        module.AppendLine("  func.func private @__tsnet_has_byte_read_buffer(memref<?xi8>) -> i1");
        module.AppendLine("  func.func private @__tsnet_read_byte_number(memref<?xi8>, f64) -> !tsnet.number");
        if (captures.HasOwnedByteArrays)
        {
            module.AppendLine("  func.func private @__tsnet_uint8_literal(!tsnet.string) -> !tsnet.uint8_array");
            module.AppendLine("  func.func private @__tsnet_uint8_read(!tsnet.uint8_array, f64) -> !tsnet.number");
            module.AppendLine("  func.func private @__tsnet_uint8_read_int(!tsnet.uint8_array, f64) -> i32");
            module.AppendLine("  func.func private @__tsnet_uint8_read_index(!tsnet.uint8_array, i64) -> !tsnet.number");
            module.AppendLine("  func.func private @__tsnet_uint8_read_int_index(!tsnet.uint8_array, i64) -> i32");
        }
        module.AppendLine("  func.func private @__tsnet_byte_window_position(memref<?xi8>, f64, i1, i32, i32) -> i32");
        module.AppendLine("  func.func private @__tsnet_typed_byte_window_position(!tsnet.uint8_array, f64, i32, i32) -> i32");
        module.AppendLine("  func.func private @__tsnet_read_byte_at(memref<?xi8>, i32) -> i32");
        module.AppendLine("  func.func private @__tsnet_read_typed_byte_at(!tsnet.uint8_array, i32) -> i32");
        module.AppendLine("  func.func private @__tsnet_probe_int32_write_buffer(!tsnet.value, i32) -> memref<?xi8>");
        module.AppendLine("  func.func private @__tsnet_write_int32_buffer(memref<?xi8>, i32, f64)");
        module.AppendLine("  func.func private @__tsnet_probe_packed_number_write(!tsnet.value, i32) -> memref<?xf64>");
        module.AppendLine("  func.func private @__tsnet_has_packed_number_buffer(memref<?xf64>) -> i1");
        module.AppendLine("  func.func private @__tsnet_canonical_number(f64) -> f64");
        module.AppendLine("  func.func private @__tsnet_try_forward_byte_copy(!tsnet.value, f64, i1, f64, f64) -> i1");
        module.AppendLine("  func.func private @__tsnet_try_frame_forward_byte_copy(!tsnet.value, i32, i32, f64, i1, f64, f64) -> i1");
        module.AppendLine("  func.func private @__tsnet_byte_prefix(!tsnet.value, f64, f64, f64) -> i32");
        module.AppendLine("  func.func private @__tsnet_typed_byte_prefix(!tsnet.uint8_array, f64, f64, f64) -> i32");
        module.AppendLine("  func.func private @__tsnet_frame_byte_prefix(!tsnet.value, i32, i32, f64, f64, f64) -> i32");
        module.AppendLine("  func.func private @__tsnet_index_get_number_value(%receiver: !tsnet.value, %key: !tsnet.value) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_property_get_number(%receiver: !tsnet.value, %key: !tsnet.string) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_record_field(%receiver: !tsnet.value, %key: !tsnet.string, %slot: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_index_set(%receiver: !tsnet.value, %key: !tsnet.value, %value: !tsnet.value)");
        module.AppendLine("  func.func private @__tsnet_index_set_number(%receiver: !tsnet.value, %key: !tsnet.value, %value: !tsnet.number)");
        module.AppendLine("  func.func private @__tsnet_index_set_number_key(%receiver: !tsnet.value, %key: !tsnet.number, %value: !tsnet.number)");
        module.AppendLine("  func.func private @__tsnet_checked_number(%value: !tsnet.value) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_checked_boolean(%value: !tsnet.value) -> !tsnet.optional_boolean");
        module.AppendLine("  func.func private @__tsnet_checked_string(%value: !tsnet.value) -> !tsnet.optional_string");
        module.AppendLine("  func.func private @__tsnet_assert_string(%value: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_call_arguments(%method: !tsnet.value, %receiver: !tsnet.value, %arguments: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_call0(%method: !tsnet.value, %receiver: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_call_argument(%method: !tsnet.value, %receiver: !tsnet.value, %argument: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_regexp_match_view(!tsnet.value, !tsnet.value, !tsnet.value, i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_regexp_capture(!tsnet.value, i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_regexp_capture_length(!tsnet.value, i32) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_regexp_match_index(!tsnet.value) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_call_value_number(%method: !tsnet.value, %receiver: !tsnet.value, %first: !tsnet.value, %second: !tsnet.number, %isMethod: i1) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_call_number_pair(%method: !tsnet.value, %receiver: !tsnet.value, %first: !tsnet.number, %second: !tsnet.number, %isMethod: i1) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_in(%key: !tsnet.value, %target: !tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_box_boolean(%value: i1) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_box_string(%value: !tsnet.string) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_undefined() -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_null() -> !tsnet.null");
        module.AppendLine("  func.func private @__tsnet_typeof(%value: !tsnet.value) -> !tsnet.string");
        module.AppendLine("  func.func private @__tsnet_truthy(%value: !tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_nullish(%value: !tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_is_undefined(%value: !tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_call_rest(%arguments: !tsnet.value, %start: i32, %numeric: i1) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_function_argument(%arguments: !tsnet.value, %index: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_function_rest(%arguments: !tsnet.value, %index: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_raw_arguments(%arguments: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_arguments_receiver(%receiver: !tsnet.value, %arguments: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_resolve_this(%receiver: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_new_target(%receiver: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_enable_new_target(%function: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_arguments(%receiver: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_frame_create_slots(%parent: !tsnet.value, %count: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_frame_root(%frame: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_frame_clone(%frame: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_frame_declare_slot(%frame: !tsnet.value, %symbol: i32, %slot: i32, %value: !tsnet.value, %initialized: i1, %constant: i1)");
        module.AppendLine("  func.func private @__tsnet_frame_read_slot(%frame: !tsnet.value, %symbol: i32, %slot: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_frame_write_slot(%frame: !tsnet.value, %symbol: i32, %slot: i32, %value: !tsnet.value, %initialize: i1)");
        module.AppendLine("  func.func private @__tsnet_frame_declare_number_slot(%frame: !tsnet.value, %symbol: i32, %slot: i32, %value: !tsnet.number, %initialized: i1, %constant: i1)");
        module.AppendLine("  func.func private @__tsnet_frame_read_number_slot(%frame: !tsnet.value, %symbol: i32, %slot: i32) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_frame_probe_read_number(!tsnet.value, i32, i32) -> !tsnet.number");
        module.AppendLine("  func.func private @__tsnet_frame_write_number_slot(%frame: !tsnet.value, %symbol: i32, %slot: i32, %value: !tsnet.number, %initialize: i1)");
        DeclareCollectionVisitors();
        DeclareCollectionMethods();
        DeclareTypedStringMethods();
        DeclareTypedRegExp();
        module.AppendLine("  func.func private @__tsnet_add(%left: !tsnet.value, %right: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_numeric_binary(%left: !tsnet.value, %right: !tsnet.value, %op: !tsnet.string) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_equal(%left: !tsnet.value, %right: !tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_loose_equal(%left: !tsnet.value, %right: !tsnet.value) -> i1");
        module.AppendLine("  func.func private @__tsnet_relational(%left: !tsnet.value, %right: !tsnet.value, %mode: i32) -> i1");
        module.AppendLine("  func.func private @__tsnet_number(%value: !tsnet.value) -> f64");
        module.AppendLine("  func.func private @__tsnet_numeric_value(%value: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_numeric_step(%value: !tsnet.value, %delta: i32) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_negate(%value: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_bitnot(%value: !tsnet.value) -> !tsnet.value");
        module.AppendLine("  func.func private @__tsnet_text(%value: !tsnet.value) -> !tsnet.string");
        module.AppendLine("  func.func private @__tsnet_template_text(%value: !tsnet.value) -> !tsnet.string");
        module.AppendLine("  func.func private @__tsnet_concat(%left: !tsnet.string, %right: !tsnet.string) -> !tsnet.string");
        module.AppendLine("  func.func private @__tsnet_int32(%value: f64) -> i32");
        if (compiler.DotnetTypes.Count != 0 || compiler.DotnetCalls.Count != 0)
        {
            foreach (string operation in new[] { "div64", "div64_un", "rem64", "rem64_un" })
                module.AppendLine($"  func.func private @__tsnet_clr_{operation}(i64, i64) -> i64");
            module.AppendLine("  func.func private @__tsnet_clr_div_un(i32, i32) -> i32");
            module.AppendLine("  func.func private @__tsnet_clr_rem_un(i32, i32) -> i32");
            module.AppendLine("  func.func private @__tsnet_clr_div(i32, i32) -> i32");
            module.AppendLine("  func.func private @__tsnet_clr_rem(i32, i32) -> i32");
        }
        module.AppendLine("  func.func private @__tsnet_remainder(%left: f64, %right: f64) -> f64");
        module.AppendLine("  func.func private @__tsnet_power(%left: f64, %right: f64) -> f64");
        module.AppendLine("  func.func private @__tsnet_math_min(f64, f64) -> f64");
        module.AppendLine("  func.func private @__tsnet_math_floor(f64) -> f64");
        module.AppendLine("  func.func private @__tsnet_math_max(f64, f64) -> f64");
        module.AppendLine("  func.func private @__tsnet_math_ceil(f64) -> f64");
        module.AppendLine("  func.func private @__tsnet_math_log(f64) -> f64");
        module.AppendLine("  func.func private @__tsnet_double_is_nan(f64) -> i1");
        module.AppendLine("  func.func private @__tsnet_double_is_finite(f64) -> i1");
        module.AppendLine("  func.func private @__tsnet_double_is_integer(f64) -> i1");
        module.AppendLine("  func.func private @__tsnet_number_text(%value: f64) -> !tsnet.string");
        module.AppendLine("  func.func private @__tsnet_parse_number(%value: !tsnet.optional_string) -> f64");
        module.AppendLine("  func.func private @__tsnet_boolean_text(%value: i1) -> !tsnet.string");
        var valueReturning = MlirPlainClasses.ValueReturningFunctions(compiler, captures);
        foreach (var f in functions.Values)
        {
            if (compiler.DotnetTypes.GetValueOrDefault(f.symbol) == "void")
                voidBodies.Add(f.symbol);
            else if (f.right == 0 && !f.internal_continuation && AbiType(f) == "!tsnet.value" &&
                !captures.InlinedPrivateArrowFunctions.Contains(f.symbol) &&
                !captures.LoopClosureSnapshots.ContainsKey(f.symbol) && !captures.TypedClosures.ContainsKey(f.symbol) &&
                !valueReturning.Contains(get_symbol(f.symbol, compiler).function) &&
                (!captures.TypedCallbackTargets.Contains(f.symbol) || captures.VoidCallbackTargets.Contains(f.symbol)))
                voidBodies.Add(f.symbol);
        }
        foreach (var f in functions.Values)
        {
            if (captures.InlinedPrivateArrowFunctions.Contains(f.symbol)) continue;
            if (captures.TypedClosures.TryGetValue(f.symbol, out var typedClosure))
                new Body(this, f).EmitTypedClosure(typedClosure);
            else if (captures.NumberPromiseHandlers.Contains(f.symbol) && captures.LoopClosureSnapshots.TryGetValue(f.symbol, out var promiseSnapshot))
                new Body(this, f).EmitTypedClosure(new(promiseSnapshot.Expression, promiseSnapshot.CounterRead, promiseSnapshot.Parameter));
            else if (!captures.LoopClosureSnapshots.TryGetValue(f.symbol, out var snapshot)) new Body(this, f).Emit();
            else if (snapshot.Parameter != 0) new Body(this, f).EmitNumericCapture(snapshot);
        }
        new Body(this, null).Emit();
        foreach (var (symbol, visitor) in collectionVisitors) {
            new Body(this, null).EmitCollectionVisitor(symbol, visitor, false);
            new Body(this, null).EmitCollectionVisitor(symbol, visitor, true);
        }
        foreach (int symbol in adapters) {
            if (captures.LoopClosureSnapshots.ContainsKey(symbol)) continue;
            var body = new Body(this, functions[symbol]);
            if (Number0Adapter(functions[symbol])) body.EmitNumber0Adapter();
            else {
                body.EmitAdapter();
                var abi = ArgumentAdapter(functions[symbol]);
                if (abi != ArgumentAbi.None) body.EmitArgumentAdapter(abi);
            }
        }
        DeclarePointerOperations();
        foreach ((string symbol, MlirExternalBinding binding) in clrBindings)
            if (binding.ClrCall is {} call)
                DeclareClrSignature(symbol, call);
        module.AppendLine("}");
        return module.ToString();
    }
    IEnumerable<Node> Parameters(Node function)
    {
        for (int p = function.children; p != 0; p = get_node(p, compiler).next) yield return get_node(p, compiler);
    }
    string Text(int id)
    {
        byte[] bytes = new byte[text_size(id, compiler)];
        for (int i = 0; i < bytes.Length; i++) bytes[i] = text_byte(id, i, compiler);
        return Encoding.UTF8.GetString(bytes);
    }
    string Op(Node node) => Text(get_token(node.token, compiler).text);
    bool SupportedType(int type) => get_type(type, compiler).kind is TypeKind.Number or TypeKind.Boolean or TypeKind.String or TypeKind.Void or TypeKind.Any or TypeKind.Unknown or TypeKind.Array or TypeKind.Shape or TypeKind.RegExp or TypeKind.RecordUnion or TypeKind.Null;
    string StorageType(Node node)
    {
        if (compiler.DotnetTypes.TryGetValue(node.symbol, out string numeric))
            return numeric == "i32" && (captures.StaticBindings.ContainsKey(node.symbol) || captures.Captured.Contains(node.symbol)) ? "f64" : numeric;
        // A dynamic caller can omit a null-typed argument or supply a different
        // value. Preserve it through local copies, forwarded calls and returns.
        if (!NoDynamic && get_type(node.type, compiler).kind == TypeKind.Null) return "!tsnet.value";
        if (get_type(node.type, compiler) is { kind: TypeKind.Any, flags: var typedFlags } &&
            (typedFlags & TypeFlags.TypedError) != 0) return NoDynamic ? ErrorStorage : "!tsnet.value";
        if (get_type(node.type, compiler) is { kind: TypeKind.Any, flags: var typeFlags } &&
            (typeFlags & TypeFlags.OptionalString) != 0) return "!tsnet.string";
        if (captures.StaticRecordBindings.TryGetValue(node.symbol, out var staticRecord))
            return PlainClassType(staticRecord);
        if (captures.StaticRecordParameters.TryGetValue(node.symbol, out var staticParameterRecord))
            return PlainClassType(staticParameterRecord);
        if (captures.BitwiseIntegerLocals.Contains(node.symbol)) return "i32";
        if (node.kind == NodeKind.Function && captures.PlainClasses.StaticMethodValueMethods.ContainsKey(node.symbol))
            return get_type(node.type, compiler).kind switch
            {
                TypeKind.Number => "f64",
                TypeKind.Boolean => "i1",
                TypeKind.String => generalStrings ? "!tsnet.value" : "!tsnet.string",
                TypeKind.Null => "!tsnet.null",
                _ => "!tsnet.value"
            };
        if (captures.EmptyOptionParameters.Contains(node.symbol)) return "i1";
        if (captures.PlainClasses.ListAttachmentFields.ContainsKey(node.symbol)) return MlirPlainClasses.AttachedListType(node.symbol);
        if (captures.PlainClasses.TupleMaps.TryGetValue(node.symbol, out var tupleMap)) return TupleMapType(tupleMap);
        if (captures.ByteRecordBindings.Contains(node.symbol) ||
            node.kind == NodeKind.Function && captures.ByteRecordReturns.Contains(node.symbol)) return ByteRecordStorage;
        if (node.kind == NodeKind.Function && captures.ErrorResults.Contains(node.symbol)) return ErrorStorage;
        if (captures.ErrorBindings.Contains(node.symbol)) return ErrorLayoutType(captures.ErrorBindingOrigins.GetValueOrDefault(node.symbol));
        if (captures.RegexCallbackScalars.TryGetValue(node.symbol, out string callbackScalar)) return callbackScalar;
        if (captures.NumericArrayLocals.Contains(node.symbol) || captures.InferredNumericLocals.Contains(node.symbol)) return "f64";
        if (node is { kind: NodeKind.Variable, constant: true } &&
            captures.ByteLengthNumberFallbacks.Contains(node.left)) return "f64";
        if (captures.OptionalOwnedArrayLengthBindings.Contains(node.symbol)) return "f64";
        if (captures.TextEncoderBindings.Contains(node.symbol)) return "i1";
        if (captures.TextDecoderBindings.Contains(node.symbol)) return TextDecoderStorage;
        if (captures.DateTimestampBindings.Contains(node.symbol)) return "f64";
        if (captures.RegExpMatchBindings.Contains(node.symbol)) return MlirCapturePlan.RegExpMatchStorage;
        if (captures.StringOrRegExpParameters.Contains(node.symbol)) return MlirCapturePlan.StringOrRegExpStorage;
        if (captures.RegExpBindings.Contains(node.symbol) || node.kind == NodeKind.Function && captures.RegExpReturns.Contains(node.symbol))
            return MlirCapturePlan.RegExpStorage;
        if (captures.StringDefaultParameters.Contains(node.symbol) || captures.StringFallbackParameters.Contains(node.symbol) ||
            captures.PlainClasses.RecordStringLocals.Contains(node.symbol))
            return "!tsnet.string";
        if (node.kind == NodeKind.Function && captures.PlainClasses.ListResults.TryGetValue(node.symbol, out var list))
            return captures.PlainClasses.CompletionListResults.Contains(node.symbol)
                ? ListCompletionType(PlainClassType(list, list: true)) : PlainClassType(list, list: true);
        if (node.kind == NodeKind.Function && captures.PlainClasses.RecordResults.TryGetValue(node.symbol, out var record))
            return PlainClassType(record);
        if (node.kind == NodeKind.Function && captures.OwnedArrayReturns.TryGetValue(node.symbol, out var arrayResult))
            return arrayResult;
        if (captures.ProjectedCallbackBindings.Contains(node.symbol)) return "i1";
        if (captures.TypedCallbackBindings.TryGetValue(node.symbol, out var callback)) return CallbackType(callback);
        if (captures.PlainClasses.CallbackParameterSignatures.TryGetValue(node.symbol, out int callbackSignature))
            return CallbackType(callbackSignature);
        if (captures.FixedViewArrayBindings.TryGetValue(node.symbol, out var viewArray)) return viewArray.Storage;
        if (captures.RawStringArrayBindings.Contains(node.symbol)) return MlirCapturePlan.RawStringArrayStorage;
        if (captures.StringOrByteViewLocals.Contains(node.symbol)) return StringOrByteViewStorage;
        if (captures.TypedArrayBindings.TryGetValue(node.symbol, out var arrayType)) return arrayType;
        if (captures.NumericCollectionBindings.TryGetValue(node.symbol, out string collection)) return collection;
        if (captures.WeakMapBindings.TryGetValue(node.symbol, out string weakMap)) return weakMap;
        if (captures.WeakMapListLayouts.ContainsKey(node.symbol)) return WeakMapListType(node.symbol);
        if (captures.Uint8ArrayParameters.Contains(node.symbol)) return MlirCapturePlan.Uint8ArrayStorage;
        if (captures.ReturnedClosureBindings.TryGetValue(node.symbol, out int closure) ||
            node.kind == NodeKind.Function && captures.ReturnedClosureFactories.TryGetValue(node.symbol, out closure))
            return captures.ReturnedClosureType(closure);
        if (captures.NumberPromiseBindings.Contains(node.symbol)) return NumberPromiseType;
        if (node.kind == NodeKind.Function && captures.NumberPromiseReturns.Contains(node.symbol)) return NumberPromiseType;
        if (captures.NumberArrayPromiseBindings.Contains(node.symbol)) return NumberArrayPromiseType;
        if (captures.NumberArrayPromiseParameters.Contains(node.symbol)) return NumericArrayStorage;
        if (captures.NumberPromiseLists.Contains(node.symbol)) return NumberPromiseListType;
        if (captures.NumberResolverBindings.Contains(node.symbol)) return NumberResolverRecordType;
        if (captures.NumberResolverParameters.Contains(node.symbol)) return NumberResolverType;
        if (captures.PlainClasses.Receivers.TryGetValue(node.symbol, out var fields)) return PlainClassType(fields);
        if (captures.PlainClasses.LocalInstances.TryGetValue(node.symbol, out fields)) return PlainClassType(fields);
        if (captures.PlainClasses.NestedRowBindings.TryGetValue(node.symbol, out fields)) return NestedRowType(fields);
        if (captures.PlainClasses.Lists.TryGetValue(node.symbol, out fields))
            return captures.PlainClasses.CompletionListBindings.Contains(node.symbol)
                ? ListCompletionType(PlainClassType(fields, list: true)) : RecordCollectionType(node.symbol, fields);
        if (captures.ClosedScalarParameters.TryGetValue(node.symbol, out string closedScalar) ||
            captures.ClosedScalarLocals.TryGetValue(node.symbol, out closedScalar)) return closedScalar;
        if (captures.MutableNullableStringLocals.Contains(node.symbol)) return PrimitiveValueStorage;
        if (captures.CallbackBooleanLocals.Contains(node.symbol)) return "i1";
        if (node.kind == NodeKind.Function && captures.ClosedScalarReturns.TryGetValue(node.symbol, out string closedReturn))
            return closedReturn;
        return get_type(node.type, compiler).kind switch
        {
            TypeKind.Number => "f64",
            TypeKind.Boolean => compatibilityBooleanParameters.Contains(node.symbol) ? "!tsnet.value" : "i1",
            TypeKind.String => generalStrings ? "!tsnet.value" : "!tsnet.string",
            TypeKind.Null => "!tsnet.null",
            TypeKind.Void or TypeKind.Any or TypeKind.Unknown or TypeKind.Array or TypeKind.Shape or TypeKind.RegExp or TypeKind.RecordUnion => "!tsnet.value",
            _ => throw Error(node, "Unsupported value type")
        };
    }
    string PlainClassType(MlirPlainClasses.Field[] fields, bool list = false) =>
        !list && captures.PlainClasses.LinkedClassLayouts.TryGetValue(fields, out int symbol)
            ? MlirPlainClasses.LinkedClassStorage(symbol)
            : (list ? "!tsnet.clr_record_list<" : "!tsnet.clr_record<") + PlainClassFields(fields) + ">";
    string PlainClassFields(MlirPlainClasses.Field[] fields) =>
        "{" +
        string.Join(", ", fields.Where(f => f.MethodSymbol == 0).OrderBy(f => f.Name)
            .SelectMany(PlainClassFieldDeclarations)) + "}";
    static bool Paired(string type) => type is "f64" or "i1" or "!tsnet.string";
    static string Abi(string type) => type switch {
        "f64" => "!tsnet.number", "i1" => "!tsnet.optional_boolean", "!tsnet.string" => "!tsnet.optional_string", _ => type
    };
    static string ScalarTag(string type) => type switch {
        "f64" or "!tsnet.number" => "number", "i1" or "!tsnet.optional_boolean" => "boolean",
        "!tsnet.string" or "!tsnet.optional_string" => "string", _ => throw new InvalidOperationException("Not a scalar representation")
    };
    string AbiType(Node node) => compiler.DotnetTypes.TryGetValue(node.symbol, out string type) ? type : Abi(StorageType(node));
    string ParameterType(Node node) =>
        captures.ProjectedCallbackArguments.Contains(node.symbol) ? StorageType(node) : AbiType(node);
    bool IsStringReceiver(Node node) =>
        captures.StringDefaultParameters.Contains(node.symbol) || captures.PlainClasses.RecordStringLocals.Contains(node.symbol) ||
        captures.ClosedScalarParameters.GetValueOrDefault(node.symbol) == "!tsnet.string" ||
        captures.ClosedScalarLocals.GetValueOrDefault(node.symbol) == "!tsnet.string" ||
        captures.RegexCallbackScalars.GetValueOrDefault(node.symbol) == "!tsnet.string" ||
        node.type != 0 && get_type(node.type, compiler).kind == TypeKind.String;
    int ReceiverSymbol(Node function) => function.fourth == 0 ? 0 : get_node(function.fourth, compiler).symbol;
    bool UsesArguments(Node function) => function.fourth != 0 && Text(get_node(function.fourth, compiler).name) == "arguments receiver";
    bool ReceiverParameter(Node function, Node parameter) => ReceiverSymbol(function) != 0 && parameter.symbol == ReceiverSymbol(function);
    IEnumerable<Node> SourceParameters(Node function) => Parameters(function).Where(p => !ReceiverParameter(function, p));
    bool Number0Adapter(Node function) => function.right == 0 && !UsesArguments(function) &&
        !SourceParameters(function).Any() && AbiType(function) == "!tsnet.number";
    enum ArgumentAbi { None, Number1, Value1, ValueNumber2, NumberPair }
    ArgumentAbi ArgumentAdapter(Node function)
    {
        if (function.right != 0 || UsesArguments(function)) return ArgumentAbi.None;
        var parameters = SourceParameters(function).ToArray();
        if (parameters.Any(p => p.left != 0 || p.right != 0 || p.third != 0)) return ArgumentAbi.None;
        if (parameters.Length == 1 && ParameterType(parameters[0]) == "!tsnet.number") return ArgumentAbi.Number1;
        if (parameters.Length == 1 && ParameterType(parameters[0]) == "!tsnet.value") return ArgumentAbi.Value1;
        if (parameters.Length == 2 && ParameterType(parameters[0]) == "!tsnet.value" &&
            ParameterType(parameters[1]) == "!tsnet.number" && AbiType(function) == "!tsnet.number") return ArgumentAbi.ValueNumber2;
        if (function.fourth == 0 && parameters.Length == 2 && ParameterType(parameters[0]) == "!tsnet.number" &&
            ParameterType(parameters[1]) == "!tsnet.number" && AbiType(function) == "!tsnet.number") return ArgumentAbi.NumberPair;
        return ArgumentAbi.None;
    }
    static string ArgumentAdapterName(ArgumentAbi abi) => abi switch {
        ArgumentAbi.Number1 => "number1", ArgumentAbi.Value1 => "value1", ArgumentAbi.ValueNumber2 => "value_number2",
        ArgumentAbi.NumberPair => "number_pair",
        _ => throw new InvalidOperationException("No argument adapter selected")
    };
    string LiteralBytes(int text)
    {
        StringBuilder escaped = new();
        for (int i = 0; i < text_size(text, compiler); i++) escaped.Append('\\').Append(text_byte(text, i, compiler).ToString("X2"));
        return escaped.ToString();
    }
    string FunctionName(Node function)
    {
        string name = new(Text(function.name).Select(c => char.IsAsciiLetterOrDigit(c) || c == '_' ? c : '_').ToArray());
        if (name.Length == 0 || char.IsDigit(name[0])) name = "function_" + name;
        return name + "_f" + function.symbol;
    }
    CompilationException Error(Node node, string message)
    {
        Token t = get_token(node.token, compiler);
        return new CompilationException($"MLIR backend ({t.line},{t.column}): {message}");
    }
    internal static void Compile(string path, Compiler compiler, string dump, string pipeline = MlirSession.DefaultPipeline,
        bool noDynamic = false, bool debug = false, Version assemblyVersion = null, string keyFile = null)
    {
        using MlirSession session = new();
        var bindings = new Dictionary<string, MlirExternalBinding>
        {
            ["__tsnet_typed_promise_resolve"] = new("Tsnet.Runtime", "", "TypedPromiseRuntime", "ResolveNumber"),
            ["__tsnet_typed_promise_then"] = new("Tsnet.Runtime", "", "TypedPromiseRuntime", "ThenNumber"),
            ["__tsnet_typed_promise_create"] = new("Tsnet.Runtime", "", "TypedPromiseRuntime", "CreateNumber"),
            ["__tsnet_typed_promise_all"] = new("Tsnet.Runtime", "", "TypedPromiseRuntime", "AllNumbers"),
            ["__tsnet_typed_promise_then_array"] = new("Tsnet.Runtime", "", "TypedPromiseRuntime", "ThenNumberArray"),
            ["__tsnet_typed_promise_then_discarded"] = new("Tsnet.Runtime", "", "TypedPromiseRuntime", "ThenNumberDiscarded"),
            ["__tsnet_typed_microtask_enqueue"] = new("Tsnet.Runtime", "", "TypedPromiseRuntime", "EnqueueMicrotask"),
            ["__tsnet_typed_timeout_enqueue"] = new("Tsnet.Runtime", "", "TypedPromiseRuntime", "EnqueueTimeout"),
            ["__tsnet_log"] = new("Tsnet.Runtime", "", "Js", "MlirWriteNumber"),
            ["__tsnet_clock_now"] = new("Tsnet.Runtime", "", "Js", "Now"),
            ["__tsnet_log_boolean"] = new("Tsnet.Runtime", "", "Js", "MlirWriteBoolean"),
            ["__tsnet_log_string"] = new("Tsnet.Runtime", "", "Js", "MlirWriteString"),
            ["__tsnet_log_optional_number"] = new("Tsnet.Runtime", "", "Js", "MlirWriteOptionalNumber"),
            ["__tsnet_log_optional_boolean"] = new("Tsnet.Runtime", "", "Js", "MlirWriteOptionalBoolean"),
            ["__tsnet_join_strings"] = new("System.Runtime", "System", "String", "Join"),
            ["__tsnet_console_number_text"] = new("Tsnet.Runtime", "", "Js", "MlirConsoleNumberText"),
            ["__tsnet_log_value"] = new("Tsnet.Runtime", "", "Js", "ConsoleLogValue"),
            ["__tsnet_check_initialized"] = new("Tsnet.Runtime", "", "Js", "CheckInitialized"),
            ["__tsnet_new_uint32_array"] = new("Tsnet.Runtime", "", "Js", "MlirNewUint32Array"),
            ["__tsnet_new_uint32_array_number"] = new("Tsnet.Runtime", "", "Js", "MlirNewUint32ArrayNumber"),
            ["__tsnet_uint32_array_length"] = new("Tsnet.Runtime", "", "Js", "MlirUint32ArrayLength"),
            ["__tsnet_read_uint32_array"] = new("Tsnet.Runtime", "", "Js", "MlirReadUint32Array"),
            ["__tsnet_read_uint32_array_at"] = new("Tsnet.Runtime", "", "Js", "MlirReadUint32ArrayAt"),
            ["__tsnet_write_uint32_array"] = new("Tsnet.Runtime", "", "Js", "MlirWriteUint32Array"),
            ["__tsnet_write_uint32_array_at"] = new("Tsnet.Runtime", "", "Js", "MlirWriteUint32ArrayAt"),
            ["__tsnet_new_numeric_array"] = new("Tsnet.Runtime", "", "TypedNumberArray", "Create"),
            ["__tsnet_missing_numeric_array"] = new("Tsnet.Runtime", "", "TypedNumberArray", "Missing"),
            ["__tsnet_numeric_array_is_missing"] = new("Tsnet.Runtime", "", "TypedNumberArray", "IsMissing"),
            ["__tsnet_numeric_array_length"] = new("Tsnet.Runtime", "", "TypedNumberArray", "Length"),
            ["__tsnet_read_numeric_array"] = new("Tsnet.Runtime", "", "TypedNumberArray", "Read"),
            ["__tsnet_read_numeric_bits"] = new("Tsnet.Runtime", "", "TypedNumberArray", "ReadBits"),
            ["__tsnet_read_numeric_bits_at"] = new("Tsnet.Runtime", "", "TypedNumberArray", "ReadBitsAt"),
            ["__tsnet_write_numeric_array"] = new("Tsnet.Runtime", "", "TypedNumberArray", "Write"),
            ["__tsnet_new_bit_array"] = new("Tsnet.Runtime", "", "TypedBitArray", "Create"),
            ["__tsnet_bit_array_length"] = new("Tsnet.Runtime", "", "TypedBitArray", "Length"),
            ["__tsnet_read_bit_array"] = new("Tsnet.Runtime", "", "TypedBitArray", "ReadBits"),
            ["__tsnet_read_bit_array_at"] = new("Tsnet.Runtime", "", "TypedBitArray", "ReadBitsAt"),
            ["__tsnet_write_bit_array"] = new("Tsnet.Runtime", "", "TypedBitArray", "WriteBits"),
            ["__tsnet_write_bit_array_at"] = new("Tsnet.Runtime", "", "TypedBitArray", "WriteBitsAt"),
            ["__tsnet_probe_dense_numeric_write"] = new("Tsnet.Runtime", "", "TypedNumberArray", "TryGetDenseWriteBuffer"),
            ["__tsnet_fill_numeric_array"] = new("Tsnet.Runtime", "", "TypedNumberArray", "Fill"),
            ["__tsnet_push_numeric_array"] = new("Tsnet.Runtime", "", "TypedNumberArray", "Push"),
            ["__tsnet_pop_numeric_array"] = new("Tsnet.Runtime", "", "TypedNumberArray", "Pop"),
            ["__tsnet_record_list_at_index"] = new("Tsnet.Runtime", "", "Js", "MlirRecordListAtIndex"),
            ["__tsnet_index_of_numeric_array"] = new("Tsnet.Runtime", "", "TypedNumberArray", "IndexOf"),
            ["__tsnet_copy_within_numeric_array"] = new("Tsnet.Runtime", "", "TypedNumberArray", "CopyWithin"),
            ["__tsnet_check_numeric_array_length"] = new("Tsnet.Runtime", "", "TypedNumberArray", "CheckPushLength"),
            ["__tsnet_debugger"] = new("Tsnet.Runtime", "", "Js", "DebugStatement"),
            ["__tsnet_box_number"] = new("Tsnet.Runtime", "", "Js", "MlirBoxNumber"),
            ["__tsnet_box_nullable"] = new("Tsnet.Runtime", "", "Js", "BoxNumber"),
            ["__tsnet_box_optional_boolean"] = new("Tsnet.Runtime", "", "Js", "BoxBoolean"),
            ["__tsnet_box_optional_string"] = new("Tsnet.Runtime", "", "Js", "MlirBoxNullableString"),
            ["__tsnet_require_string"] = new("Tsnet.Runtime", "", "Js", "MlirRequireString"),
            ["__tsnet_string_dispatch_length"] = new("Tsnet.Runtime", "", "Js", "MlirStringDispatchLength"),
            ["__tsnet_string_dispatch_character"] = new("Tsnet.Runtime", "", "Js", "MlirStringDispatchCharacter"),
            ["__tsnet_array"] = new("Tsnet.Runtime", "", "Js", "MlirArray"),
            ["__tsnet_numeric_array_literal"] = new("Tsnet.Runtime", "", "Js", "MlirNumericArrayLiteral"),
            ["__tsnet_require_field_receiver"] = new("Tsnet.Runtime", "", "Js", "RequireFieldReceiver"),
            ["__tsnet_require_property_receiver"] = new("Tsnet.Runtime", "", "Js", "RequirePropertyReceiver"),
            ["__tsnet_call_stored_closure"] = new("Tsnet.Runtime", "", "TypedNumberArray", "CallStoredClosure"),
            ["__tsnet_sum_stored_closures"] = new("Tsnet.Runtime", "", "TypedNumberArray", "SumStoredClosures"),
            ["__tsnet_append_literal_number"] = new("Tsnet.Runtime", "", "Js", "MlirAppendLiteralNumber"),
            ["__tsnet_object"] = new("Tsnet.Runtime", "", "Js", "MlirObject"),
            ["__tsnet_object_fields"] = new("Tsnet.Runtime", "", "Js", "MlirObjectFields"),
            ["__tsnet_initialize_object_field"] = new("Tsnet.Runtime", "", "Js", "MlirInitializeObjectField"),
            ["__tsnet_create_class"] = new("Tsnet.Runtime", "", "Js", "MlirCreateClass"),
            ["__tsnet_can_pack_push"] = new("Tsnet.Runtime", "", "Js", "CanGuardPrivateArrayPush"),
            ["__tsnet_guard_promise_then"] = new("Tsnet.Runtime", "", "Js", "GuardPromiseThen"),
            ["__tsnet_promise_then_guarded"] = new("Tsnet.Runtime", "", "Js", "PromiseThenGuarded"),
            ["__tsnet_frame_cache_const"] = new("Tsnet.Runtime", "", "Js", "MlirFrameCacheConst"),
            ["__tsnet_const_cache_miss"] = new("Tsnet.Runtime", "", "Js", "MlirConstCacheMiss"),
            ["__tsnet_probe_object_keys_length"] = new("Tsnet.Runtime", "", "Js", "MlirProbeObjectKeysLength"),
            ["__tsnet_frame_read_cached_const"] = new("Tsnet.Runtime", "", "Js", "MlirFrameReadCachedConst"),
            ["__tsnet_can_pack_class"] = new("Tsnet.Runtime", "", "Js", "CanPackKnownClassArray"),
            ["__tsnet_packed_loop_limit"] = new("Tsnet.Runtime", "", "Js", "LoopLimit"),
            ["__tsnet_fresh_function_field"] = new("Tsnet.Runtime", "", "Js", "CanInitializeFreshFunctionField"),
            ["__tsnet_create_class_fields"] = new("Tsnet.Runtime", "", "Js", "MlirCreateClassFields"),
            ["__tsnet_create_class_with_defaults"] = new("Tsnet.Runtime", "", "Js", "MlirCreateClassWithDefaults"),
            ["__tsnet_class_method"] = new("Tsnet.Runtime", "", "Js", "DefineClassMethod"),
            ["__tsnet_class_field"] = new("Tsnet.Runtime", "", "Js", "DefineClassField"),
            ["__tsnet_class_number_field"] = new("Tsnet.Runtime", "", "Js", "DefineClassNumberField"),
            ["__tsnet_initialize_class"] = new("Tsnet.Runtime", "", "Js", "InitializeClass"),
            ["__tsnet_super_base"] = new("Tsnet.Runtime", "", "Js", "SuperBase"),
            ["__tsnet_super_constructor"] = new("Tsnet.Runtime", "", "Js", "GetSuperConstructor"),
            ["__tsnet_super_call"] = new("Tsnet.Runtime", "", "Js", "SuperCall"),
            ["__tsnet_super_initializer"] = new("Tsnet.Runtime", "", "Js", "SuperInitializer"),
            ["__tsnet_object_home"] = new("Tsnet.Runtime", "", "Js", "MarkObjectHome"),
            ["__tsnet_name_function"] = new("Tsnet.Runtime", "", "Js", "NamePropertyFunction"),
            ["__tsnet_define_accessor"] = new("Tsnet.Runtime", "", "Js", "DefineAccessor"),
            ["__tsnet_private_member"] = new("Tsnet.Runtime", "", "Js", "MlirPrivateMember"),
            ["__tsnet_caught"] = new("Tsnet.Runtime", "", "Js", "MlirCaught"),
            ["__tsnet_rethrow"] = new("Tsnet.Runtime", "", "Js", "MlirRethrow"),
            ["__tsnet_iteration_start"] = new("Tsnet.Runtime", "", "Js", "BeginAsyncIteration"),
            ["__tsnet_iteration_next"] = new("Tsnet.Runtime", "", "Js", "NextAsyncIteration"),
            ["__tsnet_iteration_value"] = new("Tsnet.Runtime", "", "Js", "AsyncIterationValue"),
            ["__tsnet_iteration_close"] = new("Tsnet.Runtime", "", "Js", "CloseIterationState"),
            ["__tsnet_destructure_start"] = new("Tsnet.Runtime", "", "Js", "BeginDestructuring"),
            ["__tsnet_destructure_read"] = new("Tsnet.Runtime", "", "Js", "ReadDestructuring"),
            ["__tsnet_destructure_skip"] = new("Tsnet.Runtime", "", "Js", "SkipDestructuring"),
            ["__tsnet_destructure_rest"] = new("Tsnet.Runtime", "", "Js", "RestDestructuring"),
            ["__tsnet_destructure_close"] = new("Tsnet.Runtime", "", "Js", "CloseDestructuringState"),
            ["__tsnet_delete"] = new("Tsnet.Runtime", "", "Js", "DeleteProperty"),
            ["__tsnet_delete_super"] = new("Tsnet.Runtime", "", "Js", "DeleteSuperProperty"),
            ["__tsnet_async_function"] = new("Tsnet.Runtime", "", "Js", "AsyncFunction"),
            ["__tsnet_async_await"] = new("Tsnet.Runtime", "", "Js", "AsyncAwait"),
            ["__tsnet_async_await_continue"] = new("Tsnet.Runtime", "", "Js", "AsyncAwaitContinue"),
            ["__tsnet_async_resume"] = new("Tsnet.Runtime", "", "Js", "AsyncResumeRegion"),
            ["__tsnet_async_try"] = new("Tsnet.Runtime", "", "Js", "AsyncTry"),
            ["__tsnet_async_try_end"] = new("Tsnet.Runtime", "", "Js", "AsyncTryEnd"),
            ["__tsnet_async_iterator_try"] = new("Tsnet.Runtime", "", "Js", "AsyncIteratorTry"),
            ["__tsnet_async_iteration_close"] = new("Tsnet.Runtime", "", "Js", "CloseAsyncIteration"),
            ["__tsnet_async_destructure_close"] = new("Tsnet.Runtime", "", "Js", "CloseDestructuring"),
            ["__tsnet_for_await_next"] = new("Tsnet.Runtime", "", "Js", "ForAwaitNext"),
            ["__tsnet_for_await_accept"] = new("Tsnet.Runtime", "", "Js", "ForAwaitAccept"),
            ["__tsnet_for_await_needs_close"] = new("Tsnet.Runtime", "", "Js", "ForAwaitNeedsClose"),
            ["__tsnet_for_await_close"] = new("Tsnet.Runtime", "", "Js", "ForAwaitClose"),
            ["__tsnet_require_iterator_result"] = new("Tsnet.Runtime", "", "Js", "RequireIteratorResult"),
            ["__tsnet_generator_function"] = new("Tsnet.Runtime", "", "Js", "GeneratorFunction"),
            ["__tsnet_async_generator_function"] = new("Tsnet.Runtime", "", "Js", "AsyncGeneratorFunction"),
            ["__tsnet_generator_create"] = new("Tsnet.Runtime", "", "Js", "MlirGeneratorCreate"),
            ["__tsnet_generator_yield"] = new("Tsnet.Runtime", "", "Js", "YieldGenerator"),
            ["__tsnet_generator_delegate"] = new("Tsnet.Runtime", "", "Js", "MlirGeneratorDelegate"),
            ["__tsnet_using_stack"] = new("Tsnet.Runtime", "", "Js", "MlirUsingStack"),
            ["__tsnet_using_add"] = new("Tsnet.Runtime", "", "Js", "MlirUsingAdd"),
            ["__tsnet_using_error"] = new("Tsnet.Runtime", "", "Js", "MlirUsingError"),
            ["__tsnet_using_dispose"] = new("Tsnet.Runtime", "", "Js", "MlirUsingDispose"),
            ["__tsnet_define_private"] = new("Tsnet.Runtime", "", "Js", "DefinePrivateMember"),
            ["__tsnet_initialize_private"] = new("Tsnet.Runtime", "", "Js", "InitializePrivateMember"),
            ["__tsnet_private_get"] = new("Tsnet.Runtime", "", "Js", "PrivateGet"),
            ["__tsnet_private_set"] = new("Tsnet.Runtime", "", "Js", "PrivateSet"),
            ["__tsnet_private_has"] = new("Tsnet.Runtime", "", "Js", "PrivateHas"),
            ["__tsnet_define_auto"] = new("Tsnet.Runtime", "", "Js", "DefineAutoAccessor"),
            ["__tsnet_initialize_auto"] = new("Tsnet.Runtime", "", "Js", "InitializeAutoAccessor"),
            ["__tsnet_assign_auto"] = new("Tsnet.Runtime", "", "Js", "AssignAutoAccessorBacking"),
            ["__tsnet_initialize_enum"] = new("Tsnet.Runtime", "", "Js", "InitializeEnum"),
            ["__tsnet_seal_namespace"] = new("Tsnet.Runtime", "", "Js", "SealModuleNamespace"),
            ["__tsnet_define_own"] = new("Tsnet.Runtime", "", "Js", "MlirDefineOwn"),
            ["__tsnet_property_key"] = new("Tsnet.Runtime", "", "Js", "PropertyKey"),
            ["__tsnet_object_spread"] = new("Tsnet.Runtime", "", "Js", "ObjectSpread"),
            ["__tsnet_literal_prototype"] = new("Tsnet.Runtime", "", "Js", "SetLiteralPrototype"),
            ["__tsnet_builtin"] = new("Tsnet.Runtime", "", "Js", "BuiltinNamespace"),
            ["__tsnet_builtin_by_id"] = new("Tsnet.Runtime", "", "Js", "BuiltinNamespaceById"),
            ["__tsnet_error_constructor"] = new("Tsnet.Runtime", "", "Js", "GetErrorConstructor"),
            ["__tsnet_function_arguments"] = new("Tsnet.Runtime", "", "Js", "CallFunctionArguments"),
            ["__tsnet_call_arguments_new"] = new("Tsnet.Runtime", "", "Js", "MlirCallArguments"),
            ["__tsnet_call_arguments_store"] = new("Tsnet.Runtime", "", "Js", "MlirStoreCallArgument"),
            ["__tsnet_function_packed_arguments"] = new("Tsnet.Runtime", "", "Js", "MlirCallFunctionArguments"),
            ["__tsnet_method_packed_arguments"] = new("Tsnet.Runtime", "", "Js", "MlirCallMethodArguments"),
            ["__tsnet_construct_packed_arguments"] = new("Tsnet.Runtime", "", "Js", "MlirConstructArguments"),
            ["__tsnet_log_packed_arguments"] = new("Tsnet.Runtime", "", "Js", "MlirLogArguments"),
            ["__tsnet_function0"] = new("Tsnet.Runtime", "", "Js", "CallFunction0"),
            ["__tsnet_fixed_number_function"] = new("Tsnet.Runtime", "", "Js", "MlirFixedNumberFunction"),
            ["__tsnet_try_sum_pure_array"] = new("Tsnet.Runtime", "", "Js", "MlirTrySumPureArray"),
            ["__tsnet_try_sum_class_string_lengths"] = new("Tsnet.Runtime", "", "Js", "TrySumClassStringLengths"),
            ["__tsnet_try_write_class_strings"] = new("Tsnet.Runtime", "", "Js", "TryWriteReplayableClassStrings"),
            ["__tsnet_class_array_storage"] = new("Tsnet.Runtime", "", "Js", "TryClassArrayStorage"),
            ["__tsnet_guard_push_string_args"] = new("Tsnet.Runtime", "", "Js", "GuardArrayPushStringArguments"),
            ["__tsnet_has_class_array_storage"] = new("Tsnet.Runtime", "", "Js", "HasClassArrayStorage"),
            ["__tsnet_class_array_length"] = new("Tsnet.Runtime", "", "Js", "ClassArrayLength"),
            ["__tsnet_check_class_row"] = new("Tsnet.Runtime", "", "Js", "MlirCheckClassRow"),
            ["__tsnet_class_projection_method"] = new("Tsnet.Runtime", "", "Js", "MlirClassProjectionMethod"),
            ["__tsnet_check_numeric_class_method"] = new("Tsnet.Runtime", "", "Js", "MlirCheckNumericClassMethodRow"),
            ["__tsnet_sum_numeric_class_method"] = new("Tsnet.Runtime", "", "Js", "MlirSumNumericClassMethod"),
            ["__tsnet_sum_class_string_slots"] = new("Tsnet.Runtime", "", "Js", "MlirSumClassStringSlots"),
            ["__tsnet_write_class_literal_string_array"] = new("Tsnet.Runtime", "", "Js", "MlirWriteClassLiteralStringArray"),
            ["__tsnet_project_class_number"] = new("Tsnet.Runtime", "", "Js", "MlirProjectClassNumber"),
            ["__tsnet_project_class_string"] = new("Tsnet.Runtime", "", "Js", "MlirProjectClassString"),
            ["__tsnet_project_class_boolean"] = new("Tsnet.Runtime", "", "Js", "MlirProjectClassBoolean"),
            ["__tsnet_guard_array_append"] = new("Tsnet.Runtime", "", "Js", "GuardPrivateArrayPush"),
            ["__tsnet_array_append_guarded"] = new("Tsnet.Runtime", "", "Js", "ArrayPushGuarded"),
            ["__tsnet_function_number0"] = new("Tsnet.Runtime", "", "Js", "MlirInvokeNumber0"),
            ["__tsnet_method_number0"] = new("Tsnet.Runtime", "", "Js", "MlirInvokeMethodNumber0"),
            ["__tsnet_function1"] = new("Tsnet.Runtime", "", "Js", "CallFunctionArgument"),
            ["__tsnet_function_number1"] = new("Tsnet.Runtime", "", "Js", "MlirCallFunctionNumber1"),
            ["__tsnet_method_number1"] = new("Tsnet.Runtime", "", "Js", "MlirCallMethodNumber1"),
            ["__tsnet_method_number_result1"] = new("Tsnet.Runtime", "", "Js", "MlirInvokeMethodNumber1"),
            ["__tsnet_method_argument_number"] = new("Tsnet.Runtime", "", "Js", "MlirInvokeMethodArgumentNumber"),
            ["__tsnet_construct0"] = new("Tsnet.Runtime", "", "Js", "Construct0"),
            ["__tsnet_construct_argument"] = new("Tsnet.Runtime", "", "Js", "ConstructArgument"),
            ["__tsnet_class_string_argument"] = new("Tsnet.Runtime", "", "Js", "MlirClassStringArgument"),
            ["__tsnet_construct_scalar_fields"] = new("Tsnet.Runtime", "", "Js", "MlirConstructScalarFields"),
            ["__tsnet_construct_with_defaults"] = new("Tsnet.Runtime", "", "Js", "MlirConstructClassWithDefaults"),
            ["__tsnet_construct_number1"] = new("Tsnet.Runtime", "", "Js", "ConstructNumberArgument"),
            ["__tsnet_construct_numeric_array0"] = new("Tsnet.Runtime", "", "Js", "MlirConstructNumericArray0"),
            ["__tsnet_construct_numeric_array1"] = new("Tsnet.Runtime", "", "Js", "MlirConstructNumericArray1"),
            ["__tsnet_construct_arguments"] = new("Tsnet.Runtime", "", "Js", "ConstructArguments"),
            ["__tsnet_instanceof"] = new("Tsnet.Runtime", "", "Js", "InstanceOf"),
            ["__tsnet_log_arguments"] = new("Tsnet.Runtime", "", "Js", "LogArguments"),
            ["__tsnet_array_append"] = new("Tsnet.Runtime", "", "Js", "ArrayAppend"),
            ["__tsnet_array_hole"] = new("Tsnet.Runtime", "", "Js", "ArrayHole"),
            ["__tsnet_array_spread"] = new("Tsnet.Runtime", "", "Js", "ArraySpread"),
            ["__tsnet_index_get"] = new("Tsnet.Runtime", "", "Js", "IndexGet"),
            ["__tsnet_index_get_number_key"] = new("Tsnet.Runtime", "", "Js", "IndexGetNumberKey"),
            ["__tsnet_index_get_number"] = new("Tsnet.Runtime", "", "Js", "IndexGetNumber"),
            ["__tsnet_increment_number_index"] = new("Tsnet.Runtime", "", "Js", "IncrementNumberIndex"),
            ["__tsnet_try_move_number_index"] = new("Tsnet.Runtime", "", "Js", "TryMoveNumberIndex"),
            ["__tsnet_probe_byte_read_buffer"] = new("Tsnet.Runtime", "", "Js", "MlirProbeByteReadBuffer"),
            ["__tsnet_has_byte_read_buffer"] = new("Tsnet.Runtime", "", "Js", "MlirHasByteReadBuffer"),
            ["__tsnet_read_byte_number"] = new("Tsnet.Runtime", "", "Js", "MlirReadByteNumber"),
            ["__tsnet_byte_window_position"] = new("Tsnet.Runtime", "", "Js", "MlirByteWindowPosition"),
            ["__tsnet_typed_byte_window_position"] = new("Tsnet.Runtime", "", "Js", "MlirTypedByteWindowPosition"),
            ["__tsnet_read_byte_at"] = new("Tsnet.Runtime", "", "Js", "MlirReadByteAt"),
            ["__tsnet_read_typed_byte_at"] = new("Tsnet.Runtime", "", "Js", "MlirReadTypedByteAtUnchecked"),
            ["__tsnet_probe_int32_write_buffer"] = new("Tsnet.Runtime", "", "Js", "MlirProbeInt32WriteBuffer"),
            ["__tsnet_write_int32_buffer"] = new("Tsnet.Runtime", "", "Js", "MlirWriteInt32Buffer"),
            ["__tsnet_probe_packed_number_write"] = new("Tsnet.Runtime", "", "Js", "MlirProbePackedNumberWrite"),
            ["__tsnet_has_packed_number_buffer"] = new("Tsnet.Runtime", "", "Js", "MlirHasPackedNumberBuffer"),
            ["__tsnet_canonical_number"] = new("Tsnet.Runtime", "", "Js", "CanonicalNumber"),
            ["__tsnet_try_forward_byte_copy"] = new("Tsnet.Runtime", "", "Js", "MlirTryForwardByteCopy"),
            ["__tsnet_try_frame_forward_byte_copy"] = new("Tsnet.Runtime", "", "Js", "MlirTryFrameForwardByteCopy"),
            ["__tsnet_byte_prefix"] = new("Tsnet.Runtime", "", "Js", "MlirBytePrefix"),
            ["__tsnet_typed_byte_prefix"] = new("Tsnet.Runtime", "", "Js", "MlirTypedBytePrefix"),
            ["__tsnet_frame_byte_prefix"] = new("Tsnet.Runtime", "", "Js", "MlirFrameBytePrefix"),
            ["__tsnet_index_get_number_value"] = new("Tsnet.Runtime", "", "Js", "IndexGetNumberValue"),
            ["__tsnet_property_get_number"] = new("Tsnet.Runtime", "", "Js", "GetNumber"),
            ["__tsnet_record_field"] = new("Tsnet.Runtime", "", "Js", "MlirGetRecordField"),
            ["__tsnet_index_set"] = new("Tsnet.Runtime", "", "Js", "IndexSet"),
            ["__tsnet_index_set_number"] = new("Tsnet.Runtime", "", "Js", "IndexSetNumberValue"),
            ["__tsnet_index_set_number_key"] = new("Tsnet.Runtime", "", "Js", "IndexSetNumberKeyValue"),
            ["__tsnet_checked_number"] = new("Tsnet.Runtime", "", "Js", "MlirCheckedNumber"),
            ["__tsnet_checked_boolean"] = new("Tsnet.Runtime", "", "Js", "MlirCheckedBoolean"),
            ["__tsnet_checked_string"] = new("Tsnet.Runtime", "", "Js", "MlirCheckedNullableString"),
            ["__tsnet_assert_string"] = new("Tsnet.Runtime", "", "Js", "MlirAssertString"),
            ["__tsnet_call_arguments"] = new("Tsnet.Runtime", "", "Js", "CallMethodArguments"),
            ["__tsnet_call0"] = new("Tsnet.Runtime", "", "Js", "CallMethod0"),
            ["__tsnet_call_argument"] = new("Tsnet.Runtime", "", "Js", "CallMethodArgument"),
            ["__tsnet_regexp_match_view"] = new("Tsnet.Runtime", "", "Js", "MlirRegExpMatchView"),
            ["__tsnet_regexp_capture"] = new("Tsnet.Runtime", "", "Js", "MlirRegExpCapture"),
            ["__tsnet_regexp_capture_length"] = new("Tsnet.Runtime", "", "Js", "MlirRegExpCaptureLength"),
            ["__tsnet_regexp_match_index"] = new("Tsnet.Runtime", "", "Js", "MlirRegExpMatchIndex"),
            ["__tsnet_call_value_number"] = new("Tsnet.Runtime", "", "Js", "MlirInvokeValueNumber"),
            ["__tsnet_call_number_pair"] = new("Tsnet.Runtime", "", "Js", "MlirInvokeNumberPair"),
            ["__tsnet_in"] = new("Tsnet.Runtime", "", "Js", "In"),
            ["__tsnet_box_boolean"] = new("Tsnet.Runtime", "", "Js", "MlirBoxBoolean"),
            ["__tsnet_box_string"] = new("Tsnet.Runtime", "", "Js", "MlirBoxString"),
            ["__tsnet_undefined"] = new("Tsnet.Runtime", "", "Js", "GetUndefined"),
            ["__tsnet_null"] = new("Tsnet.Runtime", "", "Js", "MlirNull"),
            ["__tsnet_typeof"] = new("Tsnet.Runtime", "", "Js", "TypeOf"),
            ["__tsnet_truthy"] = new("Tsnet.Runtime", "", "Js", "Truthy"),
            ["__tsnet_nullish"] = new("Tsnet.Runtime", "", "Js", "IsNullish"),
            ["__tsnet_is_undefined"] = new("Tsnet.Runtime", "", "Js", "IsUndefined"),
            ["__tsnet_call_rest"] = new("Tsnet.Runtime", "", "Js", "CallRest"),
            ["__tsnet_function_argument"] = new("Tsnet.Runtime", "", "Js", "MlirArgument"),
            ["__tsnet_function_rest"] = new("Tsnet.Runtime", "", "Js", "MlirRest"),
            ["__tsnet_raw_arguments"] = new("Tsnet.Runtime", "", "Js", "MlirRawArguments"),
            ["__tsnet_arguments_receiver"] = new("Tsnet.Runtime", "", "Js", "MlirArgumentsReceiver"),
            ["__tsnet_resolve_this"] = new("Tsnet.Runtime", "", "Js", "ResolveThis"),
            ["__tsnet_new_target"] = new("Tsnet.Runtime", "", "Js", "NewTarget"),
            ["__tsnet_enable_new_target"] = new("Tsnet.Runtime", "", "Js", "EnableNewTarget"),
            ["__tsnet_arguments"] = new("Tsnet.Runtime", "", "Js", "Arguments"),
            ["__tsnet_frame_create_slots"] = new("Tsnet.Runtime", "", "Js", "MlirFrameCreateSlots"),
            ["__tsnet_frame_root"] = new("Tsnet.Runtime", "", "Js", "MlirFrameRoot"),
            ["__tsnet_frame_clone"] = new("Tsnet.Runtime", "", "Js", "MlirFrameClone"),
            ["__tsnet_frame_declare_slot"] = new("Tsnet.Runtime", "", "Js", "MlirFrameDeclareSlot"),
            ["__tsnet_frame_read_slot"] = new("Tsnet.Runtime", "", "Js", "MlirFrameReadValueSlot"),
            ["__tsnet_frame_write_slot"] = new("Tsnet.Runtime", "", "Js", "MlirFrameWriteValueSlot"),
            ["__tsnet_frame_declare_number_slot"] = new("Tsnet.Runtime", "", "Js", "MlirFrameDeclareNumberSlot"),
            ["__tsnet_frame_read_number_slot"] = new("Tsnet.Runtime", "", "Js", "MlirFrameReadTypedNumberSlot"),
            ["__tsnet_frame_probe_read_number"] = new("Tsnet.Runtime", "", "Js", "MlirFrameProbeReadNumber"),
            ["__tsnet_frame_write_number_slot"] = new("Tsnet.Runtime", "", "Js", "MlirFrameWriteTypedNumberSlot"),
            ["__tsnet_frame_probe_number"] = new("Tsnet.Runtime", "", "Js", "MlirFrameProbeNumber"),
            ["__tsnet_collection_guard"] = new("Tsnet.Runtime", "", "Js", "IsCollectionForEach"),
            ["__tsnet_collection_is_set"] = new("Tsnet.Runtime", "", "Js", "IsSetCollection"),
            ["__tsnet_collection_length"] = new("Tsnet.Runtime", "", "Js", "NumberCollectionLength"),
            ["__tsnet_collection_view"] = new("Tsnet.Runtime", "", "Js", "GetCollectionNumberView"),
            ["__tsnet_collection_view_block"] = new("Tsnet.Runtime", "", "Js", "MlirCollectionViewBlock"),
            ["__tsnet_collection_block_length"] = new("Tsnet.Runtime", "", "Js", "MlirCollectionBlockLength"),
            ["__tsnet_collection_foreach_from"] = new("Tsnet.Runtime", "", "Js", "CollectionForEachFrom"),
            ["__tsnet_collection_number_pair"] = new("Tsnet.Runtime", "", "Js", "CallCollectionNumberPair"),
            ["__tsnet_collection_method_guard"] = new("Tsnet.Runtime", "", "Js", "GuardCollectionNumberMethod"),
            ["__tsnet_reserve_map_numbers"] = new("Tsnet.Runtime", "", "Js", "ReserveEmptyMapNumbers"),
            ["__tsnet_map_set"] = new("Tsnet.Runtime", "", "Js", "CollectionSetNumbers"),
            ["__tsnet_map_get"] = new("Tsnet.Runtime", "", "Js", "CollectionGetNumber"),
            ["__tsnet_collection_has"] = new("Tsnet.Runtime", "", "Js", "CollectionHasNumber"),
            ["__tsnet_collection_delete"] = new("Tsnet.Runtime", "", "Js", "CollectionDeleteNumber"),
            ["__tsnet_map_set_raw"] = new("Tsnet.Runtime", "", "Js", "CollectionSetRawNumbers"),
            ["__tsnet_map_get_raw"] = new("Tsnet.Runtime", "", "Js", "CollectionGetNumberKey"),
            ["__tsnet_collection_has_raw"] = new("Tsnet.Runtime", "", "Js", "CollectionHasNumberKey"),
            ["__tsnet_collection_delete_raw"] = new("Tsnet.Runtime", "", "Js", "CollectionDeleteNumberKey"),
            ["__tsnet_add"] = new("Tsnet.Runtime", "", "Js", "Add"),
            ["__tsnet_numeric_binary"] = new("Tsnet.Runtime", "", "Js", "NumericBinary"),
            ["__tsnet_equal"] = new("Tsnet.Runtime", "", "Js", "Equal"),
            ["__tsnet_loose_equal"] = new("Tsnet.Runtime", "", "Js", "LooseEqual"),
            ["__tsnet_relational"] = new("Tsnet.Runtime", "", "Js", "Relational"),
            ["__tsnet_number"] = new("Tsnet.Runtime", "", "Js", "Number"),
            ["__tsnet_numeric_value"] = new("Tsnet.Runtime", "", "Js", "NumericValue"),
            ["__tsnet_numeric_step"] = new("Tsnet.Runtime", "", "Js", "NumericStep"),
            ["__tsnet_negate"] = new("Tsnet.Runtime", "", "Js", "NumericNegate"),
            ["__tsnet_bitnot"] = new("Tsnet.Runtime", "", "Js", "NumericBitNot"),
            ["__tsnet_text"] = new("Tsnet.Runtime", "", "Js", "Text"),
            ["__tsnet_template_text"] = new("Tsnet.Runtime", "", "Js", "MlirTemplateText"),
            ["__tsnet_concat"] = new("System.Runtime", "System", "String", "Concat"),
            ["__tsnet_int32"] = new("Tsnet.Runtime", "", "Js", "ToInt32"),
            ["__tsnet_remainder"] = new("Tsnet.Runtime", "", "Js", "Remainder"),
            ["__tsnet_power"] = new("Tsnet.Runtime", "", "Js", "Power"),
            ["__tsnet_math_min"] = new("System.Runtime", "System", "Math", "Min"),
            ["__tsnet_math_max"] = new("System.Runtime", "System", "Math", "Max"),
            ["__tsnet_math_ceil"] = new("System.Runtime", "System", "Math", "Ceiling"),
            ["__tsnet_math_floor"] = new("System.Runtime", "System", "Math", "Floor"),
            ["__tsnet_math_log"] = new("System.Runtime", "System", "Math", "Log"),
            ["__tsnet_double_is_nan"] = new("System.Runtime", "System", "Double", "IsNaN"),
            ["__tsnet_double_is_finite"] = new("System.Runtime", "System", "Double", "IsFinite"),
            ["__tsnet_double_is_integer"] = new("System.Runtime", "System", "Double", "IsInteger"),
            ["__tsnet_number_text"] = new("Tsnet.Runtime", "", "Js", "MlirNumberText"),
            ["__tsnet_parse_number"] = new("Tsnet.Runtime", "", "Js", "MlirParseNumber"),
            ["__tsnet_boolean_text"] = new("Tsnet.Runtime", "", "Js", "MlirBooleanText")
        };
        BindNumericCollections(bindings);
        BindStringArrays(bindings);
        BindNumberStringArrays(bindings);
        BindPrimitiveValues(bindings);
        BindStringOrByteViews(bindings);
        BindTypedStringMethods(bindings);
        BindTypedRegExp(bindings);
        BindOwnedArrayHelpers(bindings);
        BindTextDecoderHelpers(bindings);
        BindCodeUnitHelpers(bindings);
        BindTypedDateHelpers(bindings);
        BindTextEncoderHelper(bindings);
        BindTypedErrors(bindings);
        BindTupleMapHelpers(bindings);
        bindings.Add("__tsnet_join_numeric_array", new("Tsnet.Runtime", "", "TypedNumberArray", "Join"));
        bindings.Add("__tsnet_uint8_literal", new("System.Runtime", "System", "Convert", "FromHexString"));
        bindings.Add("__tsnet_uint8_read", new("Tsnet.Runtime", "", "Js", "MlirReadByteNumber"));
        bindings.Add("__tsnet_uint8_read_int", new("Tsnet.Runtime", "", "Js", "MlirReadByteOrZero"));
        bindings.Add("__tsnet_uint8_read_index", new("Tsnet.Runtime", "", "Js", "MlirReadByteNumberAtLong"));
        bindings.Add("__tsnet_uint8_read_int_index", new("Tsnet.Runtime", "", "Js", "MlirReadByteOrZeroAtLong"));
        string assemblyName = Path.GetFileNameWithoutExtension(path);
        bindings.Add("__tsnet_clr_div64_un", MlirExternalBinding.UInt32Division);
        bindings.Add("__tsnet_clr_rem64_un", MlirExternalBinding.UInt32Remainder);
        bindings.Add("__tsnet_clr_div64", MlirExternalBinding.Int32Division);
        bindings.Add("__tsnet_clr_rem64", MlirExternalBinding.Int32Remainder);
        bindings.Add("__tsnet_clr_div_un", MlirExternalBinding.UInt32Division);
        bindings.Add("__tsnet_clr_rem_un", MlirExternalBinding.UInt32Remainder);
        bindings.Add("__tsnet_clr_div", MlirExternalBinding.Int32Division);
        bindings.Add("__tsnet_clr_rem", MlirExternalBinding.Int32Remainder);
        (string Source, byte[] Assembly) CompileCandidate(bool typed, bool general = false, string reason = null,
            IReadOnlyDictionary<int, int> patterns = null, List<MlirFunctionVariants.ClassMethodVariant> candidates = null,
            IReadOnlyDictionary<int, int> redirects = null)
        {
            var frontend = new MlirFrontend(compiler, generalStrings: general, noDynamic: typed,
                recordListPatterns: patterns, classVariants: candidates);
            CheckMethodVariants(frontend.captures);
            string lowered;
            try { lowered = frontend.Lower(assemblyName); }
            catch (MlirTypedRejectionException) when (typed && patterns == null)
            {
                using var routing = MlirCallbackOptionsLowering.TryCreate(compiler, frontend.captures);
                if (routing == null) throw;
                var normalized = new MlirFrontend(compiler, noDynamic: true);
                if (!routing.PreservesCalls(normalized.captures)) throw;
                CheckMethodVariants(normalized.captures);
                lowered = normalized.Lower(assemblyName);
                frontend = normalized;
            }
            if (reason != null)
                lowered = "// General string storage fallback: " + reason.Replace('\r', ' ').Replace('\n', ' ') + "\n" + lowered;
            string candidatePipeline = typed && pipeline == MlirSession.DefaultPipeline
                ? MlirSession.TypedDefaultPipeline : pipeline;
            foreach ((string name, MlirExternalBinding binding) in frontend.clrBindings) bindings[name] = binding;
            return (lowered, session.CompileAssembly(lowered, assemblyName, bindings, frontend.clrExports,
                pipeline: candidatePipeline, allowUnregisteredDialects: compiler.DotnetGenerics.Count != 0 || compiler.DotnetClasses.Length != 0,
                entryFunction: "__tsnet_body", useRuntimeEntry: !typed, noDynamic: typed, debug: debug, importedTypes: compiler.DotnetClasses,
                constants: frontend.clrConstants, assemblyVersion: assemblyVersion, keyFile: keyFile,
                assemblyAttributes: compiler.DotnetAssemblyAttributes));

            void CheckMethodVariants(MlirCapturePlan plan)
            {
                if (redirects != null && redirects.Any(entry => !plan.PlainClasses.ClassMethodCalls.Contains(entry.Key) ||
                    plan.PlainClasses.Calls.GetValueOrDefault(entry.Key) != entry.Value))
                    throw new MlirTypedRejectionException("Dynamic code is disabled. A specialized call needs a proven class method.");
            }
        }

        (string Source, byte[] Assembly) CompileTyped(List<MlirFunctionVariants.ClassMethodVariant> candidates = null,
            IReadOnlyDictionary<int, int> redirects = null)
        {
            try { return CompileCandidate(typed: true, candidates: candidates, redirects: redirects); }
            catch (MlirTypedRejectionException)
            {
                using var patterns = RecordListPatternLowering.TryCreate(compiler);
                if (patterns == null) throw;
                return CompileCandidate(typed: true, patterns: patterns.Indexes, redirects: redirects);
            }
        }

        (string Source, byte[] Assembly) CompileWithVariants()
        {
            var candidates = new List<MlirFunctionVariants.ClassMethodVariant>();
            try { return CompileTyped(candidates); }
            catch (Exception error) when (error is MlirTypedRejectionException ||
                error is MlirStringRepresentationException && candidates.Count != 0)
            {
                using (var methods = MlirFunctionVariants.TryCreateClassMethods(compiler, candidates))
                    if (methods != null)
                        try { return CompileTyped(redirects: methods.RedirectedMethodCalls); }
                        catch (Exception rejected) when (rejected is MlirTypedRejectionException or MlirStringRepresentationException) { }
                if (error is not MlirTypedRejectionException) throw;
                using var variants = MlirFunctionVariants.TryCreateGuarded(compiler);
                if (variants == null) throw;
                return CompileTyped();
            }
        }

        string source;
        byte[] assembly;
        try { (source, assembly) = CompileWithVariants(); }
        catch (Exception error) when (!noDynamic && error is MlirTypedRejectionException or MlirStringRepresentationException)
        {
            bindings["__tsnet_log"] = new("Tsnet.Runtime", "", "Js", "ConsoleLogNumber");
            bindings["__tsnet_log_boolean"] = new("Tsnet.Runtime", "", "Js", "ConsoleLogBoolean");
            bindings["__tsnet_log_string"] = new("Tsnet.Runtime", "", "Js", "ConsoleLogString");
            try { (source, assembly) = CompileCandidate(typed: false); }
            catch (MlirStringRepresentationException general)
            {
                (source, assembly) = CompileCandidate(typed: false, general: true, reason: general.Message);
            }
        }
        catch (MlirStringRepresentationException error)
        {
            throw new CompilationException("Dynamic code is disabled. " + error.Message);
        }
        // No output is replaced until lowering, native verification, all passes
        // and metadata emission have succeeded.
        if (dump != null) File.WriteAllText(dump, source);
        string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try { File.WriteAllBytes(temporary, assembly); File.Move(temporary, path, overwrite: true); }
        finally { if (File.Exists(temporary)) File.Delete(temporary); }
    }

    readonly record struct Value(string Name, string Type, string Defined = null, bool Missing = false,
        StringOrNaN Addition = null, string Int32Source = null, bool Int32Unsigned = false,
        double? NumberConstant = null, bool ExplicitInt = false, bool NullableString = false, bool ClrArray = false)
    {
        public bool ClrReference => ClrArray || MlirClrType.ImportIndex(Type) > 0;
    }
    // Primitive '+' with an optional string has exactly two result domains:
    // concatenation when a string operand is present, otherwise numeric NaN.
    // Capture operand SSA values once; each consumer chooses a projection.
    sealed record StringOrNaN(Value Left, Value Right, Value IsString, Node Source);
    sealed partial class Body(MlirFrontend owner, Node? function)
    {
        readonly Dictionary<int, Node> slots = [];
        readonly HashSet<int> parameterSymbols = [];
        readonly HashSet<int> hoistedVars = [];
        readonly HashSet<int> frameSlots = [];
        readonly Dictionary<int, Value> packedValues = [];
        readonly Dictionary<int, Value> cachedConsts = [];
        readonly Dictionary<int, Value> stableCaptureValues = [];
        readonly Dictionary<int, (Value Environment, Value Missing)> knownClosures = [];
        readonly Dictionary<int, (Value Column, Value Index, string Element)> packedReads = [];
        Value environment;
        string environmentSlot;
        HashSet<int> initialized = [];
        readonly Dictionary<int, (string Break, string Continue)> loops = [];
        readonly HashSet<int> breakEdges = [];
        sealed class ProtectedScope(IEnumerable<int> targets)
        {
            internal readonly HashSet<(int Target, bool Continue)> OutsideTargets =
                [.. targets.SelectMany(t => new[] { (t, false), (t, true) })];
            internal readonly Dictionary<int, (int Target, bool Continue)> Exits = [];
            internal bool Returns;
            internal string JumpSlot;
        }
        ProtectedScope protectedScope;
        Value? caughtValue;
        readonly Dictionary<(int Target, bool Continue), int> exitCodes = [];
        readonly record struct Completion(Value Code, Value Payload);
        int nextValue, nextBlock;
        bool terminated;
        string returnLabel;
        string sourceLocation = "";
        Compiler C => owner.Source;
        Node N(int id) => get_node(id, C);
        int FunctionId => function is {} fn ? get_symbol(fn.symbol, C).function : 0;
        bool Captured(int symbol) => owner.captures.Captured.Contains(symbol);
        Node Binding(int symbol) => slots.TryGetValue(symbol, out var node) ? node : owner.captures.Bindings[symbol].Storage;
        Value Environment() => environmentSlot == null ? environment : Instruction($"memref.load {environmentSlot}[%zero_index] : memref<1x!tsnet.value>", "!tsnet.value");
        bool EnterScope(int scope, Value? parent = null, Value? parameterFrame = null)
        {
            if (!owner.captures.Enabled || !owner.captures.Scopes.TryGetValue(scope, out var bindings)) return false;
            environment = Call("__tsnet_frame_create_slots", "!tsnet.value", parent ?? Environment(), Integer(owner.captures.ScopeCellCounts[scope])); environmentSlot = null;
            foreach (var descriptor in bindings.Values)
            {
                var binding = descriptor.Storage;
                bool initialized = descriptor.IsVar;
                if (owner.numericCells.Contains(binding.symbol)) {
                    var number = initialized && parameterFrame != null && parameterSymbols.Contains(binding.symbol)
                        ? Call("__tsnet_frame_read_number_slot", "!tsnet.number", parameterFrame.Value, Integer(binding.symbol), Integer(owner.captures.CellSlots[binding.symbol]))
                        : Pack(Convert(Undefined(), "f64", binding));
                    Effect("__tsnet_frame_declare_number_slot", environment, Integer(binding.symbol), Integer(owner.captures.CellSlots[binding.symbol]), number, Boolean(initialized), Boolean(binding.constant));
                    continue;
                }
                var value = initialized && parameterFrame != null && parameterSymbols.Contains(binding.symbol)
                    ? Call("__tsnet_frame_read_slot", "!tsnet.value", parameterFrame.Value, Integer(binding.symbol), Integer(owner.captures.CellSlots[binding.symbol])) : Undefined();
                Effect("__tsnet_frame_declare_slot", environment, Integer(binding.symbol), Integer(owner.captures.CellSlots[binding.symbol]), value, Boolean(initialized), Boolean(binding.constant));
            }
            return true;
        }
        CompilationException Error(Node node, string text) => owner.Error(node, text);
        MlirTypedRejectionException RejectTyped(Node node, string reason) =>
            new(Error(node, "Dynamic code is disabled. " + reason).Message);
        readonly struct SourceScope(Body body, string previous) : IDisposable
        {
            public void Dispose() => body.sourceLocation = previous;
        }
        SourceScope AtSource(Node node)
        {
            var scope = new SourceScope(this, sourceLocation);
            if (node.token != 0)
            {
                var token = get_token(node.token, C);
                if (token.file != 0 && token.line > 0 && token.line <= 0xfeefed)
                    sourceLocation = $" loc(\"{owner.LiteralBytes(token.file)}\":{token.line}:{Math.Clamp(token.column, 1, 65533)})";
            }
            return scope;
        }
        void Line(string text) => owner.module.Append("    ").AppendLine(text);
        void Operation(string text) => Line(text + sourceLocation);
        string Label() => "bb" + nextBlock++;
        void Mark(string label) { owner.module.Append("  ^").Append(label).AppendLine(":"); terminated = false; }
        void Jump(string target) { Line("cf.br ^" + target); terminated = true; }
        Value Instruction(string code, string type)
        {
            string name = "%v" + nextValue++; Operation(name + " = " + code); return new(name, type);
        }
        Value Constant(double value) => Instruction($"arith.constant 0x{BitConverter.DoubleToUInt64Bits(value):X16} : f64", "f64")
            with { NumberConstant = value };
        Value Boolean(bool value) => Instruction("arith.constant " + (value ? "true" : "false"), "i1");
        Value Integer(int value) => Instruction($"arith.constant {value} : i32", "i32");
        Value Text(string value) => Instruction($"\"tsnet.string_constant\"() {{value = \"{value}\"}} : () -> !tsnet.string", "!tsnet.string");
        Value Call(string helper, string result, params Value[] arguments)
        {
            for (int i = 0; i < arguments.Length; i++)
                if (arguments[i].Addition is {} addition) arguments[i] = Convert(arguments[i], "!tsnet.value", addition.Source);
            return Instruction($"func.call @{helper}({string.Join(", ", arguments.Select(v => v.Name))}) : ({string.Join(", ", arguments.Select(v => v.Type))}) -> {result}", result);
        }
        Value Concat(Value left, Value right, Node node)
        {
            left = StringValue(left, node); right = StringValue(right, node);
            return Call("__tsnet_concat", "!tsnet.string", left, right);
        }
        Value ProveString(Value payload, Value flag) => Instruction(
            $"\"tsnet.proven_string\"({payload.Name}, {flag.Name}) : (!tsnet.string, i1) -> !tsnet.string", "!tsnet.string");
        void Effect(string helper, params Value[] arguments)
        {
            for (int i = 0; i < arguments.Length; i++)
                if (arguments[i].Addition is {} addition) arguments[i] = Convert(arguments[i], "!tsnet.value", addition.Source);
            Operation($"func.call @{helper}({string.Join(", ", arguments.Select(v => v.Name))}) : ({string.Join(", ", arguments.Select(v => v.Type))}) -> ()");
        }
        Value CallFunctionBody(Node target, Value[] arguments, bool discardResult = false)
        {
            string name = owner.FunctionName(target);
            if (!owner.voidBodies.Contains(target.symbol))
                return Call(name, owner.AbiType(target), arguments);
            Effect(name, arguments);
            return discardResult ? new("", "void") : Undefined();
        }
        readonly record struct Reference(Value Receiver, Value Key, bool Numeric, bool Private = false);
        Reference PropertyReference(Node node, Value? capturedReceiver = null, bool deferLengthCheck = false)
        {
            var receiver = capturedReceiver ?? Expression(node.left);
            if (MlirClrType.PointerElement(receiver.Type) != null)
            {
                if (node.kind == NodeKind.Index)
                    receiver = OffsetPointer(receiver, Expression(node.right), node, subtract: false);
                else if (node.kind != NodeKind.Property || owner.Text(node.name) != "value")
                    throw Error(node, "Expected a CLR pointer dereference");
                return new(receiver, default, false);
            }
            if (MlirClrType.ReferenceElement(receiver.Type) != null)
            {
                if (node.kind != NodeKind.Property || owner.Text(node.name) != "value")
                    throw Error(node, "A CLR reference exposes only its value");
                return new(receiver, default, false);
            }
            if (IsTypedArray(receiver.Type) || IsClrVector(receiver.Type)) return TypedArrayReference(receiver, node, deferLengthCheck);
            if (receiver.Type == StringOrByteViewStorage && node.kind == NodeKind.Property &&
                node.fourth == 0 && owner.Text(node.name) == "length") return new(receiver, default, false);
            receiver = Convert(receiver, "!tsnet.value", node);
            if (node.fourth != 0)
            {
                if (node.kind != NodeKind.Property || node.third == 0) throw Error(node, "Unsupported private property reference");
                var marker = N(node.third);
                if (marker.kind != NodeKind.Undefined || owner.Op(marker) != "private storage type" || marker.left != 0 || marker.right != 0 || marker.third != 0 || marker.fourth != 0 || marker.children != 0)
                    throw Error(node, "Unsupported private storage marker");
                return new(receiver, Convert(Expression(node.fourth), "!tsnet.value", node), false, true);
            }
            var key = node.kind == NodeKind.Property ?
                Instruction($"\"tsnet.string_constant\"() {{value = \"{owner.LiteralBytes(node.name)}\"}} : () -> !tsnet.string", "!tsnet.string") : Expression(node.right);
            // Keep the raw key value frozen, not its property-key coercion.
            // Compound get/set may coerce an object key twice, with intervening
            // source effects. Numeric keys are immutable primitive values.
            return key.Type == "f64" ? new(receiver, Pack(key), true)
                : key.Type == "!tsnet.string" && key.Defined == null && key.Addition == null ? new(receiver, key, false)
                : new(receiver, Convert(key, "!tsnet.value", node), false);
        }
        Value KeyValue(Reference reference) => reference.Numeric ? Call("__tsnet_box_nullable", "!tsnet.value", reference.Key)
            : reference.Key.Type == "!tsnet.string" ? Call("__tsnet_box_string", "!tsnet.value", reference.Key) : reference.Key;
        Value ProducerResult(Value value, Node node)
        {
            string type = owner.StorageType(node);
            // Library signatures do not prove a runtime string: Date.toJSON,
            // for example, legitimately returns null. Retain the raw value;
            // Convert requests general storage if a typed string slot needs it.
            if (type == "!tsnet.string") return value;
            return Paired(type) ? Unpack(Call("__tsnet_checked_" + ScalarTag(type), Abi(type), value)) : value;
        }
        Value Assertion(Node node) => Assertion(node, Expression(node.left));
        Value Assertion(Node node, Value value)
        {
            if (owner.Op(node) == "non-null assertion" && IsReference(value))
                return value;
            // Assertions use the source target type, even if the surrounding
            // module uses general string storage. An inferred generic result
            // is different: it must retain the representation fallback below.
            var kind = get_type(node.type, C).kind;
            if (owner.NoDynamic && value.Type == StringArrayStorage && MlirCapturePlan.StringArrayAssertion(node, C) &&
                owner.captures.IsTypedStringArrayExpression(node.left, C, requirePresent: true)) return value;
            if (owner.NoDynamic && owner.Op(node) == "as" && kind is TypeKind.Any or TypeKind.Unknown &&
                Paired(value.Type) && value.Addition == null) return value;
            string type = kind switch {
                TypeKind.Number => "f64", TypeKind.Boolean => "i1", TypeKind.String => "!tsnet.string", _ => null
            };
            if (type == null) return Convert(value, "!tsnet.value", node);
            if (value.Type == type && value.Addition == null) return value;
            if (type == "!tsnet.string")
                return Call("__tsnet_assert_string", "!tsnet.value", Convert(value, "!tsnet.value", node));
            var check = Call("__tsnet_checked_" + ScalarTag(type), Abi(type), Convert(value, "!tsnet.value", node));
            return Unpack(check);
        }
        Value PropertyRead(Reference reference, Node node)
        {
            if (MlirClrType.PointerElement(reference.Receiver.Type) is string target)
                return ReadElement(Call(owner.PointerSymbol(reference.Receiver.Type, PointerOperation.Read),
                    MlirClrType.ElementStorage(target), reference.Receiver));
            if (MlirClrType.ReferenceElement(reference.Receiver.Type) is string element)
            {
                Value item = Instruction($"memref.load {reference.Receiver.Name}[%zero_index] : {reference.Receiver.Type}", element);
                return ReadElement(item);
            }
            if (IsClrVector(reference.Receiver.Type)) return ReadVector(reference, node);
            if (IsTypedArray(reference.Receiver.Type)) return TypedArrayRead(reference, node);
            if (reference.Receiver.Type == StringOrByteViewStorage)
                return Call("__tsnet_text_or_bytes_length", "f64", reference.Receiver);
            string storage = owner.StorageType(node);
            if (!reference.Private && storage == "f64")
            {
                if (reference.Numeric) return Unpack(Call("__tsnet_index_get_number", "!tsnet.number", reference.Receiver, reference.Key));
                if (reference.Key.Type == "!tsnet.string" && node.kind == NodeKind.Property) {
                    if (get_type(N(node.left).type, C) is { kind: TypeKind.Shape, name: 0 })
                        return Unpack(Instruction($"\"tsnet.record_number_read\"({reference.Receiver.Name}, {reference.Key.Name}) " +
                            ": (!tsnet.value, !tsnet.string) -> !tsnet.number", "!tsnet.number"));
                    return Unpack(Call("__tsnet_property_get_number", "!tsnet.number", reference.Receiver, reference.Key));
                }
                return Unpack(Call("__tsnet_index_get_number_value", "!tsnet.number", reference.Receiver, KeyValue(reference)));
            }
            if (!reference.Private && node.kind == NodeKind.Property && reference.Key.Type == "!tsnet.string" &&
                get_type(node.type, C).kind == TypeKind.String && RecordFieldHint(node) is >= 0 and var slot)
                return ProducerResult(Call("__tsnet_record_field", "!tsnet.value", reference.Receiver, reference.Key, Integer(slot)), node);
            var value = ReferenceTarget(reference);
            // A dynamic property can hold a non-Boolean despite its annotation.
            // Keep the value until it reaches a storage or conversion boundary.
            return !owner.NoDynamic && storage == "i1" ? value : ProducerResult(value, node);
        }
        int RecordFieldHint(Node node)
        {
            var shape = get_type(node.receiver_type_hint != 0 ? node.receiver_type_hint : N(node.left).type, C);
            if (shape is not { kind: TypeKind.Shape, name: 0, fields: > 0 }) return -1;
            Span<int> names = stackalloc int[4];
            int count = 0, slot = -1;
            for (int field = shape.fields; field != 0; ) {
                var member = get_field(field, C);
                if (count == names.Length || member.name == 0 || member.optional || names[..count].Contains(member.name))
                    return -1;
                names[count] = member.name;
                if (member.name == node.name) slot = count;
                count++;
                field = member.next;
            }
            return slot;
        }
        Value ReferenceTarget(Reference reference)
            => reference.Private ? Call("__tsnet_private_get", "!tsnet.value", reference.Receiver, KeyValue(reference))
                : reference.Numeric ? Call("__tsnet_index_get_number_key", "!tsnet.value", reference.Receiver, reference.Key)
                : Call("__tsnet_index_get", "!tsnet.value", reference.Receiver, KeyValue(reference));
        (Value Value, Value Receiver) CallableTarget(int id)
        {
            var node = N(id);
            if (node.kind == NodeKind.Assert)
            {
                var target = CallableTarget(node.left);
                return (Convert(Assertion(node, target.Value), "!tsnet.value", node), target.Receiver);
            }
            if (node.kind == NodeKind.OptionalChain) return OptionalChain(node);
            if (node.kind is NodeKind.Property or NodeKind.Index || BuiltinMember(node.kind) != null)
            {
                var reference = BuiltinMember(node.kind) != null ? BuiltinReference(node) : PropertyReference(node);
                if (owner.NoDynamic && reference.Receiver.Type != "!tsnet.value")
                    throw RejectTyped(node, "This callable reference needs the compatibility path");
                return (ReferenceTarget(reference), reference.Receiver);
            }
            return (Convert(Expression(id), "!tsnet.value", node), Undefined());
        }
        (Value Value, Value Receiver) OptionalChain(Node node, bool delete = false)
        {
            delete |= node.constant;
            if (node.left != 0 && owner.captures.AbsentOptionReads.Contains(node.left) &&
                node.children != 0 && N(node.children).constant)
            {
                var absentValue = delete ? Convert(Boolean(true), "!tsnet.value", node) : Undefined();
                return (absentValue, Undefined());
            }
            var current = CallableTarget(node.left);
            string missing = Label(), done = Label();
            bool guarded = false;
            for (int id = node.children; id != 0; id = N(id).next)
            {
                var step = N(id); bool final = step.next == 0;
                if (delete && final && step.kind == NodeKind.ChainProperty && step.left != 0) throw Error(step, "Cannot delete a private member");
                if (step.constant)
                {
                    var nullish = Call("__tsnet_nullish", "i1", current.Value); string present = Label();
                    Line($"cf.cond_br {nullish.Name}, ^{missing}, ^{present}"); Mark(present); guarded = true;
                }
                if (step.kind is NodeKind.ChainProperty or NodeKind.ChainIndex)
                {
                    var receiver = current.Value;
                    var key = step.kind == NodeKind.ChainIndex ? Convert(Expression(step.right), "!tsnet.value", step)
                        : step.left != 0 ? Convert(Expression(step.left), "!tsnet.value", step) : Convert(Literal(step.name), "!tsnet.value", step);
                    var reference = new Reference(receiver, key, false, step.left != 0);
                    current = (delete && final ? Convert(Call("__tsnet_delete", "i1", receiver, key), "!tsnet.value", node) : ReferenceTarget(reference), receiver);
                }
                else if (step.kind == NodeKind.ChainCall)
                {
                    var value = RuntimeInvoke(current.Value, current.Receiver, step.children);
                    current = (delete && final ? Convert(Boolean(true), "!tsnet.value", node) : value, Undefined());
                }
                else throw Error(step, "Unsupported optional chain step");
            }
            if (!guarded) return current;
            Line($"cf.br ^{done}({current.Value.Name}, {current.Receiver.Name} : !tsnet.value, !tsnet.value)");
            Mark(missing);
            var missingValue = delete ? Convert(Boolean(true), "!tsnet.value", node) : Undefined(); var receiverValue = Undefined();
            Line($"cf.br ^{done}({missingValue.Name}, {receiverValue.Name} : !tsnet.value, !tsnet.value)");
            string result = "%v" + nextValue++, receiverResult = "%v" + nextValue++;
            owner.module.AppendLine($"  ^{done}({result}: !tsnet.value, {receiverResult}: !tsnet.value):"); terminated = false;
            return (new(result, "!tsnet.value"), new(receiverResult, "!tsnet.value"));
        }
        Value Delete(Node node)
        {
            var target = N(node.left);
            while (target.kind == NodeKind.Assert) target = N(target.left);
            if (target.kind == NodeKind.OptionalChain) return ProducerResult(OptionalChain(target, delete: true).Value, node);
            if (target.kind is NodeKind.Property or NodeKind.Index)
            {
                if (target.fourth != 0) throw Error(node, "Cannot delete a private member");
                if (node.constant)
                {
                    var key = target.kind == NodeKind.Index ? Convert(Expression(target.right), "!tsnet.value", target) : Convert(Literal(target.name), "!tsnet.value", target);
                    return Call("__tsnet_delete_super", "i1", key);
                }
                var reference = PropertyReference(target);
                return Call("__tsnet_delete", "i1", reference.Receiver, KeyValue(reference));
            }
            Expression(node.left); return Boolean(true);
        }
        Value BuiltinNamespace(string name)
        {
            int id = CompilerFunctions.BuiltinNamespaceId(name);
            return id >= 0
                ? Call("__tsnet_builtin_by_id", "!tsnet.value", Integer(id))
                : Call("__tsnet_builtin", "!tsnet.value", Text(name));
        }
        Value Builtin(Node node)
        {
            string name = owner.Op(node);
            if (name == "__globalReference")
                return Call("__tsnet_builtin", "!tsnet.value", Text(name));
            // CPS saves resource helper callees before awaiting their arguments.
            // These six runtime functions have the ordinary callable ABI; other
            // compiler helpers still require their own lowering contracts.
            if (name is "__usingStack" or "__usingAdd" or "__usingAddAsync" or "__usingError" or "__usingDispose" or "__usingDisposeAsync")
                return Call("__tsnet_builtin", "!tsnet.value", Text(name));
            // Module helpers also expose the ordinary callable ABI. Their
            // registry and record values remain opaque to generated code.
            if (name is "__moduleRegistry" or "__moduleCreate" or "__moduleDepend" or "__moduleAlias" or "__moduleRun" or "__moduleImport" or "__importMeta")
                return Call("__tsnet_builtin", "!tsnet.value", Text(name));
            if (name is "__decoratorPlan" or "__decoratorStore" or "__decoratorMember" or "__decoratorApply" or
                "__decoratorRun" or "__decoratorInit" or "__decoratorAfter" or "__decoratorDone" or
                "__legacyParam" or "__legacyClass" or "__legacyMember")
                return Call("__tsnet_builtin", "!tsnet.value", Text(name));
            if (name is "__templateObject" or "__templateText")
                return Call("__tsnet_builtin", "!tsnet.value", Text(name));
            if (name is not ("Object" or "Array" or "Number" or "Boolean" or "String" or
                "Math" or "JSON" or "Reflect" or "Date" or "RegExp" or "Map" or "Set" or "WeakMap" or "WeakSet" or "Symbol" or "BigInt" or
                "Promise" or "DisposableStack" or "AsyncDisposableStack" or "queueMicrotask" or "setTimeout" or "setInterval" or "clearTimeout" or "clearInterval" or
                "ArrayBuffer" or "DataView" or "Int8Array" or "Uint8Array" or "Uint8ClampedArray" or
                "Int16Array" or "Uint16Array" or "Int32Array" or "Uint32Array" or "Float16Array" or "Float32Array" or "Float64Array" or "BigInt64Array" or "BigUint64Array" or
                "Proxy" or "Function" or "globalThis" or "Iterator" or "FinalizationRegistry" or "WeakRef" or "Intl" or "escape" or "unescape" or
                "Atomics" or "SharedArrayBuffer" or "AbortController" or "AbortSignal" or "Event" or "CustomEvent" or "EventTarget" or
                "fetch" or "FormData" or "Request" or "Response" or "Headers" or "crypto" or "Crypto" or "CryptoKey" or "SubtleCrypto" or "DOMException" or
                "File" or "Blob" or "URL" or "URLSearchParams" or "TextEncoder" or "TextDecoder" or
                "ReadableStream" or "ReadableStreamDefaultReader" or "ReadableStreamDefaultController" or "ReadableStreamBYOBReader" or
                "ReadableStreamBYOBRequest" or "ReadableByteStreamController" or "CountQueuingStrategy" or "ByteLengthQueuingStrategy" or
                "WritableStream" or "WritableStreamDefaultWriter" or "WritableStreamDefaultController" or "TransformStream" or "TransformStreamDefaultController" or
                "TextEncoderStream" or "TextDecoderStream" or "CompressionStream" or "DecompressionStream" or
                "console" or "performance" or "parseInt" or "parseFloat" or "isNaN" or "isFinite" or
                "encodeURI" or "encodeURIComponent" or "decodeURI" or "decodeURIComponent" or "atob" or "btoa" or "structuredClone"))
                throw Error(node, "Unsupported builtin namespace " + name);
            return BuiltinNamespace(name);
        }
        static (string Owner, string Member)? BuiltinMember(NodeKind kind) => kind switch
        {
            NodeKind.ObjectKeysFunction => ("Object", "keys"),
            NodeKind.ObjectValuesFunction => ("Object", "values"),
            NodeKind.ObjectEntriesFunction => ("Object", "entries"),
            NodeKind.NumberIsNaN or NodeKind.NumberIsNaNFunction => ("Number", "isNaN"),
            NodeKind.NumberIsFinite or NodeKind.NumberIsFiniteFunction => ("Number", "isFinite"),
            NodeKind.NumberIsInteger or NodeKind.NumberIsIntegerFunction => ("Number", "isInteger"),
            NodeKind.NumberIsSafeInteger or NodeKind.NumberIsSafeIntegerFunction => ("Number", "isSafeInteger"),
            _ => null
        };
        Reference BuiltinReference(Node node)
        {
            var member = BuiltinMember(node.kind) ?? throw Error(node, "Not a builtin member");
            var receiver = BuiltinNamespace(member.Owner);
            return new(receiver, Convert(Text(member.Member), "!tsnet.value", node), false);
        }
        Value RuntimeMethodCall(Reference reference, int arguments, Node node)
        {
            var target = ReferenceTarget(reference);
            return InvokeResult(target, reference.Receiver, arguments, node);
        }
        Value InvokeKnownClosure(Node node, int symbol, (Value Environment, Value Missing) known)
        {
            return Merge(known.Missing, () => {
                var target = Convert(Expression(node.left), "!tsnet.value", node);
                return InvokeResult(target, null, node.children, node);
            }, () => {
                // A successful check includes an initialized immutable const.
                // The ordinary target read is needed only on the miss path.
                var argument = Expression(node.children);
                if (argument.Type != "f64" || argument.Addition != null)
                    return ProducerResult(Call("__tsnet_function1", "!tsnet.value", cachedConsts[symbol],
                        Convert(argument, "!tsnet.value", N(node.children))), node);
                var closure = owner.numericClosureTargets[symbol];
                return Unpack(Call(owner.FunctionName(closure), "!tsnet.number", known.Environment, Pack(argument)));
            }, node);
        }
        Value InvokeResult(Value target, Value? receiver, int arguments, Node node)
        {
            if (arguments == 0 && owner.StorageType(node) == "f64")
                return Unpack(receiver is {} bound ? Call("__tsnet_method_number0", "!tsnet.number", target, bound)
                    : Call("__tsnet_function_number0", "!tsnet.number", target));
            if (owner.StorageType(node) == "f64" && arguments != 0 && N(arguments).kind != NodeKind.Spread) {
                int second = N(arguments).next;
                if (second != 0 && N(second).next == 0 && N(second).kind != NodeKind.Spread && owner.StorageType(N(second)) == "f64") {
                    var first = Expression(arguments);
                    bool firstIsNumber = first.Type == "f64" && first.Addition == null;
                    var firstValue = firstIsNumber ? Pack(first) : Convert(first, "!tsnet.value", N(arguments));
                    var secondValue = Expression(second);
                    if (secondValue.Type == "f64" && secondValue.Addition == null)
                        return Unpack(Call(firstIsNumber ? "__tsnet_call_number_pair" : "__tsnet_call_value_number",
                            "!tsnet.number", target, receiver ?? Undefined(), firstValue, Pack(secondValue), Boolean(receiver != null)));
                    // Preserve the original value and call protocol if lowering
                    // did not establish the numeric ABI. Never reevaluate args.
                    var boxedFirst = firstIsNumber ? Call("__tsnet_box_nullable", "!tsnet.value", firstValue) : firstValue;
                    var boxedSecond = Convert(secondValue, "!tsnet.value", N(second));
                    var packed = Call("__tsnet_call_arguments_new", "!tsnet.value", Integer(2));
                    Effect("__tsnet_call_arguments_store", packed, Integer(0), boxedFirst);
                    Effect("__tsnet_call_arguments_store", packed, Integer(1), boxedSecond);
                    return ProducerResult(receiver is {} pairReceiver
                        ? Call("__tsnet_method_packed_arguments", "!tsnet.value", target, pairReceiver, packed)
                        : Call("__tsnet_function_packed_arguments", "!tsnet.value", target, packed), node);
                }
            }
            var result = RuntimeInvoke(target, receiver, arguments, owner.StorageType(node) == "f64");
            return result.Type == "f64" ? result : ProducerResult(result, node);
        }
        bool SingleArgument(int arguments) => arguments != 0 && N(arguments).next == 0 && N(arguments).kind != NodeKind.Spread;
        Value SingleArgumentValue(int argument) => Convert(Expression(argument), "!tsnet.value", N(argument));
        Value RuntimeInvoke(Value target, Value? receiver, int arguments, bool numberResult = false)
        {
            if (arguments == 0)
                return receiver is {} methodReceiver ? Call("__tsnet_call0", "!tsnet.value", target, methodReceiver)
                    : Call("__tsnet_function0", "!tsnet.value", target);
            if (SingleArgument(arguments))
            {
                var argument = Expression(arguments);
                if (argument.Type == "f64" && argument.Addition == null)
                {
                    if (numberResult) {
                        var packedNumber = Pack(argument);
                        return Unpack(receiver is {} bound
                            ? Call("__tsnet_method_number_result1", "!tsnet.number", target, bound, packedNumber)
                            : Instruction($"\"tsnet.invoke_number1\"({target.Name}, {packedNumber.Name}) : " +
                                "(!tsnet.value, !tsnet.number) -> !tsnet.number", "!tsnet.number"));
                    }
                    return receiver is {} numericReceiver
                        ? Call("__tsnet_method_number1", "!tsnet.value", target, numericReceiver, Pack(argument))
                        : Call("__tsnet_function_number1", "!tsnet.value", target, Pack(argument));
                }
                var value = Convert(argument, "!tsnet.value", N(arguments));
                if (numberResult && receiver is {} numberReceiver)
                    return Unpack(Call("__tsnet_method_argument_number", "!tsnet.number", target, numberReceiver, value));
                return receiver is {} singleReceiver ? Call("__tsnet_call_argument", "!tsnet.value", target, singleReceiver, value)
                    : Call("__tsnet_function1", "!tsnet.value", target, value);
            }
            var list = CallArguments(arguments);
            return receiver is {} boundReceiver ? Call(list.Packed ? "__tsnet_method_packed_arguments" : "__tsnet_call_arguments", "!tsnet.value", target, boundReceiver, list.Value)
                : Call(list.Packed ? "__tsnet_function_packed_arguments" : "__tsnet_function_arguments", "!tsnet.value", target, list.Value);
        }
        Value RuntimeConstruct(Value target, int arguments, bool numericArray)
        {
            if (arguments == 0) return Call(numericArray ? "__tsnet_construct_numeric_array0" : "__tsnet_construct0", "!tsnet.value", target);
            if (SingleArgument(arguments)) {
                var value = Expression(arguments);
                if (numericArray && value.Type == "f64" && value.Addition == null)
                    return Call("__tsnet_construct_numeric_array1", "!tsnet.value", target, Pack(value));
                return value.Type == "f64" ? Call("__tsnet_construct_number1", "!tsnet.value", target, Pack(value))
                    : Call("__tsnet_construct_argument", "!tsnet.value", target, Convert(value, "!tsnet.value", N(arguments)));
            }
            var list = CallArguments(arguments);
            return Call(list.Packed ? "__tsnet_construct_packed_arguments" : "__tsnet_construct_arguments", "!tsnet.value", target, list.Value);
        }
        Value ObjectLiteral(Node node)
        {
            bool moduleNamespace = owner.Op(node) == "module namespace";
            bool spreadSnapshot = owner.Op(node) == "await spread snapshot";
            bool NamespaceMarker(int id, string op, bool constant = false)
            {
                if (id == 0) return false;
                var marker = N(id);
                return marker.kind == NodeKind.Undefined && owner.Op(marker) == op && marker.constant == constant && marker.name == 0 && marker.symbol == 0 &&
                    marker.left == 0 && marker.right == 0 && marker.third == 0 && marker.fourth == 0 && marker.children == 0 && marker.next == 0;
            }
            if (node.left != 0 || node.third != 0 || (moduleNamespace
                ? node.constant || node.symbol != 0 || node.right != 0 || !NamespaceMarker(node.fourth, "module namespace")
                : !spreadSnapshot && owner.Op(node) != "{" || node.fourth != 0 || node.right != 0 && (N(node.right).kind != NodeKind.Undefined || owner.Op(N(node.right)) != "object literal type")))
                throw Error(node, "Unsupported object, enum or namespace form");
            if (spreadSnapshot)
            {
                if (node.constant || node.name != 0 || node.symbol != 0 || node.right != 0 || node.children == 0)
                    throw Error(node, "Unsupported async spread snapshot");
                var spread = N(node.children);
                if (spread.kind != NodeKind.Spread || owner.Op(spread) != "await spread snapshot" || spread.left == 0 ||
                    spread.name != 0 || spread.symbol != 0 || spread.constant || spread.right != 0 || spread.third != 0 ||
                    spread.fourth != 0 || spread.children != 0 || spread.next != 0)
                    throw Error(node, "Unsupported async spread snapshot");
            }
            if (node.constant)
            {
                if (node.children == 0) throw Error(node, "Missing enum initializer marker");
                var spread = N(node.children);
                if (spread.kind != NodeKind.Spread || spread.next != 0 || spread.left == 0 ||
                    spread.right != 0 || spread.third != 0 || spread.fourth != 0 || spread.children != 0 ||
                    spread.constant)
                    throw Error(node, "Unsupported enum initializer marker");
                var missing = N(spread.left);
                if (missing.kind != NodeKind.Undefined || owner.Op(missing) != "undefined" ||
                    missing.left != 0 || missing.right != 0 || missing.third != 0 || missing.fourth != 0 || missing.children != 0)
                    throw Error(node, "Unsupported enum initializer marker");
            }
            var literalFields = new List<int>();
            bool fixedFields = !moduleNamespace && !spreadSnapshot && !node.constant;
            var fieldNames = new HashSet<string>(StringComparer.Ordinal);
            for (int id = node.children; fixedFields && id != 0; id = N(id).next) {
                var property = N(id);
                fixedFields = property.kind == NodeKind.Property && property.left != 0 && property.children == 0 &&
                    property.right == 0 && property.third == 0 && property.fourth == 0 &&
                    owner.Text(property.name) != "__proto__" && fieldNames.Add(owner.LiteralBytes(property.name));
                literalFields.Add(property.name);
                if (literalFields.Count > 4) fixedFields = false;
            }
            fixedFields &= literalFields.Count != 0;
            Value result;
            if (fixedFields) {
                var keys = new Value[4];
                for (int i = 0; i < keys.Length; i++) keys[i] = i < literalFields.Count ? Literal(literalFields[i]) : Text("");
                result = Call("__tsnet_object_fields", "!tsnet.value", Integer(literalFields.Count), keys[0], keys[1], keys[2], keys[3]);
            } else result = Call("__tsnet_object", "!tsnet.value");
            int fieldIndex = 0;
            for (int id = node.children; id != 0; id = N(id).next)
            {
                var property = N(id);
                if (property.kind == NodeKind.Spread)
                {
                    if (moduleNamespace && (id != node.children || property.next != 0 || property.constant || property.symbol != 0 || property.right != 0 || property.third != 0 ||
                        property.fourth != 0 || property.children != 0 || !NamespaceMarker(property.left, "undefined")))
                        throw Error(property, "Unsupported empty module namespace");
                    Effect("__tsnet_object_spread", result, Convert(Expression(property.left), "!tsnet.value", property));
                    continue;
                }
                if (property.kind != NodeKind.Property || property.children != 0 || property.left == 0)
                    throw Error(property, "Unsupported object property form");
                bool prototype = property.fourth != 0 && N(property.fourth).kind == NodeKind.Undefined && owner.Op(N(property.fourth)) == "prototype setter";
                bool home = property.fourth != 0 && N(property.fourth).kind == NodeKind.Null && owner.Op(N(property.fourth)) == "object method home";
                if (property.fourth != 0 && !prototype && !home || prototype && property.right != 0)
                    throw Error(property, "Unsupported object property marker");
                if (moduleNamespace && (property.symbol != 0 || property.right != 0 || property.fourth != 0 || property.constant || !NamespaceMarker(property.third, "getter", true)))
                    throw Error(property, "Unsupported module namespace getter");
                int mode = moduleNamespace ? 1 : AccessorMode(property);
                if (prototype && mode != 0) throw Error(property, "Prototype setter cannot be an accessor");
                // Computed literal keys are coerced before the initializer,
                // unlike the reference used by a plain assignment expression.
                var key = property.right != 0
                    ? Call("__tsnet_property_key", "!tsnet.string", Convert(Expression(property.right), "!tsnet.value", property))
                    : Instruction($"\"tsnet.string_constant\"() {{value = \"{owner.LiteralBytes(property.name)}\"}} : () -> !tsnet.string", "!tsnet.string");
                var value = Convert(Expression(property.left), "!tsnet.value", property);
                if (home) value = Call("__tsnet_object_home", "!tsnet.value", value, result);
                if (property.constant) value = Call("__tsnet_name_function", "!tsnet.value", value, key);
                if (prototype) Effect("__tsnet_literal_prototype", result, value);
                else if (mode != 0) Effect("__tsnet_define_accessor", result, key, value, Integer(mode));
                else if (fixedFields) Effect("__tsnet_initialize_object_field", result, Integer(fieldIndex++), key, value);
                else Effect("__tsnet_define_own", result, key, value);
            }
            if (node.constant) Effect("__tsnet_initialize_enum", result);
            if (moduleNamespace) Effect("__tsnet_seal_namespace", result);
            return result;
        }
        int AccessorMode(Node node)
        {
            if (node.third == 0) return 0;
            var marker = N(node.third);
            if (marker.kind != NodeKind.Undefined || owner.Op(marker) != "accessor") throw Error(node, "Unsupported accessor marker");
            return marker.constant ? 1 : 2;
        }
        Value Literal(int text) => Instruction($"\"tsnet.string_constant\"() {{value = \"{owner.LiteralBytes(text)}\"}} : () -> !tsnet.string", "!tsnet.string");
        int NumberMarker(int id, int maximum, Node ownerNode)
        {
            if (id == 0) throw Error(ownerNode, "Missing private member mode");
            var marker = N(id);
            if (marker.kind != NodeKind.Number || marker.left != 0 || marker.right != 0 || marker.third != 0 || marker.fourth != 0 || marker.children != 0)
                throw Error(ownerNode, "Unsupported private member mode");
            double value = number(get_token(marker.token, C).text, C);
            if (value < 0 || value > maximum || value != Math.Truncate(value)) throw Error(ownerNode, "Invalid private member mode");
            return (int)value;
        }
        int RegionId(int text, Node node)
        {
            double value = number(text, C);
            if (value < 0 || value > int.MaxValue || value != Math.Truncate(value)) throw Error(node, "Invalid async region ID");
            return (int)value;
        }
        int PrivateKind(Node member)
        {
            if (member.kind != NodeKind.Property || member.symbol == 0 || member.fourth == 0 || member.right == 0 || member.third != 0 || member.children != 0 || member.constant)
                throw Error(member, "Unsupported private descriptor");
            int kind = NumberMarker(member.fourth, 4, member);
            if ((kind is 1 or 2 or 3) != (member.left != 0)) throw Error(member, "Private method/accessor requires a function");
            return kind;
        }
        Value ClassValue(Node node)
        {
            if (node.fourth == 0 || node.left == 0 || node.constant || node.symbol != 0) throw Error(node, "Unsupported class form");
            var marker = N(node.fourth);
            if (marker.kind != NodeKind.Undefined || owner.Op(marker) != "instance" || marker.right != 0 || marker.third != 0 || marker.fourth != 0 || marker.children != 0)
                throw Error(node, "Unsupported class instance marker");
            var name = marker.left == 0 ? Literal(node.name) : Call("__tsnet_property_key", "!tsnet.string", Convert(Expression(marker.left), "!tsnet.value", node));
            var fields = Convert(Expression(node.left), "!tsnet.value", node);
            var constructor = node.right == 0 ? Undefined() : Convert(Expression(node.right), "!tsnet.value", node);
            var parent = node.third == 0 ? Undefined() : Convert(Expression(node.third), "!tsnet.value", node);
            var source = C.class_sources.TryGetValue(marker.type, out int sourceText) ? Literal(sourceText) : Text("");
            var plan = ClassFieldPlan.For(C);
            List<int> members = plan.Eligible.Contains(marker.type) ? plan.Members[marker.type] : null;
            bool scalarFields = node.third == 0 && members is { Count: >= 1 and <= 4 } &&
                members.All(id => get_type(get_field(id, C).type, C).kind is TypeKind.Number or TypeKind.String or TypeKind.Boolean);
            Value result;
            if (scalarFields)
            {
                var layout = ClassLayoutOperands(marker.type, includeDefaults: false, out bool hasDefaults);
                result = Call(hasDefaults ? "__tsnet_create_class_with_defaults" : "__tsnet_create_class_fields", "!tsnet.value",
                    [name, fields, constructor, parent, Boolean(false), source, .. layout]);
            }
            else result = Call("__tsnet_create_class", "!tsnet.value", name, fields, constructor, parent, Boolean(node.third != 0), source);
            // Private lexical names exist before computed keys execute. Allocate
            // their tokens now, but configure methods and install receiver
            // storage only at the existing descriptor/initializer positions.
            var brands = new HashSet<int>();
            for (int id = node.children; id != 0; id = N(id).next)
            {
                var member = N(id);
                if (member.fourth == 0) continue;
                int kind = PrivateKind(member);
                if (brands.Add(member.symbol)) Store(member.symbol, Call("__tsnet_private_member", "!tsnet.value", Literal(member.name), Integer(kind)));
            }
            for (int id = node.children; id != 0; id = N(id).next)
            {
                var member = N(id);
                if (member.kind == NodeKind.Expression) { Statement(id); continue; }
                if (member.kind == NodeKind.Variable)
                {
                    if (member.symbol == 0 || member.left == 0 || member.right != 0 || member.third != 0 || member.fourth != 0 || member.children != 0 || member.constant)
                        throw Error(member, "Unsupported computed class key");
                    Store(member.symbol, Call("__tsnet_property_key", "!tsnet.string", Convert(Expression(member.left), "!tsnet.value", member)));
                    continue;
                }
                if (member.fourth != 0)
                {
                    int kind = PrivateKind(member);
                    var function = member.left == 0 ? Undefined() : Convert(Expression(member.left), "!tsnet.value", member);
                    var existing = Convert(Expression(member.right), "!tsnet.value", member);
                    Store(member.symbol, Call("__tsnet_define_private", "!tsnet.value", result, Literal(member.name), Integer(kind), function, existing));
                    continue;
                }
                if (member.kind != NodeKind.Property || member.children != 0) throw Error(member, "Unsupported class member");
                var key = member.right == 0 ? Literal(member.name) : Call("__tsnet_property_key", "!tsnet.string", Convert(Expression(member.right), "!tsnet.value", member));
                if (member.symbol != 0)
                {
                    if (member.left != 0 || member.third != 0) throw Error(member, "Unsupported auto-accessor descriptor");
                    Store(member.symbol, Call("__tsnet_define_auto", "!tsnet.value", result, key, Boolean(member.constant))); continue;
                }
                if (member.left == 0) throw Error(member, "Missing class method");
                var method = Convert(Expression(member.left), "!tsnet.value", member);
                Effect("__tsnet_class_method", result, key, method, Boolean(member.constant), Integer(AccessorMode(member)));
            }
            return result;
        }
        Value PropertyWrite(Node node, bool discardResult)
        {
            string op = owner.Op(node);
            bool plainAssignment = node.kind == NodeKind.Assign && op == "=";
            var target = N(node.left);
            var reference = PropertyReference(target, deferLengthCheck: plainAssignment);
            if (discardResult && node.kind == NodeKind.Update && op is "++" or "--" &&
                reference.Numeric && reference.Receiver.Type == MlirCapturePlan.Uint16ArrayStorage &&
                (reference.Key.Defined == null || owner.captures.ArrayUpdatesWithUnobservedMissingKey.Contains(node.left)))
            {
                Effect("__tsnet_update_uint16_array", reference.Receiver, NumericValue(reference.Key, node),
                    Integer(op == "++" ? 1 : -1));
                return new("", "void");
            }
            Value value;
            if (plainAssignment)
            {
                string receiver = reference.Receiver.Type;
                string element = IsClrVector(receiver) ? receiver[9..^1] : MlirClrType.PointerElement(receiver) ?? MlirClrType.ReferenceElement(receiver);
                value = Wide(element) || element is "nint" or "nuint" ? ContextualExpression(node.right, element)
                    : discardResult && CanWriteIntegerBits(reference) &&
                    TryReadBitwiseArrayOperand(N(node.right), out var bits) ? bits
                    : reference.Numeric && discardResult && owner.NoDynamic && IsLogicalExpression(node.right) &&
                    (receiver == Uint32ArrayStorage || MlirCapturePlan.OwnedIntegerStorage(receiver) || MlirCapturePlan.ArrayViewStorage(receiver))
                    ? NumericLogicalOperand(node.right)
                    : receiver == StringArrayStorage && reference.Numeric ? StringOperand(node.right) : Expression(node.right);
            }
            else
            {
                var old = reference.Numeric && reference.Receiver.Type == Uint32ArrayStorage &&
                    op is ("&=" or "|=" or "^=" or "<<=" or ">>=" or ">>>=")
                    ? ReadUint32Bits(reference, target) : PropertyRead(reference, target);
                if (node.kind == NodeKind.Update)
                {
                    if (Wide(old.Type))
                        value = UpdatedValue(node, op, old);
                    else if (old.Type == "f64")
                    {
                        old = NumericValue(old, node);
                        value = Arithmetic(op == "++" ? "+" : "-", old, Constant(1), node);
                    }
                    else
                    {
                        old = Call("__tsnet_numeric_value", "!tsnet.value", Convert(old, "!tsnet.value", node));
                        value = Call("__tsnet_numeric_step", "!tsnet.value", old, Integer(op == "++" ? 1 : -1));
                    }
                    if (MlirClrType.ReferenceElement(reference.Receiver.Type) != null) value = WriteReference(reference.Receiver, value, node);
                    else if (MlirClrType.PointerElement(reference.Receiver.Type) != null) value = WritePointer(reference.Receiver, value, node);
                    else if (IsClrVector(reference.Receiver.Type)) value = WriteVector(reference, value, node);
                    else PropertyStore(reference, value, node);
                    return node.constant ? value : old;
                }
                if (op is "&&=" or "||=" or "??=")
                    return LogicalAssignment(op, old, () => StorePropertyResult(reference, Expression(node.right), target, node), node);
                if (!op.EndsWith('=')) throw Error(node, "Unsupported property assignment " + op);
                value = UpdatedValue(node, op, old);
            }
            return StorePropertyResult(reference, value, target, node);
        }
        Value StorePropertyResult(Reference reference, Value value, Node target, Node node)
        {
            if (MlirClrType.ReferenceElement(reference.Receiver.Type) != null) return WriteReference(reference.Receiver, value, node);
            if (MlirClrType.PointerElement(reference.Receiver.Type) != null) return WritePointer(reference.Receiver, value, node);
            if (IsClrVector(reference.Receiver.Type)) return WriteVector(reference, value, node);
            if (owner.StorageType(target) == "!tsnet.string" &&
                (value.Addition != null || get_type(node.type, C).kind == TypeKind.String))
                value = Convert(value, "!tsnet.string", node);
            else if (value.Addition != null) value = Convert(value, "!tsnet.value", node);
            PropertyStore(reference, value, node);
            return value;
        }
        Value LogicalAssignment(string op, Value previous, Func<Value> assign, Node node)
        {
            if (previous.Addition != null) previous = Convert(previous, "!tsnet.value", node);
            var condition = op != "??=" ? Truthy(previous, node) : previous.Type switch
            {
                StringArrayStorage => Call("__tsnet_string_array_is_missing", "i1", previous),
                _ when Paired(previous.Type) => Not(Defined(previous)),
                _ => Call("__tsnet_nullish", "i1", Convert(previous, "!tsnet.value", node))
            };
            if (op == "||=") condition = Not(condition);
            return Merge(condition, assign, () => previous, node);
        }
        void PropertyStore(Reference reference, Value value, Node node)
        {
            if (MlirClrType.PointerElement(reference.Receiver.Type) != null)
            {
                WritePointer(reference.Receiver, value, node);
                return;
            }
            if (IsClrVector(reference.Receiver.Type))
            {
                WriteVector(reference, value, node);
                return;
            }
            if (reference.Receiver.Type == StringOrByteViewStorage)
                throw RejectTyped(node, "The string or byte array length is read-only");
            if (IsTypedArray(reference.Receiver.Type))
            {
                TypedArrayWrite(reference, value, node);
                return;
            }
            if (!reference.Private && value.Type == "f64" && value.Addition == null) {
                if (reference.Numeric) Effect("__tsnet_index_set_number_key", reference.Receiver, reference.Key, Pack(value));
                else Effect("__tsnet_index_set_number", reference.Receiver, KeyValue(reference), Pack(value));
                return;
            }
            var stored = Convert(value, "!tsnet.value", node);
            if (reference.Private) Call("__tsnet_private_set", "!tsnet.value", reference.Receiver, reference.Key, stored);
            else Effect("__tsnet_index_set", reference.Receiver, KeyValue(reference), stored);
        }
        (Value Value, bool Packed) CallArguments(int first)
        {
            int count = 0;
            for (int id = first; id != 0; id = N(id).next) {
                if (N(id).kind == NodeKind.Spread) return (ArgumentArray(first), false);
                count++;
            }
            var arguments = Call("__tsnet_call_arguments_new", "!tsnet.value", Integer(count));
            int index = 0;
            for (int id = first; id != 0; id = N(id).next) {
                var child = N(id);
                var value = child.kind == NodeKind.Undefined && child.constant ? Undefined() : Convert(Expression(id), "!tsnet.value", child);
                Effect("__tsnet_call_arguments_store", arguments, Integer(index++), value);
            }
            return (arguments, true);
        }
        Value ArgumentArray(int first, int elementType = 0)
        {
            bool numeric = elementType != 0 && get_type(elementType, C).kind == TypeKind.Number;
            var array = Call(numeric ? "__tsnet_numeric_array_literal" : "__tsnet_array", "!tsnet.value");
            for (int id = first; id != 0; id = N(id).next)
            {
                var child = N(id);
                if (child.kind == NodeKind.Spread) Effect("__tsnet_array_spread", array, Convert(Expression(child.left), "!tsnet.value", child), Integer(0));
                else if (child.kind == NodeKind.Undefined && child.constant) Effect("__tsnet_array_hole", array);
                else
                {
                    var value = Expression(id);
                    if (!owner.GeneralStrings && elementType != 0 && get_type(elementType, C).kind == TypeKind.String && get_type(child.type, C).kind == TypeKind.String)
                        value = Convert(value, "!tsnet.string", child);
                    if (numeric && value.Type == "f64" && value.Defined == null && value.Addition == null)
                        Effect("__tsnet_append_literal_number", array, value);
                    else Effect("__tsnet_array_append", array, Convert(value, "!tsnet.value", child));
                }
            }
            return array;
        }
        Value Expect(Value value, string type, Node node)
        {
            if (value.Type == PrimitiveValueStorage && value.Type != type)
                throw RejectTyped(node, $"The mixed primitive needs a supported conversion to {type}");
            if (value.Type != type) throw Error(node, "Expected " + type + " but got " + value.Type + "; unsupported conversion or condition");
            return value;
        }
        Value Undefined() => Instruction("func.call @__tsnet_undefined() : () -> !tsnet.value", "!tsnet.value") with { Missing = true };
        Value Boxed(int id, Node source) => id == 0 ? Undefined() : Convert(Expression(id), "!tsnet.value", source);
        Value Defined(Value value) => value.Defined == null ? Boolean(true) : new(value.Defined, "i1");
        Value Pack(Value value) => Instruction($"\"tsnet.{ScalarTag(value.Type)}_pack\"({value.Name}, {Defined(value).Name}) : ({value.Type}, i1) -> {Abi(value.Type)}", Abi(value.Type));
        Value Unpack(Value value)
        {
            string type = value.Type switch {
                "!tsnet.number" => "f64", "!tsnet.optional_boolean" => "i1", "!tsnet.optional_string" => "!tsnet.string", _ => null
            };
            if (type == null) return value;
            var payload = Instruction($"\"tsnet.{ScalarTag(type)}_payload\"({value.Name}) : ({value.Type}) -> {type}", type);
            var defined = Instruction($"\"tsnet.{ScalarTag(type)}_defined\"({value.Name}) : ({value.Type}) -> i1", "i1");
            return payload with { Defined = defined.Name };
        }
        Value NumericValue(Value value, Node node)
        {
            Expect(value, "f64", node);
            if (value.Defined == null) return value;
            var nan = Constant(double.NaN);
            return Instruction($"arith.select {value.Defined}, {value.Name}, {nan.Name} : f64", "f64");
        }
        Value PresenceEqual(Value equal, Value left, Value right)
        {
            if (left.Defined == null && right.Defined == null) return equal;
            var lhs = Defined(left); var rhs = Defined(right);
            var both = Instruction($"arith.andi {lhs.Name}, {rhs.Name} : i1", "i1");
            var either = Instruction($"arith.ori {lhs.Name}, {rhs.Name} : i1", "i1");
            var neither = Not(either);
            return Instruction($"arith.select {both.Name}, {equal.Name}, {neither.Name} : i1", "i1");
        }
        // A nullable CLR string can hold null while Defined still distinguishes undefined.
        Value NullString() => Call(NullSymbol("!tsnet.string"), "!tsnet.string") with { NullableString = true };
        Value StringIsNull(Value value) =>
            Instruction($"\"tsnet.string_equal\"({value.Name}, {NullString().Name}) : (!tsnet.string, !tsnet.string) -> i1", "i1");
        Value NonNullString(Value value) => Present(Not(StringIsNull(value)), value);

        bool ReferenceSlot(string type)
        {
            if (!MlirClrType.IsGenericSlot(type) || function is not Node current) return false;
            int ownerType = C.DotnetMemberBodies.GetValueOrDefault(current.symbol)?.DeclaringType ?? 0;
            return MlirClrType.ReferenceSlot(C.DotnetClasses, type[5] == 'm', int.Parse(type.AsSpan(6)),
                C.DotnetBounds.GetValueOrDefault(current.symbol),
                ownerType == 0 ? null : C.DotnetClasses[ownerType - 1].ParameterBounds);
        }

        bool IsReference(Value value) => value.ClrReference || ReferenceSlot(value.Type);

        Value StrictEqual(Value left, Value right, Node node)
        {
            if (left.NullableString && right.Type == "!tsnet.null") return Present(StringIsNull(left), left);
            if (right.NullableString && left.Type == "!tsnet.null") return Present(StringIsNull(right), right);
            if (IsReference(left) && right.Type == "!tsnet.null") return RecordsEqual(left, MissingRecord(left.Type));
            if (IsReference(right) && left.Type == "!tsnet.null") return RecordsEqual(MissingRecord(right.Type), right);
            if (IsReference(left) && IsReference(right))
            {
                if (left.Type == right.Type) return RecordsEqual(left, right);
                int first = left.ClrArray ? MlirClrType.ArrayClassIndex(left.Type) : MlirClrType.ImportIndex(left.Type);
                int second = right.ClrArray ? MlirClrType.ArrayClassIndex(right.Type) : MlirClrType.ImportIndex(right.Type);
                if (MlirClrType.CanUpcast(C.DotnetClasses, first, second))
                    return RecordsEqual(Convert(left, right.Type, node), right);
                return RecordsEqual(left, Convert(right, left.Type, node));
            }
            if (left.Type == "!tsnet.null" && right.Type == "!tsnet.null") return Boolean(true);
            if (left.Type == "!tsnet.null" && IsErrorStorage(right.Type))
                return Not(Call("__tsnet_error_present", "i1", right));
            if (right.Type == "!tsnet.null" && IsErrorStorage(left.Type))
                return Not(Call("__tsnet_error_present", "i1", left));
            if (left.Type == "!tsnet.null" && right.Type.StartsWith("!tsnet.clr_delegate<", StringComparison.Ordinal))
                return Not(Instruction($"\"tsnet.clr_delegate_present\"({right.Name}) : ({right.Type}) -> i1", "i1"));
            if (right.Type == "!tsnet.null" && left.Type.StartsWith("!tsnet.clr_delegate<", StringComparison.Ordinal))
                return Not(Instruction($"\"tsnet.clr_delegate_present\"({left.Name}) : ({left.Type}) -> i1", "i1"));
            if (left.Type == "!tsnet.null" && right.Type is not ("!tsnet.value" or PrimitiveValueStorage)) return Boolean(false);
            if (right.Type == "!tsnet.null" && left.Type is not ("!tsnet.value" or PrimitiveValueStorage)) return Boolean(false);
            if (left.Type == StringOrByteViewStorage) return CompareStringOrByteView(left, right, node);
            if (right.Type == StringOrByteViewStorage) return CompareStringOrByteView(right, left, node);
            if (left.Type == PrimitiveValueStorage || right.Type == PrimitiveValueStorage)
                return Call("__tsnet_primitive_strict_equal", "i1", PackPrimitive(left, node), PackPrimitive(right, node));
            if (IsErrorStorage(left.Type) && IsErrorStorage(right.Type))
                return Call("__tsnet_error_equal", "i1", AsBaseError(left, node), AsBaseError(right, node));
            if (left.Type == "f64" && right.Type == "f64")
                return PresenceEqual(Instruction($"arith.cmpf oeq, {left.Name}, {right.Name} : f64", "i1"), left, right);
            if (left.Type == "i1" && right.Type == "i1")
                return PresenceEqual(Not(Instruction($"arith.xori {left.Name}, {right.Name} : i1", "i1")), left, right);
            if (left.Type == "!tsnet.string" && right.Type == "!tsnet.string")
                return PresenceEqual(Instruction($"\"tsnet.string_equal\"({left.Name}, {right.Name}) : (!tsnet.string, !tsnet.string) -> i1", "i1"), left, right);
            return Call("__tsnet_equal", "i1", Convert(left, "!tsnet.value", node), Convert(right, "!tsnet.value", node));
        }
        Value Convert(Value value, string type, Node node)
        {
            if (value.Addition is {} addition)
            {
                if (type == "!tsnet.string")
                    return ProveString(Concat(addition.Left, addition.Right, addition.Source), addition.IsString);
                if (type == "!tsnet.value")
                    return Merge(addition.IsString,
                        () => Call("__tsnet_box_string", "!tsnet.value", Concat(addition.Left, addition.Right, addition.Source)),
                        () => Call("__tsnet_box_number", "!tsnet.value", Constant(double.NaN)), addition.Source);
            }
            if (value.Type == type) return value;
            int targetIndex = MlirClrType.ImportIndex(type);
            if (type == "!tsnet.string" && value.Type == "!tsnet.null" && C.IsNullableReference(node.symbol)) return NullString();
            if (value.Type == "!tsnet.null" && (targetIndex > 0 || ReferenceSlot(type))) return MissingRecord(type);
            if (value.Type == "!tsnet.null" && MlirClrType.IsArray(type))
                return MissingRecord(type) with { ClrArray = true };
            int vectorIndex = MlirClrType.ArrayClassIndex(type);
            if (targetIndex > 0 || vectorIndex > 0)
            {
                if (value.Type.StartsWith("!clr.m", StringComparison.Ordinal) &&
                    MlirClrType.CanUpcastParameter(C.DotnetClasses, C.DotnetBounds.GetValueOrDefault(function?.symbol ?? 0),
                        int.Parse(value.Type.AsSpan(6)), targetIndex))
                    return Instruction($"builtin.unrealized_conversion_cast {value.Name} : {value.Type} to {type}", type);
                if (targetIndex > 0 && C.DotnetClasses[targetIndex - 1].IsInterface &&
                    MlirClrType.StructIndex(value.Type) is > 0 and int structure &&
                    !C.DotnetClasses[structure - 1].IsByRefLike &&
                    MlirClrType.CanUpcast(C.DotnetClasses, structure, targetIndex))
                    return Call(owner.BoxForInterface(value.Type, type), type, value);
                int source = MlirClrType.ImportIndex(value.Type);
                if (vectorIndex > 0)
                {
                    source = MlirClrType.ArrayClassIndex(value.Type);
                    if (!MlirClrType.SameArrayShape(value.Type, type)) throw Error(node, "Incompatible CLR array shapes");
                }
                if (!MlirClrType.CanUpcast(C.DotnetClasses, source, vectorIndex > 0 ? vectorIndex : targetIndex))
                    throw Error(node, "Unsupported conversion between imported CLR classes");
                return Instruction($"builtin.unrealized_conversion_cast {value.Name} : {value.Type} to {type}", type)
                    with { ClrArray = vectorIndex > 0 };
            }
            if (type == "i32" && value.Type == "f64" && C.DotnetTypes.GetValueOrDefault(node.symbol) == "i32")
                return ToInt32(NumericValue(value, node));
            if (value.Type == "!tsnet.null" && type == "!tsnet.value")
                return Instruction($"builtin.unrealized_conversion_cast {value.Name} : !tsnet.null to !tsnet.value", "!tsnet.value");
            if (value.Type == "!tsnet.null" && IsErrorStorage(type))
                return Instruction($"builtin.unrealized_conversion_cast {value.Name} : !tsnet.null to {type}", type);
            if (IsListCompletionType(type) && value.Type == CompletionListType(type))
                return PackListCompletion(value, Boolean(false));
            if (type == ErrorStorage && IsErrorStorage(value.Type)) return AsBaseError(value, node);
            if (MlirCapturePlan.ViewStorageForArray(value.Type) is {} view && view == type) return AsArrayView(value, type, node);
            if (Paired(type) && value.Missing)
            {
                var payload = type == "f64" ? Constant(0) : type == "i1" ? Boolean(false) : Text("");
                return payload with { Defined = Boolean(false).Name };
            }
            if (Paired(value.Type) && type == Abi(value.Type)) return Pack(value);
            if (IsErrorStorage(type) && value.Type == "!tsnet.value")
                throw RejectTyped(node, "A general Error value needs the compatibility path before typed storage");
            if (type == "!tsnet.string" && value.Type == "!tsnet.value")
            {
                if (get_type(node.type, C) is { kind: TypeKind.Any, flags: var typeFlags } &&
                    (typeFlags & TypeFlags.OptionalString) != 0)
                    return Unpack(Call("__tsnet_checked_string", "!tsnet.optional_string", value));
                var token = get_token(node.token, C);
                throw new MlirStringRepresentationException($"String storage needs a general TypeScript value at {token.line}:{token.column} ({node.kind}).");
            }
            if (value.Type == "!tsnet.value" && type == "!tsnet.optional_string")
                return Call("__tsnet_checked_string", "!tsnet.optional_string", value);
            if (value.Type == "!tsnet.value" && type is "f64" or "i1")
                return Unpack(Call("__tsnet_checked_" + ScalarTag(type), Abi(type), value));
            if (type == "!tsnet.value" && IsErrorStorage(value.Type))
                throw RejectTyped(node, "A typed Error needs the compatibility path when used as a general value");
            if (type == "!tsnet.value" && value.Type is "!tsnet.number" or "!tsnet.optional_boolean" or "!tsnet.optional_string")
                return Call(value.Type switch {
                    "!tsnet.number" => "__tsnet_box_nullable",
                    "!tsnet.optional_boolean" => "__tsnet_box_optional_boolean",
                    _ => "__tsnet_box_optional_string"
                }, "!tsnet.value", value);
            if (type != "!tsnet.value") return Expect(value, type, node);
            if (value.Type == "void") return Undefined();
            if (value.NullableString && value.Defined != null)
                return Merge(Defined(value), () => Call("__tsnet_box_string", "!tsnet.value", value), Undefined, node);
            if (Paired(value.Type) && value.Defined != null)
                return Call(value.Type == "f64" ? "__tsnet_box_nullable" : "__tsnet_box_optional_" + ScalarTag(value.Type), "!tsnet.value", Pack(value));
            string helper = value.Type switch {
                "f64" => "number", "i1" => "boolean", "!tsnet.string" => "string",
                _ => throw (owner.NoDynamic
                    ? (Exception)RejectTyped(node, $"Converting {value.Type} to a general value requires the compatibility path")
                    : Error(node, "Unsupported value conversion"))
            };
            return Instruction($"func.call @__tsnet_box_{helper}({value.Name}) : ({value.Type}) -> !tsnet.value", "!tsnet.value");
        }
        Value Not(Value value)
        {
            var one = Boolean(true); return Instruction($"arith.xori {value.Name}, {one.Name} : i1", "i1");
        }
        Value StringLength(Value value)
        {
            if (value.Defined != null) value = Call("__tsnet_require_string", "!tsnet.string", value with { Defined = null }, Defined(value));
            return Instruction($"\"tsnet.string_length\"({value.Name}) : (!tsnet.string) -> f64", "f64");
        }
        Value Present(Value result, Value value)
            => value.Defined == null ? result : Instruction($"arith.andi {value.Defined}, {result.Name} : i1", "i1");
        Value Truthy(Value value, Node node)
        {
            if (value.Type == "!tsnet.null") return Boolean(false);
            if (IsListCompletionType(value.Type)) return ListCompletionTruthy(value);
            if (value.Type == StringOrByteViewStorage) return Call("__tsnet_text_or_bytes_truthy", "i1", value);
            if (value.Type == PrimitiveValueStorage) return Call("__tsnet_primitive_truthy", "i1", value);
            if (value.Type.StartsWith("!tsnet.clr_delegate<", StringComparison.Ordinal))
                return Instruction($"\"tsnet.clr_delegate_present\"({value.Name}) : ({value.Type}) -> i1", "i1");
            if (value.ClrArray || ReferenceSlot(value.Type) || value.Type == ByteRecordStorage || value.Type.StartsWith("!tsnet.clr_record<{", StringComparison.Ordinal) ||
                value.Type.StartsWith("!tsnet.clr_class<", StringComparison.Ordinal) ||
                value.Type.StartsWith("!tsnet.clr_record_list<{", StringComparison.Ordinal))
                return Not(RecordsEqual(value, MissingRecord(value.Type)));
            if (value.Type == TextDecoderStorage) return Boolean(true);
            if ((owner.captures.OptionalOwnedArrayParameters.Contains(node.symbol) ||
                 owner.captures.NullableOwnedArrayLocals.Contains(node.symbol)) &&
                (MlirCapturePlan.OwnedIntegerStorage(value.Type) ||
                 MlirCapturePlan.ArrayViewStorage(value.Type))) return OwnedArrayPresent(value);
            if (MlirCapturePlan.OwnedIntegerStorage(value.Type) ||
                MlirCapturePlan.ArrayViewStorage(value.Type))
                return Present(OwnedArrayPresent(value with { Defined = null }), value);
            if (value.Type == MlirCapturePlan.RegExpStorage) return RegExpPresent(value);
            if (value.Type == MlirCapturePlan.RegExpMatchStorage) return Call("__tsnet_match_present", "i1", value);
            if (value.Type == StringArrayStorage)
                return Not(Call("__tsnet_string_array_is_missing", "i1", value));
            if (value.Addition is {} addition)
                return Merge(addition.IsString, () => Truthy(Concat(addition.Left, addition.Right, addition.Source), node), () => Boolean(false), node);
            if (value.Type == "!tsnet.value") return Instruction($"func.call @__tsnet_truthy({value.Name}) : (!tsnet.value) -> i1", "i1");
            if (IsErrorStorage(value.Type)) return Call("__tsnet_error_present", "i1", value);
            if (value.Type == "i1") return Present(value with { Defined = null }, value);
            if (value.Type == "!tsnet.string")
            {
                if (value.NullableString) return Present(Not(Call("__clr_null_or_empty", "i1", value)), value);
                var length = StringLength(value with { Defined = null }); var zeroLength = Constant(0);
                return Present(Instruction($"arith.cmpf one, {length.Name}, {zeroLength.Name} : f64", "i1"), value);
            }
            value = NumericValue(value, node); var zero = Constant(0);
            return Instruction($"arith.cmpf one, {value.Name}, {zero.Name} : f64", "i1");
        }
        Value Condition(int id)
        {
            if (KnownClosedScalarTypeof(id) is bool scalarType) return Boolean(scalarType);
            if (OmittedOptionCondition(id) is bool known) return Boolean(known);
            var node = N(id);
            if (owner.captures.GuardedRecordArrayTests.Contains(id) || owner.captures.PlainClasses.RecordArrayTruthReads.Contains(id))
                return OwnedArrayPresent(Expression(id));
            if (node.kind != NodeKind.Binary || owner.Op(node) is not ("&&" or "||"))
                return Truthy(Expression(id), node);

            using var scope = AtSource(node);
            var left = Condition(node.left);
            var beforeRight = initialized;
            Value Right()
            {
                initialized = new(beforeRight);
                try { return Condition(node.right); }
                finally { initialized = beforeRight; }
            }

            return owner.Op(node) == "&&"
                ? Merge(left, Right, () => Boolean(false), node)
                : Merge(left, () => Boolean(true), Right, node);
        }
        string Join(Value first, Value second)
        {
            if (first.Type == "!tsnet.null" && IsReference(second)) return second.Type;
            if (second.Type == "!tsnet.null" && IsReference(first)) return first.Type;
            if (first.Type == PrimitiveValueStorage && Paired(second.Type) && second.Addition == null ||
                second.Type == PrimitiveValueStorage && Paired(first.Type) && first.Addition == null)
                return PrimitiveValueStorage;
            if (MlirCapturePlan.ViewStorageForArray(first.Type) is {} firstView && firstView == second.Type) return second.Type;
            if (MlirCapturePlan.ViewStorageForArray(second.Type) is {} secondView && secondView == first.Type) return first.Type;
            if (Paired(first.Type) && second.Missing) return first.Type;
            if (Paired(second.Type) && first.Missing) return second.Type;
            if (first.Type != second.Type && IsErrorStorage(first.Type) && IsErrorStorage(second.Type)) return ErrorStorage;
            return first.Type == second.Type && first.Type != "void" ? first.Type : "!tsnet.value";
        }
        Value Merge(Value condition, Func<Value> whenTrue, Func<Value> whenFalse, Node node)
        {
            string yes = Label(), no = Label(), yesEdge = Label(), noEdge = Label(), done = Label();
            Line($"cf.cond_br {condition.Name}, ^{yes}, ^{no}");
            Mark(yes); var first = whenTrue(); Jump(yesEdge);
            Mark(no); var second = whenFalse(); Jump(noEdge);
            string resultType = Join(first, second);
            if ((first.Type == "!tsnet.null" && second.Type == "!tsnet.string" ||
                first.Type == "!tsnet.string" && second.Type == "!tsnet.null") &&
                node.type != 0 && get_type(node.type, C).flags == TypeFlags.NullableString &&
                owner.clrBindings.ContainsKey(NullSymbol("!tsnet.string")))
                resultType = "!tsnet.string";
            bool missing = first.Missing && second.Missing;
            Mark(yesEdge); first = JoinValue(first);
            Value JoinValue(Value value) => resultType == PrimitiveValueStorage
                ? PackPrimitive(value, node) : resultType == "!tsnet.string" && value.Type == "!tsnet.null"
                    ? NullString() : Convert(value, resultType, node);
            string Arguments(Value v) => Paired(v.Type) ? $"{v.Name}, {Defined(v).Name} : {v.Type}, i1" : $"{v.Name} : {v.Type}";
            Line($"cf.br ^{done}({Arguments(first)})");
            Mark(noEdge); second = JoinValue(second);
            Line($"cf.br ^{done}({Arguments(second)})");
            Value result = new("%v" + nextValue++, first.Type, Missing: missing, NullableString: first.NullableString || second.NullableString,
                ClrArray: first.ClrArray && second.ClrArray);
            if (Paired(result.Type)) result = result with { Defined = "%v" + nextValue++ };
            owner.module.Append("  ^").Append(done).Append('(').Append(result.Name).Append(": ").Append(result.Type);
            if (result.Defined != null) owner.module.Append(", ").Append(result.Defined).Append(": i1");
            owner.module.AppendLine("):");
            terminated = false;
            return first.Defined == null && second.Defined == null && !first.Missing && !second.Missing
                ? result with { Defined = null } : result;
        }
        bool IsVar(Node node) => node.fourth != 0 && N(node.fourth).kind == NodeKind.String && owner.Op(N(node.fourth)) == "var";
        bool MissingInitializer(Node node) => node.left != 0 && N(node.left).kind == NodeKind.Undefined &&
            N(node.left).constant && N(node.left).left == 0 && owner.Op(N(node.left)) == "undefined";
        void Slot(Node node, bool? isVar = null)
        {
            bool variable = isVar ?? IsVar(node);
            if (node.symbol == 0 || !owner.SupportedType(node.type) || node.right != 0 || node.third != 0 ||
                node.fourth != 0 && !variable || node.children != 0 || variable && node.constant)
                throw Error(node, "Unsupported binding type, marker or binding pattern");
            if (slots.TryGetValue(node.symbol, out var existing))
            {
                if (!variable || !(hoistedVars.Contains(node.symbol) || parameterSymbols.Contains(node.symbol)) || existing.constant)
                    throw Error(node, "Unsupported binding redeclaration");
                string previous = owner.StorageType(existing), current = owner.StorageType(node);
                if ((previous == "!tsnet.string" && current == "!tsnet.value") || (previous == "!tsnet.value" && current == "!tsnet.string"))
                {
                    // A var redeclaration reuses the parameter's existing slot.
                    if (!parameterSymbols.Contains(node.symbol))
                        throw new MlirStringRepresentationException("String var and parameter binding need one shared representation");
                }
                else if (previous != current) throw Error(node, "Unsupported binding redeclaration storage");
            }
            else slots.Add(node.symbol, node);
            if (variable) hoistedVars.Add(node.symbol);
        }
        void InitializeVars()
        {
            foreach (int symbol in hoistedVars)
            {
                // Captured var cells were initialized when their source scope
                // was entered. A continuation must not reset that shared cell.
                if (Captured(symbol) || parameterSymbols.Contains(symbol) || owner.captures.Enabled && owner.captures.RootFunctions.ContainsKey(symbol)) continue;
                if (!IsImportedClass(symbol) && !HasReceiverSlot(symbol)) Store(symbol, Undefined(), initialize: true);
                initialized.Add(symbol);
            }
        }
        internal void EmitAdapter()
        {
            var fn = function.Value;
            owner.module.Append("  func.func private @").Append(owner.FunctionName(fn)).AppendLine("_adapter(%environment: !tsnet.value, %receiver: !tsnet.value, %arguments: !tsnet.value) -> !tsnet.value {");
            var args = new List<Value>();
            if (owner.captures.Enabled) args.Add(new("%environment", "!tsnet.value"));
            int index = 0;
            foreach (var p in owner.Parameters(fn))
            {
                if (owner.ReceiverParameter(fn, p))
                {
                    var receiver = new Value("%receiver", "!tsnet.value");
                    if (owner.UsesArguments(fn)) receiver = Call("__tsnet_arguments_receiver", "!tsnet.value", receiver, new("%arguments", "!tsnet.value"));
                    args.Add(receiver); continue;
                }
                Value value = Call(p.third != 0 ? "__tsnet_function_rest" : "__tsnet_function_argument", "!tsnet.value", new("%arguments", "!tsnet.value"), Integer(index++));
                args.Add(CheckedArgument(value, p));
            }
            string resultType = owner.AbiType(fn);
            var result = CallFunctionBody(fn, args.ToArray());
            if (resultType != "!tsnet.value")
                result = BoxAdapterResult(result);
            Line($"return {result.Name} : !tsnet.value");
            owner.module.AppendLine("  }");
        }
        internal void EmitArgumentAdapter(ArgumentAbi abi)
        {
            var fn = function.Value;
            bool pair = abi is ArgumentAbi.ValueNumber2 or ArgumentAbi.NumberPair;
            bool numberResult = pair || abi == ArgumentAbi.Number1 && owner.AbiType(fn) == "!tsnet.number";
            string firstType = abi is ArgumentAbi.Number1 or ArgumentAbi.NumberPair ? "!tsnet.number" : "!tsnet.value";
            owner.module.Append("  func.func private @").Append(owner.FunctionName(fn)).Append('_').Append(ArgumentAdapterName(abi))
                .Append("_adapter(%environment: !tsnet.value, %receiver: !tsnet.value, %first: ").Append(firstType)
                .Append(pair ? ", %second: !tsnet.number" : "")
                .AppendLine(numberResult ? ") -> !tsnet.number {" : ") -> !tsnet.value {");
            var arguments = new List<Value>();
            if (owner.captures.Enabled) arguments.Add(new("%environment", "!tsnet.value"));
            int index = 0;
            foreach (var parameter in owner.Parameters(fn))
                arguments.Add(owner.ReceiverParameter(fn, parameter) ? new("%receiver", "!tsnet.value")
                    : index++ == 0 ? new("%first", firstType) : new("%second", "!tsnet.number"));
            string resultType = owner.AbiType(fn);
            var result = CallFunctionBody(fn, arguments.ToArray());
            if (!numberResult && resultType != "!tsnet.value")
                result = BoxAdapterResult(result);
            Line($"return {result.Name} : {result.Type}");
            owner.module.AppendLine("  }");
        }
        Value BoxAdapterResult(Value result)
        {
            if (result.Type == "!tsnet.null") return Convert(result, "!tsnet.value", function.Value);
            if (result.Type == "void") return Undefined();
            return Call(result.Type switch
            {
                "!tsnet.number" => "__tsnet_box_nullable",
                "!tsnet.string" => "__tsnet_box_string",
                _ => "__tsnet_box_optional_" + ScalarTag(result.Type)
            }, "!tsnet.value", result);
        }
        internal void EmitNumber0Adapter()
        {
            var fn = function.Value;
            owner.module.Append("  func.func private @").Append(owner.FunctionName(fn)).AppendLine("_number0_adapter(%environment: !tsnet.value, %receiver: !tsnet.value) -> !tsnet.number {");
            var arguments = new List<Value>();
            if (owner.captures.Enabled) arguments.Add(new("%environment", "!tsnet.value"));
            foreach (var parameter in owner.Parameters(fn)) {
                if (!owner.ReceiverParameter(fn, parameter)) throw Error(fn, "Numeric zero-parameter adapter received a source parameter");
                arguments.Add(new("%receiver", "!tsnet.value"));
            }
            var result = Instruction($"func.call @{owner.FunctionName(fn)}({string.Join(", ", arguments.Select(v => v.Name))}) : ({string.Join(", ", arguments.Select(v => v.Type))}) -> !tsnet.number", "!tsnet.number");
            Line($"return {result.Name} : !tsnet.number");
            owner.module.AppendLine("  }");
        }
        Value FunctionValue(Node node)
        {
            if (owner.captures.StoredClosureResults.TryGetValue(node.symbol, out int expression))
                return Expression(expression);
            if (!owner.functions.TryGetValue(node.symbol, out var fn) || node.left != get_symbol(node.symbol, C).function ||
                node.right != 0 || node.third != 0 || node.fourth != 0 || node.children != 0 || node.constant)
                throw Error(node, "Unsupported function value form");
            if (owner.captures.TypedCallbackTargets.Contains(fn.symbol)) return CreateTypedCallback(fn);
            if (owner.captures.TypedClosures.TryGetValue(fn.symbol, out var typedClosure))
                return typedClosure.ByteCaptureConstants != null ? Expression(typedClosure.CaptureRead) :
                    typedClosure.RecordCaptureStorage != null ? CreateRecordClosureCapture(typedClosure.CaptureRead) :
                    typedClosure.DirectCalls ? CreateClosureCapture(typedClosure.CaptureRead, nullableCapture: true) :
                    CreateTypedClosure(fn, typedClosure.CaptureRead,
                    typedClosure.Parameter == 0 ? NumberDelegateType : NumberUnaryDelegateType, typedClosure.NullableCapture);
            if (owner.captures.LoopClosureSnapshots.TryGetValue(fn.symbol, out var snapshot)) {
                string source = C.function_sources.TryGetValue(node.left, out int text) ? owner.LiteralBytes(text) : "";
                int name = get_symbol(fn.symbol, C).name;
                if (snapshot.Parameter == 0) return Call("__tsnet_fixed_number_function", "!tsnet.value",
                    NumericValue(Expression(snapshot.Expression), N(snapshot.Expression)), Literal(name), Text(source));
                var captured = NumericValue(Expression(snapshot.CounterRead), N(snapshot.CounterRead));
                return Instruction($"\"tsnet.make_numeric_capture\"({captured.Name}) {{callee = @{owner.FunctionName(fn)}_capture, " +
                    $"name = \"{owner.LiteralBytes(name)}\", source = \"{source}\"}} : (f64) -> !tsnet.value", "!tsnet.value");
            }
            return CreateFunction(fn, node.left, owner.captures.Enabled ? Environment() : Undefined());
        }
        internal void EmitNumericCapture(LoopClosureSnapshot snapshot)
        {
            owner.module.AppendLine($"  func.func private @{owner.FunctionName(function.Value)}_capture(%captured: f64, %argument: !tsnet.number) -> !tsnet.number {{");
            packedValues.Add(N(snapshot.CounterRead).symbol, new("%captured", "f64"));
            packedValues.Add(snapshot.Parameter, Unpack(new("%argument", "!tsnet.number")));
            var result = Pack(Expression(snapshot.Expression));
            Line($"func.return {result.Name} : !tsnet.number");
            owner.module.AppendLine("  }");
        }
        Value CreateFunction(Node fn, int id, Value environment)
        {
            int length = 0;
            foreach (var p in owner.Parameters(fn)) { if (owner.ReceiverParameter(fn, p)) continue; if (p.left != 0 || p.third != 0) break; length++; }
            string source = C.function_sources.TryGetValue(id, out int text) ? owner.LiteralBytes(text) : "";
            bool number0 = owner.Number0Adapter(fn);
            var abi = owner.ArgumentAdapter(fn);
            string numeric = abi == ArgumentAbi.None ? "" : $", {ArgumentAdapterName(abi)}_callee = @{owner.FunctionName(fn)}_{ArgumentAdapterName(abi)}_adapter";
            // Array calls can ignore their receiver and later arguments only for this source function shape.
            if (abi == ArgumentAbi.Number1 && fn.fourth == 0)
                numeric += ", number1_array = true";
            string operation = number0 ? "tsnet.make_number0_function" : "tsnet.make_function";
            string adapter = number0 ? "_number0_adapter" : "_adapter";
            string field = owner.numberFieldMethods.TryGetValue(fn.symbol, out int fieldName)
                ? $", field = \"{owner.LiteralBytes(fieldName)}\"" : "";
            var callable = Instruction($"\"{operation}\"({environment.Name}) {{callee = @{owner.FunctionName(fn)}{adapter}{numeric}, name = \"{owner.LiteralBytes(get_symbol(fn.symbol, C).name)}\", length = {length} : i32, source = \"{source}\", ordinary = {(fn.third != 0 ? "true" : "false")}{field}}} : (!tsnet.value) -> !tsnet.value", "!tsnet.value");
            if (fn.right != 0)
            {
                var marker = N(fn.right);
                string helper = marker.name == 0 ? "__tsnet_async_function"
                    : owner.Text(marker.name) == "async generator" ? "__tsnet_async_generator_function" : "__tsnet_generator_function";
                return Call(helper, "!tsnet.value", callable);
            }
            return fn.fourth != 0 && N(fn.fourth).constant ? Call("__tsnet_enable_new_target", "!tsnet.value", callable) : callable;
        }
        void Collect(int id)
        {
            if (id == 0) return;
            var n = N(id);
            switch (n.kind)
            {
                case NodeKind.Block: for (int child = n.children; child != 0; child = N(child).next) Collect(child); break;
                case NodeKind.Variable:
                    if (owner.StaticBindingType(n.symbol) == null &&
                        !owner.captures.PlainClasses.NullishOptionInitializers.ContainsKey(id) &&
                        !owner.captures.UnusedWeakMapDeclarations.Contains(id) &&
                        !owner.captures.OmittedOptionAliases.Contains(n.symbol) &&
                        !owner.captures.EmptyOptionLocals.Contains(n.symbol) &&
                        !owner.captures.ModuleArrows.ContainsKey(n.symbol) &&
                        !owner.captures.ModuleFunctionAliases.ContainsKey(n.symbol) &&
                        !owner.captures.TypedMicrotaskAliases.ContainsKey(n.symbol) &&
                        !owner.captures.ElidedLocalFunctionBindings.Contains(n.symbol) &&
                        !owner.captures.OwnedArrayConstructorAliases.Contains(n.symbol) &&
                        !owner.captures.PlainClasses.LocalRecordChoices.ContainsKey(n.symbol) &&
                        !owner.captures.PlainClasses.Instances.ContainsKey(n.symbol) &&
                        !owner.captures.PlainClasses.ErasedConstructorDeclarations.Contains(id) &&
                        !owner.captures.PlainClasses.ClassDeclarations.ContainsKey(id)) Slot(n);
                    break;
                case NodeKind.AsyncBindingScope: break;
                case NodeKind.Destructure: CollectPattern(id); break;
                case NodeKind.If:
                    if (!owner.captures.PlainClasses.NullishOptionBranches.Contains(id)) Collect(n.right);
                    Collect(n.third);
                    break;
                case NodeKind.Try: Collect(n.left); Collect(n.right); Collect(n.third); break;
                case NodeKind.Label: Collect(n.left); break;
                case NodeKind.For:
                    if (owner.captures.Scopes.ContainsKey(id)) frameSlots.Add(id);
                    Collect(n.left); Collect(n.fourth); break;
                case NodeKind.ForOf: case NodeKind.ForIn:
                    if (N(n.left).kind is NodeKind.Block or NodeKind.Variable or NodeKind.Destructure) Collect(n.left);
                    Collect(n.fourth); break;
                case NodeKind.While: case NodeKind.Do: Collect(n.right); break;
                case NodeKind.Switch:
                    for (int clause = n.children; clause != 0; clause = N(clause).next)
                    {
                        if (N(clause).kind != NodeKind.Case) throw Error(N(clause), "Invalid switch clause");
                        for (int child = N(clause).children; child != 0; child = N(child).next) Collect(child);
                    }
                    break;
                case NodeKind.Expression: case NodeKind.Return: case NodeKind.Throw: case NodeKind.Break: case NodeKind.Continue: case NodeKind.Debugger:
                case NodeKind.ClassField: case NodeKind.ClassStatic: case NodeKind.SuperInitializer: break;
                default: throw Error(n, "Unsupported statement " + n.kind);
            }
        }
        void CollectPattern(int id)
        {
            var pattern = N(id);
            if (pattern.kind != NodeKind.Destructure) throw Error(pattern, "Expected binding pattern");
            for (int child = pattern.children; child != 0; child = N(child).next)
            {
                var binding = N(child);
                if (binding.kind == NodeKind.Undefined) continue;
                if (binding.kind != NodeKind.Binding) throw Error(binding, "Expected destructuring binding");
                if (binding.symbol != 0)
                {
                    var descriptor = owner.captures.Declarations[child];
                    if (descriptor.IsParameter) parameterSymbols.Add(binding.symbol);
                    if (owner.StaticBindingType(binding.symbol) == null) Slot(descriptor.Storage, descriptor.IsVar);
                }
                if (binding.right != 0) CollectPattern(binding.right);
            }
        }
        int readOnlyThis;

        public void Emit()
        {
            using var functionSource = AtSource(function ?? default);
            Value? entryRoot = null;
            bool returnEnvironment = owner.captures.Enabled || !owner.NoDynamic;
            int structReceiver = 0;
            if (function is {} f)
            {
                returnLabel = Label();
                // A struct instance method already receives its caller's address as argument zero.
                if (C.DotnetMemberBodies.TryGetValue(f.symbol, out MlirMethodExport member) &&
                    member.InstanceType > 0 && C.DotnetClasses[member.InstanceType - 1].IsStruct)
                {
                    structReceiver = N(f.children).symbol;
                    if (member.ReadOnlyReceiver) readOnlyThis = structReceiver;
                }
                foreach (var p in owner.Parameters(f))
                {
                    if (owner.captures.PlainClasses.Receivers.ContainsKey(p.symbol)) continue;
                    parameterSymbols.Add(p.symbol);
                    var slot = p; slot.constant = false; slot.third = slot.right = 0;
                    Slot(slot);
                    if (p.right != 0) CollectPattern(p.right);
                }
                Collect(f.left);
                bool privateBody = !C.DotnetOwners.ContainsKey(f.symbol) &&
                    (IsVoidTypedBody || owner.captures.PlainClasses.Methods.Contains(f.symbol) ||
                     owner.IsModuleLocalArrow(f.symbol) || owner.captures.DirectStringMapFunctions.Contains(f.symbol));
                owner.module.Append(privateBody ? "  func.func private @" : "  func.func @")
                    .Append(owner.FunctionName(f)).Append('(')
                    .Append(string.Join(", ", ExecutorCaptureParameters().Concat(owner.captures.Enabled ? ["%parent_environment: !tsnet.value"] : [])
                        .Concat(DelegateReceiver(f))
                        .Concat(ClosureParameters())
                        .Concat(LocalArrowParameters(f))
                        .Concat(owner.Parameters(f).Select(p => p.symbol == structReceiver
                            ? $"%s{p.symbol}: {ReceiverSlotType(p.symbol)}" : $"%a{p.symbol}: {owner.ParameterType(p)}"))
                        .Concat(RegExpCaptureParameters(f))
                        .Concat(owner.IgnoredCallbackAbiTypes(f).Select((type, index) => $"%ignored{index}: {type}"))))
                    .Append(')');
                if (!IsVoidTypedBody && !owner.voidBodies.Contains(f.symbol)) owner.module.Append(" -> ").Append(owner.AbiType(f));
                owner.module.AppendLine(" {");
            }
            else
            {
                for (int id = C.statements; id != 0; id = N(id).next) Collect(id);
                owner.module.AppendLine(returnEnvironment ? "  func.func @__tsnet_initialize() -> !tsnet.value {" :
                    "  func.func @__tsnet_initialize() {");
            }
            Line("%zero_index = arith.constant 0 : index");
            if (function is {} visitorOwner && owner.captures.VisitorStates.TryGetValue(visitorOwner.symbol, out var visitorPlan))
            {
                var state = VisitorState();
                Line($"{state.Name} = \"tsnet.clr_record_new\"() : () -> {state.Type}");
                int receiverSymbol = owner.ReceiverSymbol(visitorOwner);
                if (visitorPlan.State.TryGetValue(receiverSymbol, out var receiverField))
                {
                    var receiver = N(visitorOwner.fourth);
                    WriteClrField(state, receiverField, new($"%a{receiverSymbol}", owner.ParameterType(receiver)), receiver);
                }
            }
            foreach (var slot in slots)
            {
                if (slot.Key == structReceiver) continue;
                if (IsManagedReference(slot.Key))
                {
                    if (!parameterSymbols.Contains(slot.Key))
                        Line($"%s{slot.Key} = \"tsnet.local\"() : () -> {C.DotnetTypes[slot.Key]}");
                    continue;
                }
                if (HasReceiverSlot(slot.Key))
                {
                    Line($"%s{slot.Key} = \"tsnet.local\"() : () -> {ReceiverSlotType(slot.Key)}");
                    continue;
                }
                if (Captured(slot.Key) || owner.captures.ElidedCatchBindings.Contains(slot.Key) ||
                    owner.captures.StringOrRegExpParameters.Contains(slot.Key) ||
                    IsPrimitiveParameter(slot.Key) && !owner.captures.LocalArrowCells.ContainsKey(slot.Key) ||
                    owner.captures.NumberStringIterationBindings.Contains(slot.Key) ||
                    owner.captures.PrimitiveLocals.Contains(slot.Key) || owner.captures.PrimitiveIndexLocals.Contains(slot.Key)) continue;
                if (Wide(C.DotnetTypes.GetValueOrDefault(slot.Key)) ||
                    MlirClrType.PointerElement(C.DotnetTypes.GetValueOrDefault(slot.Key)) != null ||
                    IsClrVector(C.DotnetTypes.GetValueOrDefault(slot.Key)) ||
                    MlirClrType.RectangularRank(C.DotnetTypes.GetValueOrDefault(slot.Key)) > 0)
                {
                    Line($"%s{slot.Key} = memref.alloca() : memref<1x{C.DotnetTypes[slot.Key]}>");
                    continue;
                }
                if (owner.captures.FixedViewArrayBindings.ContainsKey(slot.Key) ||
                    owner.captures.RawStringArrayBindings.Contains(slot.Key) ||
                    owner.captures.TypedArrayBindings.GetValueOrDefault(slot.Key) == MlirCapturePlan.RawNumberStringArrayStorage ||
                    owner.captures.VisitorStateFields.ContainsKey(slot.Key)) continue;
                if (owner.captures.LocalArrowArrayReferences.Contains(slot.Key))
                {
                    Line($"%s{slot.Key} = \"tsnet.local\"() : () -> {LocalArrayReferenceType(slot.Value)}");
                    continue;
                }
                if (owner.captures.LocalArrowCells.ContainsKey(slot.Key))
                {
                    Line($"%s{slot.Key} = \"tsnet.local\"() : () -> memref<1x{LocalArrowCaptureType(slot.Value)}>");
                    continue;
                }
                Line($"%s{slot.Key} = \"tsnet.local\"() : () -> memref<1x{owner.StorageType(slot.Value)}>");
                if (Paired(owner.StorageType(slot.Value))) Line($"%d{slot.Key} = \"tsnet.local\"() : () -> memref<1xi1>");
                AllocateRegExpCaptureOverrides(slot.Key);
            }
            AllocateSwitchBindings();
            foreach (int scope in frameSlots) Line($"%e{scope} = \"tsnet.local\"() : () -> memref<1x!tsnet.value>");
            if (function is {} fn)
            {
                LoadDelegateParents(fn.symbol);
                EnterDelegateScope(FunctionId);
                InitializeLocalArrowCaptures(fn);
                if (owner.captures.Enabled)
                {
                    environment = new("%parent_environment", "!tsnet.value");
                    EnterScope(FunctionId);
                }
                foreach (var p in owner.Parameters(fn))
                {
                    if (p.symbol == structReceiver || IsManagedReference(p.symbol))
                    {
                        initialized.Add(p.symbol);
                        continue;
                    }
                    if (owner.captures.EmptyOptionParameters.Contains(p.symbol)) continue;
                    using var parameterSource = AtSource(p.left != 0 ? N(p.left) : p);
                    var argument = Unpack(new($"%a{p.symbol}", owner.ParameterType(p)));
                    if (owner.captures.RegexCallbackParameters.Contains(p.symbol))
                        argument = argument with { Defined = null };
                    if (owner.captures.DelegateFields.ContainsKey(p.symbol))
                    {
                        WriteDelegateField(p, argument);
                        initialized.Add(p.symbol);
                        continue;
                    }
                    if (owner.captures.PlainClasses.Receivers.ContainsKey(p.symbol) ||
                        owner.captures.StringOrRegExpParameters.Contains(p.symbol) ||
                        IsPrimitiveParameter(p.symbol) && !owner.captures.LocalArrowCells.ContainsKey(p.symbol))
                    {
                        packedValues.Add(p.symbol, argument);
                        continue;
                    }
                    if (p.left != 0 && !owner.exportDefaults.ContainsKey(p.symbol) && !owner.captures.HasScheduledCallbackDefault(p))
                    {
                        var missing = owner.captures.OptionalOwnedArrayParameters.Contains(p.symbol) ? Not(OwnedArrayPresent(argument))
                            : owner.captures.LocalArrayDefaults.Contains(p.symbol) ? ScalarArrayIsMissing(argument)
                            : owner.captures.PlainClasses.DefaultRecordParameters.Contains(p.symbol) ? RecordsEqual(argument, MissingRecord(argument.Type))
                            : Paired(argument.Type) ? Not(Defined(argument))
                            : Call("__tsnet_is_undefined", "i1", argument);
                        // The present arm is known defined by the default's
                        // undefined-only test, even when the argument flag is
                        // unknown at compile time.
                        argument = Merge(missing, () => Expression(p.left), () => argument with { Defined = null }, p);
                    }
                    Store(p.symbol, argument, initialize: true); initialized.Add(p.symbol);
                    if (p.right != 0)
                    {
                        if (owner.captures.PlainClasses.RecordPatterns.TryGetValue(p.right, out var fields))
                            BindRecordPattern(fields, argument, owner.captures.PlainClasses.NullableRecordBindings.Contains(p.symbol));
                        else BindingPattern(p.right, Convert(argument, "!tsnet.value", p));
                    }
                }
                if (owner.captures.Enabled) EnterScope(-FunctionId, parameterFrame: Environment());
                InitializeVars();
                if (owner.stableFactoryCaptures.TryGetValue(fn.symbol, out var stableCaptures))
                    foreach (int symbol in stableCaptures)
                        stableCaptureValues.Add(symbol, Call("__tsnet_frame_read_slot", "!tsnet.value", Environment(),
                            Integer(symbol), Integer(owner.captures.CellSlots[symbol])));
                if (owner.loopConstReads.TryGetValue(fn.symbol, out var reads)) {
                    bool probeForwarded = reads.Any(owner.forwardedClosureTargets.ContainsKey);
                    foreach (int symbol in reads) {
                        var cached = Call("__tsnet_frame_cache_const", "!tsnet.value", Environment(),
                            Integer(symbol), Integer(owner.captures.CellSlots[symbol]));
                        cachedConsts.Add(symbol, cached);
                        if (probeForwarded && !owner.forwardedClosureTargets.ContainsKey(symbol))
                            forwardedConstMisses.Add(symbol, Call("__tsnet_const_cache_miss", "i1", cached));
                        bool numberOnly = owner.numericClosureTargets.TryGetValue(symbol, out var closure);
                        if (numberOnly || owner.forwardedClosureTargets.TryGetValue(symbol, out closure)) {
                            string adapter = owner.FunctionName(closure) + "_" +
                                ArgumentAdapterName(owner.ArgumentAdapter(closure)) + "_adapter";
                            var captured = Instruction($"\"tsnet.known_closure_environment\"({cached.Name}) " +
                                $"{{adapter = @{adapter}}} : (!tsnet.value) -> !tsnet.value", "!tsnet.value");
                            knownClosures.Add(symbol, (captured, Call("__tsnet_nullish", "i1", captured)));
                        }
                    }
                }
                HoistRawNumberStringArrays();
                Statement(fn.left);
                if (IsVoidTypedBody)
                {
                    if (!terminated) Jump(returnLabel);
                    Mark(returnLabel);
                    Line("return");
                    owner.module.AppendLine("  }");
                    return;
                }
                if (!terminated)
                {
                    EmitReturn(fn);
                }
                if (owner.voidBodies.Contains(fn.symbol))
                {
                    Mark(returnLabel);
                    Line("return");
                    owner.module.AppendLine("  }");
                    return;
                }
                if (IsManagedReference(fn.symbol))
                {
                    owner.module.AppendLine("  }");
                    return;
                }
                // Merge scalar payloads and flags before packing the ABI.
                // Inlining can then expose those separate values to stock
                // constant propagation, including functions with many returns.
                var returned = new Value("%v" + nextValue++, owner.StorageType(fn));
                if (Paired(returned.Type))
                    returned = returned with { Defined = "%v" + nextValue++ };
                owner.module.Append("  ^").Append(returnLabel).Append('(').Append(returned.Name).Append(": ").Append(returned.Type);
                if (returned.Defined != null) owner.module.Append(", ").Append(returned.Defined).Append(": i1");
                owner.module.AppendLine("):");
                if (returned.Defined != null)
                    returned = owner.AbiType(fn) is "f64" or "i1" or "!tsnet.string"
                        ? ClrArgument(returned, owner.AbiType(fn), fn) : Pack(returned);
                Line($"return {returned.Name} : {returned.Type}"); terminated = true;
            }
            else
            {
                if (owner.captures.Enabled)
                {
                    EnterScope(0, parent: Undefined());
                    entryRoot = Environment();
                    foreach (var global in owner.captures.RootFunctions.Values)
                        if (!owner.captures.ElidedRootCallbackValues.Contains(global.symbol))
                            Store(global.symbol, CreateFunction(global, get_symbol(global.symbol, C).function, Environment()), initialize: true);
                }
                foreach (int symbol in owner.captures.StaticBindings.Keys.Concat(owner.captures.StaticRecordBindings.Keys)
                    .Concat(owner.captures.StaticCallbacks)
                    .Concat(owner.captures.StaticWeakMapLists)
                    .Concat(owner.captures.ModuleArrows.Keys)
                    .Concat(owner.captures.ModuleFunctionAliases.Keys)
                    .Concat(owner.captures.TypedMicrotaskAliases.Where(alias => alias.Value).Select(alias => alias.Key))
                    .Concat(owner.captures.OwnedArrayConstructorAliases)
                    .Concat(owner.captures.PlainClasses.ModuleLists)
                    .Concat(owner.captures.PlainClasses.ModuleTupleMaps)
                    .Concat(owner.captures.PlainClasses.Instances.Keys)
                    .Concat(owner.captures.PlainClasses.ClassDeclarations.Values))
                    Line($"\"tsnet.static_reset\"() {{slot = \"{symbol}\"}} : () -> ()");
                foreach (int symbol in owner.captures.StaticBindings.Keys)
                {
                    if (!DeferredClrReference(symbol)) continue;
                    if (IsVar(Binding(symbol))) DeclareMissingClrReference(symbol);
                    else Line($"\"tsnet.static_reset\"() {{slot = \"assigned_{symbol}\"}} : () -> ()");
                }
                InitializeVars();
                HoistRawNumberStringArrays();
                for (int id = C.statements; id != 0; id = N(id).next) Statement(id);
                if (!terminated)
                {
                    if (returnEnvironment)
                    {
                        var root = entryRoot ?? Undefined();
                        Line($"return {root.Name} : !tsnet.value");
                    }
                    else Line("return");
                    terminated = true;
                }
            }
            owner.module.AppendLine("  }");
            if (function == null)
            {
                owner.module.AppendLine("  func.func @__tsnet_body() {");
                owner.module.AppendLine(returnEnvironment
                    ? "    %environment = func.call @__tsnet_initialize() : () -> !tsnet.value"
                    : "    func.call @__tsnet_initialize() : () -> ()");
                owner.module.AppendLine("    return");
                owner.module.AppendLine("  }");
            }
        }
        void Ready(Node node)
        {
            if (function is Node fn && owner.captures.DelegateMethods.TryGetValue(fn.symbol, out int creator) &&
                owner.captures.DelegateFields.TryGetValue(node.symbol, out int scope) &&
                (scope == creator || owner.captures.DelegateParents.GetValueOrDefault(creator)?.Contains(scope) == true)) return;
            if (ClosureMethod?.State.ContainsKey(node.symbol) == true || HasLocalArrowCellParameter(node.symbol) ||
                HasLocalArrayReferenceParameter(node.symbol)) return;
            if (Captured(node.symbol) || owner.StaticBindingType(node.symbol) != null ||
                owner.captures.PlainClasses.Instances.ContainsKey(node.symbol) ||
                switchBindings.ContainsKey(node.symbol)) return;
            if (!slots.ContainsKey(node.symbol) || !initialized.Contains(node.symbol))
                throw Error(node, "Binding is captured, global, uninitialized or used before its declaration");
        }
        Value Read(Node node)
        {
            if (owner.captures.DelegateFields.ContainsKey(node.symbol))
            {
                Ready(node);
                return ReadDelegateField(node.symbol);
            }
            if (IsManagedReference(node.symbol))
            {
                Ready(node);
                return ManagedReference(node);
            }
            if (IsImportedClass(node.symbol) && Captured(node.symbol)) throw Error(node, "Unsupported captured CLR instance");
            if (owner.captures.IsOmittedOptionBinding(node.symbol)) return Undefined();
            if (owner.captures.EmptyOptionParameters.Contains(node.symbol) || owner.captures.EmptyOptionLocals.Contains(node.symbol))
                throw RejectTyped(node, "An empty options object needs a runtime value here");
            if (ClosureMethod is { } closure)
            {
                var receiver = ClosureReceiver(closure);
                if (node.symbol == closure.Self) return receiver;
                if (closure.State.TryGetValue(node.symbol, out var field)) return ReadClosureField(receiver, field);
            }
            if (owner.captures.VisitorStateFields.TryGetValue(node.symbol, out var visitorField))
            {
                Ready(node);
                return ReadClrField(VisitorState(), visitorField);
            }
            if (owner.captures.PlainClasses.Instances.TryGetValue(node.symbol, out var fields))
            {
                string classType = owner.PlainClassType(fields);
                return Instruction($"\"tsnet.static_read\"() {{slot = \"{node.symbol}\"}} : () -> {classType}", classType);
            }
            if (owner.StaticBindingType(node.symbol) is { } staticType)
                return Unpack(Instruction($"\"tsnet.static_read\"() {{slot = \"{node.symbol}\"}} : () -> {staticType}", staticType));
            if (owner.captures.LocalArrowCells.TryGetValue(node.symbol, out var cellField))
                return ReadClrField(ReadLocalArrowCell(node), cellField);
            if (owner.captures.LocalArrowArrayReferences.Contains(node.symbol))
            {
                Ready(node);
                var slot = LocalArrayReference(node);
                return Instruction($"memref.load {slot.Name}[%zero_index] : {slot.Type}", owner.StorageType(node));
            }
            if (HasReceiverSlot(node.symbol))
            {
                if (Captured(node.symbol)) throw Error(node, "Cannot capture a CLR struct or open type parameter");
                Ready(node);
                string receiverSlot = ReceiverSlotType(node.symbol);
                string element = MlirClrType.ReferenceElement(receiverSlot);
                return ReadElement(Instruction($"memref.load %s{node.symbol}[%zero_index] : {receiverSlot}", element));
            }
            if (packedValues.TryGetValue(node.symbol, out var packed)) return packed;
            if (owner.captures.FixedViewArrayBindings.ContainsKey(node.symbol))
            {
                Ready(node);
                return fixedViewValues[node.symbol];
            }
            if (owner.captures.RawStringArrayBindings.Contains(node.symbol))
            {
                Ready(node);
                return rawStringValues[node.symbol];
            }
            if (owner.captures.TypedArrayBindings.GetValueOrDefault(node.symbol) == MlirCapturePlan.RawNumberStringArrayStorage)
            {
                Ready(node);
                return rawNumberStringValues[node.symbol];
            }
            if (stableCaptureValues.TryGetValue(node.symbol, out var stable)) return ProducerResult(stable, Binding(node.symbol));
            if (function is { } fn && owner.constantCaptures.TryGetValue(fn.symbol, out var constants) &&
                constants.TryGetValue(node.symbol, out int literal)) return Expression(literal);
            // The checked frontend uses unbound namespace names for a few
            // proven builtin members (log, now and hasOwn), rather than a
            // BuiltinNamespace node. Ordinary unbound names remain errors.
            if (node.symbol == 0 && owner.Text(node.name) is "console" or "performance" or "Object")
                return BuiltinNamespace(owner.Text(node.name));
            if (Captured(node.symbol))
            {
                if (owner.numericCells.Contains(node.symbol))
                    return Unpack(Call("__tsnet_frame_read_number_slot", "!tsnet.number", Environment(), Integer(node.symbol), Integer(owner.captures.CellSlots[node.symbol])));
                var capturedValue = cachedConsts.TryGetValue(node.symbol, out var cached)
                    ? Call("__tsnet_frame_read_cached_const", "!tsnet.value", cached, Environment(), Integer(node.symbol), Integer(owner.captures.CellSlots[node.symbol]))
                    : Call("__tsnet_frame_read_slot", "!tsnet.value", Environment(), Integer(node.symbol), Integer(owner.captures.CellSlots[node.symbol]));
                return ProducerResult(capturedValue, Binding(node.symbol));
            }
            Ready(node);
            CheckSwitchBinding(node.symbol);
            string type = owner.StorageType(slots[node.symbol]);
            var value = Instruction($"memref.load %s{node.symbol}[%zero_index] : memref<1x{type}>", type);
            if (owner.captures.BitwiseIntegerLocals.Contains(node.symbol))
                return FromInt32(value, unsigned: false);
            if (Paired(type) && !definedLoopLocals.Contains(node.symbol) &&
                !owner.captures.DefinedStringReadLocals.Contains(node.symbol) &&
                !owner.captures.InferredNumericLocals.Contains(node.symbol))
                value = value with { Defined = Instruction($"memref.load %d{node.symbol}[%zero_index] : memref<1xi1>", "i1").Name };
            return value;
        }
        string ReceiverSlotType(int symbol) => MlirClrType.Reference(C.DotnetTypes[symbol]);
        bool HasReceiverSlot(int symbol) => C.DotnetTypes.TryGetValue(symbol, out string type) &&
            (MlirClrType.IsGenericSlot(type) || MlirClrType.StructIndex(type) != 0);
        bool IsImportedClass(int symbol) => MlirClrType.ImportIndex(C.DotnetTypes.GetValueOrDefault(symbol)) > 0;

        bool DeferredClrReference(int symbol) => IsImportedClass(symbol) &&
            owner.captures.StaticBindings.ContainsKey(symbol) && (IsVar(Binding(symbol)) || MissingInitializer(Binding(symbol)));

        void DeclareMissingClrReference(int symbol)
        {
            Value absent = Boolean(false);
            Line($"\"tsnet.static_initialize\"({absent.Name}) {{slot = \"assigned_{symbol}\"}} : (i1) -> ()");
        }

        int ClrUndefinedComparison(Node node)
        {
            if (owner.Op(node) is not ("===" or "!==")) return 0;
            Node left = N(node.left), right = N(node.right);
            if (left.kind == NodeKind.Undefined) (left, right) = (right, left);
            return left.kind == NodeKind.Name && right.kind == NodeKind.Undefined && right.left == 0 &&
                IsImportedClass(left.symbol) ? left.symbol : 0;
        }

        Value Store(int symbol, Value value, bool initialize = false)
        {
            Node binding = Binding(symbol);
            if (owner.captures.DelegateFields.ContainsKey(symbol)) return WriteDelegateField(binding, value);
            if (IsManagedReference(symbol)) throw Error(binding, "Cannot rebind a CLR reference");
            if (HasReceiverSlot(symbol))
            {
                if (Captured(symbol)) throw Error(binding, "Cannot capture a CLR struct or open type parameter");
                if (!initialize) CheckSwitchBinding(symbol);
                Value item = Expect(value, C.DotnetTypes[symbol], binding);
                StoreVectorElement(new($"%s{symbol}", ReceiverSlotType(symbol)), new("%zero_index", "index"), item);
                if (initialize && switchBindings.ContainsKey(symbol)) SetSwitchBindingReady(symbol, Boolean(true));
                return item;
            }
            if (IsImportedClass(symbol) && Captured(symbol)) throw Error(binding, "Unsupported captured CLR instance");
            if (Captured(symbol) && IsClrVector(C.DotnetTypes.GetValueOrDefault(symbol)))
                throw Error(binding, "Cannot capture a CLR vector binding");
            if (owner.captures.NumericArrayLocals.Contains(symbol) && (value.Type != "f64" || value.Addition != null))
                throw RejectTyped(binding, "The numeric array local requires a numeric value");
            if (owner.captures.PlainClasses.Instances.TryGetValue(symbol, out var record))
            {
                string recordType = owner.PlainClassType(record);
                value = Convert(value, recordType, binding);
                string operation = initialize ? "static_initialize" : "static_write";
                Line($"\"tsnet.{operation}\"({value.Name}) {{slot = \"{symbol}\"}} : ({recordType}) -> ()");
                return value;
            }
            string type = owner.StorageType(binding);
            if (C.DotnetExactSignatures.GetValueOrDefault(symbol) == "float")
                value = ClrArgument(value, "float", binding);
            if (C.DotnetTypes.GetValueOrDefault(symbol) == "i32")
            {
                if (value.Type != "i32") value = NumericValue(Convert(value, "f64", binding), binding);
                string signature = C.DotnetExactSignatures.GetValueOrDefault(symbol);
                value = ExplicitInteger(NarrowInteger(ToInt32(value), signature), signature);
            }
            if (owner.captures.BitwiseIntegerLocals.Contains(symbol) || type == "i32" && value.ExplicitInt)
            {
                var integer = value.Int32Source != null ? new Value(value.Int32Source, "i32") :
                    value.Type == "i32" ? value : ToInt32(value.Type == "f64" ? value : Convert(value, "f64", binding));
                if (!initialize) Ready(binding);
                Line($"memref.store {integer.Name}, %s{symbol}[%zero_index] : memref<1xi32>");
                return value.ExplicitInt ? value : FromInt32(integer, unsigned: false);
            }
            value = type == PrimitiveValueStorage && owner.captures.MutableNullableStringLocals.Contains(symbol)
                ? PackPrimitive(value, binding) : Convert(value, type, binding);
            if (owner.captures.FixedViewArrayBindings.ContainsKey(symbol))
            {
                if (!initialize) throw Error(binding, "Cannot reassign a fixed view array");
                fixedViewValues[symbol] = value;
                return value;
            }
            if (owner.captures.RawStringArrayBindings.Contains(symbol))
            {
                if (!initialize) throw Error(binding, "Cannot reassign a raw string array");
                rawStringValues[symbol] = value;
                return value;
            }
            if (owner.captures.TypedArrayBindings.GetValueOrDefault(symbol) == MlirCapturePlan.RawNumberStringArrayStorage)
            {
                if (!initialize) throw Error(binding, "Cannot reassign a raw mixed array");
                rawNumberStringValues[symbol] = value;
                return value;
            }
            if (ClosureMethod is { } closure && closure.State.TryGetValue(symbol, out var field))
            {
                WriteClosureField(ClosureReceiver(closure), field, value, binding);
                return value;
            }
            if (owner.captures.VisitorStateFields.TryGetValue(symbol, out var visitorField))
            {
                if (!initialize) Ready(binding);
                WriteClrField(VisitorState(), visitorField, value, binding);
                return value;
            }
            if (owner.captures.LocalArrowCells.TryGetValue(symbol, out var cellField))
            {
                StoreLocalArrowCell(binding, cellField, value, initialize);
                return value;
            }
            if (owner.StaticBindingType(symbol) is { } staticType)
            {
                if (staticType == "!tsnet.string" && value.Defined != null)
                    value = ProveString(value, Defined(value));
                if (DeferredClrReference(symbol))
                {
                    // The presence bit checks declaration order, while the reference
                    // slot remains uninitialized until its first assignment.
                    Value present = Boolean(true);
                    Line($"\"tsnet.static_write\"({present.Name}) {{slot = \"assigned_{symbol}\"}} : (i1) -> ()");
                    initialize = true;
                }
                var stored = staticType == type ? value : Pack(value);
                string operation = initialize ? "static_initialize" : "static_write";
                Line($"\"tsnet.{operation}\"({stored.Name}) {{slot = \"{symbol}\"}} : ({staticType}) -> ()");
                return value;
            }
            if (Captured(symbol))
            {
                if (owner.numericCells.Contains(symbol)) {
                    Effect("__tsnet_frame_write_number_slot", Environment(), Integer(symbol), Integer(owner.captures.CellSlots[symbol]), Pack(value), Boolean(initialize));
                    return value;
                }
                Effect("__tsnet_frame_write_slot", Environment(), Integer(symbol), Integer(owner.captures.CellSlots[symbol]), Convert(value, "!tsnet.value", binding), Boolean(initialize));
                return value;
            }
            if (!initialize) CheckSwitchBinding(symbol);
            WriteLocal(symbol, value);
            if (initialize && switchBindings.ContainsKey(symbol)) SetSwitchBindingReady(symbol, Boolean(true));
            return value;
        }
        void WriteLocal(int symbol, Value value)
        {
            if (owner.captures.LocalArrowArrayReferences.Contains(symbol))
            {
                var slot = LocalArrayReference(Binding(symbol));
                Line($"memref.store {value.Name}, {slot.Name}[%zero_index] : {slot.Type}");
                return;
            }
            Line($"memref.store {value.Name}, %s{symbol}[%zero_index] : memref<1x{value.Type}>");
            if (Paired(value.Type)) Line($"memref.store {Defined(value).Name}, %d{symbol}[%zero_index] : memref<1xi1>");
            ResetRegExpCaptureOverrides(symbol);
        }
        void EmitReturn(Node fn, Value? returned = null)
        {
            if (protectedScope == null && owner.voidBodies.Contains(fn.symbol))
            {
                EmitVoidReturn();
                return;
            }
            Value value = Convert(returned ?? MissingReturn(fn), owner.StorageType(fn), fn);
            if (C.DotnetExactSignatures.GetValueOrDefault(fn.symbol) == "float") value = ClrArgument(value, "float", fn);
            if (value.Type == "i32") value = NarrowInteger(value, C.DotnetExactSignatures.GetValueOrDefault(fn.symbol));
            if (owner.captures.DirectStringMapFunctions.Contains(fn.symbol) && (value.Defined != null || value.Missing))
                throw RejectTyped(fn, "The mapped string may be undefined");
            if (protectedScope != null)
            {
                protectedScope.Returns = true;
                YieldCompletion(Integer(1), Convert(value, "!tsnet.value", fn)); return;
            }
            BranchToReturn(value);
        }
        void BranchToReturn(Value value)
        {
            if (ReturnThroughProtectedRegion(value)) return;
            string arguments = Paired(value.Type)
                ? $"{value.Name}, {Defined(value).Name} : {value.Type}, i1"
                : $"{value.Name} : {value.Type}";
            Line($"cf.br ^{returnLabel}({arguments})"); terminated = true;
        }
        void YieldCompletion(Value code, Value payload)
        {
            Line($"\"tsnet.yield\"({code.Name}, {payload.Name}) : (i32, !tsnet.value) -> ()"); terminated = true;
        }
        void AbruptJump(int target, bool continuing, Node source)
        {
            if (!loops.TryGetValue(target, out var loop)) throw Error(source, "Unsupported jump target");
            if (!continuing) breakEdges.Add(target);
            else if (loop.Continue == null) throw Error(source, "Switch is not a continue target");
            ProtectedScope scope = protectedScope ?? typedJumps;
            if (scope != null && scope.OutsideTargets.Contains((target, continuing)))
            {
                (int, bool) key = (target, continuing);
                if (!exitCodes.TryGetValue(key, out int code)) exitCodes.Add(key, code = exitCodes.Count + 2);
                scope.Exits[code] = key;
                if (scope.JumpSlot == null) YieldCompletion(Integer(code), Undefined());
                else
                {
                    Line($"memref.store {Integer(code).Name}, {scope.JumpSlot}[%zero_index] : memref<1xi32>");
                    LeaveProtected();
                    terminated = true;
                }
            }
            else Jump(continuing ? loop.Continue : loop.Break);
        }
        Completion ProtectedRegion(int statement, ProtectedScope scope, Value? exception = null)
            => ProtectedRegion(() => Statement(statement), scope, exception);
        Completion ProtectedRegion(Action body, ProtectedScope scope, Value? exception = null)
        {
            string result = "%v" + nextValue++;
            var previous = (protectedScope, environment, environmentSlot, initialized, caughtValue);
            protectedScope = scope; initialized = new(initialized);
            Line(result + ":2 = \"tsnet.try\"() ({"); terminated = false;
            try
            {
                if (exception != null) caughtValue = Call("__tsnet_caught", "!tsnet.value", exception.Value);
                body();
                if (!terminated) YieldCompletion(Integer(0), Undefined());
            }
            finally { (protectedScope, environment, environmentSlot, initialized, caughtValue) = previous; }
            Line("}) : () -> (i32, !tsnet.value)"); terminated = false;
            return new(new(result + "#0", "i32"), new(result + "#1", "!tsnet.value"));
        }
        Value CompletionIs(Completion completion, int code)
        {
            var tag = Integer(code);
            return Instruction($"arith.cmpi eq, {completion.Code.Name}, {tag.Name} : i32", "i1");
        }
        void TryStatement(Node node)
        {
            var scope = new ProtectedScope(loops.Keys);
            var completion = ProtectedRegion(node.left, scope);
            if (node.right != 0)
            {
                var failed = CompletionIs(completion, -1);
                string handle = Label(), bypass = Label(), merge = Label();
                Line($"cf.cond_br {failed.Name}, ^{handle}, ^{bypass}");
                Mark(handle);
                var handled = ProtectedRegion(node.right, scope, completion.Payload);
                Line($"cf.br ^{merge}({handled.Code.Name}, {handled.Payload.Name} : i32, !tsnet.value)");
                Mark(bypass);
                Line($"cf.br ^{merge}({completion.Code.Name}, {completion.Payload.Name} : i32, !tsnet.value)");
                string code = "%v" + nextValue++, payload = "%v" + nextValue++;
                owner.module.AppendLine($"  ^{merge}({code}: i32, {payload}: !tsnet.value):"); terminated = false;
                completion = new(new(code, "i32"), new(payload, "!tsnet.value"));
            }
            Statement(node.third);
            if (terminated) return; // A finalizer replaces the pending completion.
            DispatchCompletion(completion, scope, node);
        }
        void DispatchCompletion(Completion completion, ProtectedScope scope, Node node)
        {
            void Dispatch(int code, Action action)
            {
                var matches = CompletionIs(completion, code); string yes = Label(), next = Label();
                Line($"cf.cond_br {matches.Name}, ^{yes}, ^{next}");
                Mark(yes); action(); Mark(next);
            }
            Dispatch(-1, () =>
            {
                Effect("__tsnet_rethrow", completion.Payload);
                // Rethrow never returns; keep the MLIR CFG explicitly terminated.
                Operation($"\"tsnet.throw\"({completion.Payload.Name}) : (!tsnet.value) -> ()"); terminated = true;
            });
            if (scope.Returns) Dispatch(1, () => EmitReturn(function.Value, completion.Payload));
            DispatchJumps(completion.Code, scope, node);
        }

        void DispatchJumps(Value code, ProtectedScope scope, Node node)
        {
            foreach ((int tag, (int target, bool continuing)) in scope.Exits)
            {
                Value matches = Instruction($"arith.cmpi eq, {code.Name}, {Integer(tag).Name} : i32", "i1");
                string yes = Label(), next = Label();
                Line($"cf.cond_br {matches.Name}, ^{yes}, ^{next}");
                Mark(yes);
                AbruptJump(target, continuing, node);
                Mark(next);
            }
        }
        void BindingPattern(int id, Value source)
        {
            var pattern = N(id);
            if (pattern.kind != NodeKind.Destructure) throw Error(pattern, "Expected destructuring pattern");
            var state = Call("__tsnet_destructure_start", "!tsnet.value", source, Boolean(pattern.constant));
            void Bind()
            {
                for (int child = pattern.children; child != 0; child = N(child).next)
                {
                    var binding = N(child);
                    if (binding.kind == NodeKind.Undefined)
                    {
                        if (pattern.constant) throw Error(binding, "Object patterns cannot contain elisions");
                        Call("__tsnet_destructure_skip", "!tsnet.value", state); continue;
                    }
                    if (binding.kind != NodeKind.Binding) throw Error(binding, "Expected destructuring element");
                    bool assignment = owner.Text(binding.name) == "$assignment";
                    var key = pattern.constant && !binding.constant
                        ? Convert(Call("__tsnet_property_key", "!tsnet.string", Convert(Expression(binding.third), "!tsnet.value", binding)), "!tsnet.value", binding)
                        : Undefined();
                    Node? target = null; Reference? reference = null;
                    if (assignment && binding.fourth != 0)
                    {
                        var store = N(binding.fourth);
                        if (store.kind != NodeKind.Assign || owner.Op(store) != "=") throw Error(binding, "Unsupported assignment binding marker");
                        target = N(store.left);
                        if (target.Value.kind is NodeKind.Property or NodeKind.Index) reference = PropertyReference(target.Value);
                        else if (target.Value.kind != NodeKind.Name) throw Error(binding, "Unsupported destructuring assignment target");
                    }
                    var value = binding.constant
                        ? Call("__tsnet_destructure_rest", "!tsnet.value", state, Call(pattern.constant ? "__tsnet_object" : "__tsnet_array", "!tsnet.value"))
                        : Call("__tsnet_destructure_read", "!tsnet.value", state, key);
                    if (binding.left != 0)
                    {
                        value = Merge(Call("__tsnet_is_undefined", "i1", value), () =>
                        {
                            var initial = Convert(Expression(binding.left), "!tsnet.value", binding);
                            int symbol = binding.symbol != 0 ? binding.symbol : target is { kind: NodeKind.Name } named ? named.symbol : 0;
                            var expression = N(binding.left);
                            if (symbol != 0 && expression.kind == NodeKind.FunctionValue && owner.Text(get_symbol(expression.symbol, C).name).Length == 0)
                                initial = Call("__tsnet_name_function", "!tsnet.value", initial, Literal(get_symbol(symbol, C).name));
                            return initial;
                        }, () => value, binding);
                    }
                    if (binding.right != 0) BindingPattern(binding.right, value);
                    else if (target is {} assigned)
                    {
                        if (reference is {} captured) PropertyStore(captured, Convert(value, owner.StorageType(assigned), assigned), assigned);
                        else
                        {
                            Ready(assigned);
                            if (Binding(assigned.symbol).constant && !parameterSymbols.Contains(assigned.symbol)) throw Error(binding, "Cannot write a constant binding");
                            Store(assigned.symbol, value);
                        }
                    }
                    else if (binding.fourth != 0)
                        PropertyStore(PropertyReference(N(binding.fourth)), value, binding);
                    else
                    {
                        var declaration = owner.captures.Declarations[child];
                        Store(binding.symbol, value, initialize: !declaration.IsVar); initialized.Add(binding.symbol);
                    }
                }
            }
            if (pattern.constant) Bind();
            else
            {
                var scope = new ProtectedScope(loops.Keys);
                var completion = ProtectedRegion(Bind, scope);
                Effect("__tsnet_destructure_close", state, CompletionIs(completion, -1));
                DispatchCompletion(completion, scope, pattern);
                void MarkInitialized(int patternId)
                {
                    for (int child = N(patternId).children; child != 0; child = N(child).next)
                    {
                        var binding = N(child);
                        if (binding.symbol != 0) initialized.Add(binding.symbol);
                        if (binding.kind == NodeKind.Binding && binding.right != 0) MarkInitialized(binding.right);
                    }
                }
                MarkInitialized(id);
            }
        }
        void IterationStatement(int id, Node node)
        {
            if (node.third != 0) throw Error(node, "Async iteration is not implemented");
            int binding = node.left;
            var target = N(binding);
            if (target.kind == NodeKind.Block)
            {
                if (target.children == 0 || N(target.children).next != 0) throw Error(target, "Expected one iteration binding");
                binding = target.children; target = N(binding);
            }
            if (target.kind is not (NodeKind.Variable or NodeKind.Name or NodeKind.Property or NodeKind.Index or NodeKind.Destructure))
                throw Error(target, "Unsupported iteration target");
            bool keys = node.kind == NodeKind.ForIn;
            var previous = (environment, environmentSlot, initialized);
            initialized = new(initialized);
            bool lexical = EnterScope(id);
            var headFrame = lexical ? Environment() : default;
            var iterable = Expression(node.right);
            bool tupleMap = keys && owner.captures.PlainClasses.TupleMapIterations.Contains(id);
            bool byteRecord = keys && owner.captures.ByteRecordKeyLoops.Contains(id);
            if (tupleMap) iterable = TupleMapKeys(iterable);
            if (byteRecord) iterable = Call("__tsnet_byte_record_for_in_keys", StringArrayStorage, iterable);
            bool vector = !keys && IsVectorValue(iterable);
            if (vector || (!keys || tupleMap || byteRecord) && !lexical && target.kind == NodeKind.Variable &&
                (owner.captures.PlainClasses.RecordListIterations.Contains(id) ||
                 owner.captures.NumberStringIterations.Contains(id) ||
                 iterable.Type == NumericArrayStorage && owner.StorageType(target) == "f64" ||
                 iterable.Type == MlirCapturePlan.StringRowListStorage && owner.captures.StringRowIterations.Contains(id) ||
                 iterable.Type == StringArrayStorage && owner.StorageType(target) == "!tsnet.string" &&
                    (tupleMap || byteRecord || owner.captures.SupportsTypedArrayIteration(id, node, TypeKind.String, C)) ||
                 (iterable.Type == Uint32ArrayStorage || MlirCapturePlan.OwnedIntegerStorage(iterable.Type)) &&
                    owner.StorageType(target) == "f64" &&
                    owner.captures.SupportsTypedArrayIteration(id, node, TypeKind.Number, C)))
            {
                EmitTypedArrayForOf(id, node, target, iterable, Bind, vector, ownKeys: tupleMap || byteRecord);
                (environment, environmentSlot, initialized) = previous;
                return;
            }
            var state = Call("__tsnet_iteration_start", "!tsnet.value", Convert(iterable, "!tsnet.value", node), Boolean(keys));
            string next = Label(), body = Label(), exhausted = Label(), done = Label();
            loops.Add(id, (done, next));
            void Loop()
            {
                Jump(next); Mark(next);
                var more = Call("__tsnet_iteration_next", "i1", state);
                Line($"cf.cond_br {more.Name}, ^{body}, ^{exhausted}");
                Mark(body);
                Bind(Call("__tsnet_iteration_value", "!tsnet.value", state));
                Statement(node.fourth);
                if (!terminated) Jump(next);
                Mark(exhausted);
            }
            void Bind(Value value)
            {
                EnterDelegateScope(id);
                if (lexical) { environment = Call("__tsnet_frame_clone", "!tsnet.value", headFrame); environmentSlot = null; }
                if (target.kind == NodeKind.Destructure) BindingPattern(binding, value);
                else if (target.kind is NodeKind.Variable or NodeKind.Name)
                {
                    Store(target.symbol, value, initialize: target.kind == NodeKind.Variable && !IsVar(target));
                    initialized.Add(target.symbol);
                }
                else PropertyStore(PropertyReference(target), Convert(value, owner.StorageType(target), target), target);
            }
            try
            {
                if (keys) { Loop(); Jump(done); }
                else
                {
                    var scope = new ProtectedScope(loops.Keys);
                    scope.OutsideTargets.Remove((id, true));
                    var completion = ProtectedRegion(Loop, scope);
                    Effect("__tsnet_iteration_close", state, CompletionIs(completion, -1));
                    DispatchCompletion(completion, scope, node);
                    Jump(done);
                }
                Mark(done);
            }
            finally
            {
                loops.Remove(id); breakEdges.Remove(id);
                (environment, environmentSlot, initialized) = previous;
            }
        }
        Value BooleanNumber(Value value) =>
            Instruction($"arith.uitofp {value.Name} : i1 to f64", "f64") with { Defined = value.Defined };

        static bool IsNumericOperator(string op) =>
            op is "-" or "*" or "/" or "%" or "**" or "&" or "|" or "^" or "<<" or ">>" or ">>>";

        bool IsLogicalExpression(int id) => N(id) is { kind: NodeKind.Binary } node && owner.Op(node) is "&&" or "||";

        Value NumericLogicalOperand(int id, bool coerce = true)
        {
            var node = N(id);
            if (node.kind == NodeKind.Null) return Constant(0);
            if (node.kind == NodeKind.Undefined)
            {
                if (node.left != 0) DiscardExpression(node.left);
                return Constant(double.NaN);
            }
            var value = IsLogicalExpression(id) ? ExpressionCore(id, numericLogicalResult: true) : Expression(id);
            return coerce ? CoerceLogicalNumber(value, node) : value;
        }

        Value CoerceLogicalNumber(Value value, Node node)
        {
            if (value.Type == PrimitiveValueStorage) return Call("__tsnet_primitive_to_number", "f64", value);
            if (value.Type == "i1") value = BooleanNumber(value);
            return value.Type == "f64" ? NumericValue(value, node) : value;
        }

        Value ArithmeticOperand(int id, string op, bool unary = false)
        {
            // Numeric operators can coerce a boolean even when TypeScript needed
            // an assertion to allow the expression. Keep the boolean for addition
            // until we know whether it will be added or concatenated.
            bool numeric = unary || IsNumericOperator(op);
            bool addition = !unary && op == "+";
            if (!numeric && !addition && op is not ("<" or "<=" or ">" or ">=")) return Expression(id);
            if (numeric && owner.NoDynamic && IsLogicalExpression(id)) return NumericLogicalOperand(id);
            var assertion = N(id);
            bool assertedNumber = assertion.kind == NodeKind.Assert && owner.Op(assertion) == "as" &&
                get_type(assertion.type, C).kind == TypeKind.Number;
            int input = assertedNumber ? assertion.left : id;
            var operand = N(input);
            while (operand.kind == NodeKind.Assert && owner.Op(operand) == "as" &&
                get_type(operand.type, C).kind is TypeKind.Any or TypeKind.Unknown)
            {
                input = operand.left;
                operand = N(input);
            }
            if (numeric && ImmediateDate(operand)) return owner.NoDynamic ? DateTimestamp(operand) : Expression(input);
            if (!assertedNumber || get_type(operand.type, C).kind != TypeKind.Boolean &&
                (operand.kind != NodeKind.Name || owner.captures.ClosedScalarParameters.GetValueOrDefault(operand.symbol) != "i1"))
                return Expression(id);
            var value = Expression(input);
            if (!owner.NoDynamic && value.Type == "!tsnet.value") return value;
            if (value.Type != "i1") return Assertion(assertion, value);
            return addition ? value : BooleanNumber(value);
        }

        Value Arithmetic(string op, Value left, Value right, Node node)
        {
            if (Wide(left.Type) || Wide(right.Type)) return WideBinary(op, left, right, node);
            if ((left.ExplicitInt || right.ExplicitInt) && TryIntegerArithmetic(op, left, right, out Value integerResult))
                return integerResult;
            if (left.Type == "!tsnet.value" || right.Type == "!tsnet.value" || left.Type == "void" || right.Type == "void")
            {
                left = Convert(left, "!tsnet.value", node); right = Convert(right, "!tsnet.value", node);
                return op == "+" ? Call("__tsnet_add", "!tsnet.value", left, right)
                    : Call("__tsnet_numeric_binary", "!tsnet.value", left, right, Text(op));
            }
            if (op == "+" && (left.Type == "!tsnet.string" || right.Type == "!tsnet.string"))
            {
                if (left.Type == "!tsnet.string" && left.Defined == null || right.Type == "!tsnet.string" && right.Defined == null)
                    return Concat(left, right, node);
                var isString = left.Type == "!tsnet.string" ? Defined(left) : Defined(right);
                if (left.Type == "!tsnet.string" && right.Type == "!tsnet.string")
                {
                    var other = Defined(right);
                    isString = Instruction($"arith.ori {isString.Name}, {other.Name} : i1", "i1");
                }
                return new("", "!tsnet.value", Addition: new(left, right, isString, node));
            }
            if (op is "&" or "|" or "^" or "<<" or ">>" or ">>>")
            {
                var first = ToInt32(left.Type == "i32" || left.Int32Source != null ? left : NumericValue(left, node));
                var second = ToInt32(right.Type == "i32" || right.Int32Source != null ? right : NumericValue(right, node));
                if (op is "<<" or ">>" or ">>>")
                {
                    var mask = Instruction("arith.constant 31 : i32", "i32");
                    second = Instruction($"arith.andi {second.Name}, {mask.Name} : i32", "i32");
                }
                string operation = op switch { "&" => "andi", "|" => "ori", "^" => "xori", "<<" => "shli", ">>" => "shrsi", _ => "shrui" };
                var result = Instruction($"arith.{operation} {first.Name}, {second.Name} : i32", "i32");
                return FromInt32(result, op == ">>>");
            }
            if (op == "+")
            {
                if (left.Type == "i1") left = BooleanNumber(left);
                if (right.Type == "i1") right = BooleanNumber(right);
            }
            left = NumericValue(left, node); right = NumericValue(right, node);
            if (op is "%" or "**")
            {
                string helper = op == "%" ? "__tsnet_remainder" : "__tsnet_power";
                return Instruction($"func.call @{helper}({left.Name}, {right.Name}) : (f64, f64) -> f64", "f64");
            }
            string instruction = op switch { "+" => "addf", "-" => "subf", "*" => "mulf", "/" => "divf", _ => throw Error(node, "Unsupported arithmetic " + op) };
            return Instruction($"arith.{instruction} {left.Name}, {right.Name} : f64", "f64");
        }
        Value StringValue(Value value, Node node)
        {
            if (value.Type is "!tsnet.value" or "void") return Call("__tsnet_text", "!tsnet.string", Convert(value, "!tsnet.value", node));
            var text = value.Type switch
            {
                "!tsnet.string" => value,
                "!tsnet.null" => Text("null"),
                "f64" => Call("__tsnet_number_text", "!tsnet.string", value with { Defined = null }),
                "i1" => Call("__tsnet_boolean_text", "!tsnet.string", value with { Defined = null }),
                _ => throw Error(node, "Unsupported string coercion")
            };
            if (value.NullableString)
                text = Instruction($"arith.select {StringIsNull(value).Name}, {Text("null").Name}, {value.Name} : !tsnet.string", "!tsnet.string");
            if (value.Defined == null) return text;
            var missing = Text("undefined");
            return Instruction($"arith.select {value.Defined}, {text.Name}, {missing.Name} : !tsnet.string", "!tsnet.string");
        }
        Value ToInt32(Value value)
        {
            if (value.Type == "i32") return value;
            if (value.Int32Source != null) return new(value.Int32Source, "i32");
            if (value is { Type: "f64", Defined: null, Addition: null, NumberConstant: double constant } &&
                double.IsFinite(constant))
            {
                double truncated = Math.Truncate(constant);
                if (truncated >= int.MinValue && truncated <= int.MaxValue) return Integer((int)truncated);
            }
            return Instruction($"func.call @__tsnet_int32({value.Name}) : (f64) -> i32", "i32");
        }
        Value FromInt32(Value value, bool unsigned) =>
            Instruction($"arith.{(unsigned ? "uitofp" : "sitofp")} {value.Name} : i32 to f64", "f64") with
            { Int32Source = value.Name, Int32Unsigned = unsigned };
        bool IsTypedByteRead(Node node, bool bitwise = false) =>
            node is { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } &&
            N(node.left) is { kind: NodeKind.Name } array &&
            (owner.captures.Uint8ArrayParameters.Contains(array.symbol) ||
             bitwise && owner.captures.TypedArrayBindings.GetValueOrDefault(array.symbol) == MlirCapturePlan.Uint8ArrayStorage);
        Value ReadTypedByte(Node node, bool integer = false)
        {
            var reference = TypedArrayReference(Expression(node.left), node);
            var index = NumericValue(reference.Key, node);
            return integer ? FromInt32(Call("__tsnet_uint8_read_int", "i32", reference.Receiver, index), false)
                : Unpack(Call("__tsnet_uint8_read", "!tsnet.number", reference.Receiver, index));
        }
        bool EagerBinary(Node node, int id) => node.kind == NodeKind.Binary && owner.Op(node) is not ("&&" or "||") &&
            ClrUndefinedComparison(node) == 0 && !PrimitiveTypeofTest(node) &&
            !owner.captures.ScheduledCallbackTypeTests.ContainsKey(id) &&
            !owner.captures.PlainClasses.ListTrueComparisons.ContainsKey(id) &&
            !owner.captures.PlainClasses.ListReferenceComparisons.Contains(id) &&
            !owner.captures.OwnedArrayPresenceComparisons.ContainsKey(id) &&
            !owner.captures.PlainClasses.RecordComparisons.Contains(id) &&
            !owner.captures.PlainClasses.PrototypeMethodComparisons.ContainsKey(id) &&
            !owner.captures.PrimitiveMissingComparisons.Contains(id) &&
            !owner.captures.RegExpNullComparisons.ContainsKey(id) && !owner.captures.RegExpMissingCaptures.ContainsKey(id) &&
            !owner.captures.RegExpUndefinedComparisons.ContainsKey(id);
        Value Expression(int id, bool discardResult = false) =>
            owner.captures.PlainClasses.ConstructorCallbackFallbacks.Contains(id)
                ? Expression(N(id).left, discardResult)
                : IsTypedErrorInstanceOf(id) ? TypedErrorInstanceOf(id)
                : EagerBinary(N(id), id) ? BinaryExpression(id) : ExpressionCore(id, discardResult);
        bool IsTypedErrorInstanceOf(int id)
        {
            var node = N(id);
            return owner.captures.TypedErrorBuiltinsSafe && node.kind == NodeKind.Binary && owner.Op(node) == "instanceof" &&
                N(node.right) is { kind: NodeKind.BuiltinError } builtin &&
                MlirCapturePlan.TypedErrorKind(get_token(builtin.token, C).text, C) >= 0 &&
                IsErrorStorage(owner.StorageType(N(node.left)));
        }
        Value TypedErrorInstanceOf(int id)
        {
            var node = N(id);
            var left = Expression(node.left);
            int kind = MlirCapturePlan.TypedErrorKind(get_token(N(node.right).token, C).text, C);
            return Call("__tsnet_error_instanceof", "i1", AsBaseError(left, node), Integer(kind));
        }
        Value BinaryExpression(int root, string expected = null)
        {
            var pending = new Stack<(Node Node, Value? Left, int MissingLiteral)>();
            int current = root;
            while (true)
            {
                var node = N(current);
                if (EagerBinary(node, current))
                {
                    int literal = MissingComparisonLiteral(node);
                    pending.Push((node, null, literal));
                    current = literal == node.left ? node.right : node.left;
                    continue;
                }
                string op = pending.TryPeek(out var parent) ? owner.Op(parent.Node) : "";
                Value value;
                if (node.kind is NodeKind.Call or NodeKind.Unary &&
                    TryWideLiteral(current, parent.Left?.Type ?? WideType(parent.Node.right) ?? expected, out Value literalValue))
                    value = literalValue;
                else if (op is ("&" or "|" or "^" or "<<" or ">>" or ">>>") && TryReadBitwiseArrayOperand(node, out var bits))
                    value = bits;
                else if (owner.NoDynamic && IsNumericOperator(op) && IsLogicalExpression(current))
                    value = NumericLogicalOperand(current);
                else if (node.kind is NodeKind.Assert or NodeKind.Construct)
                    value = ArithmeticOperand(current, op);
                else value = ExpressionCore(current);
                while (true)
                {
                    if (!pending.TryPop(out var frame)) return value;
                    if (frame.MissingLiteral != 0)
                    {
                        value = CompareWithMissingLiteral(frame.Node, frame.MissingLiteral, value);
                        continue;
                    }
                    if (frame.Left is {} left)
                    {
                        value = BinaryValues(frame.Node, left, value); continue;
                    }
                    pending.Push((frame.Node, value, 0)); current = frame.Node.right; break;
                }
            }
        }
        Value BinaryValues(Node node, Value left, Value right)
        {
            var n = node;
            string op = owner.Op(n);
            if (Wide(left.Type) || Wide(right.Type)) return WideBinary(op, left, right, node);
            if (op == "instanceof") return Call("__tsnet_instanceof", "i1", Convert(left, "!tsnet.value", n), Convert(right, "!tsnet.value", n));
            if (op is "+" or "-" or "*" or "/" or "%" or "**" or "&" or "|" or "^" or "<<" or ">>" or ">>>") return Arithmetic(op, left, right, n);
            if (op is "==" or "===" or "!=" or "!==")
            {
                bool scalarPair = left.Type == right.Type && left.Type is "f64" or "i1" or "!tsnet.string";
                bool referencePair = IsReference(left) && (IsReference(right) || right.Type == "!tsnet.null") ||
                    left.Type == "!tsnet.null" && IsReference(right);
                bool primitivePair = left.Type == PrimitiveValueStorage && (right.Type == PrimitiveValueStorage || Paired(right.Type)) ||
                    right.Type == PrimitiveValueStorage && Paired(left.Type);
                bool typedCoercion = owner.NoDynamic && Paired(left.Type) && Paired(right.Type) &&
                    left.Addition == null && right.Addition == null;
                Value equal = op is "===" or "!==" || scalarPair || referencePair ? StrictEqual(left, right, n)
                    : typedCoercion ? CompareCoercedScalars(left, right)
                    : primitivePair ? Call("__tsnet_primitive_loose_equal", "i1", PackPrimitive(left, n), PackPrimitive(right, n))
                    : Call("__tsnet_loose_equal", "i1", Convert(left, "!tsnet.value", n), Convert(right, "!tsnet.value", n));
                return op is "!=" or "!==" ? Not(equal) : equal;
            }
            if (left.Type != right.Type || left.Type is "!tsnet.value" or "void")
            {
                left = Convert(left, "!tsnet.value", n); right = Convert(right, "!tsnet.value", n);
                int mode = op switch { "<" => 0, ">" => 1, "<=" => 2, ">=" => 3, _ => throw Error(n, "Unsupported comparison " + op) };
                return Call("__tsnet_relational", "i1", left, right, Integer(mode));
            }
            if (left.Type == "!tsnet.string")
            {
                if (op is not ("<" or ">" or "<=" or ">=")) throw Error(n, "Unsupported string operator " + op);
                var comparison = Instruction($"\"tsnet.string_compare\"({left.Name}, {right.Name}) : (!tsnet.string, !tsnet.string) -> i32", "i32");
                var zero = Instruction("arith.constant 0 : i32", "i32");
                bool swap = op is ">" or "<=";
                var less = Instruction($"arith.cmpi slt, {(swap ? zero.Name : comparison.Name)}, {(swap ? comparison.Name : zero.Name)} : i32", "i1");
                var result = op is "<=" or ">=" ? Not(less) : less;
                return Present(Present(result, left), right);
            }
            Expect(left, "f64", n); Expect(right, "f64", n);
            left = NumericValue(left, n); right = NumericValue(right, n);
            string predicate = op switch
            {
                "<" => "olt", ">" => "ogt", "<=" => "ole", ">=" => "oge",
                "==" or "===" => "oeq", "!=" or "!==" => "une", _ => throw Error(n, "Unsupported binary operator " + op)
            };
            return Instruction($"arith.cmpf {predicate}, {left.Name}, {right.Name} : f64", "i1");
        }
        Value ExpressionCore(int id, bool discardResult = false, bool numericLogicalResult = false)
        {
            if (owner.captures.PlainClasses.CompletionListProjections.Contains(id)) return CompletionList(Read(N(id)));
            if (owner.captures.PlainClasses.ListTrueComparisons.TryGetValue(id, out var listComparison))
                return CompareListToTrue(listComparison.Value, listComparison.Equal);
            if (owner.captures.PlainClasses.CompletionListChoices.Contains(id)) return ListCompletionChoice(N(id).left);
            if (TryEmitInactiveWrapper(id, N(id), out var inactiveWrapper)) return inactiveWrapper;
            if (TryNumberStringArrayOperation(id, N(id), discardResult, out var numberStringArray)) return numberStringArray;
            if (owner.captures.PlainClasses.TupleMapCreations.TryGetValue(id, out var tupleMapFields))
                return CreateTupleMap(id, tupleMapFields);
            if (owner.captures.PlainClasses.TupleMapReads.Contains(id)) return ReadTupleMap(N(id));
            if (owner.captures.PlainClasses.RecordMapReads.TryGetValue(id, out var mapEntry)) return LookupRecordMap(N(id), mapEntry);
            if (owner.captures.PlainClasses.RecordMapMembershipTests.TryGetValue(id, out var membershipEntry))
                return TestRecordMapMembership(N(id), membershipEntry);
            if (owner.captures.PlainClasses.RecordMapTruthReads.Contains(id)) return Boolean(true);
            if (owner.captures.PlainClasses.AttachedListCreations.TryGetValue(id, out int attachedList))
            {
                string type = MlirPlainClasses.AttachedListType(attachedList);
                return Instruction($"\"tsnet.clr_record_new\"() : () -> {type}", type);
            }
            if (owner.captures.PlainClasses.ListAttachmentReads.TryGetValue(id, out var attachmentRead))
                return ReadClrField(ReadListWithAttachment(N(id).left), attachmentRead);
            if (owner.captures.PlainClasses.ListAttachmentWrites.TryGetValue(id, out var attachmentWrite))
                return InitializeListAttachment(N(id), attachmentWrite);
            if (owner.captures.PlainClasses.ClassAttachedListReads.TryGetValue(id, out int listAttachment))
                return UpcastAttachedList(listAttachment, ReadListWithAttachment(id));
            if (owner.captures.PlainClasses.TupleMapPayloadReads.TryGetValue(id, out var payload))
                return ReadClrField(Read(N(id)), payload);
            if (owner.captures.PlainClasses.TupleMapDirectoryReads.TryGetValue(id, out var directory))
                return ReadClrField(Read(N(id)), directory);
            if (owner.captures.PlainClasses.TupleMapUnwraps.TryGetValue(id, out int operand))
                return Expression(operand);
            if (owner.captures.PlainClasses.TupleMapWrites.Contains(id)) return WriteTupleMap(N(id));
            if (owner.captures.ProjectedCallbackReads.Contains(id)) return Expression(N(id).left);
            if (owner.captures.ProjectedCallbackOptionValues.TryGetValue(id, out var option))
                return CallbackOption(option.Target, option.Signature.symbol == 0 ? "i1" : owner.CallbackType(option.Signature));
            if (owner.captures.ScheduledCallbackTypeTests.TryGetValue(id, out var callbackType))
            {
                var present = Expression(callbackType.Read);
                return callbackType.PresentOnTrue ? present : Not(present);
            }
            if (owner.captures.ByteRecordCreations.Contains(id))
                return CreateByteRecord(id);
            if (owner.captures.ByteRecordKeyCalls.Contains(id))
                return Call("__tsnet_byte_record_keys", StringArrayStorage,
                    Expect(Expression(N(id).children), ByteRecordStorage, N(id)));
            if (owner.captures.ByteRecordReads.Contains(id)) return ReadByteRecord(N(id));
            if (owner.captures.ByteRecordWrites.Contains(id)) return WriteByteRecord(N(id));
            if (owner.captures.PlainClasses.TupleLiterals.TryGetValue(id, out var tuple))
                return ConstructLiteralRecord(id, N(id), tuple);
            if (owner.captures.MissingOwnedArrayLiterals.TryGetValue(id, out string missingArray))
                return MissingOwnedArray(missingArray, explicitNull: N(id).kind == NodeKind.Null);
            if (owner.captures.OptionalOwnedArrayProjections.TryGetValue(id, out string projectedArray))
                return OptionalOwnedArrayProjection(N(id), projectedArray);
            if (owner.captures.StringOrByteViewInitializers.Contains(id))
                return StringOrByteViewInitializer(N(id));
            if (owner.captures.GuardedOwnedArrayInitializers.TryGetValue(id, out string guardedArray))
                return GuardedOwnedArrayInitializer(N(id), guardedArray);
            if (owner.captures.TextEncoderInitializers.Contains(id)) return Boolean(true);
            if (owner.captures.TextDecoderConstructions.Contains(id)) return Call("__tsnet_new_text_decoder", TextDecoderStorage);
            if (classAppendReferences != null && classAppendReferences.TryGetValue(id, out var appendReference)) return appendReference;
            if (classArrayProjections.TryGetValue(id, out var projected)) return projected;
            if (packedReads.TryGetValue(id, out var read))
                return read.Column.Type == read.Element ? read.Column :
                    Instruction($"memref.load {read.Column.Name}[{read.Index.Name}] : {read.Column.Type}", read.Element);
            var n = N(id);
            if (owner.captures.PrimitiveMissingComparisons.Contains(id)) return CompareMissingPrimitive(n);
            switch (n.kind)
            {
                case NodeKind.Undefined:
                    if (n.left != 0) Expression(n.left);
                    if (owner.captures.PlainClasses.MissingRecords.TryGetValue(id, out var missingRecord))
                        return MissingRecord(owner.PlainClassType(missingRecord));
                    return Undefined();
                case NodeKind.Null:
                    if (owner.captures.PlainClasses.MissingRecords.TryGetValue(id, out var nullRecord))
                        return MissingRecord(owner.PlainClassType(nullRecord));
                    return Instruction("func.call @__tsnet_null() : () -> !tsnet.null", "!tsnet.null");
                case NodeKind.CatchValue: return caughtValue ?? throw Error(n, "Caught value outside a catch binding");
                case NodeKind.AsyncAwait:
                    return n.right == 0 ? Call("__tsnet_async_await", "!tsnet.value", Boxed(n.left, n))
                        : Call("__tsnet_async_await_continue", "!tsnet.value", Boxed(n.left, n), Boxed(n.right, n));
                case NodeKind.AsyncResume:
                    return Call("__tsnet_async_resume", "!tsnet.value", Boxed(n.left, n), Integer(n.right == 0 ? 0 : NumberMarker(n.right, int.MaxValue, n)));
                case NodeKind.AsyncTry:
                    return Call("__tsnet_async_try", "!tsnet.value", Boxed(n.left, n), Boxed(n.right, n), Boxed(n.third, n), Boxed(n.fourth, n), Integer(RegionId(n.name, n)));
                case NodeKind.AsyncTryEnd:
                    return Call("__tsnet_async_try_end", "!tsnet.value", Integer(RegionId(n.name, n)));
                case NodeKind.AsyncIteratorTry:
                    return Call("__tsnet_async_iterator_try", "!tsnet.value", Boxed(n.left, n), Boxed(n.right, n), Boxed(n.third, n), Integer(RegionId(n.name, n)));
                case NodeKind.AsyncIterationStart:
                    return Call("__tsnet_iteration_start", "!tsnet.value", Boxed(n.left, n), Boolean(n.constant));
                case NodeKind.AsyncIterationNext:
                    return Call("__tsnet_iteration_next", "i1", Boxed(n.left, n));
                case NodeKind.AsyncIterationValue:
                    return Call("__tsnet_iteration_value", "!tsnet.value", Boxed(n.left, n));
                case NodeKind.CloseAsyncIteration:
                    return Call("__tsnet_async_iteration_close", "!tsnet.value", Boxed(n.left, n));
                case NodeKind.ForAwaitNext: case NodeKind.ForAwaitClose: case NodeKind.RequireIteratorResult:
                    return Call(n.kind == NodeKind.ForAwaitNext ? "__tsnet_for_await_next" : n.kind == NodeKind.ForAwaitClose ? "__tsnet_for_await_close" : "__tsnet_require_iterator_result", "!tsnet.value", Boxed(n.left, n));
                case NodeKind.ForAwaitAccept:
                    return Call("__tsnet_for_await_accept", "i1", Boxed(n.left, n), Boxed(n.right, n));
                case NodeKind.ForAwaitNeedsClose:
                    return Call("__tsnet_for_await_needs_close", "i1", Boxed(n.left, n));
                case NodeKind.DestructuringState:
                    return Call("__tsnet_destructure_start", "!tsnet.value", Boxed(n.left, n), Boolean(n.constant));
                case NodeKind.DestructuringRead:
                    return n.constant ? Call("__tsnet_destructure_skip", "!tsnet.value", Boxed(n.left, n))
                        : Call("__tsnet_destructure_read", "!tsnet.value", Boxed(n.left, n), Boxed(n.right, n));
                case NodeKind.DestructuringRest:
                    return Call("__tsnet_destructure_rest", "!tsnet.value", Boxed(n.left, n), Call(n.constant ? "__tsnet_object" : "__tsnet_array", "!tsnet.value"));
                case NodeKind.CloseDestructuring:
                    return Call("__tsnet_async_destructure_close", "!tsnet.value", Boxed(n.left, n));
                case NodeKind.AsyncPropertyKey:
                    return Call("__tsnet_property_key", "!tsnet.string", Boxed(n.left, n));
                case NodeKind.SavedCall:
                {
                    var target = Boxed(n.left, n); var receiver = Boxed(n.right, n);
                    return InvokeResult(target, receiver, n.children, n);
                }
                case NodeKind.OptionalChain:
                    if (owner.captures.PlainClasses.AbsentOptionalCallbackCalls.Contains(id))
                    {
                        Expression(n.left);
                        return Undefined();
                    }
                    if (owner.captures.PlainClasses.NullableOptionalCallbackCalls.Contains(id) &&
                        owner.captures.TypedOptionalCallbackCalls.TryGetValue(id, out var nullableCallback))
                    {
                        var callback = Expression(nullableCallback.Read);
                        var present = Instruction($"\"tsnet.clr_delegate_present\"({callback.Name}) : ({callback.Type}) -> i1", "i1");
                        string invoke = Label(), done = Label();
                        var beforeArguments = new HashSet<int>(initialized);
                        Line($"cf.cond_br {present.Name}, ^{invoke}, ^{done}");
                        Mark(invoke);
                        InvokeTypedCallback(n with { kind = NodeKind.Call, left = nullableCallback.Read,
                            children = nullableCallback.Arguments }, nullableCallback.Signature,
                            direct: false, compared: false, callbackOverride: callback);
                        Jump(done);
                        Mark(done);
                        initialized = beforeArguments;
                        return Undefined();
                    }
                    if (owner.captures.TypedOptionalCallbackCalls.TryGetValue(id, out var typedOptionalCallback))
                        return InvokeTypedCallback(n with { kind = NodeKind.Call, left = typedOptionalCallback.Read,
                            children = typedOptionalCallback.Arguments }, typedOptionalCallback.Signature,
                            direct: false, compared: false);
                    if (owner.captures.PlainClasses.RecordListAtReads.TryGetValue(id, out var optionalListAt))
                        return ReadRecordListAt(n, optionalListAt);
                    if (owner.captures.PlainClasses.OptionalRecordScalarReads.TryGetValue(id, out var optionalField))
                        return ReadOptionalRecordScalar(n, optionalField);
                    if (owner.captures.PlainClasses.OptionalRecordListLengthReads.TryGetValue(id, out var optionalList))
                        return ReadOptionalRecordListLength(n, optionalList);
                    if (owner.captures.RegExpMatchReads.TryGetValue(id, out var optionalMatchCapture))
                        return ReadTypedRegExpMatch(n, optionalMatchCapture);
                    return TryTypedOptionalStringMethod(n, out var methodResult) ? methodResult : ProducerResult(OptionalChain(n).Value, n);
                case NodeKind.Number: return Constant(number(get_token(n.token, C).text, C));
                case NodeKind.String:
                    return Instruction($"\"tsnet.string_constant\"() {{value = \"{owner.LiteralBytes(get_token(n.token, C).text)}\"}} : () -> !tsnet.string", "!tsnet.string");
                case NodeKind.TypeOf:
                {
                    if (owner.captures.AbsentOptionReads.Contains(n.left)) return Text("undefined");
                    var value = Expression(n.left);
                    if (value.Type == "!tsnet.optional_string") value = Unpack(value);
                    if (value.Type == StringOrByteViewStorage)
                        return Call("__tsnet_text_or_bytes_typeof", "!tsnet.string", value);
                    if (value.Type == PrimitiveValueStorage)
                        return Call("__tsnet_primitive_typeof", "!tsnet.string", value);
                    if (value.Type == MlirCapturePlan.StringOrRegExpStorage)
                        return Call("__tsnet_union_typeof", "!tsnet.string", value);
                    if (value.Addition is {} addition)
                    {
                        var text = Text("string"); var number = Text("number");
                        return Instruction($"arith.select {addition.IsString.Name}, {text.Name}, {number.Name} : !tsnet.string", "!tsnet.string");
                    }
                    if (value.Type == "!tsnet.value") return Instruction($"func.call @__tsnet_typeof({value.Name}) : (!tsnet.value) -> !tsnet.string", "!tsnet.string");
                    if (value.NullableString)
                    {
                        Value presentType = Instruction($"arith.select {StringIsNull(value).Name}, {Text("object").Name}, {Text("string").Name} : !tsnet.string", "!tsnet.string");
                        return value.Defined == null ? presentType :
                            Instruction($"arith.select {value.Defined}, {presentType.Name}, {Text("undefined").Name} : !tsnet.string", "!tsnet.string");
                    }
                    if (Paired(value.Type) && value.Defined != null)
                    {
                        var defined = Text(ScalarTag(value.Type)); var missing = Text("undefined");
                        return Instruction($"arith.select {value.Defined}, {defined.Name}, {missing.Name} : !tsnet.string", "!tsnet.string");
                    }
                    string type = value.Type switch { "f64" => "number", "i1" => "boolean", "!tsnet.string" => "string", "!tsnet.null" => "object", "void" => "undefined", _ => throw Error(n, "Unsupported typeof operand") };
                    return Instruction($"\"tsnet.string_constant\"() {{value = \"{type}\"}} : () -> !tsnet.string", "!tsnet.string");
                }
                case NodeKind.Boolean: return Boolean(owner.Op(n) == "true");
                case NodeKind.Name:
                {
                    if (owner.captures.NamedRecordCallbacks.TryGetValue(id, out var callback))
                        return CreateTypedCallback(callback);
                    Value value = Read(n);
                    if (MlirClrType.IsArray(C.DotnetTypes.GetValueOrDefault(n.symbol)))
                        return value with { ClrArray = true };
                    if (value.Type == "!tsnet.string" && C.IsNullableReference(n.symbol))
                        return value with { NullableString = true };
                    if (C.DotnetTypes.GetValueOrDefault(n.symbol) == "i32")
                        return ExplicitInteger(value, C.DotnetExactSignatures.GetValueOrDefault(n.symbol));
                    if (owner.captures.PlainClasses.ListAttachmentFields.ContainsKey(n.symbol))
                        return UpcastAttachedList(n.symbol, value);
                    if (owner.captures.PrimitiveNumericComparisonReads.Contains(id))
                        return Call("__tsnet_primitive_nonstring_number", "f64", value);
                    if (owner.captures.PrimitiveReads.TryGetValue(id, out var primitive))
                        return ReadPrimitive(value, primitive);
                    if (!owner.captures.StringOrRegExpReads.TryGetValue(id, out bool text)) return value;
                    return text ? Call("__tsnet_union_as_string", "!tsnet.string", value) :
                        Call("__tsnet_union_as_regexp", MlirCapturePlan.RegExpStorage, value);
                }
                case NodeKind.FunctionValue:
                    return owner.captures.PlainClasses.ClosureObjects.TryGetValue(id, out var returnedState)
                        ? ConstructClosureObject(n, returnedState) : FunctionValue(n);
                case NodeKind.ResolveThis:
                    if (owner.captures.PlainClasses.Receivers.ContainsKey(N(n.left).symbol))
                        return Expression(n.left);
                    return Call(n.constant ? "__tsnet_new_target" : "__tsnet_resolve_this", "!tsnet.value", Convert(Expression(n.left), "!tsnet.value", n));
                case NodeKind.Arguments:
                    return Call("__tsnet_arguments", "!tsnet.value", Convert(Expression(n.left), "!tsnet.value", n));
                case NodeKind.ClassValue: return ClassValue(n);
                case NodeKind.SuperBase:
                {
                    if (owner.captures.PlainClasses.SuperReceivers.TryGetValue(id, out int typedReceiver))
                        return Expression(typedReceiver);
                    var home = Convert(Expression(n.left), "!tsnet.value", n);
                    var receiver = Convert(Expression(n.right), "!tsnet.value", n);
                    return Call("__tsnet_super_base", "!tsnet.value", home, receiver, Boolean(n.constant));
                }
                case NodeKind.SuperCall:
                {
                    var receiver = Convert(Expression(n.left), "!tsnet.value", n);
                    var constructor = Call("__tsnet_super_constructor", "!tsnet.value", receiver);
                    return Call("__tsnet_super_call", "!tsnet.value", receiver, constructor, ArgumentArray(n.children));
                }
                case NodeKind.Assert when C.WideAssertions.TryGetValue(id, out string wide):
                    return Expect(ContextualExpression(n.left, wide), wide, n);
                case NodeKind.Assert: return owner.captures.ErrorValues.Contains(id) || owner.captures.PlainClasses.RecordAssertions.Contains(id) ||
                    owner.captures.OwnedArrayAssertions.Contains(id) ||
                    owner.captures.RegExpMatchAssertions.Contains(id) ? Expression(n.left) : Assertion(n);
                case NodeKind.BuiltinNamespace: return Builtin(n);
                case NodeKind.BuiltinError: return Call("__tsnet_error_constructor", "!tsnet.value", Text(owner.Op(n)));
                case NodeKind.Object:
                    if (owner.captures.PlainClasses.ClosureObjects.TryGetValue(id, out var closure))
                        return ConstructClosureObject(n, closure);
                    if (owner.captures.PlainClasses.RecordLiterals.TryGetValue(id, out var fields))
                        return ConstructLiteralRecord(id, n, fields);
                    return ObjectLiteral(n);
                case NodeKind.ObjectKeysFunction:
                case NodeKind.ObjectValuesFunction:
                case NodeKind.ObjectEntriesFunction:
                case NodeKind.NumberIsNaNFunction:
                case NodeKind.NumberIsFiniteFunction:
                case NodeKind.NumberIsIntegerFunction:
                case NodeKind.NumberIsSafeIntegerFunction:
                {
                    var reference = BuiltinReference(n);
                    return Call("__tsnet_index_get", "!tsnet.value", reference.Receiver, KeyValue(reference));
                }
                case NodeKind.NumberIsNaN:
                case NodeKind.NumberIsFinite:
                case NodeKind.NumberIsInteger:
                case NodeKind.NumberIsSafeInteger:
                    if (owner.NoDynamic) return EmitTypedNumberPredicate(n);
                    return RuntimeMethodCall(BuiltinReference(n), n.children, n);
                case NodeKind.Construct when owner.captures.ObjectThrowTokens.Contains(id):
                    return Call("__tsnet_object_throw_token", ErrorStorage);
                case NodeKind.Construct or NodeKind.Call when owner.captures.ErrorValues.Contains(id) && MlirCapturePlan.IsPlainErrorConstruction(n, C):
                    return ConstructTypedError(id, n);
                case NodeKind.Construct:
                {
                    if (owner.captures.DateTimestampConstructions.Contains(id)) return DateTimestamp(n);
                    if (N(n.left) is { kind: NodeKind.Name } constructor &&
                        owner.captures.OwnedArrayConstructorAliases.Contains(constructor.symbol))
                        Line($"\"tsnet.static_check\"() {{slot = \"{constructor.symbol}\"}} : () -> ()");
                    if (owner.captures.RegExpConstructions.Contains(id)) return ConstructTypedRegExp(n);
                    if (owner.captures.Uint8ArrayLiterals.TryGetValue(id, out string bytes))
                        return Call("__tsnet_uint8_literal", MlirCapturePlan.Uint8ArrayStorage, Text(bytes));
                    if (owner.captures.OwnedByteCopies.TryGetValue(id, out var copy))
                        return CopyByteWindow(copy, n);
                    if (owner.captures.OwnedByteConversions.TryGetValue(id, out var conversion))
                        return ConvertOwnedArrayToBytes(conversion, n);
                    if (owner.captures.NumericCollectionConstructions.TryGetValue(id, out string collection))
                        return Call(TypedCollectionPrefix(collection) + (owner.captures.OrderedMapConstructions.Contains(id) ? "new_ordered" : "new"), collection);
                    if (owner.captures.WeakMapConstructions.TryGetValue(id, out string weakMap))
                        return Instruction($"\"tsnet.clr_weak_map_new\"() : () -> {weakMap}", weakMap);
                    if (owner.captures.WeakMapListConstructions.TryGetValue(id, out int listMap))
                    {
                        string mapType = owner.WeakMapListType(listMap);
                        return Instruction($"\"tsnet.clr_weak_map_new\"() : () -> {mapType}", mapType);
                    }
                    if (owner.captures.NumberPromiseConstructors.Contains(id)) return NewTypedPromise(n);
                    if (owner.captures.PlainClasses.Constructions.TryGetValue(id, out var constructionPlan))
                        return ConstructPlainClass(n, constructionPlan, id == checkedClassConstruction);
                    if (owner.captures.NumericArrayConstructions.Contains(id)) return NumericArrayConstructor(n);
                    if (IsStringArrayConstruction(id, n)) return StringArrayConstructor(n);
                    if (owner.captures.Uint32Constructions.TryGetValue(id, out int length))
                        return Call("__tsnet_new_uint32_array", Uint32ArrayStorage, Integer(length));
                    if (owner.captures.ComputedUint32Constructions.Contains(id))
                        return Call("__tsnet_new_uint32_array_number", Uint32ArrayStorage,
                            NumericValue(Convert(Expression(n.children), "f64", n), n));
                    if (owner.captures.OwnedIntegerConstructions.TryGetValue(id, out string arrayStorage))
                        return ConstructOwnedIntegerArray(n, arrayStorage);
                    var target = Convert(Expression(n.left), "!tsnet.value", n);
                    if (owner.directClassFields.TryGetValue(id, out var construction))
                        return ProducerResult(ConstructDirectClass(construction, target, n.children, n), n);
                    var type = get_type(n.type, C);
                    bool numericArray = type.kind == TypeKind.Array && type.element != 0 && get_type(type.element, C).kind == TypeKind.Number;
                    return ProducerResult(RuntimeConstruct(target, n.children, numericArray), n);
                }
                case NodeKind.Array:
                    int spreadText = owner.NoDynamic ? owner.captures.TypedStringSpread(n, C) : 0;
                    if (spreadText != 0)
                        return Call("__tsnet_spread_string_array", StringArrayStorage, Pack(StringOperand(spreadText)));
                    if (owner.captures.FixedViewArrayLiterals.TryGetValue(id, out var viewArray))
                        return CreateFixedArray(n, viewArray.Storage);
                    if (owner.captures.RawStringArrayLiterals.Contains(id)) return RawStringArrayLiteral(n);
                    if (owner.captures.StringRowListLiterals.Contains(id))
                        return CreateClrList(id, n, MlirCapturePlan.StringRowListStorage);
                    if (owner.captures.RegExpArrayLiterals.Contains(id)) return RegExpArrayLiteral(n);
                    if (owner.captures.NumberPromiseListLiterals.Contains(id)) return CreateClrList(id, n, NumberPromiseListType);
                    if (owner.captures.PlainClasses.NestedRowLiterals.TryGetValue(id, out var nestedLiteralFields))
                        return CreateClrList(id, n, owner.NestedRowType(nestedLiteralFields));
                    if (owner.captures.PlainClasses.ListLiterals.TryGetValue(id, out var listFields))
                        return owner.captures.PlainClasses.FixedRecordArrays.TryGetValue(id, out int count)
                            ? CreateFixedArray(n, FixedRecordArrayType(count, owner.PlainClassType(listFields)))
                            : CreateClrList(id, n, owner.PlainClassType(listFields, list: true));
                    if (owner.captures.NumericArrayLiterals.Contains(id)) return NumericArrayLiteral(n);
                    if (owner.captures.BitArrayLiterals.Contains(id)) return Call("__tsnet_new_bit_array", MlirCapturePlan.BitArrayStorage);
                    if (owner.captures.StringArrayLiterals.Contains(id)) return StringArrayLiteral(n);
                    return ArgumentArray(n.children, get_type(n.type, C).kind == TypeKind.Array ? get_type(n.type, C).element : 0);
                case NodeKind.Index:
                    if (owner.captures.PlainClasses.DenseStringListIndices.Contains(id))
                        return Unpack(ReadClrList(n, "!tsnet.optional_string", nullOnMissing: true));
                    if (owner.RecordListPatterns?.TryGetValue(id, out int position) == true)
                        return ReadRecordListPattern(id, n, position);
                    if (owner.captures.FixedViewArrayReads.TryGetValue(id, out var viewRead))
                        return ReadFixedViewArray(n, viewRead.Element);
                    if (owner.captures.RawStringArrayReads.Contains(id)) return RawStringArrayRead(n);
                    if (owner.captures.PlainClasses.Reads.TryGetValue(id, out var recordField))
                        return ReadRecordProperty(id, n, recordField);
                    if (owner.captures.StringRowReads.Contains(id)) return ReadClrList(n, StringArrayStorage, nullOnMissing: true);
                    if (owner.captures.RegExpMatchReads.TryGetValue(id, out var capture)) return ReadTypedRegExpMatch(n, capture);
                    if (IsTypedByteRead(n)) return ReadTypedByte(n);
                    if (owner.captures.PlainClasses.NestedRowReads.TryGetValue(id, out var rowFields))
                        return ReadClrList(n, owner.PlainClassType(rowFields, list: true), nullOnMissing: true);
                    if (owner.captures.PlainClasses.ListReads.TryGetValue(id, out var elementFields))
                        return ReadTypedClassList(id, n, owner.PlainClassType(elementFields),
                            owner.captures.PlainClasses.NullableListReads.Contains(id));
                    if (TryTypedStringIndex(n, out var stringIndex)) return stringIndex;
                    return PropertyRead(PropertyReference(n), n);
                case NodeKind.HasProperty:
                {
                    var key = Convert(Expression(n.left), "!tsnet.value", n);
                    var receiver = Convert(Expression(n.right), "!tsnet.value", n);
                    return Call(n.constant ? "__tsnet_private_has" : "__tsnet_in", "i1", key, receiver);
                }
                case NodeKind.Sequence:
                    Expression(n.left); return Expression(n.right);
                case NodeKind.Nullish:
                {
                    if (owner.captures.PlainClasses.NullishOptionCoalesces.TryGetValue(id, out int nullishBase))
                    {
                        DiscardExpression(nullishBase);
                        return Expression(n.right, discardResult: discardResult);
                    }
                    if (owner.captures.AbsentOptionReads.Contains(n.left)) return Expression(n.right);
                    if (owner.captures.OwnedArrayFallbacks.Contains(id)) return OwnedArrayFallback(n);
                    var left = Expression(n.left);
                    if (left.Type == "!tsnet.optional_string") left = Unpack(left);
                    if (left.Type == "!tsnet.null") return Expression(n.right, discardResult: discardResult);
                    if (left.Addition != null) left = Convert(left, "!tsnet.value", n);
                    Value isNullish = IsReference(left) || left.Type == MlirCapturePlan.RegExpMatchStorage ? Not(Truthy(left, n)) :
                        left.NullableString ? Not(NonNullString(left)) :
                        Paired(left.Type) ? Not(Defined(left)) :
                        Call("__tsnet_nullish", "i1", Convert(left, "!tsnet.value", n));
                    // Reaching the left arm of ?? proves that the value is present,
                    // even when the local also carries an undefined flag in debug builds.
                    return Merge(isNullish, () => Expression(n.right), () => left with
                        { NullableString = false, Defined = null, Missing = false }, n);
                }
                case NodeKind.Unary:
                {
                    string op = owner.Op(n);
                    if (op == "delete")
                        return owner.captures.PlainClasses.RecursiveFieldDeletes.TryGetValue(id, out var deletedField)
                            ? DeleteRecursiveField(N(n.left), deletedField) : Delete(n);
                    // Non-numeric operands require coercion. Keep numbers on
                    // the arithmetic path below.
                    if (op is "+" or "-" or "~")
                    {
                        var value = op == "~" && TryReadBitwiseArrayOperand(N(n.left), out var bits)
                            ? bits : ArithmeticOperand(n.left, op, unary: true);
                        if (Wide(value.Type) && op is "-" or "~")
                            return WideBinary(op == "-" ? "-" : "^", WideConstant(op == "-" ? 0 : -1, value.Type), value, n);
                        if (owner.NoDynamic && value.Type == "i1")
                            value = BooleanNumber(value);
                        if (owner.NoDynamic && value is { Type: "!tsnet.string", Addition: null })
                            value = Call("__tsnet_parse_number", "f64", Pack(value));
                        if (value.Type != "f64")
                        {
                            value = Convert(value, "!tsnet.value", n);
                            return Call(op == "+" ? "__tsnet_number" : op == "-" ? "__tsnet_negate" : "__tsnet_bitnot",
                                op == "+" ? "f64" : "!tsnet.value", value);
                        }
                        value = NumericValue(value, n);
                        if (op == "+") return value;
                        if (op == "-")
                        {
                            if (value.ExplicitInt && !value.Int32Unsigned)
                                return ExplicitInteger(Instruction($"arith.subi {Integer(0).Name}, {ToInt32(value).Name} : i32", "i32"));
                            var negative = Instruction($"arith.negf {value.Name} : f64", "f64");
                            return value.NumberConstant is double constant
                                ? negative with { NumberConstant = -constant } : negative;
                        }
                        var integer = ToInt32(value); var mask = Integer(-1);
                        return FromInt32(Instruction($"arith.xori {integer.Name}, {mask.Name} : i32", "i32"), false);
                    }
                    if (op == "!") return Not(Condition(n.left));
                    throw Error(n, "Unsupported unary operator " + op);
                }
                case NodeKind.Binary:
                {
                    string op = owner.Op(n);
                    if (ClrUndefinedComparison(n) is > 0 and int symbol)
                    {
                        Value assigned;
                        if (DeferredClrReference(symbol))
                            assigned = Instruction($"\"tsnet.static_read\"() {{slot = \"assigned_{symbol}\"}} : () -> i1", "i1");
                        else
                        {
                            _ = Read(N(n.left).kind == NodeKind.Name ? N(n.left) : N(n.right));
                            assigned = Boolean(true);
                        }
                        return op == "!==" ? assigned : Not(assigned);
                    }
                    if (owner.captures.OwnedArrayPresenceComparisons.TryGetValue(id, out var arrayPresence))
                    {
                        var present = OwnedArrayPresent(Expression(arrayPresence.Operand));
                        return arrayPresence.PresentOnTrue ? present : Not(present);
                    }
                    if (owner.captures.RegExpUndefinedComparisons.TryGetValue(id, out int regex))
                    {
                        var present = RegExpPresent(Expression(regex));
                        return op == "!==" ? present : Not(present);
                    }
                    if (owner.captures.RegExpNullComparisons.TryGetValue(id, out int match))
                    {
                        var present = Call("__tsnet_match_present", "i1", Expression(match));
                        return op is "!=" or "!==" ? present : Not(present);
                    }
                    if (owner.captures.RegExpMissingCaptures.TryGetValue(id, out int captureId))
                    {
                        var defined = Defined(Expression(captureId));
                        return op == "!==" ? defined : Not(defined);
                    }
                    if (owner.captures.PlainClasses.RecordComparisons.Contains(id))
                        return CompareRecords(n, op == "!==");
                    if (owner.captures.PlainClasses.ListReferenceComparisons.Contains(id))
                    {
                        var left = Expression(n.left);
                        var right = Expression(n.right);
                        if (left.Type != right.Type || !left.Type.StartsWith("!tsnet.clr_record_list<", StringComparison.Ordinal) ||
                            left.Defined != null || right.Defined != null || left.Missing || right.Missing)
                            throw RejectTyped(n, "A list identity comparison needs two non-optional typed lists with the same layout");
                        var equal = Instruction(
                            $"\"tsnet.clr_record_equal\"({left.Name}, {right.Name}) : ({left.Type}, {right.Type}) -> i1", "i1");
                        return op is "!=" or "!==" ? Not(equal) : equal;
                    }
                    if (owner.captures.PlainClasses.PrototypeMethodComparisons.TryGetValue(id, out var prototypeMethod))
                        return ComparePrototypeMethod(n, prototypeMethod);
                    if (PrimitiveTypeofTest(n)) return EmitPrimitiveTypeofTest(n);
                    if (op is "&&" or "||")
                    {
                        if (op == "&&" && owner.captures.AbsentOptionReads.Contains(id)) return Undefined();
                        if (owner.captures.PlainClasses.GuardedRecordChoices.TryGetValue(id, out var choice))
                        {
                            var left = N(n.left);
                            var candidate = Merge(Condition(left.left), () => Expression(left.right),
                                () => MissingRecord(owner.PlainClassType(choice)), left);
                            return Merge(Truthy(candidate, left), () => candidate, () => Expression(n.right), n);
                        }
                        if (op == "||" && owner.captures.AbsentOptionReads.Contains(n.left))
                            return Expression(n.right);
                        if (owner.captures.PlainClasses.PresentRecordListChoices.Contains(id))
                            return Expression(n.left);
                        if (owner.captures.OwnedArrayFallbacks.Contains(id)) return OwnedArrayFallback(n);
                        if (owner.captures.OptionalOwnedArrayLengths.Contains(id)) return OptionalOwnedArrayLength(n);
                        if (owner.captures.PlainClasses.ArrayBitwiseShortCircuits.Contains(id))
                            return Merge(Condition(n.left), () => Expect(Expression(n.right), "f64", n), () => Constant(0), n);
                        var value = numericLogicalResult ? NumericLogicalOperand(n.left, coerce: false) : Expression(n.left);
                        if (value.Addition != null) value = Convert(value, "!tsnet.value", n);
                        var condition = Truthy(value, n);
                        if (owner.captures.PrimitiveStringNullFallbacks.Contains(id))
                            return Merge(condition, () => PackPrimitive(Expect(value, "!tsnet.string", n), n),
                                () => PrimitiveArgument(n.right), n);
                        if (op == "&&" && value.Type == StringOrByteViewStorage)
                            return ShortCircuitStringOrByteView(value, condition, n);
                        if (owner.captures.ByteLengthNumberFallbacks.Contains(id))
                            return ByteLengthNumberFallback(value, condition, n, n.right);
                        if (owner.captures.PlainClasses.RecordScalarShortCircuits.Contains(id))
                            return RecordScalarShortCircuit(n, condition);
                        if (!numericLogicalResult)
                            return op == "&&" ? Merge(condition, () => Expression(n.right), () => value, n)
                                : Merge(condition, () => value, () => Expression(n.right), n);
                        var prior = initialized;
                        initialized = new(prior);
                        try
                        {
                            Value Left() => CoerceLogicalNumber(value, n);
                            return op == "&&" ? Merge(condition, () => NumericLogicalOperand(n.right), Left, n)
                                : Merge(condition, Left, () => NumericLogicalOperand(n.right), n);
                        }
                        finally { initialized = prior; }
                    }
                    throw new InvalidOperationException("Eager binary expression bypassed its work stack");
                }
                case NodeKind.Conditional:
                    if (owner.captures.AbsentCallbackChoices.Contains(id)) return Arm(n.third);
                    if (KnownClosedScalarTypeof(n.left) is bool scalarType)
                        return Arm(scalarType ? n.right : n.third);
                    if (OmittedOptionCondition(n.left) is bool presentOption)
                        return Arm(presentOption ? n.right : n.third);
                    return Merge(Condition(n.left), () => Arm(n.right), () => Arm(n.third), n);

                    Value Arm(int arm) => N(arm).kind == NodeKind.Null && owner.captures.NullableRegExpMatchChoices.Contains(id)
                        ? Call("__tsnet_match_missing", MlirCapturePlan.RegExpMatchStorage)
                        : Expression(arm);
                case NodeKind.Assign: case NodeKind.Update:
                {
                    if (owner.clrTargets.TryGetValue(id, out string setter)) return UpdateClrMember(n, setter);
                    if (owner.captures.PlainClasses.SingletonListWrites.Contains(id))
                    {
                        var list = Expression(n.right);
                        packedValues.Add(N(n.left).symbol, list);
                        return list;
                    }
                    if (owner.captures.PlainClasses.RecordListWrites.TryGetValue(id, out int? offset))
                        return WriteClrList(n, offset);
                    if (owner.captures.RegExpWrites.Contains(id)) return WriteTypedRegExp(n);
                    if (owner.captures.RegExpCaptureWrites.TryGetValue(id, out uint captureIndex))
                        return WriteRegExpCapture(n, captureIndex);
                    if (owner.captures.ErrorFieldWrites.TryGetValue(id, out var errorWrite)) return AssignClrField(n, errorWrite);
                    if (owner.captures.StaticRecordWrites.TryGetValue(id, out var staticRecordWrite))
                        return AssignClrField(n, staticRecordWrite);
                    if (owner.captures.PlainClasses.Writes.TryGetValue(id, out var writtenField))
                        return AssignClrField(n, writtenField);
                    if (owner.captures.PlainClasses.ComputedRecordWrites.TryGetValue(id, out var computedFields))
                        return AssignComputedRecordField(n, computedFields);
                    var target = N(n.left);
                    if (target.kind is NodeKind.Property or NodeKind.Index) return PropertyWrite(n, discardResult);
                    if (target.kind != NodeKind.Name) throw Error(n, "Unsupported assignment target");
                    if (IsPromiseExecutor && owner.captures.NumberPromiseExecutors[function.Value.symbol] == target.symbol)
                        return AssignPromiseResolver(n);
                    Ready(target);
                    if (Binding(target.symbol).constant && !parameterSymbols.Contains(target.symbol)) throw Error(n, "Cannot write a constant binding");
                    string op = owner.Op(n);
                    bool roundSingle = C.DotnetExactSignatures.GetValueOrDefault(target.symbol) == "float";
                    if (n.kind == NodeKind.Assign && op == "=")
                    {
                        var value = owner.captures.MutableNullableStringLocals.Contains(target.symbol) &&
                            N(n.right).kind == NodeKind.Null ? PrimitiveArgument(n.right) : ContextualExpression(n.right, C.DotnetTypes.GetValueOrDefault(target.symbol));
                        var stored = Store(target.symbol, value);
                        if (stored.ExplicitInt || roundSingle) return stored;
                        return value.Addition != null && stored.Type == "!tsnet.string" ? stored : value;
                    }
                    var previous = Read(target);
                    if (C.DotnetTypes.GetValueOrDefault(target.symbol) == "i32") previous = ExplicitInteger(previous, C.DotnetExactSignatures.GetValueOrDefault(target.symbol));
                    if (op is "&&=" or "||=" or "??=")
                        return LogicalAssignment(op, previous, () => {
                            var value = Expression(n.right); var stored = Store(target.symbol, value);
                            return value.Addition != null || stored.ExplicitInt || roundSingle ? stored : value;
                        }, n);
                    if (n.kind == NodeKind.Update && previous.Type == "!tsnet.value")
                    {
                        var oldNumber = Call("__tsnet_numeric_value", "!tsnet.value", previous);
                        var updated = Call("__tsnet_numeric_step", "!tsnet.value", oldNumber, Integer(op == "++" ? 1 : -1));
                        Store(target.symbol, updated);
                        return n.constant ? updated : oldNumber;
                    }
                    if (n.kind == NodeKind.Update && previous.Type == "f64") previous = NumericValue(previous, n);
                    Value next = UpdatedValue(n, op, previous);
                    Value storedNext = Store(target.symbol, next);
                    if (storedNext.ExplicitInt || roundSingle) next = storedNext;
                    if (next.Addition != null && storedNext.Type == "!tsnet.string") next = storedNext;
                    return n.kind == NodeKind.Update && !n.constant ? previous : next;
                }
                case NodeKind.Call:
                {
                    if (owner.clrTargets.TryGetValue(id, out string targetSymbol)) return ClrCall(id, n, targetSymbol);
                    if (C.DotnetCalls.TryGetValue(id, out (int Reference, int Local, string[] Arguments) imported) && imported.Reference != 0)
                        return ClrConstant(C.DotnetReferences[imported.Reference - 1].Literal);
                    if (owner.captures.InlinedPrivateArrowCalls.TryGetValue(id, out int inlineExpression))
                        return Expression(inlineExpression);
                    if (owner.captures.PlainClasses.RecordListAtReads.TryGetValue(id, out var listAt))
                        return ReadRecordListAt(n, listAt);
                    if (owner.captures.DateTimestampCalls.TryGetValue(id, out var date))
                        return DateTimestampField(date.Receiver, date.Part);
                    if (owner.captures.RecordCopyCalls.ContainsKey(id))
                    {
                        var copyTarget = N(n.left);
                        if (copyTarget.kind == NodeKind.Name && owner.captures.ModuleArrows.ContainsKey(copyTarget.symbol))
                            Line($"\"tsnet.static_check\"() {{slot = \"{copyTarget.symbol}\"}} : () -> ()");
                        return ConstructLiteralRecord(id, n, owner.captures.PlainClasses.RecordLiterals[id]);
                    }
                    if (owner.captures.PlainClasses.RecordListArrayTests.Contains(id))
                    {
                        var list = Expression(n.children);
                        return Not(RecordsEqual(list, MissingRecord(list.Type)));
                    }
                    if (owner.captures.PlainClasses.RecordListSearches.Contains(id))
                        return FindClrListItem(n);
                    if (IsPrimitiveArrayTest(n))
                    {
                        _ = Expression(n.children);
                        return Boolean(false);
                    }
                    if (owner.NoDynamic && MlirCapturePlan.IsArrayBufferViewTest(n, C)) return TestArrayView(n, testForView: true);
                    if (owner.NoDynamic && MlirPlainClasses.IsCertifiedArrayTest(n, C)) return TestArrayView(n, testForView: false);
                    if (owner.captures.PlainClasses.SiblingClosureCalls.TryGetValue(id, out int sibling))
                        return EmitDirectCall(n, owner.functions[sibling], closure: ClosureReceiver(ClosureMethod));
                    if (owner.captures.PlainClasses.ConditionalClosureCalls.TryGetValue(id, out var choice))
                        return CallConditionalClosure(n, choice);
                    if (owner.captures.PlainClasses.RecordMaps.TryGetValue(id, out var map))
                        return EmitRecordMap(map.Map, map.InputLayout, map.OutputLayout);
                    if (owner.captures.PlainClasses.RecordPredicates.TryGetValue(id, out var recordPredicate))
                        return EmitRecordPredicate(recordPredicate.Predicate, recordPredicate.Layout);
                    if (owner.captures.PlainClasses.PrototypeCreations.TryGetValue(id, out var prototype))
                        return ConstructPrototypeRecord(n, prototype);
                    if (owner.captures.TextEncoderCalls.TryGetValue(id, out var encoder)) return EncodeText(id, encoder, n);
                    if (owner.captures.TextDecoderCalls.TryGetValue(id, out var decoder)) return DecodeText(decoder, n);
                    if (owner.captures.ByteCodeUnitCalls.TryGetValue(id, out int bytes)) return ReadByteCodeUnits(bytes, n);
                    if (TryScalarCodeUnits(n, out var codeUnits)) return codeUnits;
                    if (owner.captures.OwnedByteSets.TryGetValue(id, out var transfer))
                        return SetByteWindow(transfer, n);
                    if (owner.captures.OwnedArrayViews.TryGetValue(id, out var window))
                        return CreateArrayView(window, n);
                    if (owner.captures.LocalArrowCalls.TryGetValue(id, out var localArrow))
                    {
                        Value? receiver = null;
                        if (localArrow.UsesVisitorState)
                            receiver = owner.captures.IsScheduledLocalCall(localArrow.Sites.Function.symbol)
                                ? DeclaringCallbackState(localArrow.Sites.Function)
                                : ClosureMethod is { } sharedState ? ClosureReceiver(sharedState) : VisitorState();
                        return EmitDirectCall(n, localArrow.Sites.Function, closure: receiver);
                    }
                    var calleeExpression = N(n.left);
                    if (calleeExpression.kind == NodeKind.FunctionValue &&
                        owner.captures.ImmediateArrows.TryGetValue(calleeExpression.symbol, out var immediate))
                        return EmitDirectCall(n, immediate.Function);
                    if (calleeExpression.kind == NodeKind.Name &&
                        owner.captures.ModuleArrows.TryGetValue(calleeExpression.symbol, out var arrow))
                    {
                        Line($"\"tsnet.static_check\"() {{slot = \"{calleeExpression.symbol}\"}} : () -> ()");
                        return EmitDirectCall(n, arrow.Function);
                    }
                    if (calleeExpression.kind == NodeKind.Name &&
                        owner.captures.ModuleFunctionAliases.TryGetValue(calleeExpression.symbol, out var aliasedFunction))
                    {
                        Line($"\"tsnet.static_check\"() {{slot = \"{calleeExpression.symbol}\"}} : () -> ()");
                        return EmitDirectCall(n, aliasedFunction);
                    }
                    if (owner.captures.RegExpExecs.Contains(id)) return MatchTypedRegExp(n, exec: true);
                    if (owner.captures.VariantRegExpCalls.TryGetValue(id, out var variantCall))
                        return MatchVariantRegExp(n, variantCall.Plan, variantCall.Exec);
                    if (owner.captures.RegExpTests.Contains(id)) return MatchTypedRegExp(n, exec: false);
                    if (owner.captures.RegExpTruthMatches.Contains(id)) return MatchStringRegExp(n, exec: false);
                    if (owner.captures.GlobalRegExpMatches.Contains(id)) return MatchGlobalStringRegExp(n);
                    if (owner.captures.StringRegExpMatches.Contains(id)) return MatchStringRegExp(n, exec: true);
                    if (owner.captures.StringRegExpSearches.Contains(id)) return SearchStringRegExp(n);
                    if (owner.captures.NumericCollectionVisits.TryGetValue(id, out var visitor))
                        return TypedCollectionVisit(n, visitor);
                    if (owner.captures.NumericCollectionCalls.TryGetValue(id, out var typedCollectionMethod))
                        return TypedCollectionCall(n, typedCollectionMethod);
                    if (owner.captures.WeakMapCalls.TryGetValue(id, out var weakMap))
                        return EmitWeakMapCall(n, weakMap.Method, weakMap.ValueType);
                    if (owner.captures.WeakMapListCalls.TryGetValue(id, out var listMap))
                        return EmitWeakMapCall(n, listMap.Method, owner.WeakMapListValueType(listMap.Symbol));
                    if (owner.captures.TypedCallbackCalls.TryGetValue(id, out var callback))
                        return InvokeTypedCallback(n, callback, owner.captures.DirectCallbackCalls.Contains(id),
                            owner.captures.ComparedCallbackCalls.Contains(id), callId: id);
                    if (owner.captures.TypedCallbackSignatureCalls.TryGetValue(id, out int callbackSignature))
                        return InvokeTypedCallback(n, callbackSignature);
                    if (owner.captures.RecordClosureCalls.TryGetValue(id, out int recordClosure))
                        return CallRecordClosure(n, owner.functions[recordClosure]);
                    if (owner.captures.ReturnedClosureCalls.TryGetValue(id, out int returnedClosure))
                        return CallReturnedClosure(n, returnedClosure);
                    if (owner.captures.NumberResolverCalls.Contains(id)) return CallPromiseResolver(n);
                    if (owner.captures.TypedScheduledCalls.TryGetValue(id, out var scheduled)) return EnqueueScheduledCall(scheduled, n);
                    if (owner.captures.NumberPromiseResolves.Contains(id))
                        return Call("__tsnet_typed_promise_resolve", NumberPromiseType, Pack(Convert(Expression(n.children), "f64", n)));
                    if (owner.captures.NumberPromiseAll.Contains(id))
                        return Call("__tsnet_typed_promise_all", NumberArrayPromiseType, Expression(n.children));
                    if (owner.captures.NumberPromiseDiscardedThens.Contains(id)) return DiscardTypedPromiseThen(n);
                    if (owner.captures.NumberPromiseThens.Contains(id) || owner.captures.NumberArrayPromiseThens.Contains(id))
                        return ThenTypedPromise(n);
                    if (owner.captures.PlainClasses.DenseStringListPushes.Contains(id))
                        return PushDenseStringList(n);
                    if (owner.captures.PlainClasses.ListPushes.Contains(id) ||
                        owner.captures.StringRowListPushes.Contains(id) ||
                        owner.captures.NumberPromiseListPushes.Contains(id))
                        return PushClrList(n);
                    if (owner.captures.PlainClasses.RecordListCopies.Contains(id))
                        return CopyRecordList(n);
                    if (owner.captures.PlainClasses.RecordListPops.Contains(id))
                        return PopRecordList(n);
                    if (owner.captures.PlainClasses.RecordSortComparators.TryGetValue(id, out var comparator))
                        return SortRecordList(n, comparator);
                    if (owner.captures.ClosureListCalls.Contains(id)) return CallStoredClosure(N(n.left));
                    if (owner.captures.ByteArrayToNumbers.Contains(id))
                    {
                        var input = Expression(n.children);
                        if (input.Type == ByteViewStorage)
                            return Call("__tsnet_number_array_from_byte_view", NumericArrayStorage, input);
                        return Call("__tsnet_number_array_from_bytes", NumericArrayStorage, Expect(input, RawByteArray, n));
                    }
                    if (owner.captures.NumericArrayConstructions.Contains(id)) return NumericArrayConstructor(n);
                    if (IsStringArrayConstruction(id, n)) return StringArrayConstructor(n);
                    if (owner.captures.StringPredicates.TryGetValue(id, out var predicate))
                        return EmitStringPredicate(predicate);
                    if (TryTypedArrayMethodCall(n, out var arrayResult)) return arrayResult;
                    if (TryTypedStringMethod(id, n, out var stringResult)) return stringResult;
                    if (TryTypedJsonStringify(n, out var jsonResult)) return jsonResult;
                    if (TryTypedMathCall(n, out var mathResult)) return mathResult;
                    if (TryTypedNumberBuiltin(n, out var numberResult)) return numberResult;
                    int fillReceiver = owner.NoDynamic ? MlirCapturePlan.FillReceiver(n, C) : 0;
                    if (fillReceiver != 0 && IsNumericArrayExpression(fillReceiver))
                    {
                        var array = Expression(fillReceiver);
                        var value = Convert(n.children == 0 ? Undefined() : Expression(n.children), "f64", n);
                        return Call("__tsnet_fill_numeric_array", NumericArrayStorage, array, Pack(value));
                    }
                    if (owner.captures.PlainClasses.StaticMethodCalls.TryGetValue(id, out var staticMethod))
                    {
                        Line($"\"tsnet.static_check\"() {{slot = \"{staticMethod.ClassSymbol}\"}} : () -> ()");
                        return EmitDirectCall(n, owner.functions[staticMethod.MethodSymbol], discardResult);
                    }
                    if (owner.captures.PlainClasses.Calls.TryGetValue(id, out int typedMethod))
                    {
                        var targetMethod = owner.functions[typedMethod];
                        var arguments = new List<Value>();
                        if (owner.captures.Enabled) arguments.Add(Environment());
                        var member = N(n.left);
                        var receiver = Expression(member.left);
                        RequireClassReadReceiver(member.left, receiver, member.name);
                        if (targetMethod.fourth != 0 || owner.captures.PlainClasses.ClosureMethods.ContainsKey(typedMethod)) arguments.Add(receiver);
                        int argument = n.children;
                        foreach (var parameter in owner.SourceParameters(targetMethod))
                        {
                            var value = MlirPlainClasses.CanOmitMethodParameter(parameter, C)
                                ? PlainClassArgument(argument, parameter) : DirectSourceArgument(argument, parameter);
                            arguments.Add(DirectArgument(value, parameter, n));
                            if (argument != 0) argument = N(argument).next;
                        }
                        if (owner.captures.PlainClasses.ClassMethodCalls.Contains(id) ||
                            owner.captures.PlainClasses.RecordCallsWithSurplus.Contains(id))
                            for (; argument != 0; argument = N(argument).next) DiscardExpression(argument);
                        if (owner.captures.PlainClasses.VoidFunctions.Contains(typedMethod))
                        {
                            Effect(owner.FunctionName(targetMethod), arguments.ToArray());
                            return new("", "void", Missing: true);
                        }
                        return Unpack(CallFunctionBody(targetMethod, arguments.ToArray(), discardResult));
                    }
                    if (collectionMethodCalls.TryGetValue(id, out var collectionMethod))
                        return CollectionMethodCall(n, collectionMethod.Kind, collectionMethod.Receiver);
                    var target = N(n.left);
                    if (target.kind == NodeKind.BuiltinNamespace && owner.Op(target) == "String" &&
                        (n.children == 0 || N(n.children).next == 0 && N(n.children).kind != NodeKind.Spread))
                        return n.children == 0 ? Text("") : StringValue(Expression(n.children), n);
                    if (target.kind == NodeKind.BuiltinNamespace && owner.Op(target) is "__usingStack" or "__usingAdd" or "__usingAddAsync" or "__usingError" or "__usingDispose" or "__usingDisposeAsync")
                    {
                        string helper = owner.Op(target); var resourceArguments = new List<Value>();
                        for (int arg = n.children; arg != 0; arg = N(arg).next)
                        {
                            if (N(arg).kind == NodeKind.Spread) throw Error(n, "Internal resource helpers cannot have spread arguments");
                            resourceArguments.Add(Boxed(arg, n));
                        }
                        int count = helper == "__usingStack" ? 0 : helper is "__usingDispose" or "__usingDisposeAsync" ? 1 : 2;
                        if (resourceArguments.Count != count) throw Error(n, "Wrong internal resource helper arity");
                        if (helper == "__usingStack") return Call("__tsnet_using_stack", "!tsnet.value");
                        if (helper == "__usingError") { Effect("__tsnet_using_error", resourceArguments.ToArray()); return Undefined(); }
                        resourceArguments.Add(Boolean(helper.EndsWith("Async", StringComparison.Ordinal)));
                        return Call(count == 1 ? "__tsnet_using_dispose" : "__tsnet_using_add", "!tsnet.value", resourceArguments.ToArray());
                    }
                    if (target.kind == NodeKind.BuiltinNamespace && owner.Op(target) is "__classPrivateToken" or "__classPrivate")
                    {
                        bool token = owner.Op(target) == "__classPrivateToken"; var operands = new List<int>();
                        for (int arg = n.children; arg != 0; arg = N(arg).next)
                        {
                            if (N(arg).kind == NodeKind.Spread) throw Error(n, "Internal private member helpers cannot have spread arguments");
                            operands.Add(arg);
                        }
                        if (operands.Count != (token ? 2 : 5)) throw Error(n, "Wrong internal private member helper arity");
                        if (N(operands[token ? 0 : 1]).kind != NodeKind.String) throw Error(n, "Internal private member name must be a string literal");
                        var home = token ? default : Boxed(operands[0], n);
                        var name = StringValue(Expression(operands[token ? 0 : 1]), n);
                        var kind = Integer(NumberMarker(operands[token ? 1 : 2], 4, n));
                        if (token) return Call("__tsnet_private_member", "!tsnet.value", name, kind);
                        var method = Boxed(operands[3], n); var existing = Boxed(operands[4], n);
                        return Call("__tsnet_define_private", "!tsnet.value", home, name, kind, method, existing);
                    }
                    if (target.kind == NodeKind.BuiltinNamespace && owner.Op(target) is "__classKey" or "__classMethod" or "__classAccessor")
                    {
                        string helper = owner.Op(target); var operands = new List<int>();
                        for (int arg = n.children; arg != 0; arg = N(arg).next)
                        {
                            if (N(arg).kind == NodeKind.Spread) throw Error(n, "Internal class helpers cannot have spread arguments");
                            operands.Add(arg);
                        }
                        if (operands.Count != (helper == "__classKey" ? 1 : helper == "__classMethod" ? 5 : 3))
                            throw Error(n, "Wrong internal class helper arity");
                        if (helper == "__classKey") return Call("__tsnet_property_key", "!tsnet.string", Boxed(operands[0], n));
                        var classValue = Boxed(operands[0], n); var rawKey = Boxed(operands[1], n);
                        var method = helper == "__classMethod" ? Boxed(operands[2], n) : default;
                        // The runtime helper's arguments are evaluated before
                        // its property-key coercion, including the method value.
                        var keyValue = Call("__tsnet_property_key", "!tsnet.string", rawKey);
                        var isStatic = Boolean(NumberMarker(operands[helper == "__classMethod" ? 3 : 2], 1, n) != 0);
                        if (helper == "__classAccessor") return Call("__tsnet_define_auto", "!tsnet.value", classValue, keyValue, isStatic);
                        Effect("__tsnet_class_method", classValue, keyValue, method, isStatic, Integer(NumberMarker(operands[4], 2, n)));
                        return Undefined();
                    }
                    if (target.kind == NodeKind.BuiltinNamespace && owner.Op(target) is "__generatorCreate" or "__generatorYield" or "__generatorDelegate" or "__asyncGeneratorCreate" or "__asyncGeneratorDelegate")
                    {
                        string name = owner.Op(target); var generatorArguments = new List<Value>();
                        for (int arg = n.children; arg != 0; arg = N(arg).next)
                        {
                            if (N(arg).kind == NodeKind.Spread) throw Error(n, "Internal generator helpers cannot have spread arguments");
                            generatorArguments.Add(Boxed(arg, n));
                        }
                        bool create = name.EndsWith("Create", StringComparison.Ordinal);
                        if (generatorArguments.Count != (create ? 1 : 2)) throw Error(n, "Wrong internal generator helper arity");
                        if (name == "__generatorYield") return Call("__tsnet_generator_yield", "!tsnet.value", generatorArguments.ToArray());
                        generatorArguments.Add(Boolean(name.StartsWith("__async", StringComparison.Ordinal)));
                        return Call(create ? "__tsnet_generator_create" : "__tsnet_generator_delegate", "!tsnet.value", generatorArguments.ToArray());
                    }
                    if (target.kind == NodeKind.BuiltinNamespace && owner.Op(target) == "__templateText")
                    {
                        if (n.children == 0 || N(n.children).next != 0) throw Error(n, "Template conversion requires one value");
                        var value = Expression(n.children);
                        return value.Type == "f64" ? StringValue(value, n)
                            : Call("__tsnet_template_text", "!tsnet.string", Convert(value, "!tsnet.value", n));
                    }
                    if (owner.NoDynamic && IsDateNowCall(n, target)) return Call("__tsnet_date_now", "f64");
                    if (owner.NoDynamic && n.children == 0 && target.kind == NodeKind.Property && N(target.left).type == 0 &&
                        builtin(n.left, text_performance, text_now, C))
                        return Call("__tsnet_clock_now", "f64");
                    if (target.kind == NodeKind.Property && owner.Text(target.name) == "log" &&
                        N(target.left).kind == NodeKind.Name && N(target.left).symbol == 0 && owner.Text(N(target.left).name) == "console")
                    {
                        if (n.children == 0 || N(n.children).next != 0 || N(n.children).kind == NodeKind.Spread)
                        {
                            if (owner.NoDynamic) return LogTypedArguments(n);
                            var logArguments = CallArguments(n.children);
                            Effect(logArguments.Packed ? "__tsnet_log_packed_arguments" : "__tsnet_log_arguments", logArguments.Value); return new("", "void");
                        }
                        var value = Expression(n.children);
                        if (value.Type == "!tsnet.optional_string") value = Unpack(value);
                        if (value.Type == PrimitiveValueStorage)
                        {
                            Effect("__tsnet_log_string", ConsoleText(value, n));
                            return new("", "void");
                        }
                        if (value.Addition != null) value = Convert(value, "!tsnet.value", n);
                        if (owner.NoDynamic && (value.Missing || value.Type == "void"))
                        {
                            Effect("__tsnet_log_string", Text("undefined"));
                            return new("", "void");
                        }
                        if (value.Type == "void") value = Undefined();
                        if (owner.NoDynamic && value.Defined != null)
                        {
                            if (value.Type is "f64" or "i1")
                            {
                                Effect(value.Type == "f64" ? "__tsnet_log_optional_number" : "__tsnet_log_optional_boolean", Pack(value));
                                return new("", "void");
                            }
                            if (value.Type == "!tsnet.string")
                            {
                                var missing = Text("undefined");
                                value = Instruction($"arith.select {value.Defined}, {value.Name}, {missing.Name} : !tsnet.string", "!tsnet.string");
                            }
                        }
                        if (Paired(value.Type) && value.Defined != null) value = Convert(value, "!tsnet.value", n);
                        string method = value.Type switch { "f64" => "__tsnet_log", "i1" => "__tsnet_log_boolean", "!tsnet.string" => "__tsnet_log_string", "!tsnet.value" => "__tsnet_log_value", _ => throw Error(n, "Unsupported console argument") };
                        Operation($"func.call @{method}({value.Name}) : ({value.Type}) -> ()"); return new("", "void");
                    }
                    if (target.kind == NodeKind.Name && function is {} recursive && recursive.right == 0 && recursive.symbol == target.symbol && recursive.constant && owner.UsesArguments(recursive))
                    {
                        var capturedArguments = Call("__tsnet_raw_arguments", "!tsnet.value", ArgumentArray(n.children));
                        var parent = owner.captures.Enabled ? new Value("%parent_environment", "!tsnet.value") : Undefined();
                        var adapterResult = Instruction($"func.call @{owner.FunctionName(recursive)}_adapter({parent.Name}, {Undefined().Name}, {capturedArguments.Name}) : (!tsnet.value, !tsnet.value, !tsnet.value) -> !tsnet.value", "!tsnet.value");
                        return owner.StorageType(n) == "!tsnet.string" ? Convert(adapterResult, "!tsnet.string", n) : ProducerResult(adapterResult, n);
                    }
                    if (target.kind == NodeKind.Name && owner.numericClosureTargets.ContainsKey(target.symbol) && knownClosures.TryGetValue(target.symbol, out var known) &&
                        SingleArgument(n.children) && owner.StorageType(n) == "f64")
                        return InvokeKnownClosure(n, target.symbol, known);
                    if (target.kind != NodeKind.Name || !owner.functions.TryGetValue(target.symbol, out var callee) || callee.right != 0 || owner.UsesArguments(callee) ||
                        owner.captures.WrittenFunctions.Contains(target.symbol) ||
                        !owner.captures.RootFunctions.ContainsKey(target.symbol) && !(function is {} self && self.symbol == target.symbol && self.constant))
                    {
                        if (BuiltinMember(target.kind) != null)
                            return RuntimeMethodCall(BuiltinReference(target), n.children, n);
                        if (target.kind is NodeKind.OptionalChain or NodeKind.Assert)
                        {
                            var selected = CallableTarget(n.left);
                            return InvokeResult(selected.Value, selected.Receiver, n.children, n);
                        }
                        if (target.kind is not (NodeKind.Property or NodeKind.Index))
                        {
                            var callable = Convert(Expression(n.left), "!tsnet.value", n);
                            return InvokeResult(callable, null, n.children, n);
                        }
                        if (TryCollectionForEach(id, target, n, out var collected)) return collected;
                        if (TryDirectPrivateCall(n, target, discardResult, out var privateResult)) return privateResult;
                        if (il_collection_set_call(id, C)) return CollectionNumberPair(PropertyReference(target), n);
                        if (target.kind == NodeKind.Property && owner.Text(target.name) is "add" or "sub")
                        {
                            Value receiver = Expression(target.left);
                            if (MlirClrType.PointerElement(receiver.Type) == null)
                                return RuntimeMethodCall(PropertyReference(target, receiver), n.children, n);
                            if (n.children == 0 || N(n.children).next != 0) throw Error(n, "Expected one pointer offset");
                            return OffsetPointer(receiver, Expression(n.children), n, owner.Text(target.name) == "sub");
                        }
                        return RuntimeMethodCall(PropertyReference(target), n.children, n);
                    }
                    return TryForwardedCall(n, callee, () => EmitDirectCall(n, callee), out var forwarded)
                        ? forwarded : EmitDirectCall(n, callee, discardResult);
                }
                case NodeKind.Property:
                    if (owner.captures.AbsentOptionReads.Contains(id)) return Undefined();
                    if (owner.captures.PlainClasses.StaticMethodValueReads.TryGetValue(id, out var methodValue))
                    {
                        Line($"\"tsnet.static_check\"() {{slot = \"{methodValue.ClassSymbol}\"}} : () -> ()");
                        string methodDelegateType = owner.StaticBindingType(methodValue.MethodSymbol);
                        if (methodDelegateType == null)
                            throw RejectTyped(n, "A static method value needs one closed delegate signature");
                        var callback = Instruction($"\"tsnet.static_read\"() {{slot = \"{methodValue.MethodSymbol}\"}} : () -> {methodDelegateType}", methodDelegateType);
                        return Unpack(callback);
                    }
                    if (owner.captures.PlainClasses.InstanceGetterReads.TryGetValue(id, out int instanceGetter))
                    {
                        var target = owner.functions[instanceGetter];
                        var receiver = Expression(n.left);
                        RequireClassReadReceiver(n.left, receiver, n.name);
                        Value[] arguments = target.fourth == 0 ? [] : [receiver];
                        return Unpack(CallFunctionBody(target, arguments));
                    }
                    if (owner.captures.PlainClasses.StaticGetterReads.TryGetValue(id, out var getter))
                    {
                        Line($"\"tsnet.static_check\"() {{slot = \"{getter.ClassSymbol}\"}} : () -> ()");
                        var target = owner.functions[getter.GetterSymbol];
                        return Unpack(CallFunctionBody(target, []));
                    }
                    if (owner.captures.ErrorFieldReads.TryGetValue(id, out var errorField)) return ReadClrField(Expression(n.left), errorField);
                    if (owner.captures.TypedErrorBuiltinsSafe &&
                        (owner.captures.ErrorValues.Contains(n.left) || IsErrorStorage(owner.StorageType(N(n.left)))) &&
                        owner.Text(n.name) == "message" && n.fourth == 0)
                        return Call("__tsnet_error_message", "!tsnet.string", AsBaseError(Expression(n.left), n));
                    if (owner.captures.TypedErrorBuiltinsSafe &&
                        (owner.captures.ErrorValues.Contains(n.left) || IsErrorStorage(owner.StorageType(N(n.left)))) &&
                        owner.Text(n.name) == "name" && n.fourth == 0)
                        return Call("__tsnet_error_name", "!tsnet.string", AsBaseError(Expression(n.left), n));
                    if (owner.captures.RegExpMatchReads.TryGetValue(id, out var matchMember)) return ReadTypedRegExpMatch(n, matchMember);
                    if (n.fourth == 0 && owner.Text(n.name) == "length" &&
                        owner.captures.RegExpMatchReads.TryGetValue(n.left, out var matchCapture) &&
                        matchCapture == MlirCapturePlan.RegExpMatchMember.Capture)
                        return ReadTypedRegExpMatch(N(n.left), matchCapture, captureLength: true);
                    if (owner.captures.RegExpReads.TryGetValue(id, out var regexMember)) return ReadTypedRegExp(n, regexMember);
                    if (owner.captures.NumericCollectionSizes.Contains(id))
                    {
                        var collection = Expression(n.left);
                        return Call(TypedCollectionPrefix(collection.Type) + "size", "f64", collection);
                    }
                    if (owner.captures.FixedViewArrayLengths.TryGetValue(id, out var fixedViews))
                        return FixedViewArrayLength(n, fixedViews.Count);
                    if (owner.captures.RawStringArrayLengths.Contains(id))
                        return RawStringArrayLength(n);
                    if (owner.captures.PlainClasses.ListLengths.Contains(id)) return RecordCollectionLength(n);
                    if (owner.captures.PlainClasses.DenseStringListLengths.Contains(id))
                        return ClrListCount(Expression(n.left));
                    if (owner.captures.StringRowListLengths.Contains(id)) return ClrListCount(Expression(n.left));
                    if (owner.captures.NumberPromiseListLengths.Contains(id))
                        return ClrListCount(Expression(n.left));
                    if (owner.captures.PlainClasses.RecordChoiceReads.TryGetValue(id, out var chosenRecordField))
                        return ReadChosenRecordField(n, chosenRecordField);
                    if (owner.captures.GuardedRegExpReads.TryGetValue(id, out var guardedRegExp))
                        return ReadRecordVariantField(n, guardedRegExp.Plan, guardedRegExp.Slots);
                    if (owner.captures.PlainClasses.RecordVariantReads.TryGetValue(id, out var storedRecordField))
                        return ReadRecordVariantField(n, storedRecordField);
                    if (owner.captures.StaticRecordReads.TryGetValue(id, out var staticRecordField))
                        return ReadRecordProperty(id, n, staticRecordField);
                    if (owner.captures.PlainClasses.Reads.TryGetValue(id, out var field))
                    {
                        var value = ReadRecordProperty(id, n, field);
                        return field.Storage == PrimitiveValueStorage &&
                            owner.captures.PrimitiveReads.TryGetValue(id, out var primitive)
                            ? ReadPrimitive(value, primitive) : value;
                    }
                    if (owner.Text(n.name) == "length" && n.fourth == 0 && HasTypedStringReceiver(n.left))
                    {
                        var value = Expression(n.left);
                        return value.Type == "!tsnet.string" ? StringLength(value)
                            : Unpack(Call("__tsnet_property_get_number", "!tsnet.number", Convert(value, "!tsnet.value", n), Text("length")));
                    }
                    return PropertyRead(PropertyReference(n), n);
                default: throw Error(n, "Unsupported expression " + n.kind);
            }
        }
        Value UpdatedValue(Node node, string op, Value previous)
        {
            string arithmetic = op switch
            {
                "++" or "+=" => "+", "--" or "-=" => "-", "*=" => "*", "/=" => "/", "%=" => "%", "**=" => "**",
                "&=" => "&", "|=" => "|", "^=" => "^", "<<=" => "<<", ">>=" => ">>", ">>>=" => ">>>", _ => throw Error(node, "Unsupported assignment " + op)
            };
            if (Wide(previous.Type))
            {
                Value operand = node.kind == NodeKind.Update ? WideConstant(1, previous.Type) : ContextualExpression(node.right, previous.Type);
                return WideBinary(arithmetic, previous, operand, node);
            }
            Value rhs = node.kind == NodeKind.Update ? Constant(1) : ArithmeticOperand(node.right, arithmetic);
            return Arithmetic(arithmetic, previous, rhs, node);
        }
        Value EmitDirectCall(Node n, Node callee, bool discardResult = false, Value? closure = null)
        {
            var parameters = owner.SourceParameters(callee).ToArray();
            var inputIds = new List<int>();
            for (int arg = n.children; arg != 0; arg = N(arg).next) inputIds.Add(arg);
            bool spread = inputIds.Any(id => N(id).kind == NodeKind.Spread);
            var captured = spread ? ArgumentArray(n.children) : default;
            var inputs = spread ? [] : inputIds.Select((id, index) =>
                index < parameters.Length ? DirectSourceArgument(id, parameters[index]) : Expression(id)).ToArray();
            var arguments = new List<Value>();
            if (owner.captures.Enabled)
                arguments.Add(function is {} selfCall && selfCall.symbol == callee.symbol && selfCall.constant
                    ? new("%parent_environment", "!tsnet.value") : Call("__tsnet_frame_root", "!tsnet.value", Environment()));
            if (callee.fourth != 0) arguments.Add(Undefined());
            if (closure is { } receiver) arguments.Add(receiver);
            foreach (var binding in LocalArrowCaptures(callee))
                arguments.Add(LocalArrowArgument(binding, n));
            for (int i = 0; i < parameters.Length; i++)
            {
                var parameter = parameters[i]; Value argument;
                if (parameter.third != 0)
                {
                    if (spread) argument = Call("__tsnet_call_rest", "!tsnet.value", captured, Integer(i), Boolean(false));
                    else
                    {
                        argument = Call("__tsnet_array", "!tsnet.value");
                        int element = get_type(parameter.type, C).element;
                        for (int rest = i; rest < inputs.Length; rest++)
                        {
                            var item = inputs[rest];
                            if (!owner.GeneralStrings && element != 0 && get_type(element, C).kind == TypeKind.String && get_type(N(inputIds[rest]).type, C).kind == TypeKind.String)
                                item = Convert(item, "!tsnet.string", n);
                            Effect("__tsnet_array_append", argument, Convert(item, "!tsnet.value", n));
                        }
                    }
                }
                else if (spread) argument = PropertyRead(new(captured, Pack(Constant(i)), true), parameter);
                else if (i < inputs.Length) argument = inputs[i];
                else if (parameter.constant || parameter.left != 0 || get_type(parameter.type, C).kind == TypeKind.Null)
                    argument = DirectSourceArgument(0, parameter);
                else throw Error(n, "Missing required argument");
                arguments.Add(DirectArgument(argument, parameter, n));
            }
            // Source arguments can edit the match before the callee reads it.
            AppendRegExpCaptureArguments(parameters, inputIds, arguments);
            bool voidFunction = owner.captures.PlainClasses.VoidFunctions.Contains(callee.symbol);
            if (owner.captures.VoidDirectArrows.Contains(callee.symbol) || voidFunction ||
                owner.captures.VoidCallbackTargets.Contains(callee.symbol))
            {
                Effect(owner.FunctionName(callee), arguments.ToArray());
                return new("", "void", Missing: voidFunction);
            }
            var result = Unpack(CallFunctionBody(callee, arguments.ToArray(), discardResult));
            if (MlirClrType.IsArray(C.DotnetTypes.GetValueOrDefault(callee.symbol)))
                return result with { ClrArray = true };
            if (result.Type == "!tsnet.string" && C.IsNullableReference(callee.symbol))
                return result with { NullableString = true };
            if (result.Type == "i32" && C.DotnetTypes.ContainsKey(callee.symbol)) return ExplicitInteger(result, C.DotnetExactSignatures.GetValueOrDefault(callee.symbol));
            if (result.Type != "!tsnet.value") return result;
            // Type parameters use the general ABI. Concrete numeric and
            // boolean instantiations use the ordinary checked boundary.
            // A string annotation alone does not prove a raw string:
            // e.g. a missing array element plus 1 can still be NaN.
            return owner.StorageType(n) == "!tsnet.string" ? Convert(result, "!tsnet.string", n) : ProducerResult(result, n);
        }
        Value DirectArgument(Value argument, Node parameter, Node call)
        {
            string storage = owner.StorageType(parameter);
            if (C.DotnetTypes.ContainsKey(parameter.symbol))
                return ClrArgument(argument, C.DotnetExactSignatures.GetValueOrDefault(parameter.symbol, owner.ParameterType(parameter)), call);
            if (storage == "!tsnet.null" && argument.Type != storage)
                throw RejectTyped(call, "A null parameter received a value that is not known to be null");
            if (owner.captures.ClosedScalarParameters.GetValueOrDefault(parameter.symbol) == storage &&
                (argument.Type != storage || argument.Addition != null))
                throw RejectTyped(call, "The direct call needs a different argument representation");
            if (storage == "i32" && owner.captures.BitwiseIntegerLocals.Contains(parameter.symbol))
                argument = ToInt32(argument);
            else
                argument = owner.captures.OptionalOwnedArrayParameters.Contains(parameter.symbol) &&
                    MlirCapturePlan.ViewStorageForArray(argument.Type) == storage
                    ? AsOptionalArrayView(argument, storage, call) : Convert(argument, storage, call);
            return Paired(argument.Type) && !owner.captures.ProjectedCallbackArguments.Contains(parameter.symbol)
                ? Pack(argument) : argument;
        }
        Value NullArgument(string type) => type == "!tsnet.string" ? NullString() : MissingRecord(type);

        Value ExportDefault(int id, object value, string type)
        {
            if (id != 0 && N(id).left != 0) DiscardExpression(N(id).left);
            return value is DBNull ? NullArgument(type) : ClrConstant(value);
        }

        Value DirectSourceArgument(int id, Node parameter)
        {
            if ((id == 0 || N(id).kind == NodeKind.Undefined) &&
                owner.exportDefaults.TryGetValue(parameter.symbol, out object fallback))
                return ExportDefault(id, fallback, owner.ParameterType(parameter));
            if (owner.captures.EmptyOptionParameters.Contains(parameter.symbol))
            {
                if (!owner.captures.EmptyOptionArguments.Contains(id))
                    throw RejectTyped(parameter, "The direct call needs a proven empty options argument");
                return Boolean(false);
            }
            if (id != 0 && Wide(owner.ParameterType(parameter))) return ContextualExpression(id, owner.ParameterType(parameter));
            if (IsPrimitiveParameter(parameter.symbol))
                return PrimitiveArgument(id);
            if (owner.captures.IsStringOrByteViewParameter(parameter.symbol))
                return StringOrByteViewArgument(id);
            if (owner.captures.ByteLengthNumberArguments.Contains((id, parameter.symbol)) &&
                owner.StorageType(parameter) == "f64")
                return ByteLengthNumberArgument(id);
            if (owner.captures.ProjectedCallbackArguments.Contains(parameter.symbol))
                return id == 0 ? CallbackOption(default, owner.ParameterType(parameter)) : Expression(id);
            if (owner.captures.OmittedParameters.Contains(parameter.symbol) &&
                (MlirCapturePlan.IsMissingOwnedArrayArgument(id, C) ||
                    N(id) is { kind: NodeKind.Name } forwarded && owner.captures.IsOmittedOptionBinding(forwarded.symbol)))
                return Boolean(false) with { Defined = Boolean(false).Name };
            if (owner.captures.PlainClasses.DefaultRecordParameters.Contains(parameter.symbol) &&
                MlirPlainClasses.RecordDefaultArgumentMissing(id, C))
            {
                if (id != 0 && N(id).left != 0) Expression(N(id).left);
                return MissingRecord(owner.StorageType(parameter));
            }
            if ((owner.captures.OptionalByteRecordParameters.Contains(parameter.symbol) ||
                 owner.captures.PlainClasses.OptionalRecordParameters.Contains(parameter.symbol)) &&
                MlirCapturePlan.IsMissingOwnedArrayArgument(id, C))
                return MissingRecord(owner.StorageType(parameter));
            if (owner.captures.OptionalOwnedArrayParameters.Contains(parameter.symbol) &&
                (MlirCapturePlan.IsMissingOwnedArrayArgument(id, C) || owner.captures.AbsentOptionReads.Contains(id)))
                return MissingOwnedArrayArgument(parameter);
            if (owner.captures.LocalArrayDefaults.Contains(parameter.symbol) &&
                MlirCapturePlan.IsMissingOwnedArrayArgument(id, C))
                return MissingLocalArrayArgument(parameter);
            if ((id == 0 || N(id).kind == NodeKind.Undefined) && owner.StorageType(parameter) == "f64")
                return OptionalNumberOperand(id, parameter);
            if ((id == 0 || N(id).kind == NodeKind.Undefined) && owner.StorageType(parameter) == "i1")
            {
                if (id != 0 && N(id).left != 0) DiscardExpression(N(id).left);
                return Boolean(false) with { Defined = Boolean(false).Name };
            }
            if ((id == 0 || N(id).kind == NodeKind.Undefined) &&
                (owner.captures.StringDefaultParameters.Contains(parameter.symbol) ||
                    owner.captures.ClosedScalarParameters.GetValueOrDefault(parameter.symbol) == "!tsnet.string" ||
                    owner.StorageType(parameter) == "!tsnet.string" &&
                        get_type(parameter.type, C) is { kind: TypeKind.Any, flags: var typeFlags } &&
                        (typeFlags & TypeFlags.OptionalString) != 0))
                return StringOperand(id);
            if (owner.captures.StringFallbackParameters.Contains(parameter.symbol))
                return StringFallbackArgument(id);
            var value = id == 0 ? Undefined() : Expression(id);
            return owner.captures.StringOrRegExpParameters.Contains(parameter.symbol) ? PackStringOrRegExp(value, N(id)) : value;
        }
        Value CheckedArgument(Value argument, Node parameter)
        {
            string type = owner.ParameterType(parameter);
            if (type == "!tsnet.null")
                throw RejectTyped(parameter, "A runtime callback cannot guarantee a null argument");
            // An erased caller can pass null or another value that the
            // optional string ABI cannot carry through to the body.
            if (!owner.NoDynamic && type == "!tsnet.optional_string")
                throw new MlirStringRepresentationException("Callable string parameters need general value storage");
            return type == "!tsnet.value" ? argument : Call("__tsnet_checked_" + ScalarTag(type), type, argument);
        }
        void Statement(int id)
        {
            if (id == 0 || owner.captures.PlainClasses.ConstructorRoutingStatements.Contains(id)) return;
            using var source = AtSource(N(id));
            StatementCore(id);
        }

        void StatementCore(int id)
        {
            if (id == 0) return;
            var n = N(id);
            if (terminated) return; // Declarations were already collected for hoisting.
            if (owner.captures.PlainClasses.ClassDeclarations.TryGetValue(id, out int classSymbol))
            {
                InitializePlainClass(id, classSymbol);
                return;
            }
            switch (n.kind)
            {
                case NodeKind.Block:
                {
                    var previous = (environment, environmentSlot);
                    EnterScope(id);
                    EnterDelegateScope(id);
                    try {
                        for (int child = n.children; child != 0 && !terminated;) {
                            if (TryPackedSegment(child, out int following)) child = following;
                            else { Statement(child); child = N(child).next; }
                        }
                    }
                    finally { (environment, environmentSlot) = previous; }
                    break;
                }
                case NodeKind.Variable:
                {
                    if (IsManagedReference(n.symbol))
                    {
                        InitializeReference(n);
                        break;
                    }
                    if (owner.captures.PlainClasses.NullishOptionInitializers.TryGetValue(id, out int nullishBase))
                    {
                        DiscardExpression(nullishBase);
                        break;
                    }
                    if (owner.captures.PlainClasses.LocalRecordChoices.TryGetValue(n.symbol, out var recordChoice))
                    {
                        InitializeRecordChoice(n, recordChoice);
                        break;
                    }
                    if (owner.captures.UnusedWeakMapDeclarations.Contains(id)) break;
                    if (owner.captures.OmittedOptionAliases.Contains(n.symbol) || owner.captures.EmptyOptionLocals.Contains(n.symbol)) break;
                    if (owner.captures.ElidedLocalFunctionBindings.Contains(n.symbol)) break;
                    if (owner.captures.PlainClasses.ErasedConstructorDeclarations.Contains(id)) break;
                    if (owner.captures.TypedMicrotaskAliases.TryGetValue(n.symbol, out bool moduleMicrotaskAlias) &&
                        !moduleMicrotaskAlias) break;
                    if (owner.captures.PlainClasses.StaticMethodValueAliases.ContainsKey(n.symbol))
                    {
                        Store(n.symbol, Expression(n.left), initialize: true);
                        break;
                    }
                    if (moduleMicrotaskAlias || owner.captures.ModuleArrows.ContainsKey(n.symbol) ||
                        owner.captures.ModuleFunctionAliases.ContainsKey(n.symbol) ||
                        owner.captures.OwnedArrayConstructorAliases.Contains(n.symbol))
                    {
                        if (owner.captures.PlainClasses.StaticMethodAliasClasses.TryGetValue(n.symbol, out int aliasClass))
                            Line($"\"tsnet.static_check\"() {{slot = \"{aliasClass}\"}} : () -> ()");
                        Line($"\"tsnet.static_mark\"() {{slot = \"{n.symbol}\"}} : () -> ()");
                        break;
                    }
                    if (owner.captures.PlainClasses.Instances.ContainsKey(n.symbol))
                    {
                        var instance = Expression(n.left);
                        Line($"\"tsnet.static_initialize\"({instance.Name}) {{slot = \"{n.symbol}\"}} : ({instance.Type}) -> ()");
                        break;
                    }
                    if (!IsVar(n) && (IsImportedClass(n.symbol) || HasReceiverSlot(n.symbol)) && MissingInitializer(n) && !Captured(n.symbol))
                    {
                        if (DeferredClrReference(n.symbol)) DeclareMissingClrReference(n.symbol);
                        initialized.Add(n.symbol);
                        break;
                    }
                    if (owner.captures.UninitializedOwnedArrays.Contains(n.symbol))
                    {
                        initialized.Add(n.symbol);
                        break;
                    }
                    if (IsVar(n) && MissingInitializer(n)) break;
                    var initializer = N(n.left);
                    var type = get_type(n.type, C);
                    Value value;
                    if (owner.captures.PrimitiveIndexLocals.Contains(n.symbol))
                        value = Expression(initializer.left);
                    else if (owner.captures.OptionalStringArrayLocals.Contains(n.symbol))
                        value = Call("__tsnet_missing_string_array", StringArrayStorage);
                    else if (owner.captures.RegExpMatchBindings.Contains(n.symbol) && MissingInitializer(n))
                        value = Call("__tsnet_match_missing", MlirCapturePlan.RegExpMatchStorage);
                    else if (owner.captures.PlainClasses.UninitializedRecordLists.Contains(n.symbol))
                        value = MissingRecord(owner.StorageType(n));
                    else if (owner.captures.NumberResolverBindings.Contains(n.symbol)) value = DeclarePromiseResolver();
                    else if (owner.captures.BitwiseIntegerLocals.Contains(n.symbol) &&
                        TryReadBitwiseArrayOperand(initializer, out var bitwiseInitial)) value = bitwiseInitial;
                    else if (initializer.kind == NodeKind.Array && !owner.captures.NumericArrayLiterals.Contains(n.left) &&
                        !owner.captures.BitArrayLiterals.Contains(n.left) &&
                        type.kind == TypeKind.Array && type.element != 0 && get_type(type.element, C).kind == TypeKind.Number) {
                        using var initializerSource = AtSource(initializer);
                        value = ArgumentArray(initializer.children, type.element);
                    } else value = owner.captures.MutableNullableStringLocals.Contains(n.symbol)
                        ? PrimitiveArgument(n.left) : ContextualExpression(n.left, C.DotnetTypes.GetValueOrDefault(n.symbol));
                    if (owner.captures.PrimitiveLocals.Contains(n.symbol) || owner.captures.PrimitiveIndexLocals.Contains(n.symbol))
                        packedValues[n.symbol] = Expect(value, PrimitiveValueStorage, n);
                    else Store(n.symbol, value, initialize: true);
                    initialized.Add(n.symbol);
                    break;
                }
                case NodeKind.Expression: DiscardExpression(n.left); break;
                case NodeKind.ClassStatic:
                case NodeKind.SuperInitializer:
                {
                    var receiver = Convert(Expression(n.left), "!tsnet.value", n);
                    var callback = Convert(Expression(n.right), "!tsnet.value", n);
                    Effect(n.kind == NodeKind.ClassStatic ? "__tsnet_initialize_class" : "__tsnet_super_initializer", receiver, callback);
                    break;
                }
                case NodeKind.ClassField:
                {
                    if (n.left == 0 || n.right == 0) throw Error(n, "Missing class field target or value");
                    var receiver = Convert(Expression(n.left), "!tsnet.value", n);
                    if (n.symbol != 0)
                    {
                        if (n.fourth == 0 || n.children != 0) throw Error(n, "Unsupported private field initializer");
                        var member = Convert(Expression(n.fourth), "!tsnet.value", n);
                        var value = Convert(Expression(n.right), "!tsnet.value", n);
                        Effect("__tsnet_initialize_private", receiver, member, value, Integer(NumberMarker(n.third, 3, n)), Boolean(n.constant)); break;
                    }
                    if (n.fourth != 0)
                    {
                        if (n.third != 0 && (N(n.third).kind != NodeKind.Name || owner.Op(N(n.third)) != "class"))
                            throw Error(n, "Unsupported auto-accessor key marker");
                        if (n.children != 0 && (N(n.children).kind != NodeKind.Undefined || owner.Op(N(n.children)) != "assigned backing storage" || N(n.children).next != 0))
                            throw Error(n, "Unsupported auto-accessor backing marker");
                        var slot = Convert(Expression(n.fourth), "!tsnet.value", n);
                        var value = Convert(Expression(n.right), "!tsnet.value", n);
                        if (n.children != 0) Effect("__tsnet_assign_auto", receiver, slot, value, Boolean(n.constant));
                        else Effect("__tsnet_initialize_auto", receiver, slot, value, Boolean(n.constant));
                        break;
                    }
                    if (n.children != 0) throw Error(n, "Unsupported class field marker");
                    var key = n.third == 0 ? Literal(n.name) : Call("__tsnet_property_key", "!tsnet.string", Convert(Expression(n.third), "!tsnet.value", n));
                    var fieldValue = Expression(n.right);
                    if (!n.constant && fieldValue.Type == "f64" && fieldValue.Addition == null) {
                        Effect("__tsnet_class_number_field", receiver, key, Pack(fieldValue)); break;
                    }
                    fieldValue = Convert(fieldValue, "!tsnet.value", n);
                    if (n.constant) fieldValue = Call("__tsnet_name_function", "!tsnet.value", fieldValue, key);
                    Effect("__tsnet_class_field", receiver, key, fieldValue); break;
                }
                case NodeKind.Return:
                    if (function == null) throw Error(n, "Return outside a function");
                    if (IsManagedReference(function.Value.symbol))
                    {
                        if (protectedScope != null || n.left == 0)
                            throw Error(n, "A CLR reference return requires a live parameter outside protected regions");
                        Value reference = Expect(Expression(n.left), owner.AbiType(function.Value), n);
                        Line($"func.return {reference.Name} : {reference.Type}");
                        terminated = true;
                        break;
                    }
                    if (IsVoidTypedBody || C.DotnetTypes.GetValueOrDefault(function.Value.symbol) == "void")
                    {
                        if (IsVoidTypedBody && protectedScope != null) throw RejectTyped(n, "Returning from this protected region requires the compatibility path");
                        if (n.left != 0) DiscardExpression(n.left);
                        EmitVoidReturn();
                        break;
                    }
                    EmitReturn(function.Value, owner.StorageType(function.Value) == PrimitiveValueStorage
                        ? PrimitiveReturn(n.left, function.Value) :
                        n.left != 0 && !owner.captures.PlainClasses.UndefinedRecordListReturns.Contains(id) ? ContextualExpression(n.left, owner.StorageType(function.Value)) :
                        owner.captures.PlainClasses.BareRowReturns.Contains(id)
                            ? MissingRecord(owner.StorageType(function.Value)) : null);
                    break;
                case NodeKind.Throw:
                {
                    if (clrCatchSymbol != 0 && N(n.left) is { kind: NodeKind.Name } name && name.symbol == clrCatchSymbol)
                    {
                        Operation("\"tsnet.throw\"() : () -> ()");
                        terminated = true;
                        break;
                    }
                    Value thrown = Expression(n.left);
                    if (MlirClrType.ImportIndex(thrown.Type) is > 0 and int index)
                    {
                        if (!MlirClrType.IsException(C.DotnetClasses, index))
                            throw Error(n, $"Cannot throw {C.DotnetClasses[index - 1].Name}: expected a CLR System.Exception");
                    }
                    else if (!IsErrorStorage(thrown.Type)) thrown = Convert(thrown, "!tsnet.value", n);
                    Operation($"\"tsnet.throw\"({thrown.Name}) : ({thrown.Type}) -> ()"); terminated = true; break;
                }
                case NodeKind.Try:
                    if (!TryTypedProtectedRegion(n, IsVoidTypedBody || function is {} tryFunction && owner.voidBodies.Contains(tryFunction.symbol)))
                        TryStatement(n);
                    break;
                case NodeKind.AsyncBindingScope: break;
                case NodeKind.Debugger: Effect("__tsnet_debugger"); break;
                case NodeKind.ForOf: case NodeKind.ForIn:
                    IterationStatement(id, n); break;
                case NodeKind.Destructure:
                    if (owner.captures.RegExpMatchPatterns.Contains(id)) BindRegExpMatchPattern(n);
                    else if (!TryRecordPattern(id, n)) BindingPattern(id, Convert(Expression(n.left), "!tsnet.value", n));
                    break;
                case NodeKind.Label:
                {
                    string done = Label(); loops.Add(id, (done, null));
                    Statement(n.left); bool reachesDone = !terminated || breakEdges.Contains(id);
                    if (!terminated) Jump(done);
                    loops.Remove(id); breakEdges.Remove(id);
                    if (reachesDone) Mark(done); else terminated = true;
                    break;
                }
                case NodeKind.If:
                {
                    if (owner.captures.OmittedStackCaptureGuards.Contains(id)) break;
                    var known = owner.captures.KnownBranches.TryGetValue(id, out bool live)
                        ? live : KnownClosedScalarTypeof(n.left) ?? OmittedOptionCondition(n.left);
                    if (known is bool taken)
                    {
                        if (owner.captures.PlainClasses.NullishOptionConditions.TryGetValue(id, out int nullishBase))
                            DiscardExpression(nullishBase);
                        else if (owner.captures.EvaluatedKnownBranches.Contains(id)) Condition(n.left);
                        Statement(taken ? n.right : n.third);
                        break;
                    }
                    var condition = Condition(n.left); var before = new HashSet<int>(initialized);
                    string yes = Label(), no = Label(), done = Label();
                    Line($"cf.cond_br {condition.Name}, ^{yes}, ^{no}");
                    Mark(yes); Statement(n.right); bool yesDone = terminated; var yesInitialized = new HashSet<int>(initialized);
                    if (!terminated) Jump(done);
                    initialized = new(before); Mark(no); Statement(n.third); bool noDone = terminated;
                    if (!terminated) Jump(done);
                    if (yesDone && noDone) { initialized = before; terminated = true; }
                    else
                    {
                        if (yesDone) { /* Only the else branch reaches the merge. */ }
                        else if (noDone) initialized = yesInitialized;
                        else initialized.IntersectWith(yesInitialized);
                        Mark(done);
                    }
                    break;
                }
                case NodeKind.For: case NodeKind.While: case NodeKind.Do:
                {
                    if (TryStringAppendLoop(id, n) || TryTypedClassListLoop(id, n) || TryScalarFunctionLoop(id, n) || TryCollectionMethodLoop(id, n) || TryGuardedAppendLoop(id, n) ||
                        TryPureArraySum(id, n) || TryClassArrayStringLoop(id, n) || TryClassArrayProjectionLoop(id, n)) break;
                    var outerEnvironment = (environment, environmentSlot);
                    bool capturedLoop = n.kind == NodeKind.For && EnterScope(id);
                    if (n.kind == NodeKind.For) Statement(n.left);
                    if (capturedLoop)
                    {
                        var firstIteration = Call("__tsnet_frame_clone", "!tsnet.value", Environment());
                        environmentSlot = "%e" + id;
                        Line($"memref.store {firstIteration.Name}, {environmentSlot}[%zero_index] : memref<1x!tsnet.value>");
                    }
                    var before = new HashSet<int>(initialized);
                    string check = Label(), body = Label(), increment = Label(), done = Label();
                    loops.Add(id, (done, n.kind == NodeKind.While ? check : n.kind == NodeKind.Do ? check : increment));
                    bool emitted = false;
                    if (protectedScope == null && function is not { right: not 0 } and not { internal_continuation: true } &&
                        owner.integerLoops.TryGetValue(id, out var induction)) {
                        var limit = N(induction.Limit);
                        if (limit.kind == NodeKind.Number) {
                            int count = (int)number(get_token(limit.token, C).text, C);
                            var bound = Integer(count);
                            PrepareClassAppendLoop(n, induction.Symbol, count);
                            try { EmitIntegerLoop(n, induction.Symbol, bound, check, body, increment, done, before); }
                            finally { classAppendReferences = null; checkedClassConstruction = 0; }
                            emitted = true;
                        } else if (limit.kind == NodeKind.Property) {
                            // Evaluate the ordinary length read, including its
                            // initialization and receiver checks, at loop entry.
                            var length = NumericValue(Expression(induction.Limit), limit);
                            var bound = Instruction($"arith.fptosi {length.Name} : f64 to i32", "i32");
                            if (induction.Offset != 0)
                            {
                                var offset = Integer(induction.Offset);
                                var difference = Instruction($"arith.subi {bound.Name}, {offset.Name} : i32", "i32");
                                var zero = Integer(0);
                                var positive = Instruction($"arith.cmpi sgt, {difference.Name}, {zero.Name} : i32", "i1");
                                bound = Instruction($"arith.select {positive.Name}, {difference.Name}, {zero.Name} : i32", "i32");
                            }
                            EmitIntegerLoop(n, induction.Symbol, bound, check, body, increment, done, before);
                            emitted = true;
                        } else if (owner.stringLengthIntegerLoops.Contains(id) && initialized.Contains(limit.symbol)) {
                            // A const snapshot of a typed string length is already
                            // an integer, even if the string binding later changes.
                            var length = NumericValue(Expression(induction.Limit), limit);
                            var bound = Instruction($"arith.fptosi {length.Name} : f64 to i32", "i32");
                            EmitIntegerLoop(n, induction.Symbol, bound, check, body, increment, done, before);
                            emitted = true;
                        } else if (initialized.Contains(limit.symbol)) {
                            EmitGuardedIntegerLoop(id, n, induction.Symbol, induction.Limit, done, increment, before);
                        }
                    }
                    if (!emitted) {
                        int guardedLocal = GuardedLoopLocal(n);
                        Jump(n.kind == NodeKind.Do ? body : check);
                        bool definedInBody = false;
                        if (guardedLocal != 0)
                        {
                            Mark(check);
                            definedInBody = EmitGuardedLoopCondition(N(n.right), body, done);
                            initialized = new(before);
                        }
                        Mark(body);
                        if (definedInBody) definedLoopLocals.Add(guardedLocal);
                        try { Statement(n.kind == NodeKind.For ? n.fourth : n.right); }
                        finally { if (definedInBody) definedLoopLocals.Remove(guardedLocal); }
                        if (!terminated) Jump(n.kind == NodeKind.For ? increment : check);
                        // Continue may reach a block even if the body's last
                        // statement exits, so use the pre-loop initialization state.
                        initialized = new(before);
                        if (n.kind == NodeKind.For)
                        {
                            Mark(increment);
                            if (capturedLoop)
                            {
                                var nextIteration = Call("__tsnet_frame_clone", "!tsnet.value", Environment());
                                Line($"memref.store {nextIteration.Name}, {environmentSlot}[%zero_index] : memref<1x!tsnet.value>");
                            }
                            if (n.third != 0) Expression(n.third); Jump(check);
                        }
                        if (guardedLocal == 0)
                        {
                            Mark(check);
                            int test = n.kind == NodeKind.For ? n.right : n.left;
                            if (test == 0) Jump(body);
                            else { var condition = Condition(test); Line($"cf.cond_br {condition.Name}, ^{body}, ^{done}"); terminated = true; }
                        }
                    }
                    if (emitted || n.kind != NodeKind.For || n.right != 0 || breakEdges.Contains(id))
                        Mark(done);
                    initialized = before; loops.Remove(id); breakEdges.Remove(id);
                    (environment, environmentSlot) = outerEnvironment; break;
                }
                case NodeKind.Switch:
                {
                    var discriminant = Expression(n.left);
                    var outerEnvironment = (environment, environmentSlot);
                    EnterScope(id);
                    ResetSwitchBindings(id);
                    var before = new HashSet<int>(initialized);
                    var clauses = new List<Node>();
                    for (int clause = n.children; clause != 0; clause = N(clause).next) clauses.Add(N(clause));
                    var labels = clauses.Select(_ => Label()).ToArray();
                    string done = Label(); int defaultIndex = -1;
                    loops.Add(id, (done, null));
                    var cases = new List<int>(clauses.Count);
                    for (int i = 0; i < clauses.Count; i++)
                        if (clauses[i].left != 0) cases.Add(i);
                        else if (defaultIndex >= 0) throw Error(clauses[i], "Repeated default clause");
                        else defaultIndex = i;
                    string unmatched = defaultIndex >= 0 ? labels[defaultIndex] : done;
                    if (!TryEmitStringSwitch(discriminant, clauses, labels, cases, unmatched))
                        EmitSwitchComparisons(discriminant, clauses, labels, cases, unmatched);
                    bool fallsOut = clauses.Count == 0;
                    for (int i = 0; i < clauses.Count; i++)
                    {
                        initialized = new(before); Mark(labels[i]);
                        for (int child = clauses[i].children; child != 0; child = N(child).next) Statement(child);
                        fallsOut = !terminated;
                        if (fallsOut) Jump(i + 1 < labels.Length ? labels[i + 1] : done);
                    }
                    bool reachesDone = defaultIndex < 0 || fallsOut || breakEdges.Contains(id);
                    loops.Remove(id); breakEdges.Remove(id); initialized = before;
                    if (reachesDone) Mark(done); else terminated = true;
                    (environment, environmentSlot) = outerEnvironment;
                    break;
                }
                case NodeKind.Break: case NodeKind.Continue:
                    AbruptJump(n.left, n.kind == NodeKind.Continue, n); break;
                default: throw Error(n, "Unsupported statement " + n.kind);
            }
        }
    }
}
