using System.Collections.Immutable;
using System.Globalization;
using System.Text;

namespace Tsnet.Mlir;

public enum PointerOperation { None, Read, Write, Add, Subtract }
public sealed record MlirExternalBinding(string Assembly, string Namespace, string Type, string Method)
{
    public PointerOperation Pointer { get; init; }
    public MlirClrCall? ClrCall { get; init; }
    public static readonly MlirExternalBinding UInt32Division = new("", "", "UInt32", "div");
    public static readonly MlirExternalBinding UInt32Remainder = new("", "", "UInt32", "rem");
    public static readonly MlirExternalBinding Int32Division = new("", "", "Int32", "div");
    public static readonly MlirExternalBinding Int32Remainder = new("", "", "Int32", "rem");
    internal int DivisionOpcode => this == Int32Division ? 0x5b : this == UInt32Division ? 0x5c :
        this == Int32Remainder ? 0x5d : this == UInt32Remainder ? 0x5e : 0;
}
public sealed record MlirConstantExport(string Namespace, string Type, string Name, string Signature, object Value);
public sealed record MlirExportParameter(string Name, string Type, object? Default = null,
    System.Reflection.ParameterAttributes Direction = System.Reflection.ParameterAttributes.None, bool ParamArray = false, string? RequiredInAssembly = null,
    byte[]? Nullability = null)
{
    public bool Nullable => Nullability is [2, ..] && MlirClrType.SupportsNullAnnotation(Type);
}
public sealed record MlirMethodExport(string Namespace, string Type, string Method, MlirExportParameter[] Parameters,
    string Result, string[] GenericParameters, bool Extension = false, int[][]? Bounds = null, bool ReadOnlyReturn = false)
{
    public System.Reflection.MethodAttributes Access { get; init; } = System.Reflection.MethodAttributes.Public;
    public bool Accessor { get; init; }
    public bool ReadOnlyReceiver { get; init; }
    public bool SpanElement { get; init; }
    public bool Operator { get; init; }
    public bool Indexer => Accessor && Parameters.Length > (Result == "void" ? 1 : 0);
    public string? EventName { get; init; }
    public int DeclaringType { get; init; }
    public bool StaticMember { get; init; }
    public bool Override { get; init; }
    public bool NullableReturn => ReturnNullability is [2, ..] && MlirClrType.SupportsNullAnnotation(Result);
    public byte[]? ReturnNullability { get; init; }
    public bool SetsRequiredMembers { get; init; }
    public MlirCustomAttribute[]? CustomAttributes { get; init; }
    public MlirCustomAttribute[]? PropertyAttributes { get; init; }
    public IReadOnlyDictionary<int, string?[]>? TupleNames { get; init; }
    public int InstanceType => StaticMember ? 0 : DeclaringType;
    public int ReceiverCount => InstanceType == 0 ? 0 : 1;
}
public sealed class MlirStringRepresentationException(string message) : Exception(message);

// A deliberately limited IL lowering, not an optimizer. Only verified snapshots
// obtained by MlirSession are accepted; the emitter has no public raw-DTO entry.
internal static partial class MlirAssemblyEmitter
{
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    static readonly MlirExternalBinding ToInt32Binding = new("Tsnet.Runtime", "", "Js", "ToInt32");
    static readonly MlirExternalBinding NumericIndexBinding = new("Tsnet.Runtime", "", "Js", "IndexGetNumberKey");
    static readonly MlirExternalBinding NumericIndexReadBinding = new("Tsnet.Runtime", "", "Js", "IndexGetNumber");
    static readonly MlirExternalBinding NumericIndexStoreBinding = new("Tsnet.Runtime", "", "Js", "IndexSetNumberKeyValue");
    static readonly MlirExternalBinding Uint32ArrayStoreBinding = new("Tsnet.Runtime", "", "Js", "MlirWriteUint32Array");
    static readonly MlirExternalBinding Uint8ArrayStoreBinding = new("Tsnet.Runtime", "", "Js", "MlirWriteUint8Array");
    static readonly MlirExternalBinding Uint16ArrayStoreBinding = new("Tsnet.Runtime", "", "Js", "MlirWriteUint16Array");
    static readonly MlirExternalBinding Int32ArrayStoreBinding = new("Tsnet.Runtime", "", "Js", "MlirWriteInt32Array");
    static readonly MlirExternalBinding Uint8ArrayReadBinding = new("Tsnet.Runtime", "", "Js", "MlirReadByteNumber");
    static readonly MlirExternalBinding Uint16ArrayReadBinding = new("Tsnet.Runtime", "", "Js", "MlirReadUint16Array");
    static readonly MlirExternalBinding Int32ArrayReadBinding = new("Tsnet.Runtime", "", "Js", "MlirReadInt32Array");
    static readonly MlirExternalBinding EqualBinding = new("Tsnet.Runtime", "", "Js", "Equal");
    static readonly MlirExternalBinding UndefinedBinding = new("Tsnet.Runtime", "", "Js", "GetUndefined");
    static readonly MlirExternalBinding NullBinding = new("Tsnet.Runtime", "", "Js", "MlirNull");
    static readonly MlirExternalBinding BoxStringBinding = new("Tsnet.Runtime", "", "Js", "MlirBoxString");
    static readonly MlirExternalBinding CollectionViewBlockBinding = new("Tsnet.Runtime", "", "Js", "MlirCollectionViewBlock");
    enum Kind { Double, Boolean, Int32, Int64, UInt64, NativeInt, NativeUInt, Index, Array, Pointer, ManagedReference, ByteReadBuffer, ByteRecord, ByteView, Uint16View, TextDecoder, String, Value, Null, Number, OptionalBoolean, OptionalString,
        CollectionBlock, CollectionView, ClrRecord, ClrRecordList, RecordListResult, ClrRecordMap, ClrNumericRecordMap, ClrOrderedRecordMap, ClrList, ClrWeakMap,
        ClrRecordSelf, ClrRecordSelfList, ClrRecordSelfOrderedMap, ClrDelegate, ClrNumberDelegate, ClrNumberDelegateList, Error, MethodParameter, TypeParameter, ImportedClass, ImportedStruct, ImportedEnum,
        UInt8, Int8, Int16, UInt16, Char, Single, UInt32,
        ClrNumberUnaryDelegate, ClrNumberPromise, ClrNumberResolver, ClrNumberExecutor, ClrNumberPromiseList, ClrStringArrayList,
        ClrNumberArrayPromise, ClrNumberArrayDelegate, Uint32Array, Uint16Array, Int32Array, NumericArray, BitArray, StringArray, NumberStringArray, NumericMap, NumericSet, RegExp, RegExpArray, RegExpMatch, StringOrRegExp, StringOrByteView, PrimitiveValue, Void }
    sealed record NestedArray(Storage Type);
    readonly record struct Storage(Kind Kind, long Length = -1, Kind Element = Kind.Double, RecordLayout? Layout = null,
        DelegateSignature? Signature = null, ListElement? List = null, int Parameter = 0, NestedArray? Nested = null, int Rank = 1)
    {
        public Storage Item() => Nested?.Type ?? new(Element, Layout: Layout, Signature: Signature, List: List, Parameter: Parameter);
        public int IlType => Kind switch
        {
            Kind.Double => -3, Kind.Single => -25, Kind.UInt32 => -18, Kind.Boolean => -2, Kind.Int32 => -6,
            Kind.UInt8 => -20, Kind.UInt16 => -21, Kind.Int8 => -22, Kind.Int16 => -23, Kind.Char => -24,
            Kind.MethodParameter => AssemblyPlan.MethodParameter(Parameter),
            Kind.TypeParameter => AssemblyPlan.TypeParameter(Parameter),
            Kind.Int64 or Kind.Index => -16, Kind.UInt64 => -26, Kind.NativeInt => -9, Kind.NativeUInt => -27,
            Kind.ByteReadBuffer => -13,
            Kind.Array => Element switch { Kind.Boolean => -14, Kind.String => -15, Kind.Value => -7, _ => -12 },
            Kind.String or Kind.OptionalString => -4, Kind.Value or Kind.Null => -5, Kind.Number => -10, Kind.OptionalBoolean => -11, _ => -1
        };
    }
    sealed record ListElement(Storage Type);
    sealed class DelegateSignature(Storage[] parameters, Storage result) : IEquatable<DelegateSignature>
    {
        internal readonly Storage[] Parameters = parameters;
        internal readonly Storage Result = result;
        public bool Equals(DelegateSignature? other) =>
            other != null && Result == other.Result && Parameters.AsSpan().SequenceEqual(other.Parameters);
        public override bool Equals(object? other) => other is DelegateSignature signature && Equals(signature);
        public override int GetHashCode()
        {
            var hash = new HashCode();
            hash.Add(Result);
            foreach (var parameter in Parameters) hash.Add(parameter);
            return hash.ToHashCode();
        }
    }
    static InvalidDataException Unsupported(string message) => new("MLIR IL output: " + message);
    static string Text(string? hex)
    {
        try { return Utf8.GetString(Convert.FromHexString(hex ?? throw Unsupported("Missing byte string"))); }
        catch (Exception error) when (error is DecoderFallbackException or FormatException)
        {
            throw new InvalidDataException("MLIR IL output requires valid UTF-8 byte strings.", error);
        }
    }
    static ulong Bits(MlirAttribute attr) => ulong.Parse(attr.Hex ?? throw Unsupported("Missing constant bits"), NumberStyles.HexNumber, CultureInfo.InvariantCulture);
    static Storage Type(MlirType t) => t.Kind switch
    {
        "f64" => new(Kind.Double),
        "f32" => new(Kind.Single),
        "string" => new(Kind.String),
        "value" => new(Kind.Value),
        "null" => new(Kind.Null),
        "number" => new(Kind.Number),
        "optional_boolean" => new(Kind.OptionalBoolean),
        "optional_string" => new(Kind.OptionalString),
        "collection_block" => new(Kind.CollectionBlock),
        "collection_view" => new(Kind.CollectionView),
        "uint8_array" => new(Kind.ByteReadBuffer),
        "byte_record" => new(Kind.ByteRecord),
        "byte_view" => new(Kind.ByteView),
        "uint16_view" => new(Kind.Uint16View),
        "text_decoder" => new(Kind.TextDecoder),
        "error" => new(Kind.Error, Layout: t.Fields.IsEmpty ? null :
            new RecordLayout(t.Fields.Select(field => (Text(field.NameHex), UnborrowedType(field.Type))))),
        "uint32_array" => new(Kind.Uint32Array),
        "uint16_array" => new(Kind.Uint16Array),
        "int32_array" => new(Kind.Int32Array),
        "numeric_array" => new(Kind.NumericArray),
        "bit_array" => new(Kind.BitArray),
        "string_array" => new(Kind.StringArray),
        "number_string_array" => new(Kind.NumberStringArray),
        "numeric_map" => new(Kind.NumericMap),
        "numeric_set" => new(Kind.NumericSet),
        "regexp" => new(Kind.RegExp),
        "regexp_array" => new(Kind.RegExpArray),
        "regexp_match" => new(Kind.RegExpMatch),
        "string_or_regexp" => new(Kind.StringOrRegExp),
        "string_or_byte_view" => new(Kind.StringOrByteView),
        "primitive_value" => new(Kind.PrimitiveValue),
        "clr_delegate" when !t.Inputs.IsDefault && t.Inputs.Length <= 16 && !t.Outputs.IsDefault && t.Outputs.Length <= 1 =>
            new(Kind.ClrDelegate, Signature: new(t.Inputs.Select(UnborrowedType).ToArray(),
                t.Outputs.IsEmpty ? new(Kind.Void) : UnborrowedType(t.Outputs[0]))),
        "clr_number_delegate" => new(Kind.ClrNumberDelegate),
        "clr_number_delegate_list" => new(Kind.ClrNumberDelegateList),
        "clr_number_unary_delegate" => new(Kind.ClrNumberUnaryDelegate),
        "clr_number_promise" => new(Kind.ClrNumberPromise),
        "clr_number_resolver" => new(Kind.ClrNumberResolver),
        "clr_number_executor" => new(Kind.ClrNumberExecutor),
        "clr_number_promise_list" => new(Kind.ClrNumberPromiseList),
        "clr_string_array_list" => new(Kind.ClrStringArrayList),
        "clr_number_array_promise" => new(Kind.ClrNumberArrayPromise),
        "clr_number_array_delegate" => new(Kind.ClrNumberArrayDelegate),
        "clr_list" when t.Element is {} element => new(Kind.ClrList, List: new(UnborrowedType(element))),
        "clr_weak_map" when t.Element is {} element => new(Kind.ClrWeakMap, List: new(UnborrowedType(element))),
        "clr_class" when Text(t.DataHex) == "native:i" => new(Kind.NativeInt),
        "clr_class" when Text(t.DataHex) == "native:u" => new(Kind.NativeUInt),
        "clr_class" when Text(t.DataHex).StartsWith(MlirClrType.PointerPrefix, StringComparison.Ordinal) =>
            PointerStorage(MlirClrType.DecodePointer(Text(t.DataHex)[MlirClrType.PointerPrefix.Length..])),
        "clr_class" when Text(t.DataHex).StartsWith(MlirClrType.StructPrefix, StringComparison.Ordinal) =>
            new(Kind.ImportedStruct, Parameter: int.Parse(Text(t.DataHex).AsSpan(MlirClrType.StructPrefix.Length))),
        "clr_class" when Text(t.DataHex).StartsWith(MlirClrType.ImportPrefix, StringComparison.Ordinal) =>
            new(Kind.ImportedClass, Parameter: int.Parse(Text(t.DataHex).AsSpan(MlirClrType.ImportPrefix.Length))),
        "clr_class" when Text(t.DataHex).StartsWith(MlirClrType.TypePrefix, StringComparison.Ordinal) =>
            new(Kind.TypeParameter, Parameter: int.Parse(Text(t.DataHex).AsSpan(MlirClrType.TypePrefix.Length))),
        "clr_class" when Text(t.DataHex).StartsWith(MlirClrType.MethodPrefix, StringComparison.Ordinal) =>
            new(Kind.MethodParameter, Parameter: int.Parse(Text(t.DataHex).AsSpan(MlirClrType.MethodPrefix.Length))),
        "clr_class" when Text(t.DataHex).StartsWith(MlirClrType.EnumPrefix, StringComparison.Ordinal) =>
            ClrStorage("!clr.e" + Text(t.DataHex)[MlirClrType.EnumPrefix.Length..]),
        "clr_class" => new(Kind.ClrRecord, Layout: new RecordLayout([], Text(t.DataHex))),
        "clr_record" or "clr_record_list" or "record_list_result" or "clr_record_map" or "clr_numeric_record_map" or "clr_ordered_record_map" => new(t.Kind switch
            { "clr_record_list" => Kind.ClrRecordList, "record_list_result" => Kind.RecordListResult, "clr_record_map" => Kind.ClrRecordMap,
                "clr_numeric_record_map" => Kind.ClrNumericRecordMap, "clr_ordered_record_map" => Kind.ClrOrderedRecordMap,
                _ => Kind.ClrRecord },
            Layout: new RecordLayout(t.Fields.Select(field => (Text(field.NameHex),
                field.Type.Kind switch
                {
                    "clr_record_self" => new Storage(Kind.ClrRecordSelf),
                    "clr_record_self_list" => new Storage(Kind.ClrRecordSelfList),
                    "clr_record_self_ordered_map" => new Storage(Kind.ClrRecordSelfOrderedMap),
                    _ => UnborrowedType(field.Type)
                })))),
        "index" => new(Kind.Index),
        "integer" when t.Signedness == "unsigned" && t.Width == 8 => new(Kind.UInt8),
        "integer" when t.Signedness == "signed" && t.Width == 8 => new(Kind.Int8),
        "integer" when t.Signedness == "unsigned" && t.Width == 16 => new(Kind.UInt16),
        "integer" when t.Signedness == "signed" && t.Width == 16 => new(Kind.Int16),
        "integer" when t.Width == 16 => new(Kind.Char),
        "integer" when t.Signedness == "signless" && t.Width == 1 => new(Kind.Boolean),
        "integer" when t.Signedness == "unsigned" && t.Width == 32 => new(Kind.UInt32),
        "integer" when t.Signedness == "signless" && t.Width == 32 => new(Kind.Int32),
        "integer" when t.Signedness == "unsigned" && t.Width == 64 => new(Kind.UInt64),
        "integer" when t.Signedness == "signless" && t.Width == 64 => new(Kind.Int64),
        "memref" => ArrayType(t),
        "clr_array_ref" when t.IdentityLayout && t.Shape is [1] && t.Element != null =>
            ManagedReferenceStorage(Type(t.Element)),
        "opaque" when Text(t.NamespaceHex) == "poc" && Text(t.DataHex) == "string" => new(Kind.String),
        "opaque" when Text(t.NamespaceHex) == "clr" => ClrStorage("!clr." + Text(t.DataHex)),
        _ => throw Unsupported($"Unsupported type or memory layout ({t.Kind})")
    };
    static Storage UnborrowedType(MlirType type)
    {
        var storage = Type(type);
        return storage.Kind != Kind.ManagedReference ? storage :
            throw Unsupported("Managed references cannot be stored in records or delegates");
    }
    static Storage ManagedReferenceStorage(Storage element) => element.Kind switch
    {
        Kind.Boolean or Kind.String or Kind.Double or Kind.Single or Kind.Int32 or Kind.UInt32 or Kind.Int64 or Kind.UInt64 or Kind.NativeInt or Kind.NativeUInt or Kind.Char or
        Kind.Int8 or Kind.UInt8 or Kind.Int16 or Kind.UInt16 or Kind.ImportedClass or Kind.ImportedStruct or Kind.ImportedEnum or
        Kind.TypeParameter or Kind.MethodParameter or Kind.ByteReadBuffer or Kind.Uint16Array or Kind.Int32Array =>
            new(Kind.ManagedReference, Element: element.Kind, Parameter: element.Parameter),
        Kind.Array when element.Length == -1 => new(Kind.ManagedReference, Element: Kind.Array, Nested: new(element)),
        _ => throw Unsupported("Unsupported managed reference element")
    };

    static Storage ArrayType(MlirType type)
    {
        if (type.IdentityLayout && type.DefaultMemorySpace && type.Shape.Length > 1 &&
            type.Shape.All(dim => dim == -1) && type.Element != null)
            return RectangularStorage(Type(type.Element), type.Shape.Length);
        if (!type.IdentityLayout || !type.DefaultMemorySpace || type.Shape.Length != 1 ||
            type.Shape[0] < -1 || type.Shape[0] > int.MaxValue || type.Element == null)
            throw Unsupported("Unsupported memref shape, layout or memory space");
        if (type.Shape[0] == -1 && type.Element is { Kind: "integer", Width: 8, Signedness: "signless" })
            return new(Kind.ByteReadBuffer);
        var element = Type(type.Element);
        if (element.Kind == Kind.Pointer && type.Shape[0] == 1)
            return new(Kind.Array, 1, Kind.Pointer, Nested: new(element));
        if (element is { Kind: Kind.Array, Length: -1 })
            return new(Kind.Array, type.Shape[0], Kind.Array, Nested: new(element));
        if (element.Kind is Kind.Int32 or Kind.Int64 or Kind.UInt64 or Kind.NativeInt or Kind.NativeUInt or Kind.UInt8 or Kind.Int8 or Kind.UInt16 or Kind.Char or Kind.UInt32 or Kind.Single or Kind.Int16)
            return new(Kind.Array, type.Shape[0], element.Kind);
        if (element.Kind is Kind.ImportedClass or Kind.ImportedStruct or Kind.ImportedEnum or Kind.MethodParameter or Kind.TypeParameter)
            return new(Kind.Array, type.Shape[0], element.Kind, Parameter: element.Parameter);
        if (element.Kind == Kind.RecordListResult && type.Shape[0] == 1)
            return new(Kind.Array, 1, element.Kind, element.Layout, Parameter: element.Parameter);
        if (element.Kind is not (Kind.Double or Kind.Boolean or Kind.String or Kind.Value or Kind.Null or Kind.PrimitiveValue or Kind.ClrRecord or Kind.ClrRecordList or Kind.ClrRecordMap or Kind.ClrNumericRecordMap or Kind.ClrOrderedRecordMap or Kind.ClrList or Kind.ClrDelegate or
            Kind.ClrNumberDelegateList or Kind.ClrNumberUnaryDelegate or Kind.ClrNumberPromise or Kind.ClrNumberResolver or Kind.ClrNumberPromiseList or Kind.ClrStringArrayList or
            Kind.ClrNumberArrayPromise or Kind.ByteReadBuffer or Kind.ByteRecord or Kind.ByteView or Kind.Uint16View or Kind.StringOrByteView or Kind.TextDecoder or Kind.Error or Kind.Uint32Array or Kind.Uint16Array or Kind.Int32Array or Kind.NumericArray or Kind.BitArray or Kind.StringArray or Kind.NumberStringArray or Kind.NumericMap or Kind.NumericSet or Kind.RegExp or Kind.RegExpArray or Kind.RegExpMatch or Kind.ClrWeakMap))
            throw Unsupported("Unsupported memref element type");
        return new(Kind.Array, type.Shape[0], element.Kind, element.Layout, element.Signature, element.List);
    }

    static HashSet<int> ScalarLocalSlots(IEnumerable<MlirBlock> blocks)
    {
        var slots = new HashSet<int>();
        var zeroIndices = new HashSet<int>();
        var operations = Operations(blocks).ToArray();
        foreach (var op in operations)
        {
            if (op.Results.Length != 1) continue;
            var result = op.Results[0];
            if ((op.Name == "tsnet.local" && Type(result.Type) is
                { Kind: Kind.Array, Length: 1, Element: Kind.Double or Kind.Boolean or Kind.Int32 or Kind.String or Kind.RecordListResult or Kind.ImportedClass }) ||
                (op.Name == "memref.alloca" && Type(result.Type) is { Kind: Kind.Array, Length: 1, Element: Kind.Array or Kind.Pointer or Kind.Int64 or Kind.UInt64 or Kind.NativeInt or Kind.NativeUInt }))
                slots.Add(result.Id);
            else if (op.Name == "arith.constant" && result.Type.Kind == "index" &&
                op.Attributes is [{ NameHex: var name, Value: { Kind: "integer" } value }] &&
                Text(name) == "value" && Bits(value) == 0)
                zeroIndices.Add(result.Id);
        }
        if (slots.Count == 0) return slots;
        foreach (var op in operations)
        {
            int slotOperand = op.Name switch
            {
                "memref.load" when op.Operands.Length == 2 && zeroIndices.Contains(op.Operands[1]) => 0,
                "memref.store" when op.Operands.Length == 3 && zeroIndices.Contains(op.Operands[2]) => 1,
                _ => -1
            };
            for (int i = 0; i < op.Operands.Length; i++)
                if (i != slotOperand) slots.Remove(op.Operands[i]);
            foreach (var edge in op.Successors)
                slots.ExceptWith(edge.Arguments);
        }
        return slots;

    }

    static IEnumerable<MlirOperation> Operations(IEnumerable<MlirBlock> blocks)
    {
        foreach (MlirBlock block in blocks)
            foreach (MlirOperation operation in block.Operations)
            {
                yield return operation;
                foreach (MlirRegion region in operation.Regions)
                    foreach (MlirOperation nested in Operations(region.Blocks))
                        yield return nested;
            }
    }

    sealed class Function(MlirFunction source)
    {
        public MlirFunction Source = source;
        public string Name = Text(source.NameHex);
        public Storage[] Inputs = source.Inputs.Select(Type).ToArray();
        public Storage Output = source.Outputs.Length switch
        {
            0 => new(Kind.Void), 1 => Type(source.Outputs[0]), _ => throw Unsupported("Multiple return values")
        };
        public Dictionary<int, (Storage Type, int Slot)> Values = [];
        public Dictionary<int, MlirBlock> Blocks = [];
        public Dictionary<int, int> Labels = [];
        public int Method, NextLocal, NextLabel;
        public int CallOpcode = 0x28;
        public int TypeToken;
        public bool VolatileField, PackArrayIndices;
        public Storage? ReceiverParameter;
        public int ReceiverInterface;
    }

    internal static byte[] Emit(MlirModuleSnapshot module, string assemblyName,
        IReadOnlyDictionary<string, MlirExternalBinding>? bindings, string? entryFunction, bool useRuntimeEntry, bool noDynamic,
        bool optimizeStops = false, bool debug = false, IReadOnlyDictionary<string, MlirMethodExport>? exports = null,
        IReadOnlyList<MlirClrType>? importedTypes = null, IReadOnlyList<MlirConstantExport>? constants = null,
        Version? assemblyVersion = null, string? keyFile = null, MlirAssemblyAttributes? assemblyAttributes = null)
    {
        if (module.Version != 3 || module.IndexBits != 64 || IntPtr.Size != 8)
            throw Unsupported("Requires snapshot version 3 and the 64-bit index target");
        if (!module.Attributes.IsEmpty) throw Unsupported("Module attributes/data-layout overrides are unsupported");
        IReadOnlyDictionary<string, MlirType> classLayouts = module.ClassLayouts.IsDefaultOrEmpty ?
            ImmutableDictionary<string, MlirType>.Empty :
            module.ClassLayouts.ToDictionary(layout => Text(layout.NameHex), layout => layout.Type, StringComparer.Ordinal);
        IReadOnlyDictionary<string, MlirType> classListBases = module.ClassListBases.IsDefaultOrEmpty ?
            ImmutableDictionary<string, MlirType>.Empty :
            module.ClassListBases.ToDictionary(layout => Text(layout.NameHex), layout => layout.Type, StringComparer.Ordinal);
        if (classListBases.Any(entry => !classLayouts.ContainsKey(entry.Key) ||
            entry.Value.Kind is not ("clr_list" or "clr_record_list")))
            throw Unsupported("A CLR class list base requires a declared class and list storage");
        var functions = module.Functions.Select(f => new Function(f)).ToArray();
        if (functions.Any(f => f.Source.Blocks.IsEmpty &&
            (f.Output.Kind == Kind.ManagedReference || f.Inputs.Any(type => type.Kind == Kind.ManagedReference)) &&
            (bindings == null || !bindings.TryGetValue(f.Name, out MlirExternalBinding? target) || target.ClrCall == null)))
            throw Unsupported("Managed references require an internal function or a typed CLR call");
        if (functions.Any(f => f.Output.Kind == Kind.ManagedReference))
            CheckReferenceParameters(module, exports, bindings, afterOptimization: true);
        var byName = functions.ToDictionary(f => f.Name, StringComparer.Ordinal);
        if (bindings != null)
            foreach (var function in functions)
                if (!function.Source.Blocks.IsEmpty)
                    function.Source = new ClrStorageLowering(function, byName, bindings).Lower(noDynamic);
        if (noDynamic)
            functions = ValidateTypedCode(functions, byName, bindings, useRuntimeEntry, classLayouts, classListBases, importedTypes, exports);
        var stopFlow = noDynamic && optimizeStops ? FindStopFlow(functions, entryFunction, bindings) : null;
        using Plan plan = new(assemblyName);
        int obj = plan.Ref("System.Runtime", "System", "Object");
        int number = plan.Ref("System.Runtime", "System", "Double");
        int boolean = plan.Ref("System.Runtime", "System", "Boolean");
        int text = plan.Ref("System.Runtime", "System", "String");
        int exception = plan.Ref("System.Runtime", "System", "Exception");
        int jsRuntime = plan.Ref("Tsnet.Runtime", "", "Js");
        int genericAction = 0, numberResolver = 0, numberExecutor = 0, numberResolverInvoke = 0;
        int ActionType() => genericAction != 0 ? genericAction : genericAction = plan.Ref("System.Runtime", "System", "Action`1");
        int NumberResolver() => numberResolver != 0 ? numberResolver : numberResolver = plan.GenericType(ActionType(), -10);
        int regexp = 0, regexpArray = 0, regexpMatch = 0, stringOrRegExp = 0;
        int primitiveValue = 0;
        int RegExpType() => regexp != 0 ? regexp : regexp = plan.Ref("Tsnet.Runtime", "", "TypedRegExp");
        ClrRecordStorage clrRecords = null!;
        int numberDelegate = 0, unaryNumberDelegate = 0, numberArrayDelegate = 0, numberDelegateInvoke = 0, unaryNumberDelegateInvoke = 0;
        int genericPromise = 0, numberPromise = 0, numberArrayPromise = 0, numericArray = 0, stringArray = 0, numberStringArray = 0, numericMap = 0, numericSet = 0;
        int PromiseType() => genericPromise != 0 ? genericPromise : genericPromise = plan.Ref("Tsnet.Runtime", "", "TypedPromise`1");
        int NumberPromise() => numberPromise != 0 ? numberPromise : numberPromise = plan.GenericType(PromiseType(), -10);
        int NumericArray() => numericArray != 0 ? numericArray : numericArray = plan.Ref("Tsnet.Runtime", "", "TypedNumberArray");
        var delegateConstructors = new Dictionary<int, int>();
        var delegateTypes = new Dictionary<DelegateSignature, int>();
        var delegateInvokes = new Dictionary<int, int>();
        int DelegateType(DelegateSignature signature)
        {
            if (delegateTypes.TryGetValue(signature, out int type)) return type;
            bool action = signature.Result.Kind == Kind.Void;
            int[] arguments = action
                ? signature.Parameters.Select(IlType).ToArray()
                : [.. signature.Parameters.Select(IlType), IlType(signature.Result)];
            string name = action ? "Action" : "Func";
            type = arguments.Length == 0 ? plan.Ref("System.Runtime", "System", name) :
                plan.GenericType(plan.Ref("System.Runtime", "System", name + "`" + arguments.Length), arguments);
            delegateTypes.Add(signature, type);
            return type;
        }
        int DelegateConstructor(int type)
        {
            if (!delegateConstructors.TryGetValue(type, out int constructor))
                delegateConstructors.Add(type, constructor = plan.Method(6, type, ".ctor", -1, [-5, -9], flags: 1));
            return constructor;
        }
        int NumberDelegate()
        {
            if (numberDelegate == 0)
                numberDelegate = plan.GenericType(plan.Ref("System.Runtime", "System", "Func`1"), -10);
            return numberDelegate;
        }
        ClrRecordStorage.ListType ClrList(Storage storage) => storage.Kind switch
        {
            Kind.ClrRecordList => clrRecords.List(clrRecords.Record(storage.Layout!).Type),
            Kind.ClrList => clrRecords.List(IlType(storage.List!.Type)),
            Kind.ClrNumberDelegateList => clrRecords.List(NumberDelegate()),
            Kind.ClrNumberPromiseList => clrRecords.List(NumberPromise()),
            Kind.ClrStringArrayList => clrRecords.List(IlType(new(Kind.StringArray))),
            _ => throw Unsupported("Expected CLR list storage")
        };
        int collectionBlock = 0, collectionView = 0, numberReference = 0, collectionRead = 0, collectionReadKey = 0, collectionGetBlock = 0;
        Dictionary<Storage, int> pointerTypes = [];
        int PointerType(Storage element)
        {
            if (element.Kind == Kind.ImportedStruct && (importedTypes == null || element.Parameter < 1 ||
                element.Parameter > importedTypes.Count || !importedTypes[element.Parameter - 1].IsUnmanaged))
                throw Unsupported("Expected an unmanaged pointer element");
            if (!pointerTypes.TryGetValue(element, out int pointer))
                pointerTypes.Add(element, pointer = plan.Pointer(IlType(element)));
            return pointer;
        }
        Dictionary<Storage, int> referenceTypes = [];
        int ManagedReferenceType(Storage element)
        {
            if (!referenceTypes.TryGetValue(element, out int reference))
                referenceTypes.Add(element, reference = plan.ByReference(IlType(element)));
            return reference;
        }
        int byteRecord = 0, byteView = 0, uint16View = 0, stringOrByteView = 0, arraySegment = 0, textDecoder = 0, errorType = 0;
        int BaseErrorType() => errorType != 0 ? errorType : errorType = plan.Ref("Tsnet.Runtime", "", "TypedError");
        int ViewType(int element) => plan.GenericType(arraySegment != 0 ? arraySegment :
            arraySegment = plan.Ref("System.Runtime", "System", "ArraySegment`1", valueType: true), element);
        int keyValuePair = 0;
        var recordListResults = new Dictionary<RecordLayout, (int Type, int Constructor, int List, int Flag)>();
        (int Type, int Constructor, int List, int Flag) RecordListResult(RecordLayout layout)
        {
            if (recordListResults.TryGetValue(layout, out var result)) return result;
            if (keyValuePair == 0)
                keyValuePair = plan.Ref("System.Runtime", "System.Collections.Generic", "KeyValuePair`2", valueType: true);
            int list = ClrList(new(Kind.ClrRecordList, Layout: layout)).Type;
            int type = plan.GenericType(keyValuePair, [list, -2]);
            result = (type, plan.Method(6, type, ".ctor", -1, [-17, -19], flags: 1),
                plan.Method(6, type, "get_Key", -17, [], flags: 1),
                plan.Method(6, type, "get_Value", -19, [], flags: 1));
            recordListResults.Add(layout, result);
            return result;
        }
        int genericWeakMap = 0;
        var weakMapTypes = new Dictionary<Storage, int>();
        int WeakMapType(Storage storage)
        {
            if (weakMapTypes.TryGetValue(storage, out int type)) return type;
            if (genericWeakMap == 0) genericWeakMap = plan.Ref("Tsnet.Runtime", "", "TypedWeakMap`1");
            type = plan.GenericType(genericWeakMap, [IlType(storage.List!.Type)]);
            weakMapTypes.Add(storage, type);
            return type;
        }
        Dictionary<int, int> importedHandles = [];
        int ImportedType(int index, Kind kind)
        {
            if (importedTypes == null || index < 1 || index > importedTypes.Count) throw Unsupported("Unknown imported CLR type");
            MlirClrType type = importedTypes[index - 1];
            if (type.IsEnum != (kind == Kind.ImportedEnum) || type.IsStruct != (kind == Kind.ImportedStruct))
                throw Unsupported("Incorrect CLR type signature");
            if (type.IsSystemObject) return obj;
            if (importedHandles.TryGetValue(index, out int handle)) return handle;
            if (type.Definition != 0)
            {
                int definition = ImportedType(type.Definition, kind);
                int[] arguments = type.TypeArguments!.Select(argument => IlType(ClrStorage(argument))).ToArray();
                return importedHandles[index] = plan.GenericType(definition, arguments);
            }
            return importedHandles[index] = plan.Ref(type.Assembly, type.Namespace, type.Name, type.IsEnum || type.IsStruct);
        }
        int IlType(Storage storage) => storage.Kind switch
        {
            Kind.ImportedClass or Kind.ImportedStruct or Kind.ImportedEnum => ImportedType(storage.Parameter, storage.Kind),
            Kind.Pointer => PointerType(storage.Item()),
            Kind.ManagedReference => ManagedReferenceType(storage.Item()),
            Kind.CollectionBlock => collectionBlock != 0 ? collectionBlock : collectionBlock = plan.Ref("Tsnet.Runtime", "", "CollectionNumberBlock", valueType: true),
            Kind.CollectionView => collectionView != 0 ? collectionView : collectionView = plan.Ref("Tsnet.Runtime", "", "CollectionNumberView", valueType: true),
            Kind.ClrRecord => clrRecords.Record(storage.Layout!).Type,
            Kind.RecordListResult => RecordListResult(storage.Layout!).Type,
            Kind.ClrDelegate => DelegateType(storage.Signature!),
            Kind.ClrNumberDelegate => NumberDelegate(),
            Kind.ClrNumberUnaryDelegate => unaryNumberDelegate != 0 ? unaryNumberDelegate :
                unaryNumberDelegate = plan.GenericType(plan.Ref("System.Runtime", "System", "Func`2"), [-10, -10]),
            Kind.ClrNumberPromise => NumberPromise(),
            Kind.ClrNumberArrayPromise => numberArrayPromise != 0 ? numberArrayPromise :
                numberArrayPromise = plan.GenericType(PromiseType(), NumericArray()),
            Kind.ClrNumberArrayDelegate => numberArrayDelegate != 0 ? numberArrayDelegate :
                numberArrayDelegate = plan.GenericType(plan.Ref("System.Runtime", "System", "Func`2"), [NumericArray(), -10]),
            Kind.ClrNumberResolver => NumberResolver(),
            Kind.ClrNumberExecutor => numberExecutor != 0 ? numberExecutor :
                numberExecutor = plan.GenericType(ActionType(), NumberResolver()),
            Kind.ClrRecordList or Kind.ClrList or Kind.ClrNumberDelegateList or Kind.ClrNumberPromiseList or Kind.ClrStringArrayList => ClrList(storage).Type,
            Kind.ClrRecordMap or Kind.ClrNumericRecordMap or Kind.ClrOrderedRecordMap =>
                clrRecords.Map(storage.Layout!, storage.Kind).Type,
            Kind.ClrWeakMap => WeakMapType(storage),
            Kind.Uint32Array => plan.ArrayType(-18),
            Kind.ByteView => byteView != 0 ? byteView : byteView = ViewType(-20),
            Kind.ByteRecord => byteRecord != 0 ? byteRecord : byteRecord = plan.Ref("Tsnet.Runtime", "", "TypedByteRecord"),
            Kind.Uint16View => uint16View != 0 ? uint16View : uint16View = ViewType(-21),
            Kind.TextDecoder => textDecoder != 0 ? textDecoder : textDecoder = plan.Ref("Tsnet.Runtime", "", "TypedTextDecoder"),
            Kind.Error => storage.Layout == null ? BaseErrorType() : clrRecords.Record(storage.Layout, BaseErrorType()).Type,
            Kind.Uint16Array => plan.ArrayType(-21),
            Kind.Int32Array => plan.ArrayType(-6),
            Kind.NumericArray => NumericArray(),
            Kind.BitArray => plan.Ref("Tsnet.Runtime", "", "TypedBitArray"),
            Kind.StringArray => stringArray != 0 ? stringArray : stringArray = plan.Ref("Tsnet.Runtime", "", "TypedStringArray"),
            Kind.NumberStringArray => numberStringArray != 0 ? numberStringArray : numberStringArray = plan.Ref("Tsnet.Runtime", "", "TypedNumberStringArray"),
            Kind.NumericMap => numericMap != 0 ? numericMap : numericMap = plan.Ref("Tsnet.Runtime", "", "TypedNumberMap"),
            Kind.NumericSet => numericSet != 0 ? numericSet : numericSet = plan.Ref("Tsnet.Runtime", "", "TypedNumberSet"),
            Kind.RegExp => RegExpType(),
            Kind.RegExpArray => regexpArray != 0 ? regexpArray : regexpArray = plan.Ref("Tsnet.Runtime", "", "TypedRegExpArray"),
            Kind.RegExpMatch => regexpMatch != 0 ? regexpMatch : regexpMatch = plan.Ref("Tsnet.Runtime", "", "TypedRegExpMatch", valueType: true),
            Kind.StringOrRegExp => stringOrRegExp != 0 ? stringOrRegExp : stringOrRegExp = plan.Ref("Tsnet.Runtime", "", "StringOrRegExp", valueType: true),
            Kind.StringOrByteView => stringOrByteView != 0 ? stringOrByteView : stringOrByteView = plan.Ref("Tsnet.Runtime", "", "StringOrByteView", valueType: true),
            Kind.PrimitiveValue => primitiveValue != 0 ? primitiveValue : primitiveValue = plan.Ref("Tsnet.Runtime", "", "PrimitiveValue", valueType: true),
            Kind.Array when storage.Rank > 1 => plan.RectangularArray(IlType(storage.Item()), storage.Rank),
            Kind.Array when storage.Element is Kind.UInt8 or Kind.Int8 or Kind.UInt16 or Kind.Char or Kind.UInt32 or Kind.Single or Kind.Int16 or Kind.Int32 or Kind.Int64 or Kind.UInt64 or Kind.NativeInt or Kind.NativeUInt => plan.ArrayType(IlType(storage.Item())),
            Kind.Array when storage.Element == Kind.Array => plan.ArrayType(IlType(storage.Item())),
            Kind.Array when storage.Element is Kind.ImportedClass or Kind.ImportedStruct or Kind.ImportedEnum or Kind.MethodParameter or Kind.TypeParameter => plan.ArrayType(IlType(storage.Item())),
            Kind.Array when storage.Element == Kind.PrimitiveValue => plan.ArrayType(IlType(new(Kind.PrimitiveValue))),
            Kind.Array when storage.Element == Kind.ByteReadBuffer => plan.ArrayType(-13),
            Kind.Array when storage.Element == Kind.StringOrByteView => plan.ArrayType(IlType(new(storage.Element))),
            Kind.Array when storage.Element is Kind.ByteRecord or Kind.ByteView or Kind.Uint16View or Kind.TextDecoder or Kind.Uint32Array or Kind.Uint16Array or Kind.Int32Array =>
                plan.ArrayType(IlType(new(storage.Element))),
            Kind.Array when storage.Element is Kind.NumericArray or Kind.StringArray or Kind.NumberStringArray => plan.ArrayType(IlType(new(storage.Element))),
            Kind.Array when storage.Element is Kind.NumericMap or Kind.NumericSet or Kind.RegExp or Kind.RegExpArray or Kind.RegExpMatch => plan.ArrayType(IlType(new(storage.Element))),
            Kind.Array when storage.Element is Kind.ClrNumberUnaryDelegate or Kind.ClrNumberPromise or Kind.ClrNumberArrayPromise =>
                plan.ArrayType(IlType(new(storage.Element))),
            Kind.Array when storage.Element == Kind.ClrNumberResolver => plan.ArrayType(NumberResolver()),
            Kind.Array when storage.Element == Kind.ClrRecord => plan.ArrayType(clrRecords.Record(storage.Layout!).Type),
            Kind.Array when storage.Element is Kind.ClrRecordMap or Kind.ClrNumericRecordMap or Kind.ClrOrderedRecordMap =>
                plan.ArrayType(clrRecords.Map(storage.Layout!, storage.Element).Type),
            Kind.Array when storage.Element == Kind.ClrWeakMap => plan.ArrayType(WeakMapType(new(Kind.ClrWeakMap, List: storage.List))),
            Kind.Array when storage.Element == Kind.Error => plan.ArrayType(IlType(new(Kind.Error, Layout: storage.Layout))),
            Kind.Array when storage.Element == Kind.ClrDelegate => plan.ArrayType(DelegateType(storage.Signature!)),
            Kind.Array when storage.Element is Kind.ClrRecordList or Kind.ClrList or Kind.ClrNumberDelegateList or Kind.ClrNumberPromiseList or Kind.ClrStringArrayList =>
                plan.ArrayType(ClrList(new(storage.Element, Layout: storage.Layout, List: storage.List)).Type),
            _ => storage.IlType
        };
        clrRecords = new(plan, obj, IlType);
        clrRecords.DefineClasses(classLayouts, classListBases, ClrList);
        var recordSorts = new Dictionary<int, int>();
        var recordMapKeys = new Dictionary<int, int>();
        int genericRecordSort = 0;
        int genericRecordMapKeys = 0;
        int numericRecordKey = 0, optionalNumericRecordKey = 0;
        int containsReferences = 0, invalidLayout = 0;
        Dictionary<int, int> pointerGuards = [];
        int StableRecordSort(int record)
        {
            if (recordSorts.TryGetValue(record, out int method)) return method;
            if (genericRecordSort == 0)
            {
                const int element = -8; // Generic method parameter.
                int list = plan.GenericType(plan.Ref("System.Collections", "System.Collections.Generic", "List`1"), element);
                int comparison = plan.GenericType(plan.Ref("System.Runtime", "System", "Func`3"), [element, element, -10]);
                genericRecordSort = plan.Method(6, jsRuntime, "MlirStableSortRecords", -1, [list, comparison], generic: true);
            }
            recordSorts.Add(record, method = plan.SpecializeMethod(genericRecordSort, record));
            return method;
        }
        int OrderedRecordMapKeys(RecordLayout layout)
        {
            int record = clrRecords.Record(layout).Type;
            if (recordMapKeys.TryGetValue(record, out int method)) return method;
            if (genericRecordMapKeys == 0)
                genericRecordMapKeys = plan.Method(6, jsRuntime, "MlirOrderedRecordMapKeys", IlType(new(Kind.StringArray)),
                    [clrRecords.OrderedMapType(-8)], generic: true);
            recordMapKeys.Add(record, method = plan.SpecializeMethod(genericRecordMapKeys, record));
            return method;
        }
        int makeThrown = 0, makeThrownError = 0;
        bool throwsTypedError = stopFlow != null;
        int signalStop = 0, hasPendingStop = 0, takePendingStop = 0;
        if (stopFlow != null)
        {
            int typedError = plan.Ref("Tsnet.Runtime", "", "TypedError");
            signalStop = plan.Method(6, typedError, "SignalStop", -1, [typedError]);
            hasPendingStop = plan.Method(6, typedError, "HasPendingStop", -2, []);
            takePendingStop = plan.Method(6, typedError, "TakePendingStop", typedError, []);
        }
        var stringQueries = new Dictionary<string, int>();
        var functionBodies = new Dictionary<int, int>();
        int functionBodyType = 0, functionBodyConstructor = 0, createFunction = 0;
        var number0Bodies = new Dictionary<int, int>();
        int number0BodyType = 0, number0BodyConstructor = 0, createNumber0Function = 0, createNumberFieldFunction = 0;
        var argumentBodies = new Dictionary<(string Kind, int Method), int>();
        var argumentFactories = new Dictionary<string, (int Type, int Constructor, int Factory)>();
        var numericCallbackConstructors = new Dictionary<int, int>();
        var numericCallbackAdapters = new HashSet<string>(StringComparer.Ordinal);
        var instanceCaptureTargets = new HashSet<string>(StringComparer.Ordinal);
        var otherSymbolUses = new HashSet<string>(StringComparer.Ordinal);
        void FindCallableTargets(IEnumerable<MlirBlock> blocks)
        {
            foreach (var block in blocks)
            {
                HashSet<int>? freshRecords = null;
                foreach (var operation in block.Operations)
                {
                    if (operation.Name == "tsnet.make_function") {
                        bool unary = operation.Attributes.Any(attribute => Text(attribute.NameHex) == "number1_array");
                        string name = unary ? "number1_callee" : "number_pair_callee";
                        foreach (var attribute in operation.Attributes)
                            if (Text(attribute.NameHex) == name && attribute.Value.Kind == "symbol")
                                numericCallbackAdapters.Add(Text(attribute.Value.Hex));
                    }
                    if (noDynamic)
                    {
                        if (operation.Name == "tsnet.clr_record_new" && operation.Results.Length == 1)
                            (freshRecords ??= []).Add(operation.Results[0].Id);
                        foreach (var attribute in operation.Attributes)
                        {
                            if (attribute.Value.Kind != "symbol") continue;
                            var target = Text(attribute.Value.Hex);
                            if (operation.Name == "tsnet.clr_number_delegate" && Text(attribute.NameHex) == "callee" &&
                                operation.Operands.Length == 1 && freshRecords?.Contains(operation.Operands[0]) == true)
                                instanceCaptureTargets.Add(target);
                            else
                                otherSymbolUses.Add(target);
                        }
                    }
                    foreach (var region in operation.Regions) FindCallableTargets(region.Blocks);
                }
            }
        }
        foreach (var function in functions) FindCallableTargets(function.Source.Blocks);
        instanceCaptureTargets.ExceptWith(otherSymbolUses);
        int nullableType = 0;
        int NullableType(Kind payload)
        {
            if (nullableType == 0)
                nullableType = plan.Ref("System.Runtime", "System", "Nullable`1", valueType: true);
            return plan.GenericType(nullableType, IlType(new(payload)));
        }
        var nullableConstructors = new Dictionary<Kind, int>();
        int NullableConstructor(Kind payload)
        {
            if (nullableConstructors.TryGetValue(payload, out int method)) return method;
            method = plan.Method(6, NullableType(payload), ".ctor", -1, [-17], flags: 1);
            nullableConstructors.Add(payload, method);
            return method;
        }
        var nullableProjections = new Dictionary<(Kind Payload, bool ReadPayload), int>();
        int NullableProjection(Kind payload, bool readPayload)
        {
            var key = (payload, readPayload);
            if (nullableProjections.TryGetValue(key, out int method)) return method;
            // GetValueOrDefault's return type is the declaring type's !0.
            method = plan.Method(6, NullableType(payload), readPayload ? "GetValueOrDefault" : "get_HasValue",
                readPayload ? -17 : -2, [], flags: 1);
            nullableProjections.Add(key, method);
            return method;
        }

        var numberAbi = new Dictionary<string, int>();
        int NumberAbiMethod(string name)
        {
            if (numberAbi.TryGetValue(name, out int method)) return method;
            int js = plan.Ref("Tsnet.Runtime", "", "Js");
            method = name switch {
                "tsnet.number_pack" => plan.Method(6, js, "MlirNumberPack", -10, [-3, -2]),
                "tsnet.boolean_pack" => plan.Method(6, js, "MlirBooleanPack", -11, [-2, -2]),
                "tsnet.string_pack" => plan.Method(6, js, "MlirPackNullableString", -4, [-4, -2]),
                "tsnet.string_payload" => plan.Method(6, js, "MlirNullableStringPayload", -4, [-4]),
                "tsnet.string_defined" => plan.Method(6, js, "MlirNullableStringDefined", -2, [-4]),
                _ => throw Unsupported("Unknown number ABI operation")
            };
            numberAbi.Add(name, method); return method;
        }
        int StringQueryMethod(string name)
        {
            if (stringQueries.TryGetValue(name, out int method)) return method;
            method = name switch
            {
                "tsnet.string_equal" => plan.Method(6, text, "Equals", -2, [-4, -4]),
                "tsnet.string_compare" => plan.Method(6, text, "CompareOrdinal", -6, [-4, -4]),
                "tsnet.string_length" => plan.Method(6, text, "get_Length", -6, [], flags: 1),
                _ => throw Unsupported("Unknown string query")
            };
            stringQueries.Add(name, method); return method;
        }
        // The entry point is invoked by token. Only the export containers
        // should be visible to consumers of the assembly.
        int program = plan.DefineType("Program", obj, flags: 0x180);
        Dictionary<(string Namespace, int Enclosing, string Name), int> owners = new() { [("", 0, "Program")] = program };
        HashSet<int> declaredTypes = [];
        int ExportOwner(string space, string name)
        {
            int enclosing = 0;
            foreach (string part in name.Split('+'))
            {
                (string, int, string) key = (space, enclosing, part);
                if (!owners.TryGetValue(key, out int type))
                {
                    type = plan.DefineType(part, obj, flags: enclosing == 0 ? 0x181 : 0x182);
                    if (enclosing == 0) plan.Namespace(type, space);
                    else plan.NestedType(type, enclosing);
                    owners.Add(key, type);
                }
                if (declaredTypes.Contains(type)) throw Unsupported($"CLR type {name} conflicts with an export container");
                enclosing = type;
            }
            return enclosing;
        }
        if (exports != null) ValidateExports(exports, byName, importedTypes, constants);
        if (importedTypes != null)
        {
            for (int i = 0; i < importedTypes.Count; i++)
                if (importedTypes[i].IsExportedType) importedHandles.Add(i + 1, plan.ReserveType());
            for (int i = 0; i < importedTypes.Count; i++)
            {
                MlirClrType definition = importedTypes[i];
                if (!definition.IsExportedType) continue;
                string space = definition.Namespace;
                int split = definition.Name.LastIndexOf('+');
                string name = definition.Name[(split + 1)..];
                int enclosing = split < 0 ? 0 : ExportOwner(space, definition.Name[..split]);
                int parent = definition.IsDelegate ? plan.Ref("System.Runtime", "System", "MulticastDelegate") :
                    definition.IsEnum ? plan.Ref("System.Runtime", "System", "Enum") :
                    definition.IsStruct ? plan.Ref("System.Runtime", "System", "ValueType") : definition.IsInterface ? 0 : obj;
                int attributes = (definition.IsInterface ? 0xa0 : definition.IsStruct ? (definition.ExplicitLayout ? 0x110 : 0x108) : definition.IsEnum || definition.IsDelegate ? 0x100 : 0) | (enclosing == 0 ? 1 : 2);
                if (definition.BaseType != 0) parent = ImportedType(definition.BaseType, Kind.ImportedClass);
                if (definition.Serializable) attributes |= 0x2000;
                if (definition.IsClosure) attributes = 0x100; // internal sealed
                int type = plan.DefineType(importedHandles[i + 1], name, parent, flags: attributes);
                if (definition.IsStruct || definition.IsEnum) plan.ValueType(type);
                if (definition.PackingSize != 0 || definition.Size != 0)
                    plan.TypeLayout(type, definition.PackingSize, definition.Size);
                if (definition.IsReadOnlyStruct) plan.ReadOnlyMarker(type);
                if (definition.IsByRefLike) plan.ByRefLikeMarker(type);
                WriteAttributes(type, definition.CustomAttributes);
                if (definition.IsClosure)
                {
                    int constructor = plan.Method(5, type, ".ctor", -1, [], flags: 0x1883);
                    plan.Instruction(constructor, 0xfe09, 0);
                    plan.Instruction(constructor, 0x28, plan.Method(6, obj, ".ctor", -1, [], flags: 1));
                    plan.Instruction(constructor, 0x2a);
                }
                if (!owners.TryAdd((space, enclosing, name), type))
                    throw Unsupported($"Duplicate CLR type {definition.Name}");
                if (enclosing == 0) plan.Namespace(type, space);
                else plan.NestedType(type, enclosing);
                declaredTypes.Add(type);
                if (definition.EnumMembers != null)
                    plan.EnumFields(type, IlType(ClrStorage(definition.EnumUnderlying!)), definition.EnumMembers);
            }
            // All local handles must exist before a signature can reference another contract.
            for (int i = 0; i < importedTypes.Count; i++)
            {
                MlirClrType contract = importedTypes[i];
                if (!contract.IsExportedType || contract.IsEnum) continue;
                int type = importedHandles[i + 1];
                for (int slot = 0; slot < contract.Arity; slot++)
                    plan.GenericParameter(type, contract.TypeParameters![slot],
                        contract.ParameterBounds![slot].Select(bound => IlType(ClrStorage(bound))).ToArray());
                foreach (int parent in contract.Interfaces ?? [])
                    plan.ImplementInterface(type, ImportedType(parent, Kind.ImportedClass));
                if (contract.ContractMethods != null)
                    plan.ContractMethods(type, contract.ContractMethods, contract.IsDelegate, signature => IlType(ClrStorage(signature)), WriteAttributes);
                if (contract.DeclaredFields != null)
                    foreach ((string name, MlirFieldExport field) in contract.DeclaredFields)
                    {
                        int storage = IlType(ClrStorage(field.Type));
                        int handle = contract.ImplementedProperties?.Contains(name) == true
                            ? plan.AutoProperty(type, name, storage, field)
                            : plan.DeclaredField(type, name, storage, field, (int)field.Attributes);
                        WriteAttributes(handle, field.CustomAttributes);
                    }
            }
        }
        if (constants != null)
        {
            foreach (MlirConstantExport field in constants)
            {
                int owner = ExportOwner(field.Namespace, field.Type);
                plan.LiteralField(owner, IlType(ClrStorage(field.Signature)), field.Name, field.Value);
            }
        }
        var staticFlags = new Dictionary<string, int>(StringComparer.Ordinal);
        var staticValues = new Dictionary<string, (Storage Type, int Field)>(StringComparer.Ordinal);
        int checkInitialized = 0;
        int checkStaticInitialized = 0;
        var classStorage = new ClassStorageEmitter(plan, program, jsRuntime, text);
        var objectStorage = new ObjectStorageEmitter(plan, program, jsRuntime);
        var frameSlots = new FrameSlots(plan, jsRuntime, functions, bindings);
        int indexGetInt32 = 0, indexGetInt32Number = 0, indexSetInt32 = 0, stringArrayReadAt = 0;
        int integerStoreConversion = 0;
        int uint16ArrayReadAt = 0;
        int integerPairConversion = 0;
        int recordNumberRead = 0, recordNumberProbe = 0, invokeNumber1 = 0, equalsString = 0;
        foreach (var f in functions)
        {
            if (string.IsNullOrEmpty(f.Name) || f.Name.IndexOf('\0') >= 0) throw Unsupported("Invalid function name");
            if (!f.Source.Attributes.IsEmpty) throw Unsupported($"Function attributes on {f.Name}");
            bool external = f.Source.Blocks.IsEmpty;
            if (external)
            {
                if (bindings == null || !bindings.TryGetValue(f.Name, out var binding))
                    throw Unsupported("Unbound external function " + f.Name);
                if (binding.ClrCall is {} call)
                {
                    if (!MatchesClrCall(f, call)) throw Unsupported("Invalid CLR signature for " + f.Name);
                    continue;
                }
                if (binding.Pointer != PointerOperation.None)
                {
                    if (!MatchesPointerOperation(f, binding.Pointer)) throw Unsupported("Invalid CLR pointer signature");
                    continue;
                }
                if (binding.DivisionOpcode != 0)
                {
                    if (f.Output.Kind is not (Kind.Int32 or Kind.Int64) || !f.Inputs.SequenceEqual([f.Output, f.Output]))
                        throw Unsupported("Expected matching integer types for CLR division");
                    continue;
                }
                if (binding == NullBinding)
                {
                    if (!IsNullSignature(f))
                        throw Unsupported("Invalid CLR null signature for " + f.Name);
                    f.Method = 0;
                    continue;
                }
                int owner = plan.Ref(binding.Assembly, binding.Namespace, binding.Type);
                string method = stopFlow != null && f.Name == "__tsnet_object_throw_token"
                    ? "CreateBranchStopToken" : binding.Method;
                f.Method = plan.Method(6, owner, method, IlType(f.Output), f.Inputs.Select(IlType).ToArray());
            }
            else
            {
                if (f.Source.Visibility is not ("public" or "private")) throw Unsupported("Nested symbol visibility");
                if (exports != null && exports.TryGetValue(f.Name, out MlirMethodExport? exported))
                {
                    int owner = exported.DeclaringType == 0 ? ExportOwner(exported.Namespace, exported.Type)
                        : importedHandles[exported.DeclaringType];
                    int attributes = (int)exported.Access | (exported.InstanceType == 0 ? 0x90 : exported.Method == ".ctor" ? 0x1880 :
                        exported.Access is System.Reflection.MethodAttributes.Private or System.Reflection.MethodAttributes.Assembly ? 0x80 :
                        exported.Override ? 0xc0 : 0x1c0);
                    if (exported.InstanceType != 0 && importedTypes![exported.InstanceType - 1] is { IsStruct: true } valueType &&
                        exported.Method != ".ctor" && exported.Access == System.Reflection.MethodAttributes.Public)
                        attributes = (int)exported.Access | (valueType.Interfaces is { Length: > 0 } ? 0x1e0 : 0x80);
                    if (exported.Accessor || exported.EventName != null || exported.Operator) attributes |= (int)System.Reflection.MethodAttributes.SpecialName;
                    f.Method = plan.Method(5, owner, exported.Method, IlType(ClrStorage(exported.Result)),
                        exported.Parameters.Select(p => IlType(ClrStorage(p.Type))).ToArray(), flags: attributes);
                    if (exported.ReadOnlyReceiver && !importedTypes![exported.InstanceType - 1].IsReadOnlyStruct)
                        plan.ReadOnlyMarker(f.Method);
                    WriteAttributes(f.Method, exported.CustomAttributes);
                    if (exported.EventName != null)
                        plan.EventAccessor(owner, exported, f.Method, IlType(ClrStorage(exported.Parameters[0].Type)));
                    if (exported.Accessor)
                        plan.PropertyAccessor(owner, exported, f.Method, signature => IlType(ClrStorage(signature)));
                    if (exported.Extension) plan.ExtensionMethod(f.Method);
                    if (exported.SetsRequiredMembers) plan.SetsRequiredMembers(f.Method);
                    if (exported.Parameters is [.., { ParamArray: true }]) plan.ParamArray(f.Method);
                    for (int i = 0; i < exported.GenericParameters.Length; i++)
                        plan.GenericParameter(f.Method, exported.GenericParameters[i],
                            exported.Bounds?[i].Select(id => ImportedType(id, Kind.ImportedClass)).ToArray() ?? []);
                    plan.ParameterMetadata(f.Method, exported);
                }
                else if (f.Source.Visibility == "private" && instanceCaptureTargets.Contains(f.Name) &&
                    f.Inputs.Length != 0 && f.Inputs[0].Kind == Kind.ClrRecord)
                {
                    // The first MLIR input remains CLR argument zero as the receiver.
                    f.Method = plan.Method(5, IlType(f.Inputs[0]), f.Name, IlType(f.Output),
                        f.Inputs.Skip(1).Select(IlType).ToArray(), flags: 0x83);
                }
                else
                    f.Method = plan.Method(5, program, f.Name, IlType(f.Output), f.Inputs.Select(IlType).ToArray(),
                        f.Source.Visibility == "private" ? (exports != null || numericCallbackAdapters.Contains(f.Name) ? 0x93 : 0x91) : 0x96);
            }
        }
        plan.FinishProperties(WriteAttributes);

        void WriteAttributes(int target, MlirCustomAttribute[]? attributes)
        {
            if (attributes == null) return;
            foreach (MlirCustomAttribute attribute in attributes)
            {
                int type = ImportedType(attribute.Type, Kind.ImportedClass);
                int[] parameters = attribute.Parameters.Select(parameter => IlType(ClrStorage(parameter))).ToArray();
                int constructor = plan.Method(6, type, ".ctor", -1, parameters, flags: 1);
                plan.CustomAttribute(target, constructor, attribute.Position, attribute.Blob);
            }
        }

        int TypeToken(Storage type) => type.Kind switch
        {
            Kind.UInt8 => plan.Ref("System.Runtime", "System", "Byte"),
            Kind.Int8 => plan.Ref("System.Runtime", "System", "SByte"),
            Kind.Int16 => plan.Ref("System.Runtime", "System", "Int16"),
            Kind.Int64 => plan.Ref("System.Runtime", "System", "Int64"),
            Kind.UInt64 => plan.Ref("System.Runtime", "System", "UInt64"),
            Kind.NativeInt => plan.Ref("System.Runtime", "System", "IntPtr"),
            Kind.NativeUInt => plan.Ref("System.Runtime", "System", "UIntPtr"),
            Kind.UInt32 => plan.Ref("System.Runtime", "System", "UInt32"),
            Kind.Single => plan.Ref("System.Runtime", "System", "Single"),
            Kind.Char => plan.Ref("System.Runtime", "System", "Char"),
            Kind.UInt16 => plan.Ref("System.Runtime", "System", "UInt16"),
            Kind.Int32 => plan.Ref("System.Runtime", "System", "Int32"),
            Kind.Double => number, Kind.Boolean => boolean, Kind.String => text,
            Kind.Array when type.Rank == 1 => plan.ArrayType(IlType(type.Item())),
            _ => IlType(type)
        };

        // Local MethodSpecs require their target MethodDef to have an ID first.
        foreach (Function f in functions)
            if (f.Source.Blocks.IsEmpty && bindings![f.Name] is { ClrCall: {} call } binding)
            {
                // FullOpts can omit the covariance check on rectangular Set when
                // the element is itself an array. Array.SetValue checks the actual element type.
                if (call.Member == ClrMember.Method && call.Definition.Method == "Set" &&
                    MlirClrType.RectangularRank(call.Owner) is > 1 and int rank && f.Inputs[0].Element == Kind.Array)
                {
                    int array = plan.Ref("System.Runtime", "System", "Array");
                    int helper = plan.Ref("Tsnet.Runtime", "", "ClrArrayStore");
                    f.PackArrayIndices = rank > 3;
                    int[] parameters = rank switch
                    {
                        2 => [array, -6, -6, -5],
                        3 => [array, -6, -6, -6, -5],
                        _ => [array, plan.ArrayType(-6), -5]
                    };
                    f.Method = plan.Method(6, helper, "Set", -1, parameters, flags: 0);
                    continue;
                }
                if (call.ObjectConversion != ClrObjectConversion.None)
                {
                    if (call.Arguments is not [string argument] || f.Inputs.Length != 1)
                        throw Unsupported("Invalid CLR object conversion");
                    Storage type = ClrStorage(argument);
                    bool reference = type.Kind is Kind.Array or Kind.String or Kind.ImportedClass;
                    f.Method = TypeToken(type);
                    f.CallOpcode = call.ObjectConversion == ClrObjectConversion.Box
                        ? reference ? 0 : 0x8c // box, or preserve the reference
                        : reference ? 0x74 : 0xa5; // castclass or unbox.any
                    continue;
                }
                if (call.TypeFromHandle is MlirMethodExport getType)
                {
                    if (call.Arguments is not [string target] || f.Inputs.Length != 0 || f.Output.Kind != Kind.ImportedClass)
                        throw Unsupported("Invalid CLR type token");
                    f.TypeToken = TypeToken(ClrStorage(target));
                    f.Method = BindClrCall(plan, binding, new(getType, [], null), byName, IlType, importedTypes);
                    continue;
                }
                if (call.Member == ClrMember.ElementAddress)
                {
                    if (f.Inputs is not [{ Kind: Kind.Array, Rank: 1, Element: Kind.ImportedStruct } array, { Kind: Kind.Int32 }] ||
                        f.Output.Kind != Kind.ManagedReference || array.Item() != f.Output.Item())
                        throw Unsupported("Invalid CLR array element address");
                    f.Method = IlType(array.Item());
                    f.CallOpcode = 0x8f; // ldelema
                    continue;
                }
                if (call.ZeroInitialize)
                {
                    if (call.Member != ClrMember.Constructor || f.Inputs.Length != 0 || f.Output.Kind != Kind.ImportedStruct)
                        throw Unsupported("Invalid struct default constructor");
                    continue;
                }
                f.Method = BindClrCall(plan, binding, call, byName, IlType, importedTypes);
                f.VolatileField = call.VolatileAssembly != null;
                if (call.ReceiverParameter != null)
                {
                    f.ReceiverParameter = ClrStorage(call.ReceiverParameter);
                    f.ReceiverInterface = MlirClrType.ImportIndex(call.Owner);
                }
                f.CallOpcode = call.Member switch
                {
                    ClrMember.Constructor => 0x73,
                    ClrMember.Base => 0x28,
                    ClrMember.FieldAddress => call.HasReceiver ? 0x7c : 0x7f,
                    ClrMember.FieldGet => call.HasReceiver ? 0x7b : 0x7e,
                    ClrMember.FieldSet => call.HasReceiver ? 0x7d : 0x80,
                    ClrMember.Method when MlirClrType.RectangularRank(call.Owner) > 0 && call.Definition.Method != "GetLength" => 0x28,
                    _ => call.HasReceiver && !call.StructReceiver ? 0x6f : 0x28
                };
            }
        // A single precise type initializer shares the module across all
        // export containers. The CLR handles reentry, waiting and failure.
        int initialize = 0;
        if (exports is { Count: > 0 } && entryFunction != null)
        {
            int state = plan.DefineType("<ModuleState>", obj, flags: 0x180);
            int constructor = plan.Method(5, state, ".cctor", -1, [], flags: 0x1891);
            plan.Instruction(constructor, 0x28, byName[entryFunction].Method);
            plan.Instruction(constructor, 0x2a);
            initialize = plan.Method(5, state, "EnsureInitialized", -1, [], flags: 0x93);
            plan.Instruction(initialize, 0x2a);
            if (importedTypes != null)
            {
                for (int i = 0; i < importedTypes.Count; i++)
                {
                    MlirClrType contract = importedTypes[i];
                    if (!contract.IsExportedType || contract.StaticFields == null) continue;
                    foreach ((string name, MlirFieldExport field) in contract.StaticFields)
                    {
                        int handle = plan.StaticProperty(importedHandles[i + 1], name, IlType(ClrStorage(field.Type)), field, initialize);
                        WriteAttributes(handle, field.CustomAttributes);
                    }
                }
            }
        }
        foreach (Function f in functions.Where(f => !f.Source.Blocks.IsEmpty))
        {
            if (initialize != 0 && exports!.TryGetValue(f.Name, out MlirMethodExport? exported))
            {
                if (exported.Method == ".ctor" && importedTypes![exported.DeclaringType - 1].BaseType == 0)
                {
                    plan.Instruction(f.Method, 0xfe09, 0);
                    if (importedTypes[exported.DeclaringType - 1].IsStruct)
                        plan.Instruction(f.Method, 0xfe15, IlType(f.Inputs[0].Item()));
                    else plan.Instruction(f.Method, 0x28, plan.Method(6, obj, ".ctor", -1, [], flags: 1));
                }
                plan.Instruction(f.Method, 0x28, initialize);
            }
            EmitFunction(f);
        }
        // The caller chooses which generated function to run. Entry has no hidden
        // fixture initialization or benchmark behavior.
        string entryName = "__tsnet_entry";
        while (byName.ContainsKey(entryName)) entryName += "_";
        int entry = plan.Method(5, program, entryName, -6, []);
        WriteAttributes(AssemblyPlan.AssemblyTarget, assemblyAttributes?.Assembly);
        WriteAttributes(AssemblyPlan.ModuleTarget, assemblyAttributes?.Module);
        WriteAttributes(entry, assemblyAttributes?.EntryPoint);
        bool typedPromiseEntry = noDynamic && functions.Any(function => function.Source.Blocks.IsEmpty &&
            bindings != null && bindings.TryGetValue(function.Name, out var binding) && IsTypedPromiseBinding(binding));
        if (useRuntimeEntry && entryFunction == null)
            throw Unsupported("Runtime entry requires an entry function");
        if (entryFunction != null)
        {
            if (!byName.TryGetValue(entryFunction, out var body) || body.Inputs.Length != 0 || body.Output.Kind != Kind.Void || body.Source.Blocks.IsEmpty)
                throw Unsupported("Entry function must be a defined void function without parameters");
            bool typedThrowEntry = noDynamic && (initialize != 0 || throwsTypedError || makeThrownError != 0 || checkStaticInitialized != 0 ||
                functions.Any(function => function.Source.Blocks.IsEmpty && bindings != null &&
                    bindings.TryGetValue(function.Name, out var binding) &&
                    binding is { Assembly: "Tsnet.Runtime", Namespace: "" } &&
                    binding is { Type: "TypedNumberArray", Method: "CallStoredClosure" } or
                               { Type: "TypedStringArray", Method: "RequireReceiver" or "RequireIndexReceiver" or "RequireIterable" or "SetLength" } or
                               { Type: "Js", Method: "RequireFieldReceiver" or "RequirePropertyReceiver" or "RequireIterableValue" or
                                    "MlirNewUint8Array" or "MlirNewUint16Array" or "MlirNewInt32Array" or "MlirSetByteWindow" } or
                               { Type: "TypedRegExp", Method: "Create" } or
                               { Type: "TypedRegExpMatch", Method: "Capture" or "CaptureLength" or "Index" or "Length" or "Input" }));
            int runBody = initialize != 0 ? initialize : body.Method;
            if (useRuntimeEntry || typedPromiseEntry || typedThrowEntry)
            {
                int action = plan.Ref("System.Runtime", "System", "Action");
                int constructor = plan.Method(6, action, ".ctor", -1, [-5, -9], flags: 1);
                int js = plan.Ref("Tsnet.Runtime", "", typedPromiseEntry ? "TypedPromiseRuntime" : "Js");
                int run = plan.Method(6, js, typedThrowEntry && !typedPromiseEntry ? "RunTyped" : "Run", -6, [action]);
                plan.Instruction(entry, 0x14);
                plan.Instruction(entry, 0xfe06, runBody);
                plan.Instruction(entry, 0x73, constructor);
                plan.Instruction(entry, 0x28, run);
                plan.Instruction(entry, 0x2a);
                return plan.Build(entry, debug, assemblyVersion, keyFile);
            }
            plan.Instruction(entry, 0x28, runBody);
        }
        plan.Instruction(entry, 0x20, 0); plan.Instruction(entry, 0x2a);
        return plan.Build(entry, debug, assemblyVersion, keyFile);

        int NumericCallbackConstructor(Function adapter, MlirSourceLocation? source, int unaryDelegateType = 0)
        {
            if (numericCallbackConstructors.TryGetValue(adapter.Method, out int constructor)) return constructor;
            bool unary = unaryDelegateType != 0;
            bool valueResult = adapter.Output.Kind == Kind.Value;
            string callbackBase = !unary ? "MlirNumberPairCallable" : valueResult ? "MlirArrayValue1Callable" : "MlirArrayNumber1Callable";
            int callable = plan.Ref("Tsnet.Runtime", "", callbackBase);
            int environmentBase = plan.Ref("Tsnet.Runtime", "", "MlirCallableBase");
            int environment = plan.Method(6, environmentBase, "get_Environment", -5, [], flags: 1);
            int undefined = plan.Method(6, jsRuntime, "GetUndefined", -5, []);
            int[] parameters = unary ? [functionBodyType, unaryDelegateType, -5, -4, -6, -4, -2]
                : [functionBodyType, -5, -4, -6, -4, -2];
            int baseConstructor = plan.Method(6, callable, ".ctor", -1, parameters, flags: 1);
            int type = plan.DefineType((unary ? "__number1_callback_" : "__number_pair_callback_") + adapter.Name, callable, flags: 0x100);
            constructor = plan.Method(5, type, ".ctor", -1, parameters, flags: 0x1886);
            for (int argument = 0; argument <= parameters.Length; argument++)
                plan.Instruction(constructor, 0xfe09, argument);
            plan.Instruction(constructor, 0x28, baseConstructor);
            plan.Instruction(constructor, 0x2a);
            int[] arrayArguments = [-5, -3, -3, -5];
            if (valueResult)
            {
                int invoke = plan.Method(5, type, "InvokeArrayNumber", -5, arrayArguments, flags: 0xc6);
                EmitTypedCall(invoke, adapter.Method, firstArgument: 2, wrapInput: true);
                if (RawPredicateBody(adapter, byName, bindings) is { } predicate)
                {
                    int worker = EmitCallbackWorker(predicate, "_array_truth");
                    int truth = plan.Method(5, type, "InvokeArrayNumberTruth", -2, arrayArguments, flags: 0xc6);
                    EmitTypedCall(truth, worker, firstArgument: 2, wrapInput: true);
                    AddCapability("HasPureNumericBody");
                }
            }
            else
            {
                int invoke = plan.Method(5, type, "InvokeNumber2", -10, [-10, -10], flags: 0xc6);
                EmitTypedCall(invoke, adapter.Method, firstArgument: 1, wrapInput: false);
                if (HasPackedNumericResult(adapter))
                {
                    AddCapability("HasPureNumericBody");
                    AddCapability("SupportsPackedArrayNumberResult");
                    int packed = plan.Method(5, type, "InvokePackedArrayNumberResult", -3, [-3, -3], flags: 0xc6);
                    if (RawPackedNumericBody(adapter) is { } raw)
                    {
                        int worker = EmitCallbackWorker(raw, "_array_numeric");
                        using var sourceScope = plan.Source(packed, source);
                        plan.Instruction(packed, 0xfe09, 1);
                        if (!unary) plan.Instruction(packed, 0xfe09, 2);
                        plan.Instruction(packed, 0x28, worker);
                        plan.Instruction(packed, 0x2a);
                    }
                    else EmitTypedCall(packed, adapter.Method, firstArgument: 1, wrapInput: true, unwrapNumber: true);
                }
            }
            numericCallbackConstructors.Add(adapter.Method, constructor);
            return constructor;

            int EmitCallbackWorker(MlirFunction sourceBody, string suffix)
            {
                var worker = new Function(sourceBody) { Name = adapter.Name + suffix };
                worker.Method = plan.Method(5, program, worker.Name, IlType(worker.Output), worker.Inputs.Select(IlType).ToArray(), flags: 0x93);
                EmitFunction(worker);
                return worker.Method;
            }

            void AddCapability(string name)
            {
                int method = plan.Method(5, type, name, -2, [], flags: 0xc6);
                plan.Instruction(method, 0x20, 1);
                plan.Instruction(method, 0x2a);
            }
            void EmitTypedCall(int method, int target, int firstArgument, bool wrapInput, bool unwrapNumber = false)
            {
                using var sourceScope = plan.Source(method, source);
                plan.Instruction(method, 0xfe09, 0);
                plan.Instruction(method, 0x28, environment);
                plan.Instruction(method, 0x28, undefined);
                int wrap = wrapInput ? plan.Method(6, jsRuntime, "WrapNumber", -10, [-3]) : 0;
                LoadArgument(firstArgument);
                if (!unary) LoadArgument(firstArgument + 1);
                plan.Instruction(method, 0x28, target);
                if (unwrapNumber) plan.Instruction(method, 0x28, plan.Method(6, jsRuntime, "NumberValue", -3, [-10]));
                plan.Instruction(method, 0x2a);

                void LoadArgument(int argument)
                {
                    plan.Instruction(method, 0xfe09, argument);
                    if (wrap != 0) plan.Instruction(method, 0x28, wrap);
                }
            }
        }

        void EmitFunction(Function f)
        {
            bool IsClrReference(Storage type)
            {
                if (type.Kind is not (Kind.MethodParameter or Kind.TypeParameter))
                    return type.Kind is Kind.ClrRecord or Kind.ClrRecordList or Kind.ClrList or Kind.ByteRecord or Kind.ImportedClass ||
                        type is { Kind: Kind.Array, Length: -1 };
                MlirMethodExport? method = exports?.GetValueOrDefault(f.Name);
                return importedTypes != null && method != null && MlirClrType.ReferenceSlot(importedTypes,
                    type.Kind == Kind.MethodParameter, type.Parameter, method.Bounds,
                    method.DeclaringType == 0 ? null : importedTypes[method.DeclaringType - 1].ParameterBounds);
            }

            var definitions = new Dictionary<int, MlirOperation>();
            var undefinedValues = new HashSet<int>();
            var boxedStringConstants = new Dictionary<int, int>();
            var ownFrameAccesses = frameSlots.Find(f.Source);
            bool Binds(Function function, MlirExternalBinding expected) =>
                function.Source.Blocks.IsEmpty && bindings != null &&
                bindings.TryGetValue(function.Name, out var binding) && binding == expected;

            bool TryEmitKnownEquality(Function callee, MlirOperation call)
            {
                if (callee.Output.Kind != Kind.Boolean || callee.Inputs.Length != 2 ||
                    callee.Inputs[0].Kind != Kind.Value || callee.Inputs[1].Kind != Kind.Value ||
                    !Binds(callee, EqualBinding)) return false;
                int left = call.Operands[0], right = call.Operands[1];
                if (undefinedValues.Contains(left) || undefinedValues.Contains(right))
                {
                    // Strict equality to the unique undefined object is identity.
                    Load(left); Load(right); Ins(0xfe01);
                    return true;
                }
                if (boxedStringConstants.TryGetValue(right, out int text)) Load(left);
                else if (boxedStringConstants.TryGetValue(left, out text)) Load(right);
                else return false;
                if (equalsString == 0) equalsString = plan.Method(6, jsRuntime, "MlirEqualsString", -2, [-5, -4]);
                Load(text); Ins(0x28, equalsString);
                return true;
            }
            bool TryProjectedInt32(int id, out int integer)
            {
                if (definitions.TryGetValue(id, out var input) && input.Name is "arith.sitofp" or "arith.uitofp" &&
                    input.Operands.Length == 1 && f.Values[input.Operands[0]].Type == new Storage(Kind.Int32))
                {
                    integer = input.Operands[0];
                    return true;
                }
                integer = 0;
                return false;
            }

            bool IsInt32Conversion(Function callee) =>
                callee.Inputs is [{ Kind: Kind.Double }] && callee.Output.Kind == Kind.Int32 && Binds(callee, ToInt32Binding);

            const int LoadValue = -1;
            const ulong MaxExactInteger = 1UL << 53;
            bool TryEmitExactInt32(int id)
            {
                Span<(int Opcode, int Operand)> steps = stackalloc (int, int)[31];
                int count = 0;
                if (!PlanExactInt32(id, 4, steps, ref count, out _)) return false;
                foreach (var (opcode, operand) in steps[..count])
                    if (opcode == LoadValue) Load(operand);
                    else Ins(opcode, operand);
                return true;
            }

            bool IsCheapInt32(int id)
            {
                Span<(int Opcode, int Operand)> steps = stackalloc (int, int)[31];
                int count = 0;
                return PlanExactInt32(id, 4, steps, ref count, out _);
            }

            bool ExactFloat(MlirOperation operation) => operation.Attributes.IsEmpty ||
                operation.Attributes is [var flags] && Text(flags.NameHex) == "fastmath" &&
                flags.Value is { Kind: "flags", Hex: "0" };

            bool TryFloatLiteral(MlirOperation input, out double number)
            {
                number = 0;
                if (input.Name != "arith.constant" || input.Attributes is not [var attribute] ||
                    Text(attribute.NameHex) != "value" || attribute.Value is not { Kind: "float" } literal) return false;
                number = BitConverter.Int64BitsToDouble(unchecked((long)Bits(literal)));
                return true;
            }

            bool PlanExactInt32(int value, int depth, Span<(int Opcode, int Operand)> instructions,
                ref int next, out ulong bound)
            {
                bound = 0;
                if (next == instructions.Length || !definitions.TryGetValue(value, out var input)) return false;
                if (TryProjectedInt32(value, out int integer))
                {
                    bound = input.Name == "arith.sitofp" ? 1UL << 31 : uint.MaxValue;
                    instructions[next++] = (LoadValue, integer);
                    return true;
                }
                if (TryFloatLiteral(input, out double number))
                {
                    if (!(Math.Abs(number) <= MaxExactInteger) || number != Math.Truncate(number)) return false;
                    bound = (ulong)Math.Abs(number);
                    instructions[next++] = (0x20, unchecked((int)(long)number));
                    return true;
                }

                int opcode = input.Name switch { "arith.addf" => 0x58, "arith.subf" => 0x59, "arith.mulf" => 0x5a, _ => 0 };
                if (opcode == 0 || depth == 0 || !ExactFloat(input) || input.Operands.Length != 2 ||
                    !PlanExactInt32(input.Operands[0], depth - 1, instructions, ref next, out ulong left) ||
                    !PlanExactInt32(input.Operands[1], depth - 1, instructions, ref next, out ulong right) ||
                    next == instructions.Length) return false;
                if (opcode == 0x5a && left != 0 && right > MaxExactInteger / left) return false;
                bound = opcode == 0x5a ? left * right : left + right;
                if (bound > MaxExactInteger) return false;
                // The double result is exact, and these integer operations
                // preserve its low 32 bits even if the CLR int wraps.
                instructions[next++] = (opcode, 0);
                return true;
            }

            Dictionary<int, (int Input, int Shift, bool Quotient)> FindInt32Pairs(MlirBlock block)
            {
                var calls = new Dictionary<int, int>();
                foreach (var operation in block.Operations)
                    if (operation.Name == "func.call" && operation.Operands is [int operand] &&
                        operation.Results is [var result] && operation.Attributes is [var attribute] &&
                        Text(attribute.NameHex) == "callee" && attribute.Value.Kind == "symbol" &&
                        byName.TryGetValue(Text(attribute.Value.Hex), out var callee) && IsInt32Conversion(callee))
                        calls.TryAdd(operand, result.Id);

                var pairs = new Dictionary<int, (int, int, bool)>();
                foreach (var (operand, quotient) in calls)
                {
                    if (!definitions.TryGetValue(operand, out var division) || division.Name != "arith.divf" ||
                        division.Operands is not [int number, int divisor] || !calls.TryGetValue(number, out int whole) ||
                        pairs.ContainsKey(whole) || pairs.ContainsKey(quotient) || !ExactFloat(division) ||
                        !definitions.TryGetValue(divisor, out var constant) || !TryFloatLiteral(constant, out double denominator) ||
                        !double.IsFinite(denominator) || denominator < 2 || denominator > (1L << 62)) continue;
                    int shift = Math.ILogB(denominator);
                    if (denominator != (1L << shift) || IsCheapInt32(number)) continue;
                    pairs.Add(whole, (number, shift, false));
                    pairs.Add(quotient, (number, shift, true));
                }
                return pairs;
            }
            bool TryEmitIntegerArrayStore(Function callee, MlirOperation call)
            {
                if (callee.Output.Kind != Kind.Void ||
                    callee.Inputs is not [{ Kind: var array }, { Kind: Kind.Double }, { Kind: Kind.Double }] ||
                    !TryProjectedInt32(call.Operands[1], out int index))
                    return false;

                int opcode = array switch
                {
                    Kind.ByteReadBuffer when Binds(callee, Uint8ArrayStoreBinding) => 0x9c, // stelem.i1
                    Kind.Uint16Array when Binds(callee, Uint16ArrayStoreBinding) => 0x9d, // stelem.i2
                    Kind.Int32Array when Binds(callee, Int32ArrayStoreBinding) => 0x9e, // stelem.i4
                    Kind.Uint32Array when Binds(callee, Uint32ArrayStoreBinding) => 0x9e,
                    _ => 0
                };
                if (opcode == 0) return false;

                // Out-of-range writes are ignored, including negative signed
                // indices and unsigned values above the largest CLR array.
                int skip = f.NextLabel++;
                if (array == Kind.ByteReadBuffer && definitions[call.Operands[1]].Name == "arith.uitofp")
                {
                    // The byte helper rejects indices above int.MaxValue before reading the length.
                    Load(index); Ins(0x16); Ins(0xfe04); Ins(0x3a, skip);
                }
                Load(index); Load(call.Operands[0]);
                Ins(0x8e); // ldlen
                Ins(0x69); // conv.i4
                Ins(0xfe05); // clt.un
                Ins(0x39, skip);
                Load(call.Operands[0]); Load(index);
                if (!TryEmitExactInt32(call.Operands[2]) && !TryEmitIntegerArrayElement(call.Operands[2]))
                {
                    Load(call.Operands[2]);
                    if (integerStoreConversion == 0)
                        integerStoreConversion = plan.Method(6, jsRuntime, "ToInt32", -6, [-3]);
                    Ins(0x28, integerStoreConversion);
                }
                Ins(opcode);
                Ins(-1, skip);
                return true;
            }
            bool TryEmitIntegerArrayElement(int id)
            {
                if (!definitions.TryGetValue(id, out var select) ||
                    select is not { Name: "arith.select", Operands: [int condition, int present, int missing] } ||
                    !definitions.TryGetValue(missing, out var constant) ||
                    !TryFloatLiteral(constant, out double number) || !double.IsNaN(number) ||
                    !definitions.TryGetValue(present, out var payload) ||
                    payload is not { Name: "tsnet.number_payload", Operands: [int element] } ||
                    !definitions.TryGetValue(condition, out var defined) ||
                    defined.Name != "tsnet.number_defined" || defined.Operands is not [int tested] || tested != element ||
                    !definitions.TryGetValue(element, out var read) ||
                    read is not { Name: "func.call", Attributes: [var attribute] } ||
                    Text(attribute.NameHex) != "callee" || attribute.Value.Kind != "symbol" ||
                    !byName.TryGetValue(Text(attribute.Value.Hex), out var callee) ||
                    callee.Output.Kind != Kind.Number ||
                    callee.Inputs is not [{ Kind: var array }, { Kind: Kind.Double }])
                    return false;

                bool fits = array switch
                {
                    Kind.ByteReadBuffer => Binds(callee, Uint8ArrayReadBinding),
                    Kind.Uint16Array => Binds(callee, Uint16ArrayReadBinding),
                    Kind.Int32Array => Binds(callee, Int32ArrayReadBinding),
                    _ => false
                };
                if (!fits) return false;

                // GetValueOrDefault gives the missing read a zero payload.
                // Present values also fit directly in the integer store.
                Load(present);
                Ins(0x69); // conv.i4
                return true;
            }
            bool TryEmitUint16ArrayRead(Function callee, MlirOperation call)
            {
                if (callee.Inputs is not [{ Kind: Kind.Uint16Array }, { Kind: Kind.Double }] ||
                    callee.Output.Kind != Kind.Number || !Binds(callee, Uint16ArrayReadBinding) ||
                    !TryProjectedInt32(call.Operands[1], out int index)) return false;
                if (uint16ArrayReadAt == 0)
                    uint16ArrayReadAt = plan.Method(6, jsRuntime, "MlirReadUint16ArrayAt", -10,
                        [IlType(callee.Inputs[0]), -6]);
                Load(call.Operands[0]);
                Load(index);
                Ins(0x28, uint16ArrayReadAt);
                return true;
            }
            bool TrySignedIndex(Function callee, MlirOperation call, out int index, out bool store)
            {
                index = 0;
                store = false;
                if (!callee.Source.Blocks.IsEmpty || bindings == null ||
                    !bindings.TryGetValue(callee.Name, out var binding)) return false;
                store = binding == NumericIndexStoreBinding;
                bool readNumber = binding == NumericIndexReadBinding;
                if ((!store && !readNumber && binding != NumericIndexBinding) ||
                    callee.Output != new Storage(store ? Kind.Void : readNumber ? Kind.Number : Kind.Value) ||
                    callee.Inputs.Length != (store ? 3 : 2) || callee.Inputs[0] != new Storage(Kind.Value) ||
                    callee.Inputs[1] != new Storage(Kind.Number) ||
                    (store && callee.Inputs[2] != new Storage(Kind.Number))) return false;
                return TryPackedSignedIndex(call.Operands[1], out index);
            }
            bool TryPackedSignedIndex(int id, out int index)
            {
                index = 0;
                if (!definitions.TryGetValue(id, out var pack) || pack.Name != "tsnet.number_pack" ||
                    pack.Operands.Length != 2 || !IsTrueConstant(pack.Operands[1]) ||
                    f.Values[pack.Operands[0]].Type != new Storage(Kind.Double) ||
                    !definitions.TryGetValue(pack.Operands[0], out var convert) || convert.Name != "arith.sitofp" ||
                    convert.Operands.Length != 1 || f.Values[convert.Operands[0]].Type != new Storage(Kind.Int32))
                    return false;
                index = convert.Operands[0];
                return true;
            }
            bool IsTrueConstant(int id) =>
                f.Values[id].Type == new Storage(Kind.Boolean) &&
                definitions.TryGetValue(id, out var constant) && constant is { Name: "arith.constant", Attributes: [var attribute] } &&
                Text(attribute.NameHex) == "value" && attribute.Value is { Kind: "integer", Width: 1 } flag && Bits(flag) == 1;
            bool TryEmitStringArrayRead(Function callee, MlirOperation call)
            {
                if (callee.Inputs is not [{ Kind: Kind.StringArray }, { Kind: Kind.Number }] ||
                    callee.Output.Kind != Kind.OptionalString ||
                    !Binds(callee, new("Tsnet.Runtime", "", "TypedStringArray", "Read")) ||
                    !TryPackedSignedIndex(call.Operands[1], out int index)) return false;
                if (stringArrayReadAt == 0)
                {
                    int array = IlType(new(Kind.StringArray));
                    stringArrayReadAt = plan.Method(6, array, "ReadAt", -4, [array, -6]);
                }
                Load(call.Operands[0]); Load(index); Ins(0x28, stringArrayReadAt);
                return true;
            }
            void EnsureFunctionFactory()
            {
                if (functionBodyType != 0) return;
                functionBodyType = plan.Ref("Tsnet.Runtime", "", "MlirFunctionBody");
                functionBodyConstructor = plan.Method(6, functionBodyType, ".ctor", -1, [-5, -9], flags: 1);
                createFunction = plan.Method(6, jsRuntime, "MlirFunction", -5, [functionBodyType, -5, -4, -6, -4, -2]);
            }
            (int Type, int Constructor, int Factory) ArgumentFactory(string kind)
            {
                if (argumentFactories.TryGetValue(kind, out var factory)) return factory;
                if (kind == "number_capture") {
                    int type = plan.Ref("Tsnet.Runtime", "", "MlirNumberCaptureBody");
                    factory = (type, plan.Method(6, type, ".ctor", -1, [-5, -9], flags: 1),
                        plan.Method(6, jsRuntime, "MlirNumericCaptureFunction", -5, [type, -3, -4, -4]));
                    argumentFactories.Add(kind, factory);
                    return factory;
                }
                EnsureFunctionFactory();
                string delegateName = kind switch {
                    "number_to_number" => "MlirNumberToNumberBody", "value_number2" => "MlirValueNumber2Body",
                    _ => "MlirNumber1Body"
                };
                int bodyType = kind == "value1" ? functionBodyType : plan.Ref("Tsnet.Runtime", "", delegateName);
                int bodyConstructor = plan.Method(6, bodyType, ".ctor", -1, [-5, -9], flags: 1);
                string factoryName = kind switch {
                    "value1" => "MlirFunctionValue1", "number_to_number" => "MlirFunctionNumberToNumber",
                    "value_number2" => "MlirFunctionValueNumber2", _ => "MlirFunctionNumber1"
                };
                int create = plan.Method(6, jsRuntime, factoryName, -5, [functionBodyType, bodyType, -5, -4, -6, -4, -2]);
                factory = (bodyType, bodyConstructor, create);
                argumentFactories.Add(kind, factory);
                return factory;
            }
            void LoadArgumentAdapter(string kind, int method)
            {
                var factory = ArgumentFactory(kind);
                var key = (kind, method);
                if (!argumentBodies.TryGetValue(key, out int body)) {
                    body = plan.Field(program, factory.Type, "__" + kind + "_body" + argumentBodies.Count);
                    argumentBodies.Add(key, body);
                }
                int ready = f.NextLabel++;
                void I(int opcode, int operand = 0) => plan.Instruction(f.Method, opcode, operand);
                I(0x7e, body); I(0x25); I(0x3a, ready); I(0x26);
                I(0x14); I(0xfe06, method); I(0x73, factory.Constructor);
                I(0x25); I(0x80, body); I(-1, ready);
            }
            int Local(Storage storage) { int slot = f.NextLocal++; plan.Local(f.Method, IlType(storage)); return slot; }
            var refOrigins = new Dictionary<int, (int Slot, bool IsArgument)>();
            Dictionary<int, int> genericDefaults = [];
            var scalarLocals = ScalarLocalSlots(f.Source.Blocks);
            void Define(MlirValue value, int parameter = -1, bool local = false, bool call = false)
            {
                if (value.Id < 0) throw Unsupported("Negative SSA value ID");
                var storage = Type(value.Type);
                if (storage.Kind == Kind.ManagedReference && !call)
                {
                    if (parameter < 0 && !local) throw Unsupported("Managed reference must originate at a local slot or parameter");
                    int slot = parameter >= 0 ? parameter : Local(storage.Item());
                    refOrigins.Add(value.Id, (slot, parameter >= 0));
                    f.Values.Add(value.Id, (storage, slot));
                    return;
                }
                bool scalar = scalarLocals.Contains(value.Id);
                if (local && storage.Element is Kind.MethodParameter or Kind.TypeParameter && !scalar)
                    throw Unsupported("A generic receiver slot cannot escape");
                if (storage is { Kind: Kind.Array, Element: Kind.RecordListResult } && !scalar)
                    throw Unsupported("A record list result slot must be a scalar local");
                if (storage is { Kind: Kind.Array, Element: Kind.Pointer } && !scalar)
                    throw Unsupported("A pointer local cannot escape");
                if (storage is { Kind: Kind.Array, Length: 1, Element: Kind.ImportedClass } && !scalar)
                    throw Unsupported("An imported class slot must be a scalar local");
                f.Values.Add(value.Id, (storage, Local(scalar ? storage.Item() : storage)));
            }
            void Allocate(IEnumerable<MlirBlock> blocks)
            {
                foreach (var block in blocks)
                {
                    f.Blocks.Add(block.Id, block);
                    f.Labels.Add(block.Id, f.NextLabel++);
                    for (int index = 0; index < block.Arguments.Length; index++)
                        Define(block.Arguments[index], ReferenceEquals(block, f.Source.Blocks[0]) ? index : -1);
                    foreach (var op in block.Operations)
                    {
                        foreach (var value in op.Results) {
                            Define(value, local: op.Name == "tsnet.local", call: op.Name == "func.call");
                            if (op.Name is "arith.constant" or "tsnet.string_constant" or "tsnet.number_pack"
                                or "arith.sitofp" or "arith.uitofp" or "arith.addf" or "arith.subf" or "arith.mulf" or "arith.divf"
                                or "arith.select" or "tsnet.number_payload" or "tsnet.number_defined" or "func.call")
                                definitions.Add(value.Id, op);
                        }
                        foreach (var region in op.Regions) Allocate(region.Blocks);
                    }
                }
            }
            Allocate(f.Source.Blocks);
            foreach (Storage pointer in f.Values.Values.Select(value => value.Type)
                .Where(type => type is { Kind: Kind.Pointer, Element: Kind.ImportedStruct }).Distinct())
                CheckPointerLayout(pointer.Item());
            // Keep the stack view out of the caller before a slow callback
            // resumes and may replace the collection's backing blocks.
            if (f.Values.Values.Any(value => value.Type.Kind == Kind.CollectionView))
                plan.MethodImplementation(f.Method, System.Reflection.MethodImplAttributes.NoInlining);
            var first = f.Source.Blocks[0];
            if (first.Arguments.Length != f.Inputs.Length) throw Unsupported("Entry argument count mismatch");
            void Ins(int code, int operand = 0) => plan.Instruction(f.Method, code, operand);
            void Load(int id)
            {
                if (scalarLocals.Contains(id)) throw Unsupported("A scalar local cannot be used as an array");
                if (refOrigins.TryGetValue(id, out var origin))
                    Ins(origin.IsArgument ? 0xfe09 : 0xfe0d, origin.Slot);
                else Ins(0xfe0c, f.Values[id].Slot);
            }
            void Store(int id) => Ins(0xfe0e, f.Values[id].Slot);
            void Indirect(Storage element, bool store)
            {
                if (element.Kind is Kind.MethodParameter or Kind.TypeParameter or Kind.ImportedStruct or Kind.ImportedEnum)
                    Ins(store ? 0x81 : 0x71, IlType(element));
                else Ins(element.Kind switch
                {
                    Kind.Int8 => store ? 0x52 : 0x46,
                    Kind.Boolean or Kind.UInt8 => store ? 0x52 : 0x47,
                    Kind.Int16 => store ? 0x53 : 0x48,
                    Kind.Char or Kind.UInt16 => store ? 0x53 : 0x49,
                    Kind.Int32 => store ? 0x54 : 0x4a,
                    Kind.UInt32 => store ? 0x54 : 0x4b,
                    Kind.NativeInt or Kind.NativeUInt => store ? 0xdf : 0x4d,
                    Kind.Int64 or Kind.UInt64 => store ? 0x55 : 0x4c,
                    Kind.Single => store ? 0x56 : 0x4e,
                    Kind.Double => store ? 0x57 : 0x4f,
                    _ => store ? 0x51 : 0x50
                });
            }

            void CheckPointerLayout(Storage element)
            {
                if (element.Kind != Kind.ImportedStruct) return;
                // A reference assembly may omit private fields. Ask the executing
                // CLR about the actual layout before accessing unmanaged memory.
                int type = IlType(element);
                if (!pointerGuards.TryGetValue(type, out int guard))
                {
                    if (containsReferences == 0)
                    {
                        int helpers = plan.Ref("System.Runtime", "System.Runtime.CompilerServices", "RuntimeHelpers");
                        containsReferences = plan.Method(6, helpers, "IsReferenceOrContainsReferences", -2, [], flags: 0, generic: true);
                        int exception = plan.Ref("System.Runtime", "System", "InvalidOperationException");
                        invalidLayout = plan.Method(6, exception, ".ctor", -1, [], flags: 1);
                    }
                    pointerGuards[type] = guard = plan.SpecializeMethod(containsReferences, type);
                }
                int valid = f.NextLabel++;
                Ins(0x28, guard); Ins(0x39, valid);
                Ins(0x73, invalidLayout); Ins(0x7a);
                Ins(-1, valid);
            }

            void EmitPointer(PointerOperation operation, Storage element, ImmutableArray<int> arguments)
            {
                Load(arguments[0]);
                if (operation is PointerOperation.Read or PointerOperation.Write)
                {
                    if (operation == PointerOperation.Write) Load(arguments[1]);
                    Indirect(element, operation == PointerOperation.Write);
                    return;
                }
                Kind kind = element.Kind == Kind.ImportedEnum
                    ? ClrStorage(importedTypes![element.Parameter - 1].EnumUnderlying!).Kind : element.Kind;
                int width = kind switch
                {
                    Kind.Int8 or Kind.UInt8 or Kind.Boolean => 1,
                    Kind.Int16 or Kind.UInt16 or Kind.Char => 2,
                    Kind.Int32 or Kind.UInt32 or Kind.Single => 4,
                    Kind.Double or Kind.Int64 or Kind.UInt64 => 8,
                    Kind.NativeInt or Kind.NativeUInt or Kind.ImportedStruct => 0,
                    _ => throw Unsupported("Unsupported CLR pointer element")
                };
                Load(arguments[1]);
                Ins(0xd3); // conv.i before scaling signed offsets
                if (width != 1)
                {
                    if (width != 0) Ins(0x20, width);
                    else if (kind == Kind.ImportedStruct) Ins(0xfe1c, IlType(element));
                    else Ins(0xfe1c, plan.Ref("System.Runtime", "System", "IntPtr"));
                    Ins(0x5a);
                }
                Ins(operation == PointerOperation.Add ? 0x58 : 0x59);
            }
            void Expect(int id, Storage expected)
            {
                if (f.Values[id].Type != expected) throw Unsupported("SSA type mismatch");
            }
            for (int i = 0; i < f.Inputs.Length; i++)
            {
                Expect(first.Arguments[i].Id, f.Inputs[i]);
                if (f.Inputs[i].Kind == Kind.ManagedReference) continue;
                Ins(0xfe09, i); Store(first.Arguments[i].Id);
            }
            void Edge(MlirSuccessor edge)
            {
                var destination = f.Blocks[edge.Block].Arguments;
                if (destination.Length != edge.Arguments.Length) throw Unsupported("Branch argument count mismatch");
                var copies = new List<(int Source, int Destination)>(destination.Length);
                for (int i = 0; i < destination.Length; i++)
                {
                    int source = edge.Arguments[i], target = destination[i].Id;
                    Expect(source, f.Values[target].Type);
                    if (f.Values[source].Slot != f.Values[target].Slot) copies.Add((source, target));
                }
                var writtenSlots = copies.Count > 1 ? copies.Select(copy => f.Values[copy.Destination].Slot).ToHashSet() : null;
                if (writtenSlots != null && copies.Any(copy => writtenSlots.Contains(f.Values[copy.Source].Slot)))
                {
                    // Parallel copies: read all sources before any destination changes.
                    var scratch = new int[copies.Count];
                    for (int i = 0; i < copies.Count; i++)
                    {
                        scratch[i] = Local(f.Values[copies[i].Destination].Type);
                        Load(copies[i].Source); Ins(0xfe0e, scratch[i]);
                    }
                    for (int i = 0; i < copies.Count; i++) { Ins(0xfe0c, scratch[i]); Store(copies[i].Destination); }
                }
                else
                {
                    foreach (var (source, target) in copies) { Load(source); Store(target); }
                }
                Ins(0x38, f.Labels[edge.Block]);
            }
            int stoppedResult = -1;
            EmitBlocks(f.Source.Blocks, null, -1);
            void ReturnAfterStop()
            {
                if (f.Output.Kind != Kind.Void)
                {
                    if (stoppedResult < 0) stoppedResult = Local(f.Output);
                    Ins(0xfe0c, stoppedResult); // An initialized local supplies default(T).
                }
                Ins(0x2a);
            }
            void EmitBlocks(IEnumerable<MlirBlock> blocks, MlirOperation? protectedOp, int continuation, int stopHandler = -1)
            {
                foreach (var block in blocks) EmitBlock(block, protectedOp, continuation, stopHandler);
            }
            void EmitBlock(MlirBlock block, MlirOperation? protectedOp, int continuation, int stopHandler)
            {
                Ins(-1, f.Labels[block.Id]);
                Dictionary<int, (int Input, int Shift, bool Quotient)> integerPairs = null!;
                Dictionary<int, int> packedPairs = null!;
                foreach (var op in block.Operations)
                {
                    using var sourceScope = plan.Source(f.Method, op.Source);
                    var attrs = op.Attributes.ToDictionary(a => Text(a.NameHex), a => a.Value, StringComparer.Ordinal);
                    MlirAttribute Take(string name)
                    {
                        if (!attrs.Remove(name, out var value)) throw Unsupported("Missing attribute " + name + " on " + op.Name);
                        return value;
                    }
                    void Flag(string name)
                    {
                        if (attrs.Remove(name, out var value) && (value.Kind != "flags" || Bits(value) != 0))
                            throw Unsupported("Unsupported arithmetic flags: " + name);
                    }
                    void Arity(int operands, int results, int successors = 0)
                    {
                        if (op.Operands.Length != operands || op.Results.Length != results || op.Successors.Length != successors)
                            throw Unsupported("Invalid operation shape: " + op.Name);
                    }
                    Storage Result() => f.Values[op.Results[0].Id].Type;
                    if (!op.Regions.IsEmpty && op.Name is not ("tsnet.try" or "tsnet.try_catch" or "tsnet.try_finally"))
                        throw Unsupported("Unexpected nested regions on " + op.Name);
                    if (op.Operands.Any(id => f.Values[id].Type.Kind == Kind.ManagedReference) && op.Name is not ("memref.load" or "memref.store" or "func.call" or "func.return"))
                        throw Unsupported("Unsupported use of a managed reference");
                    switch (op.Name)
                    {
                        case "tsnet.make_numeric_capture":
                        {
                            Arity(1, 1); Expect(op.Operands[0], new(Kind.Double)); Expect(op.Results[0].Id, new(Kind.Value));
                            var symbol = Take("callee"); var name = Take("name"); var source = Take("source");
                            if (symbol.Kind != "symbol" || !byName.TryGetValue(Text(symbol.Hex), out var target) ||
                                target.Source.Blocks.IsEmpty || !target.Inputs.SequenceEqual(new[] { new Storage(Kind.Double), new Storage(Kind.Number) }) ||
                                target.Output.Kind != Kind.Number || name.Kind != "string" || source.Kind != "string")
                                throw Unsupported("Invalid numeric capture body or metadata");
                            LoadArgumentAdapter("number_capture", target.Method); Load(op.Operands[0]);
                            plan.StringBytes(f.Method, Convert.FromHexString(name.Hex ?? throw Unsupported("Missing callable name")));
                            plan.StringBytes(f.Method, Convert.FromHexString(source.Hex ?? throw Unsupported("Missing callable source")));
                            Ins(0x28, ArgumentFactory("number_capture").Factory);
                            break;
                        }
                        case "tsnet.collection_read":
                        {
                            Arity(2, 3);
                            Expect(op.Operands[0], new(Kind.CollectionBlock)); Expect(op.Operands[1], new(Kind.Int32));
                            Expect(op.Results[0].Id, new(Kind.Boolean)); Expect(op.Results[1].Id, new(Kind.Double));
                            Expect(op.Results[2].Id, new(Kind.Double));
                            var flag = Take("set");
                            if (flag.Kind != "integer" || flag.Width != 1) throw Unsupported("Invalid collection kind");
                            bool set = Bits(flag) != 0;
                            if (numberReference == 0) numberReference = plan.ByReference(-3);
                            ref int method = ref (set ? ref collectionReadKey : ref collectionRead);
                            if (method == 0) method = plan.Method(6, collectionBlock, set ? "TryReadKey" : "TryRead", -2,
                                set ? [-6, numberReference] : [-6, numberReference, numberReference], flags: 1);
                            Ins(0xfe0d, f.Values[op.Operands[0]].Slot); Load(op.Operands[1]);
                            Ins(0xfe0d, f.Values[op.Results[1].Id].Slot);
                            if (!set) Ins(0xfe0d, f.Values[op.Results[2].Id].Slot);
                            Ins(0x28, method); Store(op.Results[0].Id);
                            if (set) { Load(op.Results[1].Id); Store(op.Results[2].Id); }
                            break;
                        }
                        case "tsnet.try":
                        {
                            Arity(0, 2);
                            Expect(op.Results[0].Id, new(Kind.Int32)); Expect(op.Results[1].Id, new(Kind.Value));
                            if (op.Regions.Length != 1 || op.Regions[0].Blocks.IsEmpty || !op.Regions[0].Blocks[0].Arguments.IsEmpty)
                                throw Unsupported("Protected region requires a body with zero entry arguments");
                            int start = f.NextLabel++, end = f.NextLabel++, handler = f.NextLabel++, handlerEnd = f.NextLabel++, done = f.NextLabel++;
                            Ins(-1, start);
                            EmitBlocks(op.Regions[0].Blocks, op, done);
                            Ins(-1, end); Ins(-1, handler);
                            // CLR provides the original exception on the catch stack.
                            Store(op.Results[1].Id); Ins(0x20, -1); Store(op.Results[0].Id);
                            Ins(0xdd, done); Ins(-1, handlerEnd); Ins(-1, done);
                            plan.Catch(f.Method, start, end, handler, handlerEnd, exception);
                            break;
                        }
                        case "tsnet.try_catch":
                        {
                            if (op.Operands.Length > 1 || op.Results.Length > 3)
                                throw Unsupported("Invalid typed try/catch completion");
                            if (!op.Operands.IsEmpty) Expect(op.Operands[0], new(Kind.Error));
                            if (!op.Results.IsEmpty) Expect(op.Results[0].Id, new(Kind.Boolean));
                            if (op.Results.Length == 3) Expect(op.Results[2].Id, new(Kind.Boolean));
                            if (op.Regions.Length != 2 || op.Regions.Any(region => region.Blocks.IsEmpty) ||
                                !op.Regions[0].Blocks[0].Arguments.IsEmpty)
                                throw Unsupported("Invalid try/catch regions");
                            ImmutableArray<MlirValue> arguments = op.Regions[1].Blocks[0].Arguments;
                            int catchType = exception;
                            if (!arguments.IsEmpty)
                            {
                                if (arguments.Length != 1 || !op.Operands.IsEmpty ||
                                    Type(arguments[0].Type) is not { Kind: Kind.ImportedClass } caught ||
                                    !MlirClrType.IsException(importedTypes, caught.Parameter))
                                    throw Unsupported("Catch parameter must be a CLR exception");
                                catchType = IlType(caught);
                            }
                            int start = f.NextLabel++, end = f.NextLabel++, handler = f.NextLabel++, handlerEnd = f.NextLabel++, done = f.NextLabel++;
                            if (ReferenceEquals(stopFlow?.Handler, op))
                            {
                                EmitBlocks(op.Regions[0].Blocks, op, done, handler);
                                Ins(-1, handler);
                                EmitBlocks(op.Regions[1].Blocks, op, done);
                                Ins(-1, done);
                                break;
                            }
                            Ins(-1, start);
                            EmitBlocks(op.Regions[0].Blocks, op, done);
                            Ins(-1, end); Ins(-1, handler);
                            if (!arguments.IsEmpty) Store(arguments[0].Id);
                            else if (op.Operands.IsEmpty)
                                Ins(0x26); // A bare catch has no binding for the CLR exception.
                            else
                            {
                                int matches = f.NextLabel++;
                                Load(op.Operands[0]); Ins(0xfe01); Ins(0x3a, matches);
                                Ins(0xfe1a); // rethrow the original exception from this handler
                                Ins(-1, matches);
                            }
                            EmitBlocks(op.Regions[1].Blocks, op, done);
                            Ins(-1, handlerEnd); Ins(-1, done);
                            plan.Catch(f.Method, start, end, handler, handlerEnd, catchType);
                            break;
                        }
                        case "tsnet.try_finally":
                        {
                            if (!op.Operands.IsEmpty || op.Results.Length > 3 || op.Regions.Length != 2 ||
                                op.Regions.Any(region => region.Blocks.IsEmpty || !region.Blocks[0].Arguments.IsEmpty))
                                throw Unsupported("Invalid typed try/finally");
                            if (!op.Results.IsEmpty) Expect(op.Results[0].Id, new(Kind.Boolean));
                            if (op.Results.Length == 3) Expect(op.Results[2].Id, new(Kind.Boolean));
                            int start = f.NextLabel++, handler = f.NextLabel++, done = f.NextLabel++;
                            Ins(-1, start);
                            EmitBlocks(op.Regions[0].Blocks, op, done);
                            Ins(-1, handler);
                            EmitBlocks(op.Regions[1].Blocks, op, -1);
                            Ins(-1, done);
                            plan.Finally(f.Method, start, handler, handler, done);
                            break;
                        }
                        case "tsnet.end_finally":
                            Arity(0, 0);
                            if (protectedOp?.Name != "tsnet.try_finally" || continuation != -1)
                                throw Unsupported("End finally outside typed finalizer");
                            Ins(0xdc);
                            break;
                        case "tsnet.leave_protected":
                        {
                            if (protectedOp?.Name is not ("tsnet.try_catch" or "tsnet.try_finally") || continuation < 0)
                                throw Unsupported("Leave outside typed try or catch");
                            if (!op.Results.IsEmpty) throw Unsupported("Unexpected typed leave result");
                            if (op.Operands.IsEmpty)
                            {
                                if (!protectedOp.Results.IsEmpty)
                                {
                                    Ins(0x16);
                                    Store(protectedOp.Results[0].Id);
                                }
                            }
                            else
                            {
                                if (op.Operands.Length != protectedOp.Results.Length)
                                    throw Unsupported("Typed leave operands must match try/catch results");
                                for (int i = 0; i < op.Operands.Length; i++)
                                {
                                    int result = protectedOp.Results[i].Id;
                                    Expect(op.Operands[i], f.Values[result].Type);
                                    Load(op.Operands[i]);
                                    Store(result);
                                }
                            }
                            Ins(ReferenceEquals(stopFlow?.Handler, protectedOp) ? 0x38 : 0xdd, continuation);
                            break;
                        }
                        case "tsnet.yield":
                            Arity(2, 0);
                            if (protectedOp?.Name != "tsnet.try") throw Unsupported("Yield outside protected region");
                            Expect(op.Operands[0], new(Kind.Int32)); Expect(op.Operands[1], new(Kind.Value));
                            Load(op.Operands[0]); Store(protectedOp.Results[0].Id);
                            Load(op.Operands[1]); Store(protectedOp.Results[1].Id);
                            Ins(0xdd, continuation); break;
                        case "tsnet.throw":
                            if (op.Operands.IsEmpty)
                            {
                                Arity(0, 0);
                                if (protectedOp?.Name != "tsnet.try_catch" ||
                                    !protectedOp.Operands.IsEmpty ||
                                    !protectedOp.Regions[1].Blocks.Any(candidate => ReferenceEquals(candidate, block)))
                                    throw Unsupported("Rethrow requires a CLR catch handler");
                                Ins(0xfe1a);
                                break;
                            }
                            if (op.Operands.Length == 1 && f.Values[op.Operands[0]].Type is { Kind: Kind.ImportedClass } thrown)
                            {
                                Arity(1, 0);
                                if (!MlirClrType.IsException(importedTypes, thrown.Parameter))
                                    throw Unsupported("CLR throw requires an exception type");
                                Load(op.Operands[0]);
                                Ins(0x7a);
                                throwsTypedError = true;
                                break;
                            }
                            if (stopFlow?.Throws.Contains(op) == true)
                            {
                                Load(op.Operands[0]);
                                Ins(0x28, signalStop);
                                ReturnAfterStop();
                                break;
                            }
                            if (op.Operands.Length == 1 && f.Values[op.Operands[0]].Type.Kind == Kind.Error)
                            {
                                Arity(1, 0);
                                Load(op.Operands[0]);
                                throwsTypedError = true;
                            }
                            else if (op.Operands.Length == 2)
                            {
                                Arity(2, 0);
                                Expect(op.Operands[0], new(Kind.String));
                                Expect(op.Operands[1], new(Kind.Boolean));
                                if (makeThrownError == 0)
                                    makeThrownError = plan.Method(6, jsRuntime, "MakeThrownError", exception, [-4, -2]);
                                Load(op.Operands[0]); Load(op.Operands[1]); Ins(0x28, makeThrownError);
                            }
                            else
                            {
                                if (noDynamic) throw new MlirTypedRejectionException("Dynamic code is disabled. Throwing a dynamic value requires the compatibility runtime.");
                                Arity(1, 0); Expect(op.Operands[0], new(Kind.Value));
                                if (makeThrown == 0) makeThrown = plan.Method(6, jsRuntime, "MakeThrown", exception, [-5]);
                                Load(op.Operands[0]); Ins(0x28, makeThrown);
                            }
                            Ins(0x7a); break;
                        case "arith.constant":
                        {
                            Arity(0, 1); var attr = Take("value"); var storage = Result();
                            if (attr.Type == null || Type(attr.Type) != storage) throw Unsupported("Constant type mismatch");
                            ulong bits = Bits(attr);
                            if (storage.Kind == Kind.Double && attr.Kind == "float")
                                plan.Number(f.Method, BitConverter.Int64BitsToDouble(unchecked((long)bits)));
                            else if (storage.Kind == Kind.Single && attr.Kind == "float" && bits <= uint.MaxValue)
                                Ins(0x22, unchecked((int)bits));
                            else if (attr.Kind == "integer" && storage.Kind is Kind.Int64 or Kind.Index && attr.Width == 64)
                                plan.Integer(f.Method, unchecked((long)bits));
                            else if (attr.Kind == "integer" && storage.Kind == Kind.Int32 && attr.Width == 32 && bits <= uint.MaxValue)
                                Ins(0x20, unchecked((int)bits));
                            else if (attr.Kind == "integer" && storage.Kind == Kind.Boolean && attr.Width == 1 && bits <= 1)
                                Ins(0x20, (int)bits);
                            else throw Unsupported("Unsupported constant");
                            break;
                        }
                        case "builtin.unrealized_conversion_cast":
                            Arity(1, 1);
                            Storage sourceType = f.Values[op.Operands[0]].Type;
                            if (!ValidStorageConversion(sourceType, Result(), importedTypes, exports?.GetValueOrDefault(f.Name)?.Bounds))
                                throw Unsupported("Unsupported storage conversion");
                            Load(op.Operands[0]);
                            if (Result().Kind is Kind.NativeInt or Kind.NativeUInt)
                                Ins(Result().Kind == Kind.NativeInt ? 0xd3 : 0xe0); // conv.i / conv.u
                            if (sourceType.Kind is Kind.NativeInt or Kind.NativeUInt)
                                Ins(sourceType.Kind == Kind.NativeInt ? 0x6a : 0x6e); // conv.i8 / conv.u8
                            // With a class bound, box !!T leaves the original reference on the stack.
                            if (sourceType.Kind == Kind.MethodParameter && Result().Kind == Kind.ImportedClass)
                                Ins(0x8c, IlType(sourceType));
                            break;
                        case "poc.string": case "tsnet.string_constant":
                        {
                            Arity(0, 1); Expect(op.Results[0].Id, new(Kind.String));
                            var attr = Take("value"); if (attr.Kind != "string") throw Unsupported("Invalid string constant");
                            plan.StringBytes(f.Method, Convert.FromHexString(attr.Hex ?? throw Unsupported("Missing string bytes"))); break;
                        }
                        case "tsnet.string_equal": case "tsnet.string_compare": case "tsnet.string_length":
                            Arity(op.Name == "tsnet.string_length" ? 1 : 2, 1);
                            foreach (int operand in op.Operands) { Expect(operand, new(Kind.String)); Load(operand); }
                            Expect(op.Results[0].Id, new(op.Name switch { "tsnet.string_equal" => Kind.Boolean, "tsnet.string_compare" => Kind.Int32, _ => Kind.Double }));
                            Ins(op.Name == "tsnet.string_length" ? 0x6f : 0x28, StringQueryMethod(op.Name));
                            if (op.Name == "tsnet.string_length") Ins(0x6c);
                            break;
                        case "tsnet.invoke_number1":
                            Arity(2, 1);
                            Expect(op.Operands[0], new(Kind.Value));
                            Expect(op.Operands[1], new(Kind.Number));
                            Expect(op.Results[0].Id, new(Kind.Number));
                            if (invokeNumber1 == 0)
                                invokeNumber1 = plan.Method(6, jsRuntime, "MlirInvokeNumber1", -10, [-5, -10]);
                            Load(op.Operands[0]);
                            Load(op.Operands[1]);
                            Ins(0x28, invokeNumber1);
                            break;
                        case "tsnet.record_number_read": case "tsnet.record_number_probe":
                            Arity(2, 1);
                            Expect(op.Operands[0], new(Kind.Value));
                            Expect(op.Operands[1], new(Kind.String));
                            Expect(op.Results[0].Id, new(Kind.Number));
                            Load(op.Operands[0]);
                            Load(op.Operands[1]);
                            if (op.Name == "tsnet.record_number_read") {
                                if (recordNumberRead == 0)
                                    recordNumberRead = plan.Method(6, jsRuntime, "MlirGetRecordNumber", -10, [-5, -4]);
                                Ins(0x28, recordNumberRead);
                            } else {
                                if (recordNumberProbe == 0)
                                    recordNumberProbe = plan.Method(6, jsRuntime, "MlirProbeOwnRecordNumber", -10, [-5, -4]);
                                Ins(0x28, recordNumberProbe);
                            }
                            break;
                        case "tsnet.number_pack": case "tsnet.number_payload": case "tsnet.number_defined":
                        case "tsnet.boolean_pack": case "tsnet.boolean_payload": case "tsnet.boolean_defined":
                        case "tsnet.string_pack": case "tsnet.string_payload": case "tsnet.string_defined":
                        {
                            bool pack = op.Name.EndsWith("_pack", StringComparison.Ordinal);
                            bool readPayload = op.Name.EndsWith("_payload", StringComparison.Ordinal);
                            Kind payload = op.Name.StartsWith("tsnet.number_", StringComparison.Ordinal) ? Kind.Double :
                                op.Name.StartsWith("tsnet.boolean_", StringComparison.Ordinal) ? Kind.Boolean : Kind.String;
                            Kind optional = payload == Kind.Double ? Kind.Number : payload == Kind.Boolean ? Kind.OptionalBoolean : Kind.OptionalString;
                            Arity(pack ? 2 : 1, 1);
                            Expect(op.Operands[0], new(pack ? payload : optional));
                            if (pack) Expect(op.Operands[1], new(Kind.Boolean));
                            Expect(op.Results[0].Id, new(pack ? optional : readPayload ? payload : Kind.Boolean));
                            if (!pack && payload != Kind.String)
                            {
                                Ins(0xfe0d, f.Values[op.Operands[0]].Slot); // ldloca for the nullable instance call.
                                Ins(0x28, NullableProjection(payload, readPayload));
                                break;
                            }
                            if (pack && payload != Kind.String && IsTrueConstant(op.Operands[1]))
                            {
                                Load(op.Operands[0]);
                                Ins(0x73, NullableConstructor(payload));
                                break;
                            }
                            foreach (int operand in op.Operands) Load(operand);
                            Ins(0x28, NumberAbiMethod(op.Name)); break;
                        }
                        case "arith.addf": case "arith.subf": case "arith.mulf": case "arith.divf":
                            Arity(2, 1); Flag("fastmath");
                            Expect(op.Results[0].Id, new(Kind.Double));
                            foreach (int operand in op.Operands) { Expect(operand, new(Kind.Double)); Load(operand); }
                            Ins(op.Name switch { "arith.addf" => 0x58, "arith.subf" => 0x59, "arith.mulf" => 0x5a, _ => 0x5b }); break;
                        case "arith.divsi": case "arith.divui":
                            Arity(2, 1); Expect(op.Results[0].Id, new(Kind.Int32));
                            foreach (int operand in op.Operands) { Expect(operand, new(Kind.Int32)); Load(operand); }
                            Ins(op.Name == "arith.divsi" ? 0x5b : 0x5c); break;
                        case "arith.negf":
                            Arity(1, 1); Flag("fastmath");
                            Expect(op.Operands[0], new(Kind.Double)); Expect(op.Results[0].Id, new(Kind.Double));
                            Load(op.Operands[0]); Ins(0x65); break;
                        case "arith.xori": case "arith.andi": case "arith.ori":
                            Arity(2, 1);
                            if (Result().Kind is not (Kind.Boolean or Kind.Int32 or Kind.Int64 or Kind.Index)) throw Unsupported("Bit operation type");
                            foreach (int operand in op.Operands) { Expect(operand, Result()); Load(operand); }
                            Ins(op.Name switch { "arith.andi" => 0x5f, "arith.ori" => 0x60, _ => 0x61 }); break;
                        case "arith.shli": case "arith.shrsi": case "arith.shrui":
                            Arity(2, 1); Flag("overflowFlags");
                            if (Result().Kind is not (Kind.Int32 or Kind.Int64)) throw Unsupported("Shift type");
                            foreach (int operand in op.Operands) { Expect(operand, Result()); Load(operand); }
                            if (Result().Kind == Kind.Int64) Ins(0x69); // CLR shift count is int32.
                            Ins(op.Name switch { "arith.shli" => 0x62, "arith.shrsi" => 0x63, _ => 0x64 }); break;
                        case "arith.truncf": case "arith.extf":
                        {
                            Arity(1, 1); Flag("fastmath");
                            bool narrow = op.Name == "arith.truncf";
                            Expect(op.Operands[0], new(narrow ? Kind.Double : Kind.Single));
                            Expect(op.Results[0].Id, new(narrow ? Kind.Single : Kind.Double));
                            Load(op.Operands[0]); Ins(narrow ? 0x6b : 0x6c); break;
                        }
                        case "arith.sitofp": case "arith.uitofp":
                            Arity(1, 1);
                            if (op.Name != "arith.uitofp" || f.Values[op.Operands[0]].Type.Kind != Kind.Boolean)
                                Expect(op.Operands[0], new(Kind.Int32));
                            Expect(op.Results[0].Id, new(Kind.Double));
                            Load(op.Operands[0]); if (op.Name == "arith.uitofp") Ins(0x76); Ins(0x6c); break;
                        case "arith.fptosi":
                            Arity(1, 1); Expect(op.Operands[0], new(Kind.Double)); Expect(op.Results[0].Id, new(Kind.Int32));
                            Load(op.Operands[0]); Ins(0x69); break;
                        case "arith.extsi": case "arith.extui":
                            Arity(1, 1); Expect(op.Operands[0], new(Kind.Int32)); Expect(op.Results[0].Id, new(Kind.Int64));
                            Load(op.Operands[0]); Ins(op.Name == "arith.extsi" ? 0x6a : 0x6e); break;
                        case "arith.index_cast":
                            Arity(1, 1);
                            if (f.Values[op.Operands[0]].Type.Kind == Kind.Int32 && Result().Kind == Kind.Index)
                            { Load(op.Operands[0]); Ins(0x6a); }
                            else if (f.Values[op.Operands[0]].Type.Kind == Kind.Index && Result().Kind == Kind.Int32)
                            { Load(op.Operands[0]); Ins(0x69); }
                            else if (f.Values[op.Operands[0]].Type.Kind == Kind.Int64 && Result().Kind == Kind.Index)
                                Load(op.Operands[0]);
                            else throw Unsupported("Unsupported index cast");
                            break;
                        case "arith.select":
                        {
                            Arity(3, 1); Expect(op.Operands[0], new(Kind.Boolean));
                            Expect(op.Operands[1], Result()); Expect(op.Operands[2], Result());
                            int no = f.NextLabel++, done = f.NextLabel++;
                            Load(op.Operands[0]); Ins(0x39, no); Load(op.Operands[1]); Ins(0x38, done);
                            Ins(-1, no); Load(op.Operands[2]); Ins(-1, done); break;
                        }
                        case "arith.addi": case "arith.subi": case "arith.muli":
                            Arity(2, 1); Flag("overflowFlags");
                            if (Result().Kind is not (Kind.Int32 or Kind.Int64 or Kind.Index)) throw Unsupported("Integer arithmetic type");
                            foreach (int operand in op.Operands) { Expect(operand, Result()); Load(operand); }
                            Ins(op.Name switch { "arith.addi" => 0x58, "arith.subi" => 0x59, _ => 0x5a }); break;
                        case "arith.cmpf": case "arith.cmpi":
                        {
                            Arity(2, 1); Expect(op.Results[0].Id, new(Kind.Boolean));
                            var predicate = Take("predicate");
                            if (predicate.Kind != "integer") throw Unsupported("Invalid comparison predicate");
                            ulong comparison = Bits(predicate);
                            bool floating = op.Name == "arith.cmpf";
                            if (floating)
                            {
                                Flag("fastmath");
                                Expect(op.Operands[0], new(Kind.Double)); Expect(op.Operands[1], new(Kind.Double));
                                if (comparison > 15) throw Unsupported("Unsupported f64 comparison predicate");
                            }
                            else
                            {
                                var storage = f.Values[op.Operands[0]].Type;
                                if (storage.Kind is not (Kind.Int32 or Kind.Int64 or Kind.Index or Kind.Boolean)) throw Unsupported("Integer comparison type");
                                Expect(op.Operands[1], storage);
                                if (comparison > 9) throw Unsupported("Unsupported integer comparison predicate");
                            }
                            void Pair(int opcode) { Load(op.Operands[0]); Load(op.Operands[1]); Ins(opcode); }
                            void Not() { Ins(0x20, 0); Ins(0xfe01); }
                            void Ordered()
                            {
                                Load(op.Operands[0]); Load(op.Operands[0]); Ins(0xfe01); Ins(0x5f);
                                Load(op.Operands[1]); Load(op.Operands[1]); Ins(0xfe01); Ins(0x5f);
                            }
                            void IsOrdered()
                            {
                                Load(op.Operands[0]); Load(op.Operands[0]); Ins(0xfe01);
                                Load(op.Operands[1]); Load(op.Operands[1]); Ins(0xfe01); Ins(0x5f);
                            }
                            if (!floating)
                            {
                                // A signed i1 true is -1 in MLIR; CLR bool uses
                                // 1, so reverse signed ordering for that width.
                                bool bit = f.Values[op.Operands[0]].Type.Kind == Kind.Boolean;
                                switch (comparison)
                                {
                                    case 0: Pair(0xfe01); break;
                                    case 1: Pair(0xfe01); Not(); break;
                                    case 2: Pair(bit ? 0xfe02 : 0xfe04); break;
                                    case 3: Pair(bit ? 0xfe04 : 0xfe02); Not(); break;
                                    case 4: Pair(bit ? 0xfe04 : 0xfe02); break;
                                    case 5: Pair(bit ? 0xfe02 : 0xfe04); Not(); break;
                                    case 6: Pair(0xfe05); break;
                                    case 7: Pair(0xfe03); Not(); break;
                                    case 8: Pair(0xfe03); break;
                                    case 9: Pair(0xfe05); Not(); break;
                                }
                            }
                            else switch (comparison)
                            {
                                case 0: Ins(0x20, 0); break;
                                case 1: Pair(0xfe01); break;
                                case 2: Pair(0xfe02); break;
                                case 3: Pair(0xfe05); Not(); break;
                                case 4: Pair(0xfe04); break;
                                case 5: Pair(0xfe03); Not(); break;
                                case 6: Pair(0xfe01); Not(); Ordered(); break;
                                case 7: IsOrdered(); break;
                                case 8: Pair(0xfe01); IsOrdered(); Not(); Ins(0x60); break;
                                case 9: Pair(0xfe03); break;
                                case 10: Pair(0xfe04); Not(); break;
                                case 11: Pair(0xfe05); break;
                                case 12: Pair(0xfe02); Not(); break;
                                case 13: Pair(0xfe01); Not(); break;
                                case 14: IsOrdered(); Not(); break;
                                case 15: Ins(0x20, 1); break;
                            }
                            break;
                        }
                        case "memref.alloc": case "memref.alloca": case "tsnet.local":
                        {
                            if (op.Results.Length == 1 && Result().Kind == Kind.ManagedReference && op.Name == "tsnet.local")
                            {
                                Arity(0, 1);
                                // Only captured typed arrays need a null reset. CLR ref locals
                                // and generic slots have explicit initializers of their own.
                                if (Result().Element is Kind.ByteReadBuffer or Kind.Uint16Array or Kind.Int32Array)
                                {
                                    Ins(0x14);
                                    Store(op.Results[0].Id);
                                }
                                break;
                            }
                            if (op.Results.Length != 1 || Result().Kind != Kind.Array)
                                throw Unsupported("Expected a rank-one array allocation");
                            bool dynamic = Result().Length < 0;
                            if (dynamic && op.Name != "memref.alloc")
                                throw Unsupported("Dynamic array sizes require memref.alloc");
                            Arity(dynamic ? 1 : 0, 1);
                            if (op.Name != "tsnet.local")
                            {
                                var segments = Take("operandSegmentSizes");
                                if (segments.Kind != "i32array" || !segments.Integers.SequenceEqual(new[] { dynamic ? 1 : 0, 0 }))
                                    throw Unsupported("Unsupported allocation operand segments");
                            }
                            if (scalarLocals.Contains(op.Results[0].Id))
                            {
                                // Generic receiver slots are populated directly from the parameter.
                                if (Result().Element is Kind.MethodParameter or Kind.TypeParameter or Kind.Pointer or Kind.Int64 or Kind.UInt64 or Kind.NativeInt or Kind.NativeUInt) break;
                                // Reset even when the allocation site runs repeatedly.
                                if (Result().Element == Kind.RecordListResult)
                                {
                                    Ins(0x14); Ins(0x16);
                                    Ins(0x73, RecordListResult(Result().Layout!).Constructor);
                                }
                                else if (Result().Element == Kind.Double) plan.Number(f.Method, 0);
                                else Ins(Result().Element is Kind.String or Kind.Null or Kind.Value or Kind.Array or Kind.ImportedClass ? 0x14 : 0x16);
                                break;
                            }
                            if (dynamic) {
                                Expect(op.Operands[0], new(Kind.Index));
                                Load(op.Operands[0]);
                                Ins(0xb7); // conv.ovf.i4
                            } else Ins(0x20, checked((int)Result().Length));
                            Ins(0x8d, Result().Element switch
                            {
                                Kind.UInt8 or Kind.Int8 or Kind.Int16 or Kind.Int64 or Kind.UInt64 or Kind.NativeInt or Kind.NativeUInt or
                                Kind.UInt32 or Kind.Single or Kind.Char or Kind.UInt16 or Kind.Int32 or Kind.Double or Kind.Boolean or Kind.String or
                                Kind.ImportedClass or Kind.ImportedStruct or Kind.ImportedEnum or Kind.MethodParameter or Kind.TypeParameter or
                                Kind.Array => TypeToken(Result().Item()),
                                Kind.Value or Kind.Null => obj,
                                Kind.PrimitiveValue => IlType(new(Kind.PrimitiveValue)),
                                Kind.ClrRecord => clrRecords.Record(Result().Layout!).Type,
                                Kind.ClrRecordMap or Kind.ClrNumericRecordMap or Kind.ClrOrderedRecordMap =>
                                    clrRecords.Map(Result().Layout!, Result().Element).Type,
                                Kind.ClrWeakMap => WeakMapType(new(Kind.ClrWeakMap, List: Result().List)),
                                Kind.ClrRecordList or Kind.ClrList or Kind.ClrNumberDelegateList or Kind.ClrNumberPromiseList or Kind.ClrStringArrayList =>
                                    ClrList(new(Result().Element, Layout: Result().Layout, List: Result().List)).Type,
                                Kind.ClrDelegate => DelegateType(Result().Signature!),
                                Kind.ByteReadBuffer => plan.ArrayType(-20),
                                Kind.Error => IlType(new(Kind.Error, Layout: Result().Layout)),
                                Kind.ByteRecord or Kind.ByteView or Kind.Uint16View or Kind.StringOrByteView or Kind.TextDecoder or Kind.Uint32Array or Kind.Uint16Array or Kind.Int32Array => IlType(new(Result().Element)),
                                Kind.NumericArray or Kind.BitArray or Kind.StringArray or Kind.NumericMap or Kind.NumericSet or Kind.RegExp or Kind.RegExpArray or Kind.RegExpMatch => IlType(new(Result().Element)),
                                Kind.ClrNumberUnaryDelegate or Kind.ClrNumberPromise or Kind.ClrNumberArrayPromise => IlType(new(Result().Element)),
                                Kind.ClrNumberResolver => NumberResolver(),
                                _ => number
                            });
                            break;
                        }
                        case "memref.cast":
                        {
                            Arity(1, 1);
                            var source = f.Values[op.Operands[0]].Type;
                            if (source.Kind != Kind.Array || Result() != (source with { Length = -1 }))
                                throw Unsupported("Only erasing an array length is supported");
                            Load(op.Operands[0]);
                            break;
                        }
                        case "memref.dim":
                            Arity(2, 1); Expect(op.Results[0].Id, new(Kind.Index));
                            if (f.Values[op.Operands[0]].Type is not { Kind: Kind.Array, Rank: 1 }) throw Unsupported("memref.dim requires a vector");
                            // A rank-one memref has only dimension zero. The index
                            // must be a constant zero; do not ignore its value.
                            var dimension = f.Source.Blocks.SelectMany(b => b.Operations).SingleOrDefault(o => o.Results.Any(r => r.Id == op.Operands[1]));
                            if (dimension?.Name != "arith.constant" || dimension.Attributes.Length != 1 ||
                                dimension.Attributes[0].Value.Kind != "integer" || Bits(dimension.Attributes[0].Value) != 0)
                                throw Unsupported("Only constant dimension zero is implemented");
                            Load(op.Operands[0]); Ins(0x8e); Ins(0x6a); break;
                        case "memref.load": case "memref.store":
                        {
                            bool store = op.Name == "memref.store"; Arity(store ? 3 : 2, store ? 0 : 1);
                            if (attrs.Remove("nontemporal", out var hint) &&
                                (hint.Kind != "integer" || hint.Width != 1 || Bits(hint) != 0))
                                throw Unsupported("Unsupported non-temporal memory access");
                            int array = op.Operands[store ? 1 : 0], index = op.Operands[store ? 2 : 1];
                            Expect(index, new(Kind.Index));
                            var storage = f.Values[array].Type;
                            Storage element = storage.Item();
                            if (storage.Kind == Kind.ManagedReference)
                            {
                                if (!definitions.TryGetValue(index, out var offset) || offset.Name != "arith.constant" ||
                                    offset.Attributes.Length != 1 || offset.Attributes[0].Value.Kind != "integer" ||
                                    Bits(offset.Attributes[0].Value) != 0) throw Unsupported("Managed reference requires constant index zero");
                                if (store) Expect(op.Operands[0], element); else Expect(op.Results[0].Id, element);
                                Load(array);
                                if (store) Load(op.Operands[0]);
                                Indirect(element, store);
                                break;
                            }
                            if (storage.Kind != Kind.Array || storage.Rank != 1) throw Unsupported("Expected vector storage");
                            if (store) Expect(op.Operands[0], element); else Expect(op.Results[0].Id, element);
                            if (scalarLocals.Contains(array))
                            {
                                if (store) { Load(op.Operands[0]); Store(array); }
                                else Ins(0xfe0c, f.Values[array].Slot);
                                break;
                            }
                            Load(array); Load(index); Ins(0xb7);
                            if (store) Load(op.Operands[0]);
                            if (element.Kind is Kind.MethodParameter or Kind.TypeParameter or Kind.ImportedStruct or Kind.ImportedEnum or Kind.RegExpMatch or Kind.ByteView or Kind.Uint16View or Kind.StringOrByteView or Kind.PrimitiveValue)
                            {
                                Ins(store ? 0xa4 : 0xa3, IlType(element));
                                break;
                            }
                            Ins(element.Kind switch
                            {
                                Kind.Boolean or Kind.UInt8 => store ? 0x9c : 0x91,
                                Kind.Int8 => store ? 0x9c : 0x90,
                                Kind.Int16 => store ? 0x9d : 0x92,
                                Kind.UInt16 or Kind.Char => store ? 0x9d : 0x93,
                                Kind.Single => store ? 0xa0 : 0x98,
                                Kind.NativeInt or Kind.NativeUInt => store ? 0x9b : 0x97,
                                Kind.Int64 or Kind.UInt64 => store ? 0x9f : 0x96,
                                Kind.UInt32 => store ? 0x9e : 0x95,
                                Kind.Int32 => store ? 0x9e : 0x94,
                                Kind.ImportedClass or Kind.Array => store ? 0xa2 : 0x9a,
                                Kind.String or Kind.Value or Kind.Null or Kind.ClrRecord or Kind.ClrRecordList or Kind.ClrRecordMap or Kind.ClrNumericRecordMap or Kind.ClrOrderedRecordMap or Kind.ClrList or Kind.ClrWeakMap or Kind.ClrNumberDelegateList or Kind.ClrDelegate or
                                    Kind.ClrNumberUnaryDelegate or Kind.ClrNumberPromise or Kind.ClrNumberResolver or Kind.ClrNumberPromiseList or Kind.ClrStringArrayList or Kind.ClrNumberArrayPromise or
                                    Kind.ByteReadBuffer or Kind.ByteRecord or Kind.TextDecoder or Kind.Error or Kind.Uint32Array or Kind.Uint16Array or Kind.Int32Array or Kind.NumericArray or Kind.BitArray or Kind.StringArray or Kind.NumericMap or Kind.NumericSet or Kind.RegExp or Kind.RegExpArray => store ? 0xa2 : 0x9a,
                                _ => store ? 0xa1 : 0x99
                            });
                            break;
                        }
                        case "func.call":
                        {
                            var attr = Take("callee"); if (attr.Kind != "symbol") throw Unsupported("Only flat direct calls are implemented");
                            var callee = byName[Text(attr.Hex)];
                            Arity(callee.Inputs.Length, callee.Output.Kind == Kind.Void ? 0 : 1);
                            for (int i = 0; i < op.Operands.Length; i++) Expect(op.Operands[i], callee.Inputs[i]);
                            if (op.Results.Length != 0) Expect(op.Results[0].Id, callee.Output);
                            if (callee.Source.Blocks.IsEmpty && bindings != null && bindings.TryGetValue(callee.Name, out MlirExternalBinding? intrinsic))
                            {
                                if (intrinsic.ClrCall is { BoundDelegate: not null } group)
                                {
                                    if (callee.Output.Kind != Kind.ImportedClass || group.StructReceiver)
                                        throw Unsupported("Invalid CLR delegate construction");
                                    if (group.HasReceiver) Load(op.Operands[0]);
                                    else Ins(0x14); // ldnull
                                    if (group.VirtualTarget) Ins(0x25); // dup
                                    Ins(group.VirtualTarget ? 0xfe07 : 0xfe06, callee.Method);
                                    Ins(0x73, DelegateConstructor(IlType(callee.Output)));
                                    break;
                                }
                                if (intrinsic.ClrCall?.ZeroInitialize == true)
                                {
                                    int slot = f.Values[op.Results[0].Id].Slot;
                                    Ins(0xfe0d, slot);
                                    Ins(0xfe15, IlType(callee.Output)); // initobj
                                    Ins(0xfe0c, slot);
                                    break;
                                }
                                if (intrinsic.Pointer != PointerOperation.None)
                                {
                                    EmitPointer(intrinsic.Pointer, callee.Inputs[0].Item(), op.Operands);
                                    break;
                                }
                                if (intrinsic.DivisionOpcode != 0)
                                {
                                    Load(op.Operands[0]); Load(op.Operands[1]);
                                    Ins(intrinsic.DivisionOpcode);
                                    break;
                                }
                            }
                            if (Binds(callee, NullBinding))
                            {
                                // CLR null is the existing representation of TypeScript null.
                                // Avoid calling the compatibility helper to construct it.
                                Ins(0x14);
                                break;
                            }
                            if (callee.Output.Kind == Kind.Value)
                            {
                                if (callee.Inputs.Length == 0 && Binds(callee, UndefinedBinding))
                                    undefinedValues.Add(op.Results[0].Id);
                                else if (callee.Inputs.Length == 1 && callee.Inputs[0].Kind == Kind.String &&
                                    Binds(callee, BoxStringBinding))
                                {
                                    int operand = op.Operands[0];
                                    if (definitions.TryGetValue(operand, out var text) && text.Name == "tsnet.string_constant")
                                        boxedStringConstants.Add(op.Results[0].Id, operand);
                                    // Strings already satisfy the managed object representation.
                                    Load(operand);
                                    break;
                                }
                            }
                            if (TryEmitKnownEquality(callee, op)) break;
                            if (IsInt32Conversion(callee))
                            {
                                integerPairs ??= FindInt32Pairs(block);
                                if (integerPairs.TryGetValue(op.Results[0].Id, out var pair))
                                {
                                    packedPairs ??= [];
                                    if (!packedPairs.TryGetValue(pair.Input, out int slot))
                                    {
                                        slot = Local(new(Kind.Int64));
                                        packedPairs.Add(pair.Input, slot);
                                        if (integerPairConversion == 0)
                                            integerPairConversion = plan.Method(6, jsRuntime, "MlirInt32Pair", -16, [-3, -6]);
                                        Load(pair.Input); Ins(0x20, pair.Shift);
                                        Ins(0x28, integerPairConversion); Ins(0xfe0e, slot);
                                    }
                                    Ins(0xfe0c, slot);
                                    if (pair.Quotient) { Ins(0x20, 32); Ins(0x64); } // shr.un
                                    Ins(0x69); // conv.i4
                                    break;
                                }
                                if (TryEmitExactInt32(op.Operands[0])) break;
                            }
                            if (TryEmitIntegerArrayStore(callee, op)) break;
                            if (TryEmitUint16ArrayRead(callee, op)) break;
                            if (TryEmitStringArrayRead(callee, op)) break;
                            if (callee.Inputs.Length == 2 && callee.Inputs[0].Kind == Kind.CollectionView &&
                                callee.Inputs[1].Kind == Kind.Int32 && callee.Output.Kind == Kind.CollectionBlock &&
                                Binds(callee, CollectionViewBlockBinding))
                            {
                                if (collectionGetBlock == 0)
                                    collectionGetBlock = plan.Method(6, collectionView, "GetBlock", collectionBlock, [-6], flags: 1);
                                Ins(0xfe0d, f.Values[op.Operands[0]].Slot);
                                Load(op.Operands[1]); Ins(0x28, collectionGetBlock);
                                break;
                            }
                            if (TrySignedIndex(callee, op, out int integerIndex, out bool storeIndex)) {
                                Load(op.Operands[0]);
                                Load(integerIndex);
                                if (storeIndex) {
                                    if (indexSetInt32 == 0)
                                        indexSetInt32 = plan.Method(6, jsRuntime, "IndexSetInt32NumberKeyValue", -1, [-5, -6, -10]);
                                    Load(op.Operands[2]);
                                    Ins(0x28, indexSetInt32);
                                } else if (callee.Output.Kind == Kind.Number) {
                                    if (indexGetInt32Number == 0)
                                        indexGetInt32Number = plan.Method(6, jsRuntime, "IndexGetInt32Number", -10, [-5, -6]);
                                    Ins(0x28, indexGetInt32Number);
                                } else {
                                    if (indexGetInt32 == 0)
                                        indexGetInt32 = plan.Method(6, jsRuntime, "IndexGetInt32Key", -5, [-5, -6]);
                                    Ins(0x28, indexGetInt32);
                                }
                            } else if (ownFrameAccesses.TryGetValue(op, out var ownFrame)) {
                                Load(ownFrame.Frame);
                                foreach (int operand in op.Operands.Skip(2)) Load(operand);
                                Ins(0x28, ownFrame.Helper);
                            } else if (classStorage.TryLayout(callee, op, definitions, bindings, out int allocator)) {
                                for (int i = 0; i < 6; i++) Load(op.Operands[i]);
                                classStorage.LoadAllocator(f.Method, allocator, f.NextLabel++);
                                Ins(0x28, classStorage.CreateMethod);
                            } else if (objectStorage.TryLayout(callee, op, definitions, bindings, out int layoutGetter)) {
                                Ins(0x28, layoutGetter);
                                Ins(0x28, objectStorage.CreateMethod);
                            } else if (classStorage.TryNumericMethodSum(callee, op, definitions, bindings, out int methodSum)) {
                                foreach (int operand in op.Operands.Take(5)) Load(operand);
                                Ins(0x28, methodSum);
                            } else if (classStorage.TryStringLengthSum(callee, op, definitions, bindings, out int stringSum)) {
                                Load(op.Operands[0]); Load(op.Operands[1]); Ins(0x28, stringSum);
                            } else if (classStorage.TryProjection(callee, op, definitions, bindings, out int projection, out int projectionArgs)) {
                                for (int i = 0; i < projectionArgs; i++) Load(op.Operands[i]);
                                Ins(0x28, projection);
                            } else if (classStorage.TryDefaultConstruction(callee, op, definitions, bindings, out int constructor, out int[] constructorArgs)) {
                                foreach (int operand in constructorArgs) Load(operand);
                                Ins(0x28, constructor);
                            } else if (callee.ReceiverParameter is Storage genericSlot) {
                                int receiver = op.Operands[0];
                                MlirMethodExport? method = exports?.GetValueOrDefault(f.Name);
                                int parameter = genericSlot.Parameter;
                                IEnumerable<int>? bounds = null;
                                if (genericSlot.Kind == Kind.MethodParameter && method?.Bounds is {} methodBounds && parameter < methodBounds.Length)
                                    bounds = methodBounds[parameter];
                                else if (genericSlot.Kind == Kind.TypeParameter && method is { DeclaringType: > 0 } &&
                                    importedTypes?[method.DeclaringType - 1].ParameterBounds is {} classBounds && parameter < classBounds.Length)
                                    bounds = classBounds[parameter].Select(MlirClrType.ImportIndex);
                                else if (genericSlot.Kind == Kind.ImportedStruct)
                                    bounds = [parameter];
                                if (f.Values[receiver].Type.Kind != Kind.ManagedReference || f.Values[receiver].Type.Item() != genericSlot ||
                                    callee.CallOpcode != 0x6f ||
                                    bounds == null || importedTypes == null || callee.ReceiverInterface <= 0 ||
                                    !importedTypes[callee.ReceiverInterface - 1].IsInterface ||
                                    !bounds.Any(id => MlirClrType.CanUpcast(importedTypes, id, callee.ReceiverInterface)))
                                    throw Unsupported("Invalid constrained interface receiver");
                                int generic = IlType(genericSlot);
                                int firstArgument = genericSlot.Kind == Kind.ImportedStruct ? 1 : 2;
                                if (firstArgument == 1 || op.Operands.Length == firstArgument) Load(receiver);
                                else
                                {
                                    // Arguments may reassign the receiver. Classes keep the original
                                    // reference, while mutable structs need the live variable's address.
                                    if (!genericDefaults.TryGetValue(generic, out int zero))
                                        genericDefaults[generic] = zero = Local(genericSlot);
                                    int live = f.NextLabel++, ready = f.NextLabel++;
                                    Ins(0xfe0c, zero);
                                    Ins(0x8c, generic);
                                    Ins(0x3a, live);
                                    Ins(0xfe0d, f.Values[op.Operands[1]].Slot);
                                    Ins(0x38, ready);
                                    Ins(-1, live);
                                    Load(receiver);
                                    Ins(-1, ready);
                                }
                                for (int i = firstArgument; i < op.Operands.Length; i++) Load(op.Operands[i]);
                                Ins(0xfe16, generic);
                                Ins(0x6f, callee.Method);
                            } else if (callee.PackArrayIndices) {
                                Load(op.Operands[0]);
                                Ins(0x20, op.Operands.Length - 2);
                                Ins(0x8d, plan.Ref("System.Runtime", "System", "Int32"));
                                for (int i = 1; i < op.Operands.Length - 1; i++)
                                {
                                    Ins(0x25);
                                    Ins(0x20, i - 1);
                                    Load(op.Operands[i]);
                                    Ins(0x9e);
                                }
                                Load(op.Operands[^1]);
                                Ins(0x28, callee.Method);
                            } else {
                                foreach (int operand in op.Operands) Load(operand);
                                if (callee.TypeToken != 0) Ins(0xd0, callee.TypeToken);
                                if (callee.VolatileField) Ins(0xfe13);
                                if (callee.CallOpcode != 0) Ins(callee.CallOpcode, callee.Method);
                            }
                            break;
                        }
                        case "tsnet.static_reset": case "tsnet.static_mark": case "tsnet.static_check":
                        case "tsnet.static_initialize": case "tsnet.static_read": case "tsnet.static_write":
                        {
                            bool read = op.Name == "tsnet.static_read";
                            bool initialize = op.Name == "tsnet.static_initialize";
                            bool write = op.Name == "tsnet.static_write";
                            bool check = op.Name == "tsnet.static_check";
                            Arity(initialize || write ? 1 : 0, read ? 1 : 0);
                            var attribute = Take("slot");
                            if (attribute.Kind != "string") throw Unsupported("Invalid static slot name");
                            string name = Text(attribute.Hex);
                            if (!staticFlags.TryGetValue(name, out int flag))
                                staticFlags.Add(name, flag = plan.Field(program, -2, "__initialized_" + name));
                            if (!read && !initialize && !write && !check)
                            {
                                Ins(0x20, op.Name == "tsnet.static_mark" ? 1 : 0);
                                Ins(0x80, flag);
                                break;
                            }
                            if (!initialize)
                            {
                                Ins(0x7e, flag);
                                if (check)
                                {
                                    if (checkStaticInitialized == 0)
                                        checkStaticInitialized = plan.Method(6, jsRuntime, "CheckStaticInitialized", -1, [-2]);
                                    Ins(0x28, checkStaticInitialized);
                                    break;
                                }
                                if (checkInitialized == 0) checkInitialized = plan.Method(6, jsRuntime, "CheckInitialized", -1, [-2]);
                                Ins(0x28, checkInitialized);
                            }
                            var type = read ? Result() : f.Values[op.Operands[0]].Type;
                            if (type.Kind is not (Kind.Double or Kind.Boolean or Kind.String or Kind.ClrRecord or Kind.ClrRecordList or Kind.ClrRecordMap or Kind.ClrNumericRecordMap or Kind.ClrOrderedRecordMap or Kind.Number or Kind.OptionalBoolean or Kind.OptionalString or Kind.ByteReadBuffer or Kind.ByteRecord or Kind.ByteView or Kind.Uint16View or Kind.TextDecoder or Kind.Error or Kind.Uint32Array or Kind.Uint16Array or Kind.Int32Array or Kind.NumericArray or Kind.BitArray or Kind.StringArray or Kind.NumericMap or Kind.NumericSet or Kind.RegExp or Kind.RegExpArray or Kind.RegExpMatch or Kind.ClrNumberUnaryDelegate or Kind.ClrDelegate) &&
                                type.Kind is not (Kind.ClrWeakMap or Kind.ImportedClass) && type is not { Kind: Kind.Array, Element: Kind.ClrRecord, Length: >= 0 })
                                throw Unsupported("Unsupported static field type " + type.Kind);
                            if (!staticValues.TryGetValue(name, out var value))
                            {
                                value = (type, plan.Field(program, IlType(type), "__static_" + name));
                                staticValues.Add(name, value);
                            }
                            if (value.Type != type) throw Unsupported("Conflicting types for static slot " + name);
                            if (read) Ins(0x7e, value.Field);
                            else
                            {
                                Load(op.Operands[0]);
                                Ins(0x80, value.Field);
                                if (initialize)
                                {
                                    Ins(0x20, 1);
                                    Ins(0x80, flag);
                                }
                            }
                            break;
                        }
                        case "tsnet.clr_record_cast":
                        {
                            Arity(1, 1);
                            Load(op.Operands[0]);
                            if (Result() is { Kind: Kind.ClrRecord, Layout: { } layout })
                                Ins(0x74, clrRecords.Record(layout).Type);
                            break;
                        }
                        case "tsnet.clr_record_new":
                            Arity(0, 1);
                            Ins(0x73, clrRecords.Record(Result().Layout!).Constructor);
                            break;
                        case "tsnet.clr_list_upcast":
                        {
                            Arity(1, 1);
                            var source = f.Values[op.Operands[0]].Type;
                            if (source is not { Kind: Kind.ClrRecord, Layout.ClassName: { } name } ||
                                !classListBases.TryGetValue(name, out var listBase) || Type(listBase) != Result())
                                throw Unsupported("Expected an upcast to the declared CLR list base");
                            Load(op.Operands[0]);
                            break;
                        }
                        case "tsnet.clr_record_missing":
                            Arity(0, 1);
                            if (!IsClrReference(Result()))
                                throw Unsupported("Expected a CLR reference type");
                            Ins(0x14);
                            break;
                        case "tsnet.clr_record_equal":
                        {
                            Arity(2, 1);
                            Storage type = f.Values[op.Operands[0]].Type;
                            if (!IsClrReference(type))
                                throw Unsupported("Expected CLR reference operands");
                            Expect(op.Operands[1], type);
                            Expect(op.Results[0].Id, new(Kind.Boolean));
                            Load(op.Operands[0]);
                            Load(op.Operands[1]);
                            Ins(0xfe01);
                            break;
                        }
                        case "tsnet.record_list_result_pack":
                        {
                            Arity(2, 1);
                            if (Result() is not { Kind: Kind.RecordListResult, Layout: { } layout })
                                throw Unsupported("Expected a CLR record list result");
                            Expect(op.Operands[0], new(Kind.ClrRecordList, Layout: layout));
                            Expect(op.Operands[1], new(Kind.Boolean));
                            Load(op.Operands[0]); Load(op.Operands[1]);
                            Ins(0x73, RecordListResult(layout).Constructor);
                            break;
                        }
                        case "tsnet.record_list_result_list": case "tsnet.record_list_result_flag":
                        {
                            Arity(1, 1);
                            var input = f.Values[op.Operands[0]];
                            if (input.Type is not { Kind: Kind.RecordListResult, Layout: { } layout })
                                throw Unsupported("Expected a CLR record list result operand");
                            bool list = op.Name == "tsnet.record_list_result_list";
                            Expect(op.Results[0].Id, list ? new(Kind.ClrRecordList, Layout: layout) : new(Kind.Boolean));
                            var result = RecordListResult(layout);
                            Ins(0xfe0d, input.Slot);
                            Ins(0x28, list ? result.List : result.Flag);
                            break;
                        }
                        case "tsnet.error_new":
                        {
                            Arity(2, 1);
                            if (Result() is not { Kind: Kind.Error, Layout: { } layout })
                                throw Unsupported("Expected an Error type with own fields");
                            Expect(op.Operands[0], new(Kind.String));
                            Expect(op.Operands[1], new(Kind.Boolean));
                            Load(op.Operands[0]); Load(op.Operands[1]);
                            Ins(0x73, clrRecords.Record(layout, BaseErrorType()).Constructor);
                            break;
                        }
                        case "tsnet.error_base":
                            Arity(1, 1);
                            if (f.Values[op.Operands[0]].Type is not { Kind: Kind.Error, Layout: not null } ||
                                Result() != new Storage(Kind.Error))
                                throw Unsupported("Expected a conversion from an Error with own fields to the base Error type");
                            Load(op.Operands[0]);
                            break;
                        case "tsnet.clr_record_read": case "tsnet.clr_record_write":
                        {
                            bool write = op.Name == "tsnet.clr_record_write";
                            Arity(write ? 2 : 1, write ? 0 : 1);
                            var receiver = f.Values[op.Operands[0]].Type;
                            if (receiver.Kind is not (Kind.ClrRecord or Kind.Error) || receiver.Layout == null)
                                throw Unsupported("Expected a receiver with a CLR field layout");
                            var field = clrRecords.Record(receiver.Layout, receiver.Kind == Kind.Error ? BaseErrorType() : 0)
                                .Fields[Text(Take("field").Hex)];
                            Expect(write ? op.Operands[1] : op.Results[0].Id, field.Storage);
                            Load(op.Operands[0]);
                            if (write) Load(op.Operands[1]);
                            Ins(write ? 0x7d : 0x7b, field.Token);
                            break;
                        }
                        case "tsnet.clr_list_new":
                        {
                            Arity(0, 1);
                            var list = ClrList(Result());
                            bool sized = op.Attributes.Length != 0;
                            if (sized)
                            {
                                var capacity = Take("capacity");
                                if (capacity.Kind != "integer" || capacity.Width != 32 || Bits(capacity) > int.MaxValue)
                                    throw Unsupported("Invalid CLR list capacity");
                                Ins(0x20, (int)Bits(capacity));
                            }
                            Ins(0x73, sized ? list.SizedConstructor : list.Constructor);
                            break;
                        }
                        case "tsnet.clr_weak_map_new":
                        {
                            Arity(0, 1);
                            var map = Result();
                            if (map.Kind != Kind.ClrWeakMap) throw Unsupported("Expected a CLR weak map");
                            Ins(0x73, plan.Method(6, WeakMapType(map), ".ctor", -1, [], flags: 1));
                            break;
                        }
                        case "tsnet.clr_weak_map_call":
                        {
                            var method = Text(Take("method").Hex);
                            bool set = method == "set";
                            Arity(set ? 3 : 2, 1);
                            var map = f.Values[op.Operands[0]].Type;
                            if (map is not { Kind: Kind.ClrWeakMap, List: { } value } ||
                                f.Values[op.Operands[1]].Type.Kind != Kind.ClrRecord)
                                throw Unsupported("Expected a CLR weak map and object key");
                            int mapType = WeakMapType(map);
                            int target = method switch
                            {
                                "set" => plan.Method(6, mapType, "Set", -1, [-5, -17], flags: 1),
                                "get" => plan.Method(6, mapType, "Get", -17, [-5], flags: 1),
                                "has" => plan.Method(6, mapType, "Has", -2, [-5], flags: 1),
                                "delete" => plan.Method(6, mapType, "Delete", -2, [-5], flags: 1),
                                _ => throw Unsupported("Unknown CLR weak map method")
                            };
                            Expect(op.Results[0].Id, set ? map : method == "get" ? value.Type : new(Kind.Boolean));
                            Load(op.Operands[0]);
                            Load(op.Operands[1]);
                            if (set)
                            {
                                Expect(op.Operands[2], value.Type);
                                Load(op.Operands[2]);
                            }
                            Ins(0x6f, target);
                            if (set) Load(op.Operands[0]);
                            break;
                        }
                        case "tsnet.clr_record_map_new":
                        {
                            Arity(0, 1);
                            var result = Result();
                            if (result is not { Kind: Kind.ClrRecordMap or Kind.ClrNumericRecordMap or Kind.ClrOrderedRecordMap, Layout: { } layout })
                                throw Unsupported("Expected a CLR record map");
                            Ins(0x73, clrRecords.Map(layout, result.Kind).Constructor);
                            break;
                        }
                        case "tsnet.clr_record_map_keys":
                        {
                            Arity(1, 1);
                            if (f.Values[op.Operands[0]].Type is not { Kind: Kind.ClrOrderedRecordMap, Layout: { } layout })
                                throw Unsupported("Expected an ordered CLR record map");
                            Expect(op.Results[0].Id, new(Kind.StringArray));
                            Load(op.Operands[0]);
                            Ins(0x28, OrderedRecordMapKeys(layout));
                            break;
                        }
                        case "tsnet.clr_record_map_read": case "tsnet.clr_record_map_write":
                        {
                            bool write = op.Name == "tsnet.clr_record_map_write";
                            Arity(write ? 3 : 2, write ? 0 : 1);
                            var receiver = f.Values[op.Operands[0]].Type;
                            if (receiver is not { Kind: Kind.ClrRecordMap or Kind.ClrNumericRecordMap or Kind.ClrOrderedRecordMap, Layout: { } layout })
                                throw Unsupported("Expected a CLR record map");
                            int element = write ? op.Operands[2] : op.Results[0].Id;
                            Expect(element, new(Kind.ClrRecord, Layout: layout));
                            var key = f.Values[op.Operands[1]].Type;
                            bool numeric = receiver.Kind == Kind.ClrNumericRecordMap;
                            if (numeric ? key.Kind is not (Kind.Double or Kind.Number) : key.Kind != Kind.String)
                                throw Unsupported("Expected a matching CLR record map key");
                            var map = clrRecords.Map(layout, receiver.Kind);
                            Load(op.Operands[0]); Load(op.Operands[1]);
                            if (numeric)
                            {
                                ref int convert = ref (key.Kind == Kind.Number ? ref optionalNumericRecordKey : ref numericRecordKey);
                                if (convert == 0) convert = plan.Method(6, jsRuntime, "MlirRecordIndex", -16, [key.IlType]);
                                Ins(0x28, convert);
                            }
                            if (write)
                            {
                                Load(element);
                                Ins(0x6f, map.Write);
                                break;
                            }
                            Ins(0xfe0d, f.Values[element].Slot);
                            Ins(0x6f, map.Read);
                            Ins(0x26); // TryGetValue has already stored the result or null.
                            continue;
                        }
                        case "tsnet.clr_list_copy":
                        {
                            Arity(1, 1);
                            var result = Result();
                            if (result.Kind != Kind.ClrRecordList) throw Unsupported("Expected a CLR record list");
                            Expect(op.Operands[0], result);
                            var list = ClrList(result);
                            Load(op.Operands[0]);
                            Ins(0x16); // start = 0
                            Load(op.Operands[0]);
                            Ins(0x6f, list.Count);
                            Ins(0x6f, clrRecords.GetRange(list));
                            break;
                        }
                        case "tsnet.clr_list_sort":
                        {
                            Arity(2, 0);
                            var list = f.Values[op.Operands[0]].Type;
                            var callback = f.Values[op.Operands[1]].Type;
                            var element = new Storage(Kind.ClrRecord, Layout: list.Layout);
                            if (list.Kind != Kind.ClrRecordList || callback.Kind != Kind.ClrDelegate ||
                                callback.Signature is not {} signature || signature.Result.Kind != Kind.Number ||
                                !signature.Parameters.SequenceEqual(new[] { element, element }))
                                throw Unsupported("Invalid CLR record list comparator");
                            Load(op.Operands[0]);
                            Load(op.Operands[1]);
                            Ins(0x28, StableRecordSort(IlType(element)));
                            break;
                        }
                        case "tsnet.clr_list_index_of":
                        {
                            Arity(2, 1);
                            var list = f.Values[op.Operands[0]].Type;
                            if (list.Kind != Kind.ClrRecordList || Result().Kind != Kind.Int32)
                                throw Unsupported("Expected a CLR record list and int32 search result");
                            Expect(op.Operands[1], new(Kind.ClrRecord, Layout: list.Layout));
                            Load(op.Operands[0]);
                            Load(op.Operands[1]);
                            Ins(0x6f, clrRecords.IndexOf(ClrList(list)));
                            break;
                        }
                        case "tsnet.clr_list_reverse":
                        {
                            Arity(1, 0);
                            var list = f.Values[op.Operands[0]].Type;
                            if (list.Kind != Kind.ClrRecordList) throw Unsupported("Expected a CLR record list");
                            Load(op.Operands[0]);
                            Ins(0x6f, clrRecords.Reverse(ClrList(list)));
                            break;
                        }
                        case "tsnet.clr_list_remove_last":
                        {
                            Arity(1, 0);
                            var list = f.Values[op.Operands[0]].Type;
                            if (list.Kind != Kind.ClrRecordList) throw Unsupported("Expected a CLR record list");
                            var members = ClrList(list);
                            int empty = f.NextLabel++;
                            Load(op.Operands[0]);
                            Ins(0x6f, members.Count);
                            Ins(0x39, empty);
                            Load(op.Operands[0]);
                            Load(op.Operands[0]);
                            Ins(0x6f, members.Count);
                            Ins(0x20, 1);
                            Ins(0x59); // sub
                            Ins(0x6f, clrRecords.RemoveAt(members));
                            Ins(-1, empty);
                            break;
                        }
                        case "tsnet.clr_list_write":
                        {
                            Arity(3, 0);
                            var list = ClrList(f.Values[op.Operands[0]].Type);
                            foreach (int operand in op.Operands) Load(operand);
                            Ins(0x6f, list.Write);
                            break;
                        }
                        case "tsnet.clr_list_append": case "tsnet.clr_list_read": case "tsnet.clr_list_count":
                        {
                            bool count = op.Name == "tsnet.clr_list_count";
                            bool append = op.Name == "tsnet.clr_list_append";
                            Arity(count ? 1 : 2, append ? 0 : 1);
                            var list = ClrList(f.Values[op.Operands[0]].Type);
                            if (op.Name == "tsnet.clr_list_read" && attrs.ContainsKey("null_on_missing"))
                            {
                                var missing = Take("null_on_missing");
                                if (missing.Kind != "integer" || missing.Width != 1 || Bits(missing) != 1 ||
                                    Result().Kind is not (Kind.ClrRecord or Kind.ClrRecordList or Kind.ClrList or Kind.StringArray or Kind.OptionalString))
                                    throw Unsupported("Invalid nullable CLR list read");
                                int absent = f.NextLabel++, done = f.NextLabel++;
                                Load(op.Operands[1]);
                                Load(op.Operands[0]);
                                Ins(0x6f, list.Count);
                                Ins(0xfe05); // clt.un rejects negative indices as well.
                                Ins(0x39, absent);
                                Load(op.Operands[0]);
                                Load(op.Operands[1]);
                                Ins(0x6f, list.Read);
                                Ins(0x38, done);
                                Ins(-1, absent);
                                Ins(0x14);
                                Ins(-1, done);
                                break;
                            }
                            foreach (int operand in op.Operands) Load(operand);
                            Ins(0x6f, count ? list.Count : append ? list.Add : list.Read);
                            break;
                        }
                        case "tsnet.clr_delegate":
                        {
                            int captures = op.Operands.Length;
                            Arity(captures, 1);
                            var symbol = Take("callee");
                            if (Result().Signature is not { } signature || Result().Kind != Kind.ClrDelegate ||
                                symbol.Kind != "symbol" || !byName.TryGetValue(Text(symbol.Hex), out var target) ||
                                target.Source.Blocks.IsEmpty || captures > 1 || target.Inputs.Length < captures ||
                                !target.Inputs.AsSpan()[captures..].SequenceEqual(signature.Parameters) ||
                                target.Output != signature.Result)
                                throw Unsupported("Invalid CLR delegate target");
                            if (captures == 0) Ins(0x14);
                            else
                            {
                                var state = f.Values[op.Operands[0]].Type;
                                if (state.Kind is not (Kind.ByteReadBuffer or Kind.Uint16Array or Kind.Int32Array or Kind.ClrRecord or Kind.ClrRecordList) ||
                                    target.Inputs[0] != state)
                                    throw Unsupported("Invalid bound state for CLR delegate");
                                Load(op.Operands[0]);
                            }
                            Ins(0xfe06, target.Method);
                            Ins(0x73, DelegateConstructor(IlType(Result())));
                            break;
                        }
                        case "tsnet.clr_delegate_null":
                            Arity(0, 1);
                            if (Result().Kind != Kind.ClrDelegate) throw Unsupported("Expected CLR delegate");
                            Ins(0x14);
                            break;
                        case "tsnet.clr_delegate_present":
                            Arity(1, 1);
                            if (f.Values[op.Operands[0]].Type.Kind != Kind.ClrDelegate || Result().Kind != Kind.Boolean)
                                throw Unsupported("Expected a CLR delegate operand and boolean result");
                            Load(op.Operands[0]);
                            Ins(0x14);
                            Ins(0xfe03); // cgt.un compares an object reference against null.
                            break;
                        case "tsnet.clr_delegate_call":
                        {
                            if (op.Operands.IsEmpty || f.Values[op.Operands[0]].Type is not
                                { Kind: Kind.ClrDelegate, Signature: { } signature } storage)
                                throw Unsupported("Expected CLR delegate");
                            bool action = signature.Result.Kind == Kind.Void;
                            int count = signature.Parameters.Length;
                            Arity(count + 1, action ? 0 : 1);
                            if (!action) Expect(op.Results[0].Id, signature.Result);
                            for (int index = 0; index < count; index++) Expect(op.Operands[index + 1], signature.Parameters[index]);
                            int type = IlType(storage);
                            if (!delegateInvokes.TryGetValue(type, out int invoke))
                                delegateInvokes.Add(type, invoke = plan.Method(6, type, "Invoke",
                                    action ? -1 : AssemblyPlan.TypeParameter(count),
                                    Enumerable.Range(0, count).Select(AssemblyPlan.TypeParameter).ToArray(), flags: 1));
                            foreach (int operand in op.Operands) Load(operand);
                            Ins(0x6f, invoke);
                            break;
                        }
                        case "tsnet.clr_number_delegate":
                        {
                            int captures = op.Operands.Length;
                            Arity(captures, 1);
                            var symbol = Take("callee");
                            var kind = Result().Kind;
                            bool executor = kind == Kind.ClrNumberExecutor;
                            bool action = kind == Kind.ClrNumberResolver;
                            bool unary = executor || action || kind is Kind.ClrNumberUnaryDelegate or Kind.ClrNumberArrayDelegate;
                            var parameter = kind switch
                            {
                                Kind.ClrNumberExecutor => Kind.ClrNumberResolver,
                                Kind.ClrNumberArrayDelegate => Kind.NumericArray,
                                _ => Kind.Number
                            };
                            if (captures > 1 || !unary && kind != Kind.ClrNumberDelegate ||
                                symbol.Kind != "symbol" || !byName.TryGetValue(Text(symbol.Hex), out var target) ||
                                target.Source.Blocks.IsEmpty || target.Inputs.Length != captures + (unary ? 1 : 0) ||
                                unary && target.Inputs[captures].Kind != parameter ||
                                target.Output.Kind != (executor || action ? Kind.Void : Kind.Number))
                                throw Unsupported("Invalid CLR numeric delegate target");
                            if (captures == 0) Ins(0x14);
                            else
                            {
                                if (target.Inputs[0].Kind != Kind.ClrRecord) throw Unsupported("Expected CLR capture record");
                                Expect(op.Operands[0], target.Inputs[0]);
                                Load(op.Operands[0]);
                            }
                            Ins(0xfe06, target.Method);
                            Ins(0x73, DelegateConstructor(IlType(Result())));
                            break;
                        }
                        case "tsnet.clr_number_resolve":
                            Arity(2, 0);
                            Expect(op.Operands[0], new(Kind.ClrNumberResolver));
                            Expect(op.Operands[1], new(Kind.Number));
                            if (numberResolverInvoke == 0)
                                numberResolverInvoke = plan.Method(6, NumberResolver(), "Invoke", -1, [-17], flags: 1);
                            Load(op.Operands[0]);
                            Load(op.Operands[1]);
                            Ins(0x6f, numberResolverInvoke);
                            break;
                        case "tsnet.clr_number_delegate_call":
                        {
                            if (op.Operands.Length == 2)
                            {
                                Arity(2, 1);
                                var type = new Storage(Kind.ClrNumberUnaryDelegate);
                                Expect(op.Operands[0], type);
                                Expect(op.Operands[1], new(Kind.Number));
                                if (Result().Kind != Kind.Number) throw Unsupported("Expected number delegate result");
                                if (unaryNumberDelegateInvoke == 0)
                                    unaryNumberDelegateInvoke = plan.Method(6, IlType(type), "Invoke", -19, [-17], flags: 1);
                                Load(op.Operands[0]);
                                Load(op.Operands[1]);
                                Ins(0x6f, unaryNumberDelegateInvoke);
                                break;
                            }
                            Arity(1, 1);
                            Expect(op.Operands[0], new(Kind.ClrNumberDelegate));
                            if (Result().Kind != Kind.Number) throw Unsupported("Expected number delegate result");
                            if (numberDelegateInvoke == 0)
                                numberDelegateInvoke = plan.Method(6, NumberDelegate(), "Invoke", -17, [], flags: 1);
                            Load(op.Operands[0]);
                            Ins(0x6f, numberDelegateInvoke);
                            break;
                        }
                        case "tsnet.make_number0_function":
                        {
                            Arity(1, 1); Expect(op.Operands[0], new(Kind.Value)); Expect(op.Results[0].Id, new(Kind.Value));
                            var symbol = Take("callee");
                            if (symbol.Kind != "symbol" || !byName.TryGetValue(Text(symbol.Hex), out var target) ||
                                target.Source.Blocks.IsEmpty || target.Inputs.Length != 2 || target.Inputs.Any(t => t.Kind != Kind.Value) ||
                                target.Output.Kind != Kind.Number) throw Unsupported("Invalid zero-parameter numeric adapter");
                            var name = Take("name"); var source = Take("source"); var length = Take("length"); var ordinary = Take("ordinary");
                            if (name.Kind != "string" || source.Kind != "string" || length.Kind != "integer" || length.Width != 32 ||
                                Bits(length) > int.MaxValue || ordinary.Kind != "integer" || ordinary.Width != 1 || Bits(ordinary) > 1)
                                throw Unsupported("Invalid callable metadata");
                            if (number0BodyType == 0) {
                                number0BodyType = plan.Ref("Tsnet.Runtime", "", "MlirNumber0Body");
                                number0BodyConstructor = plan.Method(6, number0BodyType, ".ctor", -1, [-5, -9], flags: 1);
                                createNumber0Function = plan.Method(6, jsRuntime, "MlirFunctionNumber0", -5,
                                    [number0BodyType, -5, -4, -6, -4, -2]);
                            }
                            if (!number0Bodies.TryGetValue(target.Method, out int body)) {
                                body = plan.Field(program, number0BodyType, "__number0_body" + number0Bodies.Count);
                                number0Bodies.Add(target.Method, body);
                            }
                            int ready = f.NextLabel++;
                            Ins(0x7e, body); Ins(0x25); Ins(0x3a, ready); Ins(0x26);
                            Ins(0x14); Ins(0xfe06, target.Method); Ins(0x73, number0BodyConstructor);
                            Ins(0x25); Ins(0x80, body); Ins(-1, ready);
                            Load(op.Operands[0]);
                            plan.StringBytes(f.Method, Convert.FromHexString(name.Hex ?? throw Unsupported("Missing callable name")));
                            Ins(0x20, (int)Bits(length));
                            plan.StringBytes(f.Method, Convert.FromHexString(source.Hex ?? throw Unsupported("Missing callable source")));
                            if (attrs.Remove("field", out var field)) {
                                if (field.Kind != "string" || Bits(ordinary) != 0 || Bits(length) != 0)
                                    throw Unsupported("Invalid numeric field method metadata");
                                if (createNumberFieldFunction == 0) createNumberFieldFunction = plan.Method(6, jsRuntime,
                                    "MlirFunctionNumberField", -5, [number0BodyType, -5, -4, -6, -4, -4]);
                                plan.StringBytes(f.Method, Convert.FromHexString(field.Hex ?? throw Unsupported("Missing field name")));
                                Ins(0x28, createNumberFieldFunction);
                            } else {
                                Ins(0x20, (int)Bits(ordinary)); Ins(0x28, createNumber0Function);
                            }
                            break;
                        }
                        case "tsnet.known_closure_environment":
                        {
                            Arity(1, 1); Expect(op.Operands[0], new(Kind.Value)); Expect(op.Results[0].Id, new(Kind.Value));
                            var symbol = Take("adapter");
                            if (symbol.Kind != "symbol" || !byName.TryGetValue(Text(symbol.Hex), out var adapter) ||
                                adapter.Source.Blocks.IsEmpty || adapter.Inputs.Length is not (3 or 4) ||
                                adapter.Inputs.Take(adapter.Inputs.Length - 1).Any(type => type.Kind != Kind.Value))
                                throw Unsupported("Invalid known closure adapter");
                            string argumentKind = (adapter.Inputs.Length, adapter.Inputs[^1].Kind, adapter.Output.Kind) switch {
                                (3, Kind.Value, Kind.Value) => "value1",
                                (3, Kind.Number, Kind.Number) => "number_to_number",
                                (4, Kind.Number, Kind.Number) => "value_number2",
                                _ => throw Unsupported("Invalid known closure adapter signature")
                            };
                            Load(op.Operands[0]);
                            LoadArgumentAdapter(argumentKind, adapter.Method);
                            string probe = argumentKind == "value1" ? "MlirKnownValueClosureEnvironment" : "MlirKnownNumberClosureEnvironment";
                            Ins(0x28, plan.Method(6, jsRuntime, probe, -5,
                                [-5, ArgumentFactory(argumentKind).Type]));
                            break;
                        }
                        case "tsnet.make_function":
                        {
                            Arity(1, 1); Expect(op.Operands[0], new(Kind.Value)); Expect(op.Results[0].Id, new(Kind.Value));
                            var symbol = Take("callee");
                            if (symbol.Kind != "symbol" || !byName.TryGetValue(Text(symbol.Hex), out var target) ||
                                target.Source.Blocks.IsEmpty || target.Inputs.Length != 3 ||
                                target.Inputs.Any(t => t.Kind != Kind.Value) || target.Output.Kind != Kind.Value)
                                throw Unsupported("Invalid callable adapter");
                            var name = Take("name"); var source = Take("source"); var length = Take("length"); var ordinary = Take("ordinary");
                            if (name.Kind != "string" || source.Kind != "string" || length.Kind != "integer" || length.Width != 32 ||
                                Bits(length) > int.MaxValue || ordinary.Kind != "integer" || ordinary.Width != 1 || Bits(ordinary) > 1)
                                throw Unsupported("Invalid callable metadata");
                            Function? argumentTarget = null;
                            string? argumentKind = null;
                            bool arrayNumber1 = attrs.Remove("number1_array", out var arrayNumber);
                            if (arrayNumber1 && (arrayNumber!.Kind != "integer" || arrayNumber.Width != 1 || Bits(arrayNumber) != 1))
                                throw Unsupported("Invalid numeric array callback marker");
                            foreach (string kind in new[] { "number1", "value1", "value_number2", "number_pair" }) {
                                if (!attrs.Remove(kind + "_callee", out var argumentSymbol)) continue;
                                if (argumentTarget != null) throw Unsupported("Conflicting callable adapters");
                                bool pair = kind is "value_number2" or "number_pair";
                                if (argumentSymbol.Kind != "symbol" || !byName.TryGetValue(Text(argumentSymbol.Hex), out argumentTarget) ||
                                    argumentTarget.Source.Blocks.IsEmpty || argumentTarget.Inputs.Length != (pair ? 4 : 3) ||
                                    argumentTarget.Inputs[0] != new Storage(Kind.Value) || argumentTarget.Inputs[1] != new Storage(Kind.Value) ||
                                    argumentTarget.Inputs[2] != new Storage(kind is "number1" or "number_pair" ? Kind.Number : Kind.Value) ||
                                    pair && argumentTarget.Inputs[3] != new Storage(Kind.Number) ||
                                    (kind == "number1"
                                        ? argumentTarget.Output != new Storage(Kind.Value) && argumentTarget.Output != new Storage(Kind.Number)
                                        : argumentTarget.Output != new Storage(pair ? Kind.Number : Kind.Value)))
                                    throw Unsupported("Invalid typed callable adapter");
                                argumentKind = kind == "number1" && argumentTarget.Output.Kind == Kind.Number ? "number_to_number" : kind;
                            }
                            if (arrayNumber1 && argumentKind is not ("number1" or "number_to_number"))
                                throw Unsupported("Numeric array callback requires a unary numeric adapter");
                            EnsureFunctionFactory();
                            if (!functionBodies.TryGetValue(target.Method, out int cachedBody))
                            {
                                cachedBody = plan.Field(program, functionBodyType, "__function_body" + functionBodies.Count);
                                functionBodies.Add(target.Method, cachedBody);
                            }
                            // The static adapter has no captured state. Share
                            // its CLR delegate, but keep every JS function and
                            // its environment/metadata fresh. Races can create
                            // equivalent delegates, as with Roslyn's cache.
                            int ready = f.NextLabel++;
                            Ins(0x7e, cachedBody); Ins(0x25); Ins(0x3a, ready); Ins(0x26);
                            Ins(0x14); Ins(0xfe06, target.Method); Ins(0x73, functionBodyConstructor);
                            Ins(0x25); Ins(0x80, cachedBody); Ins(-1, ready);
                            if (argumentTarget != null && argumentKind != "number_pair")
                                LoadArgumentAdapter(argumentKind!, argumentTarget.Method);
                            Load(op.Operands[0]);
                            plan.StringBytes(f.Method, Convert.FromHexString(name.Hex ?? throw Unsupported("Missing callable name")));
                            Ins(0x20, (int)Bits(length));
                            plan.StringBytes(f.Method, Convert.FromHexString(source.Hex ?? throw Unsupported("Missing callable source")));
                            Ins(0x20, (int)Bits(ordinary));
                            if (arrayNumber1 || argumentKind == "number_pair") {
                                int unaryDelegateType = arrayNumber1 ? argumentFactories[argumentKind!].Type : 0;
                                Ins(0x73, NumericCallbackConstructor(argumentTarget!, op.Source, unaryDelegateType));
                            }
                            else Ins(0x28, argumentTarget == null ? createFunction : argumentFactories[argumentKind!].Factory);
                            break;
                        }
                        case "cf.br": Arity(op.Successors[0].Arguments.Length, 0, 1); Edge(op.Successors[0]); break;
                        case "cf.cond_br":
                        {
                            Arity(1 + op.Successors.Sum(s => s.Arguments.Length), 0, 2);
                            Expect(op.Operands[0], new(Kind.Boolean));
                            var segments = Take("operandSegmentSizes");
                            if (segments.Kind != "i32array" || !segments.Integers.SequenceEqual(new[] { 1, op.Successors[0].Arguments.Length, op.Successors[1].Arguments.Length }))
                                throw Unsupported("Conditional branch segment mismatch");
                            int no = f.NextLabel++; Load(op.Operands[0]); Ins(0x39, no);
                            Edge(op.Successors[0]); Ins(-1, no); Edge(op.Successors[1]); break;
                        }
                        case "func.return":
                            if (protectedOp != null) throw Unsupported("Function return inside protected region");
                            Arity(f.Output.Kind == Kind.Void ? 0 : 1, 0);
                            if (op.Operands.Length != 0) { Expect(op.Operands[0], f.Output); Load(op.Operands[0]); }
                            Ins(0x2a); break;
                        case "tsnet.proven_string":
                            throw new MlirStringRepresentationException($"Function '{f.Name}' has an unproven required-string or string-result boundary");
                        case "tsnet.proven_number":
                            throw Disabled(f.Name, op.Source, "a typed array write whose index may be undefined");
                        default: throw Unsupported("Unsupported operation " + op.Name);
                    }
                    if (attrs.Count != 0) throw Unsupported($"Unsupported attributes on {op.Name}: {string.Join(", ", attrs.Keys)}");
                    if (op.Results.Length == 1 && op.Name is not ("tsnet.try_catch" or "tsnet.try_finally") &&
                        !refOrigins.ContainsKey(op.Results[0].Id) &&
                        !(op.Name == "tsnet.local" && Result().Element is Kind.MethodParameter or Kind.TypeParameter) &&
                        !(op.Name == "memref.alloca" && scalarLocals.Contains(op.Results[0].Id) && Result().Element is Kind.Pointer or Kind.Int64 or Kind.UInt64 or Kind.NativeInt or Kind.NativeUInt))
                        Store(op.Results[0].Id);
                    if (stopFlow?.Calls.Contains(op) == true)
                    {
                        int resume = f.NextLabel++;
                        Ins(0x28, hasPendingStop);
                        Ins(0x39, resume);
                        if (stopHandler < 0) ReturnAfterStop();
                        else
                        {
                            int matches = f.NextLabel++;
                            Ins(0x28, takePendingStop);
                            Ins(0x25);
                            Load(protectedOp!.Operands[0]);
                            Ins(0xfe01);
                            Ins(0x3a, matches);
                            Ins(0x7a);
                            Ins(-1, matches);
                            Ins(0x26);
                            Ins(0x38, stopHandler);
                        }
                        Ins(-1, resume);
                    }
                }
            }
        }
    }

    sealed class Plan : IDisposable
    {
        readonly MemoryStream stream = new();
        readonly BinaryWriter writer;
        int next = 1;
        int sourceMethod;
        MlirSourceLocation? source;
        readonly Dictionary<int, MlirSourceLocation> lastSources = [];
        public readonly struct SourceScope(Plan plan, int previousMethod, MlirSourceLocation? previousSource) : IDisposable
        {
            public void Dispose() { plan.sourceMethod = previousMethod; plan.source = previousSource; }
        }
        public SourceScope Source(int method, MlirSourceLocation? location)
        {
            var scope = new SourceScope(this, sourceMethod, source);
            sourceMethod = method;
            source = location;
            return scope;
        }
        void Point(int method)
        {
            if (sourceMethod != method || source is not {} location || location.Line <= 0 || location.Line > 0xfeefed ||
                location.Column <= 0 || location.Column > 65533 || lastSources.GetValueOrDefault(method) == location) return;
            string file = MlirAssemblyEmitter.Text(location.FileHex);
            if (file.Length == 0 || file.Contains('\0')) return;
            writer.Write(15); writer.Write(method); Text(file); writer.Write(location.Line); writer.Write(location.Column);
            lastSources[method] = location;
        }
        public Plan(string name) { writer = new(stream, Encoding.UTF8, true); writer.Write(0x314c4954); Text(name); }
        void Text(string text) { byte[] bytes = Utf8.GetBytes(text); writer.Write(bytes.Length); writer.Write(bytes); }
        int Command(int code) { int id = next++; writer.Write(code); writer.Write(id); return id; }
        public int Ref(string assembly, string ns, string name, bool valueType = false) { int id = Command(valueType ? 16 : 1); Text(assembly); Text(ns); Text(name); return id; }
        public int Pointer(int type) { int id = Command(35); writer.Write(type); return id; }
        public int ByReference(int type) { int id = Command(17); writer.Write(type); return id; }
        readonly Dictionary<int, int> arrayTypes = [];
        readonly Dictionary<(int, int), int> rectangularTypes = [];
        public int RectangularArray(int element, int rank)
        {
            if (rectangularTypes.TryGetValue((element, rank), out int type)) return type;
            type = Command(34); writer.Write(element); writer.Write(rank);
            rectangularTypes.Add((element, rank), type);
            return type;
        }
        public int ArrayType(int element)
        {
            if (arrayTypes.TryGetValue(element, out int type)) return type;
            type = Command(22); writer.Write(element); arrayTypes.Add(element, type); return type;
        }
        public int GenericType(int generic, int argument)
        {
            int id = Command(21); writer.Write(generic); writer.Write(argument); return id;
        }
        public int GenericType(int generic, int[] arguments)
        {
            int id = Command(23);
            writer.Write(generic); writer.Write(arguments.Length);
            foreach (int argument in arguments) writer.Write(argument);
            return id;
        }
        public int ReserveType() => next++;
        public int DefineType(string name, int parent, int flags = 0x181) => DefineType(ReserveType(), name, parent, flags);
        public void Namespace(int type, string name) { writer.Write(25); writer.Write(type); Text(name); }
        public void NestedType(int type, int enclosing) { writer.Write(27); writer.Write(type); writer.Write(enclosing); }
        public void GenericParameter(int method, string name, int[]? bounds = null)
        {
            writer.Write(28); writer.Write(method); Text(name);
            writer.Write(bounds?.Length ?? 0);
            if (bounds != null) foreach (int id in bounds) writer.Write(id);
        }
        public void ParameterDirection(int method, int index, System.Reflection.ParameterAttributes direction)
        {
            writer.Write(18); writer.Write(method); writer.Write(index); writer.Write((int)direction);
        }
        public void CustomAttribute(int target, int constructor, int position, byte[] blob)
        {
            writer.Write(43);
            writer.Write(target);
            writer.Write(constructor);
            writer.Write(position);
            writer.Write(blob.Length);
            writer.Write(blob);
        }
        public void ByRefLikeMarker(int target)
        {
            int attribute = Ref("System.Runtime", "System.Runtime.CompilerServices", "IsByRefLikeAttribute");
            int constructor = Method(6, attribute, ".ctor", -1, [], flags: 1);
            CustomAttribute(target, constructor, -1, [1, 0, 0, 0]);
        }

        int readOnlyConstructor;
        public void ReadOnlyMarker(int target)
        {
            if (readOnlyConstructor == 0)
            {
                int attribute = Ref("System.Runtime", "System.Runtime.CompilerServices", "IsReadOnlyAttribute");
                readOnlyConstructor = Method(6, attribute, ".ctor", -1, [], flags: 1);
            }
            CustomAttribute(target, readOnlyConstructor, -1, [1, 0, 0, 0]);
        }

        int tupleConstructor;
        void TupleNames(int target, int index, string?[]? names)
        {
            if (names == null) return;
            if (tupleConstructor == 0)
            {
                int attribute = Ref("System.Runtime", "System.Runtime.CompilerServices", "TupleElementNamesAttribute");
                tupleConstructor = Method(6, attribute, ".ctor", -1, [-15], flags: 1);
            }
            System.Reflection.Metadata.BlobBuilder blob = new();
            blob.WriteUInt16(1);
            blob.WriteInt32(names.Length);
            foreach (string? name in names) blob.WriteSerializedString(name);
            blob.WriteUInt16(0);
            CustomAttribute(target, tupleConstructor, index, blob.ToArray());
        }
        public void ParameterName(int method, int index, string name) { writer.Write(26); writer.Write(method); writer.Write(index); Text(name); }
        public void ImplementInterface(int owner, int contract)
        {
            writer.Write(3); writer.Write(owner); writer.Write(contract);
        }
        public void ContractMethods(int owner, MlirMethodExport[] methods, bool isDelegate, Func<string, int> type,
            Action<int, MlirCustomAttribute[]?> writeAttributes)
        {
            if (isDelegate)
            {
                int constructor = Method(5, owner, ".ctor", -1, [-5, -9], flags: 0x1886);
                MethodImplementation(constructor, System.Reflection.MethodImplAttributes.Runtime);
                ParameterName(constructor, 1, "target");
                ParameterName(constructor, 2, "method");
            }
            System.Reflection.MethodAttributes flags = System.Reflection.MethodAttributes.Public |
                (isDelegate ? 0 : System.Reflection.MethodAttributes.Abstract) | System.Reflection.MethodAttributes.Virtual |
                System.Reflection.MethodAttributes.NewSlot | System.Reflection.MethodAttributes.HideBySig;
            foreach (MlirMethodExport method in methods)
            {
                int result = type(method.Result);
                int id = Method(5, owner, method.Method, result, method.Parameters.Select(p => type(p.Type)).ToArray(),
                    flags: (int)(method.Accessor || method.EventName != null ? flags | System.Reflection.MethodAttributes.SpecialName : flags));
                if (method.EventName != null) EventAccessor(owner, method, id, type(method.Parameters[0].Type));
                if (isDelegate) MethodImplementation(id, System.Reflection.MethodImplAttributes.Runtime);
                for (int i = 0; i < method.GenericParameters.Length; i++)
                    GenericParameter(id, method.GenericParameters[i],
                        method.Bounds![i].Select(bound => type(MlirClrType.StorageName(bound))).ToArray());
                ParameterMetadata(id, method);
                writeAttributes(id, method.CustomAttributes);
                if (method.Accessor) PropertyAccessor(owner, method, id, type);
            }
        }
        readonly Dictionary<(int Owner, string Event), int> eventAccessors = [];
        public void EventAccessor(int owner, MlirMethodExport method, int id, int handler)
        {
            (int, string) key = (owner, method.EventName!);
            if (!eventAccessors.Remove(key, out int first))
            {
                eventAccessors.Add(key, id);
                return;
            }
            bool add = method.Method.StartsWith("add_", StringComparison.Ordinal);
            writer.Write(41); writer.Write(owner); Text(method.EventName!); writer.Write(handler);
            writer.Write(add ? id : first); writer.Write(add ? first : id);
        }

        readonly Dictionary<(int Owner, string Name, string Keys), (int Type, int Getter, int Setter, string Signature, byte[]? Flags, string?[]? Labels)> properties = [];
        readonly Dictionary<int, MlirCustomAttribute[]> propertyAttributes = [];
        public void PropertyAccessor(int owner, MlirMethodExport method, int id, Func<string, int> type)
        {
            if (method.PropertyAttributes != null) propertyAttributes.Add(id, method.PropertyAttributes);
            bool setter = method.Result == "void";
            int count = method.Parameters.Length - (setter ? 1 : 0);
            string keys = string.Join("|", method.Parameters.Take(count).Select(p => p.Type));
            (int, string, string) key = (owner, method.Method[4..], keys);
            (int Type, int Getter, int Setter, string Signature, byte[]? Flags, string?[]? Labels) pair = properties.GetValueOrDefault(key);
            string?[]? labels = method.TupleNames?.GetValueOrDefault(setter ? count + 1 : 0);
            if ((pair.Getter != 0 || pair.Setter != 0) && !(pair.Labels ?? []).SequenceEqual(labels ?? []))
                throw Unsupported($"Mismatched tuple names for property {method.Method[4..]}");
            if (setter && pair.Getter != 0)
            {
                properties[key] = pair with { Setter = id };
                return;
            }
            string signature = setter ? method.Parameters[^1].Type : method.Result;
            byte[]? flags = setter ? method.Parameters[^1].Nullability : method.ReturnNullability;
            properties[key] = (type(signature), setter ? 0 : id, setter ? id : pair.Setter, signature, flags, labels);
        }

        public void FinishProperties(Action<int, MlirCustomAttribute[]?> writeAttributes)
        {
            foreach (((int owner, string name, string _), (int type, int getter, int setter, string signature, byte[]? flags, string?[]? labels)) in properties)
            {
                int property = Property(owner, name, type, getter, setter, signature, flags, labels);
                writeAttributes(property, propertyAttributes.GetValueOrDefault(getter) ?? propertyAttributes.GetValueOrDefault(setter));
            }
        }

        int Property(int owner, string name, int type, int getter, int setter, string signature, byte[]? flags, string?[]? labels)
        {
            int property = Command(38);
            writer.Write(owner); Text(name); writer.Write(type);
            writer.Write(getter); writer.Write(setter);
            ReferenceAnnotation(property, -1, signature, flags);
            TupleNames(property, -1, labels);
            return property;
        }

        public void TypeLayout(int type, ushort pack, uint size)
        {
            writer.Write(45); writer.Write(type); writer.Write(pack); writer.Write(size);
        }

        public int DeclaredField(int owner, string name, int type, MlirFieldExport declaration, int attributes)
        {
            int field = Field(owner, type, name, flags: attributes);
            if (declaration.Offset is int offset)
            {
                writer.Write(46); writer.Write(field); writer.Write(offset);
            }
            ReferenceAnnotation(field, -1, declaration.Type, declaration.Nullability);
            TupleNames(field, -1, declaration.TupleNames);
            return field;
        }

        void GeneratedProperty(int owner, string name, int type, int getter, int setter, MlirFieldExport declaration)
        {
            ReferenceAnnotation(getter, 0, declaration.Type, declaration.Nullability);
            if (setter != 0) ReferenceAnnotation(setter, 1, declaration.Type, declaration.Nullability);
            TupleNames(getter, 0, declaration.TupleNames);
            if (setter != 0) TupleNames(setter, 1, declaration.TupleNames);
            Property(owner, name, type, getter, setter, declaration.Type, declaration.Nullability, declaration.TupleNames);
        }
        // A per-class .cctor could finish while another export is still
        // initializing the module. Guard every external access with the shared initializer.
        public int StaticProperty(int owner, string name, int type, MlirFieldExport declaration, int initialize)
        {
            int field = DeclaredField(owner, MlirClrType.BackingField(name), type, declaration,
                declaration.Access == System.Reflection.FieldAttributes.Public ? 0x13 : 0x11);
            int accessor = 0x890 | (int)declaration.Access; // static hidebysig specialname
            int getter = Method(5, owner, "get_" + name, type, [], flags: accessor);
            Instruction(getter, 0x28, initialize);
            Instruction(getter, 0x7e, field);
            Instruction(getter, 0x2a);
            int setter = 0;
            if (!declaration.ReadOnly)
            {
                setter = Method(5, owner, "set_" + name, -1, [type], flags: accessor);
                ParameterName(setter, 1, "value");
                Instruction(setter, 0x28, initialize);
                Instruction(setter, 0xfe09, 0);
                Instruction(setter, 0x80, field);
                Instruction(setter, 0x2a);
            }
            GeneratedProperty(owner, name, type, getter, setter, declaration);
            return field;
        }
        public int AutoProperty(int owner, string name, int type, MlirFieldExport declaration)
        {
            int field = DeclaredField(owner, MlirClrType.BackingField(name), type, declaration, declaration.ReadOnly ? 0x21 : 1);
            const int accessor = 0x9e6; // Public, final, virtual, newslot, hidebysig, specialname
            int getter = Method(5, owner, "get_" + name, type, [], flags: accessor);
            Instruction(getter, 0xfe09, 0);
            Instruction(getter, 0x7b, field);
            Instruction(getter, 0x2a);
            if (declaration.ReadOnly)
            {
                GeneratedProperty(owner, name, type, getter, 0, declaration);
                return field;
            }
            int setter = Method(5, owner, "set_" + name, -1, [type], flags: accessor);
            ParameterName(setter, 1, "value");
            Instruction(setter, 0xfe09, 0);
            Instruction(setter, 0xfe09, 1);
            Instruction(setter, 0x7d, field);
            Instruction(setter, 0x2a);
            GeneratedProperty(owner, name, type, getter, setter, declaration);
            return field;
        }
        public void ValueType(int owner) { writer.Write(36); writer.Write(owner); }
        public void EnumFields(int owner, int underlying, IReadOnlyDictionary<string, object> members)
        {
            const System.Reflection.FieldAttributes visible = System.Reflection.FieldAttributes.Public;
            Field(owner, underlying, "value__", (int)(visible | System.Reflection.FieldAttributes.SpecialName |
                System.Reflection.FieldAttributes.RTSpecialName));
            foreach ((string name, object value) in members) LiteralField(owner, owner, name, value);
        }
        public void LiteralField(int owner, int type, string name, object value)
        {
            int field = Field(owner, type, name, (int)(System.Reflection.FieldAttributes.Public |
                System.Reflection.FieldAttributes.Static | System.Reflection.FieldAttributes.Literal |
                System.Reflection.FieldAttributes.HasDefault));
            writer.Write(37); writer.Write(field);
            Constant(value);
        }
        public void ParameterDefault(int method, int index, object value)
        {
            writer.Write(33); writer.Write(method); writer.Write(index);
            Constant(value);
        }
        void Constant(object value)
        {
            writer.Write((byte)System.Type.GetTypeCode(value.GetType()));
            switch (value)
            {
                case long i: writer.Write(i); break;
                case ulong i: writer.Write(i); break;
                case uint i: writer.Write(i); break;
                case int i: writer.Write(i); break;
                case short i: writer.Write(i); break;
                case ushort i: writer.Write(i); break;
                case char c: writer.Write((ushort)c); break;
                case byte i: writer.Write(i); break;
                case sbyte i: writer.Write(i); break;
                case float single: writer.Write(single); break;
                case double d: writer.Write(d); break;
                case bool b: writer.Write(b); break;
                case string s: Text(s); break;
                case DBNull: break;
                default: throw Unsupported("Unsupported CLR parameter default");
            }
        }
        public int DefineType(int id, string name, int parent, int flags)
        {
            writer.Write(2); writer.Write(id); writer.Write(flags); Text(name); writer.Write(parent);
            return id;
        }
        public int FieldReference(int owner, string name, int type, int requiredModifier)
        {
            int id = Command(30); writer.Write(owner); writer.Write(type); writer.Write(requiredModifier); Text(name); return id;
        }
        public int Field(int owner, int type, string name, int flags = 0x13)
        {
            int id = Command(4); writer.Write(owner); writer.Write(flags); writer.Write(type); Text(name); return id;
        }
        public int Method(int code, int owner, string name, int result, int[] args, int flags = 0x96, bool generic = false)
        {
            int id = Command(code); writer.Write(owner); writer.Write(code == 6 ? (flags & 1) | (generic ? 2 : 0) : flags); writer.Write(result);
            writer.Write(args.Length); foreach (int type in args) writer.Write(type); Text(name); return id;
        }
        public void ParamArray(int method)
        {
            writer.Write(40); writer.Write(method);
        }
        public void SetsRequiredMembers(int method)
        {
            writer.Write(39); writer.Write(method);
        }
        public void ExtensionMethod(int method)
        {
            writer.Write(32); writer.Write(method);
        }
        int nullableConstructor, nullableFlagsConstructor;
        void ReferenceAnnotation(int method, int position, string signature, byte[]? flags)
        {
            if (signature == "void") return;
            if (flags == null)
            {
                if (!MlirClrType.SupportsNullAnnotation(signature)) return;
                flags = [1];
            }
            if (flags.Length == 0) return;
            if (flags.Length == 1)
            {
                if (nullableConstructor == 0)
                    nullableConstructor = Method(6, AttributeType(), ".ctor", -1, [-20], flags: 1);
                CustomAttribute(method, nullableConstructor, position, [1, 0, flags[0], 0, 0]);
                return;
            }
            if (nullableFlagsConstructor == 0)
                nullableFlagsConstructor = Method(6, AttributeType(), ".ctor", -1, [-13], flags: 1);
            byte[] blob = new byte[8 + flags.Length];
            blob[0] = 1;
            System.Buffers.Binary.BinaryPrimitives.WriteInt32LittleEndian(blob.AsSpan(2), flags.Length);
            flags.CopyTo(blob, 6);
            CustomAttribute(method, nullableFlagsConstructor, position, blob);

            int AttributeType() => Ref("System.Runtime", "System.Runtime.CompilerServices", "NullableAttribute");
        }
        public void ParameterMetadata(int method, MlirMethodExport signature)
        {
            if (signature.TupleNames != null)
                foreach ((int position, string?[] labels) in signature.TupleNames)
                    TupleNames(method, position, labels);
            ReferenceAnnotation(method, 0, signature.Result, signature.ReturnNullability);
            if (signature.ReadOnlyReturn)
            {
                RequiredReturnModifier(method, Ref("System.Runtime", "System.Runtime.InteropServices", "InAttribute"));
                ParameterDirection(method, 0, System.Reflection.ParameterAttributes.None);
            }
            RequiredParameterModifiers(method, signature.Parameters);
            for (int i = 0; i < signature.Parameters.Length; i++)
            {
                MlirExportParameter parameter = signature.Parameters[i];
                ReferenceAnnotation(method, i + 1, parameter.Type, parameter.Nullability);
                if (parameter.Direction != System.Reflection.ParameterAttributes.None)
                    ParameterDirection(method, i + 1, parameter.Direction);
                ParameterName(method, i + 1, parameter.Name);
                if (parameter.Default is object value) ParameterDefault(method, i + 1, value);
            }
        }
        public void RequiredParameterModifiers(int method, MlirExportParameter[] parameters)
        {
            for (int i = 0; i < parameters.Length; i++)
            {
                if (parameters[i].RequiredInAssembly is not string assembly) continue;
                int modifier = Ref(assembly, "System.Runtime.InteropServices", "InAttribute");
                writer.Write(44); writer.Write(method); writer.Write(i); writer.Write(modifier);
            }
        }
        public void RequiredReturnModifier(int method, int modifier)
        {
            writer.Write(31); writer.Write(method); writer.Write(modifier);
        }
        public int SpecializeMethod(int method, int[] types)
        {
            int id = Command(29);
            writer.Write(method);
            writer.Write(types.Length);
            foreach (int type in types) writer.Write(type);
            return id;
        }
        public int SpecializeMethod(int method, int type)
        {
            int id = Command(12);
            writer.Write(method);
            writer.Write(type);
            return id;
        }
        public void Local(int method, int type) { writer.Write(7); writer.Write(method); writer.Write(type); }
        public void Inline(int method)
            => MethodImplementation(method, System.Reflection.MethodImplAttributes.AggressiveInlining);
        public void MethodImplementation(int method, System.Reflection.MethodImplAttributes attributes)
        {
            writer.Write(19); writer.Write(method);
            writer.Write((int)attributes);
        }
        public void Instruction(int method, int code, int operand = 0) { if (code >= 0) Point(method); writer.Write(8); writer.Write(method); writer.Write(code); writer.Write(operand); }
        public void Number(int method, double value) { Point(method); writer.Write(9); writer.Write(method); writer.Write(value); }
        public void Integer(int method, long value) { Point(method); writer.Write(20); writer.Write(method); writer.Write(value); }
        public void Catch(int method, int start, int end, int handler, int handlerEnd, int type)
        {
            writer.Write(13); writer.Write(method); writer.Write(start); writer.Write(end);
            writer.Write(handler); writer.Write(handlerEnd); writer.Write(type);
        }
        public void Finally(int method, int start, int end, int handler, int handlerEnd)
        {
            writer.Write(24); writer.Write(method); writer.Write(start); writer.Write(end);
            writer.Write(handler); writer.Write(handlerEnd);
        }
        public void StringBytes(int method, byte[] bytes)
        {
            Point(method);
            writer.Write(10); writer.Write(method); writer.Write(bytes.Length); writer.Write(bytes);
        }
        public byte[] Build(int entry, bool debug, Version? assemblyVersion, string? keyFile)
        {
            writer.Write(11); writer.Write(entry); writer.Flush(); stream.Position = 0;
            try { return new AssemblyPlan(new BinaryReader(stream, Encoding.UTF8, true)).Build(debug, assemblyVersion, keyFile); }
            catch (DecoderFallbackException error) { throw new InvalidDataException("Invalid WTF-8 string literal in MLIR.", error); }
        }
        public void Dispose() { writer.Dispose(); stream.Dispose(); }
    }
}
