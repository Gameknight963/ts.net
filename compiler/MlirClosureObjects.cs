using System.Text;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal sealed record ClosureObject(int? Self, Dictionary<int, Field> State, Field[] Layout,
        ClosureInitializer[] Initializers = null, int DelegateTarget = 0, bool ListReceiver = false,
        HashSet<int> CheckedStringCaptures = null, Dictionary<int, Node> Methods = null);
    internal sealed record ClosureInitializer(Field Field, bool IsSelector);
    internal sealed record ClosureMethodChoice(Field Selector, Node WhenTrue, Node WhenFalse);
    internal sealed record MixedArrayCaptureReaders(HashSet<int> Methods, HashSet<int> Visitors);
    internal readonly Dictionary<int, ClosureObject> ClosureObjects = [];
    internal readonly Dictionary<int, ClosureObject> ClosureMethods = [];
    internal readonly HashSet<int> ClosedClosureObjectMethods = [];
    internal readonly Dictionary<int, int> ExposedMixedArrayReads = [];
    internal readonly Dictionary<int, int> ClosureRecordSnapshots = [];
    internal readonly Dictionary<int, int> ExposedClosureRecordReads = [];
    internal readonly Dictionary<int, MixedArrayCaptureReaders> PendingMixedArrayCaptures = [];
    internal readonly Dictionary<int, int> SiblingClosureCalls = [];
    internal readonly Dictionary<int, ClosureMethodChoice> ConditionalClosureCalls = [];

    internal IEnumerable<RootCallSites> ClosedClosureCallSites(Compiler c, MlirCapturePlan captures,
        ILookup<int, int> names, int[] incoming)
    {
        var conditional = ConditionalClosureCalls.Values.SelectMany(choice =>
            new[] { choice.WhenTrue.symbol, choice.WhenFalse.symbol }).ToHashSet();
        var calls = Calls.Where(call => ClosureMethods.ContainsKey(call.Value) && !conditional.Contains(call.Value))
            .Concat(SiblingClosureCalls.Where(call => !conditional.Contains(call.Value)));
        return ClosedClassCallSites(c, captures, names, incoming, calls, _ => false);
    }

    internal void SelectClosureObjects(Compiler c, MlirCapturePlan captures)
    {
        Node N(int id) => get_node(id, c);
        int Parent(int id) => captures.Parents.at(id);
        bool IsName(int id, int symbol) => id != 0 && N(id) is { kind: NodeKind.Name } name && name.symbol == symbol;
        IEnumerable<int> List(int first)
        {
            for (int id = first; id != 0; id = N(id).next) yield return id;
        }
        var factories = captures.RootFunctions.Values.Select(fn =>
                (Factory: fn, DirectCalls: captures.ModuleFunctionAliasCalls.GetValueOrDefault(fn.symbol)))
            .Concat(captures.ModuleArrows.Values.Select(sites => (Factory: sites.Function, DirectCalls: sites.Calls)));
        var candidates = factories.Where(candidate =>
            {
                var fn = candidate.Factory;
                return fn.left != 0 && fn.right == 0 && fn.fourth == 0 && !fn.internal_continuation &&
                    !captures.Captured.Contains(fn.symbol) && !captures.WrittenFunctions.Contains(fn.symbol) &&
                    !RecordResults.ContainsKey(fn.symbol) && get_type(fn.type, c).kind == TypeKind.Shape &&
                    N(fn.left).kind == NodeKind.Block;
            })
            .Select(candidate => (candidate.Factory, candidate.DirectCalls,
                Statements: List(N(candidate.Factory.left).children).ToArray()))
            .Where(candidate => candidate.Statements.Length != 0 &&
                N(candidate.Statements[^1]) is { kind: NodeKind.Return, left: not 0 } exit &&
                (N(exit.left).kind == NodeKind.Object || candidate.Statements.Length >= 2 &&
                    N(candidate.Statements[^2]) is { kind: NodeKind.Variable, left: not 0, constant: true } binding &&
                    N(binding.left).kind == NodeKind.Object))
            .ToArray();
        if (candidates.Length == 0) return;

        var nodes = Enumerable.Range(1, c.node_store.count());
        var names = nodes.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var functionValues = nodes.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var declarations = captures.Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        var module = MlirCapturePlan.ModuleVariableDeclarations(c.statements, c).ToHashSet();
        var incoming = RecordIncomingEdges(c);
        int Owner(int id)
        {
            while (id != 0 && N(id).kind != NodeKind.Function) id = Parent(id);
            return id;
        }
        var returns = nodes.Where(id => N(id).kind == NodeKind.Return).ToLookup(Owner);
        var nestedFunctions = functionValues.SelectMany(group => group).ToLookup(Owner);
        int FunctionId(Node fn) => get_symbol(fn.symbol, c).function;
        bool Declaration(int id) => N(id) is { kind: NodeKind.Variable, left: not 0, right: 0, third: 0, fourth: 0 } n &&
            captures.Declarations.TryGetValue(id, out var binding) && !binding.IsVar && !binding.IsParameter &&
            declarations[n.symbol].Count() == 1;
        string ScalarStorage(int id)
        {
            var node = N(id);
            if (captures.StringDefaultParameters.Contains(node.symbol) || get_type(node.type, c).kind == TypeKind.String)
                return names[node.symbol].All(AcceptsOptionalString) ? "!tsnet.optional_string" : "!tsnet.string";
            return get_type(node.type, c).kind switch
            {
                TypeKind.Number => "!tsnet.number",
                TypeKind.Boolean => "!tsnet.optional_boolean",
                _ => null
            };
        }

        bool AcceptsOptionalString(int id)
        {
            var consumer = N(Parent(id));
            // Member access checks for an absent receiver. Builtin constructors
            // and ordinary assignments can consume an absent string directly.
            if (consumer is { kind: NodeKind.Property } && consumer.left == id) return true;
            if (consumer is { kind: NodeKind.Construct } && consumer.left != id)
                return N(consumer.left).kind == NodeKind.BuiltinNamespace;
            return consumer is { kind: NodeKind.Assign } && consumer.left == id &&
                is_text(get_token(consumer.token, c).text, "=", c);
        }

        Node DirectLengthReceiver(int id) => N(id) is
            { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } member &&
            is_text(member.name, "length", c) ? N(member.left) : default;

        bool PlainParameter(int id) => OrdinaryForwardingParameter(N(id) with { left = 0 });
        bool PushCall(int id, out Node call)
        {
            call = N(id);
            var member = N(call.left);
            return call is { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0 } &&
                incoming[id] == 1 && incoming[call.left] == 1 && member is
                    { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                is_text(member.name, "push", c);
        }

        int[] CapturedRowLiterals(Node binding, HashSet<int> methodIds)
        {
            if (!MlirCapturePlan.HasStringArrayElements(binding, c) ||
                captures.TypedArrayBindings.ContainsKey(binding.symbol) ||
                !MlirCapturePlan.IsStringRowLiteral(binding.left, c, incoming)) return null;

            var literals = new List<int> { binding.left };
            foreach (int read in names[binding.symbol])
            {
                if (incoming[read] != 1 || !methodIds.Contains(Owner(read))) return null;
                int parent = Parent(read);
                var use = N(parent);
                if (use.left == read && !binding.constant && MlirCapturePlan.PlainAssignment(use, c))
                {
                    if (!MlirCapturePlan.IsStringRowLiteral(use.right, c, incoming)) return null;
                    literals.Add(use.right);
                    continue;
                }
                if (use.left == read && use is { third: 0, fourth: 0, children: 0 })
                {
                    if (use.kind == NodeKind.Index && use.right != 0 && IsNumber(N(use.right)) && ReadOnlyUse(parent, c, captures.Parents)) continue;
                    if (use is { kind: NodeKind.Property, right: 0 } &&
                        (is_text(use.name, "length", c) && ReadOnlyUse(parent, c, captures.Parents) ||
                            PushCall(Parent(parent), out var push) && push.left == parent)) continue;
                }
                // The generic list paths cannot box a typed row. Emission therefore
                // requires a typed row list before accepting either of these uses.
                if (use.kind == NodeKind.Array && List(use.children).Contains(read) ||
                    PushCall(parent, out var outerPush) && List(outerPush.children).Contains(read)) continue;
                return null;
            }
            return literals.ToArray();

            bool IsNumber(Node node) => node.type != 0 && get_type(node.type, c).kind == TypeKind.Number;
        }

        bool PlainCall(int id, int target, Node function)
        {
            if (N(id) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call ||
                call.left != target || incoming[id] > 1) return false;
            int parameter = function.children;
            foreach (int arg in List(call.children))
            {
                if (parameter == 0 || N(arg).kind == NodeKind.Spread) return false;
                parameter = N(parameter).next;
            }
            return List(parameter).All(id => N(id).left != 0 || N(id).constant);
        }

        bool ConstructorFieldStore(int assignment, int value)
        {
            if (N(assignment) is not { kind: NodeKind.Assign, left: not 0, right: var source } store ||
                source != value || !MlirCapturePlan.PlainAssignment(store, c) || incoming[assignment] != 1 ||
                N(Parent(assignment)) is not { kind: NodeKind.Expression, left: var expression } ||
                expression != assignment) return false;
            int owner = Owner(assignment);
            if (owner == 0 || N(owner) is not { kind: NodeKind.Function, left: not 0, fourth: not 0 } constructor ||
                N(constructor.left) is not { kind: NodeKind.Block } body || Parent(Parent(assignment)) != constructor.left)
                return false;
            int thisSymbol = N(constructor.fourth).symbol;
            var field = N(store.left);
            if (field is not { kind: NodeKind.Property, name: not 0, left: not 0, right: 0, third: 0,
                    fourth: 0, children: 0 } ||
                N(field.left) is not { kind: NodeKind.ResolveThis, constant: false, left: not 0 } receiver ||
                !IsName(receiver.left, thisSymbol)) return false;
            bool isClassConstructor = nodes.Any(id => N(id) is { kind: NodeKind.ClassValue, right: not 0 } klass &&
                scalar_field_function(klass.right, c) == owner);
            if (!isClassConstructor) return false;
            var writes = nodes.Where(id => Owner(id) == owner && N(id) is { kind: NodeKind.Assign, left: not 0 } write &&
                N(write.left) is { kind: NodeKind.Property, name: var name, left: not 0 } target && name == field.name &&
                N(target.left) is { kind: NodeKind.ResolveThis, left: not 0 } self && IsName(self.left, thisSymbol));
            return writes.Count() == 1 && writes.Single() == assignment;
        }

        bool WithinFunction(int id, int function)
        {
            for (int current = id; current != 0; current = Parent(current))
                if (current == function) return true;
            return false;
        }

        bool UsesThisOrArguments(int function) => nodes.Any(id => WithinFunction(id, function) &&
            N(id).kind is NodeKind.ResolveThis or NodeKind.Arguments);

        foreach (var (factory, directCalls, statements) in candidates) Select(factory, directCalls, statements);

        void Select(Node factory, int[] directCalls, int[] statements)
        {
            int factoryId = FunctionId(factory);
            if (directCalls is { Length: 0 }) directCalls = null;
            if ((directCalls == null && functionValues.Contains(factory.symbol)) || declarations.Contains(factory.symbol))
                return;
            var exit = N(statements[^1]);
            int objectId = exit.left;
            int? self = null;
            int declarationCount = statements.Length - 1;
            if (N(objectId).kind != NodeKind.Object)
            {
                int objectBinding = statements[^2];
                var variable = N(objectBinding);
                if (!Declaration(objectBinding) || !variable.constant ||
                    N(exit.left) is not { kind: NodeKind.Name } returned || returned.symbol != variable.symbol ||
                    LocalInstances.ContainsKey(variable.symbol)) return;
                self = variable.symbol;
                objectId = variable.left;
                declarationCount--;
            }
            var literal = N(objectId);
            var prelude = statements.Take(declarationCount)
                .SelectMany(id => MlirCapturePlan.IsDeclaratorGroup(id, incoming, c) ? List(N(id).children) : [id]).ToArray();
            bool hasExecutablePrelude = prelude.Any(id => !Declaration(id));
            var stateDeclarations = prelude.Where(Declaration).ToArray();
            if (literal.right != 0 || literal.children == 0 || incoming[objectId] != 1 ||
                RecordLiterals.ContainsKey(objectId) || ClosureObjects.ContainsKey(objectId) ||
                hasExecutablePrelude && returns[factoryId].Any(id => id != statements[^1])) return;
            var parameters = List(factory.children).ToArray();
            if (!parameters.All(id => PlainParameter(id) && declarations[N(id).symbol].Count() == 1))
                return;

            var methods = new Dictionary<int, Node>();
            var exposedArrays = new Dictionary<int, int>();
            var snapshotProperties = new Dictionary<int, Field>();
            var choices = new Dictionary<int, ClosureMethodChoice>();
            var initializers = new List<ClosureInitializer>();
            var propertyNames = new HashSet<int>();
            var methodIds = new HashSet<int>();
            var localMethods = new Dictionary<int, Node>();
            var memberReferences = new HashSet<int>();
            var localFunctions = stateDeclarations.Where(id => N(N(id).left).kind == NodeKind.FunctionValue)
                .ToDictionary(id => N(id).symbol);
            foreach (int id in List(literal.children))
            {
                var property = N(id);
                if (property is not { kind: NodeKind.Property, name: not 0, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, constant: false } || is_text(property.name, "__proto__", c) ||
                    !propertyNames.Add(property.name)) return;
                int valueId = property.left;
                var value = N(valueId);
                if (value.kind == NodeKind.Name && incoming[valueId] == 1 &&
                    declarations[value.symbol].Count() == 1)
                {
                    int source = declarations[value.symbol].Single().Key;
                    if (stateDeclarations.Contains(source) && IsMixedCapture(source, N(source)))
                    {
                        if (exposedArrays.ContainsValue(value.symbol)) return;
                        exposedArrays.Add(property.name, value.symbol);
                        continue;
                    }
                }
                bool methodValue = IsMethodReference(value) ||
                    value.kind == NodeKind.Conditional && (IsMethodReference(N(value.right)) || IsMethodReference(N(value.third)));
                if (!methodValue && value.type != 0 && incoming[valueId] == 1)
                {
                    string storage = get_type(value.type, c).kind switch
                    {
                        TypeKind.Number => "!tsnet.number",
                        TypeKind.Boolean => "!tsnet.optional_boolean",
                        TypeKind.String => "!tsnet.optional_string",
                        _ => null
                    };
                    if (storage != null)
                    {
                        var field = new Field(property.name, valueId, storage);
                        snapshotProperties.Add(property.name, field);
                        initializers.Add(new(field, IsSelector: false));
                        continue;
                    }
                }
                if (!methodValue && value is { kind: NodeKind.Name } && declarations[value.symbol].Count() == 1)
                {
                    var (source, binding) = declarations[value.symbol].Single();
                    if (stateDeclarations.Contains(source) && binding.Storage.type != 0 &&
                        get_type(binding.Storage.type, c).kind is (TypeKind.Shape or TypeKind.Any) &&
                        incoming[valueId] == 1 && captures.BindingPrecedes(source, valueId, incoming, c) &&
                        !captures.IsStringNullFallback(binding.Source.left, c))
                    {
                        var field = new Field(property.name, valueId, "!tsnet.clr_record", RecordSnapshot: value.symbol);
                        snapshotProperties.Add(property.name, field);
                        initializers.Add(new(field, IsSelector: false));
                        continue;
                    }
                }
                Node method;
                if (value is { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 })
                {
                    if (incoming[valueId] != 1 || !MemberMethod(value.right, out method) ||
                        !MemberMethod(value.third, out var alternative) ||
                        method.type != alternative.type ||
                        get_type(method.type, c).kind is not (TypeKind.Number or TypeKind.String or TypeKind.Boolean) ||
                        !List(method.children).Select(parameter => N(parameter).type)
                            .SequenceEqual(List(alternative.children).Select(parameter => N(parameter).type))) return;
                    var selector = new Field(property.name, value.left, "i1");
                    if (!choices.TryAdd(property.name, new(selector, method, alternative))) return;
                    initializers.Add(new(selector, IsSelector: true));
                }
                else if (!MemberMethod(valueId, out method)) return;
                if (!methods.TryAdd(property.name, method)) return;
            }

            bool IsMethodReference(Node value) => value.kind == NodeKind.FunctionValue ||
                value.kind == NodeKind.Name && (localFunctions.ContainsKey(value.symbol) ||
                    captures.RootFunctions.ContainsKey(value.symbol) || captures.ModuleArrows.ContainsKey(value.symbol));

            bool MemberMethod(int valueId, out Node method)
            {
                var value = N(valueId);
                if (value.kind != NodeKind.Name)
                    return Function(valueId, named: false, out method) && methodIds.Add(FunctionId(method));
                method = default;
                if (incoming[valueId] != 1) return false;
                if (!localMethods.TryGetValue(value.symbol, out method))
                {
                    if (!LocalMethod(value.symbol, out method) || !methodIds.Add(FunctionId(method))) return false;
                    localMethods.Add(value.symbol, method);
                }
                return memberReferences.Add(valueId);
            }

            var siblingCalls = new Dictionary<int, int>();
            var localUsesByOwner = localFunctions.Keys.SelectMany(symbol => names[symbol]).ToLookup(Owner);
            var pendingMethods = new Queue<int>(methodIds);
            while (pendingMethods.TryDequeue(out int caller))
            {
                foreach (int read in localUsesByOwner[caller])
                {
                    var reference = N(read);
                    if (!localMethods.TryGetValue(reference.symbol, out var sibling))
                    {
                        if (!LocalMethod(reference.symbol, out sibling) ||
                            get_type(sibling.type, c).kind is not (TypeKind.Number or TypeKind.String or TypeKind.Boolean or TypeKind.Void) ||
                            !methodIds.Add(FunctionId(sibling))) return;
                        localMethods.Add(reference.symbol, sibling);
                        pendingMethods.Enqueue(FunctionId(sibling));
                    }
                    int call = Parent(read);
                    if (incoming[read] != 1 || !PlainCall(call, read, sibling) || !siblingCalls.TryAdd(call, sibling.symbol))
                        return;
                }
            }
            // The shared state is created when the factory constructs the record.
            // Earlier calls and uses of the function as a value require its original binding.
            foreach (int symbol in localMethods.Keys)
                foreach (int read in names[symbol])
                {
                    int parent = Parent(read);
                    if (!memberReferences.Contains(read) && (!siblingCalls.ContainsKey(parent) || N(parent).left != read))
                        return;
                }

            bool LocalMethod(int symbol, out Node method)
            {
                method = default;
                return localFunctions.TryGetValue(symbol, out int declaration) && incoming[declaration] == 1 &&
                    Parent(N(declaration).left) == declaration && !captures.ElidedLocalFunctionBindings.Contains(symbol) &&
                    Function(N(declaration).left, named: true, out method);
            }

            bool Function(int valueId, bool named, out Node method)
            {
                method = default;
                var value = N(valueId);
                if (value is not { kind: NodeKind.FunctionValue, left: not 0, right: 0, third: 0, fourth: 0,
                    children: 0, constant: false } || incoming[valueId] != 1 ||
                    functionValues[value.symbol].Count() != 1 || names.Contains(value.symbol) ||
                    FunctionId(value) != value.left || Parent(value.left) != valueId) return false;
                method = N(value.left);
                return method is { kind: NodeKind.Function, left: not 0, right: 0, fourth: 0, internal_continuation: false } &&
                    method.symbol == value.symbol && (!named || !method.constant) &&
                    (method.third == 0 || named && N(method.third).kind == NodeKind.Undefined &&
                        is_text(get_token(N(method.third).token, c).text, "function prototype", c)) &&
                    !Methods.Contains(method.symbol) && !ClosureMethods.ContainsKey(method.symbol) &&
                    !captures.LocalArrowFunctions.ContainsKey(method.symbol) && List(method.children).All(PlainParameter);
            }

            var selfReturns = new HashSet<int>();
            foreach (int read in self is int selfSymbol ? names[selfSymbol] : [])
            {
                if (read == exit.left) continue;
                int parent = Parent(read);
                int method = Owner(read);
                if (incoming[read] != 1 || parent == 0 || N(parent) is not { kind: NodeKind.Return } statement ||
                    statement.left != read || !methodIds.Contains(method)) return;
                selfReturns.Add(method);
            }
            foreach (int id in selfReturns)
            {
                // The final return is required so fallthrough cannot produce
                // undefined under a CLR record return signature.
                int body = N(id).left;
                var last = N(body).kind == NodeKind.Block ? N(List(N(body).children).LastOrDefault()) : N(body);
                int method = N(id).symbol;
                if (siblingCalls.ContainsValue(method) || choices.Values.Any(choice =>
                    choice.WhenTrue.symbol == method || choice.WhenFalse.symbol == method) ||
                    last.kind != NodeKind.Return || returns[id].Any(r =>
                    N(r).left == 0 || N(N(r).left) is not { kind: NodeKind.Name } name || name.symbol != self)) return;
            }
            var state = new Dictionary<int, Field>();
            var rowFields = new Dictionary<int, int[]>();
            var mixedFields = new Dictionary<int, int>();
            var sharedMixedCaptures = new Dictionary<int, MixedArrayCaptureReaders>();
            HashSet<int> checkedStrings = null;
            foreach (int id in parameters.Concat(stateDeclarations))
            {
                var binding = N(id);
                if (localMethods.ContainsKey(binding.symbol)) continue;
                var references = names[binding.symbol].Where(read => Owner(read) != factoryId).ToArray();
                if (references.Length == 0 || hasExecutablePrelude && !references.Any(read => methodIds.Contains(Owner(read))))
                    continue;
                string storage = ScalarStorage(id);
                if (storage == "!tsnet.optional_string" && captures.Declarations[id].IsParameter &&
                    CheckedStringParameter(binding.symbol))
                {
                    storage = "!tsnet.string";
                    (checkedStrings ??= []).Add(binding.symbol);
                }
                if (storage == null && CapturedRowLiterals(binding, methodIds) is {} literals)
                {
                    storage = MlirCapturePlan.StringArrayStorage;
                    rowFields.Add(binding.symbol, literals);
                }
                if (storage == null && IsMixedCapture(id, binding))
                {
                    storage = MlirCapturePlan.NumberStringArrayStorage;
                    mixedFields.Add(binding.symbol, binding.left);
                }
                var outsideMethods = references.Select(Owner).Where(reader => !methodIds.Contains(reader)).ToHashSet();
                if (outsideMethods.Count != 0)
                {
                    if (storage != MlirCapturePlan.NumberStringArrayStorage || !captures.Captured.Contains(binding.symbol) ||
                        !references.Any(read => methodIds.Contains(Owner(read))) ||
                        names[binding.symbol].Any(read => Owner(read) == factoryId &&
                            !captures.BindingPrecedes(id, read, incoming, c)) ||
                        outsideMethods.Any(reader =>
                        {
                            int creation = captures.InlineVisitorCreation(reader, factoryId, c, incoming);
                            return creation == 0 || !captures.BindingPrecedes(id, creation, incoming, c);
                        })) return;
                    sharedMixedCaptures.Add(binding.symbol,
                        new(references.Select(Owner).Where(methodIds.Contains).ToHashSet(), outsideMethods));
                }
                int publicName = exposedArrays.FirstOrDefault(property => property.Value == binding.symbol).Key;
                if (storage == null || references.Any(read => incoming[read] != 1) ||
                    binding.constant && references.Any(read => N(Parent(read)).left == read &&
                        N(Parent(read)).kind is NodeKind.Assign or NodeKind.Update)) return;
                int fieldName = publicName == 0 ? binding.name : publicName;
                state.Add(binding.symbol, new(fieldName, 0, storage));
            }
            if (hasExecutablePrelude && sharedMixedCaptures.Count == 0) return;
            if (exposedArrays.Values.Any(symbol => !mixedFields.ContainsKey(symbol))) return;
            if (state.Count == 0 && initializers.Count == 0) return;

            var uses = new Queue<int>(directCalls ?? []);
            if (directCalls == null)
                foreach (int name in names[factory.symbol])
                {
                    int call = Parent(name);
                    if (call == 0 || incoming[name] != 1 || !PlainCall(call, name, factory)) return;
                    uses.Enqueue(call);
                }
            if (uses.Count == 0) return;
            var aliases = new Dictionary<int, bool>();
            var calls = new Dictionary<int, int>();
            var conditionalCalls = new Dictionary<int, ClosureMethodChoice>();
            var values = new HashSet<int>();
            var comparisons = new HashSet<int>();
            var exposedReads = new Dictionary<int, Field>();
            bool storedInClassField = false;
            bool storedInConstructorField = false;
            while (uses.TryDequeue(out int use))
            {
                if (!values.Add(use)) return;
                int parent = Parent(use);
                var consumer = N(parent);
                if (incoming[use] != 1) return;
                if (consumer.kind == NodeKind.ClassField && consumer.right == use)
                {
                    storedInClassField = true;
                    continue;
                }
                if (consumer.kind == NodeKind.Assign && consumer.right == use && ConstructorFieldStore(parent, use))
                {
                    storedInClassField = true;
                    storedInConstructorField = true;
                    continue;
                }
                if (consumer.kind == NodeKind.Binary && (consumer.left == use || consumer.right == use) &&
                    (is_text(get_token(consumer.token, c).text, "===", c) || is_text(get_token(consumer.token, c).text, "!==", c)))
                {
                    comparisons.Add(parent);
                    continue;
                }
                if (consumer.left != use) return;
                if (consumer.kind == NodeKind.Expression)
                {
                    int owner = Parent(parent);
                    if (consumer.left == use && owner != 0 && N(owner) is { kind: NodeKind.ClassField } ownerField &&
                        ownerField.right == parent)
                    {
                        storedInClassField = true;
                        continue;
                    }
                    continue;
                }
                if (consumer.kind == NodeKind.Variable && Declaration(parent))
                {
                    int symbol = consumer.symbol;
                    var binding = captures.Declarations[parent];
                    bool moduleBinding = module.Contains(parent);
                    if ((moduleBinding ? !consumer.constant : binding.Scope == 0) ||
                        Instances.ContainsKey(symbol) || LocalInstances.ContainsKey(symbol) ||
                        !aliases.TryAdd(symbol, moduleBinding)) return;
                    foreach (int reference in names[symbol]) uses.Enqueue(reference);
                    continue;
                }
                if (consumer is not { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                    incoming[parent] != 1) return;
                Field field = exposedArrays.TryGetValue(consumer.name, out int array) ? state[array] :
                    snapshotProperties.GetValueOrDefault(consumer.name);
                if (field != null)
                {
                    if (Reads.ContainsKey(parent) || !ReadOnlyUse(parent, c, captures.Parents, stopAtOuterProperty: true) ||
                        !exposedReads.TryAdd(parent, field)) return;
                    continue;
                }
                if (!methods.TryGetValue(consumer.name, out var method)) return;
                int invocation = Parent(parent);
                if (invocation == 0 || !PlainCall(invocation, parent, method) || Calls.ContainsKey(invocation) ||
                    ConditionalClosureCalls.ContainsKey(invocation)) return;
                if (choices.TryGetValue(consumer.name, out var choice))
                {
                    if (!PlainCall(invocation, parent, choice.WhenFalse) || !conditionalCalls.TryAdd(invocation, choice)) return;
                }
                else if (!calls.TryAdd(invocation, method.symbol)) return;
                if (selfReturns.Contains(FunctionId(method))) uses.Enqueue(invocation);
            }
            bool callsMethods = calls.Count != 0 || conditionalCalls.Count != 0;
            if (!callsMethods && !storedInClassField && (exposedReads.Count == 0 ||
                    methodIds.Any(nestedFunctions.Contains)) ||
                comparisons.Any(id => !values.Contains(N(id).left) || !values.Contains(N(id).right)) ||
                storedInConstructorField && methods.Values.Any(method => UsesThisOrArguments(FunctionId(method)))) return;

            var live = storedInClassField ? new HashSet<int>(methodIds) : new HashSet<int>(calls.Values.Select(MethodId));
            foreach (var choice in conditionalCalls.Values)
            {
                live.Add(FunctionId(choice.WhenTrue));
                live.Add(FunctionId(choice.WhenFalse));
            }
            // Nested function bodies have their own emission plans.
            live.UnionWith(methodIds.Where(nestedFunctions.Contains));
            var edges = siblingCalls.ToLookup(entry => Owner(entry.Key), entry => MethodId(entry.Value));
            var reachable = new Queue<int>(live);
            while (reachable.TryDequeue(out int methodId))
                foreach (int sibling in edges[methodId])
                    if (live.Add(sibling)) reachable.Enqueue(sibling);
            var liveSiblingCalls = siblingCalls.Where(entry => live.Contains(Owner(entry.Key))).ToArray();
            var directCallsByMethod = calls.Concat(liveSiblingCalls).ToLookup(call => call.Value, call => call.Key);
            var conditionalMethods = conditionalCalls.Values.SelectMany(choice =>
                new[] { choice.WhenTrue.symbol, choice.WhenFalse.symbol }).ToHashSet();

            if (!hasExecutablePrelude) SelectDefinedNumberCaptures(live);

            var fieldNames = initializers.Select(initializer => initializer.Field.Name).Concat(exposedArrays.Keys).ToHashSet();
            int nextPrivateField = 0;
            foreach (int symbol in state.Keys.ToArray())
                if (!exposedArrays.ContainsValue(symbol))
                {
                    var capture = state[symbol];
                    state[symbol] = capture with { Name = ReserveCaptureField(capture.Name) };
                }
            var layout = state.Values.Concat(initializers.Select(initializer => initializer.Field))
                .Concat(methods.Values.Select(method => new Field(method.name, 0, null, MethodSymbol: method.symbol)))
                .ToArray();
            var closure = new ClosureObject(self, state, layout, initializers.Count == 0 ? null : initializers.ToArray(),
                CheckedStringCaptures: checkedStrings, Methods: methods);
            ClosureObjects.Add(objectId, closure);
            if (self is int bindingSymbol)
            {
                LocalInstances.Add(bindingSymbol, layout);
                captures.Captured.Remove(bindingSymbol);
            }
            RecordResults.Add(factory.symbol, layout);
            foreach (int methodId in methodIds)
            {
                var method = N(methodId);
                if (!live.Contains(methodId))
                {
                    ErasedFunctions.Add(method.symbol);
                    continue;
                }
                Methods.Add(method.symbol);
                ClosureMethods.Add(method.symbol, closure);
                ClosedClosureObjectMethods.Add(method.symbol);
                var directSites = directCallsByMethod[method.symbol];
                if (!conditionalMethods.Contains(method.symbol) && directCallsByMethod.Contains(method.symbol) &&
                    get_type(method.type, c).kind is TypeKind.Void or TypeKind.Any &&
                    MlirCapturePlan.HasOnlyBareReturns(method.left, c) &&
                    directSites.All(call => IsDiscardedExpression(call, c, captures, incoming)))
                    VoidFunctions.Add(method.symbol);
                captures.SelectStringDefaults(c, method,
                    directSites
                        .Concat(conditionalCalls.Where(call => call.Value.WhenTrue.symbol == method.symbol ||
                            call.Value.WhenFalse.symbol == method.symbol).Select(call => call.Key)).ToArray(), names);
                if (selfReturns.Contains(methodId)) RecordResults.Add(method.symbol, layout);
            }
            foreach (var (symbol, moduleBinding) in aliases)
                (moduleBinding ? Instances : LocalInstances).Add(symbol, layout);
            foreach (var (call, method) in calls) Calls.Add(call, method);
            foreach (var (call, method) in liveSiblingCalls) SiblingClosureCalls.Add(call, method);
            foreach (var (call, choice) in conditionalCalls) ConditionalClosureCalls.Add(call, choice);
            foreach (var (read, field) in exposedReads)
            {
                Reads.Add(read, field);
                if (exposedArrays.TryGetValue(field.Name, out int symbol)) ExposedMixedArrayReads.Add(read, symbol);
                if (field.RecordSnapshot != 0) ExposedClosureRecordReads.Add(read, field.RecordSnapshot);
            }
            foreach (var field in snapshotProperties.Values)
                if (field.RecordSnapshot != 0) ClosureRecordSnapshots.Add(field.Initializer, field.RecordSnapshot);
            foreach (var (symbol, literals) in rowFields)
            {
                captures.TypedArrayBindings.Add(symbol, MlirCapturePlan.StringArrayStorage);
                captures.StringArrayLiterals.UnionWith(literals);
            }
            foreach (var (symbol, literalId) in mixedFields)
            {
                captures.TypedArrayBindings.Add(symbol, MlirCapturePlan.NumberStringArrayStorage);
                captures.NumberStringArrayLiterals.Add(literalId);
            }
            foreach (var (symbol, readers) in sharedMixedCaptures) PendingMixedArrayCaptures.Add(symbol, readers);
            captures.ElidedLocalFunctionBindings.UnionWith(localMethods.Keys);
            RecordComparisons.UnionWith(comparisons);
            captures.Captured.ExceptWith(state.Keys.Where(symbol => !sharedMixedCaptures.ContainsKey(symbol)));
            // Keep the lexical slot until every capturing function has a typed way to receive this record.
            foreach (int symbol in aliases.Keys)
            {
                if (captures.Captured.Contains(symbol) && !aliases[symbol])
                    captures.LocalRecordCaptures.Add(symbol);
                else captures.Captured.Remove(symbol);
            }
            captures.Captured.ExceptWith(localMethods.Keys);

            int ReserveCaptureField(int name)
            {
                if (!fieldNames.Any(existing => same(existing, name, c)))
                {
                    fieldNames.Add(name);
                    return name;
                }
                // A public snapshot and a live capture can have the same source name.
                string privateName;
                do { privateName = $"$capture{nextPrivateField++}"; }
                while (fieldNames.Any(existing => is_text(existing, privateName, c)));
                byte[] bytes = Encoding.UTF8.GetBytes(privateName);
                int start = c.source.length();
                c.source.append(bytes);
                int field = source_text(start, bytes.Length, c);
                fieldNames.Add(field);
                return field;
            }

            bool CheckedStringParameter(int symbol)
            {
                if (hasExecutablePrelude || !names[symbol].All(read => incoming[read] == 1 &&
                    ReadOnlyUse(read, c, captures.Parents, stopAtOuterProperty: true))) return false;

                // A direct length initializer must have checked the receiver by
                // the time the returned object's captured fields are stored.
                return stateDeclarations.Any(id => DirectLengthReceiver(N(id).left) is { kind: NodeKind.Name } receiver &&
                    receiver.symbol == symbol);
            }

            int MethodId(int symbol) => get_symbol(symbol, c).function;

            void SelectDefinedNumberCaptures(HashSet<int> liveMethods)
            {
                var present = new HashSet<int>();
                foreach (int id in stateDeclarations)
                {
                    var binding = N(id);
                    if (state.GetValueOrDefault(binding.symbol)?.Storage != "!tsnet.number" ||
                        !DefinedNumber(binding.left, null) || names[binding.symbol].Any(read =>
                            incoming[read] != 1 || Owner(read) == factoryId && !captures.BindingPrecedes(id, read, incoming, c)))
                        continue;
                    present.Add(binding.symbol);
                }

                // Initialized fields may copy each other. Excluding an unsafe
                // source must also exclude any field that copies from it.
                while (present.RemoveWhere(symbol => names[symbol].Any(read => !PreservesNumber(read))) != 0) { }
                foreach (int symbol in present) state[symbol] = state[symbol] with { Storage = "f64" };

                bool PreservesNumber(int read)
                {
                    int reader = Owner(read);
                    if (methodIds.Contains(reader) && !liveMethods.Contains(reader)) return true;
                    if (ReadOnlyUse(read, c, captures.Parents, stopAtOuterProperty: true)) return true;
                    int parent = Parent(read);
                    var write = N(parent);
                    if (write.left != read || write.third != 0 || write.fourth != 0 || write.children != 0 ||
                        incoming[parent] != 1 || N(Parent(parent)).kind == NodeKind.Binding || !liveMethods.Contains(reader))
                        return false;
                    int op = get_token(write.token, c).text;
                    return write.kind switch
                    {
                        NodeKind.Update => is_text(op, "++", c) || is_text(op, "--", c),
                        NodeKind.Assign => (MlirCapturePlan.PlainAssignment(write, c) ||
                            NumericFieldAssignments.Any(assignment => is_text(op, assignment, c))) &&
                            DefinedNumber(write.right, present),
                        _ => false
                    };
                }

                bool DefinedNumber(int expression, HashSet<int> fields)
                {
                    int budget = 64;
                    return scalar_numeric_expression(expression, id =>
                        N(id) is { kind: NodeKind.Name } name && fields?.Contains(name.symbol) == true ||
                        DirectLengthReceiver(id) is { kind: NodeKind.Name } receiver &&
                        parameters.Any(parameter => N(parameter) is var p && p.symbol == receiver.symbol &&
                            p.type != 0 && get_type(p.type, c).kind == TypeKind.String), c, ref budget);
                }
            }

            bool IsMixedCapture(int id, Node binding) =>
                binding is { constant: true, left: not 0 } &&
                captures.Declarations.TryGetValue(id, out var declaration) && !declaration.IsParameter &&
                c.NumberStringArrayLiteralHints.Contains(id) && incoming[binding.left] == 1 &&
                !captures.TypedArrayBindings.ContainsKey(binding.symbol) &&
                !Lists.ContainsKey(binding.symbol) && !ListLiterals.ContainsKey(binding.left) &&
                !TupleLiterals.ContainsKey(binding.left) &&
                !captures.NumericArrayLiterals.Contains(binding.left) && !captures.StringArrayLiterals.Contains(binding.left) &&
                MlirCapturePlan.IsNumberStringArrayLiteral(binding.left, c) &&
                names[binding.symbol].All(read => ReadOnlyUse(read, c, captures.Parents, stopAtOuterProperty: true));
        }
    }
}
