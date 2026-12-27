using System.Collections.Immutable;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.Json;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial record DotnetReference
{
    internal sealed class ImportDiagnostics
    {
        readonly record struct Omission(string File, EntityHandle Token, int TypeId, string Owner, string Member, string Reason);
        readonly List<Omission> omissions = [];
        readonly List<DotnetReference[]> ambiguous = [];

        internal void Omit(string path, EntityHandle token, int type, string owner, string name, string reason) =>
            omissions.Add(new(path, token, type, owner, name, reason));

        internal void Ambiguous(IEnumerable<DotnetReference> group) => ambiguous.Add(group.ToArray());

        internal string Explain(JsonElement report, MlirClrType[] types)
        {
            if (!report.TryGetProperty("diagnostics", out JsonElement entries)) return "";
            HashSet<(string Owner, string Member)> requests = [];
            foreach (JsonElement entry in entries.EnumerateArray())
                if (entry.TryGetProperty("clr", out JsonElement lookups))
                    foreach (JsonElement lookup in lookups.EnumerateArray())
                        requests.Add((lookup.GetProperty("owner").GetString(), lookup.GetProperty("member").GetString()));
            if (requests.Count == 0) return "";

            HashSet<string> notes = [];
            foreach (DotnetReference[] group in ambiguous)
            {
                DotnetReference first = group[0];
                if (!requests.Contains((first.Owner, first.ExposedName))) continue;
                string Display(string type) => TypeName(type, types).Replace("import(\"dotnet\").", "");
                string Signature(DotnetReference candidate) =>
                    $"{Display(candidate.Method.Result)} {candidate.ExposedName}({string.Join(", ", candidate.Method.Parameters.Select(p => Display(p.Type)))})";
                string reason = first.Defaults == null ? "have the same parameters" : "match when optional arguments are omitted";
                notes.Add($"{first.Assembly.Split(',')[0]} has ambiguous overloads for {first.Owner}.{first.ExposedName}. " +
                    $"{string.Join(" and ", group.Select(Signature))} {reason}.");
            }
            foreach (Omission omitted in omissions)
            {
                if (notes.Count >= 8) break;
                string owner = omitted.Owner;
                if (omitted.TypeId > 0)
                {
                    (string module, string leaf) = ImportName(types[omitted.TypeId - 1]);
                    owner = Qualify(module, leaf);
                }
                if (!requests.Contains((owner, omitted.Member)) && !requests.Contains((owner, BindingName(omitted.Member)))) continue;
                string signatureName = owner + (omitted.Member == ".ctor" ? "" : "." + omitted.Member);
                try
                {
                    using FileStream stream = File.OpenRead(omitted.File);
                    using PEReader pe = new(stream);
                    MetadataReader reader = pe.GetMetadataReader();
                    SignatureNames names = new();
                    if (omitted.Token.Kind == HandleKind.FieldDefinition)
                    {
                        FieldDefinition field = reader.GetFieldDefinition((FieldDefinitionHandle)omitted.Token);
                        signatureName = field.DecodeSignature(names, 0) + " " + signatureName;
                    }
                    else
                    {
                        MethodDefinition method = reader.GetMethodDefinition((MethodDefinitionHandle)omitted.Token);
                        System.Reflection.Metadata.MethodSignature<string> signature = method.DecodeSignature(names, 0);
                        signatureName = $"{signature.ReturnType} {signatureName}({string.Join(", ", signature.ParameterTypes)})";
                    }
                }
                catch (Exception error) when (error is IOException or BadImageFormatException or UnauthorizedAccessException)
                {
                    // An unavailable reference must not replace the original TypeScript diagnostic.
                }
                notes.Add($"Cannot import {signatureName} from {Path.GetFileName(omitted.File)} because of {omitted.Reason}.");
            }
            StringBuilder result = new();
            foreach (string note in notes.Take(8))
                result.Append(Environment.NewLine).Append("  ").Append(note);
            return result.ToString();
        }

        // Decode only the failed members. No assembly loading or execution.
        sealed class SignatureNames : ISignatureTypeProvider<string, int>
        {
            public string GetTypeFromDefinition(MetadataReader reader, TypeDefinitionHandle handle, byte kind)
            {
                TypeDefinition type = reader.GetTypeDefinition(handle);
                return Qualify(reader.GetString(type.Namespace), reader.GetString(type.Name));
            }
            public string GetTypeFromReference(MetadataReader reader, TypeReferenceHandle handle, byte kind)
            {
                TypeReference type = reader.GetTypeReference(handle);
                return Qualify(reader.GetString(type.Namespace), reader.GetString(type.Name));
            }
            public string GetTypeFromSpecification(MetadataReader reader, int depth, TypeSpecificationHandle handle, byte kind) =>
                depth < 32 ? reader.GetTypeSpecification(handle).DecodeSignature(this, depth + 1) : "...";
            public string GetGenericInstantiation(string type, ImmutableArray<string> arguments) =>
                type.Split('`')[0] + "<" + string.Join(", ", arguments) + ">";
            public string GetArrayType(string element, ArrayShape shape) => element + "[" + new string(',', Math.Clamp(shape.Rank - 1, 0, 31)) + "]";
            public string GetSZArrayType(string element) => element + "[]";
            public string GetByReferenceType(string element) => "ref " + element;
            public string GetPointerType(string element) => element + "*";
            public string GetFunctionPointerType(System.Reflection.Metadata.MethodSignature<string> signature)
            {
                string convention = signature.Header.CallingConvention == SignatureCallingConvention.Default ? "" : " unmanaged";
                return "delegate*" + convention + "<" + string.Join(", ", signature.ParameterTypes.Append(signature.ReturnType)) + ">";
            }
            public string GetGenericMethodParameter(int context, int index) => "TMethod" + index;
            public string GetGenericTypeParameter(int context, int index) => "TClass" + index;
            public string GetModifiedType(string modifier, string type, bool required) => type + (required ? " modreq(" : " modopt(") + modifier + ")";
            public string GetPinnedType(string type) => type + " pinned";
            public string GetPrimitiveType(PrimitiveTypeCode code) => code.ToString();
        }
    }
}
