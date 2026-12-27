using System.Text.Json;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial record DotnetReference
{
    const int StructSizeLimit = 1 << 20;

    internal static MlirClrType BindTypeAttributes(Compiler source, int index, string[] tags,
        Dictionary<(int Owner, bool Static, string Name), string[]> fieldTags,
        Dictionary<(int Owner, int Method, int Position), string[]> interfaceTags)
    {
        MlirClrType type = source.DotnetClasses[index];
        AttributeTargets target = type.IsInterface ? AttributeTargets.Interface :
            type.IsStruct ? AttributeTargets.Struct : AttributeTargets.Class;
        if (TakeLayoutAttribute(ref tags, "StructLayoutAttribute") is JsonElement layout)
        {
            if (!type.IsStruct) throw new CompilationException("StructLayoutAttribute requires a CLR struct");
            type = ApplyLayout(type, layout);
        }
        if (type.IsInterface && (interfaceTags.Count != 0 || fieldTags.Count != 0))
        {
            for (int i = 0; i < type.ContractMethods.Length; i++)
            {
                MlirMethodExport method = type.ContractMethods[i];
                if (method.Accessor && !method.Indexer && method.Method.StartsWith("get_", StringComparison.Ordinal) &&
                    fieldTags.TryGetValue((index, false, method.Method[4..]), out string[] propertyTags))
                    method = method with { PropertyAttributes = BindAttributes(source, propertyTags, AttributeTargets.Property) };
                List<MlirCustomAttribute> bound = [];
                for (int slot = -1; slot <= method.Parameters.Length; slot++)
                {
                    if (!interfaceTags.TryGetValue((index, i, slot), out string[] slotTags)) continue;
                    AttributeTargets location = slot switch
                    {
                        -1 => AttributeTargets.Method,
                        0 => AttributeTargets.ReturnValue,
                        _ => AttributeTargets.Parameter
                    };
                    foreach (MlirCustomAttribute attribute in BindAttributes(source, slotTags, location))
                        bound.Add(attribute with { Position = slot });
                }
                type.ContractMethods[i] = bound.Count == 0 ? method : method with { CustomAttributes = bound.ToArray() };
            }
        }
        IReadOnlyDictionary<string, MlirFieldExport> fields = BindFields(type.DeclaredFields, false);
        if (type.ExplicitLayout && !type.IsUnmanaged && fields != null)
            CheckReferenceLayout(type.Name, fields, source.DotnetClasses);
        MlirCustomAttribute[] attributes = BindAttributes(source, tags, target);
        if (attributes != null)
        {
            // Serializable is represented by a TypeDef flag, not a CustomAttribute row.
            foreach (MlirCustomAttribute attribute in attributes)
            {
                MlirClrType marker = source.DotnetClasses[attribute.Type - 1];
                if (marker.Namespace != "System" || marker.Name != "SerializableAttribute" || !FrameworkAssembly(marker.Assembly)) continue;
                type = type with { Serializable = true };
                attributes = attributes.Where(item => item != attribute).ToArray();
            }
        }
        return type with
        {
            CustomAttributes = attributes,
            DeclaredFields = fields,
            StaticFields = BindFields(type.StaticFields, true)
        };

        IReadOnlyDictionary<string, MlirFieldExport> BindFields(IReadOnlyDictionary<string, MlirFieldExport> fields, bool shared)
        {
            if (fields == null || !type.ExplicitLayout && fieldTags.Count == 0) return fields;
            Dictionary<string, MlirFieldExport> bound = new();
            foreach ((string name, MlirFieldExport field) in fields)
            {
                string[] annotations = fieldTags.GetValueOrDefault((index, shared, name)) ?? [];
                int? offset = null;
                if (TakeLayoutAttribute(ref annotations, "FieldOffsetAttribute") is JsonElement args)
                {
                    if (shared || !type.ExplicitLayout)
                        throw new CompilationException("FieldOffsetAttribute requires an instance field in an explicit layout");
                    if (args.GetArrayLength() != 1 || args[0].ValueKind != JsonValueKind.Number ||
                        !args[0].TryGetInt32(out int value) || value is < 0 or >= StructSizeLimit)
                        throw new CompilationException($"Invalid CLR field offset for {type.Name}.{name}");
                    offset = value;
                }
                else if (!shared && type.ExplicitLayout)
                    throw new CompilationException($"Missing FieldOffsetAttribute for {type.Name}.{name}");
                bound.Add(name, field with
                {
                    Offset = offset,
                    CustomAttributes = BindAttributes(source, annotations, AttributeTargets.Field)
                });
            }
            return bound;
        }
    }

    static void CheckReferenceLayout(string owner, IReadOnlyDictionary<string, MlirFieldExport> fields, MlirClrType[] types)
    {
        // The assembly can run on 64-bit targets even when compiled on a
        // 32-bit host. Reserve a full pointer slot for every reference.
        const int pointerSize = 8;
        int end = 0, referenceEnd = 0;
        foreach ((string name, MlirFieldExport field) in fields.OrderBy(pair => pair.Value.Offset))
        {
            int start = field.Offset.Value;
            string signature = field.Type;
            if (MlirClrType.EnumIndex(signature, out int id)) signature = types[id - 1].EnumUnderlying;
            int nested = MlirClrType.StructIndex(signature);
            bool reference = MlirClrType.SupportsNullAnnotation(signature) || nested > 0 && !types[nested - 1].IsUnmanaged;
            if (reference && start % pointerSize != 0)
                throw new CompilationException($"Unaligned managed field {owner}.{name}");
            if (start < referenceEnd || reference && start < end)
                throw new CompilationException($"Field {owner}.{name} overlaps a managed field");

            // We do not know a nested struct's extent. Do not put a reference
            // after it or allow any following field if it could contain one.
            int width = signature switch
            {
                "byte" or "sbyte" or "i1" => 1,
                "short" or "ushort" or "char" => 2,
                "i32" or "uint" or "float" => 4,
                "i64" or "ui64" or "f64" or "nint" or "nuint" => 8,
                _ when nested > 0 => StructSizeLimit,
                _ when reference || MlirClrType.PointerElement(signature) != null => pointerSize,
                _ => throw new CompilationException($"Unknown field size for {owner}.{name}")
            };
            end = Math.Max(end, start + width);
            if (reference) referenceEnd = end;
        }
    }

    // The CLR stores these two attributes in ClassLayout and FieldLayout tables.
    static JsonElement? TakeLayoutAttribute(ref string[] tags, string attribute)
    {
        string name = "System.Runtime.InteropServices." + attribute;
        int found = -1;
        for (int i = 0; i < tags.Length; i++)
        {
            if (AttributeName(tags[i]) != name) continue;
            if (found >= 0) throw new CompilationException($"Duplicate attribute {name}");
            found = i;
        }
        if (found < 0) return null;
        string annotation = tags[found];
        tags = [.. tags[..found], .. tags[(found + 1)..]];
        return AttributeArguments(annotation);
    }

    static MlirClrType ApplyLayout(MlirClrType type, JsonElement args)
    {
        if (args.GetArrayLength() is < 1 or > 2 || args.GetArrayLength() == 2 && args[1].ValueKind != JsonValueKind.Object)
            throw new CompilationException("Expected a CLR layout kind and optional Pack and Size");
        bool explicitLayout = args[0].ToString() switch
        {
            "Explicit" or "2" => true,
            "Sequential" or "0" => false,
            _ => throw new CompilationException("Expected Sequential or Explicit CLR struct layout")
        };
        if (explicitLayout && type.Arity != 0)
            throw new CompilationException("Generic CLR structs cannot use explicit layout");
        if (explicitLayout && type.IsByRefLike)
            throw new CompilationException("Explicit layout is unsupported on ref structs");
        ushort pack = 0;
        uint size = 0;
        if (args.GetArrayLength() == 2)
        {
            HashSet<string> seen = [];
            foreach (JsonProperty item in args[1].EnumerateObject())
            {
                if (!seen.Add(item.Name) || item.Value.ValueKind != JsonValueKind.Number ||
                    !item.Value.TryGetUInt32(out uint value))
                    throw new CompilationException($"Invalid CLR layout option {item.Name}");
                if (item.Name == "Pack" && value <= 128 && (value == 0 || (value & (value - 1)) == 0))
                    pack = (ushort)value;
                else if (item.Name == "Size" && value < StructSizeLimit)
                    size = value;
                else throw new CompilationException($"Invalid CLR layout option {item.Name}");
            }
        }
        return type with { ExplicitLayout = explicitLayout, PackingSize = pack, Size = size };
    }
}
