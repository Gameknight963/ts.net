using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

// Give a closed string-entry path its own call sites before layout analysis.
// Keep the original tests and assignments in each body.
internal sealed partial class MlirFunctionVariants(Compiler compiler) : IDisposable
{
    const int MaxVariantNodes = 256;
    readonly Store<Node> originalNodes = compiler.node_store;
    readonly Store<Symbol> originalSymbols = compiler.symbol_store;
    readonly Store<TextRange> originalTexts = compiler.text_store;
    readonly int originalFunctions = compiler.functions;
    readonly ClassFieldPlan originalFields = compiler.ClassFields;

    sealed record Variant(int Function, int[] Nodes, int[] Locals, int[] StringCalls);

    internal static MlirFunctionVariants TryCreateGuarded(Compiler compiler)
    {
        Node N(int id) => id == 0 ? default : get_node(id, compiler);
        IEnumerable<int> List(int head)
        {
            for (int id = head; id != 0; id = N(id).next) yield return id;
        }
        bool Text(Node node, string text) => is_text(get_token(node.token, compiler).text, text, compiler);
        var roots = List(compiler.functions).ToArray();
        var nameUses = Enumerable.Range(1, compiler.node_store.count())
            .Where(id => N(id).symbol != 0 && N(id).kind != NodeKind.Function)
            .ToLookup(id => N(id).symbol);
        if (nameUses.SelectMany(group => group).Any(id => N(id).kind == NodeKind.Name &&
            is_text(N(id).name, "eval", compiler))) return null;
        var parents = il_node_parents(compiler);
        var incoming = MlirPlainClasses.RecordIncomingEdges(compiler);
        var variants = roots.Select(Plan).OfType<Variant>().ToArray();
        if (variants.Length == 0) return null;

        var lowering = Fork(compiler);
        try
        {
            var symbols = variants.ToDictionary(variant => variant.Function, variant => lowering.CloneSymbol(N(variant.Function).symbol));
            var redirects = variants.SelectMany(variant => variant.StringCalls.Select(name => (name, symbol: symbols[variant.Function])))
                .ToDictionary(entry => entry.name, entry => entry.symbol);
            foreach (var variant in variants)
                lowering.CopyFunction(variant, symbols[variant.Function], redirects);
            foreach (var (name, symbol) in redirects) compiler.node_store.at_mut(name).symbol = symbol;
            return lowering;
        }
        catch
        {
            lowering.Dispose();
            throw;
        }

        Variant Plan(int id)
        {
            var function = N(id);
            if (function is not { kind: NodeKind.Function, symbol: not 0, left: not 0, children: not 0,
                    right: 0, fourth: 0, internal_continuation: false } ||
                parents.at(id) != 0 || get_symbol(function.symbol, compiler).function != id) return null;
            if (function.third != 0 && (N(function.third) is not
                { kind: NodeKind.Undefined, left: 0, right: 0, third: 0, fourth: 0, children: 0, next: 0 } marker ||
                !Text(marker, "function prototype"))) return null;
            var parameters = List(function.children).ToArray();
            if (parameters.Any(parameter => N(parameter) is not
                { kind: NodeKind.Variable, symbol: not 0, right: 0, third: 0, fourth: 0, children: 0 })) return null;
            if (N(function.left) is not { kind: NodeKind.Block } body) return null;
            int position = -1;
            foreach (int statement in List(body.children))
            {
                if (N(statement) is not { kind: NodeKind.If, left: not 0 } branch ||
                    N(branch.left) is not { kind: NodeKind.Binary } test ||
                    !Text(test, "===") && !Text(test, "!==")) continue;
                var type = N(test.left);
                var value = N(test.right);
                if (value.kind == NodeKind.TypeOf) (type, value) = (value, type);
                if (type.kind != NodeKind.TypeOf || value.kind != NodeKind.String || !Text(value, "string") ||
                    N(type.left) is not { kind: NodeKind.Name, symbol: not 0 } name) continue;
                position = Array.FindIndex(parameters, parameter => N(parameter).symbol == name.symbol);
                if (position >= 0) break;
            }
            if (position < 0) return null;

            var strings = new List<int>();
            bool other = false;
            foreach (int read in nameUses[function.symbol])
            {
                int parent = parents.at(read);
                if (incoming[read] != 1 || N(read).kind != NodeKind.Name ||
                    N(parent) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call ||
                    call.left != read || incoming[parent] != 1) return null;
                int[] arguments = List(call.children).ToArray();
                if (position >= arguments.Length || arguments.Any(argument => N(argument).kind == NodeKind.Spread))
                    return null;
                var argument = N(arguments[position]);
                if (argument.type != 0 && get_type(argument.type, compiler).kind == TypeKind.String) strings.Add(read);
                else other = true;
            }
            if (!other || strings.Count == 0) return null;

            var nodes = new HashSet<int> { id };
            var locals = new HashSet<int>();
            if (!Collect(function.left) || !Collect(function.children) || !Collect(function.third) ||
                locals.Any(symbol => nameUses[symbol].Any(use => !nodes.Contains(use)))) return null;
            return new(id, nodes.Order().ToArray(), locals.Order().ToArray(), strings.ToArray());

            bool Collect(int child)
            {
                if (child == 0 || !nodes.Add(child)) return true;
                var node = N(child);
                if (nodes.Count > MaxVariantNodes || node.symbol == function.symbol ||
                    node.kind is NodeKind.Function or NodeKind.FunctionValue or NodeKind.Arguments or
                        NodeKind.ClassValue or NodeKind.Label or NodeKind.Break or NodeKind.Continue or NodeKind.AsyncBindingScope)
                    return false;
                if (node.kind is NodeKind.Variable or NodeKind.Binding)
                {
                    if (node.symbol == 0) return false;
                    locals.Add(node.symbol);
                }
                return Collect(node.left) && Collect(node.right) && Collect(node.third) &&
                    Collect(node.fourth) && Collect(node.children) && Collect(node.next);
            }
        }

    }

    static MlirFunctionVariants Fork(Compiler compiler)
    {
        var lowering = new MlirFunctionVariants(compiler);
        compiler.node_store = compiler.node_store.Copy();
        compiler.symbol_store = compiler.symbol_store.Copy();
        compiler.ClassFields = null;
        return lowering;
    }

    int CloneSymbol(int old)
    {
        int id = compiler.symbol_store.count() + 1;
        return compiler.symbol_store.add(get_symbol(old, compiler) with { id = id - 1 });
    }

    int CopyFunction(Variant variant, int target, Dictionary<int, int> redirects = null, int stripDefault = 0)
    {
        var localSymbols = variant.Locals.ToDictionary(symbol => symbol, CloneSymbol);
        localSymbols.Add(originalNodes.get(variant.Function).symbol, target);
        var nodes = variant.Nodes.ToDictionary(id => id, id => compiler.node_store.add(default));
        int Map(int id) => id == 0 ? 0 : nodes[id];
        foreach (int id in variant.Nodes)
        {
            var node = originalNodes.get(id);
            int symbol = redirects?.GetValueOrDefault(id, localSymbols.GetValueOrDefault(node.symbol, node.symbol)) ??
                localSymbols.GetValueOrDefault(node.symbol, node.symbol);
            int copy = nodes[id];
            compiler.node_store.put(copy, node with
            {
                left = id == stripDefault ? 0 : Map(node.left), right = Map(node.right),
                third = Map(node.third), fourth = Map(node.fourth), children = Map(node.children),
                next = id == variant.Function ? compiler.functions : Map(node.next),
                symbol = symbol, constant = id != stripDefault && node.constant
            });
            CopyHints(id, copy);
        }
        int entry = nodes[variant.Function];
        compiler.functions = entry;
        compiler.symbol_store.at_mut(target).function = entry;
        return entry;
    }

    void CopyHints(int old, int copy)
    {
        Copy(compiler.function_sources);
        Copy(compiler.ArrayParameterHints);
        Copy(compiler.ScalarArrayParameterHints);
        CopySet(compiler.NumberStringArrayLiteralHints);
        CopySet(compiler.ContextualNumberStringArrays);
        CopySet(compiler.RecordArrayPropertyHints);

        void Copy<T>(Dictionary<int, T> entries)
        {
            if (entries.TryGetValue(old, out T value)) entries.Add(copy, value);
        }
        void CopySet(HashSet<int> entries)
        {
            if (entries.Contains(old)) entries.Add(copy);
        }
    }

    public void Dispose()
    {
        int originalCount = originalNodes.count();
        for (int id = originalCount + 1; id <= compiler.node_store.count(); id++)
        {
            compiler.function_sources.Remove(id);
            compiler.ArrayParameterHints.Remove(id);
            compiler.ScalarArrayParameterHints.Remove(id);
            compiler.NumberStringArrayLiteralHints.Remove(id);
            compiler.ContextualNumberStringArrays.Remove(id);
            compiler.RecordArrayPropertyHints.Remove(id);
        }
        compiler.node_store = originalNodes;
        compiler.symbol_store = originalSymbols;
        compiler.text_store = originalTexts;
        compiler.functions = originalFunctions;
        compiler.ClassFields = originalFields;
    }
}
