using Tsnet.Mlir;

namespace Tsnet.Compiler;

// Type references from metadata and the frontend must share the same ID.
// Only definitions get declaration slots in the TypeScript frontend.
internal sealed class DotnetTypeInstances
{
    readonly MlirClrType[] types;
    readonly Dictionary<(int Definition, string Arguments), int> ids = [];
    readonly List<(int Definition, string[] Arguments)> added = [];

    public DotnetTypeInstances(MlirClrType[] types)
    {
        this.types = types;
        for (int i = 0; i < types.Length; i++)
            if (types[i].Definition != 0)
                ids.Add((types[i].Definition, string.Join("|", types[i].TypeArguments)), i + 1);
    }

    public string Construct(int definition, string[] arguments)
    {
        if (definition < 1 || definition > types.Length || types[definition - 1].Definition != 0 ||
            arguments.Length is < 1 or > 17 || types[definition - 1].Arity != arguments.Length)
            throw new CompilationException("Invalid CLR generic type");
        (int, string) key = (definition, string.Join("|", arguments));
        if (!ids.TryGetValue(key, out int id))
        {
            added.Add((definition, arguments));
            ids.Add(key, id = types.Length + added.Count);
        }
        return types[definition - 1].OwnerName(id);
    }

    // Keep the original signature for the CLR member reference. MLIR needs
    // the types at this particular call, including arguments inside arrays.
    public MlirClrCall Bind(MlirClrCall call)
    {
        if (call.TypeArguments == null && call.Arguments.Length == 0) return call;
        Dictionary<string, string> resolved = [];
        Resolve(call.Definition.Result);
        foreach (MlirExportParameter parameter in call.Definition.Parameters) Resolve(parameter.Type);
        return call with { ResolvedTypes = resolved };

        string Resolve(string type)
        {
            if (resolved.TryGetValue(type, out string previous)) return previous;
            string result = type;
            if (type.StartsWith("!clr.t", StringComparison.Ordinal) || type.StartsWith("!clr.m", StringComparison.Ordinal))
            {
                string[] arguments = type[5] == 't' ? call.TypeArguments : call.Arguments;
                if (arguments == null || !int.TryParse(type.AsSpan(6), out int position) ||
                    position < 0 || position >= arguments.Length)
                    throw new CompilationException("Invalid CLR generic parameter");
                result = arguments[position];
            }
            else if (MlirClrType.ReferenceElement(type) is string element)
                result = MlirClrType.Reference(Resolve(MlirClrType.ArrayElementSignature(element)));
            else if (type.StartsWith("memref<?x", StringComparison.Ordinal))
            {
                int rank = Math.Max(1, MlirClrType.RectangularRank(type));
                string item = MlirClrType.ArrayElementSignature(type[(7 + 2 * rank)..^1]);
                result = MlirClrType.Rectangular(Resolve(item), rank);
            }
            else if (Math.Max(MlirClrType.ImportIndex(type), MlirClrType.StructIndex(type)) is > 0 and int id &&
                types[id - 1] is { Definition: > 0 } instance)
                result = Construct(instance.Definition, instance.TypeArguments.Select(Resolve).ToArray());
            resolved.Add(type, result);
            return result;
        }
    }

    public MlirClrType[] All()
    {
        if (added.Count == 0) return types;
        MlirClrType[] result = new MlirClrType[types.Length + added.Count];
        types.CopyTo(result, 0);
        int index = types.Length;
        foreach ((int definition, string[] arguments) in added)
            result[index++] = types[definition - 1] with { Definition = definition, TypeArguments = arguments };
        return result;
    }
}
