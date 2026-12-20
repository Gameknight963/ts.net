using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, string> ClosedScalarReturns = [];
    internal readonly Dictionary<int, string> ClosedScalarLocals = [];
    internal readonly HashSet<int> ClassArrayScalarLocals = [];
    internal readonly HashSet<int> PrimitiveReturnCalls = [];
    internal readonly HashSet<int> FalseOrStringReturnCalls = [];
    internal readonly HashSet<int> FalseOrStringReturnFunctions = [];

    void PlanClosedScalarReturns(Compiler c, bool earlyStringJoins = false)
    {
        if (earlyStringJoins && !PlainClasses.HasClassArrayMethods) return;
        bool hasRootCandidates = RootFunctions.Values.Any(function => get_type(function.type, c).kind == TypeKind.Any);
        if (!hasRootCandidates && !PlainClasses.HasClassCallSites && RegExpMatchReads.Count == 0) return;

        Node N(int id) => get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        var values = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var returns = ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(ReturnOwner);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        if (!earlyStringJoins) PlanClassArrayLocals(c, names, incoming);
        var scalarCalls = PlanClassScalarReturns(c, names, returns, incoming, earlyStringJoins);
        if (!earlyStringJoins)
            PlanScalarLocals(c, names, incoming, scalarCalls);
        if (earlyStringJoins || !hasRootCandidates) return;
        var candidates = new List<(Node Function, int[] Calls, int[] Expressions)>();
        foreach (var (function, calls, _) in MlirPlainClasses.FindRootCallSites(c, this, names, values, incoming,
            canOmit: MlirPlainClasses.OrdinaryDefaultParameter, supportsDefault: MlirPlainClasses.OrdinaryDefaultParameter))
        {
            if (!RootFunctions.ContainsKey(function.symbol) || get_type(function.type, c).kind != TypeKind.Any ||
                ClosedScalarReturns.ContainsKey(function.symbol)) continue;
            if (calls.All(IsStatementCall) && !PlainClasses.ErasedFunctions.Contains(function.symbol) &&
                HasOnlyBareReturns(function.left, c))
            {
                PlainClasses.VoidFunctions.Add(function.symbol);
                continue;
            }
            var expressions = MlirPlainClasses.RecordReturnExpressions(function, c, this, returns, incoming);
            if (expressions.Length == 0) continue;
            NodeKind kind = N(expressions[0]).kind;
            string storage = kind switch {
                NodeKind.Number => "f64",
                NodeKind.Boolean => "i1",
                NodeKind.String => "!tsnet.string",
                _ => null
            };
            if (storage != null && expressions.All(id => incoming[id] == 1 && N(id) is
                { left: 0, right: 0, third: 0, fourth: 0, children: 0 } literal && literal.kind == kind))
                ClosedScalarReturns.Add(function.symbol, storage);
            else if (expressions.All(id => incoming[id] == 1))
                candidates.Add((function, calls, expressions));
        }

        var callKinds = new Dictionary<int, PrimitiveResultKinds>();
        bool changed;
        do
        {
            changed = false;
            foreach (var (function, calls, expressions) in candidates)
            {
                if (ClosedScalarReturns.ContainsKey(function.symbol)) continue;
                var kinds = PrimitiveResultKinds.None;
                foreach (int expression in expressions)
                    kinds |= ResultKinds(expression);
                if (kinds.HasFlag(PrimitiveResultKinds.Other) || !HasMixedKinds(kinds)) continue;
                ClosedScalarReturns.Add(function.symbol, PrimitiveValueStorage);
                bool falseOrString = kinds == (PrimitiveResultKinds.String | PrimitiveResultKinds.False);
                if (falseOrString) FalseOrStringReturnFunctions.Add(function.symbol);
                foreach (int call in calls)
                {
                    callKinds.Add(call, kinds);
                    PrimitiveReturnCalls.Add(call);
                    if (falseOrString) FalseOrStringReturnCalls.Add(call);
                }
                changed = true;
            }
        } while (changed);

        PrimitiveResultKinds ResultKinds(int id)
        {
            if (callKinds.TryGetValue(id, out var forwarded)) return forwarded;
            var expression = N(id);
            return expression.kind switch
            {
                NodeKind.Undefined => PrimitiveResultKinds.Undefined,
                NodeKind.Null => PrimitiveResultKinds.Null,
                NodeKind.Boolean when is_text(get_token(expression.token, c).text, "false", c) => PrimitiveResultKinds.False,
                _ when expression.type != 0 => get_type(expression.type, c).kind switch
                {
                    TypeKind.Number => PrimitiveResultKinds.Number,
                    TypeKind.String => PrimitiveResultKinds.String,
                    TypeKind.Boolean => PrimitiveResultKinds.Boolean,
                    _ => PrimitiveResultKinds.Other
                },
                _ => PrimitiveResultKinds.Other
            };
        }

        bool IsStatementCall(int id)
        {
            int parent = Parents.at(id);
            return incoming[id] == 1 && incoming[parent] == 1 &&
                N(parent) is { kind: NodeKind.Expression } statement && statement.left == id;
        }

        int ReturnOwner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }
    }

    Dictionary<int, string> PlanClassScalarReturns(Compiler c, ILookup<int, int> names, ILookup<int, int> returns, int[] incoming,
        bool earlyStringJoins)
    {
        Node N(int id) => get_node(id, c);
        var candidates = new List<(MlirPlainClasses.RootCallSites Sites, int[] Exits, Dictionary<int, string> Parameters)>();
        var scalarCalls = new Dictionary<int, string>();
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> localDeclarations = null;
        foreach (var sites in PlainClasses.ClosedClassCallSites(c, this, names, incoming,
            supportsRecordPatterns: !earlyStringJoins))
        {
            var function = sites.Function;
            int symbol = function.symbol;
            if (ClosedScalarReturns.TryGetValue(symbol, out var knownReturn))
            {
                if (knownReturn is "f64" or "i1" or "!tsnet.string")
                    foreach (int call in sites.Calls) scalarCalls.Add(call, knownReturn);
                continue;
            }
            if (get_type(function.type, c).kind is not (TypeKind.Any or TypeKind.Unknown) ||
                PlainClasses.VoidFunctions.Contains(symbol) ||
                PlainClasses.RecordResults.ContainsKey(symbol) || PlainClasses.ListResults.ContainsKey(symbol) ||
                OwnedArrayReturns.ContainsKey(symbol) || RegExpReturns.Contains(symbol) ||
                ByteRecordReturns.Contains(symbol) || ErrorResults.Contains(symbol) ||
                ReturnedClosureFactories.ContainsKey(symbol) || NumberPromiseReturns.Contains(symbol))
                continue;
            var exits = MlirPlainClasses.RecordReturnExpressions(function, c, this, returns, incoming)
                .Where(exit => !InEarlyDeadBranch(exit, c, incoming)).ToArray();
            if (exits.Length == 0 || exits.Any(exit => incoming[exit] != 1)) continue;
            var parameters = new Dictionary<int, string>();
            foreach (int id in MlirPlainClasses.CallbackNodes(c, function.children))
            {
                var parameter = N(id);
                if (EmptyOptionParameters.Contains(parameter.symbol) || IsOmittedOptionBinding(parameter.symbol) ||
                    ProjectedCallbackBindings.Contains(parameter.symbol) || ProjectedCallbackArguments.Contains(parameter.symbol))
                    continue;
                string storage = ClosedScalarParameters.GetValueOrDefault(parameter.symbol);
                if (storage is "f64" or "i1" or "!tsnet.string") parameters.Add(parameter.symbol, storage);
                if (PlainClasses.RecordPatterns.TryGetValue(parameter.right, out var pattern))
                    foreach (var binding in pattern)
                        if (RecordScalarStorage(binding.Field) is {} fieldStorage)
                            parameters.Add(binding.Symbol, fieldStorage);
            }
            candidates.Add((sites, exits, parameters));
        }

        bool changed;
        do
        {
            changed = false;
            for (int index = candidates.Count - 1; index >= 0; index--)
            {
                var (sites, exits, parameters) = candidates[index];
                int function = get_symbol(sites.Function.symbol, c).function;
                var present = exits.Where(exit => !ExplicitUndefined(exit)).ToArray();
                if (present.Length == 0) continue;
                string storage = ResultStorage(present[0], parameters, function);
                if (storage == null || !exits.All(exit => ExplicitUndefined(exit) ||
                    ResultStorage(exit, parameters, function) == storage)) continue;
                ClosedScalarReturns.Add(sites.Function.symbol, storage);
                foreach (int call in sites.Calls) scalarCalls.Add(call, storage);
                candidates.RemoveAt(index);
                changed = true;
            }
        } while (changed);

        return scalarCalls;

        bool ExplicitUndefined(int id) => N(id) is
            { kind: NodeKind.Undefined, left: 0, right: 0, third: 0, fourth: 0, children: 0 };

        string ResultStorage(int id, Dictionary<int, string> parameters, int function)
        {
            while (incoming[id] == 1 && N(id) is
                { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } assertion &&
                get_type(assertion.type, c).kind is TypeKind.Any or TypeKind.Unknown &&
                is_text(get_token(assertion.token, c).text, "as", c))
                id = assertion.left;
            if (incoming[id] != 1) return null;
            var result = N(id);
            if (result.kind == NodeKind.Call)
            {
                int receiver = MethodReceiver(result, "join", c);
                if (receiver != 0 && IsTypedStringArrayExpression(receiver, c, requirePresent: true) &&
                    (result.children == 0 || incoming[result.children] == 1 &&
                        N(result.children) is { kind: NodeKind.String, left: 0, next: 0 }))
                    return "!tsnet.string";
                if (scalarCalls.TryGetValue(id, out string storage)) return storage;
                if (PlainClasses.ClassMethodCalls.Contains(id) && PlainClasses.Calls.TryGetValue(id, out int target))
                    return ClosedScalarReturns.GetValueOrDefault(target) == "!tsnet.string" ? "!tsnet.string" : null;
                return null;
            }
            if (earlyStringJoins) return null;
            return result.kind switch
            {
                NodeKind.Number when Literal(result) => "f64",
                NodeKind.Boolean when Literal(result) => "i1",
                NodeKind.String when Literal(result) => "!tsnet.string",
                NodeKind.Binary or NodeKind.Conditional when PresentString(id, 48) => "!tsnet.string",
                NodeKind.Name => parameters.GetValueOrDefault(result.symbol) ?? LocalStorage(id, result.symbol, function),
                NodeKind.Property when PlainClasses.Reads.TryGetValue(id, out var field) &&
                    !PlainClasses.RecordFieldSelections.ContainsKey(id) &&
                    !PlainClasses.RecordChoiceReads.ContainsKey(id) &&
                    !PlainClasses.RecordVariantReads.ContainsKey(id) &&
                    !PlainClasses.ConstantFieldReads.ContainsKey(id) => RecordScalarStorage(field),
                NodeKind.Index => IndexedClassArrayStorage(id, c),
                _ => null
            };
        }

        string LocalStorage(int read, int symbol, int function)
        {
            if (Captured.Contains(symbol) || LocalArrowCells.ContainsKey(symbol) || BindingAlreadyTyped(symbol) ||
                StringOrByteViewLocals.Contains(symbol)) return null;
            if (ClassArrayScalarLocals.Contains(symbol)) return ClosedScalarLocals[symbol];
            localDeclarations ??= Declarations.ToLookup(entry => entry.Value.Storage.symbol);
            var entries = localDeclarations[symbol];
            if (entries.Count() != 1) return null;
            var (declaration, binding) = entries.Single();
            if (binding is not { Scope: > 0, IsParameter: false, IsVar: false, Source:
                { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 } } ||
                !InsideFunctionBody(declaration, function, incoming, c) ||
                !BindingPrecedes(declaration, read, incoming, c)) return null;
            if (ClosedScalarLocals.TryGetValue(symbol, out string storage)) return storage;
            // Stores already check the local's representation. The return
            // carries the slot's presence bit, even for a declared string.
            return binding.Storage.type != 0 && get_type(binding.Storage.type, c).kind == TypeKind.String
                ? "!tsnet.string" : null;
        }

        bool PresentString(int id, int budget)
        {
            if (id == 0 || budget == 0 || incoming[id] != 1) return false;
            var value = N(id);
            if (value is { kind: NodeKind.String } literal) return Literal(literal);
            if (value is { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
                is_text(get_token(value.token, c).text, "+", c))
                return PresentString(value.left, budget - 1) || PresentString(value.right, budget - 1);
            return value is { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 } &&
                PresentString(value.right, budget - 1) && PresentString(value.third, budget - 1);
        }

        // Scalar return storage selects the payload. The return ABI still
        // carries the presence bit for fields that can be undefined.
        string RecordScalarStorage(MlirPlainClasses.Field field) =>
            field is { Nested: null, ArraySlot: 0, StoredClosure: 0, RecordSnapshot: 0, RowLayout: null,
                Alternative: null, MethodSymbol: 0 } && field.CallbackSignature.symbol == 0
                ? PayloadFieldStorage(field) switch
                {
                    "f64" or "!tsnet.number" => "f64",
                    "i1" or "!tsnet.optional_boolean" => "i1",
                    "!tsnet.string" or "!tsnet.optional_string" => "!tsnet.string",
                    _ => null
                } : null;

        static bool Literal(Node node) => node is { left: 0, right: 0, third: 0, fourth: 0, children: 0 };
    }

    void PlanUninitializedStringLocals(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var candidates = Declarations.GroupBy(entry => entry.Value.Storage.symbol)
            .Where(group => group.Count() == 1 && Candidate(group.Single().Value)).ToArray();
        if (candidates.Length == 0) return;

        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var owner = MlirPlainClasses.UniqueSyntaxOwners(c, Parents, incoming);
        foreach (var group in candidates)
        {
            int declaration = group.Single().Key;
            int function = owner(declaration);
            bool hasStringWrite = false;
            if (function != 0 && names[group.Key].All(Audit) && hasStringWrite)
                ClosedScalarLocals.TryAdd(group.Key, "!tsnet.string");

            bool Audit(int id)
            {
                if (owner(id) != function || !BindingPrecedes(declaration, id, incoming, c)) return false;
                int parent = Parents.at(id);
                var use = N(parent);
                if (use.left != id || !PlainAssignment(use, c))
                    return MlirPlainClasses.ReadOnlyUse(id, c, Parents);
                if (incoming[parent] != 1 || incoming[use.right] != 1) return false;
                var value = N(use.right);
                if (value.kind == NodeKind.Undefined) return true;
                if (value.type == 0 || get_type(value.type, c).kind != TypeKind.String ||
                    value.kind is NodeKind.Assert or NodeKind.Null) return false;
                hasStringWrite = true;
                return true;
            }
        }

        bool Candidate(MlirLexicalBinding binding)
        {
            var local = binding.Source;
            return binding is { Scope: > 0, IsVar: false, IsParameter: false } &&
                local is { kind: NodeKind.Variable, constant: false, type: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                get_type(local.type, c).kind == TypeKind.Any && !Captured.Contains(local.symbol) &&
                !LocalArrowCells.ContainsKey(local.symbol) && !BindingAlreadyTyped(local.symbol) &&
                !StringOrByteViewLocals.Contains(local.symbol) &&
                (local.left == 0 || N(local.left) is { kind: NodeKind.Undefined, left: 0 });
        }
    }

    void PlanScalarLocals(Compiler c, ILookup<int, int> names, int[] incoming, Dictionary<int, string> scalarCalls)
    {
        if (scalarCalls.Count == 0 && RegExpMatchReads.Count == 0 ||
            names.SelectMany(group => group).Any(id => is_text(get_node(id, c).name, "eval", c))) return;
        var declarationCounts = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        foreach (var (id, binding) in Declarations)
        {
            var local = binding.Source;
            int symbol = local.symbol;
            if (binding.Scope <= 0 || binding.IsParameter || binding.IsVar ||
                local is not { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0, type: not 0 } ||
                get_type(local.type, c).kind is not (TypeKind.Any or TypeKind.Unknown) ||
                incoming[local.left] != 1 || declarationCounts[symbol].Count() != 1 ||
                Captured.Contains(symbol) || LocalArrowCells.ContainsKey(symbol) || ClosedScalarLocals.ContainsKey(symbol) ||
                BindingAlreadyTyped(symbol) || PlainClasses.Lists.ContainsKey(symbol) || RegExpBindings.Contains(symbol) ||
                ErrorBindings.Contains(symbol) || StringOrByteViewLocals.Contains(symbol)) continue;
            string storage = IsRegExpStringRead(local.left) ? "!tsnet.string" :
                IndexedClassArrayStorage(local.left, c) ?? scalarCalls.GetValueOrDefault(local.left);
            if (storage != null && names[symbol].All(read => incoming[read] == 1 && BindingPrecedes(id, read, incoming, c) &&
                MlirPlainClasses.ReadOnlyUse(read, c, Parents)))
                ClosedScalarLocals.Add(symbol, storage);
        }
    }

    string IndexedClassArrayStorage(int id, Compiler c)
    {
        Node N(int syntax) => get_node(syntax, c);
        var index = N(id);
        if (index.kind != NodeKind.Index || index.left == 0 || index.right == 0 ||
            N(index.left).kind != NodeKind.Property || N(index.right).type == 0 ||
            get_type(N(index.right).type, c).kind != TypeKind.Number ||
            !PlainClasses.Reads.TryGetValue(index.left, out var field)) return null;
        return PayloadFieldStorage(field) switch
        {
            NumericArrayStorage => "f64",
            StringArrayStorage => "!tsnet.string",
            _ => null
        };
    }

    void PlanClassArrayLocals(Compiler c, ILookup<int, int> names, int[] incoming)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => Parents.at(id);
        var variables = Enumerable.Range(1, c.node_store.count())
            .Where(id => N(id).kind == NodeKind.Variable).ToArray();
        var declarations = variables.ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;

        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }

        foreach (int id in variables)
        {
            var local = N(id);
            if (local is not { symbol: not 0, type: not 0, left: not 0,
                right: 0, third: 0, children: 0 } ||
                local.fourth != 0 && (N(local.fourth).kind != NodeKind.String ||
                    !is_text(get_token(N(local.fourth).token, c).text, "var", c)) ||
                get_type(local.type, c).kind is not (TypeKind.Any or TypeKind.Unknown) ||
                declarations[local.symbol].Count() != 1 || incoming[id] != 1 ||
                incoming[local.left] != 1 || Parent(local.left) != id ||
                Captured.Contains(local.symbol) || LocalArrowCells.ContainsKey(local.symbol) ||
                ClosedScalarLocals.ContainsKey(local.symbol) || BindingAlreadyTyped(local.symbol) ||
                IndexedClassArrayStorage(local.left, c) is not {} storage) continue;
            int owner = Owner(id);
            if (owner == 0 || !names[local.symbol].Any() ||
                !names[local.symbol].All(read => incoming[read] == 1 && Owner(read) == owner &&
                    BindingPrecedes(id, read, incoming, c) && ValidUse(read))) continue;
            ClosedScalarLocals.Add(local.symbol, storage);
            ClassArrayScalarLocals.Add(local.symbol);

            bool ValidUse(int read)
            {
                int assignmentId = Parent(read);
                var assignment = N(assignmentId);
                if (assignment.kind != NodeKind.Assign || assignment.left != read)
                    return MlirPlainClasses.ReadOnlyUse(read, c, Parents);
                int statementId = Parent(assignmentId);
                return MlirCapturePlan.PlainAssignment(assignment, c) &&
                    incoming[assignmentId] == 1 && incoming[assignment.right] == 1 &&
                    N(statementId) is { kind: NodeKind.Expression } statement &&
                    incoming[statementId] == 1 && statement.left == assignmentId &&
                    IndexedClassArrayStorage(assignment.right, c) == storage;
            }
        }
    }

    [Flags]
    enum PrimitiveResultKinds
    {
        None = 0, Number = 1, String = 2, Boolean = 4, False = 8, Undefined = 16, Null = 32, Other = 64
    }

    static bool HasMixedKinds(PrimitiveResultKinds kinds)
    {
        if (kinds.HasFlag(PrimitiveResultKinds.False))
            kinds = (kinds & ~PrimitiveResultKinds.False) | PrimitiveResultKinds.Boolean;
        int bits = (int)kinds;
        return (bits & (bits - 1)) != 0;
    }
}
