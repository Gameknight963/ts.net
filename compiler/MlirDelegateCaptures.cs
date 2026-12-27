using System.Reflection;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

using static CompilerFunctions;

internal sealed partial class MlirCapturePlan
{
    // Both maps point to the function that creates the shared object.
    internal readonly Dictionary<int, int> DelegateFields = [];
    internal readonly Dictionary<int, int> DelegateMethods = [];

    void PlanDelegateCaptures(Compiler c, Dictionary<int, int> declarationOwners, Func<int, int> function)
    {
        if (c.DotnetDelegates.Count == 0 || Captured.Count == 0) return;
        Node NodeAt(int id) => get_node(id, c);
        Dictionary<int, int> creations = [];
        foreach (int id in c.DotnetDelegates.Keys)
        {
            int target = c.DotnetCalls[id].Local;
            if (target != 0 && c.DotnetOwners[target] == 0)
                creations.Add(get_symbol(target, c).function, id);
        }
        if (creations.Count == 0) return;

        Dictionary<int, HashSet<int>> readers = [];
        for (int id = 1; id <= c.node_store.count(); id++)
        {
            Node use = NodeAt(id);
            if (use.kind != NodeKind.Name || !Captured.Contains(use.symbol) ||
                !declarationOwners.TryGetValue(use.symbol, out int outer) || outer == 0) continue;
            int reader = function(id);
            if (reader == outer) continue;
            if (!readers.TryGetValue(use.symbol, out HashSet<int> targets))
                readers[use.symbol] = targets = [];
            targets.Add(reader);
        }

        // One object per activation cannot represent a loop-local binding.
        // For locals require a completed initializer before every construction.
        foreach ((int id, MlirLexicalBinding binding) in Declarations)
        {
            int symbol = binding.Storage.symbol;
            if (!readers.TryGetValue(symbol, out HashSet<int> targets) || !targets.All(creations.ContainsKey) ||
                binding.IsVar || binding.Source.kind != NodeKind.Variable || binding.Source.right != 0) continue;
            string type = c.DotnetTypes.GetValueOrDefault(symbol);
            if (MlirClrType.ReferenceElement(type) != null)
                throw new CompilationException("Cannot capture a CLR reference in a delegate");
            int outer = declarationOwners[symbol];
            int owner = NodeAt(outer).symbol;
            if (c.DotnetOwners.GetValueOrDefault(owner, -1) == 0 || SeparateBodyVars.Contains(outer)) continue;
            int body = NodeAt(outer).left;
            if (!binding.IsParameter && (Parents.at(id) != body || binding.Source.left == 0 ||
                NodeAt(binding.Source.left).kind == NodeKind.Undefined)) continue;
            if (!targets.All(target => function(creations[target]) == outer)) continue;
            if (!binding.IsParameter && !targets.All(target => AfterDeclaration(creations[target])))
                throw new CompilationException("Initialize the captured local before constructing a CLR delegate");
            if (type == null || !Storable(type)) continue;
            DelegateFields.Add(symbol, owner);
            foreach (int target in targets) DelegateMethods[NodeAt(target).symbol] = owner;
            Captured.Remove(symbol);

            bool AfterDeclaration(int creation)
            {
                int statement = creation;
                while (statement != 0 && Parents.at(statement) != body) statement = Parents.at(statement);
                for (int next = NodeAt(id).next; next != 0; next = NodeAt(next).next)
                    if (next == statement) return true;
                return false;
            }
        }

        bool Storable(string type)
        {
            if (type is "i32" or "f64" or "i1" or "i64" or "ui64" or "!tsnet.string") return true;
            int index = MlirClrType.ImportIndex(type);
            return index > 0 && (c.DotnetClasses[index - 1].TypeArguments?.All(Storable) ?? true);
        }
    }
}

internal sealed partial class MlirFrontend
{
    readonly Dictionary<int, int> delegateClasses = [];

    void DeclareDelegateClasses(string assemblyName)
    {
        if (captures.DelegateFields.Count == 0) return;
        List<MlirClrType> types = [.. Source.DotnetClasses];
        foreach (IGrouping<int, KeyValuePair<int, int>> group in captures.DelegateFields.GroupBy(pair => pair.Value))
        {
            string name = $"<Closure_{group.Key}>";
            Dictionary<string, MlirFieldExport> fields = [];
            MlirClrType closure = new(assemblyName, "", name, IsSealed: true)
                { IsClosure = true, DeclaredFields = fields };
            int index = types.FindIndex(t => t.IsClosure && t.Name == name) + 1;
            if (index == 0)
            {
                types.Add(closure);
                index = types.Count;
            }
            else types[index - 1] = closure;
            delegateClasses.Add(group.Key, index);
            string owner = MlirClrType.StorageName(index);
            Bind($"__closure_new_{group.Key}", ".ctor", ClrMember.Constructor, [], "void");
            foreach ((int symbol, int _) in group)
            {
                string field = $"value_{symbol}";
                string type = Source.DotnetExactSignatures.GetValueOrDefault(symbol, Source.DotnetTypes[symbol]);
                fields.Add(field, new(type, FieldAttributes.Assembly));
                Bind($"__closure_get_{symbol}", field, ClrMember.FieldGet, [], type);
                Bind($"__closure_set_{symbol}", field, ClrMember.FieldSet, [new("value", type)], "void");
            }

            void Bind(string symbol, string member, ClrMember kind, MlirExportParameter[] inputs, string result)
            {
                MlirMethodExport method = new("", name, member, inputs, result, []);
                MlirClrCall call = new(method, [], null, kind, owner);
                clrBindings.Add(symbol, new(assemblyName, "", name, member) { ClrCall = call });
                DeclareClrSignature(symbol, call);
            }
        }
        Source.DotnetClasses = types.ToArray();
    }

    sealed partial class Body
    {
        Value delegateClosure;

        IEnumerable<string> DelegateReceiver(Node method)
        {
            if (!owner.captures.DelegateMethods.TryGetValue(method.symbol, out int outer)) yield break;
            delegateClosure = new("%closure", MlirClrType.StorageName(owner.delegateClasses[outer]));
            yield return $"%closure: {delegateClosure.Type}";
        }

        Value ReadDelegateField(int symbol)
        {
            string type = C.DotnetTypes[symbol];
            Value item = Call($"__closure_get_{symbol}", type, delegateClosure);
            return type == "i32" ? ExplicitInteger(item, C.DotnetExactSignatures.GetValueOrDefault(symbol)) : item;
        }

        Value WriteDelegateField(Node binding, Value value)
        {
            int symbol = binding.symbol;
            string type = C.DotnetExactSignatures.GetValueOrDefault(symbol, C.DotnetTypes[symbol]);
            Value item = ClrArgument(value, type, binding);
            Effect($"__closure_set_{symbol}", delegateClosure, item);
            return item.Type == "i32" ? ExplicitInteger(item, type) : item;
        }
    }
}
