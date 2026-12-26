using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed record DotnetReference(string Assembly, MlirMethodExport Method)
{
    public static DotnetReference[] Read(IEnumerable<string> paths)
    {
        // int and double both check as number. Omit indistinguishable overloads
        // instead of letting metadata order choose a different CLR signature.
        return paths.SelectMany(Methods).GroupBy(m => m.Declaration(false))
            .Where(group => group.Count() == 1).Select(group => group.Single()).ToArray();
    }

    public static IEnumerable<string> Declarations(DotnetReference[] references)
    {
        HashSet<string> owners = new(StringComparer.Ordinal);
        foreach (DotnetReference reference in references)
        {
            yield return reference.Declaration();
            // Re-export the same module so all import forms share the original
            // overload declarations, including their CLR metadata bindings.
            string owner = reference.Owner;
            while (owners.Add(owner))
            {
                int split = Math.Max(owner.LastIndexOf('.'), owner.LastIndexOf('+'));
                if (split < 0) break;
                string parent = owner[..split];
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
        return $"declare module \"dotnet:{Owner}\" {{ export function {Method.Method}{generics}({parameters}){result}; }}";

        string TypeName(string type) => type switch
        {
            "i32" when includeResult => "import(\"dotnet\").int",
            "i32" or "f64" => "number", "i1" => "boolean", "!tsnet.string" => "string", "void" => "void",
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
            foreach (MethodDefinitionHandle id in type.GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(id);
                const MethodAttributes mask = MethodAttributes.MemberAccessMask | MethodAttributes.Static |
                    MethodAttributes.SpecialName | MethodAttributes.Abstract;
                if ((method.Attributes & mask) != (MethodAttributes.Public | MethodAttributes.Static)) continue;
                string name = reader.GetString(method.Name);
                if (!Identifier(name) || method.GetGenericParameters().Select(reader.GetGenericParameter)
                    .Any(p => p.Attributes != 0 || p.GetConstraints().Count != 0)) continue;
                BlobReader signature = reader.GetBlobReader(method.Signature);
                SignatureHeader header = signature.ReadSignatureHeader();
                if (header.CallingConvention != SignatureCallingConvention.Default || header.IsInstance) continue;
                int arity = header.IsGeneric ? signature.ReadCompressedInteger() : 0;
                int count = signature.ReadCompressedInteger();
                if (arity != method.GetGenericParameters().Count || count >= signature.RemainingBytes) continue;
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
                yield return new(identity, new(space, owner, name, parameters.ToArray(), result,
                    Enumerable.Range(0, arity).Select(i => "T" + i).ToArray()));
            }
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

    static string ReadType(ref BlobReader signature, int arity) => signature.ReadSignatureTypeCode() switch
    {
        SignatureTypeCode.Int32 => "i32", SignatureTypeCode.Double => "f64", SignatureTypeCode.Boolean => "i1",
        SignatureTypeCode.String => "!tsnet.string", SignatureTypeCode.Void => "void",
        SignatureTypeCode.GenericMethodParameter when signature.ReadCompressedInteger() is int index && index < arity => "!clr.m" + index,
        _ => null
    };
}
