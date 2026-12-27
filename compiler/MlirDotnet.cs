using Tsnet.Mlir;

namespace Tsnet.Compiler;

using static CompilerFunctions;

internal sealed partial class MlirFrontend
{
    readonly Dictionary<string, MlirExternalBinding> clrBindings = [];
    readonly Dictionary<int, string> clrTargets = [];
    readonly Dictionary<DotnetReference, string> implicitOperators = [];
    readonly Dictionary<int, int> clrInitializers = [];
    readonly Dictionary<int, object> exportDefaults = [];
    readonly Dictionary<int, Node> constantDeclarations = [];
    readonly List<MlirConstantExport> clrConstants = [];
    static string NullSymbol(string type) => "__clr_null_" + MlirClrType.ImportIndex(type);
    IReadOnlyDictionary<string, MlirMethodExport> clrExports;

    void DeclareClrCalls(string assemblyName)
    {
        if (Source.DotnetTypes.Count != 0 || Source.DotnetCalls.Count != 0)
        {
            DeclareNull("!tsnet.string");
            clrBindings.Add("__clr_null_or_empty", new("System.Runtime", "System", "String", "IsNullOrEmpty"));
            module.AppendLine("  func.func private @__clr_null_or_empty(!tsnet.string) -> i1");
        }
        DeclareDelegateClasses(assemblyName);
        clrExports = DotnetExports(assemblyName);
        DotnetTypeInstances instances = new(Source.DotnetClasses);
        Dictionary<string, int> argumentIds = new(StringComparer.Ordinal);
        int ArgumentId(string type)
        {
            if (!argumentIds.TryGetValue(type, out int id))
                argumentIds.Add(type, id = argumentIds.Count);
            return id;
        }
        foreach ((int id, (int reference, int local, string[] arguments)) in Source.DotnetCalls)
        {
            if (reference != 0 && Source.DotnetReferences[reference - 1].Literal != null) continue;
            string symbol = $"__clr_{reference}_{local}_" + string.Join("_", arguments.Select(ArgumentId));
            string target = local == 0 ? null : FunctionName(functions[local]);
            DotnetReference import = reference == 0 ? null : Source.DotnetReferences[reference - 1];
            if (Source.DotnetBaseCalls.Contains(id) && import?.Member is not (ClrMember.FieldGet or ClrMember.FieldSet))
            {
                if (import == null || import.Member is not (ClrMember.Constructor or ClrMember.Method or ClrMember.Getter or ClrMember.Setter))
                    throw new CompilationException("Invalid CLR base call");
                if (import.AbstractMember) throw new CompilationException($"No implementation for abstract method {import.Method.Method}");
                import = import with { Member = ClrMember.Base };
                symbol += "_base";
            }
            Node call = get_node(id, Source);
            string parameter = null;
            string receiverSignature = Source.DotnetReceiverTypes.GetValueOrDefault(id);
            int receiverType = Math.Max(MlirClrType.ImportIndex(receiverSignature), MlirClrType.StructIndex(receiverSignature));
            if (import is { StaticAccessor: false, Member: ClrMember.Getter or ClrMember.Setter or ClrMember.Method or ClrMember.FieldGet or ClrMember.FieldSet } &&
                MlirClrType.ImportIndex(import.ClassType) is > 0 and int ownerIndex &&
                Source.DotnetClasses[ownerIndex - 1] is { IsInterface: true } or { Arity: > 0 })
            {
                int receiver = call.kind == NodeKind.Update || call.kind == NodeKind.Assign && call.children == 0
                    ? get_node(call.left, Source).children : call.children;
                Node input = receiver == 0 ? default : get_node(receiver, Source);
                bool dereference = input.kind == NodeKind.Property && Text(input.name) == "value";
                if (dereference) input = get_node(input.left, Source);
                string inputType = input.kind == NodeKind.Name ? Source.DotnetTypes.GetValueOrDefault(input.symbol) : null;
                if (dereference)
                    inputType = MlirClrType.ReferenceElement(inputType) is string element ? MlirClrType.ArrayElementSignature(element) : null;
                if (MlirClrType.IsGenericSlot(receiverSignature)) inputType = receiverSignature;
                if (MlirClrType.StructIndex(receiverSignature) > 0 && Source.DotnetClasses[ownerIndex - 1].IsInterface)
                    parameter = receiverSignature;
                else if (MlirClrType.IsGenericSlot(inputType))
                {
                    MlirClrType owner = Source.DotnetClasses[ownerIndex - 1];
                    if (owner.IsInterface)
                    {
                        parameter = inputType;
                        symbol += "_receiver" + inputType[5..];
                    }
                    if (owner.Arity > 0)
                    {
                        int parent = id;
                        while (parent != 0 && get_node(parent, Source).kind != NodeKind.Function)
                            parent = captures.Parents.at(parent);
                        int caller = parent == 0 ? 0 : get_node(parent, Source).symbol;
                        int[] bounds = DotnetReference.Inherited(Source, caller, inputType);
                        if (bounds.Length == 0) throw Error(call, "Missing CLR generic constraint");
                        receiverType = instances.DeclaringType(bounds, ownerIndex);
                    }
                }
            }
            string delegateType = Source.DotnetDelegates.GetValueOrDefault(id);
            if (delegateType != null) symbol += "_delegate" + MlirClrType.ImportIndex(delegateType);
            if (receiverType != 0) symbol += "_type" + receiverType;
            clrTargets.Add(id, symbol);
            Declare(symbol, import, target, arguments, parameter, receiverType, delegateType);
            if (import?.ImplicitArguments != null && delegateType == null)
            {
                foreach (DotnetReference conversion in import.ImplicitArguments.Values.SelectMany(items => items))
                {
                    string name = $"__implicit_{implicitOperators.Count}";
                    if (implicitOperators.TryAdd(conversion, name)) Declare(name, conversion, null, []);
                }
            }
            if (import?.Initializers == null || Source.DotnetForwardedBaseCalls.Contains(id)) continue;
            int argument = import.Member == ClrMember.Base ? get_node(call.children, Source).next : call.children;
            int fixedCount = import.Method.Parameters.Length - (import.Defaults?.Length ?? 0) - (import.RestElement == null ? 0 : 1);
            for (int i = 0; i < fixedCount && argument != 0; i++) argument = get_node(argument, Source).next;
            if (import.RestElement != null)
                while (argument != 0 && get_node(argument, Source).kind != NodeKind.Object)
                    argument = get_node(argument, Source).next;
            if (argument == 0)
            {
                if (import.RequiredNames.Count != 0) throw Error(call, "Missing required CLR initializer");
                continue;
            }
            Node literal = get_node(argument, Source);
            if (literal.kind != NodeKind.Object || literal.next != 0)
                throw Error(call, "CLR initialization requires a trailing object literal");
            HashSet<string> assigned = [];
            for (int child = literal.children; child != 0; child = get_node(child, Source).next)
            {
                Node entry = get_node(child, Source);
                if (entry is not { kind: NodeKind.Property, name: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0 })
                    throw Error(entry, "CLR initializers require named assignments");
                string name = Text(entry.name);
                if (!assigned.Add(name) || !import.Initializers.TryGetValue(name, out DotnetReference setter))
                    throw Error(entry, $"Invalid CLR initializer member '{name}'");
                Declare($"__init_{child}", setter, null, [], receiverType: receiverType);
            }
            if (!import.RequiredNames.IsSubsetOf(assigned)) throw Error(call, "Missing required CLR initializer members");
            clrInitializers.Add(id, argument);
        }

        Source.DotnetClasses = instances.All();

        void Declare(string symbol, DotnetReference import, string target, string[] arguments, string receiverParameter = null, int receiverType = 0, string delegateType = null)
        {
            if (clrBindings.ContainsKey(symbol)) return;
            if (import is { LocalBody: > 0 }) target = FunctionName(functions[import.LocalBody]);
            MlirMethodExport method = import?.Method ?? clrExports[target];
            if (arguments.Length != method.GenericParameters.Length) throw new CompilationException("Incorrect CLR type argument count");
            MlirClrCall call = new(method, arguments, target, import?.Member ?? ClrMember.Static,
                import?.StaticAccessor == true ? null : import?.ClassType, import?.VolatileAssembly, import?.InitOnlyAssembly, receiverParameter, import?.ReadOnlyReturnAssembly, import?.ZeroInitialize == true);
            if (import == null && method.InstanceType != 0)
                call = call with { Owner = Source.DotnetClasses[method.InstanceType - 1].OwnerName(method.InstanceType), Member = ClrMember.Method };
            int definition = Math.Max(MlirClrType.StructIndex(call.Owner), MlirClrType.ImportIndex(call.Owner));
            if (definition > 0 && Source.DotnetClasses[definition - 1].Arity != 0)
            {
                int owner = instances.DeclaringType([receiverType], definition);
                MlirClrType instance = Source.DotnetClasses[owner - 1];
                call = call with { Owner = instance.OwnerName(owner), TypeArguments = instance.TypeArguments };
            }
            call = instances.Bind(call);
            if (import != null && import.ObjectConversion != ClrObjectConversion.None)
            {
                if (delegateType != null) throw new CompilationException($"Call {method.Method}<T>() directly");
                call = call with { ObjectConversion = import.ObjectConversion };
            }
            if (import?.TypeFromHandle != null)
            {
                if (delegateType != null) throw new CompilationException("Call typeOf<T>() directly");
                call = call with { TypeFromHandle = import.TypeFromHandle };
            }
            if (delegateType != null)
            {
                int index = MlirClrType.ImportIndex(delegateType);
                if (index == 0 || call.StructReceiver || receiverParameter != null ||
                    call.Member is not (ClrMember.Static or ClrMember.Method) || import?.Defaults != null)
                    throw new CompilationException("Expected a CLR static or instance method for delegate construction");
                MlirClrType type = Source.DotnetClasses[index - 1];
                if (!DotnetTypeInstances.MatchesDelegate(instances.DelegateSignature(index, Source.DotnetReferences), call))
                    throw new CompilationException($"Method {method.Method} must match the CLR signature of {type.Name}.Invoke");
                bool virtualTarget = call.HasReceiver && import != null && (import.Virtual ||
                    method.InstanceType != 0 && method.Access != System.Reflection.MethodAttributes.Private);
                call = call with { BoundDelegate = delegateType, VirtualTarget = virtualTarget };
            }
            clrBindings.Add(symbol, new(import?.Assembly ?? "", method.Namespace, method.Type, method.Method) { ClrCall = call });
        }
    }

    void DeclareNull(string type)
    {
        string name = NullSymbol(type);
        if (clrBindings.TryAdd(name, new("Tsnet.Runtime", "", "Js", "MlirNull")))
            module.AppendLine($"  func.func private @{name}() -> {type}");
    }

    void DeclareClrSignature(string symbol, MlirClrCall call)
    {
        string inputs = string.Join(", ", call.Inputs());
        string result = call.Result == "void" ? "" : " -> " + call.Result;
        module.AppendLine($"  func.func private @{symbol}({inputs}){result}");
    }

    string BoxForInterface(string source, string target)
    {
        string symbol = $"__clr_box_{MlirClrType.StructIndex(source)}_{MlirClrType.ImportIndex(target)}";
        if (!clrBindings.ContainsKey(symbol))
        {
            // Boxing creates a distinct mutable object each time. A pure MLIR cast could be shared.
            MlirMethodExport signature = new("", "", "box", [new("value", "!clr.m0")], target, ["T"]);
            MlirClrCall call = new(signature, [source], null)
            {
                ResolvedTypes = new Dictionary<string, string> { ["!clr.m0"] = source },
                ObjectConversion = ClrObjectConversion.Box
            };
            clrBindings.Add(symbol, new("", "", "", "box") { ClrCall = call });
        }
        return symbol;
    }

    readonly Dictionary<string, string> elementAddresses = [];
    string ElementAddress(string vector)
    {
        if (elementAddresses.TryGetValue(vector, out string symbol)) return symbol;
        symbol = $"__clr_element_address_{elementAddresses.Count}";
        elementAddresses.Add(vector, symbol);
        MlirMethodExport signature = new("", "Array", "Address", [new("items", vector), new("index", "i32")], vector[9..^1], []);
        clrBindings.Add(symbol, new("", "", "Array", "Address") { ClrCall = new(signature, [], null, ClrMember.ElementAddress) });
        return symbol;
    }

    string PointerReceiver(string method, string pointer)
    {
        string symbol = method + "_pointer";
        MlirExternalBinding binding = clrBindings[method];
        clrBindings.TryAdd(symbol, binding with { ClrCall = binding.ClrCall with { PointerReceiver = pointer } });
        return symbol;
    }

    string FieldAddress(string getter, bool readOnly)
    {
        string symbol = getter + (readOnly ? "_readonly_address" : "_address");
        MlirExternalBinding binding = clrBindings[getter];
        MlirClrCall call = binding.ClrCall with
        {
            Member = ClrMember.FieldAddress,
            VolatileAssembly = null,
            Definition = binding.ClrCall.Definition with { ReadOnlyReceiver = readOnly, ReadOnlyReturn = readOnly }
        };
        clrBindings.TryAdd(symbol, binding with { ClrCall = call });
        return symbol;
    }

    IReadOnlyDictionary<string, MlirMethodExport> DotnetExports(string assemblyName)
    {
        if (Source.DotnetOwners.Count == 0) return null;
        Dictionary<string, MlirMethodExport> exports = new(StringComparer.Ordinal);
        Dictionary<(int Type, bool Static, string Name), (string Accessor, List<string> Tags)> properties = [];
        foreach ((int symbol, int owner) in Source.DotnetOwners)
        {
            bool constant = constantDeclarations.TryGetValue(symbol, out Node function);
            if (!constant && !functions.TryGetValue(symbol, out function))
                throw new CompilationException("An @dotnet export was removed during compilation");
            if (Source.DotnetMemberBodies.TryGetValue(symbol, out MlirMethodExport instance))
            {
                List<string> propertyTags = null;
                if (instance.Accessor && !instance.Indexer &&
                    (Source.DotnetAttributes.ContainsKey(symbol) || Source.DotnetPropertyAttributes.ContainsKey(symbol)))
                {
                    (int, bool, string) key = (instance.DeclaringType, instance.StaticMember, instance.Method[4..]);
                    if (!properties.TryGetValue(key, out (string Accessor, List<string> Tags) property))
                        properties.Add(key, property = (FunctionName(function), []));
                    propertyTags = property.Tags;
                    if (Source.DotnetPropertyAttributes.TryGetValue(symbol, out string[] direct)) propertyTags.AddRange(direct);
                }
                exports.Add(FunctionName(function), instance with
                {
                    CustomAttributes = Attributes(function, instance.ReceiverCount, instance.Method == ".ctor", propertyTags)
                });
                continue;
            }
            if (owner == 0)
            {
                string target = FunctionName(function);
                int closure = captures.DelegateMethods.TryGetValue(symbol, out int outer) ? delegateClasses[outer] : 0;
                string container = closure == 0 ? "Program" : Source.DotnetClasses[closure - 1].Name;
                exports.Add(target, new("", container, target, ParametersOf(function), SignatureType(symbol), [])
                    { Access = System.Reflection.MethodAttributes.Assembly, DeclaringType = closure });
                continue;
            }
            string name = Text(function.name);
            string qualified = Text(owner);
            int separatorIndex = qualified.LastIndexOfAny([' ', '\t', '\r', '\n']);
            bool extension = separatorIndex > 0 && qualified[(separatorIndex + 1)..] == "extension";
            if (extension) qualified = qualified[..separatorIndex].TrimEnd();
            bool useFileName = qualified.Length == 0;
            if (useFileName)
            {
                string file = Path.GetFileNameWithoutExtension(Text(CompilerFunctions.get_token(function.token, Source).file));
                if (file.Length == 0) throw Error(function, "Specify @dotnet Namespace.Class for an unnamed file");
                qualified = assemblyName + "." + char.ToUpperInvariant(file[0]) + file[1..];
            }
            int separator = qualified.LastIndexOf('.');
            string space = separator < 0 ? "" : qualified[..separator];
            string type = qualified[(separator + 1)..];
            if (!DotnetReference.Identifier(name) || (separator >= 0 && !space.Split('.').All(DotnetReference.Identifier)) ||
                !type.Split('+').All(DotnetReference.Identifier) || (useFileName && type.Contains('+')) ||
                (space.Length == 0 && (type == "Program" || type.StartsWith("Program+", StringComparison.Ordinal))))
                throw Error(function, $"Invalid CLR name '{qualified}.{name}'. Specify @dotnet Namespace.Class");
            if (constant)
            {
                if (extension) throw Error(function, "Only CLR methods can be extensions");
                clrConstants.Add(new(space, type, name, SignatureType(symbol), ScalarLiteral(function, field: true)));
                continue;
            }
            MlirExportParameter[] inputs = ParametersOf(function);
            if (extension && (inputs.Length == 0 || type.Contains('+')))
                throw Error(function, "A CLR extension requires a receiver parameter and a top-level class");
            if (extension && inputs[0].Default != null) throw Error(function, "An extension receiver cannot have a default");
            exports.Add(FunctionName(function), new MlirMethodExport(
                space, type, name, inputs, SignatureType(symbol),
                Source.DotnetGenerics.GetValueOrDefault(symbol, []).Select(Text).ToArray(), extension,
                Source.DotnetBounds.GetValueOrDefault(symbol),
                Source.DotnetDirections.GetValueOrDefault(symbol) == System.Reflection.ParameterAttributes.In)
                { ReturnNullability = Source.DotnetNullability.GetValueOrDefault(symbol),
                    TupleNames = TupleNames(function), CustomAttributes = Attributes(function) });
        }
        foreach ((string accessor, List<string> tags) in properties.Values)
            if (tags.Count != 0)
                exports[accessor] = exports[accessor] with
                {
                    PropertyAttributes = DotnetReference.BindAttributes(Source, tags.ToArray(), AttributeTargets.Property)
                };
        foreach (MlirMethodExport export in exports.Values)
            if (export.DeclaringType == 0)
                DotnetReference.CheckNullableSlots(export, Source.DotnetClasses, null);
        return exports;

        MlirCustomAttribute[] Attributes(Node function, int receiverCount = 0, bool constructor = false, List<string> propertyTags = null)
        {
            if (Source.DotnetAttributes.Count == 0 && Source.DotnetReturnAttributes.Count == 0) return null;
            List<MlirCustomAttribute> attributes = [];
            if (Source.DotnetReturnAttributes.TryGetValue(function.symbol, out string[] resultTags))
                foreach (MlirCustomAttribute attribute in DotnetReference.BindAttributes(Source, resultTags, AttributeTargets.ReturnValue))
                    attributes.Add(attribute with { Position = 0 });
            int position = 0;
            foreach (Node slot in SourceParameters(function).Skip(receiverCount).Prepend(function))
            {
                if (Source.DotnetAttributes.TryGetValue(slot.symbol, out string[] tags))
                {
                    AttributeTargets target = position > 0 ? AttributeTargets.Parameter :
                        constructor ? AttributeTargets.Constructor : AttributeTargets.Method;
                    foreach (MlirCustomAttribute attribute in DotnetReference.BindAttributes(Source, tags, target, position == 0 ? propertyTags : null))
                        attributes.Add(position == 0 ? attribute : attribute with { Position = position });
                }
                position++;
            }
            return attributes.Count == 0 ? null : attributes.ToArray();
        }

        Dictionary<int, string[]> TupleNames(Node function)
        {
            if (Source.DotnetTupleNames.Count == 0) return null;
            Dictionary<int, string[]> labels = null;
            int position = 0;
            foreach (Node slot in SourceParameters(function).Prepend(function))
            {
                if (Source.DotnetTupleNames.TryGetValue(slot.symbol, out string[] names))
                    (labels ??= []).Add(position, names);
                position++;
            }
            return labels;
        }

        MlirExportParameter[] ParametersOf(Node function) => SourceParameters(function).Select(parameter =>
            new MlirExportParameter(Text(parameter.name), SignatureType(parameter.symbol), DefaultValue(parameter),
                Source.DotnetDirections.GetValueOrDefault(parameter.symbol),
                Nullability: Source.DotnetNullability.GetValueOrDefault(parameter.symbol))).ToArray();

        string SignatureType(int symbol) => Source.DotnetExactSignatures.GetValueOrDefault(symbol, Source.DotnetTypes[symbol]);

        object DefaultValue(Node parameter)
        {
            if (parameter.left == 0) return null;
            string type = SignatureType(parameter.symbol);
            bool nullDefault = get_node(parameter.left, Source).kind == NodeKind.Null &&
                (MlirClrType.SupportsNullAnnotation(type) || MlirClrType.IsGenericSlot(type));
            object value = nullDefault ? DBNull.Value : ScalarLiteral(parameter, field: false);
            exportDefaults.Add(parameter.symbol, value);
            return value;
        }

        object ScalarLiteral(Node parameter, bool field)
        {
            Node literal = get_node(parameter.left, Source);
            string type = SignatureType(parameter.symbol);
            object value;
            if (MlirClrType.EnumIndex(type, out int enumIndex))
            {
                type = Source.DotnetClasses[enumIndex - 1].EnumUnderlying;
                if (Source.DotnetCalls.TryGetValue(parameter.left, out (int Reference, int Local, string[] Arguments) call) &&
                    call.Reference > 0 && Source.DotnetReferences[call.Reference - 1].Literal is object member)
                {
                    return type switch
                    {
                        "byte" => checked((byte)(int)member),
                        "sbyte" => checked((sbyte)(int)member),
                        "short" => checked((short)(int)member),
                        "ushort" => checked((ushort)(int)member),
                        _ => member
                    };
                }
            }
            if (literal.kind == NodeKind.String && type == "!tsnet.string") value = Text(get_token(literal.token, Source).text);
            else if (literal.kind == NodeKind.Boolean && type == "i1") value = Op(literal) == "true";
            else if (TryWideLiteralBits(parameter.left, type, out long bits))
                value = type == "ui64" ? (object)unchecked((ulong)bits) : bits;
            else
            {
                bool negative = literal.kind == NodeKind.Unary && Op(literal) == "-";
                if (negative) literal = get_node(literal.left, Source);
                if (literal.kind != NodeKind.Number) throw Error(parameter, "CLR constants and defaults require scalar literals");
                double n = number(get_token(literal.token, Source).text, Source);
                if (negative) n = -n;
                if (type is not ("f64" or "float") && !double.IsInteger(n)) throw Error(parameter, "CLR integer default must be integral");
                value = type switch
                {
                    "f64" => (object)n,
                    "float" => (float)n,
                    "uint" when n is >= uint.MinValue and <= uint.MaxValue => (uint)n,
                    "i32" when n is >= int.MinValue and <= int.MaxValue => (int)n,
                    "short" when n is >= short.MinValue and <= short.MaxValue => (short)n,
                    "char" when n is >= char.MinValue and <= char.MaxValue => (char)n,
                    "ushort" when n is >= ushort.MinValue and <= ushort.MaxValue => (ushort)n,
                    "byte" when n is >= byte.MinValue and <= byte.MaxValue => (byte)n,
                    "sbyte" when n is >= sbyte.MinValue and <= sbyte.MaxValue => (sbyte)n,
                    _ => throw Error(parameter, field
                        ? "Constant is outside the CLR field range" : "Default is outside the CLR parameter range")
                };
            }
            return value;
        }
    }

    readonly Dictionary<(string Type, PointerOperation Operation), string> pointerSymbols = [];
    string PointerSymbol(string type, PointerOperation operation)
    {
        if (pointerSymbols.TryGetValue((type, operation), out string existing)) return existing;
        string symbol = $"__clr_pointer_{operation}_{pointerSymbols.Count}";
        pointerSymbols.Add((type, operation), symbol);
        clrBindings.Add(symbol, new("", "", "Pointer", operation.ToString()) { Pointer = operation });
        return symbol;
    }

    void DeclarePointerOperations()
    {
        foreach (((string type, PointerOperation operation), string symbol) in pointerSymbols)
        {
            string element = MlirClrType.ElementStorage(MlirClrType.PointerElement(type));
            string signature = operation switch
            {
                PointerOperation.Read => $"({type}) -> {element}",
                PointerOperation.Write => $"({type}, {element})",
                _ => $"({type}, i32) -> {type}"
            };
            module.AppendLine($"  func.func private @{symbol}{signature}");
        }
    }

    sealed partial class Body
    {
        Value OffsetPointer(Value pointer, Value offset, Node source, bool subtract)
        {
            Value index = ClrArgument(offset, "i32", source);
            PointerOperation operation = subtract ? PointerOperation.Subtract : PointerOperation.Add;
            return Call(owner.PointerSymbol(pointer.Type, operation), pointer.Type, pointer, index);
        }

        Value WritePointer(Value pointer, Value value, Node source)
        {
            string signature = MlirClrType.PointerElement(pointer.Type);
            Value item = ClrArgument(value, signature, source);
            Value stored = StoredElement(item, MlirClrType.ElementStorage(signature));
            Effect(owner.PointerSymbol(pointer.Type, PointerOperation.Write), pointer, stored);
            return item.Type == "i32" ? ExplicitInteger(item, signature) : item;
        }

        static bool IsClrVector(string type) => type is "memref<?xi64>" or "memref<?xui64>" or "memref<?xi16>" or "memref<?xui8>" or "memref<?xsi8>" or "memref<?xui16>" or "memref<?xsi16>" or
            "memref<?xi32>" or "memref<?xf64>" or
            "memref<?xi1>" or "memref<?x!tsnet.string>" || type?.StartsWith("memref<?xmemref<?x", StringComparison.Ordinal) == true ||
            type?.StartsWith("memref<?x", StringComparison.Ordinal) == true && MlirClrType.RectangularRank(type) == 0 &&
            (MlirClrType.ArrayClassIndex(type) > 0 || MlirClrType.StructIndex(type[9..^1]) > 0 || MlirClrType.ArrayElementSignature(type[9..^1]) != type[9..^1]);

        bool IsManagedReference(int symbol) => MlirClrType.ReferenceElement(C.DotnetTypes.GetValueOrDefault(symbol)) != null;

        readonly Dictionary<int, Value> referenceAliases = [];
        readonly HashSet<string> readOnlyResults = [];
        Value ManagedReference(Node node)
        {
            if (Captured(node.symbol)) throw Error(node, "Cannot capture a CLR reference");
            if (referenceAliases.TryGetValue(node.symbol, out Value alias)) return alias;
            string prefix = parameterSymbols.Contains(node.symbol) ? "%a" : "%s";
            return new(prefix + node.symbol, C.DotnetTypes[node.symbol]);
        }

        void InitializeReference(Node binding)
        {
            Value target = ManagedReference(binding);
            Value initial = ContextualExpression(binding.left, MlirClrType.ReferenceElement(target.Type));
            if (MlirClrType.ReferenceElement(initial.Type) != null)
                referenceAliases[binding.symbol] = Expect(initial, target.Type, binding);
            else
                WriteReference(target, initial, binding);
            initialized.Add(binding.symbol);
        }

        Value WriteReference(Value reference, Value value, Node node)
        {
            string element = MlirClrType.ReferenceElement(reference.Type);
            string signature = MlirClrType.ArrayElementSignature(element);
            Value item = ClrArgument(value, signature, node);
            StoreVectorElement(reference, new("%zero_index", "index"), item);
            return item.Type == "i32" ? ExplicitInteger(item, signature) : item;
        }

        Value ReadVector(Reference reference, Node node)
        {
            Value array = reference.Receiver;
            if (!reference.Numeric) return ExplicitInteger(VectorLength(array));
            Value index = ToInt32(NumericValue(reference.Key, node));
            return VectorItem(array, index, node);
        }

        static bool IsVectorValue(Value value) =>
            value.ClrArray && MlirClrType.IsArray(value.Type) && MlirClrType.RectangularRank(value.Type) == 0;

        Value VectorItem(Value array, Value index, Node node)
        {
            Value item = ReadElement(LoadFixedArrayItem(array, index, array.Type[9..^1]));
            return item.Type == "!tsnet.string" && IsNullableString(node) ? item with { NullableString = true } : item;
        }

        bool IsNullableString(Node node) => node.type != 0 &&
            get_type(node.type, C) is { kind: TypeKind.Null } or { flags: TypeFlags.NullableString };

        Value ReadElement(Value value)
        {
            if (MlirClrType.IsArray(value.Type)) return value with { ClrArray = true };
            string signature = MlirClrType.ArrayElementSignature(value.Type);
            if (value.Type == "f32") return ExtendSingle(value);
            string stack = MlirClrType.StackType(signature);
            if (stack != value.Type)
            {
                value = Instruction($"builtin.unrealized_conversion_cast {value.Name} : {value.Type} to {stack}", stack);
            }
            return value.Type == "i32" ? ExplicitInteger(value, signature) : value;
        }

        Value WriteVector(Reference reference, Value value, Node node)
        {
            if (!reference.Numeric) throw Error(node, "A CLR vector has a fixed length");
            Value array = reference.Receiver;
            Value index = ToInt32(NumericValue(reference.Key, node));
            Value offset = Instruction($"arith.index_cast {index.Name} : i32 to index", "index");
            string element = array.Type[9..^1];
            Value item = ClrArgument(value, MlirClrType.ArrayElementSignature(element), node);
            StoreVectorElement(array, offset, item);
            return item.Type == "i32" ? ExplicitInteger(item, MlirClrType.ArrayElementSignature(element)) : item;
        }

        Value StoredElement(Value item, string element) =>
            item.Type == element ? item : element == "f32" ? ToSingle(item) :
                Instruction($"builtin.unrealized_conversion_cast {item.Name} : {item.Type} to {element}", element);

        void StoreVectorElement(Value array, Value offset, Value item)
        {
            string element = MlirClrType.ReferenceElement(array.Type) ?? array.Type[9..^1];
            Value stored = StoredElement(item, element);
            Line($"memref.store {stored.Name}, {array.Name}[{offset.Name}] : {array.Type}");
        }

        Value ClrConstant(object literal) => literal switch
        {
            long number => WideConstant(number, "i64"),
            ulong number => WideConstant(unchecked((long)number), "ui64"),
            byte or sbyte or short or ushort or char => ExplicitInteger(Integer(System.Convert.ToInt32(literal))),
            uint number => ExplicitInteger(Integer(unchecked((int)number)), "uint"),
            int number => ExplicitInteger(Integer(number)),
            float number => Constant(number),
            double number => Constant(number),
            bool flag => Boolean(flag),
            string text => Text(string.Concat(System.Text.Encoding.UTF8.GetBytes(text).Select(b => "\\" + b.ToString("X2")))),
            _ => throw new CompilationException("Unsupported CLR constant")
        };

        string IntegerType(string signature) => signature != null && MlirClrType.EnumIndex(signature, out int index)
            ? C.DotnetClasses[index - 1].EnumUnderlying : signature;

        Value NarrowInteger(Value integer, string signature)
        {
            signature = IntegerType(signature);
            if (signature is "byte" or "ushort" or "char")
            {
                Value mask = Integer(signature == "byte" ? byte.MaxValue : ushort.MaxValue);
                return Instruction($"arith.andi {integer.Name}, {mask.Name} : i32", "i32");
            }
            if (signature is "sbyte" or "short")
            {
                Value shift = Integer(signature == "sbyte" ? 24 : 16);
                Value high = Instruction($"arith.shli {integer.Name}, {shift.Name} : i32", "i32");
                return Instruction($"arith.shrsi {high.Name}, {shift.Name} : i32", "i32");
            }
            return integer;
        }

        Value ToSingle(Value number) => Instruction($"arith.truncf {number.Name} : f64 to f32", "f32");
        Value ExtendSingle(Value single) => Instruction($"arith.extf {single.Name} : f32 to f64", "f64");

        Value ClrArgument(Value value, string type, Node node) => MlirClrType.StackType(type) switch
        {
            "i32" => NarrowInteger(value.Type == "i32" ? value : ToInt32(NumericValue(Convert(value, "f64", node), node)), type),
            "f64" when type == "float" => ExtendSingle(ToSingle(NumericValue(Convert(value, "f64", node), node))),
            "f64" => NumericValue(Convert(value, "f64", node), node),
            "i1" => Truthy(value, node),
            "!tsnet.string" when value.Type == "!tsnet.null" => NullString(),
            "!tsnet.string" => StringValue(value with { NullableString = false }, node),
            "i64" or "ui64" or MlirClrType.NativeInt or MlirClrType.NativeUInt when value.Type == MlirClrType.StackType(type) => value,
            _ when value.Type == type => value,
            _ when MlirClrType.PointerElement(type) != null => throw Error(node, "Pass a CLR pointer with the exact element type"),
            _ when MlirClrType.ReferenceElement(type) != null => throw Error(node, "Pass a CLR reference with the exact element type"),
            _ when MlirClrType.ImportIndex(type) != 0 || MlirClrType.IsArray(type) || ReferenceSlot(type) => Convert(value, type, node),
            _ => throw Error(node, "Unsupported CLR conversion to " + type)
        };

        Value ReceiverCopy(Value value)
        {
            string type = MlirClrType.Reference(value.Type);
            Value copy = Instruction($"\"tsnet.local\"() : () -> {type}", type);
            StoreVectorElement(copy, new("%zero_index", "index"), value);
            return copy;
        }

        Value StructReceiver(int id, string type, bool write, bool readOnlyCall = false)
        {
            Node node = N(id);
            if (node.kind == NodeKind.Name && !Captured(node.symbol) && HasReceiverSlot(node.symbol))
            {
                Ready(node);
                if (readOnlyThis != 0 && node.symbol == readOnlyThis && !readOnlyCall)
                {
                    if (write) throw Error(node, "Cannot modify this in a readonly struct member");
                    return ReceiverCopy(Expression(id));
                }
                return Expect(new($"%s{node.symbol}", ReceiverSlotType(node.symbol)), type, node);
            }
            if (node.kind == NodeKind.Index || node.kind == NodeKind.Property && owner.Text(node.name) == "value")
            {
                Reference reference = PropertyReference(node);
                Value array = reference.Receiver;
                if (MlirClrType.PointerElement(array.Type) != null) return array;
                if (MlirClrType.ReferenceElement(array.Type) != null)
                {
                    bool result = readOnlyResults.Contains(array.Name);
                    if (readOnlyCall || !result && C.DotnetDirections.GetValueOrDefault(N(node.left).symbol) != System.Reflection.ParameterAttributes.In)
                        return Expect(array, type, node);
                    if (write) throw Error(node, result ? "Cannot assign to a member of a readonly CLR result" :
                        "Cannot assign to a member of a readonly CLR input");
                    return ReceiverCopy(PropertyRead(reference, node));
                }
                if (!IsClrVector(array.Type) || !reference.Numeric || MlirClrType.StructIndex(array.Type[9..^1]) == 0)
                    throw Error(node, "Expected a CLR vector of structs");
                Value index = ToInt32(NumericValue(reference.Key, node));
                return Call(owner.ElementAddress(array.Type), type, array, index);
            }
            else if (owner.clrTargets.TryGetValue(id, out string source) &&
                owner.clrBindings[source].ClrCall is { Member: ClrMember.FieldGet } field)
            {
                DotnetReference member = C.DotnetReferences[C.DotnetCalls[id].Reference - 1];
                if (member.ReadOnlyField && !readOnlyCall)
                {
                    if (write) throw Error(node, "Cannot assign to a member of a readonly CLR field");
                    return ReceiverCopy(Expression(id));
                }
                string address = owner.FieldAddress(source, readOnlyCall);
                if (!field.HasReceiver) return Call(address, type);
                Value receiver = field.StructReceiver
                    ? StructReceiver(node.children, MlirClrType.Reference(field.Owner), write, readOnlyCall)
                    : ClrArgument(Expression(node.children), field.Owner, node);
                if (MlirClrType.PointerElement(receiver.Type) != null) address = owner.PointerReceiver(address, receiver.Type);
                return Call(address, type, receiver);
            }
            else if (write) throw Error(node, "Expected an addressable CLR struct receiver");
            return Expect(ReceiverCopy(Expression(id)), type, node);
        }

        Value ReceiverSlot(int id, string type, out Value snapshot)
        {
            Node name = N(id);
            if (name.kind != NodeKind.Name && !(name.kind == NodeKind.Property && owner.Text(name.name) == "value"))
            {
                Value address = StructReceiver(id, type, false);
                snapshot = PropertyRead(new(address, default, false), name);
                return address;
            }
            snapshot = Expression(id);
            if (name.kind == NodeKind.Property && owner.Text(name.name) == "value")
            {
                Node binding = N(name.left);
                if (C.DotnetDirections.GetValueOrDefault(binding.symbol) != System.Reflection.ParameterAttributes.In)
                    return Expect(ManagedReference(binding), type, name);
                // Calling a mutable struct method on a readonly input uses a copy.
                return ReceiverCopy(snapshot);
            }
            if (name.kind != NodeKind.Name || Captured(name.symbol) || !HasReceiverSlot(name.symbol) || ReceiverSlotType(name.symbol) != type)
                throw Error(name, "Expected a generic receiver parameter");
            Ready(name);
            return new($"%s{name.symbol}", type);
        }

        Value UpdateClrMember(Node node, string setter)
        {
            if (!owner.clrTargets.TryGetValue(node.left, out string getter))
                throw Error(node, "Updating a CLR member requires a getter");
            MlirClrCall read = owner.clrBindings[getter].ClrCall;
            MlirClrCall write = owner.clrBindings[setter].ClrCall;
            // The setter reuses the receiver and index evaluated by the getter.
            int child = N(node.left).children;
            List<Value> inputs = [];
            foreach (string type in read.SignatureInputs())
            {
                if (inputs.Count == 0 && read.AddressableStruct)
                    inputs.Add(StructReceiver(child, type, true));
                else if (inputs.Count == 0 && read.NeedsReceiverSnapshot)
                {
                    inputs.Add(ReceiverSlot(child, type, out Value snapshot));
                    inputs.Add(snapshot);
                }
                else inputs.Add(ClrArgument(Expression(child), type, node));
                child = N(child).next;
            }
            if (read.StructReceiver && MlirClrType.PointerElement(inputs[0].Type) != null)
            {
                getter = owner.PointerReceiver(getter, inputs[0].Type);
                setter = owner.PointerReceiver(setter, inputs[0].Type);
            }
            Value previous = Call(getter, read.Result, inputs.ToArray());
            if (read.Result == "i32") previous = ExplicitInteger(previous, read.Resolve(read.Definition.Result));
            string op = owner.Op(node);
            if (op is "&&=" or "||=" or "??=")
                return LogicalAssignment(op, previous, () => StoreMember(Expression(node.right)), node);
            Value next = StoreMember(UpdatedValue(node, op, previous));
            return node.kind == NodeKind.Update && !node.constant ? previous : next;

            Value StoreMember(Value value)
            {
                string target = write.Resolve(write.Definition.Parameters[^1].Type);
                Value input = ClrArgument(value, target, node);
                Effect(setter, [.. inputs, input]);
                return input.Type == "i32" ? ExplicitInteger(input, target) : target == "float" ? input : value;
            }
        }

        Value ClrParams(ref int id, int initializer, string type, string element)
        {
            List<(Value Item, Value? Length)> parts = [];
            int singles = 0;
            for (; id != 0 && id != initializer; id = N(id).next) Add(id);
            if (parts.Count == 1 && singles == 0) return parts[0].Item;

            Value count;
            if (singles == parts.Count)
                count = Instruction($"arith.constant {singles} : index", "index");
            else
            {
                // The emitter checks the final allocation size before narrowing to Int32.
                Value total = Instruction($"arith.constant {singles} : i64", "i64");
                foreach ((Value _, Value? length) in parts)
                    if (length is Value size)
                    {
                        Value wide = Instruction($"arith.extui {size.Name} : i32 to i64", "i64");
                        total = Instruction($"arith.addi {total.Name}, {wide.Name} : i64", "i64");
                    }
                count = Instruction($"arith.index_cast {total.Name} : i64 to index", "index");
            }
            Value result = Instruction($"memref.alloc({count.Name}) : {type}", type);
            Value start = Integer(0);
            foreach ((Value item, Value? length) in parts)
            {
                if (length is Value size)
                {
                    Copy(size, result, start, index => LoadFixedArrayItem(item, index, type[9..^1]));
                    start = Plus(start, size);
                }
                else
                {
                    StoreVectorElement(result, Offset(start), item);
                    start = Plus(start, Integer(1));
                }
            }
            return result;

            Value Offset(Value index) => Instruction($"arith.index_cast {index.Name} : i32 to index", "index");
            Value Plus(Value left, Value right) => Instruction($"arith.addi {left.Name}, {right.Name} : i32", "i32");

            void Add(int argument)
            {
                Node source = N(argument);
                if (source.kind != NodeKind.Spread)
                {
                    parts.Add((ClrArgument(ContextualExpression(argument, element), element, source), null));
                    singles++;
                    return;
                }
                Node operand = N(source.left);
                if (operand.kind == NodeKind.Array)
                {
                    for (int child = operand.children; child != 0; child = N(child).next) Add(child);
                    return;
                }
                // Finish reading each spread before evaluating the next argument.
                Value array = Expression(source.left);
                bool strings = array.Type == StringArrayStorage;
                bool vector = IsVectorValue(array);
                if (!vector && (!IsTypedArray(array.Type) || array.Type == RegExpArrayStorage))
                    throw Error(source, "Expected a typed array in a CLR params spread");
                if (strings) array = Call("__tsnet_require_string_array_iterable", StringArrayStorage, array);
                Value length = vector ? VectorLength(array) : ToInt32(TypedArrayRead(new(array, default, false), source));
                Value count = Offset(length);
                Value snapshot = Instruction($"memref.alloc({count.Name}) : {type}", type);
                Copy(length, snapshot, Integer(0), index =>
                {
                    Value value = vector ? VectorItem(array, index, source) : strings
                        ? Unpack(Call("__tsnet_read_string_array_iteration", "!tsnet.optional_string", array, index))
                        : TypedArrayRead(new(array, FromInt32(index, false), true), source);
                    return ClrArgument(value, element, source);
                });
                parts.Add((snapshot, length));
            }

            void Copy(Value length, Value target, Value start, Func<Value, Value> read)
            {
                string check = Label(), body = Label(), done = Label();
                Value index = new("%v" + nextValue++, "i32");
                Value zero = Integer(0);
                Jump($"{check}({zero.Name} : i32)");
                Mark($"{check}({index.Name}: i32)");
                Value more = Instruction($"arith.cmpi slt, {index.Name}, {length.Name} : i32", "i1");
                Line($"cf.cond_br {more.Name}, ^{body}, ^{done}");
                Mark(body);
                StoreVectorElement(target, Offset(Plus(start, index)), read(index));
                Value next = Plus(index, Integer(1));
                Jump($"{check}({next.Name} : i32)");
                Mark(done);
            }
        }

        Value ImplicitArgument(Value value, string target, DotnetReference[] operators, Node node)
        {
            if (value.Type == target || MlirClrType.CanUpcast(C.DotnetClasses,
                MlirClrType.ImportIndex(value.Type), MlirClrType.ImportIndex(target))) return value;
            int index = Math.Max(MlirClrType.ImportIndex(target), MlirClrType.StructIndex(target));
            MlirClrType destination = C.DotnetClasses[index - 1];
            string source = value.ExplicitInt ? (value.Int32Unsigned ? "uint" : "i32") : value.Type;
            DotnetReference selected = null;
            foreach (DotnetReference candidate in operators)
            {
                string input = candidate.Method.Parameters[0].Type;
                if (input != source && !(input == "i32" && value.NumberConstant is double literal &&
                    double.IsInteger(literal) && literal is >= int.MinValue and <= int.MaxValue)) continue;
                if (selected != null)
                {
                    if (input == selected.Method.Parameters[0].Type)
                        throw Error(node, $"Ambiguous implicit conversion to {destination.Name} between " +
                            $"{selected.Method.Type}.op_Implicit in {selected.Assembly} and {candidate.Method.Type}.op_Implicit in {candidate.Assembly}");
                    if (input != source) continue;
                }
                selected = candidate;
            }
            if (selected == null) throw Error(node, $"No exact implicit CLR conversion to {destination.Name} in {destination.Assembly}");
            Value inputValue = ClrArgument(value, selected.Method.Parameters[0].Type, node);
            return Call(owner.implicitOperators[selected], target, inputValue);
        }

        Value ClrCall(int callId, Node node, string symbol)
        {
            MlirClrCall call = owner.clrBindings[symbol].ClrCall;
            int reference = C.DotnetCalls[callId].Reference;
            DotnetReference import = reference == 0 ? null : C.DotnetReferences[reference - 1];
            DotnetReference.CheckBounds(C, function?.symbol ?? 0, import, call);
            if (call.BoundDelegate != null)
            {
                if (!call.HasReceiver) return Call(symbol, call.Result);
                if (import == null)
                {
                    int method = C.DotnetCalls[callId].Local;
                    return Call(symbol, call.Result, delegateClosures[owner.captures.DelegateMethods[method]]);
                }
                Value receiver = ClrArgument(Expression(node.children), call.Owner, node);
                return Call(symbol, call.Result, receiver);
            }
            object[] defaults = import?.Defaults;
            Value[] inputs = new Value[call.Definition.Parameters.Length + (call.HasReceiver ? 1 : 0)];
            int supplied = inputs.Length - (defaults?.Length ?? 0);
            int initializer = owner.clrInitializers.GetValueOrDefault(callId);
            int id = node.children;
            int i = 0;
            Value assigned = default;
            Value snapshot = default;
            foreach (string type in call.SignatureInputs())
            {
                if (call.Local != null && call.Definition.Parameters[i].Default is object fallback &&
                    (id == 0 || N(id).kind == NodeKind.Undefined))
                {
                    inputs[i++] = ClrArgument(ExportDefault(id, fallback, type), type, node);
                    if (id != 0) id = N(id).next;
                    continue;
                }
                if (i == inputs.Length - 1 && import?.RestElement is string element && !C.DotnetForwardedBaseCalls.Contains(callId))
                {
                    inputs[i] = ClrParams(ref id, initializer, type, call.Resolve(element));
                    break;
                }
                if (i >= supplied)
                {
                    object argument = defaults[i - supplied];
                    if (argument is DotnetReference.CallerInfo info)
                    {
                        (int member, int line, int[] expressions) = C.DotnetCallers[callId];
                        int explicitCount = supplied - (call.HasReceiver ? 1 : 0);
                        argument = info.Kind switch
                        {
                            DotnetReference.CallerKind.Line => line,
                            DotnetReference.CallerKind.File => Path.GetFullPath(owner.Text(get_token(node.token, C).file)),
                            DotnetReference.CallerKind.Member => owner.Text(member),
                            _ when info.Argument < explicitCount => owner.Text(expressions[info.Argument]),
                            _ => info.Fallback
                        };
                    }
                    inputs[i] = argument is not DBNull ? ClrArgument(ClrConstant(argument), type, node) : NullArgument(type);
                    i++;
                    continue;
                }
                if (id == 0 || N(id).kind == NodeKind.Spread) throw Error(node, "CLR calls require positional arguments");
                Value value = i == 0 && call.AddressableStruct
                    ? StructReceiver(id, type, call.Member is ClrMember.FieldSet or ClrMember.Setter,
                        call.Member == ClrMember.FieldGet || call.Definition.ReadOnlyReceiver &&
                        (MlirClrType.ReferenceElement(call.Result) == null || call.Definition.ReadOnlyReturn))
                    : i == 0 && call.NeedsReceiverSnapshot ? ReceiverSlot(id, type, out snapshot) : ContextualExpression(id, type);
                if (i == 0 && call.StructReceiver && MlirClrType.PointerElement(value.Type) != null)
                {
                    symbol = owner.PointerReceiver(symbol, value.Type);
                    inputs[i++] = value;
                }
                else
                {
                    int position = i - (call.HasReceiver ? 1 : 0);
                    if (import?.ImplicitArguments?.TryGetValue(position, out DotnetReference[] operators) == true)
                        value = ImplicitArgument(value, type, operators, N(id));
                    inputs[i++] = ClrArgument(value, type, node);
                }
                assigned = type == "float" ? inputs[i - 1] : value;
                id = N(id).next;
            }
            if (id != initializer) throw Error(node, "Too many CLR arguments");
            if (call.NeedsReceiverSnapshot) inputs = [inputs[0], snapshot, .. inputs.AsSpan(1)];
            string result = call.Result;
            if (result == "void")
            {
                Effect(symbol, inputs);
                if (initializer != 0) Initialize(inputs[0], false);
                if (owner.Op(node) == "=") return inputs[^1].Type == "i32" ? ExplicitInteger(inputs[^1], call.Resolve(call.Definition.Parameters[^1].Type)) : assigned;
                return new("", "void");
            }
            Value returned = Call(symbol, result, inputs);
            if (MlirClrType.IsArray(result)) returned = returned with { ClrArray = true };
            if (result == "!tsnet.string" && (call.Definition.NullableReturn || IsNullableString(node)))
                returned = returned with { NullableString = true };
            if (call.Definition.ReadOnlyReturn) readOnlyResults.Add(returned.Name);
            if (initializer != 0)
            {
                bool structure = MlirClrType.StructIndex(result) > 0;
                Value instance = structure ? ReceiverCopy(returned) : returned;
                Initialize(instance, structure);
                if (structure) returned = Instruction($"memref.load {instance.Name}[%zero_index] : {instance.Type}", result);
            }
            return result == "i32" ? ExplicitInteger(returned, call.Resolve(call.Definition.Result)) : returned;

            void Initialize(Value instance, bool structure)
            {
                for (int child = N(initializer).children; child != 0; child = N(child).next)
                {
                    Node entry = N(child);
                    string target = $"__init_{child}";
                    MlirClrCall setter = owner.clrBindings[target].ClrCall;
                    Value receiver = structure ? instance : Convert(instance, setter.Owner, entry);
                    Value value = ClrArgument(Expression(entry.left), setter.Resolve(setter.Definition.Parameters[0].Type), entry);
                    Effect(target, receiver, value);
                }
            }
        }

        Value ExplicitInteger(Value value, string signature = null) =>
            FromInt32(ToInt32(value), IntegerType(signature) == "uint") with { ExplicitInt = true };

        // A literal fitting Int32 may participate in integer arithmetic. An ordinary
        // number variable stays a double even if its value happens to be integral.
        bool TryIntegerArithmetic(string op, Value left, Value right, out Value result)
        {
            result = default;
            bool unsigned = left.ExplicitInt && left.Int32Unsigned || right.ExplicitInt && right.Int32Unsigned;
            if (op is not ("+" or "-" or "*" or "/" or "%") || !IsOperand(left) || !IsOperand(right)) return false;
            Value a = ToInt32(left);
            Value b = ToInt32(right);
            Value integer = op switch
            {
                "+" => Instruction($"arith.addi {a.Name}, {b.Name} : i32", "i32"),
                "-" => Instruction($"arith.subi {a.Name}, {b.Name} : i32", "i32"),
                "*" => Instruction($"arith.muli {a.Name}, {b.Name} : i32", "i32"),
                // MLIR divsi/remsi allow undefined behavior on exceptional inputs.
                // Keep CLR division observable even when its result is discarded.
                "/" => Call(unsigned ? "__tsnet_clr_div_un" : "__tsnet_clr_div", "i32", a, b),
                _ => Call(unsigned ? "__tsnet_clr_rem_un" : "__tsnet_clr_rem", "i32", a, b)
            };
            result = ExplicitInteger(integer, unsigned ? "uint" : "i32");
            return true;

            bool IsOperand(Value value) => value.ExplicitInt ? value.Int32Unsigned == unsigned :
                value.NumberConstant is double literal && double.IsInteger(literal) &&
                (unsigned ? literal is >= 0 and <= uint.MaxValue : literal is >= int.MinValue and <= int.MaxValue);
        }
    }
}
