using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed class MlirPlainClasses
{
    internal sealed record Field(int Name, int Initializer, string Storage);
    internal readonly HashSet<int> ErasedDeclarations = [];
    internal readonly HashSet<int> ErasedFunctions = [];
    internal readonly Dictionary<int, Field[]> Instances = [];
    internal readonly Dictionary<int, Field[]> Receivers = [];
    internal readonly HashSet<int> Methods = [];
    internal readonly Dictionary<int, Field> Reads = [];
    internal readonly Dictionary<int, int> Calls = [];

    internal void Select(Compiler c, MlirCapturePlan captures)
    {
        Node N(int id) => get_node(id, c);
        bool IsFieldName(int id)
        {
            int length = text_size(id, c);
            for (int i = 0; i < length; i++)
                if (text_byte(id, i, c) == 0) return false;
            return length != 0;
        }
        bool HasOp(Node n, string op) => is_text(get_token(n.token, c).text, op, c);
        bool IsName(int id, int symbol) => id != 0 && N(id).kind == NodeKind.Name && N(id).symbol == symbol;
        IEnumerable<int> List(int first)
        {
            for (int id = first; id != 0; id = N(id).next) yield return id;
        }
        IEnumerable<int> ModuleStatements(int first)
        {
            foreach (int id in List(first))
                if (N(id).kind == NodeKind.Block && N(id).name == 0)
                    foreach (int child in ModuleStatements(N(id).children)) yield return child;
                else yield return id;
        }
        var root = ModuleStatements(c.statements).Select((id, order) => (id, order)).ToDictionary(x => x.id, x => x.order);
        var candidates = root.Keys.Where(id => N(id).kind == NodeKind.Variable && N(id).left != 0 &&
            N(N(id).left).kind == NodeKind.Call && HasOp(N(N(id).left), "class definition")).ToArray();
        if (candidates.Length == 0) return;
        var names = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.Name)
            .ToLookup(id => N(id).symbol);
        var functionValues = Enumerable.Range(1, c.node_store.count()).Where(id => N(id).kind == NodeKind.FunctionValue)
            .ToLookup(id => N(id).symbol);
        var incoming = new int[c.node_store.count() + 1];
        for (int id = 1; id < incoming.Length; id++)
        {
            var node = N(id);
            incoming[node.left]++;
            incoming[node.right]++;
            incoming[node.third]++;
            incoming[node.fourth]++;
            foreach (int child in List(node.children))
                if (child != node.fourth) incoming[child]++;
        }
        var declarations = captures.Declarations.Values.ToLookup(d => d.Storage.symbol);
        int Parent(int id) => captures.Parents.at(id);
        bool Binding(int id) => root.ContainsKey(id) && captures.Declarations.TryGetValue(id, out var declaration) &&
            declaration.Scope == 0 && declarations[declaration.Storage.symbol].Count() == 1;
        bool Marker(int id, string op) => id != 0 && HasOp(N(id), op) && N(id).left == 0 &&
            N(id).right == 0 && N(id).third == 0 && N(id).fourth == 0 && N(id).children == 0;
        int SoleFunction(int reference)
        {
            int function = scalar_field_function(reference, c);
            return function != 0 && incoming[reference] == 1 && functionValues[N(function).symbol].Count() == 1
                ? function : 0;
        }

        void SelectClass(int id)
        {
            var declaration = N(id);
            var call = N(declaration.left);
            if (!Binding(id) || call.children != 0 || call.left == 0) return;
            int factoryId = SoleFunction(call.left);
            if (factoryId == 0) return;
            var factory = N(factoryId);
            if (factory.children != 0 || factory.left == 0 || N(factory.left).kind != NodeKind.Block) return;
            int innerId = N(factory.left).children;
            var brands = new HashSet<int>();
            while (innerId != 0 && N(innerId).kind == NodeKind.Variable &&
                is_text(get_symbol(N(innerId).symbol, c).name, "$private", c))
            {
                var brand = N(innerId);
                if (brand.symbol == 0 || brand.right != 0 || brand.third != 0 || brand.fourth != 0 ||
                    !Marker(brand.left, "undefined") || !brands.Add(brand.symbol)) return;
                innerId = brand.next;
            }
            if (innerId == 0) return;
            var inner = N(innerId);
            if (inner.kind != NodeKind.Variable || inner.left == 0 || inner.next == 0) return;
            var klass = N(inner.left);
            if (klass.kind != NodeKind.ClassValue || klass.left == 0 || klass.right != 0 ||
                klass.third != 0 || !Marker(klass.fourth, "instance")) return;
            var staticInit = N(inner.next);
            if (staticInit.kind != NodeKind.ClassStatic || !IsName(staticInit.left, inner.symbol) ||
                staticInit.right == 0 || staticInit.next == 0) return;
            var returned = N(staticInit.next);
            if (returned.kind != NodeKind.Return || !IsName(returned.left, inner.symbol) || returned.next != 0) return;
            int fieldsId = SoleFunction(klass.left), staticsId = SoleFunction(staticInit.right);
            if (fieldsId == 0 || staticsId == 0 || N(fieldsId).left == 0 || N(staticsId).left == 0) return;
            var fieldBody = N(N(fieldsId).left);
            var staticBody = N(N(staticsId).left);
            if (fieldBody.kind != NodeKind.Block || staticBody.kind != NodeKind.Block || staticBody.children != 0) return;
            int fieldReceiver = N(fieldsId).fourth;
            if (fieldReceiver == 0) return;
            int receiverSymbol = N(fieldReceiver).symbol;
            var fields = new Dictionary<int, Field>();
            var initialBrands = new HashSet<int>();
            foreach (int fieldId in List(fieldBody.children))
            {
                var field = N(fieldId);
                if (field.kind != NodeKind.ClassField || !IsName(field.left, receiverSymbol) || field.right == 0) return;
                if (field.fourth != 0)
                {
                    if (!brands.Contains(field.symbol) || !IsName(field.fourth, field.symbol) || !Marker(field.third, "1") ||
                        !Marker(field.right, "undefined") || !initialBrands.Add(field.symbol)) return;
                    continue;
                }
                if (field.third != 0 || field.name == 0) return;
                var initializer = N(field.right);
                string storage = get_type(initializer.type, c).kind switch
                {
                    TypeKind.Number => "f64", TypeKind.Boolean => "i1", TypeKind.String => "!tsnet.string", _ => null
                };
                if (storage == null || !IsFieldName(field.name) ||
                    !scalar_class_literal(field.right, get_type(initializer.type, c).kind, c) ||
                    !fields.TryAdd(field.name, new(field.name, field.right, storage))) return;
            }
            if (fields.Count == 0 || !initialBrands.SetEquals(brands)) return;
            var publicMethods = new Dictionary<int, int>();
            var privateMethods = new Dictionary<int, int>();
            var methodReceivers = new Dictionary<int, int>();
            foreach (int methodId in List(klass.children))
            {
                var property = N(methodId);
                if (property.kind != NodeKind.Property || property.constant || property.name == 0 ||
                    property.left == 0 || property.third != 0 || property.children != 0) return;
                int functionId = SoleFunction(property.left);
                if (functionId == 0) return;
                var fn = N(functionId);
                if (get_type(fn.type, c).kind is not (TypeKind.Number or TypeKind.Boolean or TypeKind.String) ||
                    fn.third != 0 || fn.fourth == 0 || fn.fourth != fn.children || N(fn.fourth).name != 0 ||
                    !methodReceivers.TryAdd(fn.symbol, N(fn.fourth).symbol)) return;
                if (List(N(fn.fourth).next).Any(param => N(param).kind != NodeKind.Variable || N(param).constant ||
                    N(param).left != 0 || N(param).right != 0 || N(param).third != 0)) return;
                if (property.fourth == 0)
                {
                    if (property.right != 0 || fields.ContainsKey(property.name) ||
                        !publicMethods.TryAdd(property.name, functionId)) return;
                }
                else if (!brands.Contains(property.symbol) || !IsName(property.right, property.symbol) ||
                    !Marker(property.fourth, "1") || !privateMethods.TryAdd(property.symbol, functionId)) return;
            }
            if (!brands.SetEquals(privateMethods.Keys)) return;

            var instanceSymbols = new HashSet<int>();
            foreach (int reference in names[declaration.symbol])
            {
                int constructId = Parent(reference);
                if (constructId == 0 || incoming[reference] != 1 || incoming[constructId] != 1) return;
                var construct = N(constructId);
                int instanceId = Parent(constructId);
                if (construct.kind != NodeKind.Construct || construct.left != reference || construct.children != 0 ||
                    construct.type != N(klass.fourth).type || !Binding(instanceId) || root[instanceId] <= root[id]) return;
                var instance = N(instanceId);
                if (instance.kind != NodeKind.Variable || !instance.constant || instance.left != constructId ||
                    !instanceSymbols.Add(instance.symbol)) return;
            }
            if (instanceSymbols.Count == 0) return;
            var reads = new Dictionary<int, Field>();
            var calls = new Dictionary<int, int>();
            var privateReferences = new HashSet<int>();
            bool Use(int receiver, bool allowPrivate)
            {
                int propertyId = Parent(receiver);
                if (propertyId == 0 || incoming[receiver] != 1 || incoming[propertyId] != 1) return false;
                var property = N(propertyId);
                if (property.kind != NodeKind.Property || property.left != receiver || property.right != 0 || property.name == 0)
                    return false;
                if (property.fourth == 0 && fields.TryGetValue(property.name, out var field))
                {
                    for (int child = propertyId, contextId = Parent(child); contextId != 0; child = contextId, contextId = Parent(child))
                    {
                        var context = N(contextId);
                        if (context.kind == NodeKind.Function) break;
                        if (context.kind == NodeKind.Destructure || context.left == child &&
                            (context.kind is NodeKind.Assign or NodeKind.Update or NodeKind.ForIn or NodeKind.ForOf ||
                             context.kind == NodeKind.Unary && HasOp(context, "delete"))) return false;
                    }
                    return reads.TryAdd(propertyId, field);
                }
                int functionId = property.fourth == 0 ? publicMethods.GetValueOrDefault(property.name) :
                    allowPrivate ? privateMethods.GetValueOrDefault(N(property.fourth).symbol) : 0;
                int callId = Parent(propertyId);
                if (functionId == 0 || callId == 0) return false;
                var invocation = N(callId);
                if (invocation.kind != NodeKind.Call || invocation.left != propertyId ||
                    List(invocation.children).Any(arg => N(arg).kind == NodeKind.Spread) ||
                    List(invocation.children).Count() != List(N(N(functionId).fourth).next).Count()) return false;
                if (property.fourth != 0) privateReferences.Add(property.fourth);
                return calls.TryAdd(callId, N(functionId).symbol);
            }
            foreach (int symbol in instanceSymbols)
                if (!names[symbol].All(reference => Use(reference, false))) return;
            foreach (int receiver in methodReceivers.Values)
                foreach (int reference in names[receiver])
                {
                    int resolve = Parent(reference);
                    if (resolve == 0 || incoming[reference] != 1 || N(resolve).kind != NodeKind.ResolveThis || N(resolve).constant ||
                        N(resolve).left != reference || !Use(resolve, true)) return;
                }
            foreach (int brand in brands)
                if (!names[brand].All(reference => privateReferences.Contains(reference) ||
                    Parent(reference) != 0 && (N(Parent(reference)).kind == NodeKind.ClassField && N(Parent(reference)).fourth == reference ||
                    N(Parent(reference)).kind == NodeKind.Property && N(Parent(reference)).right == reference))) return;

            Field[] layout = fields.Values.ToArray();
            ErasedDeclarations.Add(id);
            foreach (int fn in new[] { factoryId, fieldsId, staticsId })
                ErasedFunctions.Add(N(fn).symbol);
            foreach (int symbol in instanceSymbols) Instances.Add(symbol, layout);
            foreach (var (method, receiver) in methodReceivers)
            {
                Methods.Add(method);
                Receivers.Add(receiver, layout);
            }
            foreach (var (read, field) in reads) Reads.Add(read, field);
            foreach (var (methodCall, method) in calls) Calls.Add(methodCall, method);
            captures.Captured.ExceptWith(instanceSymbols);
            captures.Captured.ExceptWith(brands);
            captures.Captured.Remove(declaration.symbol);
        }
        foreach (int candidate in candidates) SelectClass(candidate);
    }
}
