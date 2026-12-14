using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    static bool SafePrefixedEnumerationKey(int prefix, int key, Compiler c, MlirCapturePlan captures,
        ILookup<int, KeyValuePair<int, MlirLexicalBinding>> declarations, ILookup<int, int> names, int[] incoming,
        Func<Dictionary<int, RootCallSites>> closedFunctions)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => captures.Parents.at(id);
        HashSet<int> moduleDeclarations = null;
        if (!Binding(prefix, out var prefixBinding) || !prefixBinding.Value.IsParameter ||
            !Binding(key, out var keyBinding) || !keyBinding.Value.Source.constant) return false;
        int loop = keyBinding.Value.Scope;
        var iteration = N(loop);
        if (iteration.kind != NodeKind.ForIn || !Inside(key, iteration.fourth) ||
            !Binding(iteration.right, out var sourceBinding) || !sourceBinding.Value.IsParameter ||
            prefixBinding.Value.Scope != sourceBinding.Value.Scope) return false;
        var target = N(iteration.left);
        if (target.kind == NodeKind.Block) target = N(target.children);
        if (target.symbol != N(key).symbol || !closedFunctions().TryGetValue(prefixBinding.Value.Scope, out var owner) ||
            !names[N(prefix).symbol].All(read => incoming[read] == 1 && ReadOnlyUse(read, c, captures.Parents))) return false;

        int prefixPosition = ParameterPosition(owner, prefixBinding.Key);
        int sourcePosition = ParameterPosition(owner, sourceBinding.Key);
        if (prefixPosition < 0 || sourcePosition < 0 ||
            !SourceUsesAreClosed(N(iteration.right).symbol, owner, sourcePosition)) return false;
        for (int index = 0; index < owner.Calls.Length; index++)
        {
            int prefixArgument = owner.Arguments[index][prefixPosition];
            var value = N(prefixArgument);
            if (incoming[prefixArgument] != 1) return false;
            if (KeyLiteralHasAffix(value, c) || KeyHasLiteralAffix(value, c) ||
                AffixedByPreviousStatement(prefixArgument, owner.Calls[index])) continue;
            int literal = LiteralKey(value, c);
            if (literal == 0 || text_size(literal, c) != 0 ||
                !LiteralSourceHasSafeKeys(owner.Arguments[index][sourcePosition], owner, sourcePosition, budget: 16)) return false;
        }
        return owner.Calls.Length != 0;

        bool Binding(int reference, out KeyValuePair<int, MlirLexicalBinding> binding, bool allowModuleCapture = false)
        {
            binding = default;
            if (incoming[reference] != 1 || N(reference) is not { kind: NodeKind.Name, symbol: not 0 } variable ||
                declarations[variable.symbol].Count() != 1) return false;
            binding = declarations[variable.symbol].Single();
            return !binding.Value.IsVar && (!captures.Captured.Contains(variable.symbol) ||
                allowModuleCapture && binding.Value.Scope == 0);
        }

        int ParameterPosition(RootCallSites sites, int declaration)
        {
            int index = 0;
            foreach (int id in CallbackNodes(c, sites.Function.children))
            {
                if (id == declaration) return index;
                index++;
            }
            return -1;
        }

        bool SourceUsesAreClosed(int symbol, RootCallSites group, int position)
        {
            foreach (int reference in names[symbol])
            {
                int parent = Parent(reference);
                var use = N(parent);
                if (incoming[reference] != 1 || incoming[parent] != 1) return false;
                if (use.kind == NodeKind.ForIn && use.right == reference) continue;
                if (use.kind == NodeKind.Index && use.left == reference && ReadsEnumeratedEntry(parent, use)) continue;
                if (use.kind == NodeKind.Call && use.left != reference)
                {
                    int index = Array.IndexOf(group.Calls, parent);
                    if (index >= 0 && group.Arguments[index][position] == reference) continue;
                }
                return false;
            }
            return true;
        }

        bool ReadsEnumeratedEntry(int access, Node member)
        {
            if (!Binding(member.right, out var binding) || !binding.Value.Source.constant ||
                !ReadOnlyUse(access, c, captures.Parents)) return false;
            var use = N(Parent(access));
            if (use.kind is NodeKind.Call or NodeKind.Construct && use.left == access) return false;
            var enumeration = N(binding.Value.Scope);
            if (enumeration.kind != NodeKind.ForIn || !Inside(access, enumeration.fourth) ||
                N(enumeration.right) is not { kind: NodeKind.Name } receiver || receiver.symbol != N(member.left).symbol)
                return false;
            var target = N(enumeration.left);
            if (target.kind == NodeKind.Block) target = N(target.children);
            return target.symbol == N(member.right).symbol;
        }

        bool LiteralSourceHasSafeKeys(int source, RootCallSites group, int position, int budget)
        {
            if (budget == 0 || incoming[source] != 1) return false;
            var value = N(source);
            if (value is { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, constant: false })
            {
                foreach (int child in CallbackNodes(c, value.children))
                {
                    var member = N(child);
                    if (member is not { kind: NodeKind.Property, name: not 0, left: not 0,
                        right: 0, third: 0, fourth: 0, children: 0, constant: false } ||
                        InheritedObjectProperty(member.name, c)) return false;
                }
                return true;
            }
            if (!Binding(source, out var binding, allowModuleCapture: true) ||
                !SourceUsesAreClosed(value.symbol, group, position))
                return false;
            if (binding.Value.IsParameter)
            {
                if (!closedFunctions().TryGetValue(binding.Value.Scope, out var sites)) return false;
                int parameter = ParameterPosition(sites, binding.Key);
                if (parameter < 0 || sites.Calls.Length == 0) return false;
                for (int index = 0; index < sites.Calls.Length; index++)
                    if (!LiteralSourceHasSafeKeys(sites.Arguments[index][parameter], sites, parameter, budget - 1)) return false;
                return true;
            }
            return binding.Value.Source is { kind: NodeKind.Variable, constant: true, left: not 0,
                right: 0, third: 0, fourth: 0 } literal &&
                (binding.Value.Scope == 0 ? IsModuleDeclaration(binding.Key) :
                    captures.BindingPrecedes(binding.Key, source, incoming, c)) &&
                LiteralSourceHasSafeKeys(literal.left, group, position, budget - 1);
        }

        // The call still evaluates the module binding with its initialization
        // check. This proof only describes the keys after that read succeeds.
        bool IsModuleDeclaration(int declaration) =>
            (moduleDeclarations ??= MlirCapturePlan.ModuleVariableDeclarations(c.statements, c).ToHashSet())
                .Contains(declaration);

        bool AffixedByPreviousStatement(int argument, int call)
        {
            if (!Binding(argument, out var local) || local.Value.IsParameter ||
                local.Value.Source is not { kind: NodeKind.Variable, constant: false, left: not 0 }) return false;
            int statement = Parent(call);
            var body = N(Parent(statement));
            if (N(statement) is not { kind: NodeKind.Expression } current || current.left != call || body.kind != NodeKind.Block)
                return false;
            int previous = 0;
            int sibling = body.children;
            for (; sibling != 0 && sibling != statement; sibling = N(sibling).next) previous = sibling;
            if (sibling != statement || N(previous) is not { kind: NodeKind.Expression, left: not 0 } predecessor) return false;
            int update = predecessor.left;
            var candidate = N(update);
            if (MlirCapturePlan.PlainAssignment(candidate, c) && N(candidate.left) is
                { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } access) update = access.right;
            candidate = N(update);
            if (incoming[update] != 1 || candidate.kind != NodeKind.Assign || N(candidate.left).kind != NodeKind.Name ||
                N(candidate.left).symbol != N(argument).symbol || !KeyHasLiteralAffix(candidate, c)) return false;
            return names[N(argument).symbol].All(reference => reference == candidate.left ||
                !Inside(reference, previous) && !Inside(reference, statement) || ReadOnlyUse(reference, c, captures.Parents));
        }

        bool Inside(int id, int owner)
        {
            for (; id != 0 && N(id).kind != NodeKind.Function; id = Parent(id))
                if (id == owner) return true;
            return false;
        }
    }
}
