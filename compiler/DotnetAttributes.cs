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

    internal static MlirCustomAttribute[] BindAttributes(Compiler source, string[] annotations, AttributeTargets target)
    {
        if (annotations.Length == 0) return null;
        List<MlirCustomAttribute> bound = [];
        foreach (string annotation in annotations)
        {
            int open = annotation.IndexOf('(');
            string name = open < 0 ? annotation : annotation[..open].Trim();
            if (name.Length == 0 || open >= 0 && !annotation.EndsWith(')'))
                throw new CompilationException($"Invalid @dotnetAttribute {annotation}");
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
                 attribute.Name is "MethodImplAttribute" or "SerializableAttribute" or "SpecialNameAttribute"))
                throw new CompilationException($"{name} requires dedicated CLR metadata");
            (AttributeTargets targets, bool multiple) = bases.Select(type => type.AttributeUsage)
                .FirstOrDefault(usage => usage != null) ?? (AttributeTargets.All, false);
            if ((targets & target) == 0) throw new CompilationException($"{name} cannot be applied to {target}");
            if (!multiple && bound.Any(item => item.Type == id))
                throw new CompilationException($"Duplicate attribute {name}");

            BlobBuilder blob = new();
            blob.WriteUInt16(1);
            List<string> parameters = [];
            if (open >= 0)
            {
                try
                {
                    using JsonDocument arguments = JsonDocument.Parse("[" + annotation[(open + 1)..^1] + "]");
                    foreach (JsonElement value in arguments.RootElement.EnumerateArray())
                    {
                        switch (value.ValueKind)
                        {
                            case JsonValueKind.String:
                                parameters.Add("!tsnet.string");
                                blob.WriteSerializedString(value.GetString());
                                break;
                            case JsonValueKind.Number when value.TryGetInt32(out int number):
                                parameters.Add("i32");
                                blob.WriteInt32(number);
                                break;
                            case JsonValueKind.True or JsonValueKind.False:
                                parameters.Add("i1");
                                blob.WriteBoolean(value.GetBoolean());
                                break;
                            default:
                                throw new CompilationException($"Expected a string, Int32 or Boolean constant in {name}");
                        }
                    }
                }
                catch (JsonException)
                {
                    throw new CompilationException($"Invalid constant arguments for {name}");
                }
            }
            blob.WriteUInt16(0);
            string owner = attribute.OwnerName(id);
            int matches = source.DotnetReferences.Count(member => member.ClassType == owner &&
                member.Member == ClrMember.Constructor && member.DeclaredHere && member.RestElement == null &&
                member.Method.Access == MethodAttributes.Public &&
                member.Method.Parameters.Select(parameter => parameter.Type).SequenceEqual(parameters));
            if (matches != 1) throw new CompilationException($"Expected one matching public constructor for {name}");
            bound.Add(new(id, parameters.ToArray(), blob.ToArray()));
        }
        return bound.ToArray();
    }
}
