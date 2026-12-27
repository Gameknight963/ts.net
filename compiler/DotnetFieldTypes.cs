using System.Collections.Immutable;
using System.Reflection;
using System.Reflection.Metadata;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial record DotnetReference
{
    // A generic struct may store only some of its type parameters. For example
    // a field of type Pair<T, int> requires T only if Pair stores its first slot.
    sealed record LayoutField(MlirClrType Type = null, int? Slot = null, ImmutableArray<LayoutField> Arguments = default)
    {
        public static readonly LayoutField Scalar = new();
    }

    sealed class FieldTypes(string assembly) : ISignatureTypeProvider<LayoutField, int>
    {
        LayoutField Named(MetadataReader reader, EntityHandle handle, byte kind) =>
            kind == (byte)SignatureTypeKind.ValueType && TypeIdentity(reader, assembly, handle) is MlirClrType type ? new(type) : null;

        public LayoutField GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte kind) => Named(reader, handle, kind);
        public LayoutField GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte kind) => Named(reader, handle, kind);
        public LayoutField GetTypeFromSpecification(MetadataReader reader, int context, TypeSpecificationHandle handle, byte kind) => null;
        public LayoutField GetGenericInstantiation(LayoutField type, ImmutableArray<LayoutField> arguments) =>
            type?.Type != null && type.Type.Arity == arguments.Length ? type with { Arguments = arguments } : null;
        public LayoutField GetGenericTypeParameter(int arity, int index) => index >= 0 && index < arity ? new(Slot: index) : null;
        public LayoutField GetPrimitiveType(PrimitiveTypeCode code) => code is
            PrimitiveTypeCode.Boolean or PrimitiveTypeCode.Char or PrimitiveTypeCode.Byte or PrimitiveTypeCode.SByte or
            PrimitiveTypeCode.Int16 or PrimitiveTypeCode.UInt16 or PrimitiveTypeCode.Int32 or PrimitiveTypeCode.UInt32 or
            PrimitiveTypeCode.Int64 or PrimitiveTypeCode.UInt64 or PrimitiveTypeCode.IntPtr or PrimitiveTypeCode.UIntPtr or
            PrimitiveTypeCode.Single or PrimitiveTypeCode.Double ? LayoutField.Scalar : null;
        public LayoutField GetPointerType(LayoutField element) => LayoutField.Scalar;
        public LayoutField GetModifiedType(LayoutField modifier, LayoutField type, bool required) => type;
        public LayoutField GetGenericMethodParameter(int context, int index) => null;
        public LayoutField GetArrayType(LayoutField element, ArrayShape shape) => null;
        public LayoutField GetSZArrayType(LayoutField element) => null;
        public LayoutField GetByReferenceType(LayoutField element) => null;
        public LayoutField GetPinnedType(LayoutField element) => null;
        public LayoutField GetFunctionPointerType(System.Reflection.Metadata.MethodSignature<LayoutField> signature) => null;
    }

    static List<LayoutField> FieldDependencies(MetadataReader reader, string identity, TypeDefinition type)
    {
        FieldTypes provider = new(identity);
        List<LayoutField> fields = [];
        foreach (FieldDefinitionHandle handle in type.GetFields())
        {
            FieldDefinition field = reader.GetFieldDefinition(handle);
            if ((field.Attributes & FieldAttributes.Static) != 0) continue;
            LayoutField layout = field.DecodeSignature(provider, type.GetGenericParameters().Count);
            if (layout == null) return null;
            if (layout != LayoutField.Scalar) fields.Add(layout);
        }
        return fields;
    }

    static void CheckUnmanagedFields(Dictionary<MlirClrType, List<LayoutField>> dependencies,
        Dictionary<MlirClrType, int> ids, MlirClrType[] types, DotnetForwarders forwarders)
    {
        // A missing entry means the layout is still unknown. An empty array
        // means no type argument has to be checked. Cycles stay unknown.
        Dictionary<MlirClrType, int[]> known = [];
        foreach ((MlirClrType key, int id) in ids)
            if (types[id - 1].IsEnum) known.Add(key, []);
        bool changed;
        do
        {
            changed = false;
            foreach ((MlirClrType key, List<LayoutField> fields) in dependencies)
            {
                if (known.ContainsKey(key)) continue;
                HashSet<int> required = [];
                if (!fields.All(field => Check(field, required))) continue;
                int[] slots = required.Order().ToArray();
                known.Add(key, slots);
                int index = ids[key] - 1;
                types[index] = types[index] with { IsUnmanaged = slots.Length == 0, UnmanagedSlots = slots };
                changed = true;
            }
        } while (changed);

        bool Check(LayoutField field, HashSet<int> required)
        {
            if (field == null) return false;
            if (field.Slot is int index)
            {
                required.Add(index);
                return true;
            }
            if (field.Type == null) return field == LayoutField.Scalar;
            if (!known.TryGetValue(forwarders.Resolve(field.Type), out int[] slots)) return false;
            foreach (int slot in slots)
                if (field.Arguments.IsDefault || slot >= field.Arguments.Length || !Check(field.Arguments[slot], required)) return false;
            return true;
        }
    }
}
