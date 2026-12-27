using System.Reflection;
using System.Reflection.Metadata;
using System.Text.Json;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial record DotnetReference
{
    static (AttributeTargets Targets, bool Multiple)? AttributeUsage(MetadataReader reader, string assembly,
        CustomAttributeHandleCollection attributes)
    {
        foreach (CustomAttributeHandle attribute in attributes)
        {
            EntityHandle marker = AttributeType(reader, attribute);
            if (marker.IsNil || !FrameworkAssembly(MarkerAssembly(reader, assembly, marker, "System", "AttributeUsageAttribute"))) continue;
            BlobReader data = reader.GetBlobReader(reader.GetCustomAttribute(attribute).Value);
            if (data.ReadUInt16() != 1) throw new BadImageFormatException("Invalid AttributeUsage");
            AttributeTargets targets = (AttributeTargets)data.ReadInt32();
            int count = data.ReadUInt16();
            bool multiple = false;
            for (int i = 0; i < count; i++)
            {
                if (data.ReadByte() != 0x54 || data.ReadByte() != 0x02)
                    throw new BadImageFormatException("Invalid AttributeUsage property");
                string name = data.ReadSerializedString();
                bool value = data.ReadBoolean();
                if (name == "AllowMultiple") multiple = value;
            }
            return (targets, multiple);
        }
        return null;
    }

    static string AttributeName(string annotation)
    {
        int open = annotation.IndexOf('(');
        string name = open < 0 ? annotation : annotation[..open].Trim();
        if (name.Length == 0 || open >= 0 && !annotation.EndsWith(')'))
            throw new CompilationException($"Invalid @dotnetAttribute {annotation}");
        int separator = name.IndexOf('#');
        return separator < 0 ? name : name[..separator];
    }

    static JsonElement AttributeArguments(string annotation)
    {
        int open = annotation.IndexOf('(');
        string values = open < 0 ? "" : annotation[(open + 1)..^1];
        try
        {
            using JsonDocument arguments = JsonDocument.Parse("[" + values + "]");
            return arguments.RootElement.Clone();
        }
        catch (JsonException)
        {
            throw new CompilationException($"Invalid constant arguments for {AttributeName(annotation)}");
        }
    }

    internal static MlirCustomAttribute[] BindAttributes(Compiler source, string[] annotations, AttributeTargets target,
        List<string> propertyTags = null)
    {
        if (annotations.Length == 0) return null;
        List<MlirCustomAttribute> bound = [];
        foreach (string annotation in annotations)
        {
            string name = AttributeName(annotation);
            int id = 0;
            for (int i = 0; i < source.DotnetClasses.Length; i++)
            {
                MlirClrType type = source.DotnetClasses[i];
                if (type.Definition != 0 || Qualify(type.ImportNamespace, type.Name) != name) continue;
                if (id != 0) throw new CompilationException($"Ambiguous attribute type {name}");
                id = i + 1;
            }
            if (id == 0) throw new CompilationException($"Unknown attribute type {name}");
            MlirClrType attribute = source.DotnetClasses[id - 1];
            MlirClrType[] bases = MlirClrType.Hierarchy(source.DotnetClasses, id, false)
                .Select(index => source.DotnetClasses[index - 1]).ToArray();
            if (attribute.IsAbstract || !bases.Any(type => type.IsAttributeRoot))
                throw new CompilationException($"{name} must be a concrete System.Attribute subclass");
            if (FrameworkAssembly(attribute.Assembly) &&
                (attribute.Namespace == "System.Runtime.InteropServices" ||
                 attribute.Name is "IsByRefLikeAttribute" or "IsReadOnlyAttribute" or "MethodImplAttribute" or "SpecialNameAttribute"))
                throw new CompilationException($"{name} requires dedicated CLR metadata");
            (AttributeTargets targets, bool multiple) = bases.Select(type => type.AttributeUsage)
                .FirstOrDefault(usage => usage != null) ?? (AttributeTargets.All, false);
            if (propertyTags != null && (targets & AttributeTargets.Property) != 0)
            {
                propertyTags.Add(annotation);
                continue;
            }
            if ((targets & target) == 0) throw new CompilationException($"{name} cannot be applied to {target}");
            if (!multiple && bound.Any(item => item.Type == id))
                throw new CompilationException($"Duplicate attribute {name}");

            DotnetReference selected = null;
            if (annotation.Length > name.Length && annotation[name.Length] == '#')
            {
                int open = annotation.IndexOf('(');
                if (open <= name.Length + 1 || !int.TryParse(annotation.AsSpan(name.Length + 1, open - name.Length - 1), out int method) ||
                    method <= 0 || method > source.DotnetReferences.Length)
                    throw new CompilationException($"Invalid constructor for {name}");
                selected = source.DotnetReferences[method - 1];
            }
            bound.Add(BindAttribute(source, id, name, AttributeArguments(annotation).EnumerateArray().ToArray(), selected));
        }
        return bound.ToArray();
    }

    static MlirCustomAttribute BindAttribute(Compiler source, int id, string name, JsonElement[] arguments, DotnetReference selected)
    {
        string owner = source.DotnetClasses[id - 1].OwnerName(id);
        JsonProperty[] named = [];
        if (arguments is [.., { ValueKind: JsonValueKind.Object } last] &&
            !last.TryGetProperty("$type", out _) && !last.TryGetProperty("$enum", out _) &&
            (selected == null || selected.RestElement != null || arguments.Length == selected.Method.Parameters.Length + 1))
        {
            named = last.EnumerateObject().ToArray();
            arguments = arguments[..^1];
        }
        if (selected?.RestElement != null)
        {
            int fixedCount = selected.Method.Parameters.Length - 1;
            if (arguments.Length < fixedCount) throw new CompilationException($"Missing constructor arguments for {name}");
            arguments = [.. arguments[..fixedCount], JsonSerializer.SerializeToElement(arguments[fixedCount..])];
        }
        if (named.Length > ushort.MaxValue) throw new CompilationException($"Too many named arguments on {name}");

        List<(string[] Parameters, BlobBuilder Blob, int[] Ranks)> matches = [];
        foreach (DotnetReference member in source.DotnetReferences)
        {
            if (selected != null && !ReferenceEquals(member, selected)) continue;
            if (member.ClassType != owner || member.Member != ClrMember.Constructor || !member.DeclaredHere ||
                member.Method.Access != MethodAttributes.Public || member.Method.Parameters.Length != arguments.Length) continue;
            string[] parameters = member.Method.Parameters.Select(p => p.Type).ToArray();
            BlobBuilder candidate = new();
            candidate.WriteUInt16(1);
            int[] ranks = new int[arguments.Length];
            int i = 0;
            for (; i < arguments.Length; i++)
            {
                ranks[i] = WriteConstant(source, candidate, parameters[i], arguments[i]);
                if (ranks[i] < 0) break;
            }
            if (i == arguments.Length) matches.Add((parameters, candidate, ranks));
        }
        // An exact literal match wins over conversions. Do not trade a better
        // conversion on one parameter for a worse one on another.
        if (matches.Count == 0) throw new CompilationException($"Expected a matching public constructor for {name}");
        int best = matches.FindIndex(candidate => matches.All(other =>
            ReferenceEquals(candidate.Ranks, other.Ranks) || Better(candidate.Ranks, other.Ranks)));
        if (best < 0) throw new CompilationException($"Ambiguous attribute constructor for {name}");
        (string[] signature, BlobBuilder blob, int[] _) = matches[best];
        blob.WriteUInt16((ushort)named.Length);
        HashSet<string> assigned = new(StringComparer.Ordinal);
        foreach (JsonProperty argument in named)
        {
            if (!assigned.Add(argument.Name)) throw new CompilationException($"Duplicate attribute argument {name}.{argument.Name}");
            (string type, bool field) = AttributeMember(source, id, argument.Name);
            blob.WriteByte(field ? (byte)0x53 : (byte)0x54);
            WriteAttributeType(source, blob, type);
            blob.WriteSerializedString(argument.Name);
            if (WriteConstant(source, blob, type, argument.Value) < 0)
                throw new CompilationException($"Invalid value for attribute member {name}.{argument.Name}");
        }
        return new(id, signature, blob.ToArray());

        static bool Better(int[] left, int[] right)
        {
            bool better = false;
            for (int i = 0; i < left.Length; i++)
            {
                if (left[i] > right[i]) return false;
                if (left[i] < right[i]) better = true;
            }
            return better;
        }
    }

    static string AttributeInput(string type, MlirClrType[] types) =>
        MlirClrType.IsArray(type) && MlirClrType.RectangularRank(type) == 0
            ? "readonly (" + AttributeInput(MlirClrType.ArrayElementSignature(type[9..^1]), types) + ")[] | null"
            : TypeName(type, types) + (MlirClrType.SupportsNullAnnotation(type) ? " | null" : "");

    static string AttributeOptions(int id, MlirClrType[] types, ILookup<string, DotnetReference> members)
    {
        HashSet<string> seen = [];
        List<string> options = [];
        foreach (int index in MlirClrType.Hierarchy(types, id, false))
        {
            MlirClrType type = types[index - 1];
            foreach (IGrouping<string, DotnetReference> group in members[Qualify(type.ImportNamespace, type.Name)]
                .Where(m => m.DeclaredHere && m.Member is ClrMember.Getter or ClrMember.Setter or ClrMember.FieldGet or ClrMember.FieldSet)
                .GroupBy(m => m.Member is ClrMember.Getter or ClrMember.Setter ? m.Method.Method[4..] : m.Method.Method))
            {
                if (!seen.Add(group.Key) || WritableAttributeMember(group) is not DotnetReference setter) continue;
                string signature = setter.Method.Parameters[0].Type;
                if (AttributeCode(types, signature) != 0)
                    options.Add(group.Key + "?: " + AttributeInput(signature, types));
            }
        }
        return options.Count == 0 ? "" : "{ " + string.Join("; ", options) + " }";
    }

    static DotnetReference WritableAttributeMember(IEnumerable<DotnetReference> members)
    {
        DotnetReference setter = members.FirstOrDefault(m => !m.StaticAccessor && m.Method.Access == MethodAttributes.Public &&
            m.Member is ClrMember.Setter or ClrMember.FieldSet && m.Method.Parameters.Length == 1);
        return setter != null && members.Any(m => !m.StaticAccessor && m.Method.Access == MethodAttributes.Public &&
            m.Member is ClrMember.Getter or ClrMember.FieldGet && m.Method.Result == setter.Method.Parameters[0].Type) ? setter : null;
    }

    static (string Type, bool Field) AttributeMember(Compiler source, int id, string name)
    {
        foreach (int index in MlirClrType.Hierarchy(source.DotnetClasses, id, false))
        {
            MlirClrType type = source.DotnetClasses[index - 1];
            if (type.StaticFields?.ContainsKey(name) == true) break;
            if (type.DeclaredFields?.TryGetValue(name, out MlirFieldExport field) == true)
            {
                if (field.ReadOnly || field.Access != FieldAttributes.Public) break;
                return (field.Type, type.ImplementedProperties?.Contains(name) != true);
            }
            string owner = type.OwnerName(index);
            DotnetReference[] members = source.DotnetReferences.Where(m => m.ClassType == owner && m.DeclaredHere &&
                (m.Member is ClrMember.Setter or ClrMember.Getter && m.Method.Method[4..] == name ||
                 m.Member is ClrMember.FieldSet or ClrMember.FieldGet && m.Method.Method == name)).ToArray();
            if (members.Length == 0) continue;
            if (WritableAttributeMember(members) is not DotnetReference setter) break;
            return (setter.Method.Parameters[0].Type, setter.Member == ClrMember.FieldSet);
        }
        throw new CompilationException($"Expected a writable public attribute field or property named '{name}'");
    }

    static string AttributeTypeName(MlirClrType type) =>
        Qualify(type.Namespace, type.Name) + (type.IsExportedType ? "" : ", " + type.Assembly);

    // System.Type constants are serialized CLR names. Assembly names belong
    // after any array suffix and inside the brackets for generic arguments.
    static string AttributeTypeToken(Compiler source, string signature, string suffix = "")
    {
        if (MlirClrType.IsArray(signature))
        {
            int rank = Math.Max(1, MlirClrType.RectangularRank(signature));
            return AttributeTypeToken(source, MlirClrType.ArrayElementSignature(signature[(7 + 2 * rank)..^1]),
                "[" + new string(',', rank - 1) + "]" + suffix);
        }
        int index = MlirClrType.EnumIndex(signature, out int enumeration) ? enumeration :
            Math.Max(MlirClrType.ImportIndex(signature), MlirClrType.StructIndex(signature));
        if (index > 0)
        {
            MlirClrType type = source.DotnetClasses[index - 1];
            string name = Qualify(type.Namespace, type.Name);
            if (type.TypeArguments != null)
                name += "[" + string.Join(",", type.TypeArguments.Select(arg => "[" + AttributeTypeToken(source, arg) + "]")) + "]";
            return name + suffix + (type.IsExportedType ? "" : ", " + type.Assembly);
        }
        return "System." + (signature switch
        {
            "i32" => "Int32", "f64" => "Double", "i1" => "Boolean", "!tsnet.string" => "String", "void" => "Void",
            "byte" => "Byte", "sbyte" => "SByte", "short" => "Int16", "ushort" => "UInt16", "char" => "Char",
            "float" => "Single", "uint" => "UInt32", "i64" => "Int64", "ui64" => "UInt64",
            "nint" => "IntPtr", "nuint" => "UIntPtr",
            _ => throw new CompilationException("Attribute typeOf requires a closed CLR type")
        }) + suffix;
    }

    static SerializationTypeCode AttributeCode(MlirClrType[] types, string type)
    {
        if (MlirClrType.EnumIndex(type, out _)) return SerializationTypeCode.Enum;
        int index = MlirClrType.ImportIndex(type);
        if (index > 0)
        {
            MlirClrType reference = types[index - 1];
            if (reference.IsSystemObject) return SerializationTypeCode.TaggedObject;
            if (reference.Namespace == "System" && reference.Name == "Type" && FrameworkAssembly(reference.Assembly))
                return SerializationTypeCode.Type;
        }
        if (MlirClrType.IsArray(type) && MlirClrType.RectangularRank(type) == 0 && !MlirClrType.IsArray(type[9..^1]))
            return SerializationTypeCode.SZArray;
        return type switch
        {
            "i1" => SerializationTypeCode.Boolean, "char" => SerializationTypeCode.Char,
            "byte" => SerializationTypeCode.Byte, "sbyte" => SerializationTypeCode.SByte,
            "short" => SerializationTypeCode.Int16, "ushort" => SerializationTypeCode.UInt16,
            "i32" => SerializationTypeCode.Int32, "uint" => SerializationTypeCode.UInt32,
            "i64" => SerializationTypeCode.Int64, "ui64" => SerializationTypeCode.UInt64,
            "float" => SerializationTypeCode.Single, "f64" => SerializationTypeCode.Double,
            "!tsnet.string" => SerializationTypeCode.String, _ => 0
        };
    }

    static void WriteAttributeType(Compiler source, BlobBuilder blob, string type)
    {
        SerializationTypeCode code = AttributeCode(source.DotnetClasses, type);
        if (code == 0) throw new CompilationException("Unsupported CLR attribute member type");
        blob.WriteByte((byte)code);
        if (code == SerializationTypeCode.SZArray)
            WriteAttributeType(source, blob, MlirClrType.ArrayElementSignature(type[9..^1]));
        if (MlirClrType.EnumIndex(type, out int index))
            blob.WriteSerializedString(AttributeTypeName(source.DotnetClasses[index - 1]));
    }

    static void WriteEnumConstant(BlobBuilder blob, MlirClrType enumeration, object literal)
    {
        // The importer widens sub-32-bit enum constants to Int32.
        if (enumeration.EnumUnderlying is "byte" or "sbyte")
            blob.WriteByte(unchecked((byte)(int)literal));
        else if (enumeration.EnumUnderlying is "ushort" or "short")
            blob.WriteUInt16(unchecked((ushort)(int)literal));
        else blob.WriteConstant(literal);
    }

    // Negative means inapplicable. Prefer the default literal type, then
    // conversions to the declared scalar type, then boxing.
    static int WriteConstant(Compiler source, BlobBuilder blob, string type, JsonElement value)
    {
        SerializationTypeCode code = AttributeCode(source.DotnetClasses, type);
        if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$enum", out JsonElement tokenId))
        {
            if (tokenId.ValueKind != JsonValueKind.Number || !tokenId.TryGetInt32(out int method) ||
                method <= 0 || method > source.DotnetReferences.Length || value.EnumerateObject().Count() != 1) return -1;
            DotnetReference member = source.DotnetReferences[method - 1];
            if (member.Literal == null || !MlirClrType.EnumIndex(member.Method.Result, out int owner)) return -1;
            if (code == SerializationTypeCode.TaggedObject) WriteAttributeType(source, blob, member.Method.Result);
            else if (type != member.Method.Result) return -1;
            WriteEnumConstant(blob, source.DotnetClasses[owner - 1], member.Literal);
            return code == SerializationTypeCode.TaggedObject ? 2 : 0;
        }
        if (code == SerializationTypeCode.TaggedObject)
        {
            string boxed = value.ValueKind switch
            {
                JsonValueKind.String or JsonValueKind.Null => "!tsnet.string",
                JsonValueKind.True or JsonValueKind.False => "i1",
                JsonValueKind.Number => NumberType(value),
                _ => null
            };
            if (value.ValueKind == JsonValueKind.Object && value.TryGetProperty("$type", out _))
            {
                blob.WriteByte((byte)SerializationTypeCode.Type);
                code = SerializationTypeCode.Type;
            }
            else
            {
                if (boxed == null) return -1;
                WriteAttributeType(source, blob, boxed);
                return WriteConstant(source, blob, boxed, value) < 0 ? -1 : 2;
            }
        }
        if (code == SerializationTypeCode.SZArray)
        {
            string element = MlirClrType.ArrayElementSignature(type[9..^1]);
            if (AttributeCode(source.DotnetClasses, element) == 0) return -1;
            if (value.ValueKind == JsonValueKind.Null) { blob.WriteInt32(-1); return 0; }
            if (value.ValueKind != JsonValueKind.Array) return -1;
            blob.WriteInt32(value.GetArrayLength());
            int rank = 0;
            foreach (JsonElement item in value.EnumerateArray())
            {
                int itemRank = WriteConstant(source, blob, element, item);
                if (itemRank < 0) return -1;
                rank = Math.Max(rank, itemRank);
            }
            return rank;
        }
        if (code == SerializationTypeCode.Type)
        {
            if (value.ValueKind == JsonValueKind.Null) { blob.WriteSerializedString(null); return 0; }
            if (value.ValueKind != JsonValueKind.Object || !value.TryGetProperty("$type", out JsonElement token) ||
                value.EnumerateObject().Count() != 1) return -1;
            if (token.ValueKind == JsonValueKind.Number && token.TryGetInt32(out int slot) && slot >= 0 && slot < source.DotnetAttributeTypes.Length)
            {
                blob.WriteSerializedString(AttributeTypeToken(source, source.DotnetAttributeTypes[slot]));
                return source.DotnetClasses[MlirClrType.ImportIndex(type) - 1].IsSystemObject ? 2 : 0;
            }
            if (token.ValueKind != JsonValueKind.String) return -1;
            string name = token.GetString();
            MlirClrType[] matches = source.DotnetClasses.Where(t => t.Definition == 0 && Qualify(t.ImportNamespace, t.Name) == name).ToArray();
            if (matches.Length == 1) blob.WriteSerializedString(AttributeTypeName(matches[0]));
            else if (matches.Length == 0 && name is "System.Void" or "System.Boolean" or "System.String" or
                "System.Char" or "System.Byte" or "System.SByte" or "System.Int16" or "System.UInt16" or "System.Int32" or
                "System.UInt32" or "System.Int64" or "System.UInt64" or "System.Double" or "System.Single" or
                "System.IntPtr" or "System.UIntPtr")
                blob.WriteSerializedString(name);
            else throw new CompilationException($"Expected one referenced CLR type named '{name}'");
            return source.DotnetClasses[MlirClrType.ImportIndex(type) - 1].IsSystemObject ? 2 : 0;
        }
        if (MlirClrType.EnumIndex(type, out int index))
        {
            MlirClrType enumeration = source.DotnetClasses[index - 1];
            if (value.ValueKind == JsonValueKind.String)
            {
                string member = value.GetString();
                object literal = source.DotnetReferences.FirstOrDefault(m => m.ClassType == enumeration.OwnerName(index) &&
                    m.Method.Method == member && m.Literal != null)?.Literal;
                if (literal == null) return -1;
                WriteEnumConstant(blob, enumeration, literal);
                return 1;
            }
            return WriteConstant(source, blob, enumeration.EnumUnderlying, value) < 0 ? -1 : 1;
        }
        if (code == SerializationTypeCode.String && value.ValueKind is JsonValueKind.String or JsonValueKind.Null)
        {
            blob.WriteSerializedString(value.GetString());
            return 0;
        }
        if (code == SerializationTypeCode.Char && value.ValueKind == JsonValueKind.String && value.GetString() is [char ch])
        {
            blob.WriteUInt16(ch);
            return 1;
        }
        if (code == SerializationTypeCode.Boolean && value.ValueKind is JsonValueKind.False or JsonValueKind.True)
        {
            blob.WriteBoolean(value.GetBoolean());
            return 0;
        }
        if (value.ValueKind != JsonValueKind.Number || code == 0) return -1;
        switch (code)
        {
            case SerializationTypeCode.SByte when value.TryGetSByte(out sbyte i8): blob.WriteSByte(i8); break;
            case SerializationTypeCode.Byte when value.TryGetByte(out byte u8): blob.WriteByte(u8); break;
            case SerializationTypeCode.Int16 when value.TryGetInt16(out short i16): blob.WriteInt16(i16); break;
            case SerializationTypeCode.UInt16 when value.TryGetUInt16(out ushort u16): blob.WriteUInt16(u16); break;
            case SerializationTypeCode.Int32 when value.TryGetInt32(out int i32): blob.WriteInt32(i32); break;
            case SerializationTypeCode.UInt32 when value.TryGetUInt32(out uint u32): blob.WriteUInt32(u32); break;
            case SerializationTypeCode.Int64 when value.TryGetInt64(out long i64): blob.WriteInt64(i64); break;
            case SerializationTypeCode.UInt64 when value.TryGetUInt64(out ulong u64): blob.WriteUInt64(u64); break;
            case SerializationTypeCode.Single when value.TryGetSingle(out float single) && float.IsFinite(single): blob.WriteSingle(single); break;
            case SerializationTypeCode.Double when value.TryGetDouble(out double number) && double.IsFinite(number): blob.WriteDouble(number); break;
            default: return -1;
        }
        return type == NumberType(value) ? 0 : 1;

        static string NumberType(JsonElement item) => item.TryGetInt32(out _) ? "i32" :
            item.TryGetUInt32(out _) ? "uint" : item.TryGetInt64(out _) ? "i64" : item.TryGetUInt64(out _) ? "ui64" : "f64";
    }
}
