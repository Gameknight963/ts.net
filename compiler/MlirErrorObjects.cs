using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string ErrorStorage = "!tsnet.error";
    internal readonly HashSet<int> ErrorValues = [];
    internal readonly HashSet<int> ErrorBindings = [];
    internal readonly HashSet<int> ErrorResults = [];
    internal readonly Dictionary<int, int> ErrorBindingOrigins = [];
    internal readonly Dictionary<int, MlirPlainClasses.Field[]> ErrorLayouts = [];
    internal readonly Dictionary<int, MlirPlainClasses.Field> ErrorFieldReads = [];
    internal readonly Dictionary<int, MlirPlainClasses.Field> ErrorFieldWrites = [];
    internal bool TypedErrorBuiltinsSafe;
    static readonly string[] ErrorInheritedMembers = ["message", "name", "stack", "cause", "constructor", "__proto__", "toString",
        "toLocaleString", "valueOf", "hasOwnProperty", "isPrototypeOf", "propertyIsEnumerable", "__defineGetter__", "__defineSetter__",
        "__lookupGetter__", "__lookupSetter__"];

    void PlanErrorObjects(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        bool stableBuiltins = TypedErrorBuiltinsSafe = HasStableErrorBuiltins(ids, N, Parents, IsOmittedStackCaptureProperty, c);
        var constructors = stableBuiltins ? ids.Where(id => IsPlainErrorConstruction(N(id), c)).ToArray() : [];
        if (constructors.Length == 0) return;
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var calls = MlirPlainClasses.FindRootCallSites(c, this, names, functionValues, incoming)
            .Concat(LocalArrowFunctions.Values.Select(arrow => arrow.Sites))
            .GroupBy(group => group.Function.symbol).Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single().Calls);
        var module = ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var returns = ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(EnclosingFunction);
        var pending = new Queue<int>(constructors);
        var origins = constructors.ToDictionary(id => id);
        var waiting = new HashSet<int>();
        var returnCandidates = new Dictionary<int, int[]>();
        var declarationCounts = Declarations.Values.ToLookup(binding => binding.Storage.symbol);

        // Error is structural in TypeScript. Only a known allocation, or a
        // binding or closed return fed entirely by such allocations, has this ABI.
        while (true)
        {
            while (pending.TryDequeue(out int id))
            {
                if (incoming[id] != 1 || !ErrorValues.Add(id)) continue;
                int parent = Parents.at(id);
                var use = N(parent);
                int origin = origins.GetValueOrDefault(id);
                if (use is { kind: NodeKind.Variable, constant: true, right: 0, third: 0, fourth: 0 } &&
                    use.left == id && Declarations.TryGetValue(parent, out var binding) &&
                    !binding.IsVar && !binding.IsParameter && declarationCounts[use.symbol].Count() == 1 &&
                    (binding.Scope != 0 || module.Contains(parent)) &&
                    (!Captured.Contains(use.symbol) || module.Contains(parent)) &&
                    names[use.symbol].All(read => MlirPlainClasses.ReadOnlyUse(read, c, Parents, stopAtOuterProperty: true)))
                {
                    if (ErrorBindings.Add(use.symbol))
                    {
                        if (origin != 0 && !module.Contains(parent)) ErrorBindingOrigins.Add(use.symbol, origin);
                        foreach (int read in names[use.symbol])
                        {
                            if (ErrorBindingOrigins.ContainsKey(use.symbol)) origins[read] = origin;
                            pending.Enqueue(read);
                        }
                    }
                }
                else if (use.kind == NodeKind.Assert && use.left == id &&
                    get_type(use.type, c).kind is TypeKind.Any or TypeKind.Unknown or TypeKind.Shape)
                {
                    if (origin != 0) origins[parent] = origin;
                    pending.Enqueue(parent);
                }
                else if (use.kind == NodeKind.Return && use.left == id)
                {
                    int function = EnclosingFunction(parent);
                    if (function == 0 || !calls.ContainsKey(N(function).symbol) ||
                        returnCandidates.ContainsKey(function) ||
                        !MlirPlainClasses.AlwaysReturnsOrThrows(N(function).left, c)) continue;
                    var sites = returns[function].Select(site => N(site).left).ToArray();
                    if (sites.Contains(0)) continue;
                    returnCandidates.Add(function, sites);
                    waiting.Add(function);
                }
            }
            foreach (int function in waiting.Where(id => returnCandidates[id].All(ErrorValues.Contains)).ToArray())
            {
                int symbol = N(function).symbol;
                ErrorResults.Add(symbol);
                waiting.Remove(function);
                foreach (int call in calls[symbol]) pending.Enqueue(call);
            }
            if (pending.Count == 0) break;
        }
        PlanErrorFields();

        void PlanErrorFields()
        {
            var fields = new Dictionary<(int Origin, int Name), MlirPlainClasses.Field>();
            var writes = new Dictionary<int, (int Origin, int Name, string Storage)>();
            foreach (int id in ids)
            {
                var assignment = N(id);
                if (assignment is not { kind: NodeKind.Assign, right: not 0, third: 0, fourth: 0, children: 0 } ||
                    !is_text(get_token(assignment.token, c).text, "=", c) ||
                    !OwnMember(assignment.left, out var member) ||
                    !origins.TryGetValue(member.left, out int origin)) continue;
                int constructorName = ErrorConstructorName(N(origin), c);
                if (constructorName != 0 && !is_text(constructorName, "Error", c)) continue;
                var value = N(assignment.right);
                if (value.type == 0 || IsExplicitUndefined(assignment.right, c)) continue;
                string storage = get_type(value.type, c).kind switch
                {
                    TypeKind.Number => "!tsnet.number",
                    TypeKind.Boolean => "!tsnet.optional_boolean",
                    TypeKind.String => "!tsnet.optional_string",
                    _ => null
                };
                if (storage == null) continue;
                fields.TryAdd((origin, member.name), new(member.name, 0, storage));
                writes.Add(id, (origin, member.name, storage));
            }
            foreach (var group in fields.GroupBy(field => field.Key.Origin))
                ErrorLayouts.Add(group.Key, group.Select(field => field.Value).ToArray());
            foreach (var (id, (origin, name, storage)) in writes)
                if (fields[(origin, name)].Storage == storage) ErrorFieldWrites.Add(id, fields[(origin, name)]);
            foreach (int id in ids)
                if (origins.TryGetValue(N(id).left, out int origin) && OwnMember(id, out var member) &&
                    fields.TryGetValue((origin, member.name), out var field) && MlirPlainClasses.ReadOnlyUse(id, c, Parents))
                    ErrorFieldReads.Add(id, field);
        }

        bool OwnMember(int id, out Node member)
        {
            member = N(id);
            if (member is not { kind: NodeKind.Property, left: not 0, name: not 0, right: 0, third: 0, fourth: 0, children: 0 })
                return false;
            // These names can represent inherited members, or properties
            // installed by the Error constructor itself.
            int name = member.name;
            return !ErrorInheritedMembers.Any(inherited => is_text(name, inherited, c));
        }

        int EnclosingFunction(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }
    }

    internal static bool IsPlainErrorConstruction(Node node, Compiler c)
    {
        if (node is not { kind: NodeKind.Construct or NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0 }) return false;
        var target = get_node(node.left, c);
        return target.kind == NodeKind.BuiltinError && IsTypedErrorKind(get_token(target.token, c).text, c) &&
            (node.children == 0 || get_node(node.children, c) is { kind: not NodeKind.Spread, next: 0 });
    }

    internal static int TypedErrorKind(int name, Compiler c)
    {
        if (is_text(name, "Error", c)) return 0;
        if (is_text(name, "TypeError", c)) return 1;
        if (is_text(name, "RangeError", c)) return 2;
        if (is_text(name, "ReferenceError", c)) return 3;
        if (is_text(name, "SyntaxError", c)) return 4;
        if (is_text(name, "URIError", c)) return 5;
        if (is_text(name, "EvalError", c)) return 6;
        return -1;
    }

    static bool IsTypedErrorKind(int name, Compiler c) => TypedErrorKind(name, c) >= 0;

    static int ErrorConstructorName(Node node, Compiler c) => node.kind == NodeKind.BuiltinError
        ? get_token(node.token, c).text : 0;

    static bool HasStableErrorBuiltins(IEnumerable<int> ids, Func<int, Node> N, Vector<int> parents,
        Func<int, bool> isOmittedStackCaptureProperty, Compiler c)
    {
        foreach (int id in ids)
        {
            var node = N(id);
            if (node.kind == NodeKind.BuiltinError)
            {
                int parent = parents.at(id);
                var use = N(parent);
                bool directConstruction = use is { kind: NodeKind.Construct or NodeKind.Call, left: var target } && target == id;
                bool directInstanceOf = use.kind == NodeKind.Binary && is_text(get_token(use.token, c).text, "instanceof", c) && use.right == id;
                bool omittedStackCaptureRead = use.kind == NodeKind.Property &&
                    is_text(use.name, "captureStackTrace", c) && isOmittedStackCaptureProperty(parent);
                if (!directConstruction && !directInstanceOf && !omittedStackCaptureRead) return false;
            }
            if (node.kind == NodeKind.Assign && IsErrorConstructorReference(node.left, N, c)) return false;
            bool omittedStackCaptureProperty = node.kind == NodeKind.Property &&
                is_text(node.name, "captureStackTrace", c) && isOmittedStackCaptureProperty(id);
            if (node.kind is NodeKind.Property or NodeKind.Index &&
                IsErrorConstructorReference(node.left, N, c) && !omittedStackCaptureProperty) return false;
        }
        return true;
    }

    static bool IsErrorConstructorReference(int id, Func<int, Node> N, Compiler c)
    {
        if (id == 0) return false;
        var node = N(id);
        if (node.kind is NodeKind.BuiltinError or NodeKind.Name)
            return IsTypedErrorKind(get_token(node.token, c).text, c);
        if (node.kind is not (NodeKind.Property or NodeKind.Index) || node.left == 0) return false;
        if (N(node.left) is { kind: NodeKind.BuiltinNamespace or NodeKind.Name } global &&
            (is_text(get_token(global.token, c).text, "globalThis", c) ||
             is_text(get_token(global.token, c).text, "global", c) ||
             is_text(get_token(global.token, c).text, "self", c) ||
             is_text(get_token(global.token, c).text, "window", c)) &&
            IsTypedErrorKind(node.name, c)) return true;
        return IsErrorConstructorReference(node.left, N, c);
    }
}

internal sealed partial class MlirFrontend
{
    const string ErrorStorage = MlirCapturePlan.ErrorStorage;
    static bool IsErrorStorage(string type) => type == ErrorStorage || type.StartsWith(ErrorStorage + "<", StringComparison.Ordinal);

    string ErrorLayoutType(int origin) => captures.ErrorLayouts.TryGetValue(origin, out var fields)
        ? ErrorStorage + "<{" + string.Join(", ", fields.OrderBy(field => field.Name)
            .Select(field => $"\"{LiteralBytes(field.Name)}\" = {field.Storage}")) + "}>"
        : ErrorStorage;

    void DeclareTypedErrors()
    {
        module.AppendLine($"  func.func private @__tsnet_error_present({ErrorStorage}) -> i1");
        if (captures.ObjectThrowTokens.Count != 0)
            module.AppendLine($"  func.func private @__tsnet_object_throw_token() -> {ErrorStorage}");
        if (captures.ErrorValues.Count == 0) return;
        module.AppendLine($"  func.func private @__tsnet_typed_error(!tsnet.string, i1, i32) -> {ErrorStorage}");
        module.AppendLine($"  func.func private @__tsnet_error_message({ErrorStorage}) -> !tsnet.string");
        module.AppendLine($"  func.func private @__tsnet_error_name({ErrorStorage}) -> !tsnet.string");
        module.AppendLine($"  func.func private @__tsnet_error_equal({ErrorStorage}, {ErrorStorage}) -> i1");
        module.AppendLine($"  func.func private @__tsnet_error_instanceof({ErrorStorage}, i32) -> i1");
    }

    static void BindTypedErrors(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_error_present", new("Tsnet.Runtime", "", "TypedError", "IsPresent"));
        bindings.Add("__tsnet_object_throw_token", new("Tsnet.Runtime", "", "TypedError", "CreateObjectToken"));
        bindings.Add("__tsnet_typed_error", new("Tsnet.Runtime", "", "TypedError", "Create"));
        bindings.Add("__tsnet_error_message", new("Tsnet.Runtime", "", "TypedError", "ReadMessage"));
        bindings.Add("__tsnet_error_name", new("Tsnet.Runtime", "", "TypedError", "ReadName"));
        bindings.Add("__tsnet_error_equal", new("Tsnet.Runtime", "", "TypedError", "Equal"));
        bindings.Add("__tsnet_error_instanceof", new("Tsnet.Runtime", "", "TypedError", "IsInstanceOf"));
    }

    sealed partial class Body
    {
        Value ConstructTypedError(int id, Node construct)
        {
            int argument = construct.children;
            Value message, present;
            if (argument == 0 || N(argument).kind == NodeKind.Undefined)
            {
                if (argument != 0 && N(argument).left != 0) Expression(N(argument).left);
                message = Text("");
                present = Boolean(false);
            }
            else
            {
                message = Expression(argument);
                if (message.Type != "!tsnet.string")
                    throw RejectTyped(construct, "Error message coercion needs the compatibility runtime");
                present = Defined(message);
            }
            string type = owner.ErrorLayoutType(id);
            int kind = MlirCapturePlan.TypedErrorKind(get_token(N(construct.left).token, C).text, C);
            return type == ErrorStorage ? Call("__tsnet_typed_error", type, message, present, Integer(kind)) :
                Instruction($"\"tsnet.error_new\"({message.Name}, {present.Name}) : (!tsnet.string, i1) -> {type}", type);
        }

        Value AsBaseError(Value error, Node node)
        {
            if (error.Type == ErrorStorage) return error;
            if (!IsErrorStorage(error.Type)) throw RejectTyped(node, "Expected a typed Error receiver");
            return Instruction($"\"tsnet.error_base\"({error.Name}) : ({error.Type}) -> {ErrorStorage}", ErrorStorage);
        }
    }
}
