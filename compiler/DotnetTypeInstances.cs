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
