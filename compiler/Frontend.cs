using System.Buffers.Binary;
using MlirClrType = Tsnet.Mlir.MlirClrType;

namespace Tsnet.Compiler;

using static Tsnet.Compiler.CompilerFunctions;
internal enum OwnedArrayFamily { None = 0, Uint8 = 1, Uint16, Int32 }

internal sealed class IrReader
{
    readonly byte[] bytes;
    int position;
    public bool AtEnd => position == bytes.Length;
    IrReader(byte[] bytes) { this.bytes = bytes; }
    public static IrReader create(byte[] data) => new(data);
    public byte ReadByte()
    {
        if (position >= bytes.Length) throw new CompilationException("truncated frontend IR");
        return bytes[position++];
    }
    public uint Bits()
    {
        if (bytes.Length - position < sizeof(uint)) throw new CompilationException("truncated frontend IR");
        uint value = BinaryPrimitives.ReadUInt32LittleEndian(bytes.AsSpan(position, sizeof(uint)));
        position += sizeof(uint);
        return value;
    }
    public string[] Strings() => Enumerable.Range(0, id()).Select(_ => Name()).ToArray();
    public string[] TupleNames()
    {
        string[] names = Strings();
        if (names.Length == 0) return null;
        for (int i = 0; i < names.Length; i++)
            if (names[i].Length == 0) names[i] = null;
        return names;
    }
    public string Name()
    {
        int size = id();
        if (size > bytes.Length - position) throw new CompilationException("truncated frontend IR");
        string name = System.Text.Encoding.UTF8.GetString(bytes, position, size);
        position += size;
        return name;
    }
    public int integer()
    {
        uint value = Bits();
        if (value > int.MaxValue) throw new CompilationException("invalid frontend IR integer");
        return (int)value;
    }
    public int id() { return (int)this.integer(); }
    public void text(Compiler c)
    {
        int length = this.id(); int start = c.source.length();
        if (length > bytes.Length - position) throw new CompilationException("truncated frontend IR");
        c.source.append(bytes.AsSpan(position, length));
        position += length;
        source_text(start, length, c);
    }
}
internal static partial class CompilerFunctions
{
    static int[] ReadGenericBounds(IrReader r, MlirClrType[] types, Func<int, string> resolve)
    {
        // Bounds are encoded relative to the first CLR definition.
        // A constructed interface uses the same table as an array.
        int[] ids = Enumerable.Range(0, r.id()).Select(_ =>
            MlirClrType.ImportIndex(resolve(checked(r.id() + 65536)))).ToArray();
        if (ids.Any(id => id <= 0 || id > types.Length ||
                types[id - 1] is { IsEnum: true } or { IsSealed: true }) ||
            ids.Count(id => !types[id - 1].IsInterface) > 1)
            throw new CompilationException("CLR generic constraints require interfaces and at most one non-sealed class");
        return ids.Distinct().OrderBy(id => types[id - 1].IsInterface).ToArray();
    }

    internal static void import_frontend(TextBytes path, Compiler c, bool experimentalDecorators = false, string project = null,
        string referenceTypes = null, string assemblyName = null)
    {
        string declarations = null;
        IrReader r;
        try
        {
            if (referenceTypes != null) declarations = referenceTypes;
            else if (c.DotnetReferences.Length != 0 || c.DotnetClasses.Length != 0)
            {
                declarations = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName() + ".d.ts");
                File.WriteAllLines(declarations, DotnetReference.Declarations(c.DotnetReferences, c.DotnetClasses));
            }
            bool callerInfo = c.DotnetReferences.Any(m => m.Defaults?.Any(d => d is DotnetReference.CallerInfo) == true);
            r = IrReader.create(NativeFrontend.Read(path.Decode(), experimentalDecorators, project, declarations, callerInfo, c));
        }
        finally { if (referenceTypes == null && declarations != null) File.Delete(declarations); }
        if (r.integer() != 0x41524970) { print("tsnetc: unsupported frontend IR version"); exit(1); }
        int count = r.id();
        for (int i = 0; i < count; i++) { r.text(c); }
        count = r.id(); c.next_type = (int)count; c.types = count == 0 ? 0 : 1;
        for (int i = 1; i <= count; i++)
        {
            int kind = r.integer(); int name = r.id(); int fields = r.id(); int element = r.id(); int numberElement = r.id();
            int numberElementArrayFamily = r.integer(); int numberIndexFlags = r.integer(); int flags = r.integer();
            if (numberElement > count) throw new CompilationException("invalid frontend numeric index type");
            if (numberElementArrayFamily is < 0 or > (int)OwnedArrayFamily.Int32 ||
                numberElementArrayFamily != 0 && numberElement == 0)
                throw new CompilationException("invalid frontend numeric index array type");
            if ((numberIndexFlags & ~3) != 0 || numberElement == 0 && numberIndexFlags != 0)
                throw new CompilationException("invalid frontend numeric index state");
            if (kind == (int)TypeKind.CallbackSignature && (flags & ~1) != 0 ||
                kind == (int)TypeKind.Any && (flags & ~(TypeFlags.NullableString | TypeFlags.OptionalString | TypeFlags.TypedError)) != 0 ||
                kind == (int)TypeKind.Any && (flags & TypeFlags.TypedError) != 0 &&
                    (flags & (TypeFlags.NullableString | TypeFlags.OptionalString)) != 0 ||
                kind != (int)TypeKind.CallbackSignature && kind != (int)TypeKind.Any && flags != 0)
                throw new CompilationException("invalid frontend type flags");
            Type record = new Type { kind = (TypeKind)kind, name = name, id = (int)i - 1, fields = fields,
                element = element, numberElement = numberElement, numberElementArrayFamily = numberElementArrayFamily,
                numberIndexFlags = numberIndexFlags, flags = flags, defined = true, next = i == count ? 0 : i + 1 };
            c.type_store.add(record);
        }
        count = r.id();
        for (int i = 0; i < count; i++)
        {
            int name = r.id(); int type = r.id(); int next = r.id();
            int flags = r.integer();
            int callbackSignature = r.id();
            bool optional = (flags & 1) != 0;
            int family = flags >> 1;
            if (family > (int)OwnedArrayFamily.Int32)
                throw new CompilationException("invalid frontend record field flags");
            if (callbackSignature != 0 &&
                (callbackSignature > c.type_store.count() || get_type(callbackSignature, c).kind != TypeKind.CallbackSignature))
                throw new CompilationException("invalid frontend callback signature reference");
            int mayBeCallable = r.id();
            if (mayBeCallable > 1 || callbackSignature != 0 && mayBeCallable == 0)
                throw new CompilationException("invalid frontend callable field flag");
            c.HasOptionalArrayFields |= optional && family != 0;
            Field record = new Field { name = name, type = type, next = next, optional = optional,
                arrayFamily = (OwnedArrayFamily)family, callbackSignature = callbackSignature, mayBeCallable = mayBeCallable != 0 };
            c.field_store.add(record);
        }
        for (int fieldId = 1; fieldId <= count; fieldId++)
        {
            var field = get_field(fieldId, c);
            if (field.arrayFamily != OwnedArrayFamily.None && !field.optional && !IsCallbackSignatureField(fieldId, c))
                throw new CompilationException("invalid frontend callback array parameter hint");
        }
        count = r.id();
        for (int i = 0; i < count; i++)
        {
            int text = r.id(); int line = r.integer(); int column = r.integer(); int file = r.id();
            Token record = new Token { kind = TokenKind.Name, text = text, line = line, column = column, file = file, next = 0 }; c.token_store.add(record);
        }
        int nodeCount = count = r.id();
        for (int i = 0; i < count; i++)
        {
            int id = new_node(c);
            set_node_kind(id, (NodeKind)r.integer(), c); set_node_token(id, r.id(), c); set_node_name(id, r.id(), c); set_node_type(id, r.id(), c);
            set_node_left(id, r.id(), c); set_node_right(id, r.id(), c); set_node_third(id, r.id(), c); set_node_fourth(id, r.id(), c);
            set_node_children(id, r.id(), c); set_node_next(id, r.id(), c); set_node_symbol(id, r.id(), c);
            int flags = r.integer();
            bool function = get_node(id, c).kind == NodeKind.Function;
            set_node_constant(id, (flags & 1) != 0, c);
            c.node_store.at_mut(id).internal_continuation = function && (flags & 2) != 0;
            c.node_store.at_mut(id).object_keys_proof = (flags & 4) != 0;
            c.node_store.at_mut(id).array_is_array_proof = (flags & 8) != 0;
            c.node_store.at_mut(id).array_is_array_pending = (flags & 16) != 0;
            c.node_store.at_mut(id).regexp_literal = get_node(id, c).kind == NodeKind.Construct && (flags & 32) != 0;
            c.HasPendingArrayTests |= (flags & 16) != 0;
        }
        // Assertions annotate a storage location. Normalize mutation targets
        // before any analysis, so write tracking sees the actual binding too.
        for (int id = 1; id <= count; id++)
        {
            Node node = get_node(id, c);
            if (node.kind is not (NodeKind.Assign or NodeKind.Update)) continue;
            int target = node.left;
            while (get_node(target, c).kind == NodeKind.Assert) target = get_node(target, c).left;
            if (target != node.left) set_node_left(id, target, c);
        }
        count = r.id(); c.next_symbol = (int)count;
        for (int i = 0; i < count; i++)
        {
            int name = r.id(); int type = r.id(); int function = r.id();
            Symbol record = new Symbol { name = name, type = type, function = function, id = (int)i, scope = 0, constant = false, next = 0 }; c.symbol_store.add(record);
        }
        c.functions = r.id(); c.statements = r.id();
        count = r.id();
        for (int i = 0; i < count; i++)
        {
            int node = r.id(), source = r.id();
            c.function_sources.Add(node, source);
            if (get_node(node,c).kind == NodeKind.ClassValue) c.class_sources[get_node(get_node(node,c).fourth,c).type] = source;
        }
        count = r.id();
        int previous = 0;
        for (int i = 0; i < count; i++)
        {
            int node = r.id(), type = r.id();
            if (node <= previous || node > nodeCount || type == 0 || type > c.next_type ||
                get_node(node, c).kind != NodeKind.Property)
                throw new CompilationException("invalid frontend property receiver hint");
            c.node_store.at_mut(node).receiver_type_hint = type;
            previous = node;
        }
        count = r.id();
        previous = 0;
        for (int i = 0; i < count; i++)
        {
            int node = r.id();
            int family = r.id();
            if (node <= previous || node > nodeCount || family is < 1 or > 7)
                throw new CompilationException("invalid frontend array parameter hint");
            var hint = get_node(node, c);
            if (family == 7)
            {
                if (hint is not { kind: NodeKind.Property, name: not 0, left: not 0, right: 0, third: 0, fourth: 0, children: 0 })
                    throw new CompilationException("invalid frontend record array property hint");
                c.RecordArrayPropertyHints.Add(node);
            }
            else if (hint.kind == NodeKind.ClassField && hint.name != 0 && family <= (int)OwnedArrayFamily.Int32)
                c.ClassArrayFieldHints.Add(node, (OwnedArrayFamily)family);
            else if (hint.kind == NodeKind.Array && family == 6)
                c.ContextualNumberStringArrays.Add(node);
            else if (hint is not { kind: NodeKind.Variable, symbol: not 0 } ||
                family > (int)OwnedArrayFamily.Int32 && !hint.constant)
                throw new CompilationException("invalid frontend array parameter hint");
            else if (family <= (int)OwnedArrayFamily.Int32) c.ArrayParameterHints.Add(node, (OwnedArrayFamily)family);
            else if (family < 6) c.ScalarArrayParameterHints.Add(node, family == 4 ? TypeKind.Number : TypeKind.String);
            else c.NumberStringArrayLiteralHints.Add(node);
            previous = node;
        }
        count = r.id();
        previous = 0;
        for (int i = 0; i < count; i++)
        {
            int node = r.id();
            int family = r.id();
            if (node <= previous || node > nodeCount || family is < 1 or > (int)OwnedArrayFamily.Int32 ||
                get_node(node, c).kind != NodeKind.Assert)
                throw new CompilationException("invalid frontend typed-array assertion hint");
            c.TypedArrayAssertionHints.Add(node, (OwnedArrayFamily)family);
            previous = node;
        }
        count = r.id();
        previous = 0;
        for (int i = 0; i < count; i++)
        {
            int binding = r.id();
            if (binding <= previous || binding > c.next_symbol)
                throw new CompilationException("invalid frontend module-local arrow binding");
            c.ModuleLocalArrowBindings.Add(binding);
            previous = binding;
        }
        count = r.id();
        previous = 0;
        for (int i = 0; i < count; i++)
        {
            int binding = r.id();
            if (binding <= previous || binding > c.next_symbol)
                throw new CompilationException("invalid frontend bundle-local function binding");
            int function = get_symbol(binding, c).function;
            if (function == 0 || function > c.node_store.count() ||
                get_node(function, c) is not { kind: NodeKind.Function } declaration || declaration.symbol != binding)
                throw new CompilationException("invalid frontend bundle-local function declaration");
            c.BundleLocalFunctionBindings.Add(binding);
            previous = binding;
        }
        // Imported metadata can include constructed types without a corresponding
        // TypeScript declaration. Local IDs therefore start in their own range.
        const int firstLocal = 1 << 23, firstArray = 1 << 24;
        int importedCount = c.DotnetClasses.Length;
        int enumCount = r.id(), contractCount = r.id();
        int localCount = checked(enumCount + contractCount);
        if (localCount != 0)
        {
            List<MlirClrType> types = [.. c.DotnetClasses];
            List<DotnetReference> references = [.. c.DotnetReferences];
            for (int i = 0; i < localCount; i++)
            {
                string qualified = r.Name(), name = r.Name();
                if (qualified.Length == 0) qualified = assemblyName + "." + name;
                int separator = qualified.LastIndexOf('.');
                string space = separator < 0 ? "" : qualified[..separator];
                string owner = qualified[(separator + 1)..];
                if (separator >= 0 && !space.Split('.').All(DotnetReference.Identifier) ||
                    !owner.Split('+').All(DotnetReference.Identifier) || space == "" && owner.Split('+')[0] == "Program")
                    throw new CompilationException($"Invalid CLR type name '{qualified}'");
                if (i >= enumCount)
                {
                    int kind = r.id(); // interface, class, delegate or struct
                    string[] parameters = new string[r.id()];
                    for (int j = 0; j < parameters.Length; j++) parameters[j] = r.Name();
                    if (parameters.Length > 0) owner += "`" + parameters.Length;
                    types.Add(new(assemblyName, space, owner, IsInterface: kind == 0, IsSealed: kind >= 2, IsStruct: kind >= 3)
                        { TypeParameters = parameters, IsDelegate = kind == 2, IsReadOnlyStruct = kind is 4 or 6, IsByRefLike = kind is 5 or 6 });
                    continue;
                }
                bool unsigned = r.id() != 0;
                Dictionary<string, object> members = new(StringComparer.Ordinal);
                MlirClrType type = new(assemblyName, space, owner, EnumUnderlying: unsigned ? "uint" : "i32",
                    IsSealed: true, IsUnmanaged: true) { EnumMembers = members };
                types.Add(type);
                string signature = type.SignatureName(types.Count);
                int length = r.id();
                for (int j = 0; j < length; j++)
                {
                    string member = r.Name();
                    uint bits = r.Bits();
                    object value = unsigned ? (object)bits : unchecked((int)bits);
                    if (!DotnetReference.Identifier(member) || member == "value__" || !members.TryAdd(member, value))
                        throw new CompilationException($"Invalid CLR enum member '{qualified}.{member}'");
                    references.Add(new(assemblyName, new(space, owner, member, [], signature, []),
                        Tsnet.Mlir.ClrMember.FieldGet, signature, true, value));
                }
            }
            c.DotnetClasses = types.ToArray();
            c.DotnetReferences = references.ToArray();
        }
        // Array elements and constructed arguments precede their containing type.
        const int nullableArgument = 1 << 29;
        List<(string Type, int Depth, byte[] Flags)> arrays = [];
        byte[] ArgumentFlags(int id, bool nullable)
        {
            string type = ClrType(id);
            if (nullable && !MlirClrType.SupportsNullAnnotation(type))
                throw new CompilationException("Nullable CLR elements require a reference type or System.Nullable<T>");
            if (id >= firstArray)
            {
                byte[] nested = arrays[id - firstArray].Flags;
                if (!nullable) return nested;
                byte[] copy = (byte[])nested.Clone();
                copy[0] = 2;
                return copy;
            }
            return MlirClrType.SupportsNullAnnotation(type) || MlirClrType.IsGenericSlot(type)
                ? [nullable ? (byte)2 : (byte)1] : [];
        }
        byte[] SignatureFlags(int id, int mode) =>
            mode == 5 && MlirClrType.IsGenericSlot(ClrType(id)) ? [2] :
            mode == 5 || id >= firstArray && mode == 0 ? ArgumentFlags(id, mode == 5) : null;
        string[] assemblyTags = r.Strings(), moduleTags = r.Strings(), entryTags = r.Strings();
        DotnetTypeInstances instances = new(c.DotnetClasses);
        List<(string Signature, int Caller, int Contract, int Member)> constructions = [];
        count = r.id();
        for (int i = 0; i < count; i++)
        {
            int rank = r.id(), encoded = r.id();
            int element = encoded & ~nullableArgument;
            if (rank == 0)
            {
                int definition = element >= firstLocal ? importedCount + element - firstLocal + 1 : element - 65536;
                int caller = r.id(), contract = r.id(), member = r.id();
                int arity = r.id();
                if (definition < 1 || definition > c.DotnetClasses.Length || arity is < 1 or > 17 ||
                    c.DotnetClasses[definition - 1].Arity != arity)
                    throw new CompilationException("Invalid CLR generic type");
                int nesting = 1;
                MlirClrType generic = c.DotnetClasses[definition - 1];
                List<byte> flags = [];
                if (generic is not { Namespace: "System", Name: "Nullable`1" })
                    flags.Add(generic.IsStruct ? (byte)0 : (byte)1);
                string[] arguments = new string[arity];
                for (int j = 0; j < arity; j++)
                {
                    int raw = r.id();
                    int argument = raw & ~nullableArgument;
                    arguments[j] = ClrType(argument);
                    byte[] nested = ArgumentFlags(argument, raw != argument);
                    if (flags.Count + nested.Length > 65535) throw new CompilationException("Excessively large CLR signature");
                    flags.AddRange(nested);
                    if (argument >= firstArray) nesting = Math.Max(nesting, arrays[argument - firstArray].Depth + 1);
                }
                if (nesting > 127) throw new CompilationException("Excessively nested CLR type");
                if (arguments.Any(instances.ByRefLike))
                    throw new CompilationException("A ref struct cannot be a generic type argument");
                string instance = instances.Construct(definition, arguments);
                arrays.Add((instance, nesting, flags.ToArray()));
                constructions.Add((instance, caller, contract, member));
                continue;
            }
            string type = ClrType(element);
            if (instances.ByRefLike(type)) throw new CompilationException("A ref struct cannot be an array element");
            int depth = element >= firstArray ? arrays[element - firstArray].Depth + 1 : 1;
            if (rank is < 1 or > 32 || depth > 127 ||
                element < firstArray && element is not (>= 1 and <= 4 or >= 6 and < 65536) &&
                Tsnet.Mlir.MlirClrType.ImportIndex(type) == 0 && Tsnet.Mlir.MlirClrType.StructIndex(type) == 0 &&
                !Tsnet.Mlir.MlirClrType.EnumIndex(type, out _))
                throw new CompilationException("Invalid CLR array type");
            arrays.Add((Tsnet.Mlir.MlirClrType.Rectangular(type, rank), depth, [1, .. ArgumentFlags(element, encoded != element)]));
        }
        c.DotnetAttributeTypes = new string[r.id()];
        for (int i = 0; i < c.DotnetAttributeTypes.Length; i++)
            c.DotnetAttributeTypes[i] = ClrType(r.id());
        Dictionary<int, (int Symbol, int Call, bool Forward)> constructors = [];
        Dictionary<int, string[]> annotations = [];
        Dictionary<(int Owner, bool Static, string Name), string[]> fieldTags = [];
        Dictionary<(int Owner, int Method, int Position), string[]> interfaceTags = [];
        HashSet<int> pointerElements = [];
        if (contractCount != 0)
        {
            // Member signatures can refer to constructed types, but closing their
            // inheritance chains must wait until all parent declarations exist.
            MlirClrType[] signatures = instances.SignatureTypes();
            List<DotnetReference> members = [.. c.DotnetReferences];
            for (int i = 0; i < contractCount; i++)
            {
                int index = importedCount + enumCount + i;
                string[] tags = r.Strings();
                if (tags.Length > 0) annotations.Add(index, tags);
                c.DotnetClasses[index] = ReadContract(r, signatures, index, ClrType, SignatureFlags, pointerElements, fieldTags, interfaceTags, members, c.DotnetMemberBodies, constructors);
            }
            c.DotnetReferences = members.ToArray();
        }
        c.DotnetClasses = instances.All();
        if (assemblyTags.Length + moduleTags.Length + entryTags.Length != 0)
            c.DotnetAssemblyAttributes = new(
                DotnetReference.BindAttributes(c, assemblyTags, AttributeTargets.Assembly),
                DotnetReference.BindAttributes(c, moduleTags, AttributeTargets.Module),
                DotnetReference.BindAttributes(c, entryTags, AttributeTargets.Method));
        if (contractCount > 0 && c.DotnetClasses.Any(t => t is { IsStruct: true, DeclaredFields: not null }))
            new DotnetTypeInstances(c.DotnetClasses).ValidateStructFields(importedCount + enumCount);
        foreach (int element in pointerElements)
            if (!c.DotnetClasses[element - 1].IsUnmanaged)
                throw new CompilationException("Ptr requires an unmanaged element type");
        for (int i = importedCount + enumCount; i < importedCount + enumCount + contractCount; i++)
            c.DotnetClasses[i] = DotnetReference.BindTypeAttributes(c, i, annotations.GetValueOrDefault(i) ?? [], fieldTags, interfaceTags);
        if (c.DotnetMemberBodies.Count != 0)
        {
            CheckOperators(c);
            CheckImplementedContracts(c);
            CheckOverrides(c);
            foreach ((int symbol, Tsnet.Mlir.MlirMethodExport method) in c.DotnetMemberBodies)
                if (method.Bounds?.Any(row => row.Length > 0) == true)
                    c.DotnetBounds.Add(symbol, method.Bounds);
        }
        count = r.id();
        for (int i = 0; i < count; i++)
        {
            int target = MlirClrType.ImportIndex(ClrType(r.id()));
            int value = r.id();
            string signature = value == 0 ? null : ClrType(value);
            int source = Math.Max(MlirClrType.ImportIndex(signature), MlirClrType.StructIndex(signature));
            if (!MlirClrType.CanUpcast(c.DotnetClasses, source, target))
                throw new CompilationException($"The assigned object does not implement CLR interface {c.DotnetClasses[target - 1].Name}");
        }
        count = r.id();
        for (int i = 0; i < count; i++)
        {
            int symbol = r.id();
            int bindingType = r.id();
            string signature = ClrType(bindingType);
            int mode = r.id();
            (string type, System.Reflection.ParameterAttributes direction) = ParameterMode(signature, mode, c.DotnetClasses);
            if (SignatureFlags(bindingType, mode) is byte[] flags) c.DotnetNullability.Add(symbol, flags);
            if (direction != System.Reflection.ParameterAttributes.None) c.DotnetDirections.Add(symbol, direction);
            int owner = r.id();
            string[] attributes = r.Strings();
            if (attributes.Length > 0) c.DotnetAttributes.Add(symbol, attributes);
            string[] returnAttributes = r.Strings();
            if (returnAttributes.Length > 0) c.DotnetReturnAttributes.Add(symbol, returnAttributes);
            string[] propertyAttributes = r.Strings();
            if (propertyAttributes.Length > 0) c.DotnetPropertyAttributes.Add(symbol, propertyAttributes);
            if (r.TupleNames() is string[] labels)
                c.DotnetTupleNames.Add(symbol, DotnetReference.TupleLabels(type, c.DotnetClasses, labels, exporting: true));
            int arity = r.id();
            if (arity != 0)
            {
                int[] names = new int[arity];
                int[][] bounds = new int[arity][];
                for (int j = 0; j < arity; j++)
                {
                    names[j] = r.id();
                    bounds[j] = ReadGenericBounds(r, c.DotnetClasses, ClrType);
                }
                c.DotnetGenerics.Add(symbol, names);
                if (bounds.Any(row => row.Length > 0)) c.DotnetBounds.Add(symbol, bounds);
            }
            if (symbol == 0 || symbol > c.next_symbol || !c.DotnetTypes.TryAdd(symbol, Tsnet.Mlir.MlirClrType.StackType(type)))
                throw new CompilationException("Invalid CLR binding");
            if (type != c.DotnetTypes[symbol]) c.DotnetExactSignatures.Add(symbol, type);
            if (owner != 0) c.DotnetOwners.Add(symbol, owner);
        }
        foreach ((string signature, int caller, int contract, int member) in constructions)
        {
            string declaringType = contract == 0 ? null : ClrType(contract);
            int owner = Math.Max(MlirClrType.ImportIndex(declaringType), MlirClrType.StructIndex(declaringType));
            DotnetReference.CheckTypeBounds(c, signature, caller,
                owner == 0 ? null : c.DotnetClasses[owner - 1].ParameterBounds,
                member == 0 ? null : c.DotnetReferences[member - 1].Method.Bounds);
        }
        Dictionary<int, int> callerClasses = [];
        Dictionary<int, int[]> delegateOverloads = [];
        Dictionary<(int Array, int Member), int> arrayMethods = [];
        List<DotnetReference> additional = [];
        Dictionary<(string Operation, int Arity), int> taskMethods = [];
        DotnetTypeInstances taskTypes = null;
        count = r.id();
        for (int i = 0; i < count; i++)
        {
            int node = r.id(), array = r.id(), method = array == 0 ? 0 : r.id();
            int reference = r.id();
            if (r.id() != 0) c.DotnetBaseCalls.Add(node);
            int callerClass = r.id();
            if (callerClass != 0)
            {
                string type = ClrType(callerClass);
                callerClasses.Add(node, Math.Max(MlirClrType.ImportIndex(type), MlirClrType.StructIndex(type)));
            }
            int delegateType = r.id();
            if (delegateType != 0)
            {
                c.DotnetDelegates.Add(node, ClrType(delegateType));
                int alternatives = r.id();
                if (alternatives != 0)
                {
                    int[] group = [reference, .. Enumerable.Range(0, alternatives).Select(_ => r.id())];
                    if (group.Any(id => id <= 0 || id > c.DotnetReferences.Length))
                        throw new CompilationException("Invalid CLR method group");
                    delegateOverloads.Add(node, group.Distinct().ToArray());
                }
            }
            int receiver = r.id(), local = r.id(), arity = r.id();
            if (receiver != 0)
            {
                string type = ClrType(receiver);
                int index = Math.Max(MlirClrType.ImportIndex(type), MlirClrType.StructIndex(type));
                if (index == 0 ? !MlirClrType.IsGenericSlot(type) : c.DotnetClasses[index - 1] is { Definition: 0, Arity: > 0 })
                    throw new CompilationException("Invalid CLR receiver");
                c.DotnetReceiverTypes.Add(node, type);
            }
            if (array != 0)
            {
                if (reference != 0 || local != 0 || arity != 0) throw new CompilationException("Invalid CLR array call");
                if (!arrayMethods.TryGetValue((array, method), out reference))
                {
                    string name = is_text(method, "Get", c) ? "Get" : is_text(method, "Set", c) ? "Set" :
                        is_text(method, "GetLength", c) ? "GetLength" : throw new CompilationException("Unknown CLR array method");
                    additional.Add(DotnetReference.ArrayMethod(ClrType(array), name));
                    reference = c.DotnetReferences.Length + additional.Count;
                    arrayMethods.Add((array, method), reference);
                }
            }
            else if (reference == 0 && local == 0)
            {
                string operation = r.Name();
                if (!taskMethods.TryGetValue((operation, arity), out reference))
                {
                    taskTypes ??= new(c.DotnetClasses);
                    additional.Add(DotnetReference.TaskOperation(operation, arity, c.DotnetClasses, taskTypes));
                    reference = c.DotnetReferences.Length + additional.Count;
                    taskMethods.Add((operation, arity), reference);
                }
            }
            else if (reference > c.DotnetReferences.Length || (reference == 0) != (local != 0) ||
                local != 0 && !(delegateType != 0 ? c.DotnetTypes.ContainsKey(local) : c.DotnetGenerics.ContainsKey(local)))
                throw new CompilationException("Invalid CLR call");
            // A local delegate target without an export directive is an
            // anonymous method. Keep its exact signature through MLIR.
            if (delegateType != 0 && local != 0) c.DotnetOwners.TryAdd(local, 0);
            if (reference > 0 && reference <= c.DotnetReferences.Length && c.DotnetReferences[reference - 1].Literal is DBNull)
            {
                // A null constant has no field storage or receiver. Give flow analysis
                // the same node it sees for a source-level null literal.
                if (arity != 0 || get_node(node, c).children != 0) throw new CompilationException("Invalid CLR null constant");
                set_node_kind(node, NodeKind.Null, c);
                set_node_left(node, 0, c);
            }
            else c.DotnetCalls.Add(node, (reference, local, Enumerable.Range(0, arity).Select(_ => ClrType(r.id())).ToArray()));
            int member = r.id();
            if (member != 0)
            {
                int line = r.id(), arguments = r.id();
                c.DotnetCallers.Add(node, (member, line, Enumerable.Range(0, arguments).Select(_ => r.id()).ToArray()));
            }
        }
        if (taskTypes != null) c.DotnetClasses = taskTypes.All();
        if (additional.Count != 0) c.DotnetReferences = [.. c.DotnetReferences, .. additional];
        Dictionary<int, string> argumentTypes = [];
        count = r.id();
        for (int i = 0; i < count; i++)
        {
            int node = r.id();
            if (node == 0 || node > c.node_store.count() || get_node(node, c).kind is not (NodeKind.Assert or NodeKind.Spread) ||
                !argumentTypes.TryAdd(node, ClrType(r.id())))
                throw new CompilationException("Invalid CLR argument type");
        }
        foreach ((int node, string type) in argumentTypes)
            if (type is "i64" or "ui64" or "nint" or "nuint" && get_node(node, c).kind == NodeKind.Assert)
                c.WideAssertions.Add(node, Tsnet.Mlir.MlirClrType.StackType(type));
        foreach ((int _, int call, bool forward) in constructors.Values)
            if (forward) c.DotnetForwardedBaseCalls.Add(call);
        if (c.DotnetCalls.Count != 0) DotnetReference.ResolveOverloads(c, argumentTypes, callerClasses, delegateOverloads);
        if (constructors.Count != 0) BindBaseConstructors(c, constructors);
        if (!r.AtEnd) { print("tsnetc: trailing frontend IR data"); exit(1); }

        string ClrType(int kind) => kind switch
        {
            1 => "i32", 2 => "f64", 3 => "i1", 4 => "!tsnet.string", 5 => "void",
            6 => "byte", 7 => "sbyte", 8 => "short", 9 => "ushort", 10 => "char", 11 => "float", 12 => "uint",
            13 => "i64", 14 => "ui64", 15 => "nint", 16 => "nuint",
            >= firstArray when kind - firstArray < arrays.Count => arrays[kind - firstArray].Type,
            >= firstArray => throw new CompilationException("Invalid CLR array reference"),
            >= firstLocal when kind - firstLocal < localCount =>
                c.DotnetClasses[importedCount + kind - firstLocal].SignatureName(importedCount + kind - firstLocal + 1),
            int index when index > 65536 && index - 65536 <= importedCount =>
                c.DotnetClasses[index - 65537].SignatureName(index - 65536),
            int index when index >= 32768 && index < 32768 + 17 => "!clr.t" + (index - 32768),
            int index when index >= 32 && index < 32768 => "!clr.m" + (index - 32),
            _ => throw new CompilationException("Invalid CLR type")
        };

    }

    static bool SignatureHasArrayFamily(int first, int fieldId, Compiler c)
    {
        for (int field = first; field != 0; field = get_field(field, c).next)
            if (field == fieldId) return true;
        return false;
    }

    static bool IsCallbackSignatureField(int fieldId, Compiler c)
    {
        for (int typeId = 1; typeId <= c.type_store.count(); typeId++)
        {
            var type = get_type(typeId, c);
            if (type.kind == TypeKind.CallbackSignature && SignatureHasArrayFamily(type.fields, fieldId, c))
                return true;
        }
        return false;
    }
}
