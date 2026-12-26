using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed record DotnetReference(string Assembly, MlirMethodExport Method, ClrMember Member, string ClassType = null,
    bool StaticAccessor = false, object Literal = null, object[] Defaults = null)
{
    public static DotnetReference[] Read(IEnumerable<string> paths, out MlirClrType[] classes)
    {
        // Index types before decoding signatures so references work in either
        // assembly order. The import syntax cannot distinguish duplicate names.
        string[] files = paths.ToArray();
        classes = files.SelectMany(Classes).Distinct().GroupBy(t => (t.Namespace, t.Name))
            .Where(g => g.Count() == 1).Select(g => g.Single()).ToArray();
        Dictionary<MlirClrType, int> ids = new();
        for (int i = 0; i < classes.Length; i++) ids.Add(classes[i], i + 1);
        // int and double both check as number. Omit indistinguishable overloads.
        MlirClrType[] definitions = classes;
        DotnetReference[] methods = files.SelectMany(path => Methods(path, ids, definitions))
            .GroupBy(m => (m.Owner, m.Member, Signature: m.Signature))
            .Select(group => group.Any(m => m.Defaults == null) ? group.Where(m => m.Defaults == null) : group)
            .Where(group => group.Count() == 1).Select(group => group.Single())
            .OrderBy(m => m.ClassType == null ? 0 : int.Parse(m.ClassType.AsSpan(6))).ToArray();
        return IncludeInheritedOverloads(methods, definitions).ToArray();
    }

    IEnumerable<MlirExportParameter> VisibleParameters => Method.Parameters.Take(Method.Parameters.Length - (Defaults?.Length ?? 0));

    (string Name, int Arity, string Inputs) Signature => (Method.Method, Method.GenericParameters.Length,
        string.Join(",", VisibleParameters.Select(p => p.Type == "i32" ? "f64" : p.Type)));

    // TypeScript replaces the whole overload set when a subclass declares
    // one method with the same name. Retain the other base signatures.
    static IEnumerable<DotnetReference> IncludeInheritedOverloads(DotnetReference[] methods, MlirClrType[] types)
    {
        ILookup<string, DotnetReference> groups = methods.ToLookup(m => m.ClassType);
        foreach (DotnetReference method in groups[null]) yield return method;
        for (int i = 0; i < types.Length; i++)
        {
            string id = "!clr.r" + (i + 1);
            foreach (DotnetReference method in groups[id]) yield return method;
            if (types[i].BaseType == 0) continue;
            HashSet<string> names = groups[id].Where(m => m.Member == ClrMember.Method).Select(m => m.Method.Method).ToHashSet();
            HashSet<(string, int, string)> signatures = groups[id].Select(m => m.Signature).ToHashSet();
            int parent = types[i].BaseType;
            for (int depth = 0; parent != 0 && depth < types.Length; depth++)
            {
                foreach (DotnetReference method in groups["!clr.r" + parent])
                {
                    if (method.Member != ClrMember.Method || !names.Contains(method.Method.Method) || !signatures.Add(method.Signature)) continue;
                    yield return method with { ClassType = id, Method = method.Method with { Namespace = types[i].Namespace, Type = types[i].Name } };
                }
                parent = types[parent - 1].BaseType;
            }
        }
    }

    public static IEnumerable<string> Declarations(DotnetReference[] references, MlirClrType[] types)
    {
        ILookup<string, DotnetReference> statics = references.Where(r => r.Member == ClrMember.Static).ToLookup(r => r.Owner);
        ILookup<string, DotnetReference> members = references.Where(r => r.Member != ClrMember.Static).ToLookup(r => r.Owner);
        ILookup<string, string> nested = references.Select(r => r.Owner).Where(name => name.Contains('+'))
            .ToLookup(name => name[..name.IndexOf('+')], name => name.Split('+')[1]);
        HashSet<string> classes = new(StringComparer.Ordinal);
        foreach (DotnetReference reference in references.Where(r => r.Member == ClrMember.Static))
            yield return reference.Declaration(types);
        for (int index = 0; index < types.Length; index++)
        {
            MlirClrType type = types[index];
            string owner = type.Namespace + "." + type.Name;
            classes.Add(owner);
            yield return $"declare module \"dotnet:{type.Namespace}\" {{";
            string heritage = "";
            if (type.BaseType != 0)
            {
                MlirClrType parent = types[type.BaseType - 1];
                string baseName = parent.Name;
                if (parent.Namespace != type.Namespace)
                {
                    baseName = "__tsnetBase" + index;
                    yield return $"import {{ {parent.Name} as {baseName} }} from \"dotnet:{parent.Namespace}\";";
                }
                heritage = " extends " + baseName;
            }
            List<string> interfaces = [];
            foreach (int id in type.Interfaces ?? [])
            {
                MlirClrType contract = types[id - 1];
                string alias = $"__tsnetInterface{index}_{id}";
                if (contract.Namespace == type.Namespace) interfaces.Add(contract.Name);
                else
                {
                    yield return $"import {{ {contract.Name} as {alias} }} from \"dotnet:{contract.Namespace}\";";
                    interfaces.Add(alias);
                }
            }
            string contracts = interfaces.Count == 0 ? "" : " extends " + string.Join(", ", interfaces);
            if (type.IsInterface)
            {
                yield return $"export interface {type.Name}{contracts} {{";
                yield return $"readonly __tsnetBrand{index}: never;";
                foreach (DotnetReference member in members[owner]) yield return member.Declaration(types);
                yield return "} }";
                continue;
            }
            if (interfaces.Count != 0) yield return $"export interface {type.Name}{contracts} {{}}";
            yield return $"export class {type.Name}{heritage} {{";
            yield return $"private __tsnetBrand{index}: never;";
            if (!members[owner].Any(m => m.Member == ClrMember.Constructor)) yield return "protected constructor();";
            foreach (DotnetReference member in members[owner]) yield return (member.StaticAccessor ? "static " : "") + member.Declaration(types);
            foreach (string name in statics[owner].Select(s => s.Method.Method).Distinct())
                yield return $"static readonly {name}: typeof import(\"dotnet:{owner}\").{name};";
            foreach (string name in nested[owner].Distinct())
                yield return $"static readonly {name}: typeof import(\"dotnet:{owner}+{name}\");";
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

    string Declaration(MlirClrType[] types)
    {
        string generics = Method.GenericParameters.Length == 0 ? "" : "<" + string.Join(", ", Method.GenericParameters) + ">";
        string parameters = string.Join(", ", VisibleParameters.Select(p => $"{p.Name}: {TypeName(p.Type)}"));
        string result = ": " + TypeName(Method.Result);
        string name = Member is ClrMember.Getter or ClrMember.Setter ? Method.Method[4..] : Method.Method;
        return Member switch
        {
            ClrMember.Static when Literal != null => $"declare module \"dotnet:{Owner}\" {{ export const {name}{result}; }}",
            ClrMember.Constructor => $"constructor({parameters});",
            ClrMember.Method => $"{name}{generics}({parameters}){result};",
            ClrMember.Getter or ClrMember.FieldGet => $"get {name}(){result};",
            ClrMember.Setter or ClrMember.FieldSet => $"set {name}({parameters});",
            _ => $"declare module \"dotnet:{Owner}\" {{ export function {name}{generics}({parameters}){result}; }}"
        };

        string TypeName(string type) => type switch
        {
            "i32" => "import(\"dotnet\").int",
            "f64" => "number", "i1" => "boolean", "!tsnet.string" => "string", "void" => "void",
            _ when type.StartsWith("!clr.r", StringComparison.Ordinal) => ClassName(types[int.Parse(type.AsSpan(6)) - 1]),
            _ => "T" + type[6..]
        };
        static string ClassName(MlirClrType type) => $"import(\"dotnet:{type.Namespace}\").{type.Name}";
    }

    static IEnumerable<MlirClrType> Classes(string path)
    {
        using FileStream stream = File.OpenRead(path);
        using PEReader pe = new(stream);
        MetadataReader reader = pe.GetMetadataReader();
        string identity = reader.GetAssemblyDefinition().GetAssemblyName().FullName;
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            const TypeAttributes staticClass = TypeAttributes.Abstract | TypeAttributes.Sealed;
            if ((type.Attributes & TypeAttributes.VisibilityMask) != TypeAttributes.Public ||
                (type.BaseType.IsNil && (type.Attributes & TypeAttributes.Interface) == 0) || type.GetGenericParameters().Count != 0) continue;
            if ((type.Attributes & staticClass) == staticClass && type.GetProperties().Count == 0 &&
                !type.GetFields().Select(reader.GetFieldDefinition).Any(f =>
                    (f.Attributes & (FieldAttributes.FieldAccessMask | FieldAttributes.Literal)) == FieldAttributes.Public)) continue;
            StringHandle parent = type.BaseType.IsNil ? default : type.BaseType.Kind switch
            {
                HandleKind.TypeReference => reader.GetTypeReference((TypeReferenceHandle)type.BaseType).Name,
                HandleKind.TypeDefinition => reader.GetTypeDefinition((TypeDefinitionHandle)type.BaseType).Name,
                _ => default
            };
            if (reader.GetString(parent) is "ValueType" or "Enum" or "MulticastDelegate" or "Delegate") continue;
            string space = reader.GetString(type.Namespace), name = reader.GetString(type.Name);
            if (space.Split('.').All(Identifier) && Identifier(name)) yield return new(identity, space, name);
        }
    }

    static IEnumerable<DotnetReference> Methods(string path, Dictionary<MlirClrType, int> ids, MlirClrType[] types)
    {
        using FileStream stream = File.OpenRead(path);
        using PEReader pe = new(stream);
        MetadataReader reader = pe.GetMetadataReader();
        string identity = reader.GetAssemblyDefinition().GetAssemblyName().FullName;
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            if (!PublicType(type, out string space, out string owner)) continue;
            string classType = ClassType(handle);
            bool isInterface = (type.Attributes & TypeAttributes.Interface) != 0;
            if (classType != null)
            {
                int index = ClassId(handle) - 1;
                int[] interfaces = type.GetInterfaceImplementations()
                    .Select(i => ClassId(reader.GetInterfaceImplementation(i).Interface)).Where(id => id != 0).Distinct().ToArray();
                types[index] = types[index] with { BaseType = ClassId(type.BaseType), IsInterface = isInterface, Interfaces = interfaces };
            }
            // Literal fields have no storage. Read the Constant table even for
            // owners such as Int32 whose instances we cannot import.
            foreach (FieldDefinitionHandle fieldId in type.GetFields())
            {
                FieldDefinition field = reader.GetFieldDefinition(fieldId);
                const FieldAttributes mask = FieldAttributes.FieldAccessMask | FieldAttributes.Literal;
                if ((field.Attributes & mask) != (FieldAttributes.Public | FieldAttributes.Literal) ||
                    field.GetDefaultValue().IsNil) continue;
                string name = reader.GetString(field.Name);
                BlobReader signature = reader.GetBlobReader(field.Signature);
                if (!Identifier(name) || signature.ReadSignatureHeader().Kind != SignatureKind.Field) continue;
                string fieldType = ReadType(ref signature, 0);
                object literal = ReadConstant(field.GetDefaultValue(), fieldType);
                if (literal != null)
                    yield return new(identity, new(space, owner, name, [], fieldType, []),
                        classType == null || isInterface ? ClrMember.Static : ClrMember.FieldGet, isInterface ? null : classType, true, literal);
            }
            Dictionary<MethodDefinitionHandle, ClrMember> accessors = [];
            if (classType != null)
            {
                foreach (PropertyDefinitionHandle property in type.GetProperties())
                {
                    PropertyAccessors access = reader.GetPropertyDefinition(property).GetAccessors();
                    if (!access.Getter.IsNil) accessors[access.Getter] = ClrMember.Getter;
                    if (!access.Setter.IsNil) accessors[access.Setter] = ClrMember.Setter;
                }
                foreach (FieldDefinitionHandle fieldId in type.GetFields())
                {
                    if (isInterface) continue;
                    FieldDefinition field = reader.GetFieldDefinition(fieldId);
                    if ((field.Attributes & (FieldAttributes.FieldAccessMask | FieldAttributes.Literal)) != FieldAttributes.Public) continue;
                    bool shared = (field.Attributes & FieldAttributes.Static) != 0;
                    string fieldName = reader.GetString(field.Name);
                    BlobReader blob = reader.GetBlobReader(field.Signature);
                    if (!Identifier(fieldName) || blob.ReadSignatureHeader().Kind != SignatureKind.Field) continue;
                    string fieldType = ReadType(ref blob, 0);
                    if (fieldType == null || blob.RemainingBytes != 0) continue;
                    yield return new(identity, new(space, owner, fieldName, [], fieldType, []), ClrMember.FieldGet, classType, shared);
                    if ((field.Attributes & FieldAttributes.InitOnly) == 0)
                        yield return new(identity, new(space, owner, fieldName, [new("value", fieldType)], "void", []), ClrMember.FieldSet, classType, shared);
                }
            }
            foreach (MethodDefinitionHandle id in type.GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(id);
                if ((method.Attributes & MethodAttributes.MemberAccessMask) != MethodAttributes.Public) continue;
                bool instance = (method.Attributes & MethodAttributes.Static) == 0;
                if (isInterface && !instance && accessors.ContainsKey(id)) continue;
                if (instance && classType == null) continue;
                string name = reader.GetString(method.Name);
                ClrMember member = instance ? ClrMember.Method : ClrMember.Static;
                if (instance && name == ".ctor" && (type.Attributes & TypeAttributes.Abstract) == 0) member = ClrMember.Constructor;
                else if (accessors.TryGetValue(id, out ClrMember accessor) && name.StartsWith(accessor == ClrMember.Getter ? "get_" : "set_", StringComparison.Ordinal))
                    member = accessor;
                else if ((method.Attributes & MethodAttributes.SpecialName) != 0 ||
                    !instance && (method.Attributes & MethodAttributes.Abstract) != 0) continue;
                if (member != ClrMember.Constructor && !Identifier(name) || method.GetGenericParameters().Select(reader.GetGenericParameter)
                    .Any(p => p.Attributes != 0 || p.GetConstraints().Count != 0)) continue;
                BlobReader signature = reader.GetBlobReader(method.Signature);
                SignatureHeader header = signature.ReadSignatureHeader();
                if (header.CallingConvention != SignatureCallingConvention.Default || header.IsInstance != instance) continue;
                int arity = header.IsGeneric ? signature.ReadCompressedInteger() : 0;
                int count = signature.ReadCompressedInteger();
                if (arity != method.GetGenericParameters().Count || count >= signature.RemainingBytes) continue;
                if (member == ClrMember.Getter && count != 0 || member == ClrMember.Setter && count != 1) continue;
                string result = ReadType(ref signature, arity);
                if (result == null) continue;
                List<MlirExportParameter> parameters = [];
                for (int i = 0; i < count; i++)
                {
                    string input = ReadType(ref signature, arity);
                    if (input is null or "void") break;
                    parameters.Add(new("arg" + i, input));
                }
                if (parameters.Count != count || signature.RemainingBytes != 0) continue;
                DotnetReference full = new(identity, new(space, owner, name, parameters.ToArray(), result,
                    Enumerable.Range(0, arity).Select(i => "T" + i).ToArray()), member,
                    member == ClrMember.Static ? null : classType, !instance && member != ClrMember.Static);
                yield return full;
                if (count == 0 || member is ClrMember.Getter or ClrMember.Setter) continue;
                // Short overloads allow omission without permitting explicit undefined.
                // Custom attributes can change the default (e.g. CallerMemberName).
                object[] defaults = [];
                foreach (ParameterHandle parameterHandle in method.GetParameters().Reverse())
                {
                    Parameter parameter = reader.GetParameter(parameterHandle);
                    if (parameter.SequenceNumber != count - defaults.Length || parameter.SequenceNumber == 0 ||
                        (parameter.Attributes & ParameterAttributes.Optional) == 0 ||
                        parameter.GetCustomAttributes().Count != 0 || parameter.GetDefaultValue().IsNil) break;
                    object value = ReadConstant(parameter.GetDefaultValue(), parameters[parameter.SequenceNumber - 1].Type);
                    if (value == null) break;
                    defaults = [value, .. defaults];
                    yield return full with { Defaults = defaults };
                }
            }
        }

        object ReadConstant(ConstantHandle handle, string type)
        {
            Constant constant = reader.GetConstant(handle);
            BlobReader data = reader.GetBlobReader(constant.Value);
            return (type, constant.TypeCode) switch
            {
                ("i32", ConstantTypeCode.Int32) => data.ReadInt32(),
                ("f64", ConstantTypeCode.Double) => data.ReadDouble(),
                ("i1", ConstantTypeCode.Boolean) => data.ReadBoolean(),
                ("!tsnet.string", ConstantTypeCode.String) => data.ReadUTF16(data.Length),
                _ => null
            };
        }

        string ClassType(EntityHandle handle)
        {
            int index = ClassId(handle);
            return index == 0 ? null : "!clr.r" + index;
        }

        int ClassId(EntityHandle handle)
        {
            if (handle.IsNil) return 0;
            MlirClrType type;
            if (handle.Kind == HandleKind.TypeDefinition)
            {
                TypeDefinition local = reader.GetTypeDefinition((TypeDefinitionHandle)handle);
                type = new(identity, reader.GetString(local.Namespace), reader.GetString(local.Name));
            }
            else if (handle.Kind == HandleKind.TypeReference)
            {
                TypeReference external = reader.GetTypeReference((TypeReferenceHandle)handle);
                if (external.ResolutionScope.Kind != HandleKind.AssemblyReference) return 0;
                AssemblyReference assembly = reader.GetAssemblyReference((AssemblyReferenceHandle)external.ResolutionScope);
                type = new(assembly.GetAssemblyName().FullName, reader.GetString(external.Namespace), reader.GetString(external.Name));
            }
            else return 0;
            return ids.GetValueOrDefault(type);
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

        string ReadType(ref BlobReader signature, int arity) => signature.ReadSignatureTypeCode() switch
        {
            SignatureTypeCode.Int32 => "i32", SignatureTypeCode.Double => "f64", SignatureTypeCode.Boolean => "i1",
            SignatureTypeCode.String => "!tsnet.string", SignatureTypeCode.Void => "void",
            SignatureTypeCode.TypeHandle => ClassType(signature.ReadTypeHandle()),
            SignatureTypeCode.GenericMethodParameter when signature.ReadCompressedInteger() is int index && index < arity => "!clr.m" + index,
            _ => null
        };
    }

    static bool Identifier(string name) => name.Length != 0 && !char.IsDigit(name[0]) &&
        name.All(c => c == '_' || char.IsLetterOrDigit(c));
}
