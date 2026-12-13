using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    sealed record OmittedGuardProof(int Parameter, int[] Calls, int[] Arguments, int[] Locals, (int Statement, int Read)[] Guards);
    sealed record OmittedGuardReplay(Dictionary<int, OmittedGuardProof> Proofs, Dictionary<int, bool> EmptyOptionBranches);

    Dictionary<int, OmittedGuardProof> FindOmittedGuards(Compiler c)
    {
        var proofs = new Dictionary<int, OmittedGuardProof>();
        if (PlainClasses.ClassMethodCalls.Count == 0) return proofs;

        Node N(int id) => id == 0 ? default : get_node(id, c);
        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return proofs;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var bindings = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        foreach (var site in PlainClasses.ClosedClassCallSites(c, this, names, incoming))
        {
            var parameters = MlirPlainClasses.CallbackNodes(c, site.Function.children).Select(N).ToArray();
            if (!parameters.All(OrdinaryForwardingParameter)) continue;
            for (int position = 0; position < parameters.Length; position++)
            {
                var parameter = parameters[position];
                int symbol = parameter.symbol;
                if (parameter.type == 0 || get_type(parameter.type, c).kind != TypeKind.Any ||
                    EmptyOptionParameters.Contains(symbol) || bindings[symbol].Count() != 1) continue;

                var guards = names[symbol].Select(read => (Statement: Parents.at(read), Read: read))
                    .Where(guard => incoming[guard.Statement] == 1 && N(guard.Statement).kind == NodeKind.If &&
                        N(guard.Statement).left == guard.Read).ToArray();
                if (guards.Length == 0 ||
                    !names[symbol].All(read => incoming[read] == 1 && MlirPlainClasses.ReadOnlyUse(read, c, Parents))) continue;

                var inputs = site.Arguments.Select(args => args[position]).ToArray();
                var locals = new HashSet<int>();
                if (inputs.All(input => AlwaysUndefined(input, locals)))
                    proofs.Add(symbol, new(symbol, site.Calls, inputs, locals.Order().ToArray(), guards));
            }
        }
        return proofs;

        bool AlwaysUndefined(int id, HashSet<int> locals)
        {
            if (id == 0 || incoming[id] == 1 && IsExplicitUndefined(id, c)) return true;
            if (incoming[id] != 1 || N(id) is not { kind: NodeKind.Name, symbol: not 0 } name ||
                bindings[name.symbol].Count() != 1) return false;
            var (declaration, binding) = bindings[name.symbol].Single();
            if (binding.IsParameter || binding.IsVar || binding.Scope <= 0 ||
                binding.Source is not { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 } source ||
                !IsExplicitUndefined(source.left, c)) return false;

            int owner = FunctionOwner(declaration);
            if (owner == 0 || !names[name.symbol].All(read => InDeadBranch(read, emptyOptionBranches, c, incoming) ||
                incoming[read] == 1 && FunctionOwner(read) == owner && BindingPrecedes(declaration, read, incoming, c) &&
                MlirPlainClasses.ReadOnlyUse(read, c, Parents))) return false;
            locals.Add(name.symbol);
            return true;
        }

        int FunctionOwner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }
    }

    bool RecheckOmittedGuards(OmittedGuardReplay expected, Dictionary<int, OmittedGuardProof> current) =>
        expected.EmptyOptionBranches.All(branch => emptyOptionBranches.TryGetValue(branch.Key, out bool taken) && taken == branch.Value) &&
        expected.Proofs.Count == current.Count && expected.Proofs.All(entry =>
            current.TryGetValue(entry.Key, out var actual) &&
            actual.Calls.SequenceEqual(entry.Value.Calls) && actual.Arguments.SequenceEqual(entry.Value.Arguments) &&
            actual.Locals.SequenceEqual(entry.Value.Locals) && actual.Guards.SequenceEqual(entry.Value.Guards));
}
