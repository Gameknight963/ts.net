using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string StringRowListStorage = "!tsnet.clr_string_array_list";
    internal readonly HashSet<int> StringRowListLiterals = [];
    internal readonly HashSet<int> StringRowListPushes = [];
    internal readonly HashSet<int> StringRowListLengths = [];
    internal readonly HashSet<int> StringRowReads = [];
    internal readonly HashSet<int> StringRowIterations = [];
    internal readonly HashSet<int> NullableStringRowBindings = [];

    internal static bool IsStringRowLiteral(int id, Compiler c, int[] incoming)
    {
        if (id == 0 || incoming[id] != 1 || get_node(id, c) is not
            { kind: NodeKind.Array, left: 0, right: 0, third: 0, fourth: 0 } array) return false;
        for (int item = array.children; item != 0;)
        {
            var value = get_node(item, c);
            if (incoming[item] != 1 || value.kind is NodeKind.Spread or NodeKind.Undefined ||
                value.type == 0 || get_type(value.type, c).kind != TypeKind.String) return false;
            item = value.next;
        }
        return true;
    }

    void PlanStringRowLists(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => Parents.at(id);
        bool IsRows(int type) => type != 0 && get_type(type, c) is { kind: TypeKind.Array, element: not 0 } array &&
            get_type(array.element, c) is { kind: TypeKind.Array, element: not 0 } element &&
            get_type(element.element, c).kind == TypeKind.String;
        var roots = Declarations.Values.Where(binding => binding is { Scope: > 0, IsParameter: false, IsVar: false } &&
            binding.Source is { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } &&
            IsRows(binding.Storage.type) && N(binding.Source.left).kind == NodeKind.Array).ToArray();
        if (roots.Length == 0) return;

        var ids = Enumerable.Range(1, c.node_store.count()).ToArray();
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        var functions = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var targets = MlirPlainClasses.FindRootCallSites(c, this, names, functions, incoming)
            .Concat(LocalArrowFunctions.Values.Select(arrow => arrow.Sites))
            .ToDictionary(site => site.Function.symbol);
        var calls = targets.Values.SelectMany(group => group.Calls.Select((call, index) => (call, index, group)))
            .ToDictionary(site => site.call);
        var closureSites = PlainClasses.Calls.Where(call => PlainClasses.ClosureMethods.ContainsKey(call.Value))
            .ToDictionary(call => call.Key, call => call.Value);
        var closureCalls = closureSites.ToLookup(call => call.Value, call => call.Key);
        var returns = ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(Owner);
        foreach (var root in roots) Select(root);

        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }

        void Select(MlirLexicalBinding root)
        {
            var pending = new Queue<int>();
            var lists = new HashSet<int>();
            var listLiterals = new HashSet<int>();
            var lengths = new HashSet<int>();
            var pushes = new HashSet<int>();
            var reads = new HashSet<int>();
            var iterations = new HashSet<int>();
            var rowArguments = new List<int>();
            var nullableRows = new HashSet<int>();
            var rowLiterals = new HashSet<int>();
            var rowBindings = new HashSet<int>();
            var resultFunctions = new HashSet<int>();
            var resultExpressions = new HashSet<int>();
            var requiredResults = new HashSet<int>();
            var listExpressions = new HashSet<int>();
            var requiredArguments = new HashSet<int>();
            var readsWithBindings = new HashSet<int>();

            if (!BindList(root) || !RegisterListLiteral(root.Source.left)) return;
            while (pending.TryDequeue(out int id))
            {
                if (!listExpressions.Add(id)) continue;
                if (incoming[id] != 1) return;
                int parent = Parent(id);
                var reference = N(parent);
                if (reference.kind == NodeKind.Call && reference.left != id && calls.TryGetValue(parent, out var site))
                {
                    if (!PassListArgument(id, site.group, site.index)) return;
                    continue;
                }
                if (reference is { kind: NodeKind.ForOf, constant: true, third: 0 } && reference.right == id)
                {
                    int target = reference.left;
                    if (N(target).kind == NodeKind.Block)
                    {
                        target = N(target).children;
                        if (N(target).next != 0) return;
                    }
                    if (N(target) is not { kind: NodeKind.Variable, constant: true, symbol: not 0 } row ||
                        !Declarations.TryGetValue(target, out var binding) || binding.Scope != parent ||
                        binding.IsParameter || binding.IsVar || Captured.Contains(row.symbol) ||
                        declarations[row.symbol].Count() != 1 || !HasStringArrayElements(row, c)) return;
                    iterations.Add(parent);
                    nullableRows.Add(row.symbol);
                    continue;
                }
                if (reference.left != id || reference.third != 0 || reference.fourth != 0) return;
                switch (reference.kind)
                {
                    case NodeKind.Expression:
                        break;
                    case NodeKind.Variable when reference.right == 0 && Declarations.TryGetValue(parent, out var binding):
                        if (!BindList(binding)) return;
                        break;
                    case NodeKind.Return:
                        if (!PlanReturn(parent, id)) return;
                        break;
                    case NodeKind.Property when reference.right == 0 && reference.children == 0:
                        if (is_text(reference.name, "length", c) &&
                            MlirPlainClasses.ReadOnlyUse(parent, c, Parents, stopAtOuterProperty: true))
                        {
                            lengths.Add(parent);
                            break;
                        }
                        int call = Parent(parent);
                        if (!is_text(reference.name, "push", c) || incoming[parent] != 1 || incoming[call] != 1 ||
                            N(call) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } push ||
                            push.left != parent) return;
                        for (int arg = push.children; arg != 0; arg = N(arg).next)
                            rowArguments.Add(arg);
                        pushes.Add(call);
                        break;
                    case NodeKind.Index when reference.right != 0 && reference.children == 0 &&
                        MlirPlainClasses.ReadOnlyUse(parent, c, Parents):
                        var key = N(reference.right);
                        if (key.type == 0 || get_type(key.type, c).kind != TypeKind.Number) return;
                        reads.Add(parent);
                        if (Declarations.TryGetValue(Parent(parent), out var row) && row.Source.left == parent)
                        {
                            if (!Local(row) || !row.Source.constant || !HasStringArrayElements(row.Storage, c)) return;
                            nullableRows.Add(row.Storage.symbol);
                            readsWithBindings.Add(parent);
                        }
                        break;
                    default:
                        return;
                }
            }
            if (!requiredResults.IsSubsetOf(resultExpressions) || !requiredArguments.IsSubsetOf(listExpressions) ||
                !rowArguments.All(RequireRow)) return;
            var allowedArguments = rowArguments.ToHashSet();
            if (reads.Any(read => !readsWithBindings.Contains(read) && !SupportedRowUse(read)) ||
                nullableRows.Any(symbol => !names[symbol].All(SupportedRowUse))) return;

            foreach (int symbol in lists) TypedArrayBindings.Add(symbol, StringRowListStorage);
            foreach (int function in resultFunctions) OwnedArrayReturns.Add(function, StringRowListStorage);
            foreach (int symbol in rowBindings.Concat(nullableRows))
                TypedArrayBindings.TryAdd(symbol, StringArrayStorage);
            StringRowListLiterals.UnionWith(listLiterals);
            StringRowListPushes.UnionWith(pushes);
            StringRowListLengths.UnionWith(lengths);
            StringRowReads.UnionWith(reads);
            StringRowIterations.UnionWith(iterations);
            NullableStringRowBindings.UnionWith(nullableRows);
            StringArrayLiterals.UnionWith(rowLiterals);

            bool Local(MlirLexicalBinding binding) =>
                binding is { Scope: > 0, IsVar: false, IsParameter: false,
                    Source: { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 } } &&
                declarations[binding.Storage.symbol].Count() == 1 && !Captured.Contains(binding.Storage.symbol);

            bool SupportedRowUse(int id)
            {
                if (incoming[id] != 1) return false;
                if (allowedArguments.Contains(id)) return true;
                int parentId = Parent(id);
                var parent = N(parentId);
                if (parent.children == id && MlirPlainClasses.IsCertifiedArrayTest(parent, c)) return true;
                if (parent.right == id && SupportsTypedArrayIteration(parentId, parent, TypeKind.String, c)) return true;
                if (RecordClosureCalls.TryGetValue(parentId, out int closure))
                {
                    int parameter = N(get_symbol(closure, c).function).children;
                    for (int argument = parent.children; argument != 0 && parameter != 0;
                        argument = N(argument).next, parameter = N(parameter).next)
                        if (argument == id)
                            return TypedArrayBindings.GetValueOrDefault(N(parameter).symbol) == StringArrayStorage;
                    return false;
                }
                return parent.left == id && parent.kind is (NodeKind.Property or NodeKind.Index or NodeKind.Expression) &&
                    MlirPlainClasses.ReadOnlyUse(id, c, Parents);
            }

            bool BindList(MlirLexicalBinding binding)
            {
                int symbol = binding.Storage.symbol;
                if (!Local(binding) || !binding.Source.constant || TypedArrayBindings.ContainsKey(symbol) ||
                    !IsRows(binding.Storage.type)) return false;
                QueueListReferences(symbol);
                return true;
            }

            bool RegisterListLiteral(int id)
            {
                if (incoming[id] != 1 || N(id) is not { kind: NodeKind.Array, left: 0, right: 0, third: 0, fourth: 0 })
                    return false;
                if (!listLiterals.Add(id)) return true;
                for (int item = N(id).children; item != 0; item = N(item).next)
                {
                    if (incoming[item] != 1 || N(item).kind is NodeKind.Undefined or NodeKind.Spread) return false;
                    rowArguments.Add(item);
                }
                return true;
            }
            void QueueListReferences(int symbol)
            {
                if (lists.Add(symbol))
                    foreach (int name in names[symbol]) pending.Enqueue(name);
            }
            bool PassListArgument(int id, MlirPlainClasses.RootCallSites target, int callIndex)
            {
                int position = Array.IndexOf(target.Arguments[callIndex], id);
                if (position < 0) return false;
                int parameterId = target.Function.children;
                for (int index = 0; index < position; index++) parameterId = N(parameterId).next;
                int symbol = N(parameterId).symbol;
                if (declarations[symbol].Count() != 1 ||
                    declarations[symbol].Single() is not { IsParameter: true, IsVar: false } parameter ||
                    Captured.Contains(symbol) || TypedArrayBindings.ContainsKey(symbol) || !IsRows(parameter.Storage.type))
                    return false;
                foreach (var arguments in target.Arguments)
                {
                    int argument = arguments[position];
                    if (argument == 0) return false;
                    if (!requiredArguments.Add(argument)) continue;
                    // Other calls to this consumer may get their rows from a
                    // different producer. Prove its returns in this transaction.
                    int call = RowProducerCall(argument);
                    int producer = calls.TryGetValue(call, out var source) ? source.group.Function.symbol :
                        closureSites.GetValueOrDefault(call);
                    if (producer != 0 && !PlanFunctionResult(producer)) return false;
                }
                QueueListReferences(symbol);
                return true;
            }

            int RowProducerCall(int id)
            {
                int owner = Owner(id);
                HashSet<int> seen = null;
                while (N(id) is { kind: NodeKind.Name } name)
                {
                    if (incoming[id] != 1 || !(seen ??= []).Add(name.symbol) || declarations[name.symbol].Count() != 1)
                        return 0;
                    var binding = declarations[name.symbol].Single();
                    if (!Local(binding) || !binding.Source.constant) return 0;
                    int initializer = binding.Source.left;
                    int declaration = Parent(initializer);
                    if (incoming[initializer] != 1 || Owner(declaration) != owner ||
                        !Declarations.TryGetValue(declaration, out var actual) || actual != binding) return 0;
                    id = initializer;
                }
                return N(id).kind == NodeKind.Call ? id : 0;
            }

            bool PlanReturn(int statement, int value)
            {
                resultExpressions.Add(value);
                return PlanFunctionResult(N(Owner(statement)).symbol);
            }

            bool PlanFunctionResult(int symbol)
            {
                if (OwnedArrayReturns.ContainsKey(symbol) || PlainClasses.RecordResults.ContainsKey(symbol)) return false;
                IEnumerable<int> callers = targets.TryGetValue(symbol, out var target) ? target.Calls : closureCalls[symbol];
                if (!callers.Any()) return false;
                if (!resultFunctions.Add(symbol)) return true;
                int owner = get_symbol(symbol, c).function;
                if (!MlirPlainClasses.AlwaysReturnsOrThrows(N(owner).left, c)) return false;
                foreach (int exit in returns[owner])
                {
                    int producer = N(exit).left;
                    if (producer == 0) return false;
                    for (int parent = Parent(exit); parent != owner; parent = Parent(parent))
                        if (N(parent).kind == NodeKind.Try) return false;
                    requiredResults.Add(producer);
                    switch (N(producer))
                    {
                        case { kind: NodeKind.Array }:
                            if (!RegisterListLiteral(producer)) return false;
                            pending.Enqueue(producer);
                            break;
                        case { kind: NodeKind.Name } name when !lists.Contains(name.symbol) &&
                            declarations[name.symbol].Count() == 1 && declarations[name.symbol].Single() is { } binding &&
                            N(binding.Source.left).kind == NodeKind.Array:
                            if (!BindList(binding) || !RegisterListLiteral(binding.Source.left)) return false;
                            break;
                    }
                }
                foreach (int call in callers) pending.Enqueue(call);
                return true;
            }
            bool RowLiteral(int id)
            {
                if (!IsStringRowLiteral(id, c, incoming)) return false;
                rowLiterals.Add(id);
                return true;
            }
            bool RequireRow(int id)
            {
                if (reads.Contains(id) || RowLiteral(id)) return true;
                var node = N(id);
                if (node.kind != NodeKind.Name || declarations[node.symbol].Count() != 1) return false;
                if (nullableRows.Contains(node.symbol) || rowBindings.Contains(node.symbol) ||
                    TypedArrayBindings.GetValueOrDefault(node.symbol) == StringArrayStorage) return true;
                var binding = declarations[node.symbol].Single();
                if (!Local(binding) || !HasStringArrayElements(binding.Storage, c) || !RowLiteral(binding.Source.left)) return false;
                foreach (int reference in names[node.symbol])
                {
                    var use = N(Parent(reference));
                    if (use.left == reference && PlainAssignment(use, c) && !RowLiteral(use.right)) return false;
                }
                rowBindings.Add(node.symbol);
                return true;
            }
        }
    }
}
