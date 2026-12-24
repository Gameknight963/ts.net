using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    readonly HashSet<int> unreferencedLocalFunctionBodies = [];

    void PlanUnreferencedLocalFunctions(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Owner(int id)
        {
            for (int current = id; current != 0; current = Parents.at(current))
                if (N(current).kind == NodeKind.Function) return current;
            return 0;
        }
        if (Enumerable.Range(1, c.node_store.count()).Any(id =>
            N(id).kind == NodeKind.Name && is_text(N(id).name, "eval", c))) return;

        var names = Enumerable.Range(1, c.node_store.count())
            .Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        var functionValues = Enumerable.Range(1, c.node_store.count())
            .Where(id => N(id).kind == NodeKind.FunctionValue)
            .ToLookup(id => N(id).symbol);

        void PlanUnreferencedModuleArrows()
        {
            // Module-local arrows are safe to erase when every use is inside another
            // erased arrow. Without this pass, references from unused worker factories
            // can make their module bindings look captured and block typed storage for
            // otherwise ordinary entry-point code.
            var moduleArrows = new Dictionary<int, int>();
            foreach (var (declaration, binding) in Declarations)
            {
                if (binding.Scope != 0 || binding.IsVar || binding.IsParameter ||
                    !c.ModuleLocalArrowBindings.Contains(binding.Storage.symbol) ||
                    !binding.Storage.constant ||
                    binding.Source is not { kind: NodeKind.Variable, left: not 0,
                        right: 0, third: 0, fourth: 0 } source ||
                    N(source.left) is not { kind: NodeKind.FunctionValue, symbol: not 0, left: not 0,
                        right: 0, third: 0, fourth: 0, children: 0, constant: false } value ||
                    !is_text(get_token(value.token, c).text, "arrow function", c) ||
                    functionValues[value.symbol].Count() != 1 ||
                    get_symbol(value.symbol, c).function != value.left ||
                    N(value.left) is not { kind: NodeKind.Function, symbol: not 0 } function ||
                    function.symbol != value.symbol)
                    continue;
                moduleArrows.Add(binding.Storage.symbol, value.left);
            }

            var moduleArrowBodies = moduleArrows.ToDictionary(entry => entry.Value, entry => entry.Key);
            int ModuleArrowOwner(int id)
            {
                for (int current = id; current != 0; current = Parents.at(current))
                    if (N(current).kind == NodeKind.Function && moduleArrowBodies.ContainsKey(current))
                        return current;
                return 0;
            }

            var liveModuleArrows = new HashSet<int>();
            var pendingModuleArrows = new Queue<int>();
            var moduleArrowCalls = moduleArrows.Keys.ToDictionary(symbol => symbol, _ => new HashSet<int>());
            foreach (int symbol in moduleArrows.Keys)
                foreach (int read in names[symbol])
                {
                    if (InUnreferencedLocalFunction(read, c)) continue;
                    int owner = ModuleArrowOwner(read);
                    if (owner == 0)
                    {
                        if (liveModuleArrows.Add(symbol)) pendingModuleArrows.Enqueue(symbol);
                    }
                    else moduleArrowCalls[moduleArrowBodies[owner]].Add(symbol);
                }
            while (pendingModuleArrows.TryDequeue(out int live))
            {
                foreach (int target in moduleArrowCalls[live])
                {
                    if (liveModuleArrows.Add(target)) pendingModuleArrows.Enqueue(target);
                }
            }
            foreach (var (symbol, body) in moduleArrows)
            {
                if (liveModuleArrows.Contains(symbol)) continue;
                ElidedLocalFunctionBindings.Add(symbol);
                PlainClasses.ErasedFunctions.Add(N(body).symbol);
                unreferencedLocalFunctionBodies.Add(body);
            }
        }

        foreach (var (declaration, binding) in Declarations)
        {
            if (binding.Scope <= 0 || binding.IsVar || binding.IsParameter ||
                binding.Source is not { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 } source)
                continue;

            int initializer = source.left;
            if (N(initializer) is not { kind: NodeKind.FunctionValue, symbol: not 0, left: not 0,
                    right: 0, third: 0, fourth: 0, children: 0, constant: false } value ||
                functionValues[value.symbol].Count() != 1 ||
                get_symbol(value.symbol, c).function != value.left ||
                N(value.left) is not { kind: NodeKind.Function, symbol: not 0 } function ||
                function.symbol != value.symbol ||
                !is_text(get_token(value.token, c).text, "function", c) ||
                N(function.third) is not { kind: NodeKind.Undefined } prototype ||
                !is_text(get_token(prototype.token, c).text, "function prototype", c))
                continue;

            var references = names[binding.Storage.symbol];
            if (references.Any(read => Owner(read) != value.left)) continue;

            ElidedLocalFunctionBindings.Add(binding.Storage.symbol);
            PlainClasses.ErasedFunctions.Add(function.symbol);
            unreferencedLocalFunctionBodies.Add(value.left);
        }
        PlanUnreferencedModuleArrows();
    }

    bool InUnreferencedLocalFunction(int id, Compiler c)
    {
        for (int current = id; current != 0; current = Parents.at(current))
        {
            var node = get_node(current, c);
            if (node.kind == NodeKind.Function && unreferencedLocalFunctionBodies.Contains(current)) return true;
        }
        return false;
    }
}
