using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string PrimitiveValueStorage = "!tsnet.primitive_value";
    internal readonly Dictionary<int, (TypeKind Type, bool MayBeUndefined)> PrimitiveReads = [];
    internal readonly HashSet<int> PrimitiveMissingComparisons = [];
    internal readonly HashSet<int> PrimitiveLocals = [];
    internal readonly HashSet<int> PrimitiveStringNullFallbacks = [];
    internal readonly HashSet<int> PrimitiveIndexLocals = [];
    internal readonly HashSet<int> PrimitiveNumericComparisonReads = [];

    internal bool IsPackedPrimitive(int id, Compiler c, int budget = 16)
    {
        if (id == 0 || budget == 0 || ByteLengthNumberFallbacks.Contains(id)) return false;
        if (PrimitiveReturnCalls.Contains(id) || PrimitiveStringNullFallbacks.Contains(id)) return true;
        var node = get_node(id, c);
        if (node.kind == NodeKind.Name)
            return PrimitiveLocals.Contains(node.symbol) || MutableNullableStringLocals.Contains(node.symbol) ||
                ClosedScalarParameters.GetValueOrDefault(node.symbol) == PrimitiveValueStorage;
        if (PlainClasses.Reads.GetValueOrDefault(id)?.Storage == PrimitiveValueStorage) return true;
        if (node is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 }) return false;
        int op = get_token(node.token, c).text;
        bool and = is_text(op, "&&", c);
        if (!and && !is_text(op, "||", c)) return false;
        return (and && IsStringOrByteView(node.left, c) || IsPackedPrimitive(node.left, c, budget - 1)) &&
            CanPackPrimitive(node.right, c, budget - 1) ||
            IsPackedPrimitive(node.right, c, budget - 1) && CanPackPrimitive(node.left, c, budget - 1);
    }

    bool CanPackPrimitive(int id, Compiler c, int budget = 16)
    {
        if (id == 0) return true;
        var node = get_node(id, c);
        return node.kind is NodeKind.Undefined or NodeKind.Null ||
            node.type != 0 && get_type(node.type, c).kind is TypeKind.Number or TypeKind.Boolean or TypeKind.String ||
            IsPackedPrimitive(id, c, budget);
    }

    void PlanPrimitiveLocals(Compiler c, bool nullableStringsOnly = false)
    {
        var fields = nullableStringsOnly ? [] : PlainClasses.Reads.Where(read => read.Value.Storage == PrimitiveValueStorage)
            .Select(read => read.Key).ToHashSet();
        if ((nullableStringsOnly || fields.Count == 0 && NumberStringArrayLiterals.Count == 0 && PrimitiveReturnCalls.Count == 0) &&
            !Declarations.Values.Any(binding => IsStringNullFallback(binding.Source.left, c))) return;
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        foreach (int read in fields)
            AddPrimitivePush(read);
        foreach (int read in fields)
            if (PlainClasses.Reads.TryGetValue(read, out var field) &&
                field.Storage == PrimitiveValueStorage && !PlainClasses.ConstantFieldReads.ContainsKey(read) &&
                TypeOfGuardedRecordFieldRead(read, field, c, Parents, incoming) is {} narrowed)
                PrimitiveReads.TryAdd(read, (narrowed, false));

        foreach (var group in Declarations.GroupBy(entry => entry.Value.Storage.symbol))
        {
            if (group.Count() != 1) continue;
            var (id, binding) = group.Single();
            var local = binding.Source;
            bool stringOrNull = IsStringNullFallback(local.left, c);
            if (nullableStringsOnly && !stringOrNull || PrimitiveLocals.Contains(local.symbol) ||
                binding is not { IsParameter: false, IsVar: false, Scope: > 0 } ||
                local is not { kind: NodeKind.Variable, constant: true, left: not 0, fourth: 0 } ||
                incoming[local.left] != 1 ||
                !stringOrNull && !PrimitiveReturnCalls.Contains(local.left) && !fields.Contains(local.left) &&
                    !IsNumberStringIndexedRead(N(local.left), c) ||
                Captured.Contains(local.symbol) || BindingAlreadyTyped(local.symbol)) continue;
            var reads = names[local.symbol];
            if (!reads.Any() || !reads.All(read => BindingPrecedes(id, read, incoming, c) &&
                    MlirPlainClasses.ReadOnlyUse(read, c, Parents)) ||
                MlirPlainClasses.PrimitiveCallbackReads(local.symbol, reads, c, this, incoming,
                    allowRawRead: read => stringOrNull && OwnRecordInitializer(read) ||
                        FindNumberStringArrayPush(read, c, incoming) != 0 ||
                        PrimitiveReturnCalls.Contains(local.left) && IsConsoleArgument(read),
                    falseOrString: FalseOrStringReturnCalls.Contains(local.left), declaration: id,
                    stringOrNull: stringOrNull) is not {} uses) continue;
            PrimitiveLocals.Add(local.symbol);
            if (stringOrNull) PrimitiveStringNullFallbacks.Add(local.left);
            foreach (var (read, type) in uses.Reads) PrimitiveReads.Add(read, (type, uses.MayBeUndefined));
            PrimitiveMissingComparisons.UnionWith(uses.MissingComparisons);
            foreach (int read in reads)
                if (!uses.Reads.ContainsKey(read)) AddPrimitivePush(read);
        }

        bool OwnRecordInitializer(int read)
        {
            int property = Parents.at(read);
            int record = Parents.at(property);
            return incoming[property] == 1 && incoming[record] == 1 &&
                N(property) is { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, constant: false } member && member.left == read &&
                N(record) is { kind: NodeKind.Object, left: 0, third: 0, fourth: 0, constant: false };
        }

        void AddPrimitivePush(int read)
        {
            int push = FindNumberStringArrayPush(read, c, incoming);
            if (push != 0) NumberStringPrimitivePushes.Add(push);
        }

        TypeKind? TypeOfGuardedRecordFieldRead(int read, MlirPlainClasses.Field field,
            Compiler c, Vector<int> parents, int[] incoming)
        {
            Node N(int id) => id == 0 ? default : get_node(id, c);
            if (N(read) is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } use ||
                N(use.left) is not { kind: NodeKind.Name, symbol: not 0 } receiver) return null;
            int bodyValue = read;
            TypeKind expected = TypeKind.Number;
            if (N(parents.at(read)) is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } length &&
                length.left == read && is_text(length.name, "length", c))
            {
                bodyValue = parents.at(read);
                expected = TypeKind.String;
            }
            if (N(parents.at(bodyValue)) is not { kind: NodeKind.Assign, left: not 0 } assignment || assignment.right != bodyValue ||
                N(assignment.left) is not { kind: NodeKind.Name } target ||
                !is_text(get_token(assignment.token, c).text, "+=", c)) return null;
            int assignId = parents.at(bodyValue), statement = parents.at(assignId), blockId = parents.at(statement);
            if (N(statement) is not { kind: NodeKind.Expression, left: not 0 } expression || expression.left != assignId ||
                incoming[statement] != 1) return null;
            Node branch;
            if (N(blockId) is { kind: NodeKind.If, left: not 0, right: not 0 } directBranch && directBranch.right == statement)
                branch = directBranch;
            else if (N(blockId) is { kind: NodeKind.Block, children: not 0 } body && body.children == statement &&
                N(parents.at(blockId)) is { kind: NodeKind.If, left: not 0, right: not 0 } blockBranch && blockBranch.right == blockId)
                branch = blockBranch;
            else return null;
            if (incoming[branch.left] != 1) return null;
            var condition = N(branch.left);
            if (condition is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } test ||
                !is_text(get_token(test.token, c).text, "===", c)) return null;
            int typeOfId = N(test.left).kind == NodeKind.TypeOf ? test.left :
                N(test.right).kind == NodeKind.TypeOf ? test.right : 0;
            int tagId = typeOfId == test.left ? test.right : typeOfId == test.right ? test.left : 0;
            if (typeOfId == 0 || N(typeOfId) is not { left: not 0, right: 0, third: 0, fourth: 0, children: 0 } typeOf ||
                N(typeOf.left) is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } guarded ||
                N(guarded.left) is not { kind: NodeKind.Name, symbol: not 0 } guardedReceiver) return null;
            bool sameField = PlainClasses.Reads.TryGetValue(typeOf.left, out var guardedField) && Equals(guardedField, field);
            bool tagMatches = is_text(get_token(N(tagId).token, c).text, expected == TypeKind.Number ? "number" : "string", c);
            if (guardedReceiver.symbol != receiver.symbol || guarded.name != use.name || !sameField ||
                PlainClasses.ConstantFieldReads.ContainsKey(typeOf.left) || incoming[read] != 1 ||
                incoming[typeOf.left] != 1 || incoming[guarded.left] != 1 || !tagMatches) return null;
            return expected;
        }

        bool IsConsoleArgument(int read)
        {
            var parent = N(Parents.at(read));
            return parent.kind == NodeKind.Call && builtin(parent.left, text_console, text_log, c);
        }
    }

    internal bool IsStringNullFallback(int id, Compiler c)
    {
        if (id == 0 || get_node(id, c) is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0,
                children: 0 } fallback || !is_text(get_token(fallback.token, c).text, "||", c) ||
            get_node(fallback.right, c) is not { kind: NodeKind.Null, left: 0, right: 0, third: 0, fourth: 0, children: 0 })
            return false;
        return get_node(fallback.left, c) is { type: not 0 } value && get_type(value.type, c).kind == TypeKind.String ||
            PlainClasses.Reads.GetValueOrDefault(fallback.left)?.Storage is "!tsnet.string" or "!tsnet.optional_string";
    }
}

internal sealed partial class MlirPlainClasses
{
    internal sealed record PrimitiveUse(Dictionary<int, TypeKind> Reads, HashSet<int> MissingComparisons,
        bool MayBeUndefined = false, HashSet<int> Inspectors = null);

    internal static PrimitiveUse PrimitiveCallbackReads(int symbol, IEnumerable<int> references,
        Compiler c, MlirCapturePlan captures, int[] incoming, IReadOnlyDictionary<int, int> inspectorInputs = null,
        bool numberOrString = false, Func<int, bool> allowRawRead = null, bool falseOrString = false, int declaration = 0,
        bool stringOrNull = false)
    {
        Node N(int id) => get_node(id, c);
        var result = new Dictionary<int, TypeKind>();
        var comparisons = new HashSet<int>();
        HashSet<int> inspectors = null;
        HashSet<int> deferredStrings = null;
        foreach (int read in references)
        {
            if (incoming[read] != 1) return null;
            int parentId = captures.Parents.at(read);
            var parent = N(parentId);
            if (captures.PlainClasses.PrimitiveRecordInputs.Contains(read)) continue;
            if (parent.kind == NodeKind.TypeOf && parent.left == read) continue;
            if (IsCertifiedArrayTest(parent, c) && parent.children == read) continue;
            if (IsTruthRead(read, c, captures.Parents, incoming)) continue;
            if (inspectorInputs?.TryGetValue(read, out int inspector) == true)
            {
                (inspectors ??= []).Add(inspector);
                continue;
            }
            if (incoming[parentId] == 1 && IsPrimitiveMissingComparison(parent, read, c))
            {
                comparisons.Add(parentId);
                continue;
            }
            if (falseOrString && incoming[parentId] == 1 && FalseComparison(parent, read, c)) continue;
            if (!ReadOnlyUse(read, c, captures.Parents)) return null;
            if (TypeOfGuardedRead(read, symbol, c, captures.Parents, incoming, numberOrString) is {} type)
                result.Add(read, type);
            else if (falseOrString && IsFalseGuardedStringRead(read, symbol, c, captures.Parents, incoming))
                result.Add(read, TypeKind.String);
            else if (allowRawRead?.Invoke(read) != true)
            {
                if ((!falseOrString && !stringOrNull) || declaration == 0) return null;
                (deferredStrings ??= []).Add(read);
            }
        }
        if (deferredStrings != null)
        {
            if (!captures.ReadsHaveValue(declaration, false, deferredStrings, [], c, incoming,
                    presenceOnTrue: test => StringOutcome(test, symbol, c, incoming, stringOrNull))) return null;
            foreach (int read in deferredStrings) result.Add(read, TypeKind.String);
        }
        return new(result, comparisons, MayBeUndefined: numberOrString || falseOrString, Inspectors: inspectors);
    }

    // A known outcome of the condition establishes a string on that path.
    internal static bool? StringOutcome(int id, int symbol, Compiler c, int[] incoming, bool stringOrNull)
    {
        if (id == 0 || incoming[id] != 1) return null;
        var test = get_node(id, c);
        if (test is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
            incoming[test.left] != 1 || incoming[test.right] != 1) return null;
        int op = get_token(test.token, c).text;
        bool and = is_text(op, "&&", c);
        if (and || is_text(op, "||", c))
        {
            bool? left = StringOutcome(test.left, symbol, c, incoming, stringOrNull);
            bool? right = StringOutcome(test.right, symbol, c, incoming, stringOrNull);
            if (left == and || right == and) return and;
            return left == !and && right == !and ? !and : null;
        }
        bool equal = is_text(op, "===", c) || stringOrNull && is_text(op, "==", c);
        if (!equal && !is_text(op, "!==", c) && !(stringOrNull && is_text(op, "!=", c))) return null;
        var first = get_node(test.left, c);
        var second = get_node(test.right, c);
        if (stringOrNull && (first.kind == NodeKind.Name && first.symbol == symbol && second.kind == NodeKind.Null ||
            second.kind == NodeKind.Name && second.symbol == symbol && first.kind == NodeKind.Null))
            return !equal;
        if (first.kind == NodeKind.Name && first.symbol == symbol && FalseComparison(test, test.left, c) ||
            second.kind == NodeKind.Name && second.symbol == symbol && FalseComparison(test, test.right, c))
            return !equal;
        if (second.kind == NodeKind.TypeOf) (first, second) = (second, first);
        return first is { kind: NodeKind.TypeOf, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
            incoming[first.left] == 1 && get_node(first.left, c) is { kind: NodeKind.Name } name && name.symbol == symbol &&
            second is { kind: NodeKind.String, left: 0, right: 0, third: 0, fourth: 0, children: 0 } &&
            is_text(get_token(second.token, c).text, "string", c) ? equal : null;
    }

    static bool FalseComparison(Node test, int value, Compiler c)
    {
        if (test is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
            test.left != value && test.right != value) return false;
        var literal = get_node(test.left == value ? test.right : test.left, c);
        int op = get_token(test.token, c).text;
        return (is_text(op, "===", c) || is_text(op, "!==", c)) &&
            literal.kind == NodeKind.Boolean && is_text(get_token(literal.token, c).text, "false", c);
    }

    static bool IsFalseGuardedStringRead(int read, int symbol, Compiler c, Vector<int> parents, int[] incoming)
    {
        for (int child = read, ancestor = parents.at(read); ancestor != 0; child = ancestor, ancestor = parents.at(ancestor))
        {
            if (incoming[child] != 1 || incoming[ancestor] != 1) return false;
            var branch = get_node(ancestor, c);
            if (branch.kind == NodeKind.Function) break;
            if (branch.left == 0 || incoming[branch.left] != 1 ||
                GuardOutcome(branch, child, c) is not bool whenTrue) continue;
            var test = get_node(branch.left, c);
            if (test is not { kind: NodeKind.Binary, left: not 0, right: not 0 } ||
                incoming[test.left] != 1 || incoming[test.right] != 1) continue;
            int name = get_node(test.left, c).kind == NodeKind.Name ? test.left : test.right;
            if (get_node(name, c) is not { kind: NodeKind.Name } binding || binding.symbol != symbol ||
                !FalseComparison(test, name, c)) continue;
            int op = get_token(test.token, c).text;
            if (is_text(op, whenTrue ? "!==" : "===", c)) return true;
        }
        return false;
    }

    internal static bool IsPrimitiveMissingComparison(Node expression, int value, Compiler c) =>
        expression is { kind: NodeKind.Binary, third: 0, fourth: 0, children: 0 } &&
        (expression.left == value || expression.right == value) &&
        (is_text(get_token(expression.token, c).text, "===", c) ||
         is_text(get_token(expression.token, c).text, "!==", c)) &&
        MlirCapturePlan.IsMissingOwnedArrayValue(expression.left == value ? expression.right : expression.left, c);

    internal static bool IsCertifiedArrayTest(Node call, Compiler c) =>
        call is { kind: NodeKind.Call, left: not 0, children: not 0, right: 0, third: 0, fourth: 0 } &&
        get_node(call.left, c) is { kind: NodeKind.Property } callee &&
        (callee.array_is_array_proof || callee.array_is_array_pending) &&
        get_node(call.children, c) is { kind: not NodeKind.Spread, next: 0 };

    static bool? GuardOutcome(Node branch, int child, Compiler c)
    {
        if (branch.kind is NodeKind.If or NodeKind.Conditional)
        {
            if (child == branch.right) return true;
            if (child == branch.third) return false;
        }
        if (branch.kind == NodeKind.Binary && child == branch.right)
        {
            int op = get_token(branch.token, c).text;
            if (is_text(op, "&&", c)) return true;
            if (is_text(op, "||", c)) return false;
        }
        return null;
    }

    internal static TypeKind? TypeOfGuardedRead(int read, int symbol, Compiler c, Vector<int> parents, int[] incoming,
        bool numberOrString = false)
    {
        Node N(int id) => get_node(id, c);
        for (int child = read, ancestor = parents.at(read); ancestor != 0; child = ancestor, ancestor = parents.at(ancestor))
        {
            if (incoming[child] != 1 || incoming[ancestor] != 1) return null;
            var branch = N(ancestor);
            if (branch.kind == NodeKind.Function) break;
            if (branch.left == 0 || incoming[branch.left] != 1 ||
                GuardOutcome(branch, child, c) is not bool whenTrue) continue;
            var test = N(branch.left);
            if (test is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                incoming[test.left] != 1 || incoming[test.right] != 1) continue;
            int op = get_token(test.token, c).text;
            bool matches = is_text(op, whenTrue ? "===" : "!==", c);
            if (!matches && (!numberOrString ||
                !is_text(op, whenTrue ? "!==" : "===", c))) continue;
            var left = N(test.left);
            var right = N(test.right);
            if (right.kind == NodeKind.TypeOf) (left, right) = (right, left);
            if (left is not { kind: NodeKind.TypeOf, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                right is not { kind: NodeKind.String, left: 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                incoming[left.left] != 1 ||
                N(left.left) is not { kind: NodeKind.Name } name || name.symbol != symbol) continue;
            int tag = get_token(right.token, c).text;
            if (is_text(tag, "number", c)) return matches ? TypeKind.Number : TypeKind.String;
            if (is_text(tag, "string", c)) return matches ? TypeKind.String : TypeKind.Number;
            if (matches && is_text(tag, "boolean", c)) return TypeKind.Boolean;
        }
        return null;
    }
}

internal sealed partial class MlirFrontend
{
    const string PrimitiveValueStorage = MlirCapturePlan.PrimitiveValueStorage;

    void DeclarePrimitiveValues()
    {
        if (!captures.ClosedScalarParameters.ContainsValue(PrimitiveValueStorage) &&
            !captures.ClosedScalarReturns.ContainsValue(PrimitiveValueStorage) &&
            captures.PrimitiveReturnCalls.Count == 0 &&
            captures.PrimitiveReads.Count == 0 &&
            captures.NumberStringArrayLiterals.Count == 0 && captures.PrimitiveLocals.Count == 0 &&
            captures.MutableNullableStringLocals.Count == 0 &&
            captures.StringOrByteViewInitializers.Count == 0 &&
            !captures.PlainClasses.RecordLiterals.Values.Any(fields => fields.Any(field => field.Storage == PrimitiveValueStorage))) return;
        module.AppendLine("""
          func.func private @__tsnet_primitive_undefined() -> !tsnet.primitive_value
          func.func private @__tsnet_primitive_null() -> !tsnet.primitive_value
          func.func private @__tsnet_primitive_number(!tsnet.number) -> !tsnet.primitive_value
          func.func private @__tsnet_primitive_string(!tsnet.optional_string) -> !tsnet.primitive_value
          func.func private @__tsnet_primitive_boolean(!tsnet.optional_boolean) -> !tsnet.primitive_value
          func.func private @__tsnet_primitive_typeof(!tsnet.primitive_value) -> !tsnet.string
          func.func private @__tsnet_primitive_console_text(!tsnet.primitive_value) -> !tsnet.string
          func.func private @__tsnet_primitive_as_number(!tsnet.primitive_value) -> f64
          func.func private @__tsnet_primitive_to_number(!tsnet.primitive_value) -> f64
          func.func private @__tsnet_primitive_as_string(!tsnet.primitive_value) -> !tsnet.string
          func.func private @__tsnet_primitive_as_boolean(!tsnet.primitive_value) -> i1
          func.func private @__tsnet_primitive_is_string(!tsnet.primitive_value) -> i1
          func.func private @__tsnet_primitive_is_number(!tsnet.primitive_value) -> i1
          func.func private @__tsnet_primitive_is_boolean(!tsnet.primitive_value) -> i1
          func.func private @__tsnet_primitive_is_null(!tsnet.primitive_value) -> i1
          func.func private @__tsnet_primitive_is_undefined(!tsnet.primitive_value) -> i1
          func.func private @__tsnet_primitive_truthy(!tsnet.primitive_value) -> i1
          func.func private @__tsnet_primitive_strict_equal(!tsnet.primitive_value, !tsnet.primitive_value) -> i1
          func.func private @__tsnet_primitive_loose_equal(!tsnet.primitive_value, !tsnet.primitive_value) -> i1
        """);
        if (captures.PrimitiveIndexLocals.Count != 0)
            module.AppendLine("""
              func.func private @__tsnet_primitive_nonstring_number(!tsnet.primitive_value) -> f64
              func.func private @__tsnet_primitive_numeric_key(!tsnet.primitive_value) -> f64
              func.func private @__tsnet_primitive_nonstring_key_text(!tsnet.primitive_value) -> !tsnet.string
            """);
    }

    static void BindPrimitiveValues(Dictionary<string, MlirExternalBinding> bindings)
    {
        foreach (var (name, method) in new (string, string)[]
        {
            ("undefined", "Undefined"), ("null", "Null"), ("number", "Number"), ("string", "String"),
            ("boolean", "Boolean"), ("typeof", "TypeOf"), ("console_text", "ConsoleText"),
            ("as_number", "AsNumber"), ("to_number", "ToNumber"), ("as_string", "AsString"), ("as_boolean", "AsBoolean"),
            ("is_string", "IsString"), ("is_number", "IsNumber"), ("is_boolean", "IsBoolean"),
            ("is_null", "IsNull"), ("is_undefined", "IsUndefined"), ("truthy", "IsTruthy"),
            ("strict_equal", "StrictEquals"), ("loose_equal", "LooseEquals")
        })
            bindings.Add($"__tsnet_primitive_{name}", new("Tsnet.Runtime", "", "PrimitiveValue", method));
        bindings.Add("__tsnet_primitive_nonstring_number", new("Tsnet.Runtime", "", "PrimitiveValue", "NonStringNumber"));
        bindings.Add("__tsnet_primitive_numeric_key", new("Tsnet.Runtime", "", "PrimitiveValue", "NumericKey"));
        bindings.Add("__tsnet_primitive_nonstring_key_text", new("Tsnet.Runtime", "", "PrimitiveValue", "NonStringKeyText"));
    }

    sealed partial class Body
    {
        bool PrimitiveTypeofTest(Node test)
        {
            if (test.kind != NodeKind.Binary || owner.Op(test) is not ("==" or "===" or "!=" or "!=="))
                return false;
            var left = N(test.left);
            var right = N(test.right);
            if (right.kind == NodeKind.TypeOf) (left, right) = (right, left);
            return left.kind == NodeKind.TypeOf && right.kind == NodeKind.String &&
                N(left.left) is { kind: NodeKind.Name } value &&
                (owner.StorageType(value) == PrimitiveValueStorage ||
                 owner.captures.NumberStringIterationBindings.Contains(value.symbol) ||
                 owner.captures.PrimitiveLocals.Contains(value.symbol) ||
                 owner.captures.PrimitiveIndexLocals.Contains(value.symbol));
        }

        Value EmitPrimitiveTypeofTest(Node test)
        {
            int typeOf = N(test.left).kind == NodeKind.TypeOf ? test.left : test.right;
            var value = Expect(Expression(N(typeOf).left), PrimitiveValueStorage, test);
            int literal = typeOf == test.left ? test.right : test.left;
            int tag = get_token(N(literal).token, C).text;
            string method = is_text(tag, "string", C) ? "is_string" :
                is_text(tag, "number", C) ? "is_number" :
                is_text(tag, "boolean", C) ? "is_boolean" :
                is_text(tag, "object", C) ? "is_null" :
                is_text(tag, "undefined", C) ? "is_undefined" : null;
            var matches = method == null ? Boolean(false) : Call($"__tsnet_primitive_{method}", "i1", value);
            return owner.Op(test) is "!=" or "!==" ? Not(matches) : matches;
        }

        Value PrimitiveReturn(int id, Node function)
        {
            if (owner.captures.FalseOrStringReturnFunctions.Contains(function.symbol) &&
                !owner.captures.FalseOrStringReturnCalls.Contains(id) &&
                !(N(id).kind == NodeKind.Boolean && owner.Op(N(id)) == "false"))
            {
                var value = Expression(id);
                if (value.Type != "!tsnet.string" || value.Addition != null)
                    throw RejectTyped(N(id), "The return needs a proven string representation");
                return PackPrimitive(value, N(id));
            }
            return PrimitiveArgument(id);
        }

        bool IsPrimitiveParameter(int symbol) =>
            owner.captures.ClosedScalarParameters.GetValueOrDefault(symbol) == PrimitiveValueStorage;

        bool IsPrimitiveArrayTest(Node call) => owner.NoDynamic &&
            MlirPlainClasses.IsCertifiedArrayTest(call, C) &&
            N(call.children) is { kind: NodeKind.Name } argument &&
            (IsPrimitiveParameter(argument.symbol) || owner.captures.NumberStringIterationBindings.Contains(argument.symbol) ||
                owner.captures.PrimitiveLocals.Contains(argument.symbol));

        bool IsProjectedPrimitiveString(int id) =>
            owner.captures.PrimitiveReads.TryGetValue(id, out var read) && read.Type == TypeKind.String;

        Value PrimitiveArgument(int id)
        {
            var node = N(id);
            if (id == 0 || node.kind == NodeKind.Undefined)
            {
                if (node.left != 0) DiscardExpression(node.left);
                return Call("__tsnet_primitive_undefined", PrimitiveValueStorage);
            }
            if (node.kind == NodeKind.Null)
                return Call("__tsnet_primitive_null", PrimitiveValueStorage);
            return PackPrimitive(Expression(id), node);
        }

        Value PackPrimitive(Value value, Node node)
        {
            if (value.Type == PrimitiveValueStorage) return value;
            string tag = value.Type switch
            {
                "f64" => "number",
                "!tsnet.string" => "string",
                "i1" => "boolean",
                _ => null
            };
            if (tag == null || value.Addition != null)
                throw RejectTyped(node, "Expected a proven primitive value");
            return Call($"__tsnet_primitive_{tag}", PrimitiveValueStorage, Pack(value));
        }

        Value ReadPrimitive(Value value, (TypeKind Type, bool MayBeUndefined) read)
        {
            var scalar = read.Type switch
            {
                TypeKind.Number => Call("__tsnet_primitive_as_number", "f64", value),
                TypeKind.String => Call("__tsnet_primitive_as_string", "!tsnet.string", value),
                _ => Call("__tsnet_primitive_as_boolean", "i1", value)
            };
            return read.MayBeUndefined
                ? scalar with { Defined = Not(Call("__tsnet_primitive_is_undefined", "i1", value)).Name }
                : scalar;
        }

        Value CompareMissingPrimitive(Node node)
        {
            bool literalOnLeft = MlirCapturePlan.IsMissingOwnedArrayValue(node.left, C);
            var literal = N(literalOnLeft ? node.left : node.right);
            var primitive = Expression(literalOnLeft ? node.right : node.left);
            string op = owner.Op(node);
            var equal = op is "==" or "!="
                ? Call("__tsnet_primitive_loose_equal", "i1", primitive, PrimitiveArgument(literalOnLeft ? node.left : node.right))
                : Call(literal.kind == NodeKind.Null ? "__tsnet_primitive_is_null" : "__tsnet_primitive_is_undefined",
                    "i1", primitive);
            return op is "!==" or "!=" ? Not(equal) : equal;
        }

        Value CompareCoercedScalars(Value left, Value right)
        {
            var lhs = NumberPayload(left);
            var rhs = NumberPayload(right);
            var equal = Instruction($"arith.cmpf oeq, {lhs.Name}, {rhs.Name} : f64", "i1");
            return PresenceEqual(equal, left, right);

            Value NumberPayload(Value value) => value.Type switch
            {
                "!tsnet.string" => Call("__tsnet_parse_number", "f64", Pack(value)),
                "i1" => BooleanNumber(value),
                _ => value
            };
        }
    }
}
