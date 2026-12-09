using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    readonly Dictionary<int, (Node Binding, HashSet<int> Calls)> recordSortCaptureCandidates = [];
    internal readonly Dictionary<int, Node> RecordSortCaptures = [];

    bool CapturedOnlyByRecordSorts(int symbol) => recordSortCaptureCandidates.ContainsKey(symbol);

    internal bool CanBindSortCapture(int symbol, int call) =>
        recordSortCaptureCandidates.TryGetValue(symbol, out var capture) && capture.Calls.Contains(call) &&
        OwnedIntegerStorage(TypedArrayBindings.GetValueOrDefault(symbol));

    void FindRecordSortCaptures(Compiler c, ILookup<int, int> names, int[] incoming)
    {
        if (Captured.Count == 0) return;
        var sites = new Dictionary<int, List<(int Call, int Body)>>();
        for (int id = 1; id < incoming.Length; id++)
        {
            var call = N(id);
            if (incoming[id] != 1 || call is not { kind: NodeKind.Call, left: not 0 } ||
                N(call.left) is not { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0 } member ||
                !is_text(member.name, "sort", c) ||
                N(Parents.at(id)) is not { kind: NodeKind.Expression } statement || statement.left != id ||
                MlirPlainClasses.PlanRecordSort(call, c, this, incoming) is not { Capture: not 0 } sort) continue;
            if (!sites.TryGetValue(sort.Capture, out var uses)) sites.Add(sort.Capture, uses = []);
            uses.Add((id, N(call.children).left));
        }
        foreach (var group in Declarations.Where(entry => sites.ContainsKey(entry.Value.Storage.symbol))
                     .GroupBy(entry => entry.Value.Storage.symbol))
        {
            if (group.Count() != 1) continue;
            var (id, binding) = group.Single();
            if (binding.Scope <= 0 || binding.IsVar || binding.IsParameter ||
                binding.Source is not { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 })
                continue;
            int owner = Function(id);
            var uses = sites[group.Key];
            var comparators = uses.Select(use => use.Body).ToHashSet();
            // Creating the delegate reads its array even when sort never calls it.
            if (owner == 0 || uses.Any(use => Function(use.Call) != owner || !BindingPrecedes(id, use.Call, incoming, c)) ||
                names[group.Key].Any(read => incoming[read] != 1 ||
                    Function(read) != owner && !comparators.Contains(Function(read)))) continue;
            recordSortCaptureCandidates.Add(group.Key, (binding.Storage, uses.Select(use => use.Call).ToHashSet()));
        }

        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Function(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parents.at(id);
            return id;
        }
    }

    void FinalizeRecordSortCaptures()
    {
        foreach (var (symbol, capture) in recordSortCaptureCandidates)
        {
            if (!capture.Calls.All(PlainClasses.RecordSortComparators.ContainsKey)) continue;
            foreach (int call in capture.Calls)
                RecordSortCaptures.Add(PlainClasses.RecordSortComparators[call].symbol, capture.Binding);
            Captured.Remove(symbol);
        }
    }
}
