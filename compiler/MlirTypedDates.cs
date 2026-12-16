using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> DateTimestampBindings = [];
    internal readonly HashSet<int> DateTimestampConstructions = [];
    internal readonly Dictionary<int, (int Receiver, int Part)> DateTimestampCalls = [];
    // Matches the order in runtime/DateGetters.cs.
    static readonly string[] localDateGetters =
        ["getFullYear", "getMonth", "getDate", "getDay", "getHours", "getMinutes", "getSeconds", "getMilliseconds"];

    internal static bool IsImmediateDate(Node node, Compiler c) =>
        node is { kind: NodeKind.Construct, left: not 0, right: 0, third: 0, fourth: 0 } &&
        get_node(node.left, c) is { kind: NodeKind.BuiltinNamespace } target &&
        is_text(get_token(target.token, c).text, "Date", c) &&
        (node.children == 0 || get_node(node.children, c) is { kind: not NodeKind.Spread, next: 0 });

    internal static bool IsImmediateNumericPartsDate(Node node, Compiler c)
    {
        if (node is not { kind: NodeKind.Construct, left: not 0, right: 0, third: 0, fourth: 0 } ||
            get_node(node.left, c) is not { kind: NodeKind.BuiltinNamespace } target ||
            !is_text(get_token(target.token, c).text, "Date", c)) return false;
        int count = 0;
        for (int argument = node.children; argument != 0; argument = get_node(argument, c).next)
        {
            var value = get_node(argument, c);
            if (value.kind == NodeKind.Spread || value.type == 0 || get_type(value.type, c).kind != TypeKind.Number ||
                ++count > 7) return false;
        }
        return count is >= 2 and <= 7;
    }

    void PlanClosedDates(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var declarations = Declarations.ToLookup(pair => pair.Value.Storage.symbol);
        var candidates = Declarations.Where(entry => entry.Value is
            { Scope: > 0, IsVar: false, IsParameter: false, Source:
                { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0, constant: true } source } &&
            !Captured.Contains(source.symbol) && declarations[source.symbol].Count() == 1 &&
            (IsImmediateDate(N(source.left), c) || IsImmediateNumericPartsDate(N(source.left), c))).ToArray();
        if (candidates.Length == 0) return;
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        foreach (var (declaration, binding) in candidates)
        {
            var source = binding.Source;
            if (incoming[source.left] != 1 || !names.Contains(source.symbol)) continue;
            var calls = new Dictionary<int, (int Receiver, int Part)>();
            if (!names[source.symbol].All(receiver => AddGetter(declaration, receiver, calls))) continue;
            DateTimestampBindings.Add(source.symbol);
            DateTimestampConstructions.Add(source.left);
            foreach (var (call, plan) in calls) DateTimestampCalls.Add(call, plan);
        }

        bool AddGetter(int declaration, int receiver, Dictionary<int, (int Receiver, int Part)> calls)
        {
            int member = Parents.at(receiver);
            int call = Parents.at(member);
            if (incoming[receiver] != 1 || incoming[member] != 1 || incoming[call] != 1 ||
                N(member) is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 } property ||
                property.left != receiver || N(call) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0, children: 0 } getter ||
                getter.left != member || !BindingPrecedes(declaration, receiver, incoming, c)) return false;
            int part = GetterPart(property.name);
            return part != -2 && calls.TryAdd(call, (receiver, part));
        }

        int GetterPart(int name)
        {
            if (is_text(name, "getTime", c)) return -1;
            int part = Array.FindIndex(localDateGetters, getter => is_text(name, getter, c));
            return part < 0 ? -2 : part;
        }
    }
}

internal sealed partial class MlirFrontend
{
    void DeclareTypedDateHelpers()
    {
        module.AppendLine("  func.func private @__tsnet_date_now() -> f64");
        module.AppendLine("  func.func private @__tsnet_clip_date(f64) -> f64");
        module.AppendLine("  func.func private @__tsnet_parse_date(!tsnet.string) -> f64");
        module.AppendLine("  func.func private @__tsnet_date_from_primitive(!tsnet.primitive_value) -> f64");
        module.AppendLine("  func.func private @__tsnet_date_from_numeric_parts(f64, f64, f64, f64, f64, f64, f64) -> f64");
        if (captures.DateTimestampCalls.Count != 0)
            module.AppendLine("  func.func private @__tsnet_local_date_field(f64, i32) -> f64");
    }

    static void BindTypedDateHelpers(Dictionary<string, MlirExternalBinding> bindings)
    {
        bindings.Add("__tsnet_date_now", new("Tsnet.Runtime", "", "Js", "MlirDateNow"));
        bindings.Add("__tsnet_clip_date", new("Tsnet.Runtime", "", "Js", "MlirClipDate"));
        bindings.Add("__tsnet_parse_date", new("Tsnet.Runtime", "", "Js", "MlirParseDate"));
        bindings.Add("__tsnet_date_from_primitive", new("Tsnet.Runtime", "", "Js", "MlirDateFromPrimitive"));
        bindings.Add("__tsnet_date_from_numeric_parts", new("Tsnet.Runtime", "", "Js", "MlirDateFromNumericParts"));
        bindings.Add("__tsnet_local_date_field", new("Tsnet.Runtime", "", "Js", "MlirLocalDateField"));
    }

    sealed partial class Body
    {
        bool IsDateBuiltin(int id) => N(id) is { kind: NodeKind.BuiltinNamespace } builtin &&
            owner.Op(builtin) == "Date";

        bool ImmediateDate(Node node) => MlirCapturePlan.IsImmediateDate(node, C) ||
            MlirCapturePlan.IsImmediateNumericPartsDate(node, C);

        bool IsDateNowCall(Node call, Node target) =>
            call is { right: 0, third: 0, fourth: 0, children: 0 } &&
            target is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
            owner.Text(target.name) == "now" && IsDateBuiltin(target.left);

        Value DateTimestamp(Node node)
        {
            if (node.children == 0) return Call("__tsnet_date_now", "f64");
            var arguments = new List<int>();
            for (int argument = node.children; argument != 0; argument = N(argument).next)
                arguments.Add(argument);
            if (arguments.Count > 1)
            {
                if (!MlirCapturePlan.IsImmediateNumericPartsDate(node, C))
                    throw RejectTyped(node, "A multipart Date needs numeric components");
                var parts = arguments.Select(argument =>
                    NumericValue(Expect(Expression(argument), "f64", N(argument)), N(argument))).ToList();
                if (parts.Count == 2) parts.Add(Constant(1));
                while (parts.Count < 7) parts.Add(Constant(0));
                return Call("__tsnet_date_from_numeric_parts", "f64", parts.ToArray());
            }
            return DateInput(node.children);

            Value DateInput(int id)
            {
                id = Unwrap(id);
                var logical = N(id);
                if (logical.kind == NodeKind.Undefined)
                {
                    if (logical.left != 0) DiscardExpression(logical.left);
                    return Constant(double.NaN);
                }
                if (logical.kind == NodeKind.Null) return Constant(0);
                if (logical.kind == NodeKind.Conditional)
                    return DateBranch(Condition(logical.left), () => DateInput(logical.right),
                        () => DateInput(logical.third), logical);
                if (!IsLogicalExpression(id)) return ConvertInput(Expression(id));

                int leftId = Unwrap(logical.left);
                if (N(leftId).kind is NodeKind.Null or NodeKind.Undefined)
                {
                    var missingDate = DateInput(leftId);
                    return owner.Op(logical) == "||" ? DateInput(logical.right) : missingDate;
                }
                var left = Expression(leftId);
                var test = Truthy(left, logical);
                return owner.Op(logical) == "||" ?
                    DateBranch(test, () => ConvertInput(left), () => DateInput(logical.right), logical) :
                    DateBranch(test, () => DateInput(logical.right), () => ConvertInput(left), logical);
            }

            Value DateBranch(Value test, Func<Value> whenTrue, Func<Value> whenFalse, Node source)
            {
                var prior = initialized;
                return Merge(test, () => Emit(whenTrue), () => Emit(whenFalse), source);

                Value Emit(Func<Value> arm)
                {
                    initialized = new(prior);
                    try { return arm(); }
                    finally { initialized = prior; }
                }
            }

            int Unwrap(int id)
            {
                while (N(id) is { kind: NodeKind.Assert, left: not 0, type: not 0 } assertion && owner.Op(assertion) == "as" &&
                    get_type(assertion.type, C).kind is TypeKind.Any or TypeKind.Unknown)
                    id = assertion.left;
                return id;
            }

            Value ConvertInput(Value input)
            {
                if (input.Type == "i1") input = BooleanNumber(input);
                if (input.Type == "f64") return Call("__tsnet_clip_date", "f64", NumericValue(input, node));
                if (input.Type == PrimitiveValueStorage) return Call("__tsnet_date_from_primitive", "f64", input);
                if (input.Type == "!tsnet.string")
                    return input.Defined == null ? Parsed() :
                        Merge(Defined(input), Parsed, () => Constant(double.NaN), node);
                throw RejectTyped(node, "A numeric Date conversion requires a typed primitive");

                Value Parsed() => Call("__tsnet_parse_date", "f64", input with { Defined = null });
            }
        }

        Value DateTimestampField(int receiver, int part)
        {
            var value = Expression(receiver);
            return part < 0 ? value : Call("__tsnet_local_date_field", "f64", value, Integer(part));
        }
    }
}
