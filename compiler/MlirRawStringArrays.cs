using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string RawStringArrayStorage = "memref<?x!tsnet.string>";
    internal readonly HashSet<int> RawStringArrayBindings = [];
    internal readonly HashSet<int> RawStringArrayLiterals = [];
    internal readonly HashSet<int> RawStringArrayMaps = [];
    internal readonly HashSet<int> RawStringArrayLengths = [];
    internal readonly HashSet<int> RawStringArrayReads = [];

    void PlanRawStringArrays(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => Parents.at(id);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var names = Enumerable.Range(1, c.node_store.count())
            .Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        var declarationIds = Declarations.GroupBy(entry => entry.Value.Storage.symbol)
            .Where(group => group.Count() == 1)
            .ToDictionary(group => group.Key, group => group.Single().Key);
        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }

        // Only a CLR array source has an int-sized length. Ordinary TypeScript
        // arrays can have uint lengths that do not fit a CLR array.
        foreach (bool selectingMaps in new[] { false, true })
        foreach (var (declaration, binding) in Declarations)
        {
            int symbol = binding.Storage.symbol;
            if (binding is not { Scope: > 0, IsVar: false, IsParameter: false, Source:
                { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } source } ||
                Captured.Contains(symbol) || declarations[symbol].Count() != 1 ||
                TypedArrayBindings.GetValueOrDefault(symbol) != StringArrayStorage)
                continue;
            int initializer = source.left;
            var value = N(initializer);
            bool literal = value.kind == NodeKind.Array && StringArrayLiterals.Contains(initializer) &&
                Items(value.children).All(item => incoming[item] == 1 && N(item).kind == NodeKind.String);
            bool mapped = value.kind == NodeKind.Call &&
                StringMaps.TryGetValue(value.children, out var mapping) && mapping.StringInput &&
                mapping.DirectFunction == 0 && N(mapping.Source) is { kind: NodeKind.Name } mapSource &&
                RawStringArrayBindings.Contains(mapSource.symbol) &&
                declarationIds.TryGetValue(mapSource.symbol, out int sourceDeclaration) &&
                Owner(sourceDeclaration) == Owner(declaration);
            if ((!selectingMaps && !literal || selectingMaps && !mapped) ||
                incoming[declaration] != 1 || incoming[initializer] != 1) continue;

            var lengths = new List<int>();
            var reads = new List<int>();
            bool valid = true;
            foreach (int reference in names[symbol])
            {
                int access = Parent(reference);
                var use = N(access);
                if (incoming[reference] != 1 || incoming[access] != 1 || use.left != reference ||
                    !BindingPrecedes(declaration, reference, incoming, c)) { valid = false; break; }
                if (use.kind == NodeKind.Index && BoundedStringArrayReads.Contains(reference))
                {
                    reads.Add(access);
                    continue;
                }
                if (use is not { kind: NodeKind.Property, right: 0, third: 0, fourth: 0, children: 0 })
                { valid = false; break; }
                if (is_text(use.name, "length", c) && MlirPlainClasses.ReadOnlyUse(access, c, Parents))
                {
                    lengths.Add(access);
                    continue;
                }
                int callId = Parent(access);
                var call = N(callId);
                if (!is_text(use.name, "map", c) || call.kind != NodeKind.Call || call.left != access ||
                    !StringMaps.TryGetValue(call.children, out var map) || map.Source != reference)
                { valid = false; break; }
            }
            if (!valid || !names[symbol].Any()) continue;
            RawStringArrayBindings.Add(symbol);
            if (literal) RawStringArrayLiterals.Add(initializer);
            else RawStringArrayMaps.Add(value.children);
            RawStringArrayLengths.UnionWith(lengths);
            RawStringArrayReads.UnionWith(reads);
        }

        IEnumerable<int> Items(int id)
        {
            for (; id != 0; id = N(id).next) yield return id;
        }
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        readonly Dictionary<int, Value> rawStringValues = [];

        Value NewRawStringArray(Value length)
        {
            var size = length.Type == "index" ? length : Instruction(
                $"arith.index_cast {length.Name} : {length.Type} to index", "index");
            return Instruction($"memref.alloc({size.Name}) : {MlirCapturePlan.RawStringArrayStorage}",
                MlirCapturePlan.RawStringArrayStorage);
        }

        Value RawStringArraySize(Value array)
        {
            var dimension = Instruction("arith.constant 0 : index", "index");
            var size = Instruction($"memref.dim {array.Name}, {dimension.Name} : {array.Type}", "index");
            return Instruction($"arith.index_cast {size.Name} : index to i32", "i32");
        }

        Value RawStringArrayLiteral(Node node)
        {
            int length = 0;
            for (int item = node.children; item != 0; item = N(item).next) length++;
            var array = NewRawStringArray(Integer(length));
            int index = 0;
            for (int item = node.children; item != 0; item = N(item).next, index++)
            {
                var value = StringOperand(item);
                var offset = Instruction($"arith.constant {index} : index", "index");
                Line($"memref.store {value.Name}, {array.Name}[{offset.Name}] : {array.Type}");
            }
            return array;
        }

        Value RawStringArrayRead(Node node)
        {
            var array = Expect(Expression(node.left), MlirCapturePlan.RawStringArrayStorage, node);
            var index = ToInt32(NumericValue(Expression(node.right), node));
            return LoadFixedArrayItem(array, index, "!tsnet.string");
        }

        Value RawStringArrayLength(Node node) =>
            FromInt32(RawStringArraySize(Expect(Expression(node.left),
                MlirCapturePlan.RawStringArrayStorage, node)), unsigned: true);
    }
}
