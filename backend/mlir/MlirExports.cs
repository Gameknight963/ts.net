using System.Reflection;

namespace Tsnet.Mlir;

public enum ClrObjectConversion { None, Box, Cast }
public enum ClrMember { Static, Constructor, Base, Method, Getter, Setter, FieldGet, FieldSet, FieldAddress, ElementAddress }
public sealed record MlirAssemblyAttributes(MlirCustomAttribute[]? Assembly, MlirCustomAttribute[]? Module,
    MlirCustomAttribute[]? EntryPoint);

public sealed record MlirCustomAttribute(int Type, string[] Parameters, byte[] Blob, int Position = -1);
public sealed record MlirFieldExport(string Type, FieldAttributes Attributes, byte[]? Nullability = null, string?[]? TupleNames = null)
{
    public int? Offset { get; init; }
    public MlirCustomAttribute[]? CustomAttributes { get; init; }
    public bool ReadOnly => (Attributes & FieldAttributes.InitOnly) != 0;
    public FieldAttributes Access => Attributes & FieldAttributes.FieldAccessMask;
}
public sealed record MlirClrType(string Assembly, string Namespace, string Name, int BaseType = 0,
    bool IsInterface = false, int[]? Interfaces = null, string? EnumUnderlying = null, bool IsSealed = false, bool IsStruct = false, bool IsUnmanaged = false, int Definition = 0, string[]? TypeArguments = null, string? DeclarationName = null)
{
    public IReadOnlyDictionary<int, byte[]>? ParentNullability { get; init; }
    public string? DeclarationNamespace { get; init; }
    public string ImportNamespace => DeclarationNamespace ?? Namespace;
    public GenericParameterAttributes[]? ParameterAttributes { get; init; }
    public string[][]? ParameterBounds { get; init; }
    public (string Scalar, int Contract)[]? ScalarImplementations { get; init; }
    public int Arity => Name.LastIndexOf('`') is >= 0 and int tick &&
        int.TryParse(Name.AsSpan(tick + 1), out int count) ? count : 0;
    public IReadOnlyDictionary<string, object>? EnumMembers { get; init; }
    public bool IsDelegate { get; init; }
    public bool IsSystemObject { get; init; }
    public bool IsAttributeRoot { get; init; }
    public (AttributeTargets Targets, bool Multiple)? AttributeUsage { get; init; }
    public MlirCustomAttribute[]? CustomAttributes { get; init; }
    public bool IsExceptionRoot { get; init; }
    public static bool IsException(IReadOnlyList<MlirClrType>? types, int id) =>
        types != null && Hierarchy(types, id, false).Any(index => types[index - 1].IsExceptionRoot);
    public int[]? UnmanagedSlots { get; init; }
    public static bool FrameworkAssembly(string? assembly)
    {
        if (assembly == null) return false;
        AssemblyName identity = new(assembly);
        string token = Convert.ToHexString(identity.GetPublicKeyToken() ?? []);
        return (identity.Name, token) is ("System.Runtime", "B03F5F7F11D50A3A") or
            ("System.Private.CoreLib", "7CEC85D7BEA7798E") or ("mscorlib", "B77A5C561934E089") or
            ("netstandard", "CC7B13FFCD2DDD51");
    }

    public bool IsByRefLike { get; init; }
    public static bool ByRefLike(string? signature, IReadOnlyList<MlirClrType> types) =>
        StructIndex(signature) is > 0 and int id && types[id - 1].IsByRefLike;
    public bool IsReadOnlyStruct { get; init; }
    public bool ExplicitLayout { get; init; }
    public bool Serializable { get; init; }
    public ushort PackingSize { get; init; }
    public uint Size { get; init; }
    public bool IsClosure { get; init; }
    public MlirMethodExport[]? ContractMethods { get; init; }
    public string[]? TypeParameters { get; init; }
    public IReadOnlyDictionary<string, MlirFieldExport>? DeclaredFields { get; init; }
    public IReadOnlySet<string>? ImplementedProperties { get; init; }
    public IReadOnlyDictionary<string, MlirFieldExport>? StaticFields { get; init; }
    public static string BackingField(string name) => $"<{name}>k__BackingField";
    public bool IsAbstract { get; init; }
    public int AbstractMemberCount { get; init; }
    public bool IsExportedType => Definition == 0 && (EnumMembers != null || ContractMethods != null || DeclaredFields != null);
    public bool IsEnum => EnumUnderlying != null;
    // Local classes use compiler-generated names. Imported classes carry the
    // index of their metadata identity in the same MLIR class type.
    internal const string ImportPrefix = "import:";
    const string Prefix = "!tsnet.clr_class<\"" + ImportPrefix;
    public static string StorageName(int index) => Prefix + index + "\">";
    internal const string StructPrefix = "struct:";
    const string StructStorage = "!tsnet.clr_class<\"" + StructPrefix;
    public string OwnerName(int index) => IsStruct ? StructStorage + index + "\">" : StorageName(index);
    public static int StructIndex(string? type) => StorageIndex(type, StructStorage);
    internal const string TypePrefix = "type:";
    const string TypeStorage = "!tsnet.clr_class<\"" + TypePrefix;
    internal const string MethodPrefix = "method:";
    const string MethodStorage = "!tsnet.clr_class<\"" + MethodPrefix;
    internal const string EnumPrefix = "enum:";
    const string EnumStorage = "!tsnet.clr_class<\"" + EnumPrefix;
    public const string NativeInt = "!tsnet.clr_class<\"native:i\">";
    public const string NativeUInt = "!tsnet.clr_class<\"native:u\">";
    internal const string PointerPrefix = "ptr:";
    const string PointerStorage = "!tsnet.clr_class<\"" + PointerPrefix;
    public static string? Pointer(string? element, IReadOnlyList<MlirClrType> types)
    {
        int index = StructIndex(element);
        if (index > 0) return index <= types.Count && types[index - 1].IsUnmanaged
            ? StructPointer(index) : null;
        return SimplePointer(element);
    }

    public static string StructPointer(int index) => PointerStorage + StructPrefix + index + "\">";

    internal static string? SimplePointer(string? element) =>
        element is "byte" or "sbyte" or "short" or "ushort" or "char" or "i32" or "uint" or "i64" or "ui64" or "nint" or "nuint" or "i1" or "f64" or "float" ||
        element != null && EnumIndex(element, out _) ? PointerStorage + element + "\">" : null;
    public static string? PointerElement(string? type) =>
        type != null && type.StartsWith(PointerStorage, StringComparison.Ordinal) && type.EndsWith("\">", StringComparison.Ordinal)
            ? DecodePointer(type[PointerStorage.Length..^2]) : null;
    internal static string DecodePointer(string name) => name.StartsWith(StructPrefix, StringComparison.Ordinal)
        ? StructStorage + name[StructPrefix.Length..] + "\">" : name;
    const string ReferenceSuffix = ", \"tsnet.byref\">";
    public static string Reference(string element) => $"memref<1x{ElementStorage(element)}{ReferenceSuffix}";
    public static string? ReferenceElement(string? type) =>
        type != null && type.StartsWith("memref<1x", StringComparison.Ordinal) && type.EndsWith(ReferenceSuffix, StringComparison.Ordinal)
            ? type[9..^ReferenceSuffix.Length] : null;

    public static bool ReferenceBound(IReadOnlyList<MlirClrType> types, int id) =>
        id > 0 && types[id - 1] is { IsInterface: false, IsStruct: false, IsEnum: false } type &&
        !(type is { Namespace: "System", Name: "Object" or "ValueType" or "Enum" } && FrameworkAssembly(type.Assembly));

    public static bool ReferenceSlot(IReadOnlyList<MlirClrType> types, bool method, int index, int[][]? methodBounds, string[][]? typeBounds) =>
        method ? methodBounds != null && index < methodBounds.Length && methodBounds[index].Any(id => ReferenceBound(types, id)) :
            typeBounds != null && index < typeBounds.Length && typeBounds[index].Any(parent => ReferenceBound(types, ImportIndex(parent)));

    public static bool IsGenericSlot(string? type) => type != null &&
        (type.StartsWith("!clr.m", StringComparison.Ordinal) || type.StartsWith("!clr.t", StringComparison.Ordinal));
    public static string ArrayElementSignature(string element) => element switch
    {
        NativeInt => "nint", NativeUInt => "nuint",
        "ui8" => "byte", "si8" => "sbyte", "si16" => "short", "ui16" => "ushort", "i16" => "char", "f32" => "float", "ui32" => "uint",
        _ when element.StartsWith(TypeStorage, StringComparison.Ordinal) => "!clr.t" + element[TypeStorage.Length..^2],
        _ when element.StartsWith(MethodStorage, StringComparison.Ordinal) => "!clr.m" + element[MethodStorage.Length..^2],
        _ when element.StartsWith(EnumStorage, StringComparison.Ordinal) => "!clr.e" + element[EnumStorage.Length..^2],
        _ => element
    };
    public static string ElementStorage(string element) => element switch
        {
            "nint" => NativeInt, "nuint" => NativeUInt,
            "byte" => "ui8", "sbyte" => "si8", "short" => "si16", "ushort" => "ui16", "char" => "i16", "float" => "f32", "uint" => "ui32",
            _ when element.StartsWith("!clr.t", StringComparison.Ordinal) => TypeStorage + element[6..] + "\">",
            _ when element.StartsWith("!clr.m", StringComparison.Ordinal) => MethodStorage + element[6..] + "\">",
            _ when EnumIndex(element, out _) => EnumStorage + element[6..] + "\">",
            _ => element
        };
    public static string Rectangular(string element, int rank) =>
        $"memref<{string.Concat(Enumerable.Repeat("?x", rank))}{ElementStorage(element)}>";
    public static int RectangularRank(string? type)
    {
        if (type == null || !type.StartsWith("memref<?x?x", StringComparison.Ordinal)) return 0;
        int offset = 11;
        while (type.AsSpan(offset).StartsWith("?x")) offset += 2;
        return (offset - 7) / 2;
    }
    public static int ArrayClassIndex(string? type)
    {
        if (type == null || !type.StartsWith("memref<?x", StringComparison.Ordinal)) return 0;
        do
        {
            int rank = Math.Max(1, RectangularRank(type));
            type = type[(7 + 2 * rank)..^1];
        } while (type.StartsWith("memref<?x", StringComparison.Ordinal));
        return ImportIndex(type);
    }
    public static bool SameArrayShape(string source, string target)
    {
        while (target.StartsWith("memref<?x", StringComparison.Ordinal))
        {
            int rank = RectangularRank(target);
            if (!source.StartsWith("memref<?x", StringComparison.Ordinal) || RectangularRank(source) != rank) return false;
            int offset = 7 + 2 * Math.Max(1, rank);
            source = source[offset..^1];
            target = target[offset..^1];
        }
        return !source.StartsWith("memref<?x", StringComparison.Ordinal);
    }
    public string SignatureName(int index) => !IsEnum ? OwnerName(index) :
        "!clr.e" + index + (EnumUnderlying is "i64" or "ui64" ? ":" + EnumUnderlying : "");
    public static bool EnumIndex(string type, out int index)
    {
        index = 0;
        if (!type.StartsWith("!clr.e", StringComparison.Ordinal)) return false;
        ReadOnlySpan<char> suffix = type.AsSpan(6);
        int separator = suffix.IndexOf(':');
        if (separator >= 0)
        {
            if (suffix[(separator + 1)..] is not ("i64" or "ui64")) return false;
            suffix = suffix[..separator];
        }
        return int.TryParse(suffix, out index) && index > 0;
    }
    public static string StackType(string signature) =>
        signature is "nint" or "nuint" ? ElementStorage(signature) :
        signature == "float" ? "f64" :
        EnumIndex(signature, out _) && signature.IndexOf(':') is > 0 and int split ? signature[(split + 1)..] :
        signature is "byte" or "sbyte" or "short" or "ushort" or "char" or "uint" || EnumIndex(signature, out _) ? "i32" : signature;
    public static bool IsArray(string? type) => type?.StartsWith("memref<?x", StringComparison.Ordinal) == true;
    public static bool SupportsNullAnnotation(string type) => type == "!tsnet.string" || ImportIndex(type) > 0 || IsArray(type);
    public static int ImportIndex(string? type) => StorageIndex(type, Prefix);
    static int StorageIndex(string? type, string prefix) =>
        type != null && type.StartsWith(prefix, StringComparison.Ordinal) && type.EndsWith("\">", StringComparison.Ordinal) &&
        int.TryParse(type.AsSpan(prefix.Length, type.Length - prefix.Length - 2), out int index) && index > 0 ? index : 0;

    public static bool CanUpcastParameter(IReadOnlyList<MlirClrType>? types, int[][]? bounds, int parameter, int target)
    {
        if (types == null || bounds == null || (uint)parameter >= bounds.Length || target <= 0) return false;
        int[] constraints = bounds[parameter];
        return constraints.Any(id => !types[id - 1].IsInterface) &&
            constraints.Any(id => CanUpcast(types, id, target));
    }

    public static bool CanUpcast(IReadOnlyList<MlirClrType>? types, int source, int target)
    {
        if (types == null || target <= 0 || target > types.Count) return false;
        HashSet<(int, int)>? active = null;
        return Assignable(source, target);

        bool Assignable(int from, int to)
        {
            MlirClrType destination = types[to - 1];
            foreach (int id in Hierarchy(types, from, destination.IsInterface))
            {
                if (id == to) return true;
                MlirClrType candidate = types[id - 1];
                if (destination.ParameterAttributes == null || destination.Definition == 0 ||
                    destination.Definition != candidate.Definition) continue;
                active ??= [];
                if (!active.Add((id, to))) continue;
                bool matches = Matches(candidate, destination);
                active.Remove((id, to));
                if (matches) return true;
            }
            return false;
        }

        bool Matches(MlirClrType candidate, MlirClrType destination)
        {
            for (int i = 0; i < destination.ParameterAttributes!.Length; i++)
            {
                string from = candidate.TypeArguments![i];
                string to = destination.TypeArguments![i];
                if (from == to) continue;
                GenericParameterAttributes direction = destination.ParameterAttributes[i] & GenericParameterAttributes.VarianceMask;
                if (direction == GenericParameterAttributes.None) return false;
                if (direction == GenericParameterAttributes.Contravariant) (from, to) = (to, from);
                // Different arguments require a reference conversion. Primitive
                // numeric conversions and boxing cannot establish variance.
                if (!SameArrayShape(from, to)) return false;
                int left = Math.Max(ImportIndex(from), ArrayClassIndex(from));
                int right = Math.Max(ImportIndex(to), ArrayClassIndex(to));
                if (left == 0 || right == 0 || !Assignable(left, right)) return false;
            }
            return true;
        }
    }

    public static IEnumerable<int> Hierarchy(IReadOnlyList<MlirClrType> types, int source, bool interfaces)
    {
        Stack<int> pending = new();
        HashSet<int> visited = [];
        pending.Push(source);
        while (pending.TryPop(out int current))
        {
            if (current <= 0 || current > types.Count || !visited.Add(current)) continue;
            yield return current;
            MlirClrType type = types[current - 1];
            if (type.BaseType != 0) pending.Push(type.BaseType);
            if (interfaces && type.Interfaces != null)
                foreach (int implemented in type.Interfaces) pending.Push(implemented);
        }
    }
}

public sealed record MlirClrCall(MlirMethodExport Definition, string[] Arguments, string? Local,
    ClrMember Member = ClrMember.Static, string? Owner = null, string? VolatileAssembly = null, string? InitOnlyAssembly = null, string? ReceiverParameter = null, string? ReadOnlyReturnAssembly = null, bool ZeroInitialize = false, string? PointerReceiver = null, string[]? TypeArguments = null)
{
    public ClrObjectConversion ObjectConversion { get; init; }
    public MlirMethodExport? TypeFromHandle { get; init; }
    public string? BoundDelegate { get; init; }
    public bool VirtualTarget { get; init; }
    public bool HasReceiver => Owner != null && Member != ClrMember.Constructor;
    public bool StructReceiver => HasReceiver && MlirClrType.StructIndex(Owner) > 0;
    public bool NeedsReceiverSnapshot => MlirClrType.IsGenericSlot(ReceiverParameter);
    public bool AddressableStruct => StructReceiver || MlirClrType.StructIndex(ReceiverParameter) > 0;
    public string Result => BoundDelegate ?? (Member switch
    {
        ClrMember.Constructor => Owner!,
        ClrMember.FieldAddress or ClrMember.ElementAddress => MlirClrType.Reference(Resolve(Definition.Result)),
        _ => MlirClrType.StackType(Resolve(Definition.Result))
    });
    public IEnumerable<string> Inputs()
    {
        bool receiver = NeedsReceiverSnapshot;
        foreach (string input in SignatureInputs())
        {
            yield return MlirClrType.StackType(input);
            if (!receiver) continue;
            yield return ReceiverParameter!;
            receiver = false;
        }
    }
    public IEnumerable<string> SignatureInputs()
    {
        if (HasReceiver) yield return StructReceiver ? PointerReceiver ?? MlirClrType.Reference(Owner!) :
            ReceiverParameter == null ? Owner! : MlirClrType.Reference(ReceiverParameter);
        if (BoundDelegate != null) yield break;
        foreach (MlirExportParameter p in Definition.Parameters) yield return Resolve(p.Type);
    }
    public IReadOnlyDictionary<string, string>? ResolvedTypes { get; init; }
    public string Resolve(string type) => ResolvedTypes?.GetValueOrDefault(type) ?? type;
}

internal static partial class MlirAssemblyEmitter
{
    static bool EnumConversion(Storage value, Storage scalar, IReadOnlyList<MlirClrType>? types) =>
        value.Kind == Kind.ImportedEnum && types != null && value.Parameter > 0 && value.Parameter <= types.Count &&
        types[value.Parameter - 1].EnumUnderlying is string underlying &&
        scalar == ClrStorage(MlirClrType.StackType(underlying));

    static bool ValidStorageConversion(Storage from, Storage to, IReadOnlyList<MlirClrType>? types, int[][]? bounds) =>
        from.Kind is Kind.Int64 or Kind.UInt64 && to.Kind is Kind.Int64 or Kind.UInt64 ||
        from.Kind is Kind.NativeInt or Kind.NativeUInt && to.Kind == Kind.Int64 ||
        from.Kind == Kind.Int64 && to.Kind is Kind.NativeInt or Kind.NativeUInt ||
        from.Kind == Kind.MethodParameter && to.Kind == Kind.ImportedClass &&
            MlirClrType.CanUpcastParameter(types, bounds, from.Parameter, to.Parameter) ||
        EnumConversion(from, to, types) || EnumConversion(to, from, types) ||
        from.Kind == Kind.Int32 && to.Kind is Kind.UInt8 or Kind.Int8 or Kind.Int16 or Kind.UInt16 or Kind.Char or Kind.UInt32 ||
        to.Kind == Kind.Int32 && from.Kind is Kind.UInt8 or Kind.Int8 or Kind.Int16 or Kind.UInt16 or Kind.Char or Kind.UInt32 ||
        from.Kind is Kind.MethodParameter or Kind.TypeParameter && from == to ||
        ValidReferenceConversion(from, to, types);

    static bool ValidReferenceConversion(Storage from, Storage to, IReadOnlyList<MlirClrType>? types) =>
        from.Kind == Kind.Null && to.Kind is Kind.Value or Kind.Error ||
        from.Rank == to.Rank && from is { Kind: Kind.Array, Length: -1, Nested: {} left } && to is { Kind: Kind.Array, Length: -1, Nested: {} right } &&
        ValidReferenceConversion(left.Type, right.Type, types) ||
        from.Rank == to.Rank && from is { Kind: Kind.Array, Length: -1, Element: Kind.ImportedClass } &&
        to is { Kind: Kind.Array, Length: -1, Element: Kind.ImportedClass } &&
        MlirClrType.CanUpcast(types, from.Parameter, to.Parameter) ||
        from.Kind == Kind.ImportedClass && to.Kind == Kind.ImportedClass && MlirClrType.CanUpcast(types, from.Parameter, to.Parameter);

    static bool MatchesPointerOperation(Function function, PointerOperation operation)
    {
        if (function.Inputs is not [{ Kind: Kind.Pointer } pointer, ..]) return false;
        return operation switch
        {
            PointerOperation.Read => function.Inputs.Length == 1 && function.Output == pointer.Item(),
            PointerOperation.Write => function.Inputs.Length == 2 && function.Inputs[1] == pointer.Item() && function.Output.Kind == Kind.Void,
            PointerOperation.Add or PointerOperation.Subtract =>
                function.Inputs is [_, { Kind: Kind.Int32 }] && function.Output == pointer,
            _ => false
        };
    }

    static bool MatchesClrCall(Function function, MlirClrCall call) =>
        (call.PointerReceiver == null || call.StructReceiver && MlirClrType.PointerElement(call.PointerReceiver) == call.Owner) &&
        call.Arguments.Length == call.Definition.GenericParameters.Length &&
        function.Output == ClrStorage(call.Result) &&
        function.Inputs.SequenceEqual(call.Inputs().Select(ClrStorage));

    static int BindClrCall(Plan plan, MlirExternalBinding binding, MlirClrCall call, Dictionary<string, Function> functions,
        Func<Storage, int> ilType, IReadOnlyList<MlirClrType>? types)
    {
        MlirMethodExport signature = call.Definition;
        int method;
        if (call.Local != null) method = functions[call.Local].Method;
        else
        {
            int owner = call.Owner != null ? ilType(ClrStorage(call.Owner)) :
                signature.DeclaringType != 0 ? ilType(ClrStorage(types![signature.DeclaringType - 1].OwnerName(signature.DeclaringType))) :
                plan.Ref(binding.Assembly, signature.Namespace, signature.Type);
            if (MlirClrType.RectangularRank(call.Owner) > 0 && signature.Method == "GetLength")
                owner = plan.Ref("System.Runtime", "System", "Array");
            if (call.Member is ClrMember.FieldGet or ClrMember.FieldSet or ClrMember.FieldAddress)
                return plan.FieldReference(owner, signature.Method,
                    ilType(ClrStorage(call.Member == ClrMember.FieldSet ? signature.Parameters[0].Type : signature.Result)),
                    call.VolatileAssembly == null ? 0 : plan.Ref(call.VolatileAssembly, "System.Runtime.CompilerServices", "IsVolatile"));
            method = plan.Method(6, owner, signature.Method, ilType(ClrStorage(signature.Result)),
                signature.Parameters.Select(p => ilType(ClrStorage(p.Type))).ToArray(), flags: call.Owner == null ? 0 : 1);
            plan.RequiredParameterModifiers(method, signature.Parameters);
            if (call.ReadOnlyReturnAssembly != null)
                plan.RequiredReturnModifier(method, plan.Ref(call.ReadOnlyReturnAssembly, "System.Runtime.InteropServices", "InAttribute"));
            if (call.InitOnlyAssembly != null)
                plan.RequiredReturnModifier(method, plan.Ref(call.InitOnlyAssembly, "System.Runtime.CompilerServices", "IsExternalInit"));
            foreach (string parameter in signature.GenericParameters) plan.GenericParameter(method, parameter);
        }
        return call.Arguments.Length == 0 ? method :
            plan.SpecializeMethod(method, call.Arguments.Select(t => ilType(ClrStorage(t))).ToArray());
    }

    static Storage RectangularStorage(Storage element, int rank)
    {
        if (rank is >= 2 and <= 32 && element is { Kind: Kind.Array, Length: -1 })
            return new(Kind.Array, Element: Kind.Array, Nested: new(element), Rank: rank);
        if (rank is < 2 or > 32 || element.Kind is not (Kind.UInt8 or Kind.Int8 or Kind.UInt16 or Kind.Char or Kind.UInt32 or Kind.Int64 or Kind.UInt64 or Kind.NativeInt or Kind.NativeUInt or Kind.Int16 or Kind.Int32 or Kind.Boolean or Kind.Double or Kind.Single or Kind.String or Kind.ImportedClass or Kind.ImportedStruct or Kind.ImportedEnum or Kind.MethodParameter or Kind.TypeParameter))
            throw Unsupported("Unsupported CLR rectangular array");
        return new(Kind.Array, Element: element.Kind, Parameter: element.Parameter, Rank: rank);
    }

    static Storage PointerStorage(string type)
    {
        if (MlirClrType.StructIndex(type) == 0 && MlirClrType.SimplePointer(type) == null) throw Unsupported("Expected an unmanaged pointer element");
        Storage element = ClrStorage(type);
        return new(Kind.Pointer, Element: element.Kind, Parameter: element.Parameter);
    }

    static Storage ClrStorage(string type) => type switch
    {
        _ when MlirClrType.PointerElement(type) is string target => PointerStorage(target),
        _ when MlirClrType.ReferenceElement(type) is string element =>
            ManagedReferenceStorage(ClrStorage(MlirClrType.ArrayElementSignature(element))),
        "nint" or MlirClrType.NativeInt => new(Kind.NativeInt), "nuint" or MlirClrType.NativeUInt => new(Kind.NativeUInt),
        "i64" => new(Kind.Int64), "ui64" => new(Kind.UInt64),
        "i32" => new(Kind.Int32), "f64" => new(Kind.Double), "float" => new(Kind.Single), "i1" => new(Kind.Boolean),
        "byte" => new(Kind.UInt8), "ushort" => new(Kind.UInt16), "char" => new(Kind.Char), "uint" => new(Kind.UInt32), "sbyte" => new(Kind.Int8), "short" => new(Kind.Int16),
        "ui32" or "i16" or "ui8" or "si8" or "ui16" or "si16" => ClrStorage(MlirClrType.ArrayElementSignature(type)),
        "memref<?x" + MlirClrType.NativeInt + ">" => new(Kind.Array, Element: Kind.NativeInt),
        "memref<?x" + MlirClrType.NativeUInt + ">" => new(Kind.Array, Element: Kind.NativeUInt),
        "memref<?xi64>" or "memref<?xui64>" or "memref<?xui32>" or "memref<?xi16>" or "memref<?xui8>" or "memref<?xsi8>" or "memref<?xui16>" or "memref<?xsi16>" =>
            new(Kind.Array, Element: ClrStorage(type[9..^1]).Kind),
        "memref<?xi32>" => new(Kind.Array, Element: Kind.Int32),
        "memref<?xf32>" => new(Kind.Array, Element: Kind.Single),
        "memref<?xf64>" => new(Kind.Array, Element: Kind.Double),
        "memref<?xi1>" => new(Kind.Array, Element: Kind.Boolean),
        "memref<?x!tsnet.string>" => new(Kind.Array, Element: Kind.String),
        _ when MlirClrType.RectangularRank(type) is > 1 and int rank => RectangularStorage(ClrStorage(MlirClrType.ArrayElementSignature(type[(7 + 2 * rank)..^1])), rank),
        _ when type.StartsWith("memref<?xmemref<?x", StringComparison.Ordinal) =>
            new(Kind.Array, Element: Kind.Array, Nested: new(ClrStorage(type[9..^1]))),
        _ when type.StartsWith("memref<?x", StringComparison.Ordinal) &&
            MlirClrType.ArrayElementSignature(type[9..^1]) is string parameter &&
            (parameter.StartsWith("!clr.m", StringComparison.Ordinal) || parameter.StartsWith("!clr.t", StringComparison.Ordinal)) =>
            new(Kind.Array, Element: ClrStorage(parameter).Kind, Parameter: ClrStorage(parameter).Parameter),
        _ when type.StartsWith("memref<?x", StringComparison.Ordinal) &&
            MlirClrType.EnumIndex(MlirClrType.ArrayElementSignature(type[9..^1]), out int enumIndex) =>
            new(Kind.Array, Element: Kind.ImportedEnum, Parameter: enumIndex),
        _ when type.StartsWith("memref<?x", StringComparison.Ordinal) && MlirClrType.StructIndex(type[9..^1]) is > 0 and int s =>
            new(Kind.Array, Element: Kind.ImportedStruct, Parameter: s),
        _ when MlirClrType.StructIndex(type) is > 0 and int id => new(Kind.ImportedStruct, Parameter: id),
        _ when MlirClrType.ArrayClassIndex(type) is > 0 and int index =>
            new(Kind.Array, Element: Kind.ImportedClass, Parameter: index),
        _ when MlirClrType.EnumIndex(type, out int e) => new(Kind.ImportedEnum, Parameter: e),
        _ when MlirClrType.ImportIndex(type) is > 0 and int r =>
            new(Kind.ImportedClass, Parameter: r),
        "!tsnet.string" => new(Kind.String), "void" => new(Kind.Void),
        _ when type.StartsWith("!clr.t", StringComparison.Ordinal) && int.TryParse(type.AsSpan(6), out int t) && t is >= 0 and <= 16 =>
            new(Kind.TypeParameter, Parameter: t),
        _ when type.StartsWith("!clr.m", StringComparison.Ordinal) && int.TryParse(type.AsSpan(6), out int i) && i >= 0 =>
            new(Kind.MethodParameter, Parameter: i),
        _ => throw Unsupported($"Unsupported CLR type {type}")
    };

    static void ValidateExports(IReadOnlyDictionary<string, MlirMethodExport> exports, Dictionary<string, Function> functions,
        IReadOnlyList<MlirClrType>? types, IReadOnlyList<MlirConstantExport>? constants)
    {
        HashSet<(string, string, string)> names = [];
        HashSet<(string, string, string, int, string)> signatures = [];
        foreach ((string symbol, MlirMethodExport export) in exports)
        {
            string name = $"{export.Type}.{export.Method}";
            names.Add((export.Namespace, export.Type, export.Method));
            string inputs = string.Join(",", export.Parameters.Select(parameter => parameter.Type));
            if (export.Operator && export.Method is "op_Implicit" or "op_Explicit" or "op_CheckedExplicit")
                inputs += "->" + export.Result;
            if (!signatures.Add((export.Namespace, export.Type, export.Method, export.GenericParameters.Length, inputs)))
                throw Unsupported($"Duplicate @dotnet export {name}");
            IEnumerable<Storage> parameters = export.Parameters.Select(parameter => ClrStorage(MlirClrType.StackType(parameter.Type)));
            if (!functions.TryGetValue(symbol, out Function? function))
                throw Unsupported($"Missing @dotnet method {name}");
            if (export.InstanceType != 0)
            {
                int receiver = export.InstanceType;
                if (types![receiver - 1].Arity is > 0 and int arity)
                {
                    if (function.Inputs is not [{ Parameter: > 0 and int self }, ..] || self > types.Count ||
                        types[self - 1].Definition != receiver ||
                        !types[self - 1].TypeArguments!.SequenceEqual(Enumerable.Range(0, arity).Select(i => "!clr.t" + i)))
                        throw Unsupported($"Incorrect generic receiver for {name}");
                    receiver = self;
                }
                Storage instance = ClrStorage(types[receiver - 1].OwnerName(receiver));
                parameters = parameters.Prepend(types[receiver - 1].IsStruct ? ManagedReferenceStorage(instance) : instance);
            }
            if (function.Source.Blocks.IsEmpty ||
                function.Source.Visibility != "public" || function.Output != ClrStorage(MlirClrType.StackType(export.Result)) ||
                !function.Inputs.SequenceEqual(parameters))
                throw Unsupported($"@dotnet export {name} requires a standalone method without hidden parameters");
        }
        if (constants != null)
        {
            foreach (MlirConstantExport field in constants)
                if (!names.Add((field.Namespace, field.Type, field.Name)))
                    throw Unsupported($"Duplicate @dotnet export {field.Type}.{field.Name}");
            foreach (MlirConstantExport field in constants) CheckNested(field.Namespace, field.Type);
        }
        foreach (MlirMethodExport export in exports.Values) CheckNested(export.Namespace, export.Type);
        if (types != null)
            foreach (MlirClrType type in types)
                if (type.IsExportedType) CheckNested(type.Namespace, type.Name);

        void CheckNested(string space, string type)
        {
            string[] parts = type.Split('+');
            for (int i = 1; i < parts.Length; i++)
            {
                string owner = string.Join("+", parts, 0, i);
                if (names.Contains((space, owner, parts[i])))
                    throw Unsupported($"Nested type {owner}+{parts[i]} conflicts with an @dotnet member");
            }
        }
    }
}
