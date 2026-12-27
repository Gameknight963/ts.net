using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal static IEnumerable<int> ModuleVariableDeclarations(int first, Compiler c) =>
        ModuleStatements(first, c).Where(id => get_node(id, c).kind == NodeKind.Variable);

    static IEnumerable<int> ModuleStatements(int first, Compiler c)
    {
        for (int id = first; id != 0; id = get_node(id, c).next)
        {
            var node = get_node(id, c);
            if (node.kind == NodeKind.Block && node.name == 0)
            {
                foreach (int child in ModuleStatements(node.children, c)) yield return child;
            }
            else yield return id;
        }
    }

    internal bool ModuleBindingPrecedes(int declaration, int read, int[] incoming, Compiler c)
    {
        // A module and a group of declarators can each be wrapped in a synthetic block.
        var enclosing = new HashSet<int>();
        for (int id = read; id != 0; id = Parents.at(id))
        {
            int parent = Parents.at(id);
            if (incoming[id] != (parent == 0 ? 0 : 1) ||
                get_node(id, c).kind is NodeKind.Function or NodeKind.FunctionValue or
                    NodeKind.ClassField or NodeKind.ClassStatic or NodeKind.ClassValue)
                return false;
            enclosing.Add(id);
        }
        bool initialized = false;
        foreach (int statement in ModuleStatements(c.statements, c))
        {
            if (enclosing.Contains(statement)) return initialized;
            initialized |= statement == declaration;
        }
        return false;
    }
    void PlanStaticBindings(Compiler compiler)
    {
        Node N(int id) => get_node(id, compiler);
        int[] incoming = null;
        Dictionary<int, int[]> names = null;
        var candidateStaticRecords = new Dictionary<int, int>();
        var reassignedStaticRecordLiterals = new Dictionary<int, HashSet<int>>();
        var callbackLiteralTargets = new Dictionary<int, Node>();
        var callbackLiteralInitializers = new Dictionary<int, int[]>();
        var callbackWrites = new Dictionary<int, Node>();
        var staticRecordReadOwners = new Dictionary<int, int>();
        var staticRecordWriteOwners = new Dictionary<int, int>();
        IReadOnlyDictionary<int, MlirPlainClasses.RootCallSites> closedCalls = null;
        var declarationCounts = Bindings.Keys.ToDictionary(symbol => symbol, _ => 0);
        foreach (var declaration in Declarations.Values)
            declarationCounts[declaration.Storage.symbol]++;

        // All var declarations of a module symbol share one hoisted slot,
        // even when none of the declarations are direct module statements.
        if (compiler.DotnetTypes.Count != 0)
        {
            foreach (IGrouping<int, MlirLexicalBinding> group in Declarations.Values
                .Where(d => declarationCounts[d.Storage.symbol] > 1 && Captured.Contains(d.Storage.symbol))
                .GroupBy(d => d.Storage.symbol))
            {
                string signature = compiler.DotnetTypes.GetValueOrDefault(group.Key);
                if (MlirClrType.ImportIndex(signature) > 0 && group.All(d => d.Scope == 0 && d.IsVar && !d.IsParameter &&
                    d.Source is { kind: NodeKind.Variable, left: not 0, right: 0 }))
                    StaticBindings.Add(group.Key, signature);
            }
        }

        bool ClosedModuleObject(int declaration, Node node)
        {
            if (node is not { kind: NodeKind.Variable, constant: true, left: not 0 } ||
                N(node.left).kind != NodeKind.Object) return false;
            incoming ??= MlirPlainClasses.RecordIncomingEdges(compiler);
            names ??= Enumerable.Range(1, compiler.node_store.count())
                .Where(id => N(id).kind == NodeKind.Name)
                .GroupBy(id => N(id).symbol)
                .ToDictionary(group => group.Key, group => group.ToArray());
            if (!names.TryGetValue(node.symbol, out var reads)) return false;
            return reads.Length != 0 && reads.All(read =>
                ModuleBindingPrecedes(declaration, read, incoming, compiler));
        }

        void Select(int id)
        {
            var node = N(id);
            if (node.kind == NodeKind.Block && node.name == 0)
            {
                for (int child = node.children; child != 0; child = N(child).next) Select(child);
                return;
            }
            if (node.kind != NodeKind.Variable || node.left == 0 ||
                !Captured.Contains(node.symbol) && !ClosedModuleObject(id, node) ||
                declarationCounts.GetValueOrDefault(node.symbol) != 1 ||
                !Declarations.TryGetValue(id, out var declaration) || declaration.Scope != 0 ||
                declaration.IsParameter || declaration.Source.kind != NodeKind.Variable)
                return;

            var kind = get_type(node.type, compiler).kind;
            bool literalConstant = node.constant && scalar_class_literal(node.left, kind, compiler);
            string imported = compiler.DotnetTypes.GetValueOrDefault(node.symbol);
            if (MlirClrType.ReferenceElement(imported) != null) return;
            if (declaration.IsVar ? MlirClrType.ImportIndex(imported) == 0 : node.fourth != 0) return;
            string type = MlirClrType.ImportIndex(imported) > 0 ||
                imported == "!tsnet.string" && compiler.DotnetNullable.Contains(node.symbol) ? imported :
                ErrorBindings.Contains(node.symbol) ? ErrorStorage :
                TextEncoderBindings.Contains(node.symbol) ? "i1" :
                TextDecoderBindings.Contains(node.symbol) ? TextDecoderStorage :
                ByteRecordBindings.Contains(node.symbol) ? ByteRecordStorage :
                RegExpBindings.Contains(node.symbol) ? RegExpStorage :
                RegExpMatchBindings.Contains(node.symbol) ? RegExpMatchStorage :
                NumericCollectionBindings.TryGetValue(node.symbol, out string collection) ? collection :
                WeakMapBindings.TryGetValue(node.symbol, out string weakMap) ? weakMap :
                ReturnedClosureBindings.TryGetValue(node.symbol, out int closure)
                ? ReturnedClosureType(closure) : kind switch
            {
                TypeKind.Number => literalConstant ? "f64" : "!tsnet.number",
                TypeKind.Boolean => literalConstant ? "i1" : "!tsnet.optional_boolean",
                TypeKind.String => node.constant && MlirPlainClasses.DefinedStringLiteral(node.left, compiler)
                    ? "!tsnet.string" : "!tsnet.optional_string",
                _ => TypedArrayBindings.GetValueOrDefault(node.symbol)
            };
            if (type != null) StaticBindings.Add(node.symbol, type);
            else if (N(node.left).kind == NodeKind.Object)
            {
                bool existingLayout = PlainClasses.RecordLiterals.TryGetValue(node.left, out var fields);
                if (existingLayout)
                {
                    var refined = RefineStaticRegExpFields(fields);
                    if (!ReferenceEquals(refined, fields)) PlainClasses.RecordLiterals[node.left] = refined;
                    fields = refined;
                }
                else fields = DescribeStaticRecord(node.left, 16);
                if (fields != null && StaticRecordLayout(fields))
                {
                    if (!existingLayout) candidateStaticRecords.Add(node.symbol, node.left);
                    StaticRecordBindings.Add(node.symbol, fields);
                }
            }
        }

        bool StaticRecordLayout(MlirPlainClasses.Field[] fields) => fields.All(StaticRecordField);

        bool StaticRecordField(MlirPlainClasses.Field field) =>
            field.Initializer != 0 && field.Alternative == null && !field.Optional && field.MethodSymbol == 0 &&
            field.FactoryParameter == 0 && field.StoredClosure == 0 &&
            !field.SharedCell && field.ArraySlot == 0 && field.PayloadSlot == 0 && field.RecordSnapshot == 0 &&
            field.OwnKeyFlag == 0 && field.RawStringArraySlot == null && field.RowLayout == null &&
            (field.CallbackSignature.symbol != 0
                ? field.CallbackSignatureType != 0 && field.Storage == "!tsnet.clr_delegate" &&
                    StaticCallbackTarget(field.Initializer, field.CallbackSignatureType).symbol == field.CallbackSignature.symbol
                : field.Nested is { } nested
                ? field.Storage == null && StaticRecordLayout(nested)
                : field.Storage is "f64" or "!tsnet.number" or "i1" or "!tsnet.optional_boolean" or
                    "!tsnet.string" or "!tsnet.optional_string" or "!tsnet.value" or RegExpStorage);

        bool IsRegExpInitializer(int syntax)
        {
            var value = N(syntax);
            return (value.kind == NodeKind.Name && RegExpBindings.Contains(value.symbol)) || value.regexp_literal ||
                RegExpConstructions.Contains(syntax) || value.kind == NodeKind.Construct &&
                    N(value.left) is { kind: NodeKind.BuiltinNamespace } target &&
                    is_text(get_token(target.token, compiler).text, "RegExp", compiler);
        }

        MlirPlainClasses.Field[] RefineStaticRegExpFields(MlirPlainClasses.Field[] fields)
        {
            bool changed = false;
            var refined = fields.Select(field =>
            {
                var nested = field.Nested == null ? null : RefineStaticRegExpFields(field.Nested);
                bool regExp = field.Nested == null && field.Storage == "!tsnet.value" &&
                    field.MethodSymbol == 0 && field.Alternative == null && IsRegExpInitializer(field.Initializer);
                changed |= regExp || nested != null && !ReferenceEquals(nested, field.Nested);
                return regExp ? field with { Storage = RegExpStorage } :
                    nested != null && !ReferenceEquals(nested, field.Nested) ? field with { Nested = nested } : field;
            }).ToArray();
            return changed ? refined : fields;
        }

        MlirPlainClasses.Field[] DescribeStaticRecord(int syntax, int depth)
        {
            if (depth == 0) return null;
            if (PlainClasses.RecordLiterals.TryGetValue(syntax, out var known))
            {
                var refined = RefineStaticRegExpFields(known);
                if (!ReferenceEquals(refined, known)) PlainClasses.RecordLiterals[syntax] = refined;
                return refined;
            }
            var fields = MlirPlainClasses.LiteralFields(syntax, compiler, allowNested: true, budget: depth,
                leafStorage: value =>
                {
                    var leaf = N(value);
                    return IsRegExpInitializer(value)
                            ? RegExpStorage : "!tsnet.value";
                },
                recordReference: (reference, remaining) =>
                {
                    var value = N(reference);
                    if (value.kind == NodeKind.Object) return DescribeStaticRecord(reference, remaining);
                    if (value.kind == NodeKind.Name && Bindings.TryGetValue(value.symbol, out var binding) &&
                        binding.Scope == 0 && binding.Storage.constant && binding.Storage.left != 0 &&
                        N(binding.Storage.left).kind == NodeKind.Object)
                        return DescribeStaticRecord(binding.Storage.left, remaining);
                    return null;
                },
                describeField: (literal, property) => DescribeCallbackField(literal, property));
            if (fields != null)
                callbackLiteralInitializers[syntax] = CallbackInitializers(fields).ToArray();
            return fields;
        }

        MlirPlainClasses.Field DescribeCallbackField(int literal, int propertyId)
        {
            var property = N(propertyId);
            if (property is not { kind: NodeKind.Property, name: not 0, left: not 0 })
                return null;
            int objectType = N(literal).type;
            int owner = Parents.at(literal);
            var context = N(owner);
            if (context.type != 0 && (context.kind == NodeKind.Property && context.left == literal ||
                context.kind == NodeKind.Variable && context.left == literal ||
                context.kind == NodeKind.Assign && context.right == literal))
                objectType = context.type;
            if (objectType == 0) return null;
            int declared = CompilerFunctions.field(objectType, property.name, compiler);
            if (declared == 0 || get_field(declared, compiler) is not { optional: false, callbackSignature: not 0 } member ||
                StaticCallbackTarget(property.left, member.callbackSignature) is not { symbol: not 0 } target)
                return null;
            callbackLiteralTargets[property.left] = target;
            return new(property.name, property.left, "!tsnet.clr_delegate", CallbackSignature: target)
                { CallbackSignatureType = member.callbackSignature };
        }

        Node StaticCallbackTarget(int syntax, int signatureType)
        {
            if (signatureType == 0 || N(syntax) is not { kind: NodeKind.Name, symbol: not 0 } name ||
                !RootFunctions.TryGetValue(name.symbol, out var target) || WrittenFunctions.Contains(name.symbol) ||
                target is not { left: not 0, right: 0, fourth: 0, internal_continuation: false } ||
                target.third != 0 && (N(target.third) is not { kind: NodeKind.Undefined } prototype ||
                    !is_text(get_token(prototype.token, compiler).text, "function prototype", compiler)) ||
                get_type(signatureType, compiler) is not { kind: TypeKind.CallbackSignature } signature)
                return default;
            var targetParameters = MlirPlainClasses.CallbackNodes(compiler, target.children).ToArray();
            int signatureParameter = signature.fields;
            if (targetParameters.Any(parameter => !CompilerFunctions.OrdinaryForwardingParameter(N(parameter))))
                return default;
            foreach (int parameter in targetParameters)
            {
                if (signatureParameter == 0 || N(parameter).type == 0 ||
                    N(parameter).type != get_field(signatureParameter, compiler).type) return default;
                signatureParameter = get_field(signatureParameter, compiler).next;
            }
            if (signatureParameter != 0) return default;
            bool returnsVoid = (signature.flags & 1) != 0;
            if (returnsVoid ? get_type(target.type, compiler).kind != TypeKind.Void : target.type != signature.element)
                return default;

            int targetId = get_symbol(target.symbol, compiler).function;
            var pending = new Stack<int>();
            var visited = new HashSet<int>();
            pending.Push(target.left);
            while (pending.TryPop(out int id))
            {
                if (id == 0 || !visited.Add(id)) continue;
                var node = N(id);
                if (node.kind is NodeKind.ResolveThis or NodeKind.SuperBase or NodeKind.SuperCall or
                    NodeKind.Arguments or NodeKind.FunctionValue or NodeKind.Function or NodeKind.ClassValue)
                    return default;
                if (node.kind == NodeKind.Name &&
                    (node.symbol == 0 || node.symbol == target.symbol || !LocalToTarget(node.symbol, targetId)))
                    return default;
                pending.Push(node.left);
                pending.Push(node.right);
                pending.Push(node.third);
                pending.Push(node.fourth);
                for (int child = node.children; child != 0 && child != node.fourth; child = N(child).next)
                    pending.Push(child);
            }
            return target;
        }

        bool LocalToTarget(int symbol, int target)
        {
            foreach (var (declaration, binding) in Declarations)
                if (binding.Storage.symbol == symbol && FunctionOwner(declaration) == target) return true;
            return false;
        }

        int FunctionOwner(int id)
        {
            for (int current = id; current != 0; current = Parents.at(current))
                if (N(current).kind == NodeKind.Function) return current;
            return 0;
        }

        static IEnumerable<int> CallbackInitializers(IEnumerable<MlirPlainClasses.Field> fields)
        {
            foreach (var field in fields)
            {
                if (field.CallbackSignature.symbol != 0) yield return field.Initializer;
                if (field.Nested != null)
                    foreach (int initializer in CallbackInitializers(field.Nested)) yield return initializer;
            }
        }

        for (int id = compiler.statements; id != 0; id = N(id).next) Select(id);
        if (StaticBindings.Count == 0 && StaticRecordBindings.Count == 0) return;
        foreach (int symbol in StaticRecordBindings.Keys.ToArray())
            StaticRecordBindings[symbol] = RefineStaticRegExpFields(StaticRecordBindings[symbol]);
        for (int id = 1; id <= compiler.node_store.count(); id++)
        {
            var name = N(id);
            if (name.kind != NodeKind.Name || !HasStaticBinding(name.symbol)) continue;
            if (StaticRecordBindings.ContainsKey(name.symbol) && !StaticRecordUse(id))
            {
                RejectStaticRecord(name.symbol);
                continue;
            }
            bool bindingTarget = true;
            for (int child = id, parent = Parents.at(id); parent != 0; child = parent, parent = Parents.at(parent))
            {
                var context = N(parent);
                if (context.kind == NodeKind.Function) break;
                if (context.kind is NodeKind.Property or NodeKind.Index) bindingTarget = false;
                bool target = bindingTarget && context.left == child;
                // The pattern can write a binding. Its source expression only reads it.
                if (context.kind == NodeKind.Destructure && context.left != child ||
                    target && context.kind is (NodeKind.ForOf or NodeKind.ForIn) ||
                    target && (context.kind is NodeKind.Assign or NodeKind.Update) && Bindings[name.symbol].Storage.constant)
                {
                    StaticBindings.Remove(name.symbol);
                    RejectStaticRecord(name.symbol);
                    break;
                }
            }
        }
        foreach (var (symbol, literal) in candidateStaticRecords)
            if (StaticRecordBindings.ContainsKey(symbol))
                PlainClasses.RecordLiterals[literal] = StaticRecordBindings[symbol];
        foreach (var (symbol, literals) in reassignedStaticRecordLiterals)
            if (StaticRecordBindings.TryGetValue(symbol, out var layout))
                foreach (int literal in literals) PlainClasses.RecordLiterals.TryAdd(literal, layout);

        var activeCallbackInitializers = new HashSet<int>();
        foreach (var (symbol, layout) in StaticRecordBindings)
        {
            activeCallbackInitializers.UnionWith(CallbackInitializers(layout));
            AddCallbackFields(layout);
            if (reassignedStaticRecordLiterals.TryGetValue(symbol, out var replacements))
                foreach (int literal in replacements)
                {
                    if (callbackLiteralInitializers.TryGetValue(literal, out var initializers))
                        activeCallbackInitializers.UnionWith(initializers);
                    if (PlainClasses.RecordLiterals.TryGetValue(literal, out var replacementLayout))
                        AddCallbackFields(replacementLayout);
                }
        }
        foreach (var (initializer, target) in callbackLiteralTargets)
            if (activeCallbackInitializers.Contains(initializer)) AddNamedCallback(initializer, target);
        foreach (var (write, target) in callbackWrites)
            if (staticRecordWriteOwners.TryGetValue(write, out int owner) && StaticRecordBindings.ContainsKey(owner))
                AddNamedCallback(N(write).right, target);
        var callbackValueUses = new Dictionary<int, HashSet<int>>();
        foreach (var (initializer, target) in callbackLiteralTargets)
            if (activeCallbackInitializers.Contains(initializer)) AddCallbackValueUse(target.symbol, initializer);
        foreach (var (write, target) in callbackWrites)
            if (staticRecordWriteOwners.TryGetValue(write, out int owner) && StaticRecordBindings.ContainsKey(owner))
                AddCallbackValueUse(target.symbol, N(write).right);
        foreach (var (symbol, acceptedReads) in callbackValueUses)
        {
            bool onlyDirectUses = true;
            for (int id = 1; id <= compiler.node_store.count(); id++)
            {
                if (N(id) is not { kind: NodeKind.Name } read || read.symbol != symbol ||
                    acceptedReads.Contains(id)) continue;
                int call = Parents.at(id);
                if (call == 0 || N(call) is not { kind: NodeKind.Call, left: var callee,
                        right: 0, third: 0, fourth: 0 } || callee != id)
                {
                    onlyDirectUses = false;
                    break;
                }
            }
            if (onlyDirectUses)
            {
                Captured.Remove(symbol);
                ElidedRootCallbackValues.Add(symbol);
            }
        }
        foreach (var (read, owner) in staticRecordReadOwners)
        {
            if (!StaticRecordBindings.ContainsKey(owner) ||
                !StaticRecordReads.TryGetValue(read, out var field) || field.CallbackSignature.symbol == 0)
                continue;
            int call = Parents.at(read);
            if (call == 0 || N(call) is not { kind: NodeKind.Call, left: var callee } || callee != read ||
                !CallbackCallMatches(call, field.CallbackSignatureType))
                continue;
            if (!TypedCallbackCalls.TryAdd(call, field.CallbackSignature) &&
                TypedCallbackCalls[call].symbol != field.CallbackSignature.symbol)
                throw new MlirTypedRejectionException("Dynamic code is disabled. A module callback call has conflicting signatures.");
        }
        Captured.ExceptWith(StaticBindings.Keys);
        Captured.ExceptWith(StaticRecordBindings.Keys);

        void AddNamedCallback(int syntax, Node target)
        {
            if (!NamedRecordCallbacks.TryAdd(syntax, target) && NamedRecordCallbacks[syntax].symbol != target.symbol)
                throw new MlirTypedRejectionException("Dynamic code is disabled. A module callback field has conflicting targets.");
            TypedCallbackTargets.Add(target.symbol);
            if (get_type(target.type, compiler).kind == TypeKind.Void) VoidCallbackTargets.Add(target.symbol);
        }

        void AddCallbackValueUse(int symbol, int syntax)
        {
            if (!callbackValueUses.TryGetValue(symbol, out var uses))
                callbackValueUses.Add(symbol, uses = []);
            uses.Add(syntax);
        }

        void AddCallbackFields(IEnumerable<MlirPlainClasses.Field> fields)
        {
            foreach (var field in fields)
            {
                if (field.CallbackSignature.symbol != 0 && field.Initializer != 0)
                    AddNamedCallback(field.Initializer, callbackLiteralTargets.GetValueOrDefault(field.Initializer,
                        field.CallbackSignature));
                if (field.Nested != null) AddCallbackFields(field.Nested);
            }
        }

        void RejectStaticRecord(int symbol)
        {
            StaticRecordBindings.Remove(symbol);
            foreach (int read in staticRecordReadOwners.Where(pair => pair.Value == symbol).Select(pair => pair.Key).ToArray())
            {
                staticRecordReadOwners.Remove(read);
                StaticRecordReads.Remove(read);
            }
            foreach (int write in staticRecordWriteOwners.Where(pair => pair.Value == symbol).Select(pair => pair.Key).ToArray())
            {
                staticRecordWriteOwners.Remove(write);
                StaticRecordWrites.Remove(write);
            }
            reassignedStaticRecordLiterals.Remove(symbol);
        }

        bool StaticRecordUse(int reference)
        {
            incoming ??= MlirPlainClasses.RecordIncomingEdges(compiler);
            names ??= Enumerable.Range(1, compiler.node_store.count())
                .Where(id => N(id).kind == NodeKind.Name)
                .GroupBy(id => N(id).symbol)
                .ToDictionary(group => group.Key, group => group.ToArray());
            int symbol = N(reference).symbol;
            if (!StaticRecordBindings.TryGetValue(symbol, out var layout)) return false;
            int child = reference;
            for (int parent = Parents.at(reference); parent != 0; parent = Parents.at(parent))
            {
                var node = N(parent);
                if (node.kind == NodeKind.ClassField) return true;
                if (node.kind == NodeKind.Property)
                {
                    int container = Parents.at(parent);
                    if (container != 0 && N(container).kind == NodeKind.Object) continue;
                }
                if (node is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } property &&
                    property.left == child)
                {
                    var field = layout.FirstOrDefault(field => SameFieldName(field.Name, property.name));
                    if (field == null) return false;
                    int useId = Parents.at(parent);
                    var use = N(useId);
                    bool write = useId != 0 && use.left == parent && use.kind is NodeKind.Assign or NodeKind.Update;
                    if (write)
                    {
                        if (field.Storage == RegExpStorage) return false;
                        if (use.kind == NodeKind.Assign && !PlainAssignment(use, compiler)) return false;
                        if (field.CallbackSignatureType != 0)
                        {
                            var target = StaticCallbackTarget(use.right, field.CallbackSignatureType);
                            if (target.symbol == 0 || !callbackWrites.TryAdd(useId, target)) return false;
                        }
                        else if (field.CallbackSignature.symbol != 0) return false;
                        if (!StaticRecordWrites.TryAdd(useId, field) &&
                            !ReferenceEquals(StaticRecordWrites[useId], field)) return false;
                        staticRecordWriteOwners.TryAdd(useId, symbol);
                        if (use.kind == NodeKind.Update || !is_text(get_token(use.token, compiler).text, "=", compiler))
                            if (!StaticRecordReads.TryAdd(parent, field) &&
                                !ReferenceEquals(StaticRecordReads[parent], field)) return false;
                            else staticRecordReadOwners.TryAdd(parent, symbol);
                    }
                    else
                    {
                        if (field.CallbackSignatureType != 0 &&
                            (use is not { kind: NodeKind.Call, left: var callee } || callee != parent ||
                                !CallbackCallMatches(useId, field.CallbackSignatureType))) return false;
                        if (!StaticRecordReads.TryAdd(parent, field) &&
                            !ReferenceEquals(StaticRecordReads[parent], field)) return false;
                        staticRecordReadOwners.TryAdd(parent, symbol);
                    }
                    if (field.Nested != null && useId != 0 && N(useId) is
                        { kind: NodeKind.Property, left: var receiver } nested && receiver == parent)
                    {
                        layout = field.Nested;
                        child = parent;
                        continue;
                    }
                    return true;
                }
                    if (node.kind == NodeKind.Assign && node.left == child && node.right != 0 &&
                    PlainAssignment(node, compiler) && is_text(get_token(node.token, compiler).text, "=", compiler))
                {
                    var replacement = N(node.right);
                    if (replacement.kind == NodeKind.Object)
                    {
                        var replacementLayout = PlainClasses.RecordLiterals.GetValueOrDefault(node.right) ??
                            DescribeStaticRecord(node.right, 16);
                        if (replacementLayout == null || !SameCanonicalLayout(layout, replacementLayout)) return false;
                        PlainClasses.RecordLiterals[node.right] = RebindInitializers(layout, replacementLayout);
                        if (!reassignedStaticRecordLiterals.TryGetValue(symbol, out var literals))
                            reassignedStaticRecordLiterals.Add(symbol, literals = []);
                        literals.Add(node.right);
                    }
                    else if (replacement.kind == NodeKind.Name &&
                        !BindClosedParameterRecord(replacement.symbol, symbol, layout)) return false;
                    child = parent;
                    continue;
                }
                if (node.kind == NodeKind.Expression && node.left == child) return true;
                if (node is { kind: NodeKind.Variable, constant: true, left: not 0, right: 0,
                        third: 0, fourth: 0 } alias && alias.left == child && alias.type != 0 &&
                    !Captured.Contains(alias.symbol) && StaticRecordMatchesShape(layout, alias.type) &&
                    (StaticRecordParameters.TryGetValue(alias.symbol, out var previous)
                        ? SameCanonicalLayout(layout, previous)
                        : StaticRecordParameters.TryAdd(alias.symbol, layout)) &&
                    AuditClosedRecordAlias(alias.symbol, symbol, layout, [])) return true;
                if (node.kind == NodeKind.Conditional && (node.right == reference || node.third == reference))
                {
                    reference = parent;
                    continue;
                }
                // The record stays a shared CLR reference; only admit a store whose checked shape matches it.
                if (MlirCapturePlan.PlainAssignment(node, compiler) && node.right == reference &&
                    N(node.left) is { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                    StaticRecordMatchesShape(layout, N(node.left).type)) return true;
                // Preserve a module record used as the default side of
                // `argument || record` when the result is stored in a class
                // field with the same closed layout. Class analysis separately
                // proves the argument and constructor assignment.
                if (node is { kind: NodeKind.Binary, right: var fallback, left: not 0 } &&
                    fallback == child && is_text(get_token(node.token, compiler).text, "||", compiler))
                {
                    int storeId = Parents.at(parent);
                    var store = N(storeId);
                    if (store is { kind: NodeKind.Assign, right: var value, left: not 0 } && value == parent &&
                        MlirCapturePlan.PlainAssignment(store, compiler) &&
                        is_text(get_token(store.token, compiler).text, "=", compiler) &&
                        N(store.left) is { kind: NodeKind.Property, name: not 0, right: 0,
                            third: 0, fourth: 0, children: 0 } target &&
                        StaticRecordMatchesShape(layout, target.type)) return true;
                }
                if (node.kind == NodeKind.Object) continue;
                if (node.kind == NodeKind.Property)
                {
                    int container = Parents.at(parent);
                    if (container != 0 && N(container).kind == NodeKind.Object) continue;
                }
                return false;
            }
            return false;
        }

        bool AuditClosedRecordAlias(int alias, int owner, MlirPlainClasses.Field[] layout, HashSet<int> visited)
        {
            if (!visited.Add(alias) || !names.TryGetValue(alias, out var references)) return false;
            foreach (int reference in references)
            {
                if (incoming[reference] != 1) return false;
                int propertyId = Parents.at(reference);
                if (N(propertyId) is not { kind: NodeKind.Property, left: var receiver, name: not 0,
                        right: 0, third: 0, fourth: 0, children: 0 } property || receiver != reference)
                    return false;
                var field = layout.FirstOrDefault(field => SameFieldName(field.Name, property.name));
                if (field == null || field.Optional || field.Nested != null || field.MethodSymbol != 0 ||
                    field.CallbackSignature.symbol != 0 || field.Storage is not (
                        "f64" or "i1" or "!tsnet.number" or "!tsnet.optional_boolean" or
                        "!tsnet.string" or "!tsnet.optional_string" or "!tsnet.value")) return false;
                int useId = Parents.at(propertyId);
                var use = N(useId);
                bool writes = useId != 0 && use.left == propertyId && use.kind is NodeKind.Assign or NodeKind.Update;
                if (writes)
                {
                    bool simpleAssignment = use.kind == NodeKind.Assign &&
                        is_text(get_token(use.token, compiler).text, "=", compiler);
                    if (use.kind == NodeKind.Assign && (!PlainAssignment(use, compiler) ||
                        !simpleAssignment && field.Storage is not ("!tsnet.string" or "!tsnet.optional_string"))) return false;
                    if (simpleAssignment && !StaticRecordFieldMatchesType(field, N(use.right).type))
                        return false;
                    if (!StaticRecordWrites.TryAdd(useId, field) && !ReferenceEquals(StaticRecordWrites[useId], field))
                        return false;
                    staticRecordWriteOwners.TryAdd(useId, owner);
                    if (use.kind == NodeKind.Update || !simpleAssignment)
                    {
                        if (!StaticRecordReads.TryAdd(propertyId, field) &&
                            !ReferenceEquals(StaticRecordReads[propertyId], field)) return false;
                        staticRecordReadOwners.TryAdd(propertyId, owner);
                    }
                }
                else
                {
                    if (!StaticRecordReads.TryAdd(propertyId, field) &&
                        !ReferenceEquals(StaticRecordReads[propertyId], field)) return false;
                    staticRecordReadOwners.TryAdd(propertyId, owner);
                }
            }
            return true;
        }

        bool BindClosedParameterRecord(int parameter, int target, MlirPlainClasses.Field[] layout)
        {
            incoming ??= MlirPlainClasses.RecordIncomingEdges(compiler);
            names ??= Enumerable.Range(1, compiler.node_store.count())
                .Where(id => N(id).kind == NodeKind.Name)
                .GroupBy(id => N(id).symbol)
                .ToDictionary(group => group.Key, group => group.ToArray());
            if (parameter == 0 || Captured.Contains(parameter) ||
                Declarations.Values.Count(binding => binding.IsParameter && binding.Storage.symbol == parameter) != 1)
                return false;
            var declaration = Declarations.Values.Single(binding => binding.IsParameter && binding.Storage.symbol == parameter);
            if (declaration.Storage.type == 0 || !StaticRecordMatchesShape(layout, declaration.Storage.type)) return false;

            int[] uses = names?.GetValueOrDefault(parameter) ?? [];
            if (uses.Length != 1 || incoming == null || incoming[uses[0]] != 1 ||
                N(Parents.at(uses[0])) is not { kind: NodeKind.Assign, right: var source, left: not 0 } assignment ||
                source != uses[0] || !PlainAssignment(assignment, compiler) ||
                N(assignment.left) is not { kind: NodeKind.Name, symbol: var destination } || destination != target)
                return false;

            int owner = FunctionOwner(uses[0]);
            if (owner == 0 || N(owner).symbol == 0) return false;
            var nameLookup = Enumerable.Range(1, compiler.node_store.count())
                .Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
            closedCalls ??= MlirPlainClasses.FindRootCallSites(compiler, this, nameLookup,
                    Enumerable.Range(1, compiler.node_store.count()).Where(id => N(id).kind == NodeKind.FunctionValue)
                        .ToLookup(id => N(id).symbol), incoming)
                .ToDictionary(sites => sites.Function.symbol);
            if (!closedCalls.TryGetValue(N(owner).symbol, out var calls)) return false;

            var parameters = MlirPlainClasses.CallbackNodes(compiler, calls.Function.children).ToArray();
            int position = Array.FindIndex(parameters, id => N(id).symbol == parameter);
            if (position < 0 || calls.Arguments.Length == 0) return false;
            foreach (var arguments in calls.Arguments)
            {
                if (position >= arguments.Length || arguments[position] == 0 ||
                    N(arguments[position]).kind != NodeKind.Object ||
                    !PlainRecordLiteral(arguments[position])) return false;
                int literal = arguments[position];
                var producer = PlainClasses.RecordLiterals.GetValueOrDefault(literal) ??
                    DescribeStaticRecord(literal, 16);
                if (producer == null || !SameCanonicalLayout(layout, producer)) return false;
                if (PlainClasses.RecordLiterals.TryGetValue(literal, out var prior) &&
                    !SameCanonicalLayout(layout, prior)) return false;
                PlainClasses.RecordLiterals[literal] = RebindInitializers(layout, producer);
            }

            if (StaticRecordParameters.TryGetValue(parameter, out var previous))
                return SameCanonicalLayout(previous, layout);
            StaticRecordParameters.Add(parameter, layout);
            return true;
        }

        bool PlainRecordLiteral(int literal)
        {
            var value = N(literal);
            if (value is not { kind: NodeKind.Object, right: 0, third: 0, fourth: 0 }) return false;
            var fields = new HashSet<int>();
            for (int child = value.children; child != 0; child = N(child).next)
                if (N(child) is not { kind: NodeKind.Property, name: not 0, left: not 0, right: 0,
                        third: 0, fourth: 0, children: 0 } property ||
                    is_text(property.name, "__proto__", compiler) || !fields.Add(property.name)) return false;
            return value.children != 0;
        }

        static bool SameCanonicalLayout(MlirPlainClasses.Field[] left, MlirPlainClasses.Field[] right) =>
            left.Length == right.Length && MlirPlainClasses.SameClosedRecordLayout(
                left.OrderBy(field => field.Name).ToArray(), right.OrderBy(field => field.Name).ToArray());

        static MlirPlainClasses.Field[] RebindInitializers(MlirPlainClasses.Field[] layout,
            MlirPlainClasses.Field[] producer)
        {
            var byName = producer.ToDictionary(field => field.Name);
            return layout.Select(field =>
            {
                var source = byName[field.Name];
                var nested = field.Nested != null && source.Nested != null
                    ? RebindInitializers(field.Nested, source.Nested) : field.Nested;
                return field with { Initializer = source.Initializer, Nested = nested };
            }).ToArray();
        }

        bool StaticRecordMatchesShape(MlirPlainClasses.Field[] fields, int type)
        {
            if (type == 0 || get_type(type, compiler) is not { kind: TypeKind.Shape or TypeKind.RecordUnion } shape) return false;
            int count = 0;
            for (int memberId = shape.fields; memberId != 0; memberId = get_field(memberId, compiler).next)
            {
                var member = get_field(memberId, compiler);
                var field = fields.FirstOrDefault(field => SameFieldName(field.Name, member.name));
                if (field == null || member.optional || !StaticRecordFieldMatchesType(field, member.type)) return false;
                count++;
            }
            return count == fields.Length;
        }

        bool SameFieldName(int left, int right)
        {
            int length = text_size(left, compiler);
            if (length != text_size(right, compiler)) return false;
            for (int i = 0; i < length; i++)
                if (text_byte(left, i, compiler) != text_byte(right, i, compiler)) return false;
            return true;
        }

        bool StaticRecordFieldMatchesType(MlirPlainClasses.Field field, int type)
        {
            if (type == 0) return false;
            var kind = get_type(type, compiler).kind;
            if (field.Nested != null) return StaticRecordMatchesShape(field.Nested, type);
            if (field.CallbackSignatureType != 0)
                return field.Storage == "!tsnet.clr_delegate" && kind == TypeKind.CallbackSignature &&
                    SameCallbackSignature(field.CallbackSignatureType, type);
            return field.Storage switch
            {
                "f64" or "!tsnet.number" => kind == TypeKind.Number,
                "i1" or "!tsnet.optional_boolean" => kind == TypeKind.Boolean,
                "!tsnet.string" or "!tsnet.optional_string" => kind == TypeKind.String,
                "!tsnet.value" => kind is TypeKind.Any or TypeKind.Unknown,
                RegExpStorage => kind == TypeKind.RegExp,
                _ => false
            };
        }

        bool SameCallbackSignature(int left, int right)
        {
            if (get_type(left, compiler) is not { kind: TypeKind.CallbackSignature } first ||
                get_type(right, compiler) is not { kind: TypeKind.CallbackSignature } second ||
                first.flags != second.flags || first.element != second.element) return false;
            int a = first.fields, b = second.fields;
            while (a != 0 && b != 0)
            {
                if (get_field(a, compiler).type != get_field(b, compiler).type) return false;
                a = get_field(a, compiler).next;
                b = get_field(b, compiler).next;
            }
            return a == 0 && b == 0;
        }

        bool CallbackCallMatches(int call, int signatureType)
        {
            if (N(call) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } ||
                get_type(signatureType, compiler) is not { kind: TypeKind.CallbackSignature } signature) return false;
            int parameter = signature.fields;
            for (int argument = N(call).children; argument != 0; argument = N(argument).next)
            {
                if (parameter == 0 || N(argument).kind == NodeKind.Spread || N(argument).type == 0 ||
                    N(argument).type != get_field(parameter, compiler).type) return false;
                parameter = get_field(parameter, compiler).next;
            }
            return parameter == 0;
        }
    }
}
