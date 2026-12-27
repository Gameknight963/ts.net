using Tsnet.Mlir;

namespace Tsnet.Compiler;

// Type references from metadata and the frontend must share the same ID.
// Only definitions get declaration slots in the TypeScript frontend.
internal sealed class DotnetTypeInstances
{
    readonly MlirClrType[] types;
    readonly Dictionary<(int Definition, string Arguments), int> ids = [];
    readonly List<(int Definition, string[] Arguments, bool Unmanaged)> added = [];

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
            MlirClrType type = types[definition - 1];
            bool unmanaged = type.IsUnmanaged || type.UnmanagedSlots != null &&
                type.UnmanagedSlots.All(slot => Pointer(arguments[slot]) != null);
            added.Add((definition, arguments, unmanaged));
            ids.Add(key, id = types.Length + added.Count);
        }
        return types[definition - 1].OwnerName(id);
    }

    public bool ByRefLike(string signature) => MlirClrType.StructIndex(signature) is > 0 and int id && At(id).IsByRefLike;

    public string Pointer(string element)
    {
        int id = MlirClrType.StructIndex(element);
        if (id == 0) return MlirClrType.Pointer(element, types);
        return At(id).IsUnmanaged ? MlirClrType.StructPointer(id) : null;
    }

    // Keep the original signature for the CLR member reference. MLIR needs
    // the types at this particular call, including arguments inside arrays.
    public MlirClrCall Bind(MlirClrCall call)
    {
        if (call.TypeArguments == null && call.Arguments.Length == 0) return call;
        Dictionary<string, string> resolved = [];
        Resolve(call.Definition.Result, call.TypeArguments, call.Arguments, resolved);
        foreach (MlirExportParameter parameter in call.Definition.Parameters)
            Resolve(parameter.Type, call.TypeArguments, call.Arguments, resolved);
        if (call.Definition.Bounds != null)
            foreach (int[] bounds in call.Definition.Bounds)
                foreach (int bound in bounds)
                    Resolve(MlirClrType.StorageName(bound), call.TypeArguments, call.Arguments, resolved);
        return call with { ResolvedTypes = resolved };
    }

    public MlirClrCall DelegateSignature(int index, DotnetReference[] references)
    {
        MlirClrType type = At(index);
        string owner = MlirClrType.StorageName(type.Definition == 0 ? index : type.Definition);
        DotnetReference invoke = references.FirstOrDefault(m =>
            m.DelegateInvoke && m.ClassType == owner && m.Defaults == null);
        if (invoke == null) throw new CompilationException($"Missing Invoke signature for {type.Name}");
        return Bind(new(invoke.Method, [], null, TypeArguments: type.TypeArguments));
    }

    public static bool MatchesDelegate(MlirClrCall expected, MlirClrCall call) =>
        call.Resolve(call.Definition.Result) == expected.Resolve(expected.Definition.Result) &&
        call.Definition.ReadOnlyReturn == expected.Definition.ReadOnlyReturn &&
        call.Definition.Parameters.Select(p => (call.Resolve(p.Type), p.Direction)).SequenceEqual(
            expected.Definition.Parameters.Select(p => (expected.Resolve(p.Type), p.Direction)));

    MlirClrType At(int id)
    {
        if (id <= types.Length) return types[id - 1];
        (int definition, string[] arguments, bool unmanaged) = added[id - types.Length - 1];
        return types[definition - 1] with { Definition = definition, TypeArguments = arguments, IsUnmanaged = unmanaged };
    }

    string Resolve(string signature, string[] owner, string[] method, Dictionary<string, string> resolved)
    {
        return Substitute(signature);

        string Substitute(string type)
        {
            if (resolved.TryGetValue(type, out string previous)) return previous;
            string result = type;
            if (type.StartsWith("!clr.t", StringComparison.Ordinal) || type.StartsWith("!clr.m", StringComparison.Ordinal))
            {
                string[] arguments = type[5] == 't' ? owner : method;
                if (arguments == null || !int.TryParse(type.AsSpan(6), out int position) ||
                    position < 0 || position >= arguments.Length)
                    throw new CompilationException("Invalid CLR generic parameter");
                result = arguments[position];
            }
            else if (MlirClrType.PointerElement(type) is string pointee)
                result = Pointer(Substitute(pointee)) ?? throw new CompilationException("Ptr requires an unmanaged element type");
            else if (MlirClrType.ReferenceElement(type) is string element)
                result = MlirClrType.Reference(Substitute(MlirClrType.ArrayElementSignature(element)));
            else if (type.StartsWith("memref<?x", StringComparison.Ordinal))
            {
                int rank = Math.Max(1, MlirClrType.RectangularRank(type));
                string item = MlirClrType.ArrayElementSignature(type[(7 + 2 * rank)..^1]);
                result = MlirClrType.Rectangular(Substitute(item), rank);
            }
            else if (Math.Max(MlirClrType.ImportIndex(type), MlirClrType.StructIndex(type)) is > 0 and int id &&
                At(id) is { Definition: > 0 } instance)
                result = Construct(instance.Definition, instance.TypeArguments.Select(Substitute).ToArray());
            resolved.Add(type, result);
            return result;
        }
    }

    public int DeclaringType(IEnumerable<int> receivers, int definition)
    {
        int owner = 0;
        foreach (int id in receivers.SelectMany(receiver => MlirClrType.Hierarchy(types, receiver, types[definition - 1].IsInterface)).Distinct())
        {
            MlirClrType type = types[id - 1];
            if (type.Definition != definition) continue;
            if (owner != 0)
                throw new CompilationException($"Ambiguous CLR interface {type.Name}. Use an explicitly typed interface variable.");
            owner = id;
        }
        return owner != 0 ? owner : throw new CompilationException($"Missing CLR type arguments for {types[definition - 1].Name}");
    }

    // Field signatures remain open in metadata. Only layout checks substitute
    // the arguments of each constructed value type, including nested fields.
    public void ValidateStructFields(int start)
    {
        HashSet<int> active = [];
        Dictionary<int, bool> complete = [];
        for (int i = start; i < types.Length; i++)
            if (types[i].IsStruct)
                types[i] = types[i] with { IsUnmanaged = Visit(i + 1) };

        bool Visit(int id)
        {
            if (complete.TryGetValue(id, out bool known)) return known;
            MlirClrType type = At(id);
            if (!active.Add(id)) throw new CompilationException($"Recursive CLR struct layout for {type.Name}");
            if (active.Count > 128) throw new CompilationException("CLR struct layout is nested too deeply");
            bool unmanaged = true;
            if (type.DeclaredFields != null)
            {
                Dictionary<string, string> resolved = [];
                foreach (MlirFieldExport field in type.DeclaredFields.Values)
                {
                    string storage = type.TypeArguments == null ? field.Type : Resolve(field.Type, type.TypeArguments, [], resolved);
                    int nested = MlirClrType.StructIndex(storage);
                    unmanaged &= nested != 0 ? Visit(nested) : MlirClrType.Pointer(storage, types) != null;
                }
            }
            else if (type.UnmanagedSlots != null && type.TypeArguments != null)
            {
                foreach (int slot in type.UnmanagedSlots)
                {
                    string argument = type.TypeArguments[slot];
                    int nested = MlirClrType.StructIndex(argument);
                    unmanaged &= nested != 0 ? Visit(nested) : MlirClrType.Pointer(argument, types) != null;
                }
            }
            else
            {
                // Imported value types may store their arguments inline.
                foreach (string argument in type.TypeArguments ?? [])
                    if (MlirClrType.StructIndex(argument) is > 0 and int nested) Visit(nested);
                unmanaged = type.IsUnmanaged;
            }
            active.Remove(id);
            unmanaged &= !type.IsByRefLike;
            complete.Add(id, unmanaged);
            return unmanaged;
        }
    }

    public MlirClrType[] SignatureTypes()
    {
        if (added.Count == 0) return types;
        MlirClrType[] result = new MlirClrType[types.Length + added.Count];
        types.CopyTo(result, 0);
        for (int i = types.Length; i < result.Length; i++) result[i] = At(i + 1);
        return result;
    }

    public MlirClrType[] All()
    {
        if (added.Count == 0) return types;
        // Close only actual supertypes. Expanding all nested arguments too
        // can create infinitely many types for D<T> : B<D<Box<T>>>.
        Dictionary<int, MlirClrType> closed = [];
        HashSet<int> path = [];
        int end = types.Length + added.Count;
        for (int id = types.Length + 1; id <= end; id++) Close(id);
        MlirClrType[] result = new MlirClrType[types.Length + added.Count];
        types.CopyTo(result, 0);
        for (int id = types.Length + 1; id <= result.Length; id++)
            result[id - 1] = closed.TryGetValue(id, out MlirClrType type) ? type : At(id);
        return result;

        void Close(int id)
        {
            if (closed.ContainsKey(id)) return;
            MlirClrType instance = At(id);
            if (instance.Definition == 0) return;
            if (!path.Add(instance.Definition) || path.Count > 256)
                throw new CompilationException("Circular or excessively deep CLR inheritance");
            MlirClrType definition = types[instance.Definition - 1];
            Dictionary<string, string> resolved = [];
            int Parent(int parent)
            {
                if (parent == 0 || At(parent).Definition == 0) return parent;
                string signature = Resolve(MlirClrType.StorageName(parent), instance.TypeArguments, [], resolved);
                int target = MlirClrType.ImportIndex(signature);
                Close(target);
                return target;
            }
            closed.Add(id, instance with
            {
                ParameterBounds = definition.ParameterBounds?.Select(bounds => bounds.Select(bound =>
                    Resolve(bound, instance.TypeArguments, [], resolved)).ToArray()).ToArray(),
                BaseType = Parent(definition.BaseType),
                Interfaces = definition.Interfaces?.Select(Parent).Distinct().ToArray()
            });
            path.Remove(instance.Definition);
        }
    }
}
