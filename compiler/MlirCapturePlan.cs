using System.Text;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

// Lexical binding decisions only. Storage and control-flow emission remain in
// the MLIR frontend; this analysis performs no source-level optimization.
internal sealed class MlirCapturePlan
{
    internal readonly HashSet<int> Captured = [];
    internal readonly Dictionary<int, Node> Bindings = [];
    internal readonly Dictionary<int, Dictionary<int, Node>> Scopes = [];
    internal readonly Dictionary<int, Node> RootFunctions = [];
    internal readonly HashSet<int> WrittenFunctions = [];
    internal readonly HashSet<int> SeparateBodyVars = [];
    internal bool Enabled => Captured.Count != 0;

    internal static MlirCapturePlan Create(Compiler c)
    {
        var result = new MlirCapturePlan();
        var parents = il_node_parents(c);
        var declarations = new List<(int Id, Node Node, int Scope)>();
        var declarationOwners = new Dictionary<int, int>();
        string Text(int id)
        {
            var bytes = new byte[text_size(id, c)];
            for (int i = 0; i < bytes.Length; i++) bytes[i] = text_byte(id, i, c);
            return Encoding.UTF8.GetString(bytes);
        }
        string Op(Node node) => Text(get_token(node.token, c).text);
        int Function(int id)
        {
            for (int current = id; current != 0; current = parents.at(current))
                if (get_node(current, c).kind == NodeKind.Function) return current;
            return 0;
        }
        bool Parameter(int id, int scope) => scope > 0 && get_node(scope, c).kind == NodeKind.Function && parents.at(id) == scope;
        for (int id = c.functions; id != 0; id = get_node(id, c).next)
        {
            var fn = get_node(id, c);
            if (parents.at(id) == 0) result.RootFunctions[fn.symbol] = fn;
            for (int p = fn.children; p != 0; p = get_node(p, c).next)
                if (get_node(p, c).left != 0 || get_node(p, c).third != 0) result.SeparateBodyVars.Add(id);
        }
        int Scope(int id, Node node)
        {
            int owner = Function(id);
            bool parameter = Parameter(id, owner);
            bool variable = node.fourth != 0 && get_node(node.fourth, c).kind == NodeKind.String && Op(get_node(node.fourth, c)) == "var";
            if (parameter) return owner;
            if (variable) return owner != 0 && result.SeparateBodyVars.Contains(owner) ? -owner : owner;
            for (int scope = parents.at(id); scope != 0; scope = parents.at(scope))
            {
                var entry = get_node(scope, c);
                if (entry.kind == NodeKind.Function || entry.kind == NodeKind.For || entry.kind == NodeKind.ForOf || entry.kind == NodeKind.ForIn ||
                    entry.kind == NodeKind.Switch && !entry.constant || entry.kind == NodeKind.Block && entry.name != 0)
                    return scope;
            }
            return 0;
        }
        for (int id = 1; id <= c.node_store.count(); id++)
        {
            var node = get_node(id, c);
            if (node.kind != NodeKind.Variable || node.symbol == 0) continue;
            int scope = Scope(id, node);
            declarations.Add((id, node, scope));
            declarationOwners.TryAdd(node.symbol, Function(id));
            if (!result.Bindings.ContainsKey(node.symbol) || Parameter(id, scope))
            {
                var binding = node;
                if (Parameter(id, scope)) binding.constant = false;
                result.Bindings[node.symbol] = binding;
            }
        }
        for (int id = 1; id <= c.node_store.count(); id++)
        {
            var node = get_node(id, c);
            if (node.kind != NodeKind.Name || node.symbol == 0) continue;
            int parentId = parents.at(id); var parent = parentId == 0 ? default : get_node(parentId, c);
            bool direct = parent.kind == NodeKind.Call && parent.left == id;
            bool written = parent.kind is NodeKind.Assign or NodeKind.Update && parent.left == id;
            if (result.RootFunctions.ContainsKey(node.symbol))
            {
                if (!direct) result.Captured.Add(node.symbol);
                if (written) result.WrittenFunctions.Add(node.symbol);
            }
            else if (result.Bindings.ContainsKey(node.symbol))
            {
                if (declarationOwners[node.symbol] != Function(id)) result.Captured.Add(node.symbol);
            }
        }
        foreach (int symbol in result.RootFunctions.Keys)
        {
            var declaration = result.RootFunctions[symbol];
            if (declaration.fourth != 0 && Text(get_node(declaration.fourth, c).name) == "arguments receiver")
                result.Captured.Add(symbol);
            if (declarations.Any(d => d.Scope == 0 && d.Node.symbol != symbol && Text(d.Node.name) == Text(declaration.name)))
                throw new CompilationException("Conflicting function and variable declarations have separate compiler bindings");
            if (declarations.Any(d => d.Node.symbol == symbol && d.Node.left != 0 &&
                !(get_node(d.Node.left, c).kind == NodeKind.Undefined && get_node(d.Node.left, c).constant)))
            {
                result.WrittenFunctions.Add(symbol);
                result.Captured.Add(symbol);
            }
        }
        if (!result.Enabled) return result;
        // All declaration objects are created once per entry run. Even a direct
        // call must become an ordinary lookup if its binding can be replaced.
        int any = 0;
        for (int id = c.types; id != 0; id = get_type(id, c).next)
            if (get_type(id, c).kind == TypeKind.Any) { any = id; break; }
        if (any == 0) throw new CompilationException("Missing general value type for lexical environments");
        void Add(int scope, Node binding)
        {
            if (!result.Scopes.TryGetValue(scope, out var bindings)) result.Scopes[scope] = bindings = [];
            bindings.TryAdd(binding.symbol, binding);
        }
        foreach (var declaration in declarations)
            if (result.Captured.Contains(declaration.Node.symbol))
            {
                var binding = declaration.Node;
                if (Parameter(declaration.Id, declaration.Scope)) binding.constant = false;
                Add(declaration.Scope, binding);
            }
        // An environment is also needed when only nested parameters/locals are
        // captured and the module itself has no captured bindings.
        result.Scopes.TryAdd(0, []);
        foreach (var (symbol, fn) in result.RootFunctions)
        {
            var binding = fn; binding.kind = NodeKind.Variable; binding.type = any; binding.constant = false;
            result.Captured.Add(symbol); result.Bindings[symbol] = binding;
            if (!result.Scopes.TryGetValue(0, out var root)) result.Scopes[0] = root = [];
            root[symbol] = binding;
        }
        return result;
    }
}
