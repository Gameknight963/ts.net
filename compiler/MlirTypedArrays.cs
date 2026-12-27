using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal const string Uint32ArrayStorage = "!tsnet.uint32_array";
    internal const string NumericArrayStorage = "!tsnet.numeric_array";
    internal const string BitArrayStorage = "!tsnet.bit_array";
    internal const string StringArrayStorage = "!tsnet.string_array";
    internal readonly Dictionary<int, string> TypedArrayBindings = [];
    internal readonly Dictionary<int, int> Uint32Constructions = [];
    internal readonly HashSet<int> ComputedUint32Constructions = [];
    internal readonly HashSet<int> NumericArrayConstructions = [];
    internal readonly HashSet<int> NumericArrayLiterals = [];
    internal readonly HashSet<int> BitArrayLiterals = [];
    internal readonly HashSet<int> ByteArrayToNumbers = [];
    internal readonly HashSet<int> StringArrayConstructions = [];
    internal readonly HashSet<int> StringArrayLiterals = [];
    internal readonly HashSet<int> StringArrayFallbacks = [];
    internal readonly HashSet<int> OptionalStringArrayLocals = [];
    internal readonly Dictionary<int, int[]> OptionalStringArrayDenseInputs = [];
    internal readonly HashSet<int> OptionalStringArrayForEachCalls = [];
    internal readonly HashSet<int> ProjectedRegExpSplits = [];
    internal readonly HashSet<int> ProjectedRegExpSplitBindings = [];
    readonly HashSet<int> stringArrayCalls = [];
    readonly HashSet<int> stringArrayConditionals = [];

    internal bool IsTypedStringArrayCall(int id) => stringArrayCalls.Contains(id);

    internal bool IsTypedStringArrayForEachSource(int id, Compiler c)
    {
        if (IsTypedStringArrayExpression(id, c, requirePresent: true)) return true;
        var node = get_node(id, c);
        return node.kind == NodeKind.Name && OptionalStringArrayLocals.Contains(node.symbol) &&
            TypedArrayBindings.GetValueOrDefault(node.symbol) == StringArrayStorage;
    }

    void ValidateOptionalStringArrayForEach(Compiler c)
    {
        foreach (int callId in OptionalStringArrayForEachCalls)
        {
            var call = get_node(callId, c);
            int source = MethodReceiver(call, "forEach", c);
            if (source == 0 || get_node(source, c) is not { kind: NodeKind.Name } read ||
                !OptionalStringArrayLocals.Contains(read.symbol)) continue;
            if (!StringArrayForEachCalls.ContainsKey(call.children))
                throw new MlirTypedRejectionException(
                    "Dynamic code is disabled. An optional string array needs a direct forEach callback.");
        }
    }

    internal static bool HasStringArrayElements(Node node, Compiler c)
    {
        if (node.type == 0) return false;
        var type = get_type(node.type, c);
        return type.kind == TypeKind.Array && type.element != 0 && get_type(type.element, c).kind == TypeKind.String;
    }

    internal bool IsTypedStringArrayExpression(int id, Compiler c, bool requirePresent = false)
    {
        while (id != 0)
        {
            var node = get_node(id, c);
            if (StringArrayAssertion(node, c))
            {
                id = node.left;
                requirePresent = true;
                continue;
            }
            if (StringArrayConstructions.Contains(id) || StringArrayLiterals.Contains(id) ||
                TypedStringSpread(node, c) != 0 ||
                OwnedArrayAssertions.Contains(id) && StringArrayLiterals.Contains(node.left) ||
                stringArrayCalls.Contains(id) || ByteRecordKeyCalls.Contains(id) || stringArrayConditionals.Contains(id) ||
                StringArrayFallbacks.Contains(id) ||
                !requirePresent && ProvisionalGlobalRegExpMatches.ContainsKey(id) ||
                node.kind == NodeKind.Call && StringMaps.ContainsKey(node.children) ||
                PlainClasses.Reads.GetValueOrDefault(id)?.Storage == StringArrayStorage ||
                !requirePresent && StringRowReads.Contains(id) ||
                node.kind == NodeKind.Name && TypedArrayBindings.GetValueOrDefault(node.symbol) == StringArrayStorage &&
                    (!requirePresent || !NullableStringRowBindings.Contains(node.symbol)))
                return true;
            int receiver = MethodReceiver(node, "split", c);
            if (receiver != 0)
            {
                var text = get_node(receiver, c);
                return IsRegExpStringRead(receiver) ||
                    text.type != 0 && get_type(text.type, c).kind == TypeKind.String;
            }
            id = StringArraySliceReceiver(node, c);
        }
        return false;
    }

    internal int TypedStringSpread(Node node, Compiler c)
    {
        if (node is not { kind: NodeKind.Array, children: not 0 } ||
            get_node(node.children, c) is not { kind: NodeKind.Spread, left: not 0, right: 0, third: 0,
                fourth: 0, children: 0, next: 0 } spread) return 0;
        var source = get_node(spread.left, c);
        return (source.type != 0 && get_type(source.type, c).kind == TypeKind.String) ||
            IsRegExpStringRead(spread.left) ? spread.left : 0;
    }

    internal static bool StringArrayAssertion(Node node, Compiler c) =>
        node is { kind: NodeKind.Assert, left: not 0, right: 0, third: 0, fourth: 0, children: 0, constant: false } &&
        is_text(get_token(node.token, c).text, "as", c) && HasStringArrayElements(node, c);

    internal static int MethodReceiver(Node call, string name, Compiler c)
    {
        if (call is not { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0 }) return 0;
        var target = get_node(call.left, c);
        return target is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
            is_text(target.name, name, c) ? target.left : 0;
    }

    static int ArrayFromSource(Node call, Compiler c)
    {
        int receiver = MethodReceiver(call, "from", c);
        if (receiver == 0 || get_node(receiver, c) is not { kind: NodeKind.BuiltinNamespace } array ||
            !is_text(get_token(array.token, c).text, "Array", c) || call.children == 0 ||
            get_node(call.children, c) is not { kind: not NodeKind.Spread, next: 0 }) return 0;
        return call.children;
    }

    static int StringArraySliceReceiver(Node call, Compiler c)
    {
        int receiver = MethodReceiver(call, "slice", c);
        if (receiver != 0) return receiver;
        return call.children == 0 || get_node(call.children, c).next == 0 ? MethodReceiver(call, "splice", c) : 0;
    }

    void PlanRegExpSplitArrays(Compiler c)
    {
        foreach (int read in RegExpMatchReads.Keys)
        {
            if (!IsRegExpStringRead(read)) continue;
            int member = Parents.at(read);
            int call = Parents.at(member);
            if (call == 0 || MethodReceiver(get_node(call, c), "split", c) != read) continue;
            PlanTypedArrays(c);
            break;
        }
        if (RegExpConstructions.Count == 0) return;
        var declarations = Declarations.ToLookup(entry => entry.Value.Storage.symbol);
        int[] incoming = null;
        ILookup<int, int> names = null;
        for (int id = 1; id <= c.node_store.count(); id++)
        {
            var call = get_node(id, c);
            if (call.children == 0 || MethodReceiver(call, "split", c) == 0) continue;
            if (KnownRegExpCaptures(call.children, c, declarations) == PatternCaptures.WholeMatch)
                WholeMatchSplitSeparators.Add(call.children);
            if (get_node(call.children, c).next != 0 || OrdinaryCaptureCount(call.children) is not int captureCount) continue;
            incoming ??= MlirPlainClasses.RecordIncomingEdges(c);
            if (incoming[id] != 1 || incoming[call.children] != 1) continue;

            // Indices 1 through captureCount belong to the first delimiter,
            // including capture slots that contain undefined.
            if (ReadsCapture(id, captureCount))
            {
                ProjectedRegExpSplits.Add(call.children);
                continue;
            }
            int declaration = Parents.at(id);
            if (Declarations.TryGetValue(declaration, out var binding) &&
                binding is { Scope: > 0, IsParameter: false, IsVar: false, Source: { constant: true } local } &&
                local.left == id && !Captured.Contains(local.symbol) && declarations[local.symbol].Count() == 1)
            {
                names ??= Enumerable.Range(1, c.node_store.count()).Where(node => get_node(node, c).kind == NodeKind.Name)
                    .ToLookup(node => get_node(node, c).symbol);
                if (names.Contains(local.symbol) && names[local.symbol].All(reference =>
                    ReadsCapture(reference, captureCount) && BindingPrecedes(declaration, reference, incoming, c)))
                {
                    ProjectedRegExpSplits.Add(call.children);
                    ProjectedRegExpSplitBindings.Add(local.symbol);
                    RegExpMatchBindings.Add(local.symbol);
                }
            }
        }

        bool ReadsCapture(int receiver, int captureCount)
        {
            int id = Parents.at(receiver);
            if (id == 0 || incoming[id] != 1 || incoming[receiver] != 1 ||
                get_node(id, c) is not { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } read ||
                read.left != receiver || get_node(read.right, c) is not { kind: NodeKind.Number } key ||
                !MlirPlainClasses.ReadOnlyUse(id, c, Parents)) return false;
            double index = number(get_token(key.token, c).text, c);
            return index >= 1 && index <= captureCount && index == Math.Truncate(index);
        }

        int? OrdinaryCaptureCount(int id)
        {
            if (!RegExpConstructions.Contains(id)) return null;
            var constructor = get_node(id, c);
            if (constructor.children == 0 || get_node(constructor.children, c) is not { kind: NodeKind.String } pattern)
                return null;
            if (pattern.next != 0 && (get_node(pattern.next, c) is not { kind: NodeKind.String, next: 0 } flags ||
                text_size(get_token(flags.token, c).text, c) != 0)) return null;

            int text = get_token(pattern.token, c).text;
            int end = text_size(text, c), count = 0;
            bool characterClass = false;
            for (int index = 0; index < end; index++)
            {
                int ch = text_byte(text, index, c);
                if (ch == '\\') index++;
                else if (characterClass) characterClass = ch != ']';
                else if (ch == '[') characterClass = true;
                else if (ch == '(')
                {
                    if (index + 1 == end || text_byte(text, index + 1, c) != '?') count++;
                    else if (index + 2 == end || text_byte(text, index + 2, c) != ':') return null;
                }
            }
            return count == 0 ? null : count;
        }
    }

    internal bool SupportsTypedArrayIteration(int id, Node loop, TypeKind element, Compiler c)
    {
        if (loop is not { kind: NodeKind.ForOf, constant: true, left: not 0, third: 0 }) return false;
        int targetId = loop.left;
        var target = get_node(targetId, c);
        if (target.kind == NodeKind.Block)
        {
            targetId = target.children;
            if (targetId == 0) return false;
            target = get_node(targetId, c);
            if (target.next != 0) return false;
        }
        return target is { kind: NodeKind.Variable, symbol: not 0, type: not 0 } &&
            get_type(target.type, c).kind == element && !Captured.Contains(target.symbol) &&
            Declarations.TryGetValue(targetId, out var binding) && binding.Scope == id && !binding.IsVar;
    }

    internal static bool StringArrayArguments(int argument, Compiler c)
    {
        if (argument != 0 && get_node(argument, c) is { next: 0, type: not 0 } first &&
            first.kind != NodeKind.Spread && get_type(first.type, c).kind == TypeKind.Number) return true;
        for (; argument != 0; argument = get_node(argument, c).next)
        {
            var value = get_node(argument, c);
            if (value.kind == NodeKind.Spread || value.kind != NodeKind.Undefined &&
                (value.type == 0 || get_type(value.type, c).kind != TypeKind.String)) return false;
        }
        return true;
    }

    internal static int FillReceiver(Node call, Compiler compiler)
    {
        if (call.kind != NodeKind.Call || call.left == 0) return 0;
        var target = get_node(call.left, compiler);
        if (target.kind != NodeKind.Property || target.right != 0 || target.fourth != 0 ||
            !is_text(target.name, "fill", compiler)) return 0;
        if (call.children != 0)
        {
            var argument = get_node(call.children, compiler);
            if (argument.kind == NodeKind.Spread || argument.next != 0) return 0;
        }
        return target.left;
    }

    internal static int NumericArrayMutationReceiver(Node call, Compiler compiler)
    {
        int fill = FillReceiver(call, compiler);
        if (fill != 0) return fill;
        if (call.kind != NodeKind.Call || call.left == 0) return 0;
        var target = get_node(call.left, compiler);
        return target.kind == NodeKind.Property && target.right == 0 && target.third == 0 && target.fourth == 0 &&
            is_text(target.name, "copyWithin", compiler) ? target.left : 0;
    }

    bool SelectScalarArrayLiteral(int id, TypeKind element, Compiler compiler)
    {
        if (element is not (TypeKind.Number or TypeKind.String) ||
            get_node(id, compiler) is not { kind: NodeKind.Array } literal) return false;
        for (int item = literal.children; item != 0; item = get_node(item, compiler).next)
            if (get_node(item, compiler).kind == NodeKind.Spread) return false;
        (element == TypeKind.Number ? NumericArrayLiterals : StringArrayLiterals).Add(id);
        return true;
    }

    void PlanTypedArrays(Compiler compiler)
    {
        PlanFilledStringMaps(compiler);
        var aliases = new Dictionary<int, List<(int Symbol, string RequiredStorage)>>();
        var pendingInitializers = new List<(int Symbol, int Expression, bool DeclaredStrings)>();
        var pendingStringReassignments = new List<(int Symbol, List<int> Values)>();
        var pendingEmptyArrays = new List<(int Declaration, int Symbol, int Literal)>();
        var uninitializedLocals = new List<(int Symbol, int Declaration)>();
        var typed = new Queue<int>();
        Node N(int id) => get_node(id, compiler);
        var ids = Enumerable.Range(1, compiler.node_store.count());
        ILookup<int, int> indexedNames = null;
        ILookup<int, int> Names() => indexedNames ??= ids.Where(id => N(id).kind == NodeKind.Name &&
            !InUnreferencedLocalFunction(id, compiler)).ToLookup(id => N(id).symbol);
        int[] indexedIncoming = null;
        int[] Incoming() => indexedIncoming ??= MlirPlainClasses.RecordIncomingEdges(compiler);
        bool? eval = null;
        bool HasEval() => eval ??= Names().SelectMany(group => group).Any(id => is_text(N(id).name, "eval", compiler));
        void Record(int symbol, string storage)
        {
            if (TypedArrayBindings.TryAdd(symbol, storage)) typed.Enqueue(symbol);
        }
        foreach (var group in Declarations.GroupBy(entry => entry.Value.Storage.symbol))
        {
            if (group.Count() != 1) continue;
            var (declarationId, binding) = group.Single();
            var declaration = binding.Source;
            if (binding.IsVar || binding.IsParameter || declaration.kind != NodeKind.Variable ||
                declaration.left == 0 || declaration.fourth != 0 ||
                binding.Scope != 0 && Captured.Contains(declaration.symbol))
                continue;
            if (!declaration.constant)
            {
                if (binding.Scope > 0 && declaration is { right: 0, third: 0, children: 0 } &&
                    get_node(declaration.left, compiler) is { kind: NodeKind.Undefined, constant: true } &&
                    IsExplicitUndefined(declaration.left, compiler))
                {
                    uninitializedLocals.Add((declaration.symbol, declarationId));
                    continue;
                }
                if (binding.Scope == 0 || get_type(declaration.type, compiler).kind != TypeKind.Array || HasEval())
                    continue;
                if (!Names()[declaration.symbol].All(read =>
                    Incoming()[read] == 1 && MlirPlainClasses.ReadOnlyUse(read, compiler, Parents, stopAtOuterProperty: true)))
                {
                    if (HasStringArrayElements(declaration, compiler) &&
                        ReassignedStringValues(declarationId, declaration) is { Count: > 1 } values)
                        pendingStringReassignments.Add((declaration.symbol, values));
                    continue;
                }
            }

            int expression = declaration.left;
            var initializer = get_node(expression, compiler);
            if ((binding.Scope != 0 || !Captured.Contains(declaration.symbol)) &&
                compiler.NumberStringArrayLiteralHints.Contains(declarationId) &&
                Incoming()[expression] == 1 && IsNumberStringArrayLiteral(expression, compiler))
            {
                NumberStringArrayLiterals.Add(expression);
                Record(declaration.symbol, NumberStringArrayStorage);
                continue;
            }
            string requiredStorage = null;
            for (int receiver = NumericArrayMutationReceiver(initializer, compiler); receiver != 0;
                receiver = NumericArrayMutationReceiver(initializer, compiler))
            {
                expression = receiver;
                initializer = get_node(expression, compiler);
                requiredStorage = NumericArrayStorage;
            }
            for (int receiver = StringArraySliceReceiver(initializer, compiler); receiver != 0;
                receiver = StringArraySliceReceiver(initializer, compiler))
            {
                if (requiredStorage == NumericArrayStorage) break;
                expression = receiver;
                initializer = get_node(expression, compiler);
                requiredStorage = StringArrayStorage;
            }
            if (initializer.kind == NodeKind.Name)
            {
                if (!aliases.TryGetValue(initializer.symbol, out var destinations))
                    aliases.Add(initializer.symbol, destinations = []);
                destinations.Add((declaration.symbol, requiredStorage));
                continue;
            }
            var type = get_type(declaration.type, compiler);
            if (requiredStorage != NumericArrayStorage && type.kind == TypeKind.Array &&
                initializer is { kind: NodeKind.Assert, constant: true, left: not 0 } &&
                N(initializer.left) is { kind: NodeKind.Array, children: not 0 } literal &&
                Incoming()[expression] == 1 && Incoming()[initializer.left] == 1 &&
                ConstStringElements(literal.children))
            {
                StringArrayLiterals.Add(initializer.left);
                OwnedArrayAssertions.Add(expression);
                Record(declaration.symbol, StringArrayStorage);
                continue;
            }
            TypeKind element = type.kind == TypeKind.Array && type.element != 0
                ? get_type(type.element, compiler).kind : TypeKind.Any;
            bool numeric = requiredStorage != StringArrayStorage && element == TypeKind.Number;
            bool strings = requiredStorage != NumericArrayStorage && element == TypeKind.String;
            bool inferStrings = requiredStorage != NumericArrayStorage && PlainClasses.HasClassArrayMethods &&
                type.kind == TypeKind.Array && element == TypeKind.Any;
            string storage = numeric ? NumericArrayStorage : StringArrayStorage;
            if (requiredStorage == null && binding.Scope > 0 && declaration.constant &&
                element == TypeKind.Any && initializer is { kind: NodeKind.Array, children: 0 } &&
                Incoming()[expression] == 1)
            {
                if (InferEmptyNumericArray(declarationId, declaration.symbol))
                {
                    NumericArrayLiterals.Add(expression);
                    Record(declaration.symbol, NumericArrayStorage);
                    continue;
                }
                if (InferEmptyStringArray(declarationId, declaration.symbol))
                {
                    StringArrayLiterals.Add(expression);
                    Record(declaration.symbol, StringArrayStorage);
                    continue;
                }
                if (PlainClasses.HasClassArrayMethods)
                    pendingEmptyArrays.Add((declarationId, declaration.symbol, expression));
            }
            if ((strings || inferStrings) && IsTypedStringArrayExpression(expression, compiler, requirePresent: inferStrings))
            {
                Record(declaration.symbol, storage);
                continue;
            }
            if ((strings || inferStrings) && initializer.kind is NodeKind.Call or NodeKind.Conditional or NodeKind.Binary)
                pendingInitializers.Add((declaration.symbol, expression, strings));
            // The owned-array pass proves the source before the emitter accepts this call.
            if (numeric && ArrayFromSource(initializer, compiler) != 0)
            {
                Record(declaration.symbol, storage);
                continue;
            }
            if (inferStrings && HasStringArrayLiteralEvidence(expression))
            {
                StringArrayLiterals.Add(expression);
                Record(declaration.symbol, StringArrayStorage);
                continue;
            }
            if (SelectScalarArrayLiteral(expression, numeric || strings ? element : TypeKind.Any, compiler))
            {
                Record(declaration.symbol, storage);
                continue;
            }
            if ((numeric || strings) && initializer.kind is (NodeKind.Construct or NodeKind.Call) && initializer.left != 0)
            {
                var target = get_node(initializer.left, compiler);
                if (target.kind == NodeKind.BuiltinNamespace &&
                    is_text(get_token(target.token, compiler).text, "Array", compiler))
                {
                    if (numeric && initializer.children != 0)
                    {
                        var size = get_node(initializer.children, compiler);
                        if (size.kind == NodeKind.Spread || size.next != 0 || size.kind != NodeKind.Undefined &&
                            get_type(size.type, compiler).kind != TypeKind.Number) continue;
                    }
                    if (strings && !StringArrayArguments(initializer.children, compiler)) continue;
                    (numeric ? NumericArrayConstructions : StringArrayConstructions).Add(expression);
                    Record(declaration.symbol, storage);
                    continue;
                }
            }
            if (requiredStorage != null) continue;
            if (initializer.kind != NodeKind.Construct || initializer.left == 0) continue;
            var constructor = get_node(initializer.left, compiler);
            if (constructor.kind != NodeKind.BuiltinNamespace ||
                !is_text(get_token(constructor.token, compiler).text, "Uint32Array", compiler))
                continue;

            int length = 0;
            if (initializer.children != 0)
            {
                var size = get_node(initializer.children, compiler);
                if (size.next != 0 || size.kind == NodeKind.Spread) continue;
                if (size.kind != NodeKind.Number)
                {
                    if (get_type(size.type, compiler).kind != TypeKind.Number) continue;
                    ComputedUint32Constructions.Add(declaration.left);
                    Record(declaration.symbol, Uint32ArrayStorage);
                    continue;
                }
                double value = number(get_token(size.token, compiler).text, compiler);
                if (!double.IsFinite(value) || value < 0 || value > int.MaxValue || Math.Truncate(value) != value)
                {
                    ComputedUint32Constructions.Add(declaration.left);
                    Record(declaration.symbol, Uint32ArrayStorage);
                    continue;
                }
                length = (int)value;
            }
            Uint32Constructions.TryAdd(declaration.left, length);
            Record(declaration.symbol, Uint32ArrayStorage);
        }
        if (PlainClasses.HasClassArrayMethods)
            foreach (int source in aliases.Keys)
                if (TypedArrayBindings.ContainsKey(source) && !NullableStringRowBindings.Contains(source))
                    typed.Enqueue(source);
        PropagateAliases();
        bool canReturnStrings = PlainClasses.HasClassArrayMethods ||
            RootFunctions.Values.Any(function => HasStringArrayElements(function, compiler)) ||
            ModuleArrows.Values.Any(arrow => HasStringArrayElements(arrow.Function, compiler)) ||
            ImmediateArrows.Values.Any(arrow => HasStringArrayElements(arrow.Function, compiler));
        if (!canReturnStrings && pendingInitializers.Count == 0 && uninitializedLocals.Count == 0 &&
            pendingStringReassignments.Count == 0) return;

        var names = Names();
        if (HasEval()) return;
        var incoming = Incoming();
        var optionalLocals = new List<(int Symbol, int[] Writes)>();
        foreach (var (symbol, declaration) in uninitializedLocals)
            if (OptionalLocalWrites(symbol, declaration) is { Length: > 0 } writes)
                optionalLocals.Add((symbol, writes));
        var classSites = PlainClasses.HasClassArrayMethods
            ? PlainClasses.ClosedClassCallSites(compiler, this, names, incoming).ToArray() : [];
        var pending = new List<(MlirPlainClasses.RootCallSites Sites, int[] Exits, bool DeclaredStrings)>();
        if (canReturnStrings)
        {
            var functionValues = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
            var returns = ids.Where(id => N(id).kind == NodeKind.Return).ToLookup(ReturnOwner);
            foreach (var sites in MlirPlainClasses.FindRootCallSites(compiler, this, names, functionValues, incoming,
                includeFixedFunctionFields: true).Concat(classSites))
            {
                var function = sites.Function;
                bool declaredStrings = HasStringArrayElements(function, compiler);
                bool genericClassArray = sites.Calls.Length != 0 && PlainClasses.ClassMethodCalls.Contains(sites.Calls[0]) &&
                    function.type != 0 && get_type(function.type, compiler) is { kind: TypeKind.Array, element: not 0 } array &&
                    get_type(array.element, compiler).kind == TypeKind.Any;
                if ((!declaredStrings && !genericClassArray) || OwnedArrayReturns.ContainsKey(function.symbol) ||
                    PlainClasses.ListResults.ContainsKey(function.symbol) ||
                    !MlirPlainClasses.AlwaysReturnsOrThrows(function.left, compiler)) continue;
                int owner = get_symbol(function.symbol, compiler).function;
                var exits = returns[owner].ToArray();
                if (exits.Length == 0 || exits.Any(exit => !OrdinaryReturn(exit, owner))) continue;
                pending.Add((sites, exits.Select(exit => N(exit).left).ToArray(), declaredStrings));
            }
        }

        bool changed;
        do
        {
            changed = false;
            if (classSites.Length != 0)
            {
                var parameters = FindLocalArrayParameters(compiler, classSites, inferStrings: true,
                    allowCaptured: true, names: names, incoming: incoming);
                PublishArrayParameters(parameters);
                foreach (int symbol in parameters.Keys) typed.Enqueue(symbol);
                PropagateAliases();
                changed = parameters.Count != 0;
            }
            for (int i = pendingEmptyArrays.Count - 1; i >= 0; i--)
            {
                var (declaration, symbol, literal) = pendingEmptyArrays[i];
                if (!InferEmptyStringArray(declaration, symbol)) continue;
                StringArrayLiterals.Add(literal);
                Record(symbol, StringArrayStorage);
                PropagateAliases();
                pendingEmptyArrays.RemoveAt(i);
                changed = true;
            }
            for (int i = pendingInitializers.Count - 1; i >= 0; i--)
            {
                var (symbol, expression, declaredStrings) = pendingInitializers[i];
                if (declaredStrings ? !SelectStringArrayValues([expression]) :
                    !IsTypedStringArrayExpression(expression, compiler, requirePresent: true)) continue;
                Record(symbol, StringArrayStorage);
                PropagateAliases();
                pendingInitializers.RemoveAt(i);
                changed = true;
            }
            for (int i = pendingStringReassignments.Count - 1; i >= 0; i--)
            {
                var (symbol, values) = pendingStringReassignments[i];
                if (!SelectStringArrayValues(values, self: symbol)) continue;
                Record(symbol, StringArrayStorage);
                PropagateAliases();
                pendingStringReassignments.RemoveAt(i);
                changed = true;
            }
            for (int i = pending.Count - 1; i >= 0; i--)
            {
                var (sites, exits, declaredStrings) = pending[i];
                if (!declaredStrings && !exits.All(exit => IsTypedStringArrayExpression(exit, compiler, requirePresent: true) ||
                    HasStringArrayLiteralEvidence(exit))) continue;
                if (!SelectStringArrayValues(exits)) continue;
                OwnedArrayReturns.Add(sites.Function.symbol, StringArrayStorage);
                stringArrayCalls.UnionWith(sites.Calls);
                pending.RemoveAt(i);
                changed = true;
            }
            for (int i = optionalLocals.Count - 1; i >= 0; i--)
            {
                var (symbol, writes) = optionalLocals[i];
                if (TypedArrayBindings.ContainsKey(symbol) || !SelectStringArrayValues(writes)) continue;
                TypedArrayBindings.Add(symbol, StringArrayStorage);
                OptionalStringArrayLocals.Add(symbol);
                NullableStringRowBindings.Add(symbol);
                OptionalStringArrayDenseInputs.Add(symbol, writes);
                optionalLocals.RemoveAt(i);
                changed = true;
            }
        } while (changed);

        List<int> ReassignedStringValues(int declarationId, Node declaration)
        {
            var values = new List<int> { declaration.left };
            var edges = Incoming();
            foreach (int reference in Names()[declaration.symbol])
            {
                // A self-derived replacement can use the storage proved by the
                // initializer only after that initializer has completed.
                if (!BindingPrecedes(declarationId, reference, edges, compiler)) return null;
                if (MlirPlainClasses.ReadOnlyUse(reference, compiler, Parents, stopAtOuterProperty: true)) continue;
                int parent = Parents.at(reference);
                var assignment = N(parent);
                if (edges[parent] != 1 || !PlainAssignment(assignment, compiler) || assignment.left != reference)
                    return null;
                values.Add(assignment.right);
            }
            return values;
        }

        int[] OptionalLocalWrites(int symbol, int declaration)
        {
            var writes = new List<int>();
            var forEachCalls = new List<int>();
            foreach (int read in names[symbol])
            {
                if (!BindingPrecedes(declaration, read, incoming, compiler)) return null;
                int parent = Parents.at(read);
                var node = N(parent);
                if (node.kind == NodeKind.ForOf && node.right == read &&
                    SupportsTypedArrayIteration(parent, node, TypeKind.String, compiler)) continue;
                if (node.left != read || node.third != 0 || node.fourth != 0 || node.children != 0) return null;
                if (node.kind == NodeKind.Assign && node.right != 0 && IsExpressionStatement(parent) &&
                    (PlainAssignment(node, compiler) || is_text(get_token(node.token, compiler).text, "??=", compiler)))
                {
                    writes.Add(node.right);
                    continue;
                }
                int callId = Parents.at(parent);
                if (node.kind == NodeKind.Property && node.right == 0 &&
                    incoming[read] == 1 && incoming[parent] == 1 && callId != 0 &&
                    incoming[callId] == 1 && MethodReceiver(N(callId), "forEach", compiler) == read)
                {
                    forEachCalls.Add(callId);
                    continue;
                }
                if (!MlirPlainClasses.ReadOnlyUse(parent, compiler, Parents)) return null;
                if (node.kind == NodeKind.Property && node.right == 0 && is_text(node.name, "length", compiler)) continue;
                if (node.kind == NodeKind.Index && node.right != 0 && N(node.right).type != 0 &&
                    get_type(N(node.right).type, compiler).kind == TypeKind.Number) continue;
                return null;
            }
            OptionalStringArrayForEachCalls.UnionWith(forEachCalls);
            return writes.ToArray();
        }

        bool IsExpressionStatement(int id) =>
            N(Parents.at(id)) is { kind: NodeKind.Expression } statement && statement.left == id;

        bool ConstStringElements(int element)
        {
            for (; element != 0; element = N(element).next)
                if (N(element).kind != NodeKind.String || Incoming()[element] != 1)
                    return false;
            return true;
        }

        bool SelectStringArrayValues(IEnumerable<int> roots, int self = 0)
        {
            var work = new Stack<int>(roots);
            var literals = new List<int>();
            var conditionals = new List<int>();
            var fallbacks = new List<int>();
            while (work.TryPop(out int id))
            {
                if (IsTypedStringArrayExpression(id, compiler, requirePresent: true)) continue;
                var node = N(id);
                if (incoming[id] != 1) return false;
                if (self != 0 && node.kind == NodeKind.Name && node.symbol == self) continue;
                if (node is { kind: NodeKind.Binary, left: not 0, right: not 0,
                        third: 0, fourth: 0, children: 0 } &&
                    is_text(get_token(node.token, compiler).text, "||", compiler) &&
                    ProvisionalGlobalRegExpMatches.ContainsKey(node.left) &&
                    incoming[node.left] == 1 && incoming[node.right] == 1 &&
                    N(node.right) is { kind: NodeKind.Array, children: 0 })
                {
                    literals.Add(node.right);
                    fallbacks.Add(id);
                    continue;
                }
                if (node is { kind: NodeKind.Conditional, left: not 0, right: not 0, third: not 0, fourth: 0, children: 0 })
                {
                    conditionals.Add(id);
                    work.Push(node.right);
                    work.Push(node.third);
                    continue;
                }
                int receiver = StringArraySliceReceiver(node, compiler);
                if (receiver != 0)
                {
                    work.Push(receiver);
                    continue;
                }
                if (node.kind != NodeKind.Array) return false;
                for (int element = node.children; element != 0; element = N(element).next)
                {
                    var value = N(element);
                    if (value.kind == NodeKind.Spread || value.kind != NodeKind.Undefined &&
                        (value.type == 0 || get_type(value.type, compiler).kind != TypeKind.String)) return false;
                }
                literals.Add(id);
            }
            StringArrayLiterals.UnionWith(literals);
            stringArrayConditionals.UnionWith(conditionals);
            StringArrayFallbacks.UnionWith(fallbacks);
            return true;
        }

        void PropagateAliases()
        {
            while (typed.TryDequeue(out int symbol))
                if (aliases.TryGetValue(symbol, out var destinations))
                    foreach (var (destination, requiredStorage) in destinations)
                        if (requiredStorage == null || TypedArrayBindings[symbol] == requiredStorage)
                            Record(destination, TypedArrayBindings[symbol]);
        }

        int ReturnOwner(int id)
        {
            for (int parent = Parents.at(id); parent != 0; parent = Parents.at(parent))
                if (N(parent).kind == NodeKind.Function) return parent;
            return 0;
        }

        bool OrdinaryReturn(int id, int owner)
        {
            if (N(id).left == 0 || incoming[N(id).left] != 1) return false;
            for (int parent = Parents.at(id); parent != owner; parent = Parents.at(parent))
                if (N(parent).kind == NodeKind.Try) return false;
            return true;
        }

        bool InferEmptyStringArray(int declaration, int symbol)
        {
            if (HasEval()) return false;
            var incoming = Incoming();
            bool hasStringPush = false;
            foreach (int read in Names()[symbol])
            {
                int parent = Parents.at(read);
                var use = N(parent);
                if (incoming[read] != 1 || incoming[parent] != 1 || use.left != read ||
                    ReturnOwner(read) != ReturnOwner(declaration) ||
                    !BindingPrecedes(declaration, read, incoming, compiler)) return false;
                if (use.kind == NodeKind.Return) continue;
                if (use is { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } &&
                    N(use.right).type != 0 && get_type(N(use.right).type, compiler).kind == TypeKind.Number)
                    continue; // Typed read and write emission still check the value representation.
                if (use is not { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 })
                    return false;
                if (is_text(use.name, "length", compiler) && MlirPlainClasses.ReadOnlyUse(parent, compiler, Parents))
                    continue;
                int callId = Parents.at(parent);
                var call = N(callId);
                if (incoming[callId] != 1 || call.left != parent) return false;
                if (MethodReceiver(call, "join", compiler) == read) continue;
                if (MethodReceiver(call, "push", compiler) != read) return false;
                for (int argument = call.children; argument != 0; argument = N(argument).next)
                {
                    var value = N(argument);
                    if (value.kind == NodeKind.Undefined) continue;
                    if (value.kind == NodeKind.Spread || !IsStringElement(value))
                        return false;
                    hasStringPush = true;
                }
            }
            return hasStringPush;
        }

        bool InferEmptyNumericArray(int declaration, int symbol)
        {
            if (HasEval()) return false;
            var incoming = Incoming();
            bool hasNumericWrite = false;
            foreach (int read in Names()[symbol])
            {
                int parent = Parents.at(read);
                var use = N(parent);
                if (incoming[read] != 1 || incoming[parent] != 1 || use.left != read ||
                    ReturnOwner(read) != ReturnOwner(declaration) ||
                    !BindingPrecedes(declaration, read, incoming, compiler)) return false;
                if (use is { kind: NodeKind.Property, name: not 0, right: 0, third: 0, fourth: 0, children: 0 } &&
                    is_text(use.name, "length", compiler) &&
                    MlirPlainClasses.ReadOnlyUse(parent, compiler, Parents)) continue;
                if (use is not { kind: NodeKind.Index, right: not 0, third: 0, fourth: 0, children: 0 } ||
                    N(use.right).type == 0 || get_type(N(use.right).type, compiler).kind != TypeKind.Number)
                    return false;
                int outer = Parents.at(parent);
                var operation = N(outer);
                if (outer != 0 && operation.left == parent && operation.kind == NodeKind.Assign)
                {
                    if (incoming[outer] != 1 || operation.right == 0 ||
                        N(operation.right).type == 0 ||
                        get_type(N(operation.right).type, compiler).kind != TypeKind.Number ||
                        !NumericArrayAssignment(operation)) return false;
                    hasNumericWrite = true;
                }
                else if (!MlirPlainClasses.ReadOnlyUse(parent, compiler, Parents)) return false;
            }
            return hasNumericWrite;
        }

        bool NumericArrayAssignment(Node assignment)
        {
            int op = get_token(assignment.token, compiler).text;
            return is_text(op, "=", compiler) || is_text(op, "-=", compiler) ||
                is_text(op, "*=", compiler) || is_text(op, "/=", compiler) ||
                is_text(op, "%=", compiler) || is_text(op, "**=", compiler) ||
                is_text(op, "&=", compiler) || is_text(op, "|=", compiler) ||
                is_text(op, "^=", compiler) || is_text(op, "<<=", compiler) ||
                is_text(op, ">>=", compiler) || is_text(op, ">>>=", compiler);
        }

        bool IsStringElement(Node value) =>
            value.type != 0 && get_type(value.type, compiler).kind == TypeKind.String ||
            PlainClasses.HasClassArrayMethods &&
            value is { kind: NodeKind.Index, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } &&
            N(value.right).type != 0 && get_type(N(value.right).type, compiler).kind == TypeKind.Number &&
            IsTypedStringArrayExpression(value.left, compiler);

        bool HasStringArrayLiteralEvidence(int id) =>
            N(id) is { kind: NodeKind.Array, children: not 0 } literal && Incoming()[id] == 1 &&
            ScalarArrayLiteral(id, TypeKind.String, compiler) &&
            MlirPlainClasses.CallbackNodes(compiler, literal.children).Any(item => N(item).kind != NodeKind.Undefined);
    }
}

internal sealed partial class MlirFrontend
{
    const string Uint32ArrayStorage = MlirCapturePlan.Uint32ArrayStorage;
    const string NumericArrayStorage = MlirCapturePlan.NumericArrayStorage;
    const string BitArrayStorage = MlirCapturePlan.BitArrayStorage;
    const string StringArrayStorage = MlirCapturePlan.StringArrayStorage;
    const string RegExpArrayStorage = MlirCapturePlan.RegExpArrayStorage;
    static bool IsTypedArray(string storage) => storage is Uint32ArrayStorage or NumericArrayStorage or BitArrayStorage or StringArrayStorage or RegExpArrayStorage ||
        MlirCapturePlan.OwnedIntegerStorage(storage) || MlirCapturePlan.ArrayViewStorage(storage);

    sealed partial class Body
    {
        void EmitTypedArrayForOf(int id, Node loop, Node target, Value array, Action<Value> bind, bool vector, bool ownKeys)
        {
            bool records = owner.captures.PlainClasses.RecordListIterations.Contains(id);
            bool mixed = owner.captures.NumberStringIterations.Contains(id);
            bool rawMixed = mixed && array.Type == MlirCapturePlan.RawNumberStringArrayStorage;
            bool rows = array.Type == MlirCapturePlan.StringRowListStorage;
            bool strings = array.Type == StringArrayStorage;
            if (strings)
                array = Call("__tsnet_require_string_array_iterable", StringArrayStorage, array);
            if (records) Effect("__tsnet_require_iterable_value", Not(RecordsEqual(array, MissingRecord(array.Type))));
            bool integerIndex = vector || records || rows || strings || rawMixed;
            string indexType = integerIndex ? "i32" : "f64";
            string check = Label(), body = Label(), step = Label(), done = Label();
            string index = "%v" + nextValue++;
            var zero = integerIndex ? Integer(0) : Constant(0);
            Jump($"{check}({zero.Name} : {indexType})");
            Mark($"{check}({index}: {indexType})");
            // Array iteration observes growth after it has started.
            Value length = vector ? VectorLength(array) : records ? ClrListSize(array) : array.Type switch
            {
                MlirCapturePlan.StringRowListStorage => ClrListSize(array),
                StringArrayStorage => Call("__tsnet_string_array_iteration_length", "i32", array),
                MlirCapturePlan.RawNumberStringArrayStorage => RawNumberStringArraySize(array),
                NumberStringArrayStorage => Call("__tsnet_number_string_array_length", "f64", array),
                _ => TypedArrayRead(new(array, default, false), loop)
            };
            var more = integerIndex ? Instruction($"arith.cmpi {(strings ? "ult" : "slt")}, {index}, {length.Name} : i32", "i1") :
                Instruction($"arith.cmpf olt, {index}, {length.Name} : f64", "i1");
            Line($"cf.cond_br {more.Name}, ^{body}, ^{done}");
            Mark(body);
            string element = records ? owner.StorageType(target) : StringArrayStorage;
            Value value = vector ? VectorItem(array, new(index, "i32"), target)
                : rawMixed ? RawNumberStringArrayRead(array, index)
                : mixed ? Call("__tsnet_number_string_read_iteration", PrimitiveValueStorage, array, new(index, "f64"))
                : records || rows
                ? Instruction($"\"tsnet.clr_list_read\"({array.Name}, {index}) : ({array.Type}, i32) -> {element}", element)
                : strings ? Unpack(Call("__tsnet_read_string_array_iteration", "!tsnet.optional_string", array, new(index, "i32")))
                : TypedArrayRead(new(array, new(index, "f64"), true), loop);
            // A private snapshot of own keys contains a string at every index.
            if (ownKeys) value = value with { Defined = null };
            if (mixed)
            {
                packedValues.Add(target.symbol, value);
                initialized.Add(target.symbol);
            }
            else bind(value);
            loops.Add(id, (done, step));
            Statement(loop.fourth);
            if (mixed) packedValues.Remove(target.symbol);
            if (!terminated) Jump(step);
            Mark(step);
            var one = integerIndex ? Integer(1) : Constant(1);
            var next = Instruction($"arith.{(integerIndex ? "addi" : "addf")} {index}, {one.Name} : {indexType}", indexType);
            Jump($"{check}({next.Name} : {indexType})");
            Mark(done);
            loops.Remove(id);
            breakEdges.Remove(id);
        }

        Reference TypedArrayReference(Value array, Node node, bool deferLengthCheck = false)
        {
            if (node.kind == NodeKind.Index)
            {
                var source = N(node.right);
                Value key;
                if ((array.Type is StringArrayStorage or RegExpArrayStorage || MlirCapturePlan.OwnedIntegerStorage(array.Type) ||
                    MlirCapturePlan.ArrayViewStorage(array.Type)) &&
                    source.kind == NodeKind.Undefined)
                {
                    if (source.left != 0) Expression(source.left);
                    key = Constant(0) with { Defined = Boolean(false).Name };
                }
                else key = Expression(node.right);
                if (key.Type != "f64" && !key.Missing)
                    throw RejectTyped(node, "This array requires a numeric index");
                key = Convert(key, "f64", node);
                if (CanBeMissingStringRow(array, node.left))
                    array = Call("__tsnet_require_string_array_index", StringArrayStorage, array, Pack(key));
                if (owner.captures.GuardedOwnedArrayReads.ContainsKey(node.left))
                    array = Call(array.Type == ByteViewStorage ? "__tsnet_require_byte_view_index"
                        : $"__tsnet_require_{IntegerArrayFamily(array.Type)}_array_index", array.Type, array, Pack(key));
                return new(array, key, true);
            }
            if (node.kind == NodeKind.Property && node.right == 0 && node.fourth == 0 && owner.Text(node.name) == "length")
                return new(deferLengthCheck ? array : CheckStringRow(array, node.left, "length"), default, false);
            throw RejectTyped(node, "This array property requires the compatibility path");
        }

        Value TypedArrayRead(Reference reference, Node node)
        {
            if (!reference.Numeric && owner.captures.GuardedOwnedArrayReads.ContainsKey(node.left))
                return Call(reference.Receiver.Type == ByteViewStorage ? "__tsnet_checked_byte_view_length"
                    : $"__tsnet_checked_{IntegerArrayFamily(reference.Receiver.Type)}_array_length", "f64", reference.Receiver);
            if (MlirCapturePlan.ArrayViewStorage(reference.Receiver.Type))
            {
                string viewFamily = ViewFamily(reference.Receiver.Type);
                return reference.Numeric
                    ? Unpack(Call($"__tsnet_read_{viewFamily}_view", "!tsnet.number", reference.Receiver, NumericValue(reference.Key, node)))
                    : Call($"__tsnet_{viewFamily}_view_length", "f64", reference.Receiver);
            }
            if (reference.Receiver.Type == RegExpArrayStorage)
                return reference.Numeric
                    ? Call("__tsnet_regexp_array_read", MlirCapturePlan.RegExpStorage, reference.Receiver, Pack(reference.Key))
                    : Call("__tsnet_regexp_array_length", "f64", reference.Receiver);
            if (reference.Receiver.Type == StringArrayStorage)
            {
                if (!reference.Numeric) return Call("__tsnet_string_array_length", "f64", reference.Receiver);
                var element = Unpack(Call("__tsnet_read_string_array", "!tsnet.optional_string", reference.Receiver, Pack(reference.Key)));
                return owner.captures.BoundedStringArrayReads.Contains(node.left) ? element with { Defined = null } : element;
            }
            if (reference.Receiver.Type == NumericArrayStorage)
                return reference.Numeric
                    ? Unpack(Call("__tsnet_read_numeric_array", "!tsnet.number", reference.Receiver, Pack(reference.Key)))
                    : Call("__tsnet_numeric_array_length", "f64", reference.Receiver);
            if (reference.Receiver.Type == BitArrayStorage)
                return reference.Numeric
                    ? FromInt32(ReadBitArrayBits(reference), false)
                    : Call("__tsnet_bit_array_length", "f64", reference.Receiver);
            if (reference.Receiver.Type == MlirCapturePlan.Uint8ArrayStorage)
                return reference.Numeric
                    ? Unpack(Call("__tsnet_uint8_read", "!tsnet.number", reference.Receiver, NumericValue(reference.Key, node)))
                    : Call("__tsnet_uint8_array_length", "f64", reference.Receiver);
            string family = IntegerArrayFamily(reference.Receiver.Type);
            return reference.Numeric
                ? Unpack(Call($"__tsnet_read_{family}_array", "!tsnet.number", reference.Receiver, NumericValue(reference.Key, node)))
                : Call($"__tsnet_{family}_array_length", "f64", reference.Receiver);
        }

        Value ReadUint32Bits(Reference reference, Node node)
        {
            var key = reference.Key;
            var bits = key.Defined == null && key.Int32Source != null
                ? Call("__tsnet_read_uint32_bits_at", "i32", reference.Receiver, new(key.Int32Source, "i32"))
                : Call("__tsnet_read_uint32_bits", "i32", reference.Receiver, NumericValue(key, node));
            return FromInt32(bits, false);
        }

        Value ReadBitArrayBits(Reference reference)
        {
            var key = reference.Key;
            return key.Defined == null && key.Int32Source != null && !key.Int32Unsigned
                ? Call("__tsnet_read_bit_array_at", "i32", reference.Receiver, new(key.Int32Source, "i32"))
                : Call("__tsnet_read_bit_array", "i32", reference.Receiver, Pack(key));
        }

        bool TryReadBitwiseArrayOperand(Node node, out Value result)
        {
            result = default;
            if (node is not { kind: NodeKind.Index, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 })
                return false;
            string storage = owner.captures.OwnedArrayValueStorage(node.left, C);
            if (storage == null && N(node.left) is { kind: NodeKind.Name } array &&
                owner.captures.TypedArrayBindings.GetValueOrDefault(array.symbol) is Uint32ArrayStorage or BitArrayStorage)
                storage = owner.captures.TypedArrayBindings[array.symbol];
            if (storage != ByteViewStorage && IsTypedByteRead(node, bitwise: true))
            {
                result = ReadTypedByte(node, integer: true);
                return true;
            }
            if (storage is not (ByteViewStorage or MlirCapturePlan.Int32ArrayStorage or MlirCapturePlan.Uint16ArrayStorage or Uint32ArrayStorage or BitArrayStorage))
                return false;

            var reference = TypedArrayReference(Expect(Expression(node.left), storage, node), node);
            if (storage == Uint32ArrayStorage)
            {
                result = ReadUint32Bits(reference, node);
                return true;
            }
            if (storage == BitArrayStorage)
            {
                result = FromInt32(ReadBitArrayBits(reference), false);
                return true;
            }
            string family = storage == ByteViewStorage ? "byte_view" : IntegerArrayFamily(storage);
            var key = reference.Key;
            var value = key.Defined == null && key.Int32Source != null
                ? Call($"__tsnet_read_{family}_bits_at", "i32", reference.Receiver, new(key.Int32Source, "i32"))
                : Call($"__tsnet_read_{family}_bits", "i32", reference.Receiver, NumericValue(key, node));
            result = FromInt32(value, false);
            return true;
        }

        static bool CanWriteIntegerBits(Reference reference) => reference.Numeric &&
            reference.Receiver.Type is MlirCapturePlan.Uint16ArrayStorage or MlirCapturePlan.Int32ArrayStorage &&
            reference.Key.Defined == null && reference.Key.Int32Source != null;

        void TypedArrayWrite(Reference reference, Value value, Node node)
        {
            if (!reference.Numeric)
            {
                if (reference.Receiver.Type != StringArrayStorage || value.Type != "f64" || value.Addition != null)
                    throw RejectTyped(node, "This array length assignment requires the compatibility path");
                Effect("__tsnet_set_string_array_length", reference.Receiver, NumericValue(value, node));
                return;
            }
            if (reference.Receiver.Type == RegExpArrayStorage)
            {
                Expect(value, MlirCapturePlan.RegExpStorage, node);
                Effect("__tsnet_regexp_array_write", reference.Receiver, Pack(reference.Key), value);
                return;
            }
            if (reference.Receiver.Type == StringArrayStorage)
            {
                Effect("__tsnet_write_string_array", reference.Receiver, Pack(reference.Key), Pack(StringArrayElement(value, node)));
                return;
            }
            if (reference.Receiver.Type == BitArrayStorage)
            {
                var bitNumber = NumericValue(Convert(value, "f64", node), node);
                var bits = ToInt32(bitNumber);
                var bitKey = reference.Key;
                if (bitKey.Defined == null && bitKey.Int32Source != null && !bitKey.Int32Unsigned)
                    Effect("__tsnet_write_bit_array_at", reference.Receiver, new(bitKey.Int32Source, "i32"), bits);
                else Effect("__tsnet_write_bit_array", reference.Receiver, Pack(bitKey), bits);
                return;
            }
            if (reference.Receiver.Type == Uint32ArrayStorage && reference.Key.Defined == null &&
                value.Defined == null && value.Int32Source != null)
            {
                if (reference.Key.Int32Source != null)
                    Effect("__tsnet_write_uint32_bits_at", reference.Receiver,
                        new(reference.Key.Int32Source, "i32"), new(value.Int32Source, "i32"));
                else
                    Effect("__tsnet_write_uint32_bits", reference.Receiver,
                        reference.Key, new(value.Int32Source, "i32"));
                return;
            }
            if (CanWriteIntegerBits(reference) && value.Defined == null && value.Int32Source != null)
            {
                Effect($"__tsnet_write_{IntegerArrayFamily(reference.Receiver.Type)}_bits_at",
                    reference.Receiver, new(reference.Key.Int32Source, "i32"), new(value.Int32Source, "i32"));
                return;
            }
            var scalar = Convert(value, "f64", node);
            if (reference.Receiver.Type == NumericArrayStorage)
            {
                Effect("__tsnet_write_numeric_array", reference.Receiver, Pack(reference.Key), Pack(scalar));
                return;
            }
            var key = reference.Key;
            if (key.Defined != null)
                key = owner.captures.ArrayUpdatesWithUnobservedMissingKey.Contains(node.left)
                    ? NumericValue(key, node)
                    : Instruction($"\"tsnet.proven_number\"({key.Name}, {key.Defined}) : (f64, i1) -> f64", "f64");
            var number = NumericValue(scalar, node);
            string writer = MlirCapturePlan.ArrayViewStorage(reference.Receiver.Type) ? $"__tsnet_write_{ViewFamily(reference.Receiver.Type)}_view" :
                $"__tsnet_write_{IntegerArrayFamily(reference.Receiver.Type)}_array";
            Effect(writer, reference.Receiver, key, number);
        }

        bool IsNumericArrayExpression(int id)
        {
            for (int receiver = MlirCapturePlan.NumericArrayMutationReceiver(N(id), C); receiver != 0;
                receiver = MlirCapturePlan.NumericArrayMutationReceiver(N(id), C)) id = receiver;
            var node = N(id);
            return owner.captures.NumericArrayConstructions.Contains(id) || owner.captures.NumericArrayLiterals.Contains(id) ||
                owner.captures.ByteArrayToNumbers.Contains(id) ||
                owner.captures.PlainClasses.Reads.GetValueOrDefault(id)?.Storage == NumericArrayStorage ||
                node.kind == NodeKind.Name && owner.captures.TypedArrayBindings.GetValueOrDefault(node.symbol) == NumericArrayStorage;
        }

        Value ArrayJoinSeparator(int first)
        {
            var separator = Text(",");
            for (int argument = first; argument != 0; argument = N(argument).next)
            {
                var source = N(argument);
                if (source.kind == NodeKind.Spread)
                    throw RejectTyped(source, "Spread array arguments require the compatibility path");
                if (source.kind == NodeKind.Undefined)
                {
                    if (source.left != 0) Expression(source.left);
                    continue;
                }
                var value = Expression(argument);
                if (argument != first || value.Missing) continue;
                if (value.Type != "!tsnet.string")
                    throw RejectTyped(source, "Array join requires a string separator");
                separator = value.Defined == null ? value :
                    Instruction($"arith.select {value.Defined}, {value.Name}, {separator.Name} : !tsnet.string", "!tsnet.string");
            }
            return separator;
        }

        bool TryTypedArrayMethodCall(Node call, out Value result)
        {
            result = default;
            if (owner.captures.StringArrayForEachCalls.TryGetValue(call.children, out var forEach))
            {
                result = EmitStringArrayForEach(forEach);
                return true;
            }
            if (owner.captures.StringMaps.TryGetValue(call.children, out var mapping))
            {
                result = EmitStringMap(mapping, owner.captures.RawStringArrayMaps.Contains(call.children));
                return true;
            }
            var target = N(call.left);
            if (target.kind != NodeKind.Property || target.left == 0 || target.right != 0 || target.third != 0 ||
                target.fourth != 0) return false;
            if (owner.captures.PlainClasses.RecordListReverseReceivers.Contains(target.left))
            {
                result = Expression(target.left);
                RequireRecordListReceiver(target.left, result, () => Literal(target.name));
                Line($"\"tsnet.clr_list_reverse\"({result.Name}) : ({result.Type}) -> ()");
                return true;
            }
            if (owner.captures.ByteJoinReceivers.Contains(target.left))
            {
                var bytes = Expression(target.left);
                if (bytes.Type == ByteViewStorage)
                    result = Call("__tsnet_join_byte_view", "!tsnet.string", bytes, ArrayJoinSeparator(call.children));
                else
                {
                    bytes = Expect(bytes, RawByteArray, call);
                    Effect("__tsnet_check_byte_join_receiver", bytes);
                    result = Call("__tsnet_join_byte_array", "!tsnet.string", bytes, ArrayJoinSeparator(call.children));
                }
                return true;
            }
            var sourceArray = N(target.left);
            bool strings = owner.NoDynamic && (IsStringArrayConstruction(target.left, sourceArray) ||
                owner.captures.IsTypedStringArrayExpression(target.left, C));
            if (!strings && !IsNumericArrayExpression(target.left)) return false;
            string method = owner.Text(target.name);
            if (method is not ("push" or "pop" or "join") &&
                !(strings ? method is "slice" or "at" or "shift" or "splice" or "includes"
                    : method == "copyWithin" || owner.NoDynamic && method == "indexOf")) return false;

            var array = CheckStringRow(Expression(target.left), target.left, method);
            if (method == "indexOf")
            {
                var (needle, fromIndex) = BoundedArguments(call.children, call, exactNumbers: true);
                result = Call("__tsnet_index_of_numeric_array", "f64", array, needle, fromIndex);
                return true;
            }
            if (method == "includes")
            {
                int search = call.children;
                int start = search == 0 ? 0 : N(search).next;
                if (search != 0 && N(search).kind == NodeKind.Spread || start != 0 && N(start).kind == NodeKind.Spread)
                    throw RejectTyped(call, "Spread array arguments require the compatibility path");
                var needle = Pack(StringOperand(search));
                var index = Pack(OptionalNumberOperand(start, call));
                EvaluateIgnoredArguments(start == 0 ? 0 : N(start).next);
                result = Call("__tsnet_includes_string_array", "i1", array, needle, index);
                return true;
            }
            if (method == "slice")
            {
                var (start, end) = BoundedArguments(call.children, call);
                result = Call("__tsnet_slice_string_array", StringArrayStorage, array, start, end);
                return true;
            }
            if (method == "shift")
            {
                EvaluateIgnoredArguments(call.children);
                result = Unpack(Call("__tsnet_shift_string_array", "!tsnet.optional_string", array));
                return true;
            }
            if (method is "at" or "splice")
            {
                var argument = call.children == 0 ? default : N(call.children);
                if (argument.kind == NodeKind.Spread || method == "splice" && argument.next != 0)
                    throw RejectTyped(call, "This array call requires the compatibility path");
                var index = Pack(OptionalNumberOperand(call.children, call));
                EvaluateIgnoredArguments(argument.next);
                result = method == "at"
                    ? Unpack(Call("__tsnet_at_string_array", "!tsnet.optional_string", array, index))
                    : Call("__tsnet_splice_string_array_tail", StringArrayStorage, array, index, Boolean(call.children != 0));
                return true;
            }
            string family = strings ? "string" : "numeric";
            if (method == "join")
            {
                result = Call($"__tsnet_join_{family}_array", "!tsnet.string", array, ArrayJoinSeparator(call.children));
                return true;
            }
            var values = new List<Value>();
            for (int argument = call.children; argument != 0; argument = N(argument).next)
            {
                var node = N(argument);
                if (node.kind == NodeKind.Spread) throw RejectTyped(node, "Spread array arguments require the compatibility path");
                var value = strings && method == "push" ? StringArrayElement(argument) : Expression(argument);
                if (method == "push" || method == "copyWithin" && values.Count < 3)
                    values.Add(Pack(strings ? value : Convert(value, "f64", node)));
            }

            if (method == "pop")
                result = Unpack(Call($"__tsnet_pop_{family}_array", strings ? "!tsnet.optional_string" : "!tsnet.number", array));
            else if (method == "copyWithin")
            {
                if (values.Count < 3)
                {
                    var missing = Pack(Constant(0) with { Defined = Boolean(false).Name });
                    while (values.Count < 3) values.Add(missing);
                }
                result = Call("__tsnet_copy_within_numeric_array", NumericArrayStorage, array, values[0], values[1], values[2]);
            }
            else if (values.Count == 1)
                result = Call($"__tsnet_push_{family}_array", "f64", array, values[0]);
            else
            {
                var length = Call($"__tsnet_{family}_array_length", "f64", array);
                for (int i = 0; i < values.Count; i++)
                {
                    var offset = Constant(i);
                    var index = Instruction($"arith.addf {length.Name}, {offset.Name} : f64", "f64");
                    Effect($"__tsnet_write_{family}_array", array, Pack(index), values[i]);
                }
                if (values.Count != 0)
                {
                    var count = Constant(values.Count);
                    length = Instruction($"arith.addf {length.Name}, {count.Name} : f64", "f64");
                    length = Call("__tsnet_check_numeric_array_length", "f64", length);
                }
                result = length;
            }
            return true;
        }

        Value StringArrayElement(Value value, Node node)
        {
            if (value.Type != "!tsnet.string" && !value.Missing && value.Addition == null)
                throw RejectTyped(node, "This string array write requires the compatibility path");
            return Convert(value, "!tsnet.string", node);
        }

        Value StringArrayElement(int id) => N(id) is { kind: NodeKind.Undefined }
            ? StringOperand(id) : StringArrayElement(Expression(id), N(id));

        Value CreateNumericArray(Value length) => Call("__tsnet_new_numeric_array", NumericArrayStorage, Pack(length));

        Value NumericArrayConstructor(Node node) => CreateNumericArray(node.children == 0
            ? Constant(0) : Convert(Expression(node.children), "f64", node));

        Value NumericArrayLiteral(Node node)
        {
            int length = 0;
            for (int item = node.children; item != 0; item = N(item).next) length++;
            var array = CreateNumericArray(Constant(length));
            int index = 0;
            for (int item = node.children; item != 0; item = N(item).next, index++)
            {
                if (N(item) is { kind: NodeKind.Undefined, constant: true }) continue;
                var value = Convert(Expression(item), "f64", N(item));
                Effect("__tsnet_write_numeric_array", array, Pack(Constant(index)), Pack(value));
            }
            return array;
        }
    }
}
