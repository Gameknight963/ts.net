using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCallbackOptionsLowering
{
    readonly record struct ObjectOptionInput(int Source, int Property, int Callback, bool BareCallback);

    static MlirCallbackOptionsLowering TrySplitObjectOptions(Compiler c, MlirCapturePlan captures,
        Dictionary<int, Formal> formals, Routing[] plans, ILookup<int, int> names, int[] incoming)
    {
        if (MlirCapturePlan.MayExposeObjectPrototype(c)) return null;
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var parameters = formals.Values.ToLookup(formal => N(formal.Declaration).symbol);
        var definitions = captures.Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var uses = formals.Values.SelectMany(formal => formal.Actuals.Where(actual => actual != 0)
            .Select(actual => (actual, formal))).ToLookup(entry => entry.actual, entry => entry.formal);
        foreach (var plan in plans)
        {
            var arm = N(N(plan.Branch).third);
            if (arm.kind != NodeKind.If) continue;
            int key = get_token(N(N(arm.left).left).token, c).text;
            if (key == 0 || MlirPlainClasses.InheritedObjectProperty(key, c)) continue;
            if (TryPlan(plan, key) is {} split) return split;
        }
        return null;

        MlirCallbackOptionsLowering TryPlan(Routing plan, int key)
        {
            var lanes = new Dictionary<int, ObjectOptionInput[]>();
            var localOptions = new HashSet<int>();
            var queue = new Queue<int>();
            var routingFunction = get_symbol(formals[plan.Parameter].Function, c).function;
            bool hasObjectCallback = false;
            queue.Enqueue(plan.Parameter);
            while (queue.TryDequeue(out int id))
            {
                if (lanes.ContainsKey(id)) continue;
                var formal = formals[id];
                var parameter = N(id);
                if (parameter.next != 0 || definitions[parameter.symbol].Count() != 1 ||
                    id != plan.Parameter && !OrdinaryForwardingParameter(parameter)) return null;
                var owner = N(get_symbol(formal.Function, c).function);
                int first = owner.fourth == 0 ? owner.children : N(owner.fourth).next;
                int position = MlirPlainClasses.CallbackNodes(c, first).TakeWhile(parameter => parameter != id).Count();
                var inputs = new ObjectOptionInput[formal.Actuals.Length];
                lanes.Add(id, inputs);
                for (int i = 0; i < inputs.Length; i++)
                {
                    int call = formal.Calls[i], actual = formal.Actuals[i];
                    // The appended argument follows the existing options slot.
                    if (incoming[call] != 1)
                        return null;
                    if (actual == 0)
                    {
                        if (MlirPlainClasses.CallbackNodes(c, N(call).children).Count() != position) return null;
                        continue;
                    }
                    if (incoming[actual] != 1 || captures.Parents.at(actual) != call || N(actual).next != 0)
                        return null;
                    if (N(actual) is { kind: NodeKind.Name } name && parameters.Contains(name.symbol))
                    {
                        if (parameters[name.symbol].Count() != 1) return null;
                        var source = parameters[name.symbol].Single();
                        if (source.Declaration == plan.Parameter ||
                            scalar_owner(actual, captures.Parents, c) != get_symbol(source.Function, c).function)
                            return null;
                        inputs[i] = new(source.Declaration, 0, 0, false);
                        queue.Enqueue(source.Declaration);
                    }
                    else if (RootCallback(actual))
                        inputs[i] = new(0, 0, actual, true);
                    else if (!MlirCapturePlan.PureCallbackUndefined(actual, c))
                    {
                        if (!InspectObjectInput(actual, out inputs[i])) return null;
                        hasObjectCallback |= inputs[i].Property != 0;
                    }
                }
            }
            if (!hasObjectCallback) return null;

            var forwards = lanes.Keys.SelectMany(id => formals[id].Actuals).ToHashSet();
            foreach (int id in lanes.Keys.Where(id => id != plan.Parameter))
                if (!names[N(id).symbol].All(forwards.Contains)) return null;
            if (localOptions.Any(symbol => !names[symbol].All(forwards.Contains))) return null;

            // The removed property must be observable only in the routing block.
            // Follow the original object through proven direct calls.
            var recordFormals = new HashSet<int>();
            queue.Enqueue(plan.Parameter);
            while (queue.TryDequeue(out int id))
            {
                if (!recordFormals.Add(id)) continue;
                int symbol = N(id).symbol;
                if (definitions[symbol].Count() != 1) return null;
                foreach (int read in names[symbol])
                {
                    if (id == plan.Parameter && plan.Removed.Contains(read)) continue;
                    if (incoming[read] != 1) return null;
                    if (uses[read].Count() == 1)
                    {
                        int target = uses[read].Single().Declaration;
                        if (lanes.ContainsKey(target) || !OrdinaryForwardingParameter(N(target))) return null;
                        queue.Enqueue(target);
                        continue;
                    }
                    int access = captures.Parents.at(read);
                    var property = N(access);
                    if (access == 0 || incoming[access] != 1 || property is not
                        { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                        property.left != read || same(key, property.name, c) ||
                        MlirPlainClasses.InheritedObjectProperty(property.name, c) ||
                        !MlirPlainClasses.ReadOnlyUse(access, c, captures.Parents)) return null;
                }
            }

            var affected = recordFormals.Concat(lanes.Keys).Distinct().Select(id => formals[id]).ToArray();
            // Arguments can expose a removed field or the appended argument,
            // including from an arrow nested in the affected function.
            var affectedBodies = affected.Select(formal => get_symbol(formal.Function, c).function).ToHashSet();
            if (Enumerable.Range(1, c.node_store.count()).Any(id => N(id).kind == NodeKind.Arguments &&
                    InsideAffectedBody(id))) return null;
            var lowering = new MlirCallbackOptionsLowering(c, affected);
            c.node_store = c.node_store.Copy();
            c.symbol_store = c.symbol_store.Copy();
            c.ClassFields = null;
            try
            {
                var local = N(plan.Local);
                var callbackParameters = lanes.Keys.ToDictionary(id => id, id =>
                {
                    int symbol = local.symbol;
                    if (id != plan.Parameter)
                    {
                        var original = get_symbol(N(id).symbol, c);
                        symbol = c.symbol_store.add(original with
                        {
                            name = local.name, type = local.type, constant = false,
                            id = c.symbol_store.count(), next = 0
                        });
                    }
                    int parameter = c.node_store.add(local with { symbol = symbol, left = 0, next = 0 });
                    c.node_store.put(id, N(id) with { next = parameter });
                    return parameter;
                });
                foreach (var (id, inputs) in lanes)
                {
                    var formal = formals[id];
                    var actuals = (int[])formal.Actuals.Clone();
                    var added = new int[inputs.Length];
                    for (int i = 0; i < inputs.Length; i++)
                    {
                        int actual = actuals[i];
                        if (actual == 0)
                        {
                            int site = formal.Calls[i];
                            var call = N(site);
                            int last = MlirPlainClasses.CallbackNodes(c, call.children).LastOrDefault();
                            actual = actuals[i] = c.node_store.add(N(local.left));
                            if (last == 0) c.node_store.put(site, call with { children = actual });
                            else c.node_store.put(last, N(last) with { next = actual });
                        }
                        var input = inputs[i];
                        var value = N(actual);
                        Node callback;
                        if (input.Source != 0)
                        {
                            var source = N(callbackParameters[input.Source]);
                            callback = value with { symbol = source.symbol, name = source.name, type = source.type };
                        }
                        else if (input.Callback != 0) callback = N(input.Callback);
                        else callback = N(local.left);
                        added[i] = c.node_store.add(callback with { next = 0 });
                        if (input.BareCallback)
                            value = new() { kind = NodeKind.Object, token = value.token, type = N(id).type };
                        c.node_store.put(actual, value with { next = added[i] });
                    }
                    int index = Array.FindIndex(affected, witness => witness.Declaration == id);
                    affected[index] = formal with { Actuals = actuals };
                    lowering.addedWitnesses.Add(new(formal.Function, callbackParameters[id], formal.Calls, added));
                }
                // All call sites must copy the callback before a shared literal
                // loses the field. Keep the literal in its original initializer.
                foreach (var input in lanes.Values.SelectMany(inputs => inputs)
                    .Where(input => input.Property != 0).DistinctBy(input => input.Property))
                    RemoveCallbackProperty(input.Property, input.Callback);
                // The first local and its routing branch now have no body.
                int body = N(routingFunction).left;
                c.node_store.put(body, N(body) with { children = N(plan.Branch).next });
                foreach (int id in plan.Removed)
                    if (id != N(plan.Parameter).left) Clear(id);
                Clear(plan.EmptyOptions);
                Clear(plan.Local);
                return lowering;
            }
            catch
            {
                lowering.Dispose();
                throw;
            }

            bool InsideAffectedBody(int id)
            {
                for (int current = captures.Parents.at(id); current != 0; current = captures.Parents.at(current))
                    if (affectedBodies.Contains(current)) return true;
                return false;
            }

            void Clear(int id) => c.node_store.put(id, new() { kind = NodeKind.Block, token = N(id).token });

            void RemoveCallbackProperty(int property, int callback)
            {
                int literal = captures.Parents.at(property);
                int previous = 0;
                for (int id = N(literal).children; id != property; id = N(id).next) previous = id;
                int next = N(property).next;
                if (previous == 0) c.node_store.put(literal, N(literal) with { children = next });
                else c.node_store.put(previous, N(previous) with { next = next });
                Clear(property);
                Clear(callback);
            }

            bool RootCallback(int id) => N(id) is { kind: NodeKind.Name, symbol: not 0,
                    left: 0, right: 0, third: 0, fourth: 0, children: 0 } value &&
                captures.RootFunctions.ContainsKey(value.symbol) && !captures.WrittenFunctions.Contains(value.symbol) &&
                !definitions.Contains(value.symbol);

            bool InspectObjectInput(int id, out ObjectOptionInput input)
            {
                if (N(id).kind != NodeKind.Name) return InspectLiteral(id, out input);
                input = default;
                var name = N(id);
                if (name is not { symbol: not 0, left: 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                    definitions[name.symbol].Count() != 1) return false;
                var (declaration, binding) = definitions[name.symbol].Single();
                if (binding.IsParameter || binding.IsVar || binding.Source is not
                    { kind: NodeKind.Variable, constant: true, left: not 0,
                        right: 0, third: 0, fourth: 0, children: 0 } local ||
                    incoming[local.left] != 1 || captures.Parents.at(local.left) != declaration) return false;
                bool initialized = binding.Scope == 0
                    ? captures.ModuleBindingPrecedes(declaration, id, incoming, c)
                    : scalar_owner(declaration, captures.Parents, c) == scalar_owner(id, captures.Parents, c) &&
                        captures.BindingPrecedes(declaration, id, incoming, c);
                if (!initialized || !InspectLiteral(local.left, out input)) return false;
                localOptions.Add(name.symbol);
                return true;
            }

            bool InspectLiteral(int id, out ObjectOptionInput input)
            {
                input = default;
                var literal = N(id);
                if (literal is not { kind: NodeKind.Object, left: 0, right: 0, third: 0, fourth: 0, constant: false })
                    return false;
                var fields = new List<int>();
                foreach (int field in MlirPlainClasses.CallbackNodes(c, literal.children))
                {
                    var entry = N(field);
                    if (incoming[field] != 1 || captures.Parents.at(field) != id ||
                        entry is not { kind: NodeKind.Property, name: not 0, left: not 0, right: 0,
                            third: 0, fourth: 0, children: 0, constant: false } ||
                        incoming[entry.left] != 1 || captures.Parents.at(entry.left) != field ||
                        fields.Any(name => same(name, entry.name, c))) return false;
                    fields.Add(entry.name);
                    if (same(entry.name, key, c))
                    {
                        if (!RootCallback(entry.left)) return false;
                        input = new(0, field, entry.left, false);
                    }
                    else if (MlirPlainClasses.InheritedObjectProperty(entry.name, c) || !PrimitiveOption(entry.left)) return false;
                }
                return true;
            }

            bool PrimitiveOption(int id)
            {
                while (N(id) is { kind: NodeKind.Sequence, right: not 0 } sequence) id = sequence.right;
                return N(id).kind is NodeKind.Number or NodeKind.String or NodeKind.Boolean or NodeKind.Null or NodeKind.Undefined;
            }
        }
    }
}
