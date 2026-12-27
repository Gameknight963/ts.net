using System.Reflection;
using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal static partial class CompilerFunctions
{
    static (string, ParameterAttributes) ParameterMode(string type, int mode, MlirClrType[] types) => mode switch
    {
        0 => (type, ParameterAttributes.None),
        5 when MlirClrType.SupportsNullAnnotation(type) => (type, ParameterAttributes.None),
        5 => throw new CompilationException("CLR null unions require a reference type"),
        4 => (MlirClrType.Pointer(type, types) ?? throw new CompilationException("Ptr requires an unmanaged element type"), ParameterAttributes.None),
        1 or 2 or 3 when type != "void" => (MlirClrType.Reference(type),
            mode == 1 ? ParameterAttributes.None : mode == 2 ? ParameterAttributes.In : ParameterAttributes.Out),
        _ => throw new CompilationException("Invalid CLR reference")
    };

    static bool SameTupleNames(MlirMethodExport left, MlirMethodExport right) =>
        (left.TupleNames?.Count ?? 0) == (right.TupleNames?.Count ?? 0) &&
        (left.TupleNames == null || left.TupleNames.All(pair =>
            right.TupleNames.TryGetValue(pair.Key, out string[] names) && pair.Value.SequenceEqual(names)));

    static bool SameDirections(MlirMethodExport left, MlirMethodExport right) =>
        left.ReadOnlyReturn == right.ReadOnlyReturn &&
        left.Parameters.Select(p => p.Direction).SequenceEqual(right.Parameters.Select(p => p.Direction));

    static void CheckOverrides(Compiler compiler)
    {
        MlirClrType[] types = compiler.DotnetClasses;
        ILookup<string, DotnetReference> declared = compiler.DotnetReferences
            .Where(m => m.ClassType != null && !m.StaticAccessor && m.DeclaredHere).ToLookup(m => m.ClassType);
        DotnetTypeInstances instances = new(types);
        // Compare the inherited signatures as seen by the subclass. Keep the
        // original generic slots on references used to emit calls.
        IEnumerable<DotnetReference> InheritedMembers(int parent)
        {
            MlirClrType type = types[parent - 1];
            if (type.Definition == 0) return declared[MlirClrType.StorageName(parent)];
            string owner = MlirClrType.StorageName(type.Definition);
            return declared[owner].Select(member =>
            {
                MlirMethodExport method = member.Method;
                string[] slots = Enumerable.Range(0, method.GenericParameters.Length).Select(i => "!clr.m" + i).ToArray();
                MlirClrCall call = instances.Bind(new(method, slots, null, member.Member, owner, TypeArguments: type.TypeArguments));
                return member with { Method = method with
                {
                    Result = call.Resolve(method.Result),
                    Parameters = method.Parameters.Select(p => p with { Type = call.Resolve(p.Type) }).ToArray(),
                    Bounds = method.Bounds?.Select(row => row.Select(bound =>
                        MlirClrType.ImportIndex(call.Resolve(MlirClrType.StorageName(bound)))).ToArray()).ToArray()
                } };
            });
        }

        ILookup<int, KeyValuePair<int, MlirMethodExport>> bodies = compiler.DotnetMemberBodies.ToLookup(entry => entry.Value.InstanceType);
        for (int i = 0; i < types.Length; i++)
        {
            MlirClrType type = types[i];
            if (!type.IsExportedType || type.BaseType == 0) continue;
            int[] ancestors = MlirClrType.Hierarchy(types, type.BaseType, false).ToArray();
            Dictionary<int, DotnetReference[]> inherited = ancestors.ToDictionary(parent => parent, parent => InheritedMembers(parent).ToArray());
            foreach (int parent in ancestors)
            {
                if (parent == i + 1) throw new CompilationException("Circular CLR base type");
                foreach (string name in type.DeclaredFields.Keys)
                    if (inherited[parent].Any(m =>
                            m.Member == ClrMember.FieldGet && m.Method.Method == name ||
                            m.Member == ClrMember.Getter && m.Method.Method == "get_" + name))
                        throw new CompilationException($"Field {type.Name}.{name} would hide inherited storage");
            }
            foreach ((int symbol, MlirMethodExport method) in bodies[i + 1])
            {
                if (method.Method == ".ctor") continue;
                DotnetReference match = null;
                bool foundName = false;
                foreach (int parent in ancestors)
                {
                    foreach (DotnetReference candidate in inherited[parent])
                    {
                        if (candidate.Member is not (ClrMember.Method or ClrMember.Getter or ClrMember.Setter) ||
                            candidate.Method.Method != method.Method || candidate.Method.Access == MethodAttributes.Private) continue;
                        foundName = true;
                        if (candidate.Method.GenericParameters.Length != method.GenericParameters.Length ||
                            !candidate.Method.Parameters.Select(p => p.Type).SequenceEqual(method.Parameters.Select(p => p.Type))) continue;
                        if (match != null) throw new CompilationException($"Ambiguous CLR override {type.Name}.{method.Method}");
                        match = candidate;
                    }
                    if (match != null) break;
                }
                if (!foundName) continue;
                if (match != null && match.Method.DeclaringType == 0 && !match.Overridable)
                    throw new CompilationException($"Cannot override nonvirtual or sealed CLR member {match.Method.Type}.{method.Method}");
                if (match == null || match.HasSpecialConstraints || match.Method.Access != method.Access ||
                    (match.Indexer || match.Member is ClrMember.Getter or ClrMember.Setter) != method.Accessor ||
                    match.Indexer != method.Indexer || match.Method.EventName != method.EventName ||
                    match.Method.Result != method.Result || !SameDirections(match.Method, method) || !SameTupleNames(match.Method, method) ||
                    !Enumerable.Range(0, method.GenericParameters.Length).All(slot =>
                        method.Bounds[slot].ToHashSet().SetEquals(match.Method.Bounds[slot])))
                    throw new CompilationException($"Override {type.Name}.{method.Method} must match the inherited CLR signature");
                compiler.DotnetMemberBodies[symbol] = method with { Override = true };
            }
            // A concrete base has already satisfied the obligations above it.
            // Only methods that reuse an inherited slot can implement it.
            List<MlirMethodExport> implementations = bodies[i + 1]
                .Select(entry => compiler.DotnetMemberBodies[entry.Key]).Where(m => m.Override).ToList();
            foreach (int parent in ancestors.TakeWhile(id => types[id - 1].IsAbstract))
            {
                MlirClrType ancestor = types[parent - 1];
                DotnetReference[] methods = inherited[parent];
                if (methods.Count(m => m.AbstractMember) != ancestor.AbstractMemberCount)
                    throw new CompilationException($"Some abstract members of {ancestor.Name} are unavailable");
                foreach (DotnetReference required in methods.Where(m => m.AbstractMember))
                {
                    MlirMethodExport method = required.Method;
                    if (!implementations.Any(m => m.Method == method.Method && m.Result == method.Result &&
                        m.GenericParameters.Length == method.GenericParameters.Length &&
                        m.Parameters.Select(p => p.Type).SequenceEqual(method.Parameters.Select(p => p.Type))))
                        throw new CompilationException($"{type.Name} must implement abstract member {ancestor.Name}.{method.Method}");
                }
                implementations.AddRange(methods.Where(m => m.ReusesSlot).Select(m => m.Method));
            }
        }
    }

    static void CheckOperators(Compiler compiler)
    {
        MlirClrType[] types = compiler.DotnetClasses;
        foreach (IGrouping<int, MlirMethodExport> group in compiler.DotnetMemberBodies.Values
            .Where(m => m.Operator).GroupBy(m => m.DeclaringType))
        {
            int owner = group.Key;
            string containing = MlirClrType.StorageName(owner);
            HashSet<(string From, string To)> conversions = [];
            foreach (MlirMethodExport method in group)
            {
                string name = method.Method;
                bool isChecked = name.StartsWith("op_Checked", StringComparison.Ordinal);
                string operation = isChecked ? "op_" + name[10..] : name;
                string[] parameters = method.Parameters.Select(p => p.Type).ToArray();
                bool conversion = operation is "op_Implicit" or "op_Explicit";
                int arity = operation switch
                {
                    "op_Implicit" or "op_Explicit" or "op_True" or "op_False" or "op_UnaryNegation" or
                    "op_UnaryPlus" or "op_LogicalNot" or "op_OnesComplement" or "op_Increment" or "op_Decrement" => 1,
                    "op_Addition" or "op_Subtraction" or "op_Multiply" or "op_Division" or "op_Modulus" or
                    "op_BitwiseAnd" or "op_BitwiseOr" or "op_ExclusiveOr" or "op_LeftShift" or "op_RightShift" or
                    "op_UnsignedRightShift" or "op_LessThan" or "op_GreaterThan" or "op_LessThanOrEqual" or
                    "op_GreaterThanOrEqual" or "op_Equality" or "op_Inequality" => 2,
                    _ => 0
                };
                string label = $"{method.Type}.{name}";
                if (arity == 0 || isChecked && operation is not ("op_Addition" or "op_Subtraction" or "op_Multiply" or
                    "op_Division" or "op_UnaryNegation" or "op_Increment" or "op_Decrement" or "op_Explicit"))
                    throw new CompilationException($"Unsupported CLR operator {label}");
                if (parameters.Length != arity || method.Result == "void" ||
                    (conversion ? (parameters[0] == containing) == (method.Result == containing) : !parameters.Contains(containing)))
                    throw new CompilationException($"Invalid operands or result for CLR operator {label}");
                if (conversion)
                {
                    int other = MlirClrType.ImportIndex(parameters[0] == containing ? method.Result : parameters[0]);
                    if (other != 0 && (types[other - 1].IsInterface ||
                        MlirClrType.CanUpcast(types, owner, other) || MlirClrType.CanUpcast(types, other, owner)))
                        throw new CompilationException($"Cannot convert to or from a base class, derived class or interface in {label}");
                    if (!isChecked && !conversions.Add((parameters[0], method.Result)))
                        throw new CompilationException($"Duplicate conversion for {label}");
                }
                if ((operation is "op_LeftShift" or "op_RightShift" or "op_UnsignedRightShift") && parameters[0] != containing ||
                    (operation is "op_True" or "op_False") && method.Result != "i1" ||
                    (operation is "op_Increment" or "op_Decrement") && !MlirClrType.CanUpcast(types, MlirClrType.ImportIndex(method.Result), owner))
                    throw new CompilationException($"Invalid CLR operator signature for {label}");
                string pair = isChecked ? operation : operation switch
                {
                    "op_True" => "op_False", "op_False" => "op_True",
                    "op_Equality" => "op_Inequality", "op_Inequality" => "op_Equality",
                    "op_LessThan" => "op_GreaterThan", "op_GreaterThan" => "op_LessThan",
                    "op_LessThanOrEqual" => "op_GreaterThanOrEqual", "op_GreaterThanOrEqual" => "op_LessThanOrEqual",
                    _ => null
                };
                if (pair != null && !group.Any(m => m.Method == pair && m.Result == method.Result &&
                    m.Parameters.Select(p => p.Type).SequenceEqual(parameters)))
                    throw new CompilationException($"CLR operator {label} requires a matching {pair}");
            }
        }
    }

    static void CheckImplementedContracts(Compiler compiler)
    {
        MlirClrType[] types = compiler.DotnetClasses;
        DotnetTypeInstances instances = new(types);
        DotnetReference[] members = compiler.DotnetReferences;
        for (int index = 0; index < types.Length; index++)
        {
            MlirClrType type = types[index];
            if (type.Definition != 0 || type.DeclaredFields == null || type.Interfaces.Length == 0) continue;
            string owner = type.OwnerName(index + 1);
            HashSet<string> properties = new(StringComparer.Ordinal);
            foreach (int parent in type.Interfaces.SelectMany(id => MlirClrType.Hierarchy(types, id, true)).Distinct())
            {
                MlirClrType contract = types[parent - 1];
                int id = contract.Definition != 0 ? contract.Definition : parent;
                string signature = types[id - 1].OwnerName(id);
                DotnetReference[] required = members.Where(member => member.ClassType == signature &&
                    member.AbstractMember && member.DeclaredHere).ToArray();
                if (required.Length != types[id - 1].AbstractMemberCount)
                    throw new CompilationException($"Cannot implement {contract.Name} because some abstract signatures are unavailable");
                foreach (DotnetReference declaration in required)
                {
                    MlirMethodExport method = declaration.Method;
                    if (declaration.HasSpecialConstraints)
                        throw new CompilationException($"Cannot implement {contract.Name}.{method.Method} with special CLR constraints");
                    string[] slots = Enumerable.Range(0, method.GenericParameters.Length).Select(i => "!clr.m" + i).ToArray();
                    MlirClrCall call = instances.Bind(new(method, slots, null, declaration.Member, signature,
                        TypeArguments: contract.TypeArguments));
                    string result = call.Resolve(method.Result);
                    if (declaration.Member is ClrMember.Getter or ClrMember.Setter)
                    {
                        string name = method.Method[4..];
                        string storage = declaration.Member == ClrMember.Getter ? result : call.Resolve(method.Parameters[0].Type);
                        if (!declaration.Indexer && type.DeclaredFields.TryGetValue(name, out MlirFieldExport field) &&
                            field.Access == FieldAttributes.Public && field.Type == storage)
                        {
                            int position = declaration.Member == ClrMember.Getter ? 0 : 1;
                            if (!(field.TupleNames ?? []).SequenceEqual(method.TupleNames?.GetValueOrDefault(position) ?? []))
                                throw new CompilationException($"Tuple names for {type.Name}.{name} must match {contract.Name}.{name}");
                            if (field.ReadOnly && declaration.Member == ClrMember.Setter)
                                throw new CompilationException($"Readonly field {type.Name}.{name} cannot implement writable property {contract.Name}.{name}");
                            properties.Add(name);
                            continue;
                        }
                    }
                    if (compiler.DotnetMemberBodies.Values.Any(body => body.InstanceType == index + 1 &&
                        body.Access == MethodAttributes.Public && body.Indexer == declaration.Indexer &&
                        body.Accessor == (declaration.Indexer || declaration.Member is ClrMember.Getter or ClrMember.Setter) &&
                        body.EventName == method.EventName && body.Method == method.Method && body.Result == result && body.GenericParameters.Length == method.GenericParameters.Length &&
                        Enumerable.Range(0, slots.Length).All(i => body.Bounds[i].ToHashSet().SetEquals(
                            method.Bounds[i].Select(bound => MlirClrType.ImportIndex(call.Resolve(MlirClrType.StorageName(bound)))))) &&
                        SameDirections(body, method) && SameTupleNames(body, method) &&
                        body.Parameters.Select(p => p.Type).SequenceEqual(method.Parameters.Select(p => call.Resolve(p.Type)))))
                        continue;
                    throw new CompilationException($"{type.Name} must implement the exact CLR signature of {contract.Name}.{method.Method}");
                }
            }
            if (properties.Count == 0) continue;
            types[index] = type with { ImplementedProperties = properties };
            for (int i = 0; i < members.Length; i++)
            {
                DotnetReference field = members[i];
                if (field.ClassType != owner || field.StaticAccessor) continue;
                if (field.Member == ClrMember.Method && (field.Method.Method.StartsWith("get_", StringComparison.Ordinal) ||
                    field.Method.Method.StartsWith("set_", StringComparison.Ordinal)) && properties.Contains(field.Method.Method[4..]))
                    throw new CompilationException($"CLR property accessor conflicts with {type.Name}.{field.Method.Method}");
                if (!properties.Contains(field.Method.Method)) continue;
                bool getter = field.Member == ClrMember.FieldGet;
                if (!getter && type.DeclaredFields[field.Method.Method].ReadOnly)
                {
                    members[i] = field with { Method = field.Method with { Method = MlirClrType.BackingField(field.Method.Method) } };
                    continue;
                }
                members[i] = field with
                {
                    Member = getter ? ClrMember.Getter : ClrMember.Setter,
                    Method = field.Method with { Method = (getter ? "get_" : "set_") + field.Method.Method }
                };
            }
        }
    }

    // Bind the selected overload after numeric overload resolution. A forwarding
    // constructor leaves the initializer at the outer new expression.
    static void BindBaseConstructors(Compiler compiler, Dictionary<int, (int Symbol, int Call, bool Forward)> constructors)
    {
        foreach (int index in constructors.Keys.ToArray()) Bind(index);

        void Bind(int index)
        {
            if (!constructors.Remove(index, out (int Symbol, int Call, bool Forward) derived)) return;
            if (!compiler.DotnetBaseCalls.Contains(derived.Call))
                throw new CompilationException("Missing CLR base constructor call");
            int parent = compiler.DotnetCalls[derived.Call].Reference - 1;
            Bind(parent);
            DotnetReference target = compiler.DotnetReferences[parent];
            if (target.Member != ClrMember.Constructor) throw new CompilationException("Invalid CLR base constructor");
            bool setsRequired = target.SetsRequiredMembers || !derived.Forward && target.RequiredNames is { Count: > 0 };
            compiler.DotnetReferences[index] = compiler.DotnetReferences[index] with
            {
                ImplicitArguments = derived.Forward ? target.ImplicitArguments : null,
                Initializers = derived.Forward ? target.Initializers : null,
                RequiredNames = derived.Forward ? target.RequiredNames : null,
                SetsRequiredMembers = setsRequired
            };
            if (setsRequired)
                compiler.DotnetMemberBodies[derived.Symbol] = compiler.DotnetMemberBodies[derived.Symbol] with { SetsRequiredMembers = true };
        }
    }

    static void ValidateStructFields(MlirClrType[] types, int start, int count)
    {
        if (count == 0) return;
        HashSet<int> active = [];
        HashSet<int> complete = [];
        for (int i = start; i < start + count; i++)
            if (types[i].IsStruct) Visit(i);

        bool Visit(int index)
        {
            MlirClrType type = types[index];
            if (complete.Contains(index)) return type.IsUnmanaged;
            if (!active.Add(index)) throw new CompilationException($"Recursive CLR struct layout for {type.Name}");
            if (active.Count > 256) throw new CompilationException("CLR struct layout is nested too deeply");
            bool unmanaged = true;
            if (type.DeclaredFields != null)
            {
                foreach (MlirFieldExport field in type.DeclaredFields.Values)
                {
                    int nested = MlirClrType.StructIndex(field.Type);
                    unmanaged &= nested != 0 ? Visit(nested - 1) : MlirClrType.Pointer(field.Type, types) != null;
                }
                types[index] = type with { IsUnmanaged = unmanaged };
            }
            else
            {
                // A constructed value type can reintroduce an enclosing struct by value.
                foreach (string argument in type.TypeArguments ?? [])
                    if (MlirClrType.StructIndex(argument) is > 0 and int nested) Visit(nested - 1);
                unmanaged = type.IsUnmanaged;
            }
            active.Remove(index);
            complete.Add(index);
            return unmanaged;
        }
    }

    static MlirClrType ReadContract(IrReader reader, MlirClrType[] types, int index,
        Func<int, string> resolve, Func<int, int, byte[]> signatureFlags, HashSet<int> pointerElements,
        Dictionary<(int Owner, bool Static, string Name), string[]> fieldTags, List<DotnetReference> members, Dictionary<int, MlirMethodExport> bodies,
        Dictionary<int, (int Symbol, int Call, bool Forward)> constructors)
    {
        // A referenced struct may be declared later. Check its instance fields
        // once every contract is available, before lowering any method bodies.
        (string, ParameterAttributes) MemberType(string type, int mode)
        {
            if (mode == 4 && MlirClrType.StructIndex(type) is > 0 and int element)
            {
                pointerElements.Add(element);
                return (MlirClrType.StructPointer(element), ParameterAttributes.None);
            }
            return ParameterMode(type, mode, types);
        }

        MlirClrType contract = types[index];
        string owner = contract.OwnerName(index + 1);
        string category = contract.IsInterface ? "interface" : contract.IsStruct ? "struct" : "class";
        string[][] typeBounds = new string[contract.Arity][];
        for (int i = 0; i < typeBounds.Length; i++)
            typeBounds[i] = ReadGenericBounds(reader, types, resolve).Select(MlirClrType.StorageName).ToArray();
        int baseType = reader.id();
        if (baseType != 0)
        {
            baseType = MlirClrType.ImportIndex(resolve(baseType));
            if (contract.IsStruct) throw new CompilationException("CLR structs cannot extend a base class");
            if (contract.IsInterface || baseType == 0 || types[baseType - 1] is { IsSealed: true } or { IsInterface: true })
                throw new CompilationException($"Invalid CLR base type for {contract.Name}");
        }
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
        Dictionary<string, MlirFieldExport> fields = [];
        Dictionary<string, (string Type, bool Static)> propertyTypes = [];
        string indexerName = null;
        Dictionary<string, (string Type, MethodAttributes Access, bool Read)> indexers = [];
        bool isStatic = false;
        MethodAttributes access = MethodAttributes.Public;
        Dictionary<string, MlirFieldExport> staticFields = [];
        bool readOnlyReturn = false;
        byte[] returnFlags = null;
        Dictionary<int, string[]> tupleNames = null;
        string[] ReadNames(string signature) => reader.TupleNames() is string[] names
            ? DotnetReference.TupleLabels(signature, types, names, exporting: true) : null;
        int count = reader.id();
        for (int i = 0; i < count; i++)
        {
            string name = reader.Name();
            if (!DotnetReference.Identifier(name) && (contract.IsInterface || name is not (".ctor" or "<Initialize>")))
                throw new CompilationException($"Invalid CLR {category} member {contract.Name}.{name}");
            int resultId = reader.id();
            string resultType = resolve(resultId);
            int resultMode = reader.id();
            (string type, ParameterAttributes resultDirection) = MemberType(resultType, resultMode);
            string[] resultNames = ReadNames(type);
            tupleNames = resultNames == null ? null : new() { [0] = resultNames };
            returnFlags = signatureFlags(resultId, resultMode);
            readOnlyReturn = resultDirection == ParameterAttributes.In;
            if (resultDirection == ParameterAttributes.Out) throw new CompilationException("Cannot return a CLR out reference");
            int symbol = reader.id();
            bool paramArray = false;
            int origin = 0;
            if (name == ".ctor" && baseType != 0)
            {
                constructors.Add(members.Count, (symbol, reader.id(), reader.id() != 0));
                origin = reader.id();
                paramArray = reader.id() != 0;
            }
            isStatic = reader.id() != 0;
            access = (MethodAttributes)reader.id();
            if (origin != 0)
            {
                if (origin > members.Count || members[origin - 1].Member != ClrMember.Constructor)
                    throw new CompilationException("Invalid forwarded constructor");
                access = members[origin - 1].Method.Access;
            }
            if (contract.IsStruct && access == MethodAttributes.Family)
                throw new CompilationException("CLR structs cannot declare protected members");
            if (name == "<Initialize>" ? access != MethodAttributes.Assembly || !isStatic :
                access is not (MethodAttributes.Public or MethodAttributes.Private or MethodAttributes.Family))
                throw new CompilationException($"Invalid visibility on {contract.Name}.{name}");
            // 1/2 describe a field or interface property. 3/4 carry a getter or setter body.
            int property = reader.id();
            string operatorName = property == 7 ? reader.Name() : null;
            if (property is 1 or 2 && reader.Strings() is { Length: > 0 } tags)
                fieldTags.Add((index, isStatic, name), tags);
            if (!contract.IsInterface && property is 1 or 2)
            {
                FieldAttributes attributes = (FieldAttributes)access;
                if (property == 1) attributes |= FieldAttributes.InitOnly;
                (isStatic ? staticFields : fields).Add(name, new(type, attributes, returnFlags, resultNames));
                string field = isStatic ? MlirClrType.BackingField(name) : name;
                MlirMethodExport get = new(contract.Namespace, contract.Name, field, [], type, [])
                    { DeclaringType = index + 1, StaticMember = isStatic, ReturnNullability = returnFlags };
                MlirMethodExport set = get with { Parameters = [new("value", type, Nullability: returnFlags)], Result = "void", ReturnNullability = null };
                members.Add(new(contract.Assembly, get, ClrMember.FieldGet, owner, isStatic) { ReadOnlyField = property == 1 });
                members.Add(new(contract.Assembly, set, ClrMember.FieldSet, owner, isStatic));
                continue;
            }
            if (property is 1 or 2)
            {
                Add("get_" + name, [], type, ClrMember.Getter);
                if (resultNames != null) tupleNames = new() { [1] = resultNames };
                if (property == 2) Add("set_" + name, [new("value", type, Nullability: returnFlags)], "void", ClrMember.Setter);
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
            {
                string parameter = reader.Name();
                int parameterId = reader.id();
                string parameterType = resolve(parameterId);
                int mode = reader.id();
                (string input, ParameterAttributes direction) = MemberType(parameterType, mode);
                if (ReadNames(input) is string[] names) (tupleNames ??= []).Add(j + 1, names);
                bool requiresModifier = direction == ParameterAttributes.In && !isStatic && name != ".ctor" &&
                    access is MethodAttributes.Public or MethodAttributes.Family;
                parameters[j] = new(parameter, input, Direction: direction, ParamArray: paramArray && j == parameters.Length - 1,
                    RequiredInAssembly: requiresModifier ? "System.Runtime" : null, Nullability: signatureFlags(parameterId, mode));
            }
            if (property is 3 or 4)
            {
                bool getter = property == 3;
                if (getter && type == "void") throw new CompilationException($"Void getter {contract.Name}.{name}");
                string storage = getter ? type : parameters[0].Type;
                if (propertyTypes.TryGetValue(name, out (string Type, bool Static) previous) && previous != (storage, isStatic))
                    throw new CompilationException($"CLR accessors for {contract.Name}.{name} must have the same type");
                propertyTypes[name] = (storage, isStatic);
                Add((getter ? "get_" : "set_") + name, parameters, type, getter ? ClrMember.Getter : ClrMember.Setter, symbol: symbol);
            }
            else if (property == 7)
            {
                if (!isStatic || contract.IsInterface || access != MethodAttributes.Public || generics.Length != 0)
                    throw new CompilationException($"CLR operator {contract.Name}.{name} must be public, static and non-generic");
                Add(operatorName, parameters, type, ClrMember.Static, symbol: symbol, operatorAlias: name);
            }
            else if (property == 6)
            {
                bool read = name.StartsWith("get_", StringComparison.Ordinal);
                if (!read && !name.StartsWith("set_", StringComparison.Ordinal) || isStatic ||
                    generics.Length != 0 || !DotnetReference.Identifier(name[4..]) ||
                    (read ? parameters.Length < 1 || type == "void" : parameters.Length < 2 || type != "void"))
                    throw new CompilationException($"Expected instance get_Name or set_Name with index parameters for {contract.Name}.{name}");
                indexerName ??= name[4..];
                if (name[4..] != indexerName)
                    throw new CompilationException($"All indexers on {contract.Name} must use the same name");
                string item = read ? type : parameters[^1].Type;
                string keys = string.Join("|", parameters.Take(parameters.Length - (read ? 0 : 1)).Select(p => p.Type));
                if (indexers.TryGetValue(keys, out (string Type, MethodAttributes Access, bool Read) previous) &&
                    (previous.Type != item || previous.Access != access || previous.Read == read))
                    throw new CompilationException($"Mismatched indexer accessors for {contract.Name}.{indexerName}");
                indexers[keys] = (item, access, read);
                Add(name, parameters, type, ClrMember.Method, symbol: symbol, indexer: true);
            }
            else if (property == 5)
            {
                string eventName = name.StartsWith("add_", StringComparison.Ordinal) ? name[4..] :
                    name.StartsWith("remove_", StringComparison.Ordinal) ? name[7..] : "";
                int handler = parameters.Length == 1 ? MlirClrType.ImportIndex(parameters[0].Type) : 0;
                if (!DotnetReference.Identifier(eventName) || generics.Length != 0 || type != "void" ||
                    handler == 0 ||
                    !types[handler - 1].IsDelegate)
                    throw new CompilationException($"Expected add_Name or remove_Name with one delegate parameter and void return for {contract.Name}.{name}");
                Add(name, parameters, type, isStatic ? ClrMember.Static : ClrMember.Method, symbol: symbol, eventName: eventName);
            }
            else Add(name, parameters, type, name == ".ctor" ? ClrMember.Constructor : isStatic ? ClrMember.Static : ClrMember.Method, generics, bounds, symbol);
        }
        if (indexerName != null && (fields.ContainsKey(indexerName) || staticFields.ContainsKey(indexerName) ||
            methods.Any(m => !m.Indexer && (m.Method == indexerName || m.Method == "get_" + indexerName || m.Method == "set_" + indexerName))))
            throw new CompilationException($"CLR indexer {contract.Name}.{indexerName} conflicts with another member");
        foreach (IGrouping<string, MlirMethodExport> group in methods.Where(m => m.EventName != null).GroupBy(m => m.EventName))
        {
            string name = group.Key;
            if (group.Count() != 2 || group.Select(m => m.Method).Distinct().Count() != 2 ||
                group.Select(m => (m.StaticMember, m.Access, m.Parameters[0].Type)).Distinct().Count() != 1)
                throw new CompilationException($"CLR event {contract.Name}.{name} requires matching add_ and remove_ methods");
            if (fields.ContainsKey(name) || staticFields.ContainsKey(name) || methods.Any(m =>
                m.Method == name || m.Method == "get_" + name || m.Method == "set_" + name ||
                m.EventName == null && (m.Method == "add_" + name || m.Method == "remove_" + name)))
                throw new CompilationException($"CLR event {contract.Name}.{name} conflicts with another member");
        }
        foreach (string field in staticFields.Keys)
        {
            if (fields.ContainsKey(field) || methods.Any(m => m.Method == field ||
                m.Method == "get_" + field || m.Method == "set_" + field))
                throw new CompilationException($"Static field {contract.Name}.{field} conflicts with a CLR member");
        }
        if (contract.IsDelegate && (methods is not [{ Method: "Invoke", GenericParameters.Length: 0, StaticMember: false }] ||
            baseType != 0 || parents.Length != 0 || count != 1))
            throw new CompilationException($"Invalid CLR delegate {contract.Name}");
        return contract with { BaseType = baseType, Interfaces = parents.Distinct().ToArray(),
            ContractMethods = contract.IsInterface || contract.IsDelegate ? methods.ToArray() : null,
            AbstractMemberCount = contract.IsInterface ? methods.Count : 0,
            DeclaredFields = contract.IsInterface || contract.IsDelegate ? null : fields, ParameterBounds = typeBounds,
            StaticFields = staticFields };

        void Add(string name, MlirExportParameter[] parameters, string result, ClrMember kind, string[] generics = null, int[][] bounds = null, int symbol = 0, string eventName = null, bool indexer = false, string operatorAlias = null)
        {
            string inputs = string.Join("|", parameters.Select(p => p.Type));
            if (operatorAlias != null && name is "op_Implicit" or "op_Explicit" or "op_CheckedExplicit")
                inputs += "->" + result;
            if (!signatures.Add((name, generics?.Length ?? 0, inputs)))
                throw new CompilationException($"Duplicate CLR {category} member {contract.Name}.{name}");
            MlirMethodExport signature = new(contract.Namespace, contract.Name, name, parameters, result, generics ?? [], Bounds: bounds, ReadOnlyReturn: readOnlyReturn)
                {
                    TupleNames = tupleNames, ReturnNullability = result == "void" ? null : returnFlags, Access = access, EventName = eventName, Operator = operatorAlias != null,
                    Accessor = indexer || kind is ClrMember.Getter or ClrMember.Setter,
                    DeclaringType = symbol == 0 ? 0 : index + 1, StaticMember = isStatic
                };
            if (symbol != 0) bodies.Add(symbol, signature);
            methods.Add(signature);
            members.Add(new(contract.Assembly, signature, kind, owner, StaticAccessor: isStatic, Indexer: indexer)
                {
                    ReadOnlyReturnAssembly = readOnlyReturn ? "System.Runtime" : null,
                    AbstractMember = contract.IsInterface,
                    DelegateInvoke = contract.IsDelegate,
                    ConversionName = operatorAlias,
                    LocalBody = isStatic ? symbol : 0,
                    RestElement = parameters is [.., { ParamArray: true } last] ? MlirClrType.ArrayElementSignature(last.Type[9..^1]) : null
                });
        }
    }
}
