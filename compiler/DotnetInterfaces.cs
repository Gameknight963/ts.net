using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal static partial class CompilerFunctions
{
    static MlirClrType ReadInterface(IrReader reader, MlirClrType[] types, int index,
        Func<int, string> resolve, List<DotnetReference> members)
    {
        MlirClrType contract = types[index];
        string owner = contract.OwnerName(index + 1);
        string[][] typeBounds = new string[contract.Arity][];
        for (int i = 0; i < typeBounds.Length; i++)
            typeBounds[i] = ReadGenericBounds(reader, types, resolve).Select(MlirClrType.StorageName).ToArray();
        int[] parents = new int[reader.id()];
        for (int i = 0; i < parents.Length; i++)
        {
            int parent = MlirClrType.ImportIndex(resolve(reader.id()));
            if (parent == 0 || !types[parent - 1].IsInterface)
                throw new CompilationException($"CLR interface {contract.Name} must extend an interface");
            parents[i] = parent;
        }

        HashSet<(string, int, string)> signatures = [];
        List<MlirMethodExport> methods = [];
        int count = reader.id();
        for (int i = 0; i < count; i++)
        {
            string name = reader.Name();
            if (!DotnetReference.Identifier(name))
                throw new CompilationException($"Invalid CLR interface member {contract.Name}.{name}");
            string type = resolve(reader.id());
            int property = reader.id();
            if (property != 0)
            {
                Add("get_" + name, [], type, ClrMember.Getter);
                if (property == 2) Add("set_" + name, [new("value", type)], "void", ClrMember.Setter);
                continue;
            }
            string[] generics = new string[reader.id()];
            int[][] bounds = new int[generics.Length][];
            for (int j = 0; j < generics.Length; j++)
            {
                generics[j] = reader.Name();
                bounds[j] = ReadGenericBounds(reader, types, resolve);
            }
            MlirExportParameter[] parameters = new MlirExportParameter[reader.id()];
            for (int j = 0; j < parameters.Length; j++)
                parameters[j] = new(reader.Name(), resolve(reader.id()));
            Add(name, parameters, type, ClrMember.Method, generics, bounds);
        }
        return contract with { Interfaces = parents.Distinct().ToArray(), InterfaceMethods = methods.ToArray(), ParameterBounds = typeBounds };

        void Add(string name, MlirExportParameter[] parameters, string result, ClrMember kind, string[] generics = null, int[][] bounds = null)
        {
            string inputs = string.Join("|", parameters.Select(p => p.Type));
            if (!signatures.Add((name, generics?.Length ?? 0, inputs)))
                throw new CompilationException($"Duplicate CLR interface member {contract.Name}.{name}");
            MlirMethodExport signature = new(contract.Namespace, contract.Name, name, parameters, result, generics ?? [], Bounds: bounds)
                { Accessor = kind is ClrMember.Getter or ClrMember.Setter };
            methods.Add(signature);
            members.Add(new(contract.Assembly, signature, kind, owner));
        }
    }
}
