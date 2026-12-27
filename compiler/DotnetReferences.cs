using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial record DotnetReference(string Assembly, MlirMethodExport Method, ClrMember Member, string ClassType = null,
    bool StaticAccessor = false, object Literal = null, object[] Defaults = null, bool Indexer = false)
{
    // A signature may need to appear on a derived declaration while the
    // actual MemberRef still belongs to its base class or interface.
    string DeclarationOwner { get; init; }
    string DeclarationNamespace { get; init; }
    string[] DeclaringArguments { get; init; }
    string[] DeclaringNames { get; init; }
    internal string ConversionName { get; init; }
    internal MlirMethodExport TypeFromHandle { get; init; }
    internal ClrObjectConversion ObjectConversion { get; init; }
    string ExposedName => ConversionName ?? Method.Method;
    internal string RestElement { get; init; }
    internal string VolatileAssembly { get; init; }
    internal string InitOnlyAssembly { get; init; }
    internal string ReadOnlyReturnAssembly { get; init; }
    internal bool ReadOnlyField { get; init; }
    internal int LocalBody { get; init; }
    internal bool DelegateInvoke { get; init; }
    internal Dictionary<int, DotnetReference[]> ImplicitArguments { get; init; }
    internal bool Virtual { get; init; }
    internal bool ReusesSlot { get; init; }
    internal bool Overridable { get; init; }
    internal bool DeclaredHere => DeclarationOwner == null && Defaults == null;
    internal bool AbstractMember { get; init; }
    internal bool ZeroInitialize { get; init; }
    internal bool SetsRequiredMembers { get; init; }
    internal Dictionary<string, DotnetReference> Initializers { get; init; }
    internal HashSet<string> RequiredNames { get; init; }
    internal enum CallerKind { Line, File, Member, Expression }
    internal sealed record CallerInfo(CallerKind Kind, int Argument = -1, object Fallback = null);

    internal static DotnetReference ArrayMethod(string array, string name)
    {
        int rank = MlirClrType.RectangularRank(array);
        if (rank < 2) throw new CompilationException("Invalid CLR rectangular array");
        string element = MlirClrType.ArrayElementSignature(array[(7 + 2 * rank)..^1]);
        List<MlirExportParameter> parameters = [];
        for (int i = 0; i < (name == "GetLength" ? 1 : rank); i++) parameters.Add(new("index" + i, "i32"));
        if (name == "Set") parameters.Add(new("value", element));
        string result = name == "Get" ? element : name == "Set" ? "void" : "i32";
        return new("System.Runtime", new("", array, name, parameters.ToArray(), result, []), ClrMember.Method, array);
    }
    sealed record GenericBound(GenericParameterAttributes Flags, int[] Bases);
    GenericBound[] Bounds { get; init; }
    internal bool HasSpecialConstraints => Bounds?.Any(b => b.Flags != 0) == true;
    bool RequireRestArgument { get; init; }
    string[] OverloadParameters { get; init; }

    public static DotnetReference[] Read(IReadOnlyDictionary<string, string> paths, out MlirClrType[] classes, DotnetForwarders forwarders = null, ImportDiagnostics diagnostics = null)
    {
        forwarders ??= new();
        // Aliases belong to TypeScript declarations only. Signature decoding
        // and emitted references use the full CLR assembly identity.
        Dictionary<string, (string Identity, string Path)> assemblies = new(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, string> aliases = [];
        foreach ((string path, string alias) in paths)
        {
            AssemblyName assembly = AssemblyName.GetAssemblyName(path);
            if (assemblies.TryGetValue(assembly.Name, out (string Identity, string Path) previous))
                throw new CompilationException($"Conflicting .NET assemblies: {previous.Identity} ({previous.Path}) and {assembly.FullName} ({path})");
            assemblies.Add(assembly.Name, (assembly.FullName, path));
            if (alias != null) aliases.Add(assembly.FullName, "@" + alias);
        }
        string Project(string assembly, string space) => aliases.TryGetValue(assembly, out string prefix)
            ? space.Length == 0 ? prefix : prefix + "." + space : space;
        string[] files = paths.Keys.ToArray();
        Dictionary<MlirClrType, List<LayoutField>> dependencies = [];
        classes = files.SelectMany(path => Classes(path, dependencies, forwarders)).ToArray();
        Dictionary<MlirClrType, int> ids = new();
        for (int i = 0; i < classes.Length; i++) ids.Add(classes[i] with { EnumUnderlying = null, IsStruct = false, IsByRefLike = false }, i + 1);
        CheckUnmanagedFields(dependencies, ids, classes, forwarders);
        int objectId = Array.FindIndex(classes, type => type is { Namespace: "System", Name: "Object" } &&
            FrameworkAssembly(type.Assembly)) + 1;
        // ELEMENT_TYPE_OBJECT has no TypeRef. Keep the signature usable
        // even when the caller did not request the framework's members.
        if (objectId == 0 && files.Length > 0)
        {
            classes = [.. classes, new("System.Runtime", "System", "Object")];
            objectId = classes.Length;
        }
        if (objectId > 0) classes[objectId - 1] = classes[objectId - 1] with { IsSystemObject = true };
        MlirClrType[] definitions = classes;
        DotnetTypeInstances instances = new(definitions);
        Dictionary<int, HashSet<string>> requirements = [];
        List<(string Scalar, int Contract)> implementations = [];
        DotnetReference[] members = files.SelectMany(path => Methods(path, ids, definitions, requirements, instances, implementations, forwarders, objectId, diagnostics, aliases)).ToArray();
        Dictionary<string, string> owners = [];
        void Register(string name, string assembly)
        {
            if (!owners.TryAdd(name, assembly) && owners[name] != assembly)
                throw new CompilationException($"Ambiguous CLR type {name} in {owners[name]} and {assembly}. Use --reference ALIAS=FILE to distinguish the assemblies.");
        }
        for (int i = 0; i < classes.Length; i++)
        {
            MlirClrType type = classes[i];
            string space = Project(type.Assembly, type.Namespace);
            Register(Qualify(space, type.Name), type.Assembly);
            if (space != type.Namespace) classes[i] = type with { DeclarationNamespace = space };
        }
        for (int i = 0; i < members.Length; i++)
        {
            DotnetReference member = members[i];
            string space = Project(member.Assembly, member.Method.Namespace);
            if (space != member.Method.Namespace) members[i] = member with { DeclarationNamespace = space };
        }
        HashSet<string> reserved = classes.Where(t => t.Arity == 0).Select(t => Qualify(t.ImportNamespace, t.Name)).ToHashSet();
        reserved.UnionWith(members.Select(member => member.Owner));
        reserved.UnionWith(members.Where(m => m.Member == ClrMember.Static).Select(m => m.Owner + "." + m.ExposedName));
        foreach (int i in Enumerable.Range(0, definitions.Length).Where(i => definitions[i].Arity != 0)
            .OrderBy(i => definitions[i].Arity).ThenBy(i => definitions[i].Name, StringComparer.Ordinal))
        {
            MlirClrType type = classes[i];
            string leaf = type.Name[..type.Name.LastIndexOf('`')];
            if (!reserved.Add(Qualify(type.ImportNamespace, leaf)))
            {
                leaf += "_" + type.Arity;
                while (!reserved.Add(Qualify(type.ImportNamespace, leaf))) leaf += "_";
            }
            classes[i] = type with { DeclarationName = leaf };
        }
        classes = instances.All();
        MlirClrType[] classesForContracts = classes;
        foreach (IGrouping<int, (string Scalar, int Contract)> group in implementations.GroupBy(pair =>
            classesForContracts[pair.Contract - 1].Definition is > 0 and int id ? id : pair.Contract))
            classes[group.Key - 1] = classes[group.Key - 1] with { ScalarImplementations = group.ToArray() };
        NameConversions(members, classes);
        DotnetReference[] methods = WithInitializers(members, classes, requirements)
            .GroupBy(m => (m.Owner, m.Member, m.ExactSignature))
            .Select(group => group.Any(m => m.Defaults == null) ? group.Where(m => m.Defaults == null) : group)
            .Where(group =>
            {
                if (group.Count() == 1) return true;
                diagnostics?.Ambiguous(group);
                return false;
            }).Select(group => group.Single())
            .OrderBy(m => MlirClrType.ImportIndex(m.ClassType))
            // Later ambient module declarations have priority. Class overloads
            // within a single declaration are resolved in source order.
            .ThenBy(m => m.Member == ClrMember.Static ? m.RestElement == null : m.RestElement != null).ToArray();
        // With no trailing values, two rest overloads with the same fixed
        // prefix cannot be distinguished by their element type.
        foreach (IGrouping<(string, ClrMember, MethodSignature), int> group in Enumerable.Range(0, methods.Length)
            .Where(i => methods[i].RestElement != null)
            .GroupBy(i => (methods[i].Owner, methods[i].Member, methods[i].FixedSignature)))
        {
            if (group.Count() < 2) continue;
            foreach (int index in group) methods[index] = methods[index] with { RequireRestArgument = true };
        }
        DotnetReference[] declarations = IncludeInheritedOverloads(methods, classes)
            .GroupBy(m => (m.Owner, m.Member, m.Signature)).SelectMany(DeclareOverloads).ToArray();
        PreferNonGenericOverloads(declarations);
        // Different value types put the setters into separate overload groups.
        // They still have to use the same key constraints as their getters.
        Dictionary<(string, string), string> keys = [];
        foreach (DotnetReference getter in declarations)
            if (getter.Indexer && getter.Method.Method == "get_Item" && getter.OverloadParameters is [string key])
                keys[(getter.Owner, getter.Method.Parameters[0].Type)] = key;
        for (int i = 0; i < declarations.Length; i++)
        {
            DotnetReference setter = declarations[i];
            if (setter.Indexer && setter.Method.Method == "set_Item" && setter.Method.Parameters.Length == 2 &&
                keys.TryGetValue((setter.Owner, setter.Method.Parameters[0].Type), out string key))
                declarations[i] = setter with { OverloadParameters = [key, null] };
        }
        AddImplicitArguments(declarations, classes);
        if (objectId > 0)
        {
            string assembly = classes[objectId - 1].Assembly;
            string storage = MlirClrType.StorageName(objectId);
            declarations = [
                new(assembly, new("", "", "box", [new("value", "!clr.m0")], storage, ["T"]), ClrMember.Static)
                    { ObjectConversion = ClrObjectConversion.Box },
                new(assembly, new("", "", "cast", [new("value", storage)], "!clr.m0", ["T"]), ClrMember.Static)
                    { ObjectConversion = ClrObjectConversion.Cast },
                .. declarations];
        }
        foreach (DotnetReference reference in declarations)
        {
            if (reference.Member != ClrMember.Static ||
                reference.Method is not { Namespace: "System", Type: "Type", Method: "GetTypeFromHandle",
                    Parameters: [MlirExportParameter parameter], GenericParameters: [] } method ||
                !FrameworkAssembly(reference.Assembly) ||
                MlirClrType.ImportIndex(method.Result) == 0 || MlirClrType.StructIndex(parameter.Type) == 0) continue;
            MlirClrType result = classes[MlirClrType.ImportIndex(method.Result) - 1];
            MlirClrType handle = classes[MlirClrType.StructIndex(parameter.Type) - 1];
            if (result is { Namespace: "System", Name: "Type" } && handle is { Namespace: "System", Name: "RuntimeTypeHandle" } &&
                FrameworkAssembly(result.Assembly) && FrameworkAssembly(handle.Assembly))
                return [new(reference.Assembly, new("", "", "typeOf", [], method.Result, ["T"]), ClrMember.Static)
                    { TypeFromHandle = method }, .. declarations];
        }
        return declarations;
    }

    // Widen the TypeScript parameter only. CLR signatures, delegates, and
    // overload resolution must continue to use the real parameter type.
    static void AddImplicitArguments(DotnetReference[] methods, MlirClrType[] types)
    {
        bool Eligible(DotnetReference method)
        {
            if (method.Member != ClrMember.Static || !method.Method.Operator ||
                method.Method.Method != "op_Implicit" || method.Method.GenericParameters.Length != 0 ||
                method.Method.Parameters is not [MlirExportParameter input] || method.Defaults != null) return false;
            int source = Math.Max(MlirClrType.ImportIndex(input.Type), MlirClrType.StructIndex(input.Type));
            int target = Math.Max(MlirClrType.ImportIndex(method.Method.Result), MlirClrType.StructIndex(method.Method.Result));
            if (target <= 0 || types[target - 1].Arity != 0 || types[target - 1].IsInterface ||
                source <= 0 && input.Type is not ("i32" or "f64" or "i1" or "!tsnet.string") ||
                source > 0 && (types[source - 1].Arity != 0 || types[source - 1].IsInterface)) return false;
            return DeclaredBy(target) || source > 0 && DeclaredBy(source);

            bool DeclaredBy(int index) => types[index - 1].Assembly == method.Assembly &&
                Qualify(types[index - 1].ImportNamespace, types[index - 1].Name) == method.Owner;
        }
        ILookup<string, DotnetReference> operators = methods.Where(Eligible).ToLookup(m => m.Method.Result);
        if (operators.Count == 0) return;
        foreach (IGrouping<(string, ClrMember, string), int> group in Enumerable.Range(0, methods.Length)
            .GroupBy(i => (methods[i].Owner, methods[i].Member, methods[i].ExposedName)))
        foreach (int index in group)
        {
            DotnetReference method = methods[index];
            if (method.Member is not (ClrMember.Method or ClrMember.Static or ClrMember.Constructor) ||
                method.Indexer || method.DelegateInvoke || method.Method.Extension || method.RestElement != null ||
                method.Method.Method is "op_Implicit" or "op_Explicit" or "op_CheckedExplicit") continue;
            Dictionary<int, DotnetReference[]> inputs = null;
            int count = method.Method.Parameters.Length - (method.Defaults?.Length ?? 0);
            for (int i = 0; i < count; i++)
            {
                string type = method.Method.Parameters[i].Type;
                if (!operators.Contains(type)) continue;
                DotnetReference[] allowed = operators[type].Where(op =>
                    !group.Any(other => other != index && Competes(methods[other], i, op.Method.Parameters[0].Type))).ToArray();
                if (allowed.Length != 0) (inputs ??= []).Add(i, allowed);
            }
            if (inputs != null) methods[index] = method with { ImplicitArguments = inputs };

            // Keep an exact overload visible. TypeScript picks the first applicable
            // signature, so widening one must not steal calls from another.
            bool Competes(DotnetReference other, int position, string source)
            {
                int arity = other.Method.Parameters.Length - (other.Defaults?.Length ?? 0);
                if (other.RestElement == null ? count != arity : count < arity - 1) return false;
                string target = position < arity - 1 || other.RestElement == null
                    ? other.Method.Parameters[position].Type : other.RestElement;
                if (target == method.Method.Parameters[position].Type) return false;
                return target.StartsWith("!clr.t", StringComparison.Ordinal) || target.StartsWith("!clr.m", StringComparison.Ordinal) ||
                    Overlaps(target) || operators[target].Any(op => Overlaps(op.Method.Parameters[0].Type));

                bool Overlaps(string input) => source == input || Numeric(source) && Numeric(input) ||
                    MlirClrType.CanUpcast(types, MlirClrType.ImportIndex(source), MlirClrType.ImportIndex(input)) ||
                    MlirClrType.CanUpcast(types, MlirClrType.ImportIndex(input), MlirClrType.ImportIndex(source));
            }
        }
    }

    // CLR conversions can differ only by return type. TypeScript chooses
    // overloads by arguments, so give those destinations distinct names.
    static void NameConversions(DotnetReference[] members, MlirClrType[] types)
    {
        ILookup<string, DotnetReference> existing = members.ToLookup(member => member.Owner);
        foreach (IGrouping<(string Owner, string Name), int> group in Enumerable.Range(0, members.Length)
            .Where(i => members[i].Member == ClrMember.Static &&
                members[i].Method.Method is "op_Implicit" or "op_Explicit" or "op_CheckedExplicit")
            .GroupBy(i => (members[i].Owner, members[i].Method.Method)))
        {
            if (!group.GroupBy(i => members[i].ExactSignature)
                .Any(overloads => overloads.Select(i => members[i].Method.Result).Distinct().Skip(1).Any())) continue;
            (string owner, string name) = group.Key;
            HashSet<string> reserved = existing[owner].Select(member =>
                member.Member is ClrMember.Getter or ClrMember.Setter ? member.Method.Method[4..] : member.Method.Method).ToHashSet();
            foreach (MlirClrType type in types)
            {
                string fullName = Qualify(type.ImportNamespace, type.Name);
                if (fullName.StartsWith(owner + "+", StringComparison.Ordinal))
                    reserved.Add(fullName[(owner.Length + 1)..].Split('+')[0]);
            }
            foreach (IGrouping<string, int> destination in group.GroupBy(i => members[i].Method.Result)
                .OrderBy(result => Destination(result.Key), StringComparer.Ordinal))
            {
                string full = Destination(destination.Key);
                string alias = name + "To" + full[(full.LastIndexOf('.') + 1)..];
                if (!reserved.Add(alias))
                {
                    string stem = name + "To" + full.Replace('.', '_');
                    alias = stem;
                    for (int suffix = 2; !reserved.Add(alias); suffix++) alias = stem + suffix;
                }
                foreach (int i in destination) members[i] = members[i] with { ConversionName = alias };
            }
        }

        string Destination(string type)
        {
            if (type.StartsWith("memref<?x", StringComparison.Ordinal))
            {
                int rank = Math.Max(1, MlirClrType.RectangularRank(type));
                return Destination(MlirClrType.ArrayElementSignature(type[(7 + 2 * rank)..^1])) + "Array" + (rank == 1 ? "" : rank.ToString());
            }
            if (MlirClrType.PointerElement(type) is string element) return Destination(element) + "Pointer";
            int id = Math.Max(MlirClrType.StructIndex(type), MlirClrType.ImportIndex(type));
            if (id > 0 || MlirClrType.EnumIndex(type, out id))
            {
                MlirClrType target = types[id - 1];
                string name = target.Name;
                if (target.TypeArguments != null)
                    name = name[..name.LastIndexOf('`')] + string.Join("And", target.TypeArguments
                        .Select(Destination).Select(argument => argument[(argument.LastIndexOf('.') + 1)..]));
                return Qualify(target.Namespace, name).Replace('+', '.');
            }
            return "System." + (type switch
            {
                "i32" => "Int32", "uint" => "UInt32", "i64" => "Int64", "ui64" => "UInt64",
                "f64" => "Double", "float" => "Single", "i1" => "Boolean", "!tsnet.string" => "String",
                "byte" => "Byte", "sbyte" => "SByte", "short" => "Int16", "ushort" => "UInt16",
                "char" => "Char", "nint" => "IntPtr", "nuint" => "UIntPtr", _ => "Value"
            });
        }
    }

    // Ordinary number accepts all numeric annotations. When a call's result
    // depends on the choice, also give the TypeScript checker enough information
    // to select the exact overload before checking the surrounding expression.
    static IEnumerable<DotnetReference> WithInitializers(DotnetReference[] members, MlirClrType[] types,
        Dictionary<int, HashSet<string>> requirements)
    {
        ILookup<string, DotnetReference> writes = members.Where(m => !m.StaticAccessor && m.Method.Access == MethodAttributes.Public &&
            m.Member is ClrMember.Setter or ClrMember.FieldSet).ToLookup(m => m.ClassType);
        foreach (DotnetReference member in members)
        {
            if (member.InitOnlyAssembly != null) continue;
            if (member.Member != ClrMember.Constructor)
            {
                yield return member;
                continue;
            }
            Dictionary<string, DotnetReference> setters = [];
            HashSet<string> required = [];
            HashSet<int> visited = [];
            for (int id = Math.Max(MlirClrType.ImportIndex(member.ClassType), MlirClrType.StructIndex(member.ClassType)); id > 0 && visited.Add(id); id = types[id - 1].BaseType)
            {
                int definition = types[id - 1].Definition is > 0 and int parent ? parent : id;
                if (requirements.TryGetValue(definition, out HashSet<string> names)) required.UnionWith(names);
                foreach (DotnetReference write in writes[types[id - 1].OwnerName(definition)])
                    setters.TryAdd(write.Member == ClrMember.Setter ? write.Method.Method[4..] : write.Method.Method,
                        write with { DeclaringArguments = types[id - 1].TypeArguments });
            }
            if (required.Count == 0 && setters.Values.All(s => s.InitOnlyAssembly == null))
                yield return member;
            else
            {
                if (member.SetsRequiredMembers) required.Clear();
                if (required.IsSubsetOf(setters.Keys))
                    yield return member with { Initializers = setters, RequiredNames = required };
            }
        }
    }

    static void PreferNonGenericOverloads(DotnetReference[] declarations)
    {
        // A return type alone cannot supply a CLR type argument. Keep explicit
        // generic calls available without letting them hide a positional match.
        // TypeScript prefers later ambient module declarations but earlier class members.
        IEnumerable<IEnumerable<int>> groups = Enumerable.Range(0, declarations.Length)
            .Where(i => declarations[i].Member is ClrMember.Static or ClrMember.Method)
            .GroupBy(i =>
            {
                DotnetReference member = declarations[i];
                return (member.Owner, member.Member, member.ExactSignature with { Arity = 0 }, member.RestElement != null);
            });
        foreach (IEnumerable<int> group in groups)
        {
            if (group.Count() < 2 || !group.Any(i => declarations[i].Method.GenericParameters.Length > 0) ||
                !group.Any(i => declarations[i].Method.GenericParameters.Length == 0)) continue;
            bool module = declarations[group.First()].Member == ClrMember.Static;
            DotnetReference[] ordered = group.Select(i => declarations[i])
                .OrderBy(member => module ? member.Method.GenericParameters.Length == 0 : member.Method.GenericParameters.Length != 0)
                .ToArray();
            int next = 0;
            foreach (int i in group) declarations[i] = ordered[next++];
        }
    }

    static IEnumerable<DotnetReference> DeclareOverloads(IEnumerable<DotnetReference> group)
    {
        DotnetReference[] methods = group.ToArray();
        if (methods.Length == 1 || methods.All(m => m.Method.Result == methods[0].Method.Result))
            return methods;
        int count = methods[0].VisibleParameters.Count();
        string[][] parameters = methods.Select(m => m.VisibleParameters.Select(p =>
            m.RestElement != null && p == m.Method.Parameters[^1] ? m.RestElement : p.Type).ToArray()).ToArray();
        string[][] declarations = methods.Select(_ => new string[count]).ToArray();
        int[] priority = new int[methods.Length];
        for (int p = 0; p < count; p++)
        {
            string[] choices = parameters.Select(types => types[p]).Distinct().ToArray();
            if (choices.Length < 2 || !choices.All(Numeric)) continue;
            for (int i = 0; i < methods.Length; i++)
            {
                string target = parameters[i][p];
                if (target == "f64") priority[i]++;
                IEnumerable<string> excluded = NumericTypes.Where(input => !Converts(input, target) ||
                    choices.Any(other => other != target && Converts(input, other) && BetterTarget(other, target)));
                declarations[i][p] = $"import(\"dotnet\").Overload<{Alias(target)}, {string.Join(" | ", excluded.Select(Alias))}>";
            }
        }
        // Later declarations win across merged ambient modules.
        return Enumerable.Range(0, methods.Length)
            .OrderBy(i => methods[i].Member == ClrMember.Static ? priority[i] : -priority[i])
            .Select(i => methods[i] with { OverloadParameters = declarations[i] });

        static string Alias(string type) => type switch { "i32" => "\"int\"", "f64" => "\"double\"", _ => $"\"{type}\"" };
    }

    IEnumerable<MlirExportParameter> VisibleParameters => Method.Parameters.Take(Method.Parameters.Length - (Defaults?.Length ?? 0));

    readonly record struct MethodSignature(string Name, int Arity, string Inputs);
    MethodSignature FixedSignature => SignatureOf(VisibleParameters.SkipLast(1));
    MethodSignature Signature => SignatureOf(VisibleParameters);
    MethodSignature ExactSignature => new(ExposedName, Method.GenericParameters.Length,
        string.Join(",", VisibleParameters.Select(p => p.Type)));
    static readonly string[] NumericTypes = ["byte", "sbyte", "short", "ushort", "char", "i32", "uint", "float", "f64"];
    static bool Numeric(string type) => NumericTypes.Contains(type);
    static bool Converts(string from, string to) => from == to ||
        to == "f64" && Numeric(from) || to == "float" && from != "f64" && Numeric(from) ||
        to == "i32" && from is "byte" or "sbyte" or "short" or "ushort" or "char" ||
        to == "uint" && from is "byte" or "ushort" or "char" ||
        to == "short" && from is "byte" or "sbyte" || to == "ushort" && from is "byte" or "char";

    static bool BetterTarget(string left, string right) => Converts(left, right) || left == "i32" && right == "uint";

    internal static void ResolveOverloads(Compiler compiler, Dictionary<int, string> argumentTypes, Dictionary<int, int> callerClasses,
        Dictionary<int, int[]> delegateOverloads)
    {
        DotnetReference[] methods = compiler.DotnetReferences;
        DotnetTypeInstances instances = delegateOverloads.Count == 0 ? null : new(compiler.DotnetClasses);
        Dictionary<int, int[]> alternatives = [];
        Dictionary<string, int[]> indexGetters = [];
        foreach (IGrouping<(string, ClrMember, MethodSignature), int> group in Enumerable.Range(0, methods.Length)
            .GroupBy(i => (methods[i].Owner, methods[i].Member, methods[i].Signature)))
        {
            if (group.Count() < 2) continue;
            // An explicit interface implementation may have the same parameters
            // as a public member. Keep the public declaration's precedence.
            int[] candidates = group.DistinctBy(i => (methods[i].ExactSignature, methods[i].Method.Access)).ToArray();
            DotnetReference first = methods[candidates[0]];
            if (first.Indexer && first.Method.Method == "get_Item" && first.Signature.Inputs == "f64")
                indexGetters[first.Owner] = candidates;
            if (candidates.Length > 1)
                foreach (int index in group) alternatives.Add(index, candidates);
        }
        Node Get(int id) => CompilerFunctions.get_node(id, compiler);
        string Binding(int symbol) => compiler.DotnetExactSignatures.GetValueOrDefault(symbol) ??
            compiler.DotnetTypes.GetValueOrDefault(symbol, "f64");
        string Argument(int id)
        {
            Node node = Get(id);
            if (node.kind == NodeKind.Spread) return argumentTypes.GetValueOrDefault(id, "f64");
            if (node.kind == NodeKind.Assert)
                return argumentTypes.TryGetValue(id, out string type) ? type : Argument(node.left);
            if (node.kind == NodeKind.Name) return Binding(node.symbol);
            if (compiler.DotnetCalls.TryGetValue(id, out (int Reference, int Local, string[] Arguments) call))
            {
                string result = call.Reference == 0 ? Binding(call.Local) : methods[call.Reference - 1].Method.Result;
                return result.StartsWith("!clr.m", StringComparison.Ordinal) ? call.Arguments[int.Parse(result.AsSpan(6))] : result;
            }
            if (node.kind == NodeKind.Call && Get(node.left).kind == NodeKind.Name) return Binding(Get(node.left).symbol);
            if (node.kind == NodeKind.Update) return Argument(node.left);
            return "f64";
        }

        static CompilationException Inaccessible(DotnetReference member) => member.Member == ClrMember.Constructor
            ? new CompilationException($"Protected CLR constructor for {member.Owner} can only be called from a derived constructor")
            : new CompilationException($"Protected CLR member {member.Owner}.{member.Method.Method} requires a derived receiver");

        bool Accessible(int id, DotnetReference member)
        {
            if (member.Method.Access != MethodAttributes.Family) return true;
            int owner = MlirClrType.ImportIndex(member.ClassType);
            MlirClrType[] types = compiler.DotnetClasses;
            int caller = callerClasses.GetValueOrDefault(id);
            if (member.Member == ClrMember.Constructor)
                return owner != 0 && caller != 0 && (owner == caller || compiler.DotnetBaseCalls.Contains(id) && Derives(caller, owner));
            if (owner == 0 || types[owner - 1].IsExportedType) return true; // Local access was checked in the frontend.
            if (caller == 0 || !Derives(caller, owner)) return false;
            if (compiler.DotnetBaseCalls.Contains(id)) return true;
            int receiver = MlirClrType.ImportIndex(compiler.DotnetReceiverTypes.GetValueOrDefault(id));
            return Derives(receiver, caller);

            bool Derives(int source, int target) => MlirClrType.Hierarchy(types, source, false)
                .Any(index => index == target || types[index - 1].Definition == target);
        }

        // The frontend records calls before lowering their operands. Bind inner
        // results first, including the getter of a compound index assignment.
        foreach (int id in compiler.DotnetCalls.Keys.Reverse().ToArray())
        {
            (int reference, int local, string[] arguments) = compiler.DotnetCalls[id];
            // An implicit base call already targets the exact inherited signature.
            if (reference == 0 || compiler.DotnetForwardedBaseCalls.Contains(id)) continue;
            DotnetReference method = methods[reference - 1];
            Node node = Get(id);
            if (compiler.DotnetDelegates.TryGetValue(id, out string delegateType))
            {
                if (!delegateOverloads.TryGetValue(id, out int[] group))
                {
                    if (!Accessible(id, method)) throw Inaccessible(method);
                    continue;
                }
                // Method groups have no call arguments to convert. Compare the
                // actual CLR signatures after closing the owner and method.
                int index = MlirClrType.ImportIndex(delegateType);
                MlirClrCall expected = instances.DelegateSignature(index, methods);
                int receiver = MlirClrType.ImportIndex(compiler.DotnetReceiverTypes.GetValueOrDefault(id));
                int match = 0;
                foreach (int candidate in group)
                {
                    DotnetReference alternative = methods[candidate - 1];
                    if (alternative.Defaults != null || alternative.Member != method.Member ||
                        alternative.Method.GenericParameters.Length != arguments.Length || !Accessible(id, alternative)) continue;
                    int owner = MlirClrType.ImportIndex(alternative.ClassType);
                    string[] typeArguments = owner > 0 && compiler.DotnetClasses[owner - 1].Arity > 0
                        ? compiler.DotnetClasses[instances.DeclaringType([receiver], owner) - 1].TypeArguments : null;
                    MlirClrCall bound = instances.Bind(new(alternative.Method, arguments, null, TypeArguments: typeArguments));
                    if (!DotnetTypeInstances.MatchesDelegate(expected, bound)) continue;
                    if (match != 0) throw new CompilationException($"Ambiguous CLR method group {method.Method.Method}");
                    match = candidate;
                }
                if (match == 0)
                    throw new CompilationException($"Method {method.Method.Method} must match the CLR signature of {compiler.DotnetClasses[index - 1].Name}.Invoke");
                compiler.DotnetCalls[id] = (match, local, arguments);
                continue;
            }
            bool update = method.Indexer && node.kind is NodeKind.Assign or NodeKind.Update;
            bool assignment = method.Indexer && method.Method.Method == "set_Item" &&
                CompilerFunctions.is_text(CompilerFunctions.get_token(node.token, compiler).text, "=", compiler) &&
                indexGetters.ContainsKey(method.Owner);
            if (!alternatives.TryGetValue(reference - 1, out int[] candidates))
            {
                if (!update && !assignment)
                {
                    if (!Accessible(id, method))
                        throw Inaccessible(method);
                    continue;
                }
                candidates = [reference - 1];
            }
            if (candidates.Any(i => methods[i].Method.Access == MethodAttributes.Family))
            {
                candidates = candidates.Where(i => Accessible(id, methods[i])).DistinctBy(i => methods[i].ExactSignature).ToArray();
                if (candidates.Length == 0)
                    throw Inaccessible(method);
            }
            int selected;
            if (update || assignment)
            {
                // Resolve the property by its key before considering writability.
                // Otherwise an int key can silently write to a double indexer.
                int read = update ? compiler.DotnetCalls[node.left].Reference - 1 :
                    SelectNumeric(methods, indexGetters[method.Owner].Where(i => Accessible(id, methods[i])).ToArray(), [Argument(Get(node.children).next)]);
                if (read < 0) throw new CompilationException($"No unique CLR indexer for {method.Owner} in {method.Assembly}");
                DotnetReference getter = methods[read];
                selected = candidates.FirstOrDefault(i => methods[i].Method.Parameters[0].Type == getter.Method.Parameters[0].Type &&
                    methods[i].Method.Parameters[1].Type == getter.Method.Result, -1);
                if (selected < 0)
                    throw new CompilationException($"Read-only CLR indexer {method.Owner}[{getter.ExactSignature.Inputs}] in {method.Assembly}");
            }
            else
            {
                int child = node.children;
                if (method.Member == ClrMember.Method || compiler.DotnetBaseCalls.Contains(id)) child = Get(child).next;
                List<string> actual = [];
                for (; child != 0; child = Get(child).next)
                {
                    if (method.Member == ClrMember.Constructor && Get(child) is { kind: NodeKind.Object, next: 0 }) break;
                    actual.Add(Argument(child));
                }
                selected = SelectNumeric(methods, candidates, actual);
            }
            if (selected < 0)
            {
                string signatures = string.Join(", ", candidates.Select(i => $"({methods[i].ExactSignature.Inputs})"));
                throw new CompilationException($"No unique CLR overload for {method.Owner}.{method.Method.Method} in {method.Assembly}: {signatures}. Specify numeric types explicitly.");
            }
            string result = methods[selected].Method.Result;
            if (method.Method.Result != result && !(Numeric(method.Method.Result) && Numeric(result)))
                throw new CompilationException($"TypeScript and CLR overload results differ for {method.Owner}.{method.Method.Method}. Specify the argument type explicitly.");
            compiler.DotnetCalls[id] = (selected + 1, local, arguments);
        }
    }

    internal static void CheckTypeBounds(Compiler compiler, string signature, int caller,
        string[][] ownerBounds = null, int[][] methodBounds = null)
    {
        int id = Math.Max(MlirClrType.ImportIndex(signature), MlirClrType.StructIndex(signature));
        if (id == 0) return;
        MlirClrType type = compiler.DotnetClasses[id - 1];
        if (type.TypeArguments == null || type.ParameterAttributes == null && type.ParameterBounds == null) return;
        if (ownerBounds == null && compiler.DotnetMemberBodies.TryGetValue(caller, out MlirMethodExport body))
            ownerBounds = compiler.DotnetClasses[body.DeclaringType - 1].ParameterBounds;
        for (int i = 0; i < type.TypeArguments.Length; i++)
        {
            string argument = type.TypeArguments[i];
            int[] inherited = argument.StartsWith("!clr.t", StringComparison.Ordinal) && ownerBounds != null
                ? ownerBounds[int.Parse(argument.AsSpan(6))].Select(MlirClrType.ImportIndex).ToArray()
                : Inherited(compiler, caller, argument, methodBounds);
            if (SpecialFailure(compiler, argument, type.ParameterAttributes?[i] ?? 0, inherited) is string failure)
                throw new CompilationException($"{type.Name} requires {failure} for TClass{i}");
            foreach (string bound in type.ParameterBounds?[i] ?? [])
            {
                if (bound.Length == 0) throw new CompilationException($"Unresolved CLR constraint on {type.Name} parameter TClass{i}");
                if (argument == bound || Satisfies(compiler, argument, MlirClrType.ImportIndex(bound), inherited)) continue;
                throw new CompilationException($"{type.Name} requires {TypeName(bound, compiler.DotnetClasses)} for TClass{i}");
            }
        }
    }

    internal static int[] Inherited(Compiler compiler, int caller, string argument, int[][] methodBounds = null)
    {
        if (!MlirClrType.IsGenericSlot(argument)) return [];
        int position = int.Parse(argument.AsSpan(6));
        if (argument[5] == 't')
        {
            if (!compiler.DotnetMemberBodies.TryGetValue(caller, out MlirMethodExport method)) return [];
            string[][] constraints = compiler.DotnetClasses[method.DeclaringType - 1].ParameterBounds;
            return position < constraints.Length ? constraints[position].Select(MlirClrType.ImportIndex).ToArray() : [];
        }
        int[][] bounds = methodBounds ?? compiler.DotnetBounds.GetValueOrDefault(caller);
        return bounds != null && position < bounds.Length ? bounds[position] : [];
    }

    static (string Scalar, int Contract)[] ScalarImplementations(MlirClrType[] types, int parent)
    {
        if (parent == 0) return [];
        int id = types[parent - 1].Definition;
        return types[(id == 0 ? parent : id) - 1].ScalarImplementations ?? [];
    }

    static bool Satisfies(Compiler compiler, string type, int parent, int[] inherited) =>
        ScalarImplementations(compiler.DotnetClasses, parent).Contains((type, parent)) ||
        MlirClrType.CanUpcast(compiler.DotnetClasses, Math.Max(MlirClrType.ImportIndex(type), MlirClrType.StructIndex(type)), parent) ||
        inherited.Any(id => MlirClrType.CanUpcast(compiler.DotnetClasses, id, parent));

    static string SpecialFailure(Compiler compiler, string type, GenericParameterAttributes flags, int[] inherited)
    {
        if ((flags & GenericParameterAttributes.SpecialConstraintMask) == 0) return null;
        int index = MlirClrType.ImportIndex(type);
        int value = MlirClrType.StructIndex(type);
        bool scalar = Numeric(type) || type is "i1" or "i64" or "ui64" or "nint" or "nuint" ||
            value > 0 || MlirClrType.EnumIndex(type, out _);
        bool nullable = value > 0 && compiler.DotnetClasses[value - 1] is { Namespace: "System", Name: "Nullable`1" } definition &&
            definition.Assembly.Split(',')[0] is "System.Runtime" or "System.Private.CoreLib" or "mscorlib" or "netstandard";
        if (flags.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint) && (!scalar || nullable))
            return "a non-nullable value type";
        bool reference = index > 0 || type == "!tsnet.string" || type.StartsWith("memref<?x", StringComparison.Ordinal) ||
            inherited.Any(id => !compiler.DotnetClasses[id - 1].IsInterface);
        if (flags.HasFlag(GenericParameterAttributes.ReferenceTypeConstraint) && !reference)
            return "a reference type";
        if (flags.HasFlag(GenericParameterAttributes.DefaultConstructorConstraint) && !scalar)
        {
            string owner = index > 0 && compiler.DotnetClasses[index - 1].Definition is > 0 and int parent
                ? MlirClrType.StorageName(parent) : type;
            if (index == 0 || !compiler.DotnetReferences.Any(m => m.Member == ClrMember.Constructor &&
                m.ClassType == owner && m.Method.Access == MethodAttributes.Public && m.Method.Parameters.Length == 0 && m.RequiredNames is null or { Count: 0 }))
                return "a public parameterless constructor with no outstanding required members";
        }
        return null;
    }

    internal static void CheckBounds(Compiler compiler, int caller, DotnetReference import, MlirClrCall call)
    {
        MlirMethodExport method = call.Definition;
        if (call.BoundDelegate != null)
        {
            CheckTypeBounds(compiler, call.BoundDelegate, caller);
            call = call with { BoundDelegate = null };
        }
        MlirClrType[] types = compiler.DotnetClasses;
        if (call.Arguments.Any(argument => MlirClrType.ByRefLike(argument, types)) && call.TypeFromHandle == null)
            throw new CompilationException("A ref struct cannot be a generic method argument or boxed");
        // Managed inputs are checked for escape before inlining. Raw pointers
        // have no lifetime information.
        if (MlirClrType.ReferenceElement(call.Result) is string result &&
            MlirClrType.ByRefLike(MlirClrType.ArrayElementSignature(result), types))
            throw new CompilationException("Returning a ref struct by reference requires lifetime tracking");
        bool returnsSpan = MlirClrType.ByRefLike(call.Result, types);
        if (returnsSpan && call.AddressableStruct)
        {
            int receiver = MlirClrType.StructIndex(call.ReceiverParameter ?? call.Owner);
            bool copiedField = receiver != 0 && types[receiver - 1].IsByRefLike && call.Member == ClrMember.FieldGet;
            if (!copiedField && (receiver == 0 || types[receiver - 1] is not
                { Namespace: "System", Name: "Span`1" or "ReadOnlySpan`1" or "Memory`1" or "ReadOnlyMemory`1" } owner ||
                !FrameworkAssembly(owner.Assembly)))
                throw new CompilationException("A returned span could reference a temporary struct receiver");
        }
        foreach (MlirExportParameter parameter in method.Parameters)
        {
            string input = call.Resolve(parameter.Type);
            if (MlirClrType.ReferenceElement(input) is string reference &&
                MlirClrType.ByRefLike(MlirClrType.ArrayElementSignature(reference), types))
                throw new CompilationException("Passing a ref struct by reference requires lifetime tracking");
            if ((returnsSpan || call.HasReceiver && MlirClrType.ByRefLike(call.Owner, types)) &&
                MlirClrType.PointerElement(input) != null)
                throw new CompilationException("Cannot store a pointer in a ref struct");
        }
        CheckTypeBounds(compiler, call.Result, caller);
        foreach (string input in call.SignatureInputs()) CheckTypeBounds(compiler, input, caller);
        if (import?.Bounds == null && method.Bounds == null) return;
        string[] arguments = call.Arguments;
        for (int i = 0; i < arguments.Length; i++)
        {
            GenericBound bound = import?.Bounds?[i] ?? new(0, method.Bounds[i]);
            string type = arguments[i];
            int[] inherited = Inherited(compiler, caller, type);
            if (SpecialFailure(compiler, type, bound.Flags, inherited) is string failure) Reject(failure);
            foreach (int constraint in bound.Bases)
            {
                int parent = MlirClrType.ImportIndex(call.Resolve(MlirClrType.StorageName(constraint)));
                if (!Satisfies(compiler, type, parent, inherited))
                    Reject(ClassName(compiler.DotnetClasses[parent - 1], compiler.DotnetClasses));
            }

            void Reject(string requirement) => throw new CompilationException(
                $"{import?.Owner ?? method.Type}.{method.Method} in {import?.Assembly ?? "current assembly"} requires {requirement} for {method.GenericParameters[i]}");
        }
    }

    static int SelectNumeric(DotnetReference[] methods, int[] candidates, List<string> arguments)
    {
        string Parameter(int candidate, int position)
        {
            DotnetReference method = methods[candidate];
            if (method.RestElement != null && position >= method.Method.Parameters.Length - 1)
                return method.RestElement;
            return method.Method.Parameters[position].Type;
        }
        if (candidates.Length == 0) return -1;
        int[] positions = Enumerable.Range(0, arguments.Count)
            .Where(p => candidates.Any(c => Parameter(c, p) != Parameter(candidates[0], p))).ToArray();
        if (positions.Length == 0 && candidates.Length > 1) return -1;
        int[] viable = candidates.Where(c => positions.All(p => Converts(arguments[p], Parameter(c, p)))).ToArray();
        // Prefer the most specific applicable signature. A win on one
        // parameter cannot cancel a loss on another.
        return viable.FirstOrDefault(c => viable.All(other =>
            positions.All(p => BetterTarget(Parameter(c, p), Parameter(other, p)))), -1);
    }
    MethodSignature SignatureOf(IEnumerable<MlirExportParameter> parameters) => new(ExposedName, Method.GenericParameters.Length,
        string.Join(",", parameters.Select((p, index) =>
            RestElement != null && index == Method.Parameters.Length - 1
                ? "params:" + (Numeric(RestElement) ? "f64" : RestElement)
                : MlirClrType.StackType(p.Type) is "i32" or "f64" ? "f64" : p.Type)));

    // TypeScript replaces the whole overload set when a subclass declares
    // one method with the same name. Retain the other base signatures.
    static IEnumerable<DotnetReference> IncludeInheritedOverloads(DotnetReference[] methods, MlirClrType[] types)
    {
        ILookup<string, DotnetReference> groups = methods.ToLookup(m => m.ClassType);
        ILookup<int, string> extensions = methods.Where(m => m.Method.Extension && m.Method.Parameters.Length > 0)
            .Select(m => (Receiver: MlirClrType.ImportIndex(m.Method.Parameters[0].Type), m.ExposedName))
            .Where(m => m.Receiver > 0 && types[m.Receiver - 1].IsInterface)
            .ToLookup(m => types[m.Receiver - 1].Definition is > 0 and int id ? id : m.Receiver, m => m.ExposedName);
        foreach (DotnetReference method in groups[null]) yield return method;
        for (int i = 0; i < types.Length; i++)
        {
            if (types[i].Definition != 0) continue;
            string id = types[i].OwnerName(i + 1);
            // The value declaration for interface statics precedes the instance interface.
            IEnumerable<DotnetReference> declared = groups[id];
            if (types[i].IsInterface) declared = declared.OrderByDescending(m => m.StaticAccessor);
            foreach (DotnetReference method in declared) yield return method;
            if (types[i].BaseType == 0 && types[i].Interfaces is not { Length: > 0 }) continue;
            string owner = Qualify(types[i].ImportNamespace, types[i].Name);
            HashSet<string> names = groups[id].Where(m => m.Member == ClrMember.Method).Select(m => m.Method.Method).ToHashSet();
            List<DotnetReference> contracts = [];
            HashSet<string> contractProperties = [];
            HashSet<int> visited = [];
            Stack<int> pending = new(types[i].Interfaces ?? []);
            // A new overload can hide an explicit interface method inherited
            // through a base class, even when the base declares no public method.
            int ancestor = types[i].BaseType;
            for (int depth = 0; ancestor != 0 && depth < types.Length; depth++)
            {
                foreach (int inherited in types[ancestor - 1].Interfaces ?? []) pending.Push(inherited);
                ancestor = types[ancestor - 1].BaseType;
            }
            while (pending.TryPop(out int contract))
            {
                if (!visited.Add(contract)) continue;
                int definition = types[contract - 1].Definition is > 0 and int source ? source : contract;
                foreach (DotnetReference member in groups[MlirClrType.StorageName(definition)])
                {
                    if (member.Member == ClrMember.Method)
                        contracts.Add(member with { DeclaringArguments = types[contract - 1].TypeArguments,
                            DeclaringNames = ParentArgumentNames(types[i], contract, types) });
                    else if (member.Member == ClrMember.Getter && !member.StaticAccessor) contractProperties.Add(member.Method.Method[4..]);
                }
                foreach (int inherited in types[contract - 1].Interfaces ?? []) pending.Push(inherited);
            }
            HashSet<string> contractNames = contracts.Select(m => m.Method.Method).ToHashSet();
            foreach (int contract in visited)
                contractNames.UnionWith(extensions[types[contract - 1].Definition is > 0 and int source ? source : contract]);
            HashSet<string> properties = groups[id].Where(m => m.Member is ClrMember.Getter or ClrMember.Setter)
                .Select(m => m.Method.Method[4..]).ToHashSet();
            (MethodSignature, string) InheritedSignature(DotnetReference m, string[] arguments)
            {
                string Name(string type) => TypeName(type, types, arguments);
                return (new(m.ExposedName, m.Method.GenericParameters.Length,
                    string.Join(",", m.VisibleParameters.Select(p => Name(p.Type)))), Name(m.Method.Result));
            }
            // A protected method does not implement an interface. Retain the
            // public interface projection even when the signatures coincide.
            HashSet<(MethodSignature, string)> results = groups[id].Where(m => m.Method.Access == MethodAttributes.Public)
                .Select(m => InheritedSignature(m, null)).ToHashSet();
            int parent = types[i].BaseType;
            for (int depth = 0; parent != 0 && depth < types.Length; depth++)
            {
                int definition = types[parent - 1].Definition is > 0 and int source ? source : parent;
                string[] arguments = types[parent - 1].TypeArguments;
                foreach (DotnetReference method in groups[MlirClrType.StorageName(definition)])
                {
                    // A class can satisfy an interface through a more specific
                    // inherited property. Give the class declaration priority
                    // over the two distinct inherited getter signatures.
                    if (method.Member == ClrMember.Getter && !method.StaticAccessor &&
                        contractProperties.Contains(method.Method.Method[4..]) && properties.Add(method.Method.Method[4..]))
                    {
                        yield return method with { DeclarationOwner = owner, DeclaringArguments = arguments };
                        foreach (DotnetReference setter in groups[method.ClassType])
                            if (setter.Member == ClrMember.Setter && !setter.StaticAccessor &&
                                setter.Method.Method[4..] == method.Method.Method[4..])
                                yield return setter with { DeclarationOwner = owner, DeclaringArguments = arguments };
                        continue;
                    }
                    if (method.Member != ClrMember.Method ||
                        !(names.Contains(method.Method.Method) || contractNames.Contains(method.Method.Method)) ||
                        (method.Method.Access == MethodAttributes.Public
                            ? !results.Add(InheritedSignature(method, arguments))
                            : results.Contains(InheritedSignature(method, arguments)))) continue;
                    names.Add(method.Method.Method);
                    yield return method with { DeclarationOwner = owner, DeclaringArguments = arguments };
                }
                parent = types[parent - 1].BaseType;
            }
            // Explicit implementations may differ only by return type. Keep
            // the public overload first so class calls select it.
            foreach (DotnetReference method in contracts)
                if (names.Contains(method.Method.Method) && results.Add(InheritedSignature(method, method.DeclaringArguments)))
                    yield return method with { DeclarationOwner = owner };
        }
    }

    internal static void WriteDeclarations(string referenceTypes, DotnetReference[] references, MlirClrType[] classes,
        DotnetForwarders library = null)
    {
        const string marker = "// Generated by tsnetc --emit-reference-types";
        bool exists = File.Exists(referenceTypes);
        if (exists && File.ReadLines(referenceTypes).FirstOrDefault() != marker)
            throw new CompilationException("Refusing to overwrite handwritten declarations in " + referenceTypes);
        string content = string.Join(Environment.NewLine,
            Declarations(references, classes, library).Prepend(marker)) + Environment.NewLine;
        if (!exists || File.ReadAllText(referenceTypes) != content)
        {
            string directory = Path.GetDirectoryName(referenceTypes);
            Directory.CreateDirectory(directory);
            string temporary = Path.Combine(directory, Path.GetRandomFileName());
            try
            {
                File.WriteAllText(temporary, content);
                File.Move(temporary, referenceTypes, exists);
            }
            finally { File.Delete(temporary); }
        }
    }

    public static IEnumerable<string> Declarations(DotnetReference[] references, MlirClrType[] types, DotnetForwarders library = null)
    {
        ILookup<string, DotnetReference> statics = references.Where(r => r.Member == ClrMember.Static).ToLookup(r => r.Owner);
        int asyncDisposable = Array.FindIndex(types, t => t.IsInterface && t.Namespace == "System" &&
            t.Name == "IAsyncDisposable" && FrameworkAssembly(t.Assembly)) + 1;
        int disposable = Array.FindIndex(types, t => t.IsInterface && t.Namespace == "System" &&
            t.Name == "IDisposable" && FrameworkAssembly(t.Assembly)) + 1;
        ILookup<string, DotnetReference> members = references.Where(r => r.Member != ClrMember.Static).ToLookup(r => r.Owner);
        Dictionary<string, MlirClrType> classes = types.Where(t => t.Definition == 0).ToDictionary(t => Qualify(t.ImportNamespace, t.Name));
        HashSet<string> owners = new(StringComparer.Ordinal);
        // Retain the original type indices for signatures and inherited members.
        IEnumerable<DotnetReference> published = references.Where(r => library == null || library.Includes(r.Assembly, r.Method.Namespace, r.Method.Type));
        foreach (string name in published.Select(r => r.Owner).Concat(classes.Where(c => library == null || library.Includes(c.Value.Assembly, c.Value.Namespace, c.Value.Name)).Select(c => c.Key)))
        {
            string current = name;
            while (owners.Add(current))
            {
                int split = Math.Max(current.LastIndexOf('.'), current.LastIndexOf('+'));
                if (split < 0) break;
                current = current[..split];
            }
        }
        Dictionary<DotnetReference, int> constructorIds = new(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < references.Length; i++)
            if (references[i].Member == ClrMember.Constructor) constructorIds[references[i]] = i + 1;
        ILookup<string, string> nested = owners.Where(name => name.Contains('+')).ToLookup(name => name[..name.LastIndexOf('+')]);
        foreach (DotnetReference reference in published.Where(r => r.Member == ClrMember.Static))
            yield return reference.Declaration(types);
        for (int index = 0; index < types.Length; index++)
        {
            MlirClrType type = types[index];
            if (type.Definition != 0 || library != null && !library.Includes(type.Assembly, type.Namespace, type.Name)) continue;
            string owner = Qualify(type.ImportNamespace, type.Name);
            (string module, string leaf) = ImportName(type);
            yield return $"declare module \"dotnet:{module}\" {{";
            if (type.EnumUnderlying is "i64" or "ui64")
            {
                // TypeScript enum initializers cannot represent bigint values.
                yield return $"export type {leaf} = bigint & {{ readonly __enumBrand: unique symbol }};";
                yield return $"export const {leaf}: {{";
                foreach (DotnetReference member in members[owner])
                    yield return $"readonly {member.Method.Method}: {leaf};";
                yield return "}; }";
                continue;
            }
            if (type.IsEnum)
            {
                yield return $"export enum {leaf} {{";
                foreach (DotnetReference member in members[owner])
                    yield return $"{member.Method.Method} = {member.Literal},";
                yield return "} }";
                continue;
            }
            string parameters = TypeParameters(type, types);
            string ParentArguments(int id)
            {
                string[] names = ParentArgumentNames(type, id, types);
                return names == null ? TypeArguments(types[id - 1], types) : "<" + string.Join(", ", names) + ">";
            }
            string baseClass = null;
            List<string> interfaces = [];
            List<int> bases = [];
            for (int id = type.BaseType; id != 0 && bases.Count < types.Length; id = types[id - 1].BaseType)
                bases.Add(id);
            // Public properties can hide a base property or differ from an
            // explicit interface implementation. Preserve each view's getter.
            string[] HiddenProperties(IEnumerable<int> inherited)
            {
                static bool NumericIndex(DotnetReference member) => member.Indexer && member.Method.Method == "get_Item" &&
                    member.Method.Parameters.Length == 1 && Numeric(member.Method.Parameters[0].Type);
                bool CompatibleResult(string derived, string parent)
                {
                    int result = MlirClrType.ImportIndex(derived);
                    // A generic class can hide a base property with a type parameter.
                    // Its projected Omit<Base, ...> no longer carries private base members.
                    return result > 0 && types[result - 1].Definition == 0 &&
                        MlirClrType.CanUpcast(types, result, MlirClrType.ImportIndex(parent));
                }
                HashSet<string> hidden = [];
                foreach (int id in inherited)
                {
                    MlirClrType ancestor = types[id - 1];
                    string name = Qualify(ancestor.ImportNamespace, ancestor.Name);
                    foreach (DotnetReference member in members[owner])
                    {
                        // CLR overrides can relax a return's nullability, and
                        // explicit interface implementations can differ from
                        // their namesakes on the public class.
                        if (member.Member == ClrMember.Method && member.Method.NullableReturn &&
                            members[name].Any(p => p.Member == ClrMember.Method && p.ExposedName == member.ExposedName &&
                                !p.Method.NullableReturn && p.Method.Parameters.Length == member.Method.Parameters.Length))
                            hidden.Add($"\"{member.ExposedName}\"");
                        if (member.Member == ClrMember.Setter && member.Method.Parameters is [{ Nullable: true }] &&
                            members[name].Any(p => p.Member == ClrMember.Setter && p.Method.Method == member.Method.Method &&
                                p.Method.Parameters is [{ Nullable: false }]))
                            hidden.Add($"\"{member.Method.Method[4..]}\"");
                        bool indexer = NumericIndex(member);
                        if (!indexer && (member.Member is not (ClrMember.Getter or ClrMember.FieldGet) || member.StaticAccessor)) continue;
                        string getter = member.Member == ClrMember.FieldGet ? "get_" + member.Method.Method : member.Method.Method;
                        if (members[name].Any(p => (indexer ? NumericIndex(p) : p.Member == ClrMember.Getter && !p.StaticAccessor) &&
                            p.Method.Method == getter &&
                            (member.Method.Access != p.Method.Access || member.Method.NullableReturn && !p.Method.NullableReturn ||
                             TypeName(p.Method.Result, types, ancestor.TypeArguments) != TypeName(member.Method.Result, types, member.DeclaringArguments) &&
                             !CompatibleResult(member.Method.Result, p.Method.Result))))
                            hidden.Add(indexer ? "number" : $"\"{getter[4..]}\"");
                    }
                }
                return hidden.ToArray();
            }
            if (!type.IsAbstract && type.Arity == 0 && (type.IsAttributeRoot || bases.Any(id => types[id - 1].IsAttributeRoot)))
            {
                string options = AttributeOptions(index + 1, types, members);
                foreach (DotnetReference ctor in members[owner])
                {
                    if (ctor.Member != ClrMember.Constructor || !ctor.DeclaredHere ||
                        ctor.Method.Access != MethodAttributes.Public) continue;
                    string signature = ctor.Declaration(types, attributeOptions: options)["constructor".Length..^1];
                    yield return $"/** @tsnetAttribute {owner}#{constructorIds[ctor]} */";
                    yield return $"export function {leaf}{signature}: import(\"dotnet\").ClrAttribute;";
                }
            }
            if (type.BaseType != 0)
            {
                MlirClrType parent = types[type.BaseType - 1];
                (string parentModule, string parentLeaf) = ImportName(parent);
                string baseName = parentLeaf;
                if (parentModule != module)
                {
                    baseName = "__tsnetBase" + index;
                    yield return $"import {{ {parentLeaf} as {baseName} }} from \"dotnet:{parentModule}\";";
                }
                baseName += ParentArguments(type.BaseType);
                string[] hidden = HiddenProperties(bases);
                if (hidden.Length == 0) baseClass = baseName;
                else interfaces.Add($"Omit<{baseName}, {string.Join(" | ", hidden)}>");
            }
            int[] contractsById = type.Interfaces ?? [];
            foreach (int id in contractsById)
            {
                // Repeating an ancestor makes TypeScript compare inherited
                // overload sets for exact equality across multiple bases.
                // Distinct variant interfaces may have different explicit
                // implementations. Only remove an exact inherited interface.
                if (type.BaseType != 0 && MlirClrType.Hierarchy(types, type.BaseType, true).Contains(id) ||
                    contractsById.Any(other => other != id && MlirClrType.Hierarchy(types, other, true).Contains(id))) continue;
                MlirClrType contract = types[id - 1];
                string alias = $"__tsnetInterface{index}_{id}";
                (string contractModule, string contractLeaf) = ImportName(contract);
                if (contractModule == module) alias = contractLeaf;
                else yield return $"import {{ {contractLeaf} as {alias} }} from \"dotnet:{contractModule}\";";
                alias += ParentArguments(id);
                string[] hidden = HiddenProperties(MlirClrType.Hierarchy(types, id, true));
                interfaces.Add(hidden.Length == 0 ? alias : $"Omit<{alias}, {string.Join(" | ", hidden)}>");
            }
            // Keep normal class inheritance (including statics) unless a
            // shared interface brings different overloads down both paths.
            bool mergeBase = baseClass != null && interfaces.Count > 0 && contractsById.Any(id =>
                !MlirClrType.CanUpcast(types, type.BaseType, id) &&
                MlirClrType.Hierarchy(types, id, true).Any(parent => MlirClrType.CanUpcast(types, type.BaseType, parent)));
            if (mergeBase) interfaces.Insert(0, baseClass);
            string heritage = baseClass == null || mergeBase ? "" : " extends " + baseClass;
            string contracts = interfaces.Count == 0 ? "" : " extends " + string.Join(", ", interfaces);
            // TypeScript compares members of separate bases for exact equality.
            // An intersection keeps each extension's own 'this' parameter.
            if (interfaces.Count > 1)
            {
                string alias = $"__tsnetContracts{index}";
                yield return $"type {alias}{parameters} = {string.Join(" & ", interfaces)};";
                contracts = " extends " + alias + TypeParameters(type, types, declaration: false);
            }
            string dispose = null;
            if (disposable > 0 && MlirClrType.CanUpcast(types, index + 1, disposable))
                dispose = ClassName(types[disposable - 1]);
            else if (members[owner].Any(m => m.Member == ClrMember.Method && m.Method.Method == "Dispose" &&
                m.Method.Access == MethodAttributes.Public && m.Method.Parameters.Length == 0 &&
                m.Method.GenericParameters.Length == 0 && m.Method.Result == "void"))
                dispose = "this";
            bool asyncDisposal = asyncDisposable > 0 && MlirClrType.CanUpcast(types, index + 1, asyncDisposable);
            const string disposeAsync = "readonly [Symbol.asyncDispose]: () => PromiseLike<void>;";
            string disposal = dispose == null ? null : $"readonly [Symbol.dispose]: {dispose}[\"Dispose\"];";
            if (type.IsInterface)
            {
                if (statics.Contains(owner) || members[owner].Any(m => m.StaticAccessor))
                {
                    string functions = statics.Contains(owner) ? $"typeof import(\"dotnet:{owner}\") & " : "";
                    yield return $"export const {leaf}: {functions}{{";
                    foreach (DotnetReference member in members[owner].Where(m => m.StaticAccessor))
                        yield return member.Declaration(types);
                    yield return "};";
                }
                yield return $"export interface {leaf}{parameters}{contracts} {{";
                if (disposal != null) yield return disposal;
                if (asyncDisposal) yield return disposeAsync;
                if (type.Namespace == "System.Collections.Generic" && type.Name == "IEnumerable`1" && FrameworkAssembly(type.Assembly))
                    yield return $"[Symbol.iterator](this: {leaf}<TClass0>): IterableIterator<TClass0>;";
                // A TypeScript class must be able to implement the interface.
                // The CLR checker verifies identity at each actual conversion.
                yield return $"readonly __tsnetBrand{index}?: never;";
                foreach (DotnetReference member in members[owner].Where(m => !m.StaticAccessor)) yield return member.Declaration(types);
                foreach (string indexer in NumericIndices(members[owner], types)) yield return indexer;
                yield return "} }";
                continue;
            }
            if (interfaces.Count != 0) yield return $"export interface {leaf}{parameters}{contracts} {{}}";
            yield return $"export class {leaf}{parameters}{heritage} {{";
            yield return $"private __tsnetBrand{index}: never;";
            if (disposal != null) yield return disposal;
            if (asyncDisposal) yield return disposeAsync;
            // A declaration-only then signature lets the TypeScript checker
            // infer the type produced by await. CLR awaits use GetAwaiter.
            if (type.Namespace == "System.Threading.Tasks" && FrameworkAssembly(type.Assembly) &&
                type.Name is "Task" or "ValueTask" or "ValueTask`1")
            {
                string awaited = type.Name == "Task" ? "this extends { readonly Result: infer T } ? T : void" :
                    type.Name == "ValueTask" ? "void" : "TClass0";
                yield return "/** @tsnetAwait */";
                yield return type.Name == "ValueTask" ? "readonly then: PromiseLike<void>[\"then\"];" :
                    $"readonly then: (onfulfilled: (value: {awaited}) => unknown) => void;";
            }
            if (type.IsStruct) yield return "readonly __tsnetValueType: never;";
            DotnetReference invoke = members[owner].FirstOrDefault(m => m.DelegateInvoke && m.Defaults == null);
            if (invoke != null) yield return invoke.Declaration(types, delegateConstructor: true);
            else if (!members[owner].Any(m => m.Member == ClrMember.Constructor)) yield return "protected constructor(unavailable: never);";
            // TypeScript requires uniform visibility for overloads. The compiler
            // checks each candidate's real accessibility before selecting one.
            HashSet<string> publicMethods = members[owner].Where(m => m.Member is ClrMember.Method or ClrMember.Constructor &&
                m.Method.Access == MethodAttributes.Public).Select(m => m.Method.Method).ToHashSet();
            foreach (DotnetReference member in members[owner])
                yield return (member.Method.Access == MethodAttributes.Family &&
                    (member.Member is not (ClrMember.Method or ClrMember.Constructor) || !publicMethods.Contains(member.Method.Method)) ? "protected " : "") +
                    (member.StaticAccessor ? "static " : "") + member.Declaration(types);
            foreach (string indexSignature in NumericIndices(members[owner].Where(m => m.Method.Access == MethodAttributes.Public), types)) yield return indexSignature;
            foreach (string name in statics[owner].Select(s => s.ExposedName).Distinct())
            {
                IEnumerable<string> overloads = bases.Select(id => Qualify(types[id - 1].ImportNamespace, types[id - 1].Name))
                    .Prepend(owner).Where(b => statics[b].Any(m => m.ExposedName == name))
                    .Select(b => $"typeof import(\"dotnet:{b}\").{BindingName(name)}");
                yield return $"static readonly {BindingName(name)}: {string.Join(" & ", overloads)};";
            }
            foreach (string child in nested[owner])
            {
                string name = BindingName(child[(owner.Length + 1)..]);
                if (!classes.TryGetValue(child, out MlirClrType childType))
                    yield return $"static readonly {name}: typeof import(\"dotnet:{child}\");";
                else if (!childType.IsInterface || statics.Contains(child) || members[child].Any(m => m.StaticAccessor))
                    yield return $"static readonly {name}: typeof import(\"dotnet:{owner}\").{name};";
            }
            yield return "} }";
        }
        foreach (string owner in owners)
        {
            int split = Math.Max(owner.LastIndexOf('.'), owner.LastIndexOf('+'));
            if (split >= 0 && !classes.ContainsKey(owner))
                yield return $"declare module \"dotnet:{owner[..split]}\" {{ export * as {BindingName(owner[(split + 1)..])} from \"dotnet:{owner}\"; }}";
        }
        foreach (string extension in ExtensionDeclarations(references, types, library)) yield return extension;
    }

    static IEnumerable<string> ExtensionDeclarations(DotnetReference[] references, MlirClrType[] types, DotnetForwarders library)
    {
        // Aliases share the static reference ID. Keep them after all declarations
        // so they cannot renumber the signatures or imported classes.
        Dictionary<(string Module, string Name, string Signature), List<int>> aliases = [];
        ILookup<string, DotnetReference> members = references.Where(r => r.ClassType != null && !r.StaticAccessor)
            .ToLookup(r => r.Member is ClrMember.Getter or ClrMember.Setter ? r.Method.Method[4..] : r.Method.Method);
        bool Inherits(int source, int target)
        {
            if (target <= 0) return false;
            if (types[target - 1].Definition != 0) target = types[target - 1].Definition;
            return MlirClrType.Hierarchy(types, source, types[target - 1].IsInterface)
                .Any(id => id == target || types[id - 1].Definition == target);
        }
        static (int Min, int Max) ArgumentCounts(DotnetReference method, int receiver)
        {
            int count = method.VisibleParameters.Count() - receiver;
            if (method.RestElement == null) return (count, count);
            return (method.RequireRestArgument ? count : count - 1, int.MaxValue);
        }
        static string PrimitiveGroup(string type) => type switch
        {
            "!tsnet.string" => "string",
            "i1" => "boolean",
            "i64" or "ui64" or "nint" or "nuint" => "bigint",
            _ when Numeric(type) => "number",
            _ => null
        };
        bool HidesExtension(int receiver, DotnetReference extension, DotnetReference other)
        {
            int owner = MlirClrType.ImportIndex(other.ClassType);
            if (!Inherits(receiver, owner) && !Inherits(owner, receiver)) return false;
            // Interface merging adds overloads directly on the receiver. A
            // related class could hide its inherited overloads by doing this.
            if (receiver != owner || types[receiver - 1].IsInterface || other.DeclarationOwner != null ||
                other.Member != ClrMember.Method || other.Method.Access != MethodAttributes.Public) return true;
            (int min, int max) = ArgumentCounts(extension, 1);
            (int first, int last) = ArgumentCounts(other, 0);
            if (min > last || first > max) return false;
            // Compare only required, positional parameters. A single disjoint
            // pair is enough to rule out this instance overload.
            int fixedInputs = Math.Min(min - (extension.RequireRestArgument ? 1 : 0),
                first - (other.RequireRestArgument ? 1 : 0));
            for (int i = 0; i < fixedInputs; i++)
            {
                if (other.ImplicitArguments?.ContainsKey(i) == true) continue;
                string left = PrimitiveGroup(extension.Method.Parameters[i + 1].Type);
                string right = PrimitiveGroup(other.Method.Parameters[i].Type);
                if (left != null && right != null && left != right) return false;
            }
            return true;
        }
        for (int i = 0; i < references.Length; i++)
        {
            DotnetReference method = references[i];
            if (!method.Method.Extension || library != null && !library.Includes(method.Assembly, method.Method.Namespace, method.Method.Type) || !method.VisibleParameters.Any()) continue;
            string receiver = method.Method.Parameters[0].Type;
            int index = MlirClrType.ImportIndex(receiver);
            string module = null;
            string name;
            if (index > 0)
            {
                if (members[method.Method.Method].Any(other => HidesExtension(index, method, other))) continue;
                (module, name) = ImportName(types[index - 1]);
                name += TypeParameters(types[index - 1], types);
            }
            else
            {
                name = receiver switch
                {
                    "!tsnet.string" => "String", "i1" => "Boolean", _ when Numeric(receiver) => "Number",
                    _ when receiver.StartsWith("!clr.m", StringComparison.Ordinal) => "Object", _ => null
                };
                if (name == null) continue;
            }
            (string, string, string) key = (module, name, method.Declaration(types, receiverSyntax: true));
            if (!aliases.TryGetValue(key, out List<int> ids)) aliases.Add(key, ids = []);
            ids.Add(i + 1);
        }
        // Declaring an overload on a subtype hides the entire inherited set
        // in TypeScript. Merge base signatures first so the subtype wins.
        int Receiver(int id)
        {
            int index = MlirClrType.ImportIndex(references[id - 1].Method.Parameters[0].Type);
            return index > 0 && types[index - 1].Definition > 0 ? types[index - 1].Definition : index;
        }
        ILookup<string, (int Receiver, string Signature, List<int> Ids)> byMethod = aliases
            .Select(pair => (Receiver: Receiver(pair.Value[0]), pair.Key.Signature, Ids: pair.Value))
            .Where(item => item.Receiver > 0).ToLookup(item => references[item.Ids[0] - 1].ExposedName);
        // A class can inherit an instance method from its base and an unrelated
        // extension of the same name from an interface. Publish both overloads
        // on the class so TypeScript retains normal base and static inheritance.
        ILookup<string, string> projected = references.Where(m => m.DeclarationOwner != null && m.Member == ClrMember.Method)
            .ToLookup(m => m.DeclarationOwner, m => m.ExposedName);
        for (int i = 0; i < types.Length; i++)
        {
            MlirClrType type = types[i];
            if (type.Definition != 0 || type.BaseType == 0 || library != null && !library.Includes(type.Assembly, type.Namespace, type.Name)) continue;
            foreach (string method in projected[Qualify(type.ImportNamespace, type.Name)].Distinct())
                foreach ((int receiver, string signature, List<int> ids) in byMethod[method])
                {
                    if (!types[receiver - 1].IsInterface || !Inherits(i + 1, receiver)) continue;
                    (string module, string leaf) = ImportName(type);
                    yield return Alias(module, leaf + TypeParameters(type, types), signature, ids);
                }
        }
        HashSet<(int, string)> inherited = [];
        foreach (((string module, string name, string signature), List<int> ids) in aliases)
        {
            int receiver = Receiver(ids[0]);
            string method = references[ids[0] - 1].ExposedName;
            // An interface extension is not a member a class must implement.
            // Keep the exact receiver constraint on TypeScript's explicit this
            // parameter, including for classes declared in the user's program.
            if (receiver > 0 && types[receiver - 1].IsInterface)
            {
                yield return Alias(null, "Object", signature, ids);
                continue;
            }
            if (receiver > 0 && inherited.Add((receiver, method)))
                foreach ((int parent, string overload, List<int> providers) in byMethod[method])
                    if (parent != receiver && Inherits(receiver, parent))
                        yield return Alias(module, name, overload, providers);
            yield return Alias(module, name, signature, ids);

        }

        static string Alias(string module, string name, string declaration, List<int> providers)
        {
            string start = module == null ? "" : $"declare module \"dotnet:{module}\" {{ export ";
            string end = module == null ? "" : " }";
            return $"{start}interface {name} {{\n/** @tsnetExtension {string.Join(" ", providers)} */\n{declaration}\n}}{end}";
        }
    }

    static string Qualify(string space, string name) => space.Length == 0 ? name : space + "." + name;
    string Owner => DeclarationOwner ?? Qualify(DeclarationNamespace ?? Method.Namespace, Method.Type);

    internal static void CheckNullableSlots(MlirMethodExport method, MlirClrType[] types, string[][] typeBounds)
    {
        CheckNullableSlot(method.Result, method.ReturnNullability, types, typeBounds, method.Bounds);
        foreach (MlirExportParameter parameter in method.Parameters)
            CheckNullableSlot(parameter.Type, parameter.Nullability, types, typeBounds, method.Bounds);
    }

    internal static void CheckNullableSlot(string signature, byte[] flags, MlirClrType[] types, string[][] typeBounds, int[][] bounds)
    {
        if (flags is not [2, ..] || !MlirClrType.IsGenericSlot(signature)) return;
        int index = int.Parse(signature.AsSpan(6));
        if (!MlirClrType.ReferenceSlot(types, signature[5] == 'm', index, bounds, typeBounds))
            throw new CompilationException("A nullable CLR type parameter requires a base class constraint");
    }

    bool ReferenceSlot(string signature, MlirClrType[] types)
    {
        if (!MlirClrType.IsGenericSlot(signature)) return false;
        int slot = int.Parse(signature.AsSpan(6));
        if (signature[5] == 'm')
            return Bounds?[slot] is GenericBound bound && (bound.Flags.HasFlag(GenericParameterAttributes.ReferenceTypeConstraint) ||
                bound.Bases.Any(id => MlirClrType.ReferenceBound(types, id)));
        int owner = Math.Max(MlirClrType.ImportIndex(ClassType), MlirClrType.StructIndex(ClassType));
        if (owner == 0) return false;
        MlirClrType definition = types[owner - 1];
        return definition.ParameterAttributes?[slot].HasFlag(GenericParameterAttributes.ReferenceTypeConstraint) == true ||
            definition.ParameterBounds?[slot].Any(parent => MlirClrType.ReferenceBound(types, MlirClrType.ImportIndex(parent))) == true;
    }

    static string SpecialConstraint(GenericParameterAttributes flags) =>
        flags.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint) ?
            "(number | bigint | boolean | { readonly __tsnetValueType: never })" :
        flags.HasFlag(GenericParameterAttributes.ReferenceTypeConstraint) ? "(object | string)" : null;

    // Primitives have no CLR interface members in TypeScript. Include only
    // implementations reported by the referenced assemblies for this bound.
    static string ConstraintName(string signature, MlirClrType[] types, string parameter, string[] arguments = null)
    {
        string name = TypeName(signature, types, arguments);
        int id = MlirClrType.ImportIndex(signature);
        List<string> names = [name];
        foreach ((string scalar, int contract) in ScalarImplementations(types, id))
        {
            if (id != contract)
            {
                string[] expected = types[id - 1].TypeArguments;
                string[] actual = types[contract - 1].TypeArguments;
                if (expected == null || actual == null) continue;
                // Other parameters can still be open on the declaration.
                // Check all arguments exactly once a caller supplies them.
                Dictionary<string, string> values = new() { [parameter] = scalar };
                bool matches = true;
                for (int i = 0; i < expected.Length && matches; i++)
                {
                    string arg = expected[i];
                    if (arg.StartsWith("!clr.t", StringComparison.Ordinal) || arg.StartsWith("!clr.m", StringComparison.Ordinal))
                        values.TryAdd(arg, actual[i]);
                    matches = values.GetValueOrDefault(arg, arg) == actual[i];
                }
                if (!matches) continue;
            }
            names.Add(TypeName(scalar, types));
        }
        return names.Count == 1 ? name : "(" + string.Join(" | ", names) + ")";
    }

    static string TypeParameters(MlirClrType type, MlirClrType[] types, bool declaration = true)
    {
        if (type.Arity == 0) return "";
        string Parameter(int i)
        {
            string name = "TClass" + i;
            if (!declaration) return name;
            MlirClrType definition = type.Definition == 0 ? type : types[type.Definition - 1];
            List<string> bounds = [];
            if (definition.ParameterAttributes != null && SpecialConstraint(definition.ParameterAttributes[i]) is string constraint)
                bounds.Add(constraint);
            foreach (string parent in definition.ParameterBounds?[i] ?? [])
                if (parent.Length != 0) bounds.Add(ConstraintName(parent, types, "!clr.t" + i));
            return bounds.Count == 0 ? name : name + " extends " + string.Join(" & ", bounds);
        }
        return "<" + string.Join(", ", Enumerable.Range(0, type.Arity).Select(Parameter)) + ">";
    }

    static (string Module, string Leaf) ImportName(MlirClrType type)
    {
        int split = type.Name.LastIndexOf('+');
        string module = split < 0 ? type.ImportNamespace : Qualify(type.ImportNamespace, type.Name[..split]);
        string leaf = type.DeclarationName ?? type.Name[(split + 1)..];
        return (module, BindingName(leaf));
    }

    static IEnumerable<string> NumericIndices(IEnumerable<DotnetReference> members, MlirClrType[] types)
    {
        // String index signatures would also constrain every named member.
        // Keep those and multi-argument indexers available as accessor methods.
        DotnetReference[] getters = members.Where(m => m.Indexer && m.Method.Method == "get_Item" &&
            m.Method.Parameters.Length == 1 && Numeric(m.Method.Parameters[0].Type)).ToArray();
        foreach (IGrouping<string, DotnetReference> group in getters.GroupBy(g => g.OverloadParameters?[0] ?? "number"))
        {
            bool writable = members.Any(m => m.Indexer && m.Method.Method == "set_Item" &&
                m.Method.Parameters is [MlirExportParameter key, MlirExportParameter value] &&
                group.Any(g => g.Method.Parameters[0].Type == key.Type && g.Method.Result == value.Type));
            DotnetReference getter = group.First();
            string item = getter.Method.ReadOnlyReturn && MlirClrType.ReferenceElement(getter.Method.Result) is string element
                ? $"import(\"dotnet\").In<{TypeName(element, types, getter.DeclaringArguments)}>"
                : AnnotatedName(getter.Method.Result, types, getter.DeclaringArguments, getter.Method.ReturnNullability, getter.DeclaringNames);
            yield return (writable ? "" : "readonly ") + $"[index: {group.Key}]: {item}{(getter.Method.NullableReturn ? " | null" : "")};";
        }
    }

    string Declaration(MlirClrType[] types, bool receiverSyntax = false, bool delegateConstructor = false, string attributeOptions = null)
    {
        if (ObjectConversion != ClrObjectConversion.None)
            return $"declare module \"dotnet\" {{ export function {Method.Method}<T0>(value: {TypeName(Method.Parameters[0].Type, types)}): {TypeName(Method.Result, types)}; }}";
        if (TypeFromHandle != null)
            return $"declare module \"dotnet\" {{ export function typeOf<T>(): {TypeName(Method.Result, types)}; }}";
        string Named(string type, int position)
        {
            if (Method.TupleNames?.TryGetValue(position, out string[] labels) != true) return type;
            string signature = position == 0 ? Method.Result : Method.Parameters[position - 1].Type;
            labels = TupleLabels(signature, types, labels, exporting: false);
            string names = string.Join(", ", labels.Select(label => label == null ? "null" :
                $"\"{System.Text.Json.JsonEncodedText.Encode(label)}\""));
            return $"import(\"dotnet\").NamedTuple<{type}, [{names}]>";
        }
        bool NullableSlot(string signature, byte[] flags) => flags is [2, ..] && ReferenceSlot(signature, types);
        string generics = Method.GenericParameters.Length == 0 ? "" : "<" + string.Join(", ", Method.GenericParameters.Select(Generic)) + ">";
        string Generic(string name, int index)
        {
            if (Bounds == null) return name;
            GenericBound bound = Bounds[index];
            List<string> constraints = [];
            if (SpecialConstraint(bound.Flags) is string constraint) constraints.Add(constraint);
            foreach (int parent in bound.Bases)
                constraints.Add(ConstraintName(MlirClrType.StorageName(parent), types, "!clr.m" + index, DeclaringArguments));
            return constraints.Count == 0 ? name : name + " extends " + string.Join(" & ", constraints);
        }
        string initializer = attributeOptions;
        if (attributeOptions == "") initializer = null;
        else if (attributeOptions == null && Initializers != null)
            initializer = "{ " + string.Join(" ", Initializers.Select(pair =>
                pair.Key + (RequiredNames.Contains(pair.Key) ? "" : "?") + ": " +
                TypeName(pair.Value.Method.Parameters[0].Type, types, pair.Value.DeclaringArguments) + ";")) + " }";
        bool optionalInitializer = attributeOptions != null || RequiredNames?.Count == 0;
        string parameters = string.Join(", ", VisibleParameters.Select(Parameter));
        if (initializer != null && RestElement == null)
        {
            string argument = "__init";
            while (Method.Parameters.Any(p => p.Name == argument)) argument += "_";
            parameters += (parameters.Length == 0 ? "" : ", ") + argument + (optionalInitializer ? "?" : "") + ": " + initializer;
        }
        string Parameter(MlirExportParameter parameter, int position)
        {
            if (attributeOptions != null && MlirClrType.IsArray(parameter.Type) && RestElement == null)
                return parameter.Name + ": " + AttributeInput(parameter.Type, types);
            if (parameter.Direction != ParameterAttributes.None && MlirClrType.ReferenceElement(parameter.Type) is string referent)
                return $"{parameter.Name}: import(\"dotnet\").{parameter.Direction}<{TypeName(referent, types, DeclaringArguments)}>";
            if (receiverSyntax && position == 0)
                return $"this: {OverloadParameters?[position] ?? TypeName(parameter.Type, types, DeclaringArguments)}";
            // A parameter rename must not distinguish otherwise identical providers.
            if (receiverSyntax) parameter = parameter with { Name = "arg" + position };
            if (RestElement == null || position != Method.Parameters.Length - 1)
            {
                string input = Named(OverloadParameters?[position] ?? AnnotatedName(parameter.Type, types, DeclaringArguments, parameter.Nullability, DeclaringNames), position + 1);
                if (parameter.Nullable || NullableSlot(parameter.Type, parameter.Nullability)) input += " | null";
                if (ImplicitArguments?.TryGetValue(position, out DotnetReference[] operators) == true)
                    input += " | " + string.Join(" | ", operators.Select(m => TypeName(m.Method.Parameters[0].Type, types)).Distinct());
                return $"{parameter.Name}: {input}";
            }
            byte[] flags = parameter.Nullability is { Length: > 1 } annotation ? annotation[1..] : parameter.Nullability;
            string element = OverloadParameters?[position] ?? AnnotatedName(RestElement, types, DeclaringArguments, flags, DeclaringNames);
            if (flags is [2, ..] && MlirClrType.SupportsNullAnnotation(RestElement)) element = $"({element} | null)";
            string rest = RequireRestArgument ? $"{element}, ...{element}[]" : $"...{element}[]";
            if (initializer != null)
                return $"...{parameter.Name}: [{rest}, {initializer}]" + (optionalInitializer ? $" | [{rest}]" : "");
            return RequireRestArgument ? $"...{parameter.Name}: [{rest}]" : $"...{parameter.Name}: {element}[]";
        }
        string returnType = Method.ReadOnlyReturn && MlirClrType.ReferenceElement(Method.Result) is string element
            ? $"import(\"dotnet\").In<{TypeName(element, types, DeclaringArguments)}>" : AnnotatedName(Method.Result, types, DeclaringArguments, Method.ReturnNullability, DeclaringNames);
        returnType = Named(returnType, 0);
        if (Method.NullableReturn || NullableSlot(Method.Result, Method.ReturnNullability)) returnType += " | null";
        string result = ": " + returnType;
        string name = Member is ClrMember.Getter or ClrMember.Setter ? Method.Method[4..] : ExposedName;
        if (Member == ClrMember.Static) name = BindingName(name);
        else if (name == "constructor" || StaticAccessor && name == "prototype") name = "$" + name;
        if (delegateConstructor) return $"constructor(callback: ({parameters}) => {returnType});";
        if (receiverSyntax) return $"{name}{generics}({parameters}){result};";
        return Member switch
        {
            ClrMember.Static when Literal != null => $"declare module \"dotnet:{Owner}\" {{ export const {name}{result}; }}",
            ClrMember.Constructor => $"constructor({parameters});",
            ClrMember.Method => $"{name}{generics}({parameters}){result};",
            ClrMember.Getter or ClrMember.FieldGet => $"get {name}(){result};",
            ClrMember.Setter or ClrMember.FieldSet => $"set {name}({parameters});",
            _ => $"declare module \"dotnet:{Owner}\" {{ export function {name}{generics}({parameters}){result}; }}"
        };

    }

    static string[] ParentArgumentNames(MlirClrType owner, int id, MlirClrType[] types)
    {
        byte[] flags = owner.ParentNullability?.GetValueOrDefault(id);
        if (flags == null || !flags.Contains((byte)2)) return null;
        int offset = 1;
        byte Next() => flags.Length == 1 ? flags[0] : offset < flags.Length ? flags[offset++] : (byte)0;
        return types[id - 1].TypeArguments?.Select(input => TypeName(input, types, next: Next)).ToArray();
    }

    static string AnnotatedName(string type, MlirClrType[] types, string[] arguments, byte[] flags, string[] names)
    {
        if (flags == null || !flags.Contains((byte)2)) return TypeName(type, types, arguments, names: names);
        int offset = 0;
        byte Next() => flags.Length == 1 ? flags[0] : offset < flags.Length ? flags[offset++] : (byte)0;
        return TypeName(type, types, arguments, Next, names, outer: true);
    }

    static string TypeName(string type, MlirClrType[] types, string[] arguments = null, Func<byte> next = null, string[] names = null, bool outer = false)
    {
        type = MlirClrType.ArrayElementSignature(type);
        bool nullable = false;
        if (next != null)
        {
            if (MlirClrType.SupportsNullAnnotation(type) || MlirClrType.IsGenericSlot(type))
                nullable = next() == 2 && !outer && !MlirClrType.IsGenericSlot(type);
            else if (MlirClrType.StructIndex(type) is > 0 and int id &&
                types[id - 1].TypeArguments != null && types[id - 1] is not { Namespace: "System", Name: "Nullable`1" })
                _ = next();
        }
        string display = type switch
        {
            _ when MlirClrType.PointerElement(type) is string pointee => $"import(\"dotnet\").Ptr<{TypeName(pointee, types, arguments)}>",
            _ when MlirClrType.ReferenceElement(type) is string element => $"import(\"dotnet\").Ref<{TypeName(element, types, arguments)}>",
            "!tsnet.null" => "null",
            "i64" => "import(\"dotnet\").long", "ui64" => "import(\"dotnet\").ulong",
            "i32" => "import(\"dotnet\").int",
            "byte" or "sbyte" or "short" or "ushort" or "char" or "float" or "uint" or "nint" or "nuint" => $"import(\"dotnet\").{type}",
            "f64" => "number", "i1" => "boolean", "!tsnet.string" => "string", "void" => "void",
            _ when MlirClrType.RectangularRank(type) is > 1 and int rank =>
                $"import(\"dotnet\").RectangularArray<{TypeName(type[(7 + 2 * rank)..^1], types, arguments, next, names)}, {rank}>",
            _ when type.StartsWith("memref<?x", StringComparison.Ordinal) => $"import(\"dotnet\").Vector<{TypeName(type[9..^1], types, arguments, next, names)}>",
            _ when MlirClrType.EnumIndex(type, out int e) => ClassName(types[e - 1]),
            _ when MlirClrType.StructIndex(type) is > 0 and int value => ClassName(types[value - 1], types, arguments, next, names),
            _ when MlirClrType.ImportIndex(type) is > 0 and int index => ClassName(types[index - 1], types, arguments, next, names),
            _ when type.StartsWith("!clr.t", StringComparison.Ordinal) =>
                arguments == null ? "TClass" + type[6..] :
                    names?[int.Parse(type.AsSpan(6))] ?? TypeName(arguments[int.Parse(type.AsSpan(6))], types),
            _ => "T" + type[6..]
        };
        return nullable ? display + " | null" : display;
    }

    static string TypeArguments(MlirClrType type, MlirClrType[] types, string[] arguments = null, Func<byte> next = null, string[] names = null) =>
        type.TypeArguments == null ? "" :
            "<" + string.Join(", ", type.TypeArguments.Select(t => TypeName(t, types, arguments, next, names))) + ">";

    static string ClassName(MlirClrType type, MlirClrType[] types = null, string[] arguments = null, Func<byte> next = null, string[] names = null)
    {
        (string module, string leaf) = ImportName(type);
        leaf += TypeArguments(type, types, arguments, next, names);
        return $"import(\"dotnet:{module}\").{leaf}";
    }

    static bool PublicType(MetadataReader reader, TypeDefinition type, out string space, out string owner)
    {
        space = "";
        owner = reader.GetString(type.Name);
        int arity = type.GetGenericParameters().Count;
        if (arity != 0)
        {
            int tick = owner.LastIndexOf('`');
            if (arity > 17 || tick < 1 || !Identifier(owner[..tick]) || owner[(tick + 1)..] != arity.ToString() ||
                (type.Attributes & TypeAttributes.VisibilityMask) != TypeAttributes.Public) return false;
        }
        else if (!Identifier(owner)) return false;
        TypeAttributes access = type.Attributes & TypeAttributes.VisibilityMask;
        if (access == TypeAttributes.Public)
        {
            space = reader.GetString(type.Namespace);
            return space.Length == 0 || space.Split('.').All(Identifier);
        }
        if (access != TypeAttributes.NestedPublic ||
            !PublicType(reader, reader.GetTypeDefinition(type.GetDeclaringType()), out space, out string parent)) return false;
        owner = parent + "+" + owner;
        return true;
    }

    static string MarkerAssembly(MetadataReader reader, string identity, EntityHandle handle, string space, string name)
    {
        if (handle.Kind == HandleKind.TypeDefinition)
        {
            TypeDefinition type = reader.GetTypeDefinition((TypeDefinitionHandle)handle);
            return reader.StringComparer.Equals(type.Namespace, space) && reader.StringComparer.Equals(type.Name, name)
                ? identity : null;
        }
        if (handle.Kind != HandleKind.TypeReference) return null;
        TypeReference marker = reader.GetTypeReference((TypeReferenceHandle)handle);
        if (marker.ResolutionScope.Kind != HandleKind.AssemblyReference ||
            !reader.StringComparer.Equals(marker.Namespace, space) || !reader.StringComparer.Equals(marker.Name, name)) return null;
        return reader.GetAssemblyReference((AssemblyReferenceHandle)marker.ResolutionScope).GetAssemblyName().FullName;
    }

    // C# names all logical elements first, then inserts unnamed slots for
    // the physical Rest tuples that carry elements eight and beyond.
    internal static string[] TupleLabels(string signature, MlirClrType[] types, string[] labels, bool exporting)
    {
        List<string> result = [];
        int position = 0;
        Visit(signature, false);
        if (!exporting) return position == labels.Length ? result.ToArray() : labels;
        if (position == 0) throw new CompilationException("NamedTuple requires System.ValueTuple");
        if (position != labels.Length) throw new CompilationException("Incorrect number of tuple element names");
        return result.ToArray();

        string[] Elements(string type)
        {
            int index = MlirClrType.StructIndex(type);
            if (index == 0) return null;
            MlirClrType tuple = types[index - 1];
            return tuple.Namespace == "System" && tuple.Name == "ValueTuple`" + tuple.Arity &&
                FrameworkAssembly(tuple.Assembly) ? tuple.TypeArguments : null;
        }

        void Visit(string type, bool rest)
        {
            string[] elements = Elements(type);
            if (elements == null) return;
            int count = elements.Length;
            string[] tail = elements;
            while (tail.Length == 8)
            {
                tail = Elements(tail[7]);
                if (tail == null)
                {
                    if (exporting) throw new CompilationException("The last argument of a long tuple must be a System.ValueTuple");
                    return;
                }
                count += tail.Length - 1;
            }
            HashSet<string> used = new(StringComparer.Ordinal);
            for (int i = 1; i <= count; i++)
            {
                if (rest && exporting)
                {
                    result.Add(null);
                    continue;
                }
                if (position >= labels.Length)
                {
                    if (exporting) throw new CompilationException("Incorrect number of tuple element names");
                    return;
                }
                string label = labels[position++];
                if (rest) continue;
                result.Add(label);
                if (!exporting || label == null) continue;
                if (!Identifier(label) || !used.Add(label) || label is "Rest" or "ToString" or "GetHashCode" or "Equals" or "Deconstruct" ||
                    label.StartsWith("Item", StringComparison.Ordinal) && int.TryParse(label.AsSpan(4), out int item) && item != i)
                    throw new CompilationException($"Invalid or duplicate tuple element name '{label}'");
            }
            for (int i = 0; i < elements.Length; i++) Visit(elements[i], i == 7);
        }
    }

    static bool FrameworkAssembly(string assembly) => MlirClrType.FrameworkAssembly(assembly);

    static EntityHandle AttributeType(MetadataReader reader, CustomAttributeHandle attr)
    {
        EntityHandle ctor = reader.GetCustomAttribute(attr).Constructor;
        return ctor.Kind switch
        {
            HandleKind.MethodDefinition => reader.GetMethodDefinition((MethodDefinitionHandle)ctor).GetDeclaringType(),
            HandleKind.MemberReference => reader.GetMemberReference((MemberReferenceHandle)ctor).Parent,
            _ => default
        };
    }

    static MlirClrType TypeIdentity(MetadataReader reader, string identity, EntityHandle handle)
    {
        if (handle.IsNil) return null;
        MlirClrType type;
        if (handle.Kind == HandleKind.TypeDefinition)
        {
            TypeDefinition local = reader.GetTypeDefinition((TypeDefinitionHandle)handle);
            if (!PublicType(reader, local, out string localSpace, out string localName)) return null;
            type = new(identity, localSpace, localName);
        }
        else if (handle.Kind == HandleKind.TypeReference)
        {
            TypeReference external = reader.GetTypeReference((TypeReferenceHandle)handle);
            string name = reader.GetString(external.Name);
            int remaining = reader.TypeReferences.Count;
            while (external.ResolutionScope.Kind == HandleKind.TypeReference)
            {
                if (--remaining == 0) return null;
                external = reader.GetTypeReference((TypeReferenceHandle)external.ResolutionScope);
                name = reader.GetString(external.Name) + "+" + name;
            }
            if (external.ResolutionScope.Kind != HandleKind.AssemblyReference) return null;
            AssemblyReference assembly = reader.GetAssemblyReference((AssemblyReferenceHandle)external.ResolutionScope);
            type = new(assembly.GetAssemblyName().FullName, reader.GetString(external.Namespace), name);
        }
        else return null;
        return type;
    }

    static IEnumerable<MlirClrType> Classes(string path, Dictionary<MlirClrType, List<LayoutField>> dependencies,
        DotnetForwarders forwarders)
    {
        using FileStream stream = File.OpenRead(path);
        using PEReader pe = new(stream);
        MetadataReader reader = pe.GetMetadataReader();
        string identity = reader.GetAssemblyDefinition().GetAssemblyName().FullName;
        forwarders.Add(reader, identity);
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            const TypeAttributes staticClass = TypeAttributes.Abstract | TypeAttributes.Sealed;
            if (!PublicType(reader, type, out string space, out string name) ||
                (type.BaseType.IsNil && (type.Attributes & TypeAttributes.Interface) == 0 &&
                    !(space == "System" && name == "Object" && FrameworkAssembly(identity)))) continue;
            if ((type.Attributes & staticClass) == staticClass && type.GetProperties().Count == 0 &&
                !type.GetFields().Select(reader.GetFieldDefinition).Any(f =>
                    (f.Attributes & (FieldAttributes.FieldAccessMask | FieldAttributes.Literal)) == FieldAttributes.Public)) continue;
            StringHandle parent = type.BaseType.IsNil ? default : type.BaseType.Kind switch
            {
                HandleKind.TypeReference => reader.GetTypeReference((TypeReferenceHandle)type.BaseType).Name,
                HandleKind.TypeDefinition => reader.GetTypeDefinition((TypeDefinitionHandle)type.BaseType).Name,
                _ => default
            };
            if (reader.GetString(parent) == "Enum")
            {
                StringHandle parentNamespace = type.BaseType.Kind == HandleKind.TypeReference
                    ? reader.GetTypeReference((TypeReferenceHandle)type.BaseType).Namespace
                    : reader.GetTypeDefinition((TypeDefinitionHandle)type.BaseType).Namespace;
                if (reader.GetString(parentNamespace) != "System") continue;
                foreach (FieldDefinitionHandle fieldId in type.GetFields())
                {
                    FieldDefinition field = reader.GetFieldDefinition(fieldId);
                    if ((field.Attributes & FieldAttributes.Static) != 0 || reader.GetString(field.Name) != "value__") continue;
                    BlobReader blob = reader.GetBlobReader(field.Signature);
                    if (blob.ReadSignatureHeader().Kind == SignatureKind.Field && IntegerType(blob.ReadSignatureTypeCode()) is string underlying &&
                        underlying is not ("nint" or "nuint"))
                        yield return new(identity, space, name, EnumUnderlying: underlying);
                }
                continue;
            }
            if (reader.GetString(parent) == "ValueType" && MarkerAssembly(reader, identity, type.BaseType, "System", "ValueType") != null)
            {
                // Primitive signatures use their own CLR codes. Byref-like values
                // require separate escape rules before they can enter normal slots.
                if (space == "System" && name is "Void" or "Boolean" or "Char" or "Byte" or "SByte" or "Int16" or
                    "UInt16" or "Int32" or "UInt32" or "Int64" or "UInt64" or "IntPtr" or "UIntPtr" or "Single" or
                    "Double" or "TypedReference" or "ArgIterator" or "RuntimeArgumentHandle" or "Enum") continue;
                bool byRefLike = type.GetCustomAttributes().Any(attribute =>
                    MarkerAssembly(reader, identity, AttributeType(reader, attribute), "System.Runtime.CompilerServices", "IsByRefLikeAttribute") != null);
                if (!byRefLike && FieldDependencies(reader, identity, type) is List<LayoutField> fields)
                    dependencies[new(identity, space, name)] = fields;
                yield return new MlirClrType(identity, space, name, IsStruct: true) { IsByRefLike = byRefLike };
                continue;
            }
            if (!type.BaseType.IsNil && MarkerAssembly(reader, identity, type.BaseType, "System", "Delegate") != null) continue;
            yield return new(identity, space, name);
        }
    }

    static IEnumerable<DotnetReference> Methods(string path, Dictionary<MlirClrType, int> ids, MlirClrType[] types,
        Dictionary<int, HashSet<string>> requirements, DotnetTypeInstances instances,
        List<(string Scalar, int Contract)> implementations, DotnetForwarders forwarders, int objectId, ImportDiagnostics diagnostics, Dictionary<string, string> aliases)
    {
        using FileStream stream = File.OpenRead(path);
        using PEReader pe = new(stream);
        MetadataReader reader = pe.GetMetadataReader();
        string identity = reader.GetAssemblyDefinition().GetAssemblyName().FullName;
        foreach (TypeDefinitionHandle handle in reader.TypeDefinitions)
        {
            TypeDefinition type = reader.GetTypeDefinition(handle);
            if (!PublicType(reader, type, out string space, out string owner)) continue;
            int typeId = ClassId(handle);
            void Omit(EntityHandle token, string name, string reason)
            {
                string module = aliases.TryGetValue(identity, out string prefix) ? Qualify(prefix, space) : space;
                diagnostics?.Omit(path, token, typeId, Qualify(module, owner), name, reason);
            }
            string classType = typeId == 0 ? null : types[typeId - 1].OwnerName(typeId);
            bool structure = typeId > 0 && types[typeId - 1].IsStruct;
            bool readOnlyStruct = structure && ReadOnlyMarker(type.GetCustomAttributes());
            bool isInterface = (type.Attributes & TypeAttributes.Interface) != 0;
            bool genericOwner = type.GetGenericParameters().Count != 0;
            if (genericOwner && classType == null) continue;
            if (space == "System" && identity.Split(',')[0] is "System.Runtime" or "System.Private.CoreLib" or "mscorlib" or "netstandard")
            {
                string scalar = owner switch
                {
                    "String" => "!tsnet.string", "Boolean" => "i1", "Double" => "f64", "Single" => "float",
                    "Byte" => "byte", "SByte" => "sbyte", "Char" => "char", "Int16" => "short", "UInt16" => "ushort",
                    "Int32" => "i32", "UInt32" => "uint", "Int64" => "i64", "UInt64" => "ui64",
                    "IntPtr" => "nint", "UIntPtr" => "nuint", _ => null
                };
                if (scalar != null)
                    foreach (InterfaceImplementationHandle entry in type.GetInterfaceImplementations())
                        if (ParentId(reader.GetInterfaceImplementation(entry).Interface) is > 0 and int contract)
                            implementations.Add((scalar, contract));
            }
            if (classType != null && !types[typeId - 1].IsEnum)
            {
                int index = typeId - 1;
                int baseId = types[index].IsStruct ? 0 : ParentId(type.BaseType);
                Dictionary<int, byte[]> parentFlags = null;
                if (baseId != 0 && Nullability(type.GetCustomAttributes(), context: false) is byte[] baseFlags)
                    (parentFlags ??= [])[baseId] = baseFlags;
                List<int> interfaces = [];
                foreach (InterfaceImplementationHandle entry in type.GetInterfaceImplementations())
                {
                    InterfaceImplementation contract = reader.GetInterfaceImplementation(entry);
                    int parent = ParentId(contract.Interface);
                    if (parent == 0 || interfaces.Contains(parent)) continue;
                    interfaces.Add(parent);
                    if (Nullability(contract.GetCustomAttributes(), context: false) is byte[] flags)
                        (parentFlags ??= [])[parent] = flags;
                }
                GenericParameterAttributes[] attributes = type.GetGenericParameters()
                    .Select(p => reader.GetGenericParameter(p).Attributes).ToArray();
                types[index] = types[index] with { BaseType = baseId, ParentNullability = parentFlags, IsInterface = isInterface,
                    // A library can directly derive from System.Exception even
                    // when the framework declarations were not requested.
                    IsAttributeRoot = space == "System" && owner == "Attribute" && FrameworkAssembly(identity) ||
                        !type.BaseType.IsNil && FrameworkAssembly(MarkerAssembly(reader, identity, type.BaseType, "System", "Attribute")),
                    AttributeUsage = AttributeUsage(reader, identity, type.GetCustomAttributes()),
                    IsExceptionRoot = space == "System" && owner == "Exception" && FrameworkAssembly(identity) ||
                        !type.BaseType.IsNil && FrameworkAssembly(MarkerAssembly(reader, identity, type.BaseType, "System", "Exception")),
                    IsDelegate = !type.BaseType.IsNil && MarkerAssembly(reader, identity, type.BaseType, "System", "MulticastDelegate") != null,
                    ParameterBounds = TypeBounds(type),
                    AbstractMemberCount = (type.Attributes & TypeAttributes.Abstract) != 0 ? type.GetMethods().Count(id =>
                        (reader.GetMethodDefinition(id).Attributes & MethodAttributes.Abstract) != 0) : 0,
                    ParameterAttributes = attributes.Any(value => value != GenericParameterAttributes.None) ? attributes : null,
                    IsAbstract = (type.Attributes & TypeAttributes.Abstract) != 0,
                    IsSealed = (type.Attributes & TypeAttributes.Sealed) != 0, Interfaces = interfaces.ToArray() };
            }
            byte? typeContext = null;
            for (TypeDefinitionHandle current = handle; !current.IsNil && typeContext == null;)
            {
                TypeDefinition enclosing = reader.GetTypeDefinition(current);
                typeContext = Nullability(enclosing.GetCustomAttributes(), context: true)?[0];
                current = enclosing.GetDeclaringType();
            }
            byte[] defaultFlags = typeContext.HasValue ? [typeContext.Value] : null;
            // Literal fields have no storage. Read the Constant table even for
            // owners such as Int32 whose instances we cannot import.
            foreach (FieldDefinitionHandle fieldId in type.GetFields())
            {
                FieldDefinition field = reader.GetFieldDefinition(fieldId);
                const FieldAttributes mask = FieldAttributes.FieldAccessMask | FieldAttributes.Literal;
                if (genericOwner || (field.Attributes & mask) != (FieldAttributes.Public | FieldAttributes.Literal) ||
                    field.GetDefaultValue().IsNil) continue;
                string name = reader.GetString(field.Name);
                BlobReader signature = reader.GetBlobReader(field.Signature);
                if (!Identifier(name) || signature.ReadSignatureHeader().Kind != SignatureKind.Field) continue;
                string fieldType = ReadType(ref signature, 0);
                object literal = reader.GetConstant(field.GetDefaultValue()).TypeCode == ConstantTypeCode.NullReference
                    ? DBNull.Value : ReadConstant(field.GetDefaultValue(), fieldType);
                if (literal != null)
                    yield return new(identity, new(space, owner, name, [], literal is DBNull ? "!tsnet.null" : fieldType, []),
                        classType == null || isInterface ? ClrMember.Static : ClrMember.FieldGet, isInterface ? null : classType, true, literal);
            }
            if (typeId > 0 && types[typeId - 1].IsEnum) continue;
            bool isDelegate = typeId > 0 && types[typeId - 1].IsDelegate;
            Dictionary<MethodDefinitionHandle, string> eventMethods = [];
            foreach (EventDefinitionHandle eventId in type.GetEvents())
            {
                EventDefinition definition = reader.GetEventDefinition(eventId);
                EventAccessors access = definition.GetAccessors();
                if (!access.Adder.IsNil) eventMethods[access.Adder] = reader.GetString(definition.Name);
                if (!access.Remover.IsNil) eventMethods[access.Remover] = reader.GetString(definition.Name);
            }
            Dictionary<MethodDefinitionHandle, ClrMember> accessors = [];
            if (classType != null)
            {
                foreach (PropertyDefinitionHandle property in type.GetProperties())
                {
                    PropertyDefinition definition = reader.GetPropertyDefinition(property);
                    TrackRequired(typeId, definition.Name, definition.GetCustomAttributes());
                    PropertyAccessors access = definition.GetAccessors();
                    if (!access.Getter.IsNil) accessors[access.Getter] = ClrMember.Getter;
                    if (!access.Setter.IsNil) accessors[access.Setter] = ClrMember.Setter;
                }
                foreach (FieldDefinitionHandle fieldId in type.GetFields())
                {
                    FieldDefinition field = reader.GetFieldDefinition(fieldId);
                    TrackRequired(typeId, field.Name, field.GetCustomAttributes());
                    if ((field.Attributes & FieldAttributes.Literal) != 0) continue;
                    bool shared = (field.Attributes & FieldAttributes.Static) != 0;
                    FieldAttributes visibility = field.Attributes & FieldAttributes.FieldAccessMask;
                    bool family = !shared && visibility is FieldAttributes.Family or FieldAttributes.FamORAssem;
                    if (visibility != FieldAttributes.Public && !family) continue;
                    MethodAttributes fieldAccess = family ? MethodAttributes.Family : MethodAttributes.Public;
                    if (genericOwner && shared || isInterface && !shared) continue;
                    string fieldName = reader.GetString(field.Name);
                    BlobReader blob = reader.GetBlobReader(field.Signature);
                    if (!Identifier(fieldName) || blob.ReadSignatureHeader().Kind != SignatureKind.Field) continue;
                    string volatileAssembly = ReadModifier(ref blob, "IsVolatile");
                    string fieldType = ReadType(ref blob, 0);
                    if (fieldType == null || blob.RemainingBytes != 0)
                    {
                        Omit(fieldId, fieldName, "an unsupported field type");
                        continue;
                    }
                    byte[] flags = Nullability(field.GetCustomAttributes(), context: false) ?? defaultFlags;
                    string[] fieldLabels = TupleNames(field.GetCustomAttributes());
                    yield return new DotnetReference(identity, new(space, owner, fieldName, [], fieldType, [])
                        { Access = fieldAccess, ReturnNullability = flags,
                            TupleNames = fieldLabels == null ? null : new Dictionary<int, string[]> { [0] = fieldLabels } }, ClrMember.FieldGet, classType, shared)
                        { VolatileAssembly = volatileAssembly, ReadOnlyField = (field.Attributes & FieldAttributes.InitOnly) != 0 };
                    if ((field.Attributes & FieldAttributes.InitOnly) == 0)
                        yield return new DotnetReference(identity, new(space, owner, fieldName, [new("value", fieldType, Nullability: flags)], "void", []) { Access = fieldAccess,
                                TupleNames = fieldLabels == null ? null : new Dictionary<int, string[]> { [1] = fieldLabels } }, ClrMember.FieldSet, classType, shared)
                            { VolatileAssembly = volatileAssembly };
                }
            }
            bool needsDefault = typeId != 0 && types[typeId - 1].IsStruct;
            bool abstractType = (type.Attributes & TypeAttributes.Abstract) != 0;
            foreach (MethodDefinitionHandle id in type.GetMethods())
            {
                MethodDefinition method = reader.GetMethodDefinition(id);
                // Delegate construction requires a method target. Never expose
                // the raw (object, native int) constructor as a callable API.
                if (isDelegate && !reader.StringComparer.Equals(method.Name, "Invoke")) continue;
                if (needsDefault && reader.StringComparer.Equals(method.Name, ".ctor"))
                {
                    BlobReader constructor = reader.GetBlobReader(method.Signature);
                    if (constructor.ReadSignatureHeader().IsInstance && constructor.ReadCompressedInteger() == 0)
                        needsDefault = false;
                }
                MethodAttributes access = method.Attributes & MethodAttributes.MemberAccessMask;
                bool instance = (method.Attributes & MethodAttributes.Static) == 0;
                bool family = instance && !isInterface && (access is MethodAttributes.Family or MethodAttributes.FamORAssem ||
                    abstractType && access == MethodAttributes.Public && reader.StringComparer.Equals(method.Name, ".ctor"));
                if (access != MethodAttributes.Public && !family) continue;
                if (!instance && (genericOwner || (method.Attributes & (MethodAttributes.Abstract | MethodAttributes.Virtual)) != 0))
                {
                    Omit(id, reader.GetString(method.Name), genericOwner ? "a static member on a generic type" : "a static interface member requiring a type argument");
                    continue;
                }
                if (instance && classType == null) continue;
                string name = reader.GetString(method.Name);
                ClrMember member = instance ? ClrMember.Method : ClrMember.Static;
                if (instance && name == ".ctor") member = ClrMember.Constructor;
                else if (accessors.TryGetValue(id, out ClrMember accessor) && name.StartsWith(accessor == ClrMember.Getter ? "get_" : "set_", StringComparison.Ordinal))
                    member = accessor;
                else if ((method.Attributes & MethodAttributes.SpecialName) != 0 && !eventMethods.ContainsKey(id) &&
                    (instance || !name.StartsWith("op_", StringComparison.Ordinal))) continue;
                if (member != ClrMember.Constructor && !Identifier(name)) continue;
                string sourceName = member is ClrMember.Getter or ClrMember.Setter ? name[4..] : name;
                if (!ReadBounds(method, out GenericBound[] bounds))
                {
                    Omit(id, sourceName, "an unsupported generic constraint");
                    continue;
                }
                BlobReader signature = reader.GetBlobReader(method.Signature);
                SignatureHeader header = signature.ReadSignatureHeader();
                if (header.CallingConvention != SignatureCallingConvention.Default || header.IsInstance != instance) continue;
                int arity = header.IsGeneric ? signature.ReadCompressedInteger() : 0;
                int count = signature.ReadCompressedInteger();
                if (arity != method.GetGenericParameters().Count || count >= signature.RemainingBytes) continue;
                bool indexer = member == ClrMember.Getter && count > 0 || member == ClrMember.Setter && count > 1;
                if (indexer && instance) member = ClrMember.Method;
                else if (indexer || member == ClrMember.Setter && count == 0) continue;
                string initOnly = member == ClrMember.Setter && instance ? ReadModifier(ref signature, "IsExternalInit") : null;
                string readOnly = ReadModifier(ref signature, "InAttribute", "System.Runtime.InteropServices");
                BlobReader returnType = signature;
                bool returnsReference = returnType.ReadSignatureTypeCode() == SignatureTypeCode.ByReference;
                if (returnsReference) signature = returnType;
                else if (readOnly != null) continue;
                string result = ReadType(ref signature, arity);
                if (result == null || returnsReference && (result == "void" || MlirClrType.PointerElement(result) != null))
                {
                    Omit(id, sourceName, "an unsupported return type");
                    continue;
                }
                if (returnsReference) result = MlirClrType.Reference(result);
                List<MlirExportParameter> parameters = [];
                string rest = null;
                for (int i = 0; i < count; i++)
                {
                    if (i == count - 1 && !indexer && member is ClrMember.Method or ClrMember.Static or ClrMember.Constructor &&
                        IsVector(signature) &&
                        HasParamArray(method, count))
                    {
                        string vector = ReadType(ref signature, arity);
                        if (vector == null) break;
                        rest = MlirClrType.ArrayElementSignature(vector[9..^1]);
                        parameters.Add(new("args", vector));
                        continue;
                    }
                    string requiredIn = ReadModifier(ref signature, "InAttribute", "System.Runtime.InteropServices");
                    BlobReader peek = signature;
                    bool byReference = peek.ReadSignatureTypeCode() == SignatureTypeCode.ByReference;
                    if (requiredIn != null && (!byReference || !FrameworkAssembly(requiredIn))) break;
                    if (byReference) signature = peek;
                    string input = ReadType(ref signature, arity);
                    if (input is null or "void" || byReference && MlirClrType.PointerElement(input) != null) break;
                    if (byReference) input = MlirClrType.Reference(input);
                    parameters.Add(new("arg" + i, input, Direction: requiredIn == null ? ParameterAttributes.None : ParameterAttributes.In,
                        RequiredInAssembly: requiredIn));
                }
                if (parameters.Count != count || signature.RemainingBytes != 0)
                {
                    Omit(id, sourceName, parameters.Count == count ? "an unsupported signature" :
                        $"an unsupported type at parameter {parameters.Count + 1}");
                    continue;
                }
                byte[] context = Nullability(method.GetCustomAttributes(), context: true) ?? defaultFlags;
                byte[] resultFlags = context;
                if (context != null)
                    for (int i = 0; i < count; i++)
                        parameters[i] = parameters[i] with { Nullability = context };
                Dictionary<int, string[]> tupleNames = null;
                // Param rows are optional. Sequence zero describes the return
                // value, and a compiler can omit names at any position.
                foreach (ParameterHandle parameterHandle in method.GetParameters())
                {
                    Parameter parameter = reader.GetParameter(parameterHandle);
                    int position = parameter.SequenceNumber - 1;
                    if (position >= count) continue;
                    if (Nullability(parameter.GetCustomAttributes(), context: false) is byte[] flags)
                    {
                        if (position < 0) resultFlags = flags;
                        else parameters[position] = parameters[position] with { Nullability = flags };
                    }
                    if (MlirClrType.StructIndex(position < 0 ? result : parameters[position].Type) != 0 &&
                        TupleNames(parameter.GetCustomAttributes()) is string[] labels)
                        (tupleNames ??= []).Add(parameter.SequenceNumber, labels);
                    if (position < 0) continue;
                    if (MlirClrType.ReferenceElement(parameters[position].Type) != null)
                    {
                        ParameterAttributes direction = parameter.Attributes & (ParameterAttributes.In | ParameterAttributes.Out);
                        if (direction == ParameterAttributes.Out || direction == ParameterAttributes.In &&
                            (HasAttribute(parameter.GetCustomAttributes(), "System.Runtime.CompilerServices", "IsReadOnlyAttribute") ||
                             HasAttribute(parameter.GetCustomAttributes(), "System.Runtime.CompilerServices", "RequiresLocationAttribute")))
                            parameters[position] = parameters[position] with { Direction = direction };
                    }
                    if (parameter.Name.IsNil) continue;
                    string parameterName = reader.GetString(parameter.Name);
                    if (!Identifier(parameterName)) continue;
                    if (ReservedParameter(parameterName)) parameterName = "_" + parameterName;
                    if (parameters.Where((p, index) => index != position).Any(p => p.Name == parameterName)) continue;
                    parameters[position] = parameters[position] with { Name = parameterName };
                }
                bool extension = member == ClrMember.Static && count > 0 &&
                    HasAttribute(method.GetCustomAttributes(), "System.Runtime.CompilerServices", "ExtensionAttribute");
                DotnetReference full = new(identity, new(space, owner, name, parameters.ToArray(), result,
                    Enumerable.Range(0, arity).Select(i => "T" + i).ToArray(), extension, bounds?.Select(bound => bound.Bases).ToArray(), ReadOnlyReturn: readOnly != null)
                        {
                            Access = family ? MethodAttributes.Family : MethodAttributes.Public,
                            TupleNames = tupleNames, ReturnNullability = resultFlags,
                            SpanElement = structure && types[typeId - 1].IsByRefLike && indexer && name == "get_Item" &&
                                owner is "Span`1" or "ReadOnlySpan`1" && space == "System" && FrameworkAssembly(identity) &&
                                parameters is [{ Type: "i32" }] && result == MlirClrType.Reference("!clr.t0"),
                            ReadOnlyReceiver = instance && structure && member is ClrMember.Method or ClrMember.Getter &&
                                (readOnlyStruct || ReadOnlyMarker(method.GetCustomAttributes())),
                            EventName = eventMethods.GetValueOrDefault(id),
                            Operator = (method.Attributes & MethodAttributes.SpecialName) != 0 && name.StartsWith("op_", StringComparison.Ordinal)
                        }, member,
                    member == ClrMember.Static ? null : classType, !instance && member != ClrMember.Static, Indexer: indexer)
                    {
                        DelegateInvoke = isDelegate,
                        Virtual = (method.Attributes & MethodAttributes.Virtual) != 0,
                        Overridable = (method.Attributes & (MethodAttributes.Virtual | MethodAttributes.Final)) == MethodAttributes.Virtual,
                        ReusesSlot = (method.Attributes & (MethodAttributes.Virtual | MethodAttributes.NewSlot)) == MethodAttributes.Virtual,
                        AbstractMember = (method.Attributes & MethodAttributes.Abstract) != 0,
                        Bounds = bounds, RestElement = rest, InitOnlyAssembly = initOnly, ReadOnlyReturnAssembly = readOnly,
                        SetsRequiredMembers = member == ClrMember.Constructor && HasAttribute(method.GetCustomAttributes(),
                            "System.Diagnostics.CodeAnalysis", "SetsRequiredMembersAttribute")
                    };
                yield return full;
                if (count == 0 || indexer || member is ClrMember.Getter or ClrMember.Setter) continue;
                // Short overloads allow omission without permitting explicit undefined.
                object[] defaults = [];
                foreach (ParameterHandle parameterHandle in method.GetParameters().Reverse())
                {
                    Parameter parameter = reader.GetParameter(parameterHandle);
                    if (parameter.SequenceNumber != count - defaults.Length || parameter.SequenceNumber == 0 ||
                        (parameter.Attributes & ParameterAttributes.Optional) == 0 ||
                        parameter.GetDefaultValue().IsNil) break;
                    object value = ParameterDefault(method, parameter, parameters[parameter.SequenceNumber - 1].Type, full);
                    if (value == null) break;
                    defaults = [value, .. defaults];
                    yield return full with { Defaults = defaults };
                }
            }
            if (needsDefault)
                yield return new DotnetReference(identity, new(space, owner, ".ctor", [], "void", []),
                    ClrMember.Constructor, classType) { ZeroInitialize = true };
        }

        string[][] TypeBounds(TypeDefinition type)
        {
            GenericParameterHandleCollection parameters = type.GetGenericParameters();
            if (parameters.Count == 0) return null;
            string[][] result = new string[parameters.Count][];
            foreach (GenericParameterHandle handle in parameters)
            {
                GenericParameter parameter = reader.GetGenericParameter(handle);
                List<string> bounds = [];
                foreach (GenericParameterConstraintHandle constraint in parameter.GetConstraints())
                {
                    EntityHandle parent = reader.GetGenericParameterConstraint(constraint).Type;
                    if (parameter.Attributes.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint) &&
                        MarkerAssembly(reader, identity, parent, "System", "ValueType") != null) continue;
                    // An absent assembly must not turn a constraint into an
                    // unconstrained parameter. Report it when the type is used.
                    string signature = parent.Kind == HandleKind.TypeSpecification ? Specification(parent, 0) : ClassType(parent);
                    bounds.Add(signature ?? "");
                }
                result[parameter.Index] = bounds.ToArray();
            }
            return result.Any(bounds => bounds.Length != 0) ? result : null;
        }

        bool ReadBounds(MethodDefinition method, out GenericBound[] bounds)
        {
            bounds = null;
            GenericParameterHandleCollection parameters = method.GetGenericParameters();
            if (parameters.Count == 0) return true;
            const GenericParameterAttributes supported = GenericParameterAttributes.SpecialConstraintMask;
            List<GenericBound> result = [];
            foreach (GenericParameterHandle handle in parameters)
            {
                GenericParameter parameter = reader.GetGenericParameter(handle);
                if ((parameter.Attributes & ~supported) != 0 || parameter.Index != result.Count) return false;
                List<int> bases = [];
                foreach (GenericParameterConstraintHandle constraint in parameter.GetConstraints())
                {
                    EntityHandle type = reader.GetGenericParameterConstraint(constraint).Type;
                    if (parameter.Attributes.HasFlag(GenericParameterAttributes.NotNullableValueTypeConstraint) &&
                        MarkerAssembly(reader, identity, type, "System", "ValueType") != null) continue;
                    int parent = ParentId(type, parameters.Count);
                    if (parent == 0) return false;
                    bases.Add(parent);
                }
                result.Add(new(parameter.Attributes, bases.ToArray()));
            }
            if (result.Any(b => b.Flags != 0 || b.Bases.Length != 0)) bounds = result.ToArray();
            return true;
        }

        static bool IsVector(BlobReader signature) => signature.ReadSignatureTypeCode() == SignatureTypeCode.SZArray;

        string ReadModifier(ref BlobReader signature, string name, string space = "System.Runtime.CompilerServices")
        {
            BlobReader copy = signature;
            if (copy.ReadSignatureTypeCode() != SignatureTypeCode.RequiredModifier) return null;
            string assembly = MarkerAssembly(reader, identity, copy.ReadTypeHandle(), space, name);
            if (assembly != null) signature = copy;
            return assembly;
        }

        void TrackRequired(int id, StringHandle name, CustomAttributeHandleCollection attributes)
        {
            if (!HasAttribute(attributes, "System.Runtime.CompilerServices", "RequiredMemberAttribute")) return;
            if (!requirements.TryGetValue(id, out HashSet<string> names)) requirements.Add(id, names = []);
            names.Add(reader.GetString(name));
        }

        object ParameterDefault(MethodDefinition method, Parameter parameter, string type, DotnetReference reference)
        {
            ConstantHandle constant = parameter.GetDefaultValue();
            // A null result from ReadConstant means the signature is unsupported.
            object fallback = reader.GetConstant(constant).TypeCode == ConstantTypeCode.NullReference &&
                (MlirClrType.SupportsNullAnnotation(type) || reference.ReferenceSlot(type, types)) ? DBNull.Value : ReadConstant(constant, type);
            const string space = "System.Runtime.CompilerServices";
            CustomAttributeHandleCollection attributes = parameter.GetCustomAttributes();
            if (attributes.Count == 0) return fallback;
            if (attributes.Count == 1 && HasAttribute(attributes, space, "NullableAttribute")) return fallback;
            if (type == "i32" && HasAttribute(attributes, space, "CallerLineNumberAttribute"))
                return new CallerInfo(CallerKind.Line);
            if (type != "!tsnet.string") return null;
            if (HasAttribute(attributes, space, "CallerFilePathAttribute")) return new CallerInfo(CallerKind.File);
            if (HasAttribute(attributes, space, "CallerMemberNameAttribute")) return new CallerInfo(CallerKind.Member);
            foreach (CustomAttributeHandle attr in attributes)
            {
                EntityHandle marker = AttributeType(reader, attr);
                if (marker.IsNil || MarkerAssembly(reader, identity, marker, space, "CallerArgumentExpressionAttribute") == null) continue;
                BlobReader blob = reader.GetBlobReader(reader.GetCustomAttribute(attr).Value);
                if (blob.ReadUInt16() != 1) return null;
                string name = blob.ReadSerializedString();
                foreach (ParameterHandle handle in method.GetParameters())
                {
                    Parameter target = reader.GetParameter(handle);
                    if (target.SequenceNumber != 0 && !target.Name.IsNil && reader.GetString(target.Name) == name)
                        return new CallerInfo(CallerKind.Expression, target.SequenceNumber - 1, fallback);
                }
            }
            return null;
        }

        byte[] Nullability(CustomAttributeHandleCollection attributes, bool context)
        {
            string name = context ? "NullableContextAttribute" : "NullableAttribute";
            foreach (CustomAttributeHandle attr in attributes)
            {
                EntityHandle marker = AttributeType(reader, attr);
                if (marker.IsNil || !FrameworkAssembly(MarkerAssembly(reader, identity, marker,
                    "System.Runtime.CompilerServices", name))) continue;
                BlobReader blob = reader.GetBlobReader(reader.GetCustomAttribute(attr).Value);
                if (blob.ReadUInt16() != 1) throw new BadImageFormatException("Invalid " + name);
                if (!context && blob.RemainingBytes != 3)
                {
                    int flags = blob.ReadInt32();
                    if (flags < 1 || flags != blob.RemainingBytes - 2) throw new BadImageFormatException("Invalid " + name);
                    return blob.ReadBytes(flags);
                }
                return [blob.ReadByte()];
            }
            return null;
        }

        string[] TupleNames(CustomAttributeHandleCollection attributes)
        {
            foreach (CustomAttributeHandle attr in attributes)
            {
                EntityHandle marker = AttributeType(reader, attr);
                if (marker.IsNil || !FrameworkAssembly(MarkerAssembly(reader, identity, marker,
                    "System.Runtime.CompilerServices", "TupleElementNamesAttribute"))) continue;
                BlobReader blob = reader.GetBlobReader(reader.GetCustomAttribute(attr).Value);
                if (blob.ReadUInt16() != 1) throw new BadImageFormatException("Invalid tuple attribute");
                int length = blob.ReadInt32();
                if (length <= 0 || length > blob.RemainingBytes - 2) throw new BadImageFormatException("Invalid tuple name count");
                string[] names = new string[length];
                for (int i = 0; i < names.Length; i++) names[i] = blob.ReadSerializedString();
                return names;
            }
            return null;
        }

        bool ReadOnlyMarker(CustomAttributeHandleCollection attributes) => attributes.Any(attribute =>
        {
            EntityHandle parent = AttributeType(reader, attribute);
            return !parent.IsNil && FrameworkAssembly(MarkerAssembly(reader, identity, parent,
                "System.Runtime.CompilerServices", "IsReadOnlyAttribute"));
        });

        bool HasAttribute(CustomAttributeHandleCollection attributes, string space, string name)
        {
            foreach (CustomAttributeHandle attr in attributes)
            {
                EntityHandle parent = AttributeType(reader, attr);
                if (!parent.IsNil && MarkerAssembly(reader, identity, parent, space, name) != null) return true;
            }
            return false;
        }

        bool HasParamArray(MethodDefinition method, int count)
        {
            foreach (ParameterHandle id in method.GetParameters())
            {
                Parameter parameter = reader.GetParameter(id);
                if (parameter.SequenceNumber != count) continue;
                return HasAttribute(parameter.GetCustomAttributes(), "System", "ParamArrayAttribute");
            }
            return false;
        }

        object ReadConstant(ConstantHandle handle, string type)
        {
            Constant constant = reader.GetConstant(handle);
            BlobReader data = reader.GetBlobReader(constant.Value);
            if (type == null) return null;
            return (MlirClrType.StackType(type), constant.TypeCode) switch
            {
                ("i64", ConstantTypeCode.Int64) => data.ReadInt64(),
                ("ui64", ConstantTypeCode.UInt64) => data.ReadUInt64(),
                ("i32", ConstantTypeCode.UInt32) => data.ReadUInt32(),
                ("i32", ConstantTypeCode.Int32) => data.ReadInt32(),
                ("i32", ConstantTypeCode.Byte) => (int)data.ReadByte(),
                ("i32", ConstantTypeCode.SByte) => (int)data.ReadSByte(),
                ("i32", ConstantTypeCode.Int16) => (int)data.ReadInt16(),
                ("i32", ConstantTypeCode.Char) => (int)data.ReadUInt16(),
                ("i32", ConstantTypeCode.UInt16) => (int)data.ReadUInt16(),
                ("f64", ConstantTypeCode.Single) => (double)data.ReadSingle(),
                ("f64", ConstantTypeCode.Double) => data.ReadDouble(),
                ("i1", ConstantTypeCode.Boolean) => data.ReadBoolean(),
                ("!tsnet.string", ConstantTypeCode.String) => data.ReadUTF16(data.Length),
                _ => null
            };
        }

        string ClassType(EntityHandle handle)
        {
            int index = ClassId(handle);
            return index == 0 ? null : types[index - 1].SignatureName(index);
        }

        int ParentId(EntityHandle handle, int arity = 0) => handle.Kind == HandleKind.TypeSpecification
            ? MlirClrType.ImportIndex(Specification(handle, arity)) : ClassId(handle);

        string Specification(EntityHandle handle, int arity)
        {
            BlobReader signature = reader.GetBlobReader(reader.GetTypeSpecification((TypeSpecificationHandle)handle).Signature);
            string name = ReadType(ref signature, arity);
            return signature.RemainingBytes == 0 ? name : null;
        }

        int ClassId(EntityHandle handle) => TypeIdentity(reader, identity, handle) is MlirClrType type
            ? ids.GetValueOrDefault(forwarders.Resolve(type)) : 0;

        string ReadInstance(ref BlobReader signature, int arity, int depth)
        {
            if (depth > 127 || signature.ReadSignatureTypeCode() != SignatureTypeCode.TypeHandle) return null;
            int definition = ClassId(signature.ReadTypeHandle());
            int count = signature.ReadCompressedInteger();
            if (definition == 0 || count is < 1 or > 17 || types[definition - 1].Arity != count) return null;
            string[] arguments = new string[count];
            for (int i = 0; i < count; i++)
            {
                string element = ReadType(ref signature, arity, depth + 1);
                if (element is null or "void" || MlirClrType.PointerElement(element) != null) return null;
                arguments[i] = element;
            }
            return instances.Construct(definition, arguments);
        }

        string ReadArray(ref BlobReader signature, SignatureTypeCode shape, int arity, int depth = 1)
        {
            if (signature.RemainingBytes == 0 || depth > 127) return null;
            string element = signature.ReadSignatureTypeCode() switch
            {
                SignatureTypeCode.GenericTypeParameter => "!clr.t" + signature.ReadCompressedInteger(),
                SignatureTypeCode.GenericTypeInstance => ReadInstance(ref signature, arity, depth + 1),
                SignatureTypeCode nested when nested is SignatureTypeCode.Array or SignatureTypeCode.SZArray =>
                    ReadArray(ref signature, nested, arity, depth + 1),
                SignatureTypeCode.GenericMethodParameter when signature.ReadCompressedInteger() is int index && index < arity => "!clr.m" + index,
                SignatureTypeCode code when IntegerType(code) is string integer => integer,
                SignatureTypeCode.Single => "float", SignatureTypeCode.Double => "f64",
                SignatureTypeCode.Boolean => "i1",
                SignatureTypeCode.String => "!tsnet.string",
                SignatureTypeCode.Object when objectId > 0 => MlirClrType.StorageName(objectId),
                SignatureTypeCode.TypeHandle when ClassType(signature.ReadTypeHandle()) is string type &&
                    (MlirClrType.ImportIndex(type) > 0 || MlirClrType.StructIndex(type) > 0 || MlirClrType.EnumIndex(type, out _)) => type,
                _ => null
            };
            if (element == null) return null;
            if (shape == SignatureTypeCode.SZArray) return MlirClrType.Rectangular(element, 1);
            int rank = signature.ReadCompressedInteger();
            if (rank is < 2 or > 32 || signature.ReadCompressedInteger() != 0 || signature.ReadCompressedInteger() != rank) return null;
            for (int i = 0; i < rank; i++) if (signature.ReadCompressedSignedInteger() != 0) return null;
            return MlirClrType.Rectangular(element, rank);
        }

        string ReadType(ref BlobReader signature, int arity, int depth = 1) => depth > 127 ? null : signature.ReadSignatureTypeCode() switch
        {
            SignatureTypeCode.GenericTypeParameter => "!clr.t" + signature.ReadCompressedInteger(),
            SignatureTypeCode.GenericTypeInstance => ReadInstance(ref signature, arity, depth),
            SignatureTypeCode.Pointer => instances.Pointer(ReadType(ref signature, arity, depth + 1)),
            SignatureTypeCode shape when shape is SignatureTypeCode.Array or SignatureTypeCode.SZArray =>
                ReadArray(ref signature, shape, arity, depth),
            SignatureTypeCode.Single => "float", SignatureTypeCode.Double => "f64", SignatureTypeCode.Boolean => "i1",
            SignatureTypeCode.String => "!tsnet.string", SignatureTypeCode.Void => "void",
            SignatureTypeCode.Object when objectId > 0 => MlirClrType.StorageName(objectId),
            SignatureTypeCode.TypeHandle => ClassType(signature.ReadTypeHandle()),
            SignatureTypeCode.GenericMethodParameter when signature.ReadCompressedInteger() is int index && index < arity => "!clr.m" + index,
            SignatureTypeCode code => IntegerType(code)
        };
    }

    static string IntegerType(SignatureTypeCode code) => code switch
    {
        SignatureTypeCode.IntPtr => "nint", SignatureTypeCode.UIntPtr => "nuint",
        SignatureTypeCode.Int32 => "i32", SignatureTypeCode.UInt32 => "uint",
        SignatureTypeCode.Int64 => "i64", SignatureTypeCode.UInt64 => "ui64",
        SignatureTypeCode.Byte => "byte", SignatureTypeCode.SByte => "sbyte",
        SignatureTypeCode.Int16 => "short", SignatureTypeCode.UInt16 => "ushort", SignatureTypeCode.Char => "char",
        _ => null
    };

    // '$' is valid in TypeScript but excluded from imported CLR identifiers.
    // Escape only projected names, leaving module paths and metadata intact.
    static string BindingName(string name) => ReservedParameter(name) || name is
        "any" or "unknown" or "never" or "number" or "bigint" or "boolean" or "string" or "symbol" or
        "object" or "undefined" or "intrinsic" or "constructor" or "prototype" ? "$" + name : name;

    static bool ReservedParameter(string name) => name is
        "arguments" or "await" or "break" or "case" or "catch" or "class" or "const" or "continue" or
        "debugger" or "default" or "delete" or "do" or "else" or "enum" or "eval" or "export" or
        "extends" or "false" or "finally" or "for" or "function" or "if" or "implements" or "import" or
        "in" or "instanceof" or "interface" or "let" or "new" or "null" or "package" or "private" or
        "protected" or "public" or "return" or "static" or "super" or "switch" or "this" or "throw" or
        "true" or "try" or "typeof" or "var" or "void" or "while" or "with" or "yield";

    internal static bool Identifier(string name) => name.Length != 0 && !char.IsDigit(name[0]) &&
        name.All(c => c == '_' || char.IsLetterOrDigit(c));
}
