using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> ArrayUpdatesWithUnobservedMissingKey = [];

    void PlanUnobservedArrayMissingKeys(Compiler c, ILookup<int, int> names,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, int[] incoming,
        IEnumerable<MlirPlainClasses.RootCallSites> functions, Dictionary<int, string> bindings,
        Dictionary<int, string> constructors, HashSet<int> views)
    {
        Node N(int id) => get_node(id, c);
        int Parent(int id) => Parents.at(id);
        bool WordArray(int symbol) => bindings.GetValueOrDefault(symbol) == Uint16ArrayStorage;
        var candidates = bindings.Keys.Where(WordArray)
            .Where(symbol => names[symbol].Any(HasNestedIndexUpdate)).ToArray();
        if (candidates.Length == 0) return;

        var parameterInputs = new List<(int Parameter, int Argument)>();
        foreach (var sites in functions)
        {
            int function = sites.Function.symbol;
            if (!RootFunctions.ContainsKey(function) && !ModuleArrowBindings.ContainsKey(function)) continue;
            var parameters = MlirPlainClasses.CallbackNodes(c, sites.Function.children).ToArray();
            for (int position = 0; position < parameters.Length; position++)
            {
                var parameter = N(parameters[position]);
                if (!WordArray(parameter.symbol) || parameter.constant) continue;
                foreach (var arguments in sites.Arguments)
                    parameterInputs.Add((parameter.symbol, arguments[position]));
            }
        }

        var inputs = parameterInputs.ToLookup(edge => edge.Parameter, edge => edge.Argument);
        var targets = parameterInputs.ToLookup(edge => edge.Argument, edge => edge.Parameter);
        var definedNumber = MlirPlainClasses.DefinedRecordNumbers(c, this, names, declarations, incoming, hasEval: false);
        var completed = new HashSet<int>();
        foreach (int candidate in candidates)
        {
            if (completed.Contains(candidate)) continue;
            var pending = new Queue<int>();
            var component = new HashSet<int>();
            var updates = new HashSet<int>();
            Enqueue(candidate);
            bool closed = true;
            while (closed && pending.TryDequeue(out int symbol)) closed = CheckUses(symbol);
            if (!closed) continue;
            completed.UnionWith(component);
            ArrayUpdatesWithUnobservedMissingKey.UnionWith(updates);

            bool CheckUses(int symbol)
            {
                var (id, declaration) = declarations[symbol].Single();
                if (declaration.Scope == 0 || declaration.IsVar || Captured.Contains(symbol) || views.Contains(id)) return false;
                if (declaration.IsParameter)
                {
                    if (!inputs.Contains(symbol) || !inputs[symbol].All(FollowName)) return false;
                }
                else if (!declaration.Source.constant ||
                    (constructors.GetValueOrDefault(declaration.Source.left) != Uint16ArrayStorage &&
                     !FollowName(declaration.Source.left))) return false;

                foreach (int reference in names[symbol])
                {
                    int parent = Parent(reference);
                    if (parent == 0 || incoming[reference] != 1 || incoming[parent] != 1 || views.Contains(reference))
                        return false;
                    var use = N(parent);
                    if (use.kind == NodeKind.Call && targets.Contains(reference))
                    {
                        foreach (int target in targets[reference]) Enqueue(target);
                    }
                    else if (use is { kind: NodeKind.Variable, constant: true } && use.left == reference && WordArray(use.symbol))
                        Enqueue(use.symbol);
                    else if (use is { kind: NodeKind.Index, right: not 0 } && OwnedArrayUse(reference, c))
                    {
                        // An undefined key is a named property. Its only writers
                        // here can store NaN, and its only readers coerce it to
                        // NaN themselves as part of the same update.
                        int update = UpdateTarget(reference);
                        if (update != 0) updates.Add(update);
                        else if (!definedNumber(use.right)) return false;
                    }
                    else if (use.kind != NodeKind.Property || !OwnedArrayUse(reference, c)) return false;
                }
                return true;
            }

            bool FollowName(int id)
            {
                var name = N(id);
                if (name.kind != NodeKind.Name || !WordArray(name.symbol)) return false;
                Enqueue(name.symbol);
                return true;
            }
            void Enqueue(int symbol)
            {
                if (component.Add(symbol)) pending.Enqueue(symbol);
            }
        }

        int UpdateTarget(int reference)
        {
            int id = Parent(reference);
            var index = N(id);
            if (index.kind != NodeKind.Index || index.left != reference) return 0;
            var update = N(Parent(id));
            return update.kind == NodeKind.Update && update.left == id ? id : 0;
        }

        bool HasNestedIndexUpdate(int reference)
        {
            int target = UpdateTarget(reference);
            return target != 0 && N(N(target).right).kind == NodeKind.Index;
        }
    }
}
