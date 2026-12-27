using System.Reflection;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

using static CompilerFunctions;

internal sealed partial class MlirCapturePlan
{
    // Values are node IDs. Parameters and top-level locals share a function
    // activation. Nested blocks get new storage each time execution enters them.
    internal readonly Dictionary<int, int> DelegateFields = [];
    internal readonly Dictionary<int, int> DelegateMethods = [];
    internal readonly Dictionary<int, HashSet<int>> DelegateParents = [];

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

        // Require a completed initializer before every construction.
        Dictionary<int, HashSet<int>> scopes = [];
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
            if (SeparateBodyVars.Contains(outer) ||
                c.DotnetOwners.GetValueOrDefault(owner, -1) == 0 && !creations.ContainsKey(outer)) continue;
            int body = NodeAt(outer).left;
            int scope = outer;
            // A for-of binding is initialized by the loop on entry to each body.
            bool iteration = !binding.IsParameter && binding.Scope != 0 && NodeAt(binding.Scope).kind == NodeKind.ForOf &&
                (NodeAt(binding.Scope).left == id || NodeAt(binding.Scope).left == Parents.at(id) &&
                    NodeAt(Parents.at(id)).kind == NodeKind.Block);
            if (iteration) body = scope = binding.Scope;
            else if (!binding.IsParameter)
            {
                if (binding.Source.left == 0 || NodeAt(binding.Source.left).kind == NodeKind.Undefined) continue;
                if (Parents.at(id) != body)
                {
                    scope = binding.Scope;
                    if (scope == 0 || scope != Parents.at(id) || NodeAt(scope).kind != NodeKind.Block) continue;
                    body = scope;
                }
            }
            // A delegate can construct another delegate that reads this binding.
            // Keep the same storage reachable through every intervening method.
            HashSet<int> consumers = [];
            bool ReachDeclaration(int target)
            {
                HashSet<int> path = [];
                while (target != outer)
                {
                    if (!creations.TryGetValue(target, out int creation) || !path.Add(target))
                        return false;
                    if (!consumers.Add(target)) return true;
                    target = function(creation);
                }
                return true;
            }
            if (!targets.All(ReachDeclaration)) continue;
            if (!binding.IsParameter && consumers.Any(target => function(creations[target]) == outer &&
                !AfterDeclaration(creations[target])))
                throw new CompilationException("Initialize the captured local before constructing a CLR delegate");
            if (type == null || !Storable(type)) continue;
            DelegateFields.Add(symbol, scope);
            foreach (int target in consumers)
            {
                if (!scopes.TryGetValue(target, out HashSet<int> used))
                    scopes.Add(target, used = []);
                used.Add(scope);
            }

            bool AfterDeclaration(int creation)
            {
                int statement = creation;
                while (statement != 0 && Parents.at(statement) != body) statement = Parents.at(statement);
                if (iteration) return statement == NodeAt(scope).fourth;
                for (int next = NodeAt(id).next; next != 0; next = NodeAt(next).next)
                    if (next == statement) return true;
                return false;
            }
        }

        // A delegate only retains the innermost scope it uses. When it also
        // uses outer variables, share their storage by reference.
        foreach ((int target, HashSet<int> used) in scopes)
        {
            int inner = 0;
            int NextScope(int node) => creations.TryGetValue(node, out int creation)
                ? Parents.at(creation) : Parents.at(node);
            for (int parent = NextScope(target); parent != 0 && used.Count != 0; parent = NextScope(parent))
            {
                if (!used.Remove(parent)) continue;
                if (inner == 0) inner = parent;
                else
                {
                    if (!DelegateParents.TryGetValue(inner, out HashSet<int> links))
                        DelegateParents.Add(inner, links = []);
                    links.Add(parent);
                }
            }
            if (used.Count != 0 || inner == 0)
                throw new CompilationException("Delegate capture outside its lexical scope");
            DelegateMethods.Add(NodeAt(target).symbol, inner);
        }
        Captured.ExceptWith(DelegateFields.Keys);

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
        foreach (int scope in captures.DelegateFields.Values.Distinct())
        {
            string name = $"<Closure_{scope}>";
            MlirClrType closure = new(assemblyName, "", name, IsSealed: true) { IsClosure = true };
            int index = types.FindIndex(t => t.IsClosure && t.Name == name) + 1;
            if (index == 0)
            {
                types.Add(closure);
                index = types.Count;
            }
            else types[index - 1] = closure;
            delegateClasses.Add(scope, index);
        }
        foreach (IGrouping<int, KeyValuePair<int, int>> group in captures.DelegateFields.GroupBy(pair => pair.Value))
        {
            int index = delegateClasses[group.Key];
            string name = types[index - 1].Name;
            Dictionary<string, MlirFieldExport> fields = new();
            types[index - 1] = types[index - 1] with { DeclaredFields = fields };
            string owner = MlirClrType.StorageName(index);
            if (captures.DelegateParents.TryGetValue(group.Key, out HashSet<int> parents))
            {
                foreach (int parent in parents)
                {
                    string field = $"parent_{parent}";
                    string type = MlirClrType.StorageName(delegateClasses[parent]);
                    fields.Add(field, new(type, FieldAttributes.Assembly));
                    Bind($"__closure_parent_{group.Key}_{parent}", field, ClrMember.FieldGet, [], type);
                    Bind($"__closure_link_{group.Key}_{parent}", field, ClrMember.FieldSet, [new("value", type)], "void");
                }
            }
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
            }
        }
        Source.DotnetClasses = types.ToArray();
    }

    sealed partial class Body
    {
        readonly Dictionary<int, Value> delegateClosures = [];

        void EnterDelegateScope(int scope)
        {
            if (!owner.delegateClasses.TryGetValue(scope, out int closureType)) return;
            Value closure = Call($"__closure_new_{scope}", MlirClrType.StorageName(closureType));
            delegateClosures[scope] = closure;
            if (owner.captures.DelegateParents.TryGetValue(scope, out HashSet<int> parents))
                foreach (int parent in parents)
                    Effect($"__closure_link_{scope}_{parent}", closure, delegateClosures[parent]);
        }

        void LoadDelegateParents(int method)
        {
            if (!owner.captures.DelegateMethods.TryGetValue(method, out int scope) ||
                !owner.captures.DelegateParents.TryGetValue(scope, out HashSet<int> parents)) return;
            foreach (int parent in parents)
                delegateClosures[parent] = Call($"__closure_parent_{scope}_{parent}",
                    MlirClrType.StorageName(owner.delegateClasses[parent]), delegateClosures[scope]);
        }

        Value DelegateStorage(int symbol) => delegateClosures[owner.captures.DelegateFields[symbol]];

        IEnumerable<string> DelegateReceiver(Node method)
        {
            if (!owner.captures.DelegateMethods.TryGetValue(method.symbol, out int outer)) yield break;
            Value receiver = new("%closure", MlirClrType.StorageName(owner.delegateClasses[outer]));
            delegateClosures.Add(outer, receiver);
            yield return $"%closure: {receiver.Type}";
        }

        Value ReadDelegateField(int symbol)
        {
            string type = C.DotnetTypes[symbol];
            Value item = Call($"__closure_get_{symbol}", type, DelegateStorage(symbol));
            return type == "i32" ? ExplicitInteger(item, C.DotnetExactSignatures.GetValueOrDefault(symbol)) : item;
        }

        Value WriteDelegateField(Node binding, Value value)
        {
            int symbol = binding.symbol;
            string type = C.DotnetExactSignatures.GetValueOrDefault(symbol, C.DotnetTypes[symbol]);
            Value item = ClrArgument(value, type, binding);
            Effect($"__closure_set_{symbol}", DelegateStorage(symbol), item);
            return item.Type == "i32" ? ExplicitInteger(item, type) : item;
        }
    }
}
