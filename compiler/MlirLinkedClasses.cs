using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal readonly Dictionary<Field[], int> LinkedClassLayouts = [];
    internal readonly Dictionary<int, int> LinkedClassParameters = [];
    readonly HashSet<int> requiredLinkedClasses = [];
    readonly HashSet<int> requiredLinkedWrites = [];
    readonly HashSet<int> provedLinkedWriteValues = [];
    readonly HashSet<int> requiredLinkedReads = [];
    readonly HashSet<int> requiredLinkedConstructions = [];
    readonly Dictionary<int, int[]> requiredMethodArgumentSites = [];
    readonly HashSet<int> requiredClassDefaultReads = [];
    readonly HashSet<int> requiredExternalRecordStores = [];
    internal readonly record struct ExternalRecordTarget(int Class, int Name);
    internal readonly Dictionary<int, ExternalRecordTarget> ProposedRegexRecordStores = [];
    internal ILookup<ExternalRecordTarget, int> ProposedRegexRecordReads;
    internal readonly Dictionary<int, Field[]> RegexRecordStores = [];
    internal readonly Dictionary<int, int> RegexRecordRootStores = [];

    internal static string LinkedClassStorage(int symbol) => $"!tsnet.clr_class<\"class{symbol}\">";

    sealed record LinkedField(int Target, Field Field);
    sealed record ClassDefault(int Source, int Target, int Method, int Position, bool MayBeMissing);
    sealed record LinkedOption(int Record, int Member, int Field, int Store, int Test, int Copy, int CopyRead,
        int Construction, int Target);

    sealed class LinkedClassPlan
    {
        internal readonly HashSet<int> Classes = [];
        internal readonly Dictionary<(int Class, int Name), LinkedField> Fields = [];
        internal readonly Dictionary<int, LinkedField> Writes = [];
        internal readonly Dictionary<int, LinkedField> Reads = [];
        internal readonly Dictionary<int, ClassDefault> Defaults = [];
        internal readonly Dictionary<(int Owner, int Record, int Member), LinkedOption> Options = [];
        internal readonly Dictionary<int, int> OptionConstructions = [];
        internal readonly Dictionary<(int Owner, int Field), int> OptionDefaults = [];
        internal readonly Dictionary<int, Dictionary<int, int>> DefaultClassMembers = [];
        internal readonly HashSet<int> SharedOptionClasses = [];
        internal readonly Dictionary<int, int> PayloadCopies = [];
        internal readonly Dictionary<(int Class, int Name), Field> ExternalRecordFields = [];
        internal readonly HashSet<int> ExternalRecordStores = [];
        internal readonly HashSet<int> ExternalConstructorRecordStores = [];
        internal readonly Dictionary<int, ExternalRecordTarget> ExternalRecordCandidates = [];
        internal ILookup<ExternalRecordTarget, int> ExternalRecordCandidateReads;
        internal readonly HashSet<(int Class, int Name)> AdoptedRegexFields = [];
        internal RootCallSites[] MethodSites = [];
    }

    static LinkedClassPlan FindClassUses(Compiler c, MlirCapturePlan captures,
        Dictionary<int, ClassDefinition> classes, Func<int, int> soleFunction, ILookup<int, int> names, int[] incoming,
        List<MlirFunctionVariants.ClassMethodVariant> variants, Func<int, int> constantInitializer,
        Dictionary<int, int> parameterClassTargets, bool proposeRegexStores)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var plan = new LinkedClassPlan();
        if (classes.Count == 0) return plan;
        var declaredFields = new Dictionary<(int Class, int Name), Node>();
        var initializers = new Dictionary<(int Class, int Name), int>();
        var initializerStores = new Dictionary<(int Class, int Name), List<int>>();
        var receivers = new Dictionary<int, int>();
        // Private methods can use links already found by the class scan.
        var privateReceivers = new Dictionary<int, int>();
        var instanceMethods = new Dictionary<(int Class, int Name), int>();
        var methodMembers = new Dictionary<int, (int Class, int Property)>();
        foreach (var (symbol, definition) in classes)
        {
            var fields = N(N(definition.Fields).left);
            foreach (int id in CallbackNodes(c, fields.children))
            {
                var field = N(id);
                if (field is not { kind: NodeKind.ClassField, name: not 0, third: 0, fourth: 0 } ||
                    !declaredFields.TryAdd((symbol, field.name), field)) continue;
                var init = N(field.right);
                if (init.kind == NodeKind.Construct && N(init.left) is { kind: NodeKind.Name } cls &&
                    cls.symbol != symbol && classes.ContainsKey(cls.symbol))
                    initializers.Add((symbol, field.name), cls.symbol);
            }
            RegisterReceiver(soleFunction(definition.Class.right), receivers);
            foreach (int id in CallbackNodes(c, definition.Class.children))
            {
                var method = N(id);
                if (method is not { kind: NodeKind.Property, name: not 0, left: not 0,
                    third: 0, children: 0, constant: false }) continue;
                bool privateMethod = method.fourth != 0;
                if (privateMethod)
                {
                    var brand = N(method.right);
                    var mode = N(method.fourth);
                    if (!definition.Brands.Contains(method.symbol) || brand.kind != NodeKind.Name || brand.symbol != method.symbol ||
                        mode is not { left: 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                        !is_text(get_token(mode.token, c).text, "1", c)) continue;
                }
                else if (method.right != 0) continue;
                int function = soleFunction(method.left);
                if (function == 0) continue;
                if (!privateMethod && instanceMethods.TryAdd((symbol, method.name), function))
                    methodMembers.TryAdd(function, (definition.Binding.left, id));
                RegisterReceiver(function, privateMethod ? privateReceivers : receivers);
            }

            void RegisterReceiver(int id, Dictionary<int, int> targets)
            {
                var function = N(id);
                if (function.fourth != 0 && function.fourth == function.children)
                    targets.TryAdd(N(function.fourth).symbol, symbol);
            }
        }
        int Owner(int id)
        {
            var node = N(id);
            if (node is not { kind: NodeKind.ResolveThis, constant: false, left: not 0 }) return 0;
            var name = N(node.left);
            return name.kind == NodeKind.Name ? name.symbol : 0;
        }

        bool FieldRead(Node node) => node is
            { kind: NodeKind.Property, name: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0 };

        // A class field can forward a nested record from its constructor input
        // into another linked class. Derive the projected layout only from all
        // concrete producers; SelectClass and the payload-copy audit still
        // prove the source read and destination write before publishing it.
        Field[] ClosedConstructorFieldProjection(int owner, int fieldName, int memberName)
        {
            if (!classes.TryGetValue(owner, out var definition) ||
                !declaredFields.ContainsKey((owner, fieldName))) return null;
            int constructor = soleFunction(definition.Class.right);
            if (constructor == 0 || N(constructor) is not { kind: NodeKind.Function, fourth: not 0, left: not 0 } function ||
                N(function.left) is not { kind: NodeKind.Block, children: not 0 } body) return null;
            int receiver = N(function.fourth).symbol;
            var stores = CallbackNodes(c, body.children).Where(statement =>
            {
                var expression = N(statement);
                var assignment = N(expression.left);
                return expression.kind == NodeKind.Expression && expression.left != 0 &&
                    MlirCapturePlan.PlainAssignment(assignment, c) &&
                    N(assignment.left) is { kind: NodeKind.Property, name: var name, left: not 0,
                        right: 0, third: 0, fourth: 0, children: 0 } target && name == fieldName &&
                    N(target.left) is { kind: NodeKind.ResolveThis, constant: false, left: not 0 } self &&
                    N(self.left).symbol == receiver;
            }).Select(statement => N(N(statement).left)).ToArray();
            if (stores.Length != 1) return null;
            var source = N(stores[0].right);
            int parameter = 0;
            int fallback = 0;
            if (source.kind == NodeKind.Name) parameter = source.symbol;
            else if (source is { kind: NodeKind.Binary, left: not 0, right: not 0 } choice &&
                is_text(get_token(choice.token, c).text, "||", c) && N(choice.left) is { kind: NodeKind.Name } name)
            {
                parameter = name.symbol;
                fallback = choice.right;
            }
            else return Project(stores[0].right, memberName);

            int firstParameter = N(function.fourth).next;
            var parameters = CallbackNodes(c, firstParameter).ToArray();
            int position = Array.FindIndex(parameters, id => N(id).symbol == parameter);
            if (position < 0 || captures.Captured.Contains(parameter)) return null;
            var sites = new List<int>();
            foreach (int reference in names[owner])
            {
                int site = captures.Parents.at(reference);
                if (site == 0 || N(site) is not { kind: NodeKind.Construct, left: var callee } || callee != reference)
                    return null;
                sites.Add(site);
            }
            if (sites.Count == 0) return null;
            var producers = new List<Field[]>();
            foreach (int site in sites)
            {
                var arguments = CallbackNodes(c, N(site).children).ToArray();
                bool mayUseFallback = fallback != 0;
                if (position < arguments.Length && N(arguments[position]).kind != NodeKind.Undefined)
                {
                    var projected = Project(arguments[position], memberName);
                    if (projected == null) return null;
                    producers.Add(projected);
                }
                else if (!mayUseFallback) return null;
            }
            if (fallback != 0)
            {
                var projected = Project(fallback, memberName);
                if (projected == null) return null;
                producers.Add(projected);
            }
            if (producers.Count == 0) return null;
            if (memberName != 0)
            {
                var result = producers[0];
                return producers.All(projected => SameClosedRecordLayout(result, projected)) ? result : null;
            }
            return MergeClosedRecordProducers(owner, fieldName, producers);

            Field[] Project(int sourceId, int member)
            {
                var value = N(sourceId);
                if (value.kind == NodeKind.Name)
                {
                    int initializer = constantInitializer(value.symbol);
                    return initializer == 0 ? null : Project(initializer, member);
                }
                if (value.kind == NodeKind.Conditional)
                {
                    var left = Project(value.right, member);
                    var right = Project(value.third, member);
                    return left != null && right != null && SameClosedRecordLayout(left, right) ? left : null;
                }
                if (value.kind != NodeKind.Object) return null;
                if (member == 0)
                    return DescribeClosedRecord(sourceId, 16, c, constantInitializer,
                        leafStorage: syntax => PayloadRegExpStorage(syntax, c, captures)) ??
                        (value.children == 0 ? [] : null);
                int matching = 0;
                foreach (int child in CallbackNodes(c, value.children))
                    if (N(child) is { kind: NodeKind.Property, name: var name, left: not 0, right: 0,
                        third: 0, fourth: 0, children: 0 } && name == member)
                    {
                        if (matching != 0) return null;
                        matching = N(child).left;
                    }
                return matching == 0 ? null : DescribeClosedRecord(matching, 16, c, constantInitializer,
                    leafStorage: syntax => PayloadRegExpStorage(syntax, c, captures));
            }

            Field[] MergeClosedRecordProducers(int classOwner, int classField, List<Field[]> inputs)
            {
                if (!declaredFields.ContainsKey((classOwner, classField))) return null;
                int instanceType = N(classes[classOwner].Class.fourth).type;
                if (instanceType == 0) return null;
                int declaredMember = CompilerFunctions.field(instanceType, classField, c);
                if (declaredMember == 0 || get_type(get_field(declaredMember, c).type, c) is not
                    { kind: TypeKind.Shape } shape) return null;

                var merged = new Dictionary<int, Field>();
                var present = new Dictionary<int, int>();
                foreach (var input in inputs)
                {
                    var seen = new HashSet<int>();
                    foreach (var field in input)
                    {
                        if (!seen.Add(field.Name)) return null;
                        if (merged.TryGetValue(field.Name, out var previous))
                        {
                            if (!SameField(previous, field)) return null;
                            merged[field.Name] = previous with
                            {
                                Initializer = 0,
                                Optional = previous.Optional || field.Optional
                            };
                        }
                        else merged.Add(field.Name, field with { Initializer = 0 });
                        present[field.Name] = present.GetValueOrDefault(field.Name) + 1;
                    }
                }

                int producerCount = inputs.Count;
                foreach (var (name, field) in merged.ToArray())
                    if (present[name] != producerCount)
                    {
                        int member = CompilerFunctions.field(get_field(declaredMember, c).type, name, c);
                        if (member == 0 || !get_field(member, c).optional) return null;
                        merged[name] = field with { Optional = true };
                    }

                // Class-valued options are discovered by the same closed
                // constructor proof. They may be assigned after the source
                // record is created, so include their slots in its layout.
                foreach (var option in plan.Options.Where(option => option.Key.Owner == classOwner &&
                    option.Key.Record == classField).Select(option => option.Value))
                {
                    if (merged.TryGetValue(option.Member, out var existing) && existing.Storage != null &&
                        existing.Storage != LinkedClassStorage(option.Target) &&
                        existing.Storage != "!tsnet.null" && existing.Storage != "!tsnet.value") return null;
                    merged[option.Member] = new(option.Member, 0, LinkedClassStorage(option.Target), Optional: true);
                }

                // Include optional scalar members from the declared shape even
                // when no constructor producer spells them out.
                for (int id = shape.fields; id != 0; id = get_field(id, c).next)
                {
                    var member = get_field(id, c);
                    if (!member.optional || merged.ContainsKey(member.name) ||
                        plan.Options.Keys.Any(option => option.Owner == classOwner && option.Record == classField &&
                            option.Member == member.name)) continue;
                    string storage = MlirCapturePlan.OwnedArrayStorage(member.arrayFamily) ??
                        get_type(member.type, c).kind switch
                        {
                            TypeKind.Number => "!tsnet.number",
                            TypeKind.Boolean => "!tsnet.optional_boolean",
                            TypeKind.String => "!tsnet.optional_string",
                            _ => null
                        };
                    if (storage == null) continue;
                    merged.Add(member.name, new(member.name, 0, storage, Optional: true));
                }
                return merged.Count == 0 ? null : merged.Values.ToArray();
            }
        }

        var ordinaryAssignments = classes.Count == 0 ? [] : Enumerable.Range(1, incoming.Length - 1)
            .Where(id => incoming[id] == 1 && MlirCapturePlan.PlainAssignment(N(id), c)).ToArray();
        var assignments = classes.Count < 2 ? [] : ordinaryAssignments;
        var constructedBindings = new Dictionary<int, int>();
        foreach (var group in captures.Declarations.Values.ToLookup(binding => binding.Storage.symbol))
        {
            if (group.Count() != 1) continue;
            var binding = group.Single();
            if (binding.IsParameter || binding.IsVar || binding.Source is not
                { kind: NodeKind.Variable, constant: true, left: not 0 }) continue;
            int target = ConstructedClass(N(binding.Source.left));
            if (target != 0) constructedBindings.Add(group.Key, target);
        }
        var parameterInstanceClasses = new Dictionary<int, int>();
        foreach (var (classSymbol, definition) in classes)
        {
            int constructor = soleFunction(definition.Class.right);
            var function = N(constructor);
            if (function.kind != NodeKind.Function) continue;
            int firstParameter = function.fourth == 0 ? function.children : N(function.fourth).next;
            var parameters = CallbackNodes(c, firstParameter).ToArray();
            var constructorSites = names[classSymbol].Select(reference =>
            {
                int site = captures.Parents.at(reference);
                return site != 0 && N(site) is { kind: NodeKind.Construct, left: var target } && target == reference
                    ? site : 0;
            }).ToArray();
            if (constructorSites.Length == 0 || constructorSites.Any(site => site == 0)) continue;

            for (int position = 0; position < parameters.Length; position++)
            {
                var parameter = N(parameters[position]);
                if (!OrdinaryForwardingParameter(parameter) || parameter.type == 0)
                    continue;
                Type declared = get_type(parameter.type, c);
                int genericField = 0;
                if (declared is not { kind: TypeKind.Shape, name: not 0 })
                {
                    // A generic constructor parameter is lowered to Any, but
                    // one closed class instantiation can still prove its
                    // storage. Keep this narrower than ordinary class
                    // parameters: the parameter must be copied exactly once
                    // into one field on this receiver, without capture or
                    // reassignment.
                    if (declared.kind != TypeKind.Any || names[parameter.symbol].Count() != 1 ||
                        captures.Captured.Contains(parameter.symbol))
                        continue;
                    int reference = names[parameter.symbol].Single();
                    int useId = captures.Parents.at(reference);
                    if (useId == 0 || N(useId) is not { kind: NodeKind.Assign, left: not 0, right: var source } copy ||
                        source != reference || !MlirCapturePlan.PlainAssignment(copy, c) ||
                        N(copy.left) is not { kind: NodeKind.Property, name: not 0, left: not 0,
                            right: 0, third: 0, fourth: 0, children: 0 } destination ||
                        Owner(destination.left) != N(function.fourth).symbol ||
                        CallbackOwner(useId, c, captures) != constructor ||
                        !declaredFields.ContainsKey((classSymbol, destination.name)))
                        continue;
                    genericField = destination.name;
                }
                int targetClass = 0;
                bool valid = true;
                foreach (int site in constructorSites)
                {
                    var arguments = CallbackNodes(c, N(site).children).ToArray();
                    if (position >= arguments.Length || N(arguments[position]).kind == NodeKind.Spread)
                    {
                        valid = false;
                        break;
                    }
                    int argument = arguments[position];
                    int actualClass = N(argument).kind == NodeKind.Name
                        ? constructedBindings.GetValueOrDefault(N(argument).symbol)
                        : ConstructedClass(N(argument));
                    if (genericField != 0 && N(argument).kind != NodeKind.Construct)
                        actualClass = 0;
                    int expectedFamily = declared.kind == TypeKind.Shape ? declared.name : 0;
                    if (genericField != 0)
                    {
                        if (N(site).type == 0)
                        {
                            valid = false;
                            break;
                        }
                        int instanceField = CompilerFunctions.field(N(site).type, genericField, c);
                        if (instanceField == 0 || get_field(instanceField, c).type == 0 ||
                            get_type(get_field(instanceField, c).type, c) is not
                                { kind: TypeKind.Shape, name: not 0 } instantiated)
                        {
                            valid = false;
                            break;
                        }
                        expectedFamily = instantiated.name;
                    }
                    if (actualClass == 0 || N(argument).type == 0 ||
                        get_type(N(argument).type, c) is not { kind: TypeKind.Shape, name: var actualFamily } ||
                        actualFamily != expectedFamily || targetClass != 0 && targetClass != actualClass)
                    {
                        valid = false;
                        break;
                    }
                    if (genericField != 0 && (!classes.TryGetValue(actualClass, out ClassDefinition actualDefinition) ||
                        N(actualDefinition.Class.fourth).type == 0 ||
                        get_type(N(actualDefinition.Class.fourth).type, c) is not
                            { kind: TypeKind.Shape, name: var targetFamily } || targetFamily != expectedFamily))
                    {
                        valid = false;
                        break;
                    }
                    targetClass = actualClass;
                }
                if (valid && targetClass != 0)
                {
                    parameterInstanceClasses.TryAdd(parameter.symbol, targetClass);
                    parameterClassTargets.TryAdd(parameter.symbol, targetClass);
                }
            }
        }
        HashSet<int> moduleDefaults = null;
        bool IsModuleDefault(int symbol) => (moduleDefaults ??= captures.Declarations.Values
            .Where(binding => binding.Scope == 0 && !binding.IsParameter && !binding.IsVar &&
                binding.Source is { kind: NodeKind.Variable, left: not 0 })
            .GroupBy(binding => binding.Storage.symbol).Where(group => group.Count() == 1)
            .Select(group => group.Key).ToHashSet()).Contains(symbol);
        var ambiguousDefaults = new HashSet<(int, int)>();
        foreach (int id in assignments)
        {
            var assignment = N(id);
            var field = N(assignment.left);
            var choice = N(assignment.right);
            if (!FieldRead(field) || !receivers.TryGetValue(Owner(field.left), out int owner) ||
                !declaredFields.ContainsKey((owner, field.name)) ||
                CallbackOwner(id, c, captures) != soleFunction(classes[owner].Class.right) ||
                choice is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                !is_text(get_token(choice.token, c).text, "||", c) ||
                N(choice.left).kind != NodeKind.Name || N(choice.right) is not { kind: NodeKind.Name } fallback ||
                !IsModuleDefault(fallback.symbol)) continue;
            if (!plan.OptionDefaults.TryAdd((owner, field.name), fallback.symbol))
                ambiguousDefaults.Add((owner, field.name));
        }
        foreach (var field in ambiguousDefaults) plan.OptionDefaults.Remove(field);
        foreach (int id in assignments)
        {
            var store = N(id);
            var member = N(store.left);
            var record = N(member.left);
            int receiver = Owner(record.left);
            if (!FieldRead(member) || !FieldRead(record) || InheritedObjectProperty(member.name, c) ||
                !receivers.TryGetValue(receiver, out int owner) ||
                !declaredFields.TryGetValue((owner, record.name), out var field) ||
                !MlirCapturePlan.IsExplicitUndefined(field.right, c)) continue;
            var choice = N(store.right);
            if (incoming[store.left] != 1 || incoming[member.left] != 1 || incoming[store.right] != 1 ||
                choice is not { kind: NodeKind.Binary, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } ||
                !is_text(get_token(choice.token, c).text, "||", c) || !SameOption(choice.left))
                continue;
            int target = ConstructedClass(N(choice.right));
            if (target == 0 || target == owner || incoming[choice.right] != 1) continue;
            int statement = captures.Parents.at(id);
            var first = N(statement);
            var second = N(first.next);
            int constructor = soleFunction(classes[owner].Class.right);
            if (constructor == 0 || CallbackOwner(id, c, captures) != constructor ||
                first.kind != NodeKind.Expression || first.left != id ||
                second is not { kind: NodeKind.Expression, left: not 0 } ||
                captures.Parents.at(statement) != captures.Parents.at(first.next)) continue;
            var copy = N(second.left);
            var destination = N(copy.left);
            if (incoming[second.left] != 1 || !MlirCapturePlan.PlainAssignment(copy, c) ||
                !SameOption(copy.right) || !FieldRead(destination) || Owner(destination.left) != receiver ||
                destination.name == record.name ||
                !declaredFields.TryGetValue((owner, destination.name), out var copyField) ||
                !MlirCapturePlan.IsExplicitUndefined(copyField.right, c)) continue;
            if (!AddField(owner, destination.name, target)) return new();
            var option = new LinkedOption(record.name, member.name, destination.name, id, choice.left, second.left,
                copy.right, choice.right, target);
            var link = plan.Fields[(owner, destination.name)];
            if (!plan.Options.TryAdd((owner, record.name, member.name), option) ||
                !plan.OptionConstructions.TryAdd(choice.right, target) || !plan.Writes.TryAdd(second.left, link) ||
                !plan.Reads.TryAdd(copy.right, link)) return new();
            if (initializers.TryGetValue((owner, destination.name), out int previous) && previous != target) return new();
            initializers.TryAdd((owner, destination.name), target);
            plan.Classes.Add(owner);
            plan.Classes.Add(target);

            bool SameOption(int syntax)
            {
                var access = N(syntax);
                var basis = N(access.left);
                return incoming[syntax] == 1 && FieldRead(access) && access.name == member.name &&
                    incoming[access.left] == 1 && FieldRead(basis) && basis.name == record.name &&
                    Owner(basis.left) == receiver;
            }
        }
        // Agree on nominal slots before selecting any class that can read the
        // same defaults object. The binding identifies the object, not its factory.
        foreach (var ((owner, record, member), option) in plan.Options)
        {
            if (!plan.OptionDefaults.TryGetValue((owner, record), out int fallback)) continue;
            if (!plan.DefaultClassMembers.TryGetValue(fallback, out var members))
                plan.DefaultClassMembers.Add(fallback, members = []);
            if (!members.TryAdd(member, option.Target) && members[member] != option.Target) return new();
        }
        foreach (var group in plan.OptionDefaults.ToLookup(entry => entry.Value, entry => entry.Key))
            if (plan.DefaultClassMembers.ContainsKey(group.Key) && group.Skip(1).Any())
                foreach (var (owner, _) in group) plan.SharedOptionClasses.Add(owner);

        foreach (int id in assignments)
        {
            var assignment = N(id);
            var destination = N(assignment.left);
            int target = KnownInstanceClass(assignment.right);
            if (!FieldRead(destination) || target == 0 || !classes.ContainsKey(target) ||
                !receivers.TryGetValue(Owner(destination.left), out int owner) || owner == target ||
                !declaredFields.TryGetValue((owner, destination.name), out var field) ||
                field.right != 0 && !MlirCapturePlan.IsExplicitUndefined(field.right, c)) continue;
            if (initializers.TryGetValue((owner, destination.name), out int previous) && previous != target)
                return new();
            initializers.TryAdd((owner, destination.name), target);
            if (!initializerStores.TryGetValue((owner, destination.name), out var stores))
                initializerStores.Add((owner, destination.name), stores = []);
            stores.Add(id);
        }
        // A declared class field initialized with a known class instance can
        // use a CLR reference field. SelectClass still checks every read,
        // write, construction and escape before the linked layout is emitted.
        foreach (var ((owner, name), target) in initializers)
        {
            if (owner == target || !classes.ContainsKey(target) ||
                !declaredFields.TryGetValue((owner, name), out var declaration))
                continue;
            var initial = N(declaration.right);
            if (initial.kind == NodeKind.Construct)
            {
                if (N(initial.left) is not { kind: NodeKind.Name, symbol: var constructed } || constructed != target) continue;
            }
            else if (declaration.right != 0 &&
                !MlirCapturePlan.IsExplicitUndefined(declaration.right, c)) continue;
            if (!AddField(owner, name, target)) return new();
            plan.Classes.Add(owner);
            plan.Classes.Add(target);
            if (initializerStores.TryGetValue((owner, name), out var stores))
                foreach (int store in stores) plan.Writes.TryAdd(store, plan.Fields[(owner, name)]);
        }
        // An allocation and an observed assignment of the exact owning receiver
        // propose the two field types. SelectClass still checks every use.
        foreach (int id in assignments)
        {
            var assignment = N(id);
            var backlink = N(assignment.left);
            var child = N(backlink.left);
            if (!FieldRead(backlink) || !FieldRead(child)) continue;
            int receiver = Owner(child.left);
            if (receiver == 0 || Owner(assignment.right) != receiver ||
                !receivers.TryGetValue(receiver, out int owner) ||
                !initializers.TryGetValue((owner, child.name), out int target) ||
                !declaredFields.TryGetValue((target, backlink.name), out var backField) ||
                !MlirCapturePlan.IsExplicitUndefined(backField.right, c)) continue;
            if (!AddField(owner, child.name, target) || !AddField(target, backlink.name, owner)) return new();
            plan.Classes.Add(owner);
            plan.Classes.Add(target);
            plan.Writes.Add(id, plan.Fields[(target, backlink.name)]);
        }
        foreach (int id in plan.DefaultClassMembers.Count == 0 ? Array.Empty<int>() : assignments)
        {
            var assignment = N(id);
            var destination = N(assignment.left);
            var child = N(destination.left);
            var source = N(assignment.right);
            var statement = N(captures.Parents.at(id));
            int receiver = Owner(source.left);
            if (statement.kind != NodeKind.Expression || statement.left != id ||
                !FieldRead(source) || !FieldRead(destination) || !FieldRead(child) ||
                incoming[assignment.left] != 1 || incoming[assignment.right] != 1 || incoming[destination.left] != 1 ||
                receiver == 0 || Owner(child.left) != receiver ||
                !receivers.TryGetValue(receiver, out int owner) ||
                CallbackOwner(id, c, captures) != soleFunction(classes[owner].Class.right) ||
                !initializers.TryGetValue((owner, child.name), out int target) ||
                !plan.OptionDefaults.TryGetValue((owner, source.name), out int fallback) ||
                plan.OptionDefaults.GetValueOrDefault((target, destination.name)) != fallback ||
                !plan.DefaultClassMembers.ContainsKey(fallback)) continue;
            if (!AddField(owner, child.name, target)) return new();
            plan.Classes.Add(owner);
            plan.Classes.Add(target);
            plan.PayloadCopies.Add(id, assignment.right);
        }
        foreach (int id in ordinaryAssignments)
        {
            var assignment = N(id);
            var destination = N(assignment.left);
            var child = N(destination.left);
            if (!FieldRead(destination) || incoming[assignment.left] != 1 ||
                incoming[destination.left] != 1 || incoming[assignment.right] != 1) continue;
            int owner = 0;
            int target = 0;
            if (child.kind == NodeKind.Name)
            {
                target = constructedBindings.GetValueOrDefault(child.symbol);
                if (target == 0 || !IsDiscardedExpression(id, c, captures, incoming)) continue;
            }
            else if (FieldRead(child))
            {
                bool constructorField = receivers.TryGetValue(Owner(child.left), out owner) &&
                    CallbackOwner(id, c, captures) == soleFunction(classes[owner].Class.right) &&
                    initializers.TryGetValue((owner, child.name), out target);
                if (!constructorField)
                {
                    target = LinkedInstanceClass(destination.left);
                    owner = 0;
                    if (target == 0 || !IsDiscardedExpression(id, c, captures, incoming)) continue;
                }
            }
            else continue;
            if (!declaredFields.TryGetValue((target, destination.name), out var field) ||
                field.right != 0 && !MlirCapturePlan.IsExplicitUndefined(field.right, c) ||
                InheritedObjectProperty(destination.name, c)) continue;
            int assignedClass = ConstructedClass(N(assignment.right));
            if (owner != 0 && assignedClass != 0)
            {
                // A constructor can initialize a field on a child class held
                // by one of its own proven class fields. Keep this restricted
                // to the known child and a concrete class construction; the
                // later class audit still checks every use and write.
                if (!AddField(target, destination.name, assignedClass)) return new();
                plan.Classes.Add(owner);
                plan.Classes.Add(target);
                plan.Classes.Add(assignedClass);
                if (!plan.Writes.TryAdd(id, plan.Fields[(target, destination.name)])) return new();
                continue;
            }
            if (plan.Fields.ContainsKey((target, destination.name))) continue;
            if (proposeRegexStores)
            {
                plan.ExternalRecordCandidates.Add(id, new(target, destination.name));
                continue;
            }
            bool adopted = captures.PlainClasses.RegexRecordStores.TryGetValue(id, out var layout) &&
                captures.PlainClasses.RegexRecordRootStores.ContainsValue(id);
            bool constructorRecordParameter = false;
            layout ??= DescribeClosedRecord(assignment.right, 16, c, constantInitializer,
                leafStorage: syntax => PayloadRegExpStorage(syntax, c, captures));
            if (layout == null && N(assignment.right) is { kind: NodeKind.Property, left: not 0, name: not 0 } source &&
                N(source.left) is { kind: NodeKind.Property, left: not 0, name: not 0 } record &&
                receivers.TryGetValue(Owner(record.left), out int sourceOwner) &&
                (layout = ClosedConstructorFieldProjection(sourceOwner, record.name, source.name)) != null)
            {
                if (!plan.PayloadCopies.TryAdd(id, assignment.right)) return new();
                plan.Classes.Add(sourceOwner);
            }
            if (layout == null && N(assignment.right) is { kind: NodeKind.Property, left: not 0, name: not 0 } forwarded &&
                N(forwarded.left) is { kind: NodeKind.ResolveThis, constant: false, left: not 0 } sourceReceiver &&
                receivers.TryGetValue(N(sourceReceiver.left).symbol, out int sourceClass) &&
                declaredFields.ContainsKey((sourceClass, forwarded.name)) &&
                (layout = ClosedConstructorFieldProjection(sourceClass, forwarded.name, 0)) != null)
            {
                if (!plan.PayloadCopies.TryAdd(id, assignment.right)) return new();
                plan.Classes.Add(sourceClass);
            }
            if (layout == null)
            {
                layout = ClosedConstructorRecordParameterLayout(owner, id, target, destination.name);
                constructorRecordParameter = layout != null;
            }
            if (layout == null) continue;
            if (owner != 0)
            {
                if (!AddField(owner, child.name, target)) return new();
                plan.Classes.Add(owner);
            }
            plan.Classes.Add(target);
            // The seed only proposes a layout. SelectClass checks every store and use.
            plan.ExternalRecordFields.TryAdd((target, destination.name),
                new(destination.name, field.right, null, layout, Optional: field.right == 0));
            plan.ExternalRecordStores.Add(id);
            if (constructorRecordParameter) plan.ExternalConstructorRecordStores.Add(id);
            if (adopted) plan.AdoptedRegexFields.Add((target, destination.name));
        }
        if (plan.ExternalRecordCandidates.Count != 0)
        {
            var targets = plan.ExternalRecordCandidates.Values.ToHashSet();
            plan.ExternalRecordCandidateReads = Enumerable.Range(1, incoming.Length - 1)
                .Where(id => incoming[id] == 1 && FieldRead(N(id)))
                .Select(id => (Id: id, Target: new ExternalRecordTarget(
                    LinkedInstanceClass(N(id).left), N(id).name)))
                .Where(read => targets.Contains(read.Target) &&
                    !(N(captures.Parents.at(read.Id)) is { kind: NodeKind.Assign } assignment && assignment.left == read.Id))
                .ToLookup(read => read.Target, read => read.Id);
        }
        if (plan.Classes.Count != 0)
            for (int id = 1; id < incoming.Length; id++)
            {
                if (incoming[id] != 1 || !FieldRead(N(id))) continue;
                if (Link(id) is {} link) plan.Reads.TryAdd(id, link);
            }
        foreach (int id in assignments)
        {
            var assignment = N(id);
            if (plan.Reads.TryGetValue(assignment.left, out var link) &&
                KnownInstanceClass(assignment.right) == link.Target)
                plan.Writes.TryAdd(id, link);
        }
        foreach (var ((owner, _), function) in instanceMethods)
        {
            var method = N(function);
            if (method.fourth == 0) continue;
            int receiver = N(method.fourth).symbol;
            int position = 0;
            foreach (int id in CallbackNodes(c, N(method.fourth).next))
            {
                var parameter = N(id);
                int argumentPosition = position++;
                var field = N(parameter.left);
                if (!OrdinaryDefaultParameter(parameter) || !FieldRead(field) ||
                    incoming[parameter.left] != 1 || Owner(field.left) != receiver) continue;
                var linkedField = plan.Reads.GetValueOrDefault(parameter.left);
                int target = linkedField?.Target ?? initializers.GetValueOrDefault((owner, field.name));
                if (target == 0 || !declaredFields.TryGetValue((owner, field.name), out var declaration)) continue;
                // Ordinary child fields are still checked by the existing
                // constructor initializer proof. A later assignment alone
                // gives no guarantee that a default read can see a value.
                if (linkedField == null && N(declaration.right).kind != NodeKind.Construct) continue;
                plan.Defaults.TryAdd(parameter.symbol, new(parameter.left, target, method.symbol, argumentPosition,
                    MlirCapturePlan.IsExplicitUndefined(declaration.right, c)));
            }
        }
        if (instanceMethods.Count != 0) plan.MethodSites = FindMethodSites().ToArray();
        if (variants != null)
            foreach (var sites in plan.MethodSites)
            {
                var parameters = CallbackNodes(c, sites.Function.children).ToArray();
                var defaults = parameters.Where(parameter => plan.Defaults.ContainsKey(N(parameter).symbol)).ToArray();
                if (defaults.Length != 1) continue;
                int parameter = defaults[0];
                var fallback = plan.Defaults[N(parameter).symbol];
                int function = get_symbol(sites.Function.symbol, c).function;
                if (!methodMembers.TryGetValue(function, out var member)) continue;
                var alternatives = sites.Calls.Select((call, index) =>
                {
                    int argument = sites.Arguments[index][fallback.Position];
                    int target = KnownInstanceClass(argument);
                    if (target != 0) return (Call: call, Class: target, GuardMissing: false);
                    var field = plan.Reads.GetValueOrDefault(argument);
                    return field != null && MlirCapturePlan.IsExplicitUndefined(field.Field.Initializer, c)
                        ? (Call: call, Class: field.Target, GuardMissing: true)
                        : (Call: call, Class: 0, GuardMissing: false);
                }).ToArray();
                // Keep an ordinary entry for the default class and for sites
                // whose value is not known present before lowering.
                if (alternatives.All(site => site.Class != 0 && site.Class != fallback.Target && !site.GuardMissing)) continue;
                foreach (var group in alternatives.Where(site => site.Class != 0 && site.Class != fallback.Target)
                    .GroupBy(site => site.Class))
                    variants.Add(new(member.Class, member.Property, function, parameter,
                        group.Select(site => site.Call).ToArray(), group.Any(site => site.GuardMissing)));
            }
        return plan;

        bool AddField(int symbol, int name, int target)
        {
            if (plan.ExternalRecordFields.ContainsKey((symbol, name))) return false;
            if (plan.Fields.TryGetValue((symbol, name), out var existing)) return existing.Target == target;
            var field = declaredFields[(symbol, name)];
            plan.Fields.Add((symbol, name), new(target, new(name, field.right, LinkedClassStorage(target))));
            return true;
        }

        int ConstructedClass(Node node)
        {
            var target = N(node.left);
            return node.kind == NodeKind.Construct && target.kind == NodeKind.Name &&
                classes.ContainsKey(target.symbol) ? target.symbol : 0;
        }

        int KnownInstanceClass(int source)
        {
            int receiver = Owner(source);
            if (receiver != 0)
                return receivers.TryGetValue(receiver, out int owner) ? owner : privateReceivers.GetValueOrDefault(receiver);
            var node = N(source);
            return node.kind == NodeKind.Name
                ? constructedBindings.GetValueOrDefault(node.symbol, parameterInstanceClasses.GetValueOrDefault(node.symbol))
                : ConstructedClass(node);
        }

        LinkedField Link(int source)
        {
            var read = N(source);
            if (!FieldRead(read) || incoming[source] != 1) return null;
            int owner = KnownInstanceClass(read.left);
            if (owner == 0) owner = Link(read.left)?.Target ?? 0;
            return plan.Fields.GetValueOrDefault((owner, read.name));
        }

        int LinkedInstanceClass(int source)
        {
            int known = KnownInstanceClass(source);
            return known != 0 ? known : Link(source)?.Target ?? 0;
        }

        Field[] ClosedConstructorRecordParameterLayout(int owner, int store, int target, int fieldName)
        {
            var assignment = N(store);
            if (owner == 0 || N(assignment.right) is not { kind: NodeKind.Name } parameter ||
                !declaredFields.ContainsKey((target, fieldName)) ||
                N(assignment.left).type == 0 || get_type(N(assignment.left).type, c).kind != TypeKind.Shape ||
                captures.Captured.Contains(parameter.symbol) || names[parameter.symbol].Count() != 1) return null;

            int constructor = soleFunction(classes[owner].Class.right);
            if (constructor == 0 || CallbackOwner(store, c, captures) != constructor) return null;
            var function = N(constructor);
            int firstParameter = function.fourth == 0 ? function.children : N(function.fourth).next;
            var parameters = CallbackNodes(c, firstParameter).ToArray();
            int position = Array.FindIndex(parameters, id => N(id).symbol == parameter.symbol);
            if (position < 0 || !OrdinaryForwardingParameter(N(parameters[position])) ||
                N(parameters[position]).type == 0 || get_type(N(parameters[position]).type, c).kind != TypeKind.Shape)
                return null;

            var sites = new List<int>();
            foreach (int reference in names[owner])
            {
                int site = captures.Parents.at(reference);
                if (site == 0 || N(site) is not { kind: NodeKind.Construct, left: var callee } || callee != reference)
                    return null;
                sites.Add(site);
            }
            if (sites.Count == 0) return null;

            Field[] layout = null;
            foreach (int site in sites)
            {
                var arguments = CallbackNodes(c, N(site).children).ToArray();
                if (position >= arguments.Length || arguments[position] == 0 ||
                    N(arguments[position]).kind == NodeKind.Spread || N(arguments[position]).type == 0 ||
                    get_type(N(arguments[position]).type, c).kind != TypeKind.Shape) return null;
                var input = DescribeClosedRecord(arguments[position], 16, c, constantInitializer,
                    leafStorage: syntax => PayloadRegExpStorage(syntax, c, captures));
                if (input == null || layout != null && !SameClosedRecordLayout(layout, input)) return null;
                layout ??= input;
            }
            return layout;
        }

        IEnumerable<RootCallSites> FindMethodSites()
        {
            var references = new Dictionary<int, List<int>>();
            for (int id = 1; id < incoming.Length; id++)
            {
                var call = N(id);
                if (call.kind != NodeKind.Call || incoming[id] != 1 ||
                    call.right != 0 || call.third != 0 || call.fourth != 0) continue;
                var member = N(call.left);
                if (!FieldRead(member)) continue;
                int owner = KnownInstanceClass(member.left);
                if (owner == 0 && plan.Reads.TryGetValue(member.left, out var target)) owner = target.Target;
                if (!instanceMethods.TryGetValue((owner, member.name), out int methodId)) continue;
                if (!references.TryGetValue(methodId, out var sites)) references.Add(methodId, sites = []);
                sites.Add(call.left);
            }
            foreach (var (id, sites) in references)
            {
                var method = N(id);
                if (method.right != 0 || method.internal_continuation) continue;
                int first = method.fourth == 0 ? method.children : N(method.fourth).next;
                if (OrdinaryCallSites(c, captures, method.symbol, method with { children = first }, names, incoming,
                    canOmit: parameter => CanOmitMethodParameter(parameter, c) || SupportsDefault(parameter),
                    supportsDefault: SupportsDefault, references: sites,
                    allowSurplus: CanDiscardSurplusMethodArguments(method, c)) is {} calls)
                    yield return calls;
            }
        }

        bool SupportsDefault(Node parameter) => DefaultMethodOptions(parameter, c) || ScalarLiteralDefault(parameter, c) ||
            MlirCapturePlan.StringDefault(parameter, c) || plan.Defaults.ContainsKey(parameter.symbol);
    }
}
