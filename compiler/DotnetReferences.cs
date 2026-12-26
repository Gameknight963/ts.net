using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed record DotnetReference(string Assembly, MlirMethodExport Method, ClrMember Member, string ClassType = null)
{
    public static DotnetReference[] Read(IEnumerable<string> paths, out MlirClrType[] classes)
    {
        // int and double both check as number. Omit indistinguishable overloads
        // instead of letting metadata order choose a different CLR signature.
        DotnetReference[] methods = paths.SelectMany(Methods).GroupBy(m => (m.Owner, m.Member, Signature: m.Declaration(false)))
            .Where(group => group.Count() == 1).Select(group => group.Single()).ToArray();
        List<DotnetReference> result = methods.Where(m => m.Member == ClrMember.Static).ToList();
        List<MlirClrType> types = [];
        foreach (IGrouping<string, DotnetReference> group in methods.Where(m => m.Member != ClrMember.Static).GroupBy(m => m.Owner))
        {
            DotnetReference first = group.First();
            if (group.Any(m => m.Assembly != first.Assembly)) continue;
            types.Add(new(first.Assembly, first.Method.Namespace, first.Method.Type));
            string type = "!clr.r" + types.Count;
            foreach (DotnetReference member in group)
            {
                MlirMethodExport method = member.Method;
                result.Add(member with { ClassType = type, Method = method with
                {
                    Result = method.Result == "self" ? type : method.Result,
                    Parameters = method.Parameters.Select(p => p.Type == "self" ? p with { Type = type } : p).ToArray()
                } });
            }
        }
        classes = types.ToArray();
        return result.ToArray();
    }

    public static IEnumerable<string> Declarations(DotnetReference[] references)
    {
        ILookup<string, DotnetReference> statics = references.Where(r => r.Member == ClrMember.Static).ToLookup(r => r.Owner);
        ILookup<string, DotnetReference> classes = references.Where(r => r.Member != ClrMember.Static).ToLookup(r => r.Owner);
        foreach (DotnetReference reference in references.Where(r => r.Member == ClrMember.Static))
            yield return reference.Declaration();
        foreach (IGrouping<string, DotnetReference> group in classes)
        {
            MlirMethodExport type = group.First().Method;
            yield return $"declare module \"dotnet:{type.Namespace}\" {{ export class {type.Type} {{";
            yield return "private __tsnetBrand: never;";
            if (!group.Any(m => m.Member == ClrMember.Constructor)) yield return "private constructor();";
            foreach (DotnetReference member in group) yield return member.Declaration();
            foreach (string name in statics[group.Key].Select(s => s.Method.Method).Distinct())
                yield return $"static readonly {name}: typeof import(\"dotnet:{group.Key}\").{name};";
            yield return "} }";
        }
        HashSet<string> owners = new(StringComparer.Ordinal);
        foreach (DotnetReference reference in references)
        {
            // Re-export the same module so all import forms share the original
            // overload declarations, including their CLR metadata bindings.
            string owner = reference.Owner;
            while (owners.Add(owner))
            {
                int split = Math.Max(owner.LastIndexOf('.'), owner.LastIndexOf('+'));
                if (split < 0) break;
                string parent = owner[..split];
                if (!classes.Contains(owner))
                    yield return $"declare module \"dotnet:{parent}\" {{ export * as {owner[(split + 1)..]} from \"dotnet:{owner}\"; }}";
                owner = parent;
            }
        }
    }

    string Owner => Method.Namespace.Length == 0 ? Method.Type : Method.Namespace + "." + Method.Type;

    string Declaration(bool includeResult = true)
    {
        string generics = Method.GenericParameters.Length == 0 ? "" : "<" + string.Join(", ", Method.GenericParameters) + ">";
        string parameters = string.Join(", ", Method.Parameters.Select(p => $"{p.Name}: {TypeName(p.Type)}"));
        string result = includeResult ? ": " + TypeName(Method.Result) : "";
        string name = Member is ClrMember.Getter or ClrMember.Setter ? Method.Method[4..] : Method.Method;
        return Member switch
        {
            ClrMember.Constructor => $"constructor({parameters});",
            ClrMember.Method => $"{name}{generics}({parameters}){result};",
            ClrMember.Getter or ClrMember.FieldGet => $"get {name}(){result};",
            ClrMember.Setter or ClrMember.FieldSet => $"set {name}({parameters});",
            _ => $"declare module \"dotnet:{Owner}\" {{ export function {name}{generics}({parameters}){result}; }}"
        };

        string TypeName(string type) => type switch
        {
            "i32" when includeResult => "import(\"dotnet\").int",
            "i32" or "f64" => "number", "i1" => "boolean", "!tsnet.string" => "string", "void" => "void",
            "self" => Method.Type,
            _ when type == ClassType => Method.Type,
            _ => "T" + type[6..]
        };
    }

    static IEnumerable<DotnetReference> Methods(string path)
    {
        using FileStream stream = File.OpenRead(path);
        using PEReader pe = new(stream);
        MetadataReader reader = pe.GetMetadataReader();
        string identity = reader.GetAssemblyDefinition().GetAssemblyName().FullName;
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            if (!PublicType(type, out string space, out string owner)) continue;
            bool instances = space.Length != 0 && !owner.Contains('+') && !type.BaseType.IsNil &&
                (type.Attributes & TypeAttributes.Interface) == 0 && !ValueOrDelegate(type.BaseType);
            Dictionary<MethodDefinitionHandle, ClrMember> accessors = [];
            if (instances)
            {
                foreach (PropertyDefinitionHandle property in type.GetProperties())
                {
                    PropertyAccessors access = reader.GetPropertyDefinition(property).GetAccessors();
                    if (!access.Getter.IsNil) accessors[access.Getter] = ClrMember.Getter;
                    if (!access.Setter.IsNil) accessors[access.Setter] = ClrMember.Setter;
                }
                foreach (FieldDefinitionHandle fieldId in type.GetFields())
                {
                    FieldDefinition field = reader.GetFieldDefinition(fieldId);
                    if ((field.Attributes & (FieldAttributes.FieldAccessMask | FieldAttributes.Static)) != FieldAttributes.Public) continue;
                    string fieldName = reader.GetString(field.Name);
                    BlobReader blob = reader.GetBlobReader(field.Signature);
                    if (!Identifier(fieldName) || blob.ReadSignatureHeader().Kind != SignatureKind.Field) continue;
                    string fieldType = ReadType(ref blob, 0, handle);
                    if (fieldType == null || blob.RemainingBytes != 0) continue;
                    yield return new(identity, new(space, owner, fieldName, [], fieldType, []), ClrMember.FieldGet);
                    if ((field.Attributes & FieldAttributes.InitOnly) == 0)
                        yield return new(identity, new(space, owner, fieldName, [new("value", fieldType)], "void", []), ClrMember.FieldSet);
                }
            }
            foreach (MethodDefinitionHandle id in type.GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(id);
                if ((method.Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public) continue;
                bool instance = (method.Attributes & MethodAttributes.Static) == 0;
                if (instance && !instances) continue;
                string name = reader.GetString(method.Name);
                ClrMember member = instance ? ClrMember.Method : ClrMember.Static;
                if (instance && name == ".ctor" && (type.Attributes & TypeAttributes.Abstract) == 0) member = ClrMember.Constructor;
                else if (accessors.TryGetValue(id, out ClrMember accessor) && instance && name.StartsWith(accessor == ClrMember.Getter ? "get_" : "set_", StringComparison.Ordinal))
                    member = accessor;
                else if ((method.Attributes & (MethodAttributes.SpecialName | MethodAttributes.Abstract)) != 0) continue;
                if (member != ClrMember.Constructor && !Identifier(name) || method.GetGenericParameters().Select(reader.GetGenericParameter)
                    .Any(p => p.Attributes != 0 || p.GetConstraints().Count != 0)) continue;
                BlobReader signature = reader.GetBlobReader(method.Signature);
                SignatureHeader header = signature.ReadSignatureHeader();
                if (header.CallingConvention != SignatureCallingConvention.Default || header.IsInstance != instance) continue;
                int arity = header.IsGeneric ? signature.ReadCompressedInteger() : 0;
                int count = signature.ReadCompressedInteger();
                if (arity != method.GetGenericParameters().Count || count >= signature.RemainingBytes) continue;
                if (member == ClrMember.Getter && count != 0 || member == ClrMember.Setter && count != 1) continue;
                TypeDefinitionHandle self = instance ? handle : default;
                string result = ReadType(ref signature, arity, self);
                if (result == null) continue;
                List<MlirExportParameter> parameters = [];
                for (int i = 0; i < count; i++)
                {
                    string input = ReadType(ref signature, arity, self);
                    if (input is null or "void") break;
                    parameters.Add(new("arg" + i, input));
                }
                if (parameters.Count != count || signature.RemainingBytes != 0) continue;
                yield return new(identity, new(space, owner, name, parameters.ToArray(), result,
                    Enumerable.Range(0, arity).Select(i => "T" + i).ToArray()), member);
            }
        }

        bool ValueOrDelegate(EntityHandle parent)
        {
            StringHandle name = parent.Kind switch
            {
                HandleKind.TypeReference => reader.GetTypeReference((TypeReferenceHandle)parent).Name,
                HandleKind.TypeDefinition => reader.GetTypeDefinition((TypeDefinitionHandle)parent).Name,
                _ => default
            };
            return reader.GetString(name) is "ValueType" or "Enum" or "MulticastDelegate" or "Delegate";
        }

        bool PublicType(TypeDefinition type, out string space, out string owner)
        {
            space = "";
            owner = reader.GetString(type.Name);
            if (!Identifier(owner) || type.GetGenericParameters().Count != 0) return false;
            TypeAttributes access = type.Attributes & TypeAttributes.VisibilityMask;
            if (access == TypeAttributes.Public)
            {
                space = reader.GetString(type.Namespace);
                return space.Length == 0 || space.Split('.').All(Identifier);
            }
            if (access != TypeAttributes.NestedPublic ||
                !PublicType(reader.GetTypeDefinition(type.GetDeclaringType()), out space, out string parent)) return false;
            owner = parent + "+" + owner;
            return true;
        }

        static bool Identifier(string name) => name.Length != 0 && !char.IsDigit(name[0]) &&
            name.All(c => c == '_' || char.IsLetterOrDigit(c));
    }

    static string ReadType(ref BlobReader signature, int arity, TypeDefinitionHandle self) => signature.ReadSignatureTypeCode() switch
    {
        SignatureTypeCode.Int32 => "i32", SignatureTypeCode.Double => "f64", SignatureTypeCode.Boolean => "i1",
        SignatureTypeCode.String => "!tsnet.string", SignatureTypeCode.Void => "void",
        SignatureTypeCode.TypeHandle when !self.IsNil && signature.ReadTypeHandle() == self => "self",
        SignatureTypeCode.GenericMethodParameter when signature.ReadCompressedInteger() is int index && index < arity => "!clr.m" + index,
        _ => null
    };
}
