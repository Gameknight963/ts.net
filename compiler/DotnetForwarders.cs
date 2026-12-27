using System.Reflection.Metadata;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed class DotnetForwarders(string library = null)
{
    readonly Dictionary<(string Assembly, string Namespace, string Name), string> destinations = [];

    public void Add(MetadataReader reader, string assembly)
    {
        foreach (ExportedTypeHandle handle in reader.ExportedTypes)
        {
            ExportedType type = reader.GetExportedType(handle);
            if (!type.IsForwarder || type.Implementation.Kind != HandleKind.AssemblyReference) continue;
            string target = reader.GetAssemblyReference((AssemblyReferenceHandle)type.Implementation).GetAssemblyName().FullName;
            string space = reader.GetString(type.Namespace);
            string name = reader.GetString(type.Name);
            if (!destinations.TryAdd((assembly, space, name), target) && destinations[(assembly, space, name)] != target)
                throw new CompilationException($"Conflicting type forwarders for {space}.{name} in {assembly}");
        }
    }

    // A nested type moves with its enclosing type. Only the outer type
    // has an assembly reference in the ExportedType table.
    string Destination(string assembly, string space, string name)
    {
        int nested = name.IndexOf('+');
        if (nested >= 0) name = name[..nested];
        int hops = 0;
        while (destinations.TryGetValue((assembly, space, name), out string next))
        {
            if (++hops > destinations.Count)
                throw new CompilationException($"Type forwarding cycle for {space}.{name} in {assembly}");
            assembly = next;
        }
        return assembly;
    }

    public MlirClrType Resolve(MlirClrType type)
    {
        string target = Destination(type.Assembly, type.Namespace, type.Name);
        return target == type.Assembly ? type : type with { Assembly = target };
    }

    public bool Includes(string assembly, string space, string name) =>
        library == null || assembly == library || Destination(library, space, name) == assembly;
}
