#nullable enable
using System.Reflection;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Security.Cryptography;

sealed class AssemblyPlan
{
    sealed record ExternalType(int Id, string Assembly, string Namespace, string Name);
    sealed class TypeRow(int id, int attributes, string name, int parent)
    {
        public string Namespace = "";
        public int EnclosingType;
        public int Id = id, Attributes = attributes, Parent = parent;
        public string Name = name;
        public List<int> Interfaces = [];
        public List<FieldRow> Fields = [];
        public List<(string Name, int[] Bounds)> GenericParameters = [];
        public List<(int Id, string Name, int Type, int Getter, int Setter)> Properties = [];
        public List<(string Name, int Type, int Add, int Remove)> Events = [];
        public List<MethodRow> Methods = [];
    }
    sealed record FieldRow(int Id, int Attributes, int Type, string Name);
    sealed record Instruction(int Code, int Operand, double Number = 0, string? Text = null, long Integer = 0);
    sealed record DebugPoint(int Instruction, string File, int Line, int Column);
    sealed record ExceptionRegion(int Start, int End, int Handler, int HandlerEnd, int? CatchType);
    sealed class MethodRow(int id, int owner, int attributes, int result, int[] parameters, string name)
    {
        public int Id = id, Owner = owner, Attributes = attributes, Result = result;
        public int[] Parameters = parameters;
        public int RequiredReturnModifier;
        public Dictionary<int, int>? RequiredParameterModifiers;
        public bool ParamArray;
        public SortedDictionary<int, int>? ParameterFlags;
        public Dictionary<int, string>? ParameterNames;
        public Dictionary<int, string?[]>? TupleNames;
        public Dictionary<int, List<(int Constructor, byte[] Blob)>>? ParameterAnnotations;
        public Dictionary<int, object>? ParameterDefaults;
        public List<(string Name, int[] Bounds)> GenericParameters = [];
        public string Name = name;
        public List<ExceptionRegion> ExceptionRegions = [];
        public List<int> Locals = [];
        public List<Instruction> Instructions = [];
        public List<DebugPoint> Locations = [];
        public SortedDictionary<int, DebugPoint> DebugOffsets = [];
        public int LocalSignature;
        public MethodImplAttributes Implementation = MethodImplAttributes.IL;
    }
    readonly List<(int Target, int Constructor, byte[] Blob)> customAttributes = [];
    readonly List<(int Method,int Constructor,string Source)> functionSources = [];
    readonly List<ExternalType> references = [];
    readonly HashSet<int> valueTypes = [];
    readonly Dictionary<int, object> fieldConstants = [];
    readonly Dictionary<int, int> pointerTypes = [];
    readonly Dictionary<int, int> byReferenceTypes = [];
    readonly Dictionary<int, (int Generic, int[] Arguments)> constructedTypes = [];
    readonly Dictionary<int, int> arrayTypes = [];
    readonly Dictionary<int, int> arrayRanks = [];
    readonly List<TypeRow> types = [];
    readonly List<MethodRow> members = [];
    readonly List<(int Id, int Method, int[] Types)> specifications = [];
    readonly List<(int Id, int Owner, int Type, int RequiredModifier, string Name)> fieldReferences = [];
    readonly Dictionary<int, TypeRow> typeRows = [];
    readonly Dictionary<int, MethodRow> methodRows = [];
    readonly List<int> extensions = [];
    readonly List<int> setsRequiredMembers = [];
    readonly Dictionary<int, EntityHandle> handles = [];
    readonly MetadataBuilder metadata = new();
    TypeReferenceHandle nullableType;
    int objectType;
    readonly int entry;
    readonly string name;
    static readonly UTF8Encoding Utf8 = new(false, true);

    internal static string Text(BinaryReader reader)
    {
        int length = reader.ReadInt32();
        if (length < 0 || length > reader.BaseStream.Length - reader.BaseStream.Position) throw new InvalidDataException("Invalid string length");
        return DecodeText(reader.ReadBytes(length));
    }

    internal static string DecodeText(byte[] bytes)
    {
        // The frontend uses WTF-8 so JavaScript's lone UTF-16 surrogates survive
        // the native boundary. Decode those triples, validating all other UTF-8.
        StringBuilder? result = null;
        int start = 0;
        for (int i = 0; i + 2 < bytes.Length; i++)
        {
            if (bytes[i] != 0xed || bytes[i + 1] < 0xa0 || bytes[i + 1] > 0xbf || (bytes[i + 2] & 0xc0) != 0x80) continue;
            result ??= new StringBuilder();
            result.Append(Utf8.GetString(bytes, start, i - start));
            result.Append((char)(((bytes[i] & 15) << 12) | ((bytes[i + 1] & 63) << 6) | (bytes[i + 2] & 63)));
            i += 2; start = i + 1;
        }
        if (result == null) return Utf8.GetString(bytes);
        result.Append(Utf8.GetString(bytes, start, bytes.Length - start));
        return result.ToString();
    }
    static int[] Parameters(BinaryReader reader)
    {
        int count = reader.ReadInt32();
        if (count < 0 || count > 65535) throw new InvalidDataException("Invalid parameter count");
        var result = new int[count];
        for (int i = 0; i < count; i++) result[i] = reader.ReadInt32();
        return result;
    }
    public AssemblyPlan(BinaryReader reader)
    {
        if (reader.ReadInt32() != 0x314c4954) throw new InvalidDataException("Unsupported IL plan version");
        name = Text(reader);
        while (true)
        {
            int command = reader.ReadInt32();
            int id = reader.ReadInt32();
            switch (command)
            {
                case 1: references.Add(new(id, Text(reader), Text(reader), Text(reader))); break;
                case 16:
                    references.Add(new(id, Text(reader), Text(reader), Text(reader)));
                    valueTypes.Add(id); break;
                case 35: pointerTypes.Add(id, reader.ReadInt32()); break;
                case 17: byReferenceTypes.Add(id, reader.ReadInt32()); break;
                case 21: constructedTypes.Add(id, (reader.ReadInt32(), [reader.ReadInt32()])); break;
                case 23: constructedTypes.Add(id, (reader.ReadInt32(), Parameters(reader))); break;
                case 22: arrayTypes.Add(id, reader.ReadInt32()); break;
                case 34:
                    arrayTypes.Add(id, reader.ReadInt32());
                    arrayRanks.Add(id, reader.ReadInt32());
                    break;
                case 2:
                    var type = new TypeRow(id, reader.ReadInt32(), Text(reader), reader.ReadInt32());
                    types.Add(type); typeRows.Add(id, type); break;
                case 25: typeRows[id].Namespace = Text(reader); break;
                case 27: typeRows[id].EnclosingType = reader.ReadInt32(); break;
                case 28:
                    if (typeRows.TryGetValue(id, out TypeRow? genericType))
                        genericType.GenericParameters.Add((Text(reader), Parameters(reader)));
                    else methodRows[id].GenericParameters.Add((Text(reader), Parameters(reader)));
                    break;
                case 26:
                    MethodRow named = methodRows[id];
                    int position = reader.ReadInt32();
                    if (position < 1 || position > named.Parameters.Length) throw new InvalidDataException("Invalid parameter position");
                    (named.ParameterNames ??= []).Add(position, Text(reader));
                    (named.ParameterFlags ??= []).TryAdd(position, 0);
                    break;
                case 3: typeRows[id].Interfaces.Add(reader.ReadInt32()); break;
                case 4:
                    int owner = reader.ReadInt32();
                    typeRows[owner].Fields.Add(new(id, reader.ReadInt32(), reader.ReadInt32(), Text(reader))); break;
                case 5:
                case 6:
                    var method = new MethodRow(id, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), Parameters(reader), Text(reader));
                    methodRows.Add(id, method);
                    if (command == 5) typeRows[method.Owner].Methods.Add(method); else members.Add(method);
                    break;
                case 7: methodRows[id].Locals.Add(reader.ReadInt32()); break;
                case 18:
                    var annotated = methodRows[id];
                    int sequence = reader.ReadInt32(), flags = reader.ReadInt32();
                    if (members.Contains(annotated) || sequence < 0 || sequence > annotated.Parameters.Length)
                        throw new InvalidDataException("Invalid parameter annotation");
                    (annotated.ParameterFlags ??= []).Add(sequence, flags); break;
                case 19:
                    var implemented = methodRows[id];
                    var implementation = (MethodImplAttributes)reader.ReadInt32();
                    if (members.Contains(implemented))
                        throw new InvalidDataException("Cannot set implementation flags on a member reference");
                    if (implementation == MethodImplAttributes.Runtime)
                    {
                        TypeRow declaring = typeRows[implemented.Owner];
                        if ((declaring.Attributes & (int)TypeAttributes.Sealed) == 0 ||
                            !references.Any(t => t.Id == declaring.Parent && t.Namespace == "System" && t.Name == "MulticastDelegate") ||
                            implemented.Name is not (".ctor" or "Invoke"))
                            throw new InvalidDataException("Runtime implementation requires a delegate method");
                    }
                    else if ((implementation & (MethodImplAttributes.CodeTypeMask | MethodImplAttributes.ManagedMask)) != 0)
                        throw new InvalidDataException("Method implementation requires a managed IL body");
                    implemented.Implementation = implementation; break;
                case 8: methodRows[id].Instructions.Add(new(reader.ReadInt32(), reader.ReadInt32())); break;
                case 9: methodRows[id].Instructions.Add(new(0x23, 0, reader.ReadDouble())); break;
                case 20: methodRows[id].Instructions.Add(new(0x21, 0, Integer: reader.ReadInt64())); break;
                case 10: methodRows[id].Instructions.Add(new(0x72, 0, Text: Text(reader))); break;
                case 11:
                    entry = id;
                    if (reader.BaseStream.Position != reader.BaseStream.Length) throw new InvalidDataException("Trailing IL plan data");
                    return;
                case 15:
                    var target = methodRows[id];
                    target.Locations.Add(new(target.Instructions.Count, Text(reader), reader.ReadInt32(), reader.ReadInt32()));
                    break;
                case 14: functionSources.Add((id,reader.ReadInt32(),Text(reader))); break;
                case 13: methodRows[id].ExceptionRegions.Add(new(reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32())); break;
                case 24: methodRows[id].ExceptionRegions.Add(new(reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),reader.ReadInt32(),null)); break;
                case 12: specifications.Add((id, reader.ReadInt32(), [reader.ReadInt32()])); break;
                case 29: specifications.Add((id, reader.ReadInt32(), Parameters(reader))); break;
                case 30: fieldReferences.Add((id, reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32(), Text(reader))); break;
                case 44: (methodRows[id].RequiredParameterModifiers ??= []).Add(reader.ReadInt32(), reader.ReadInt32()); break;
                case 31: methodRows[id].RequiredReturnModifier = reader.ReadInt32(); break;
                case 32: extensions.Add(id); break;
                case 39: setsRequiredMembers.Add(id); break;
                case 40: methodRows[id].ParamArray = true; break;
                case 43:
                    int attributeConstructor = reader.ReadInt32(), attributePosition = reader.ReadInt32();
                    byte[] attributeData = reader.ReadBytes(reader.ReadInt32());
                    if (attributePosition == -1) customAttributes.Add((id, attributeConstructor, attributeData));
                    else
                    {
                        MethodRow attributeMethod = methodRows[id];
                        if (attributePosition < 0 || attributePosition > attributeMethod.Parameters.Length)
                            throw new InvalidDataException("Invalid attribute parameter");
                        (attributeMethod.ParameterFlags ??= []).TryAdd(attributePosition, 0);
                        (attributeMethod.ParameterAnnotations ??= []).TryAdd(attributePosition, []);
                        attributeMethod.ParameterAnnotations[attributePosition].Add((attributeConstructor, attributeData));
                    }
                    break;
                case 42:
                    MethodRow tuple = methodRows[id];
                    int tuplePosition = reader.ReadInt32(), nameCount = reader.ReadInt32();
                    if (tuplePosition < 0 || tuplePosition > tuple.Parameters.Length || nameCount < 1)
                        throw new InvalidDataException("Invalid tuple annotation");
                    string?[] labels = new string?[nameCount];
                    for (int i = 0; i < labels.Length; i++)
                    {
                        string label = Text(reader);
                        if (label.Length != 0) labels[i] = label;
                    }
                    (tuple.TupleNames ??= []).Add(tuplePosition, labels);
                    (tuple.ParameterFlags ??= []).TryAdd(tuplePosition, 0);
                    break;
                case 36: valueTypes.Add(id); break;
                case 41:
                    typeRows[id].Events.Add((Text(reader), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
                    break;
                case 38:
                    typeRows[reader.ReadInt32()].Properties.Add((id, Text(reader), reader.ReadInt32(), reader.ReadInt32(), reader.ReadInt32()));
                    break;
                case 33:
                case 37:
                    int slot = command == 33 ? reader.ReadInt32() : 0;
                    object value = (TypeCode)reader.ReadByte() switch
                    {
                        TypeCode.Int64 => reader.ReadInt64(),
                        TypeCode.UInt64 => reader.ReadUInt64(),
                        TypeCode.Int32 => reader.ReadInt32(),
                        TypeCode.UInt32 => reader.ReadUInt32(),
                        TypeCode.Int16 => reader.ReadInt16(),
                        TypeCode.UInt16 => reader.ReadUInt16(),
                        TypeCode.Char => (char)reader.ReadUInt16(),
                        TypeCode.Byte => reader.ReadByte(),
                        TypeCode.SByte => reader.ReadSByte(),
                        TypeCode.Double => reader.ReadDouble(),
                        TypeCode.Single => reader.ReadSingle(),
                        TypeCode.Boolean => reader.ReadBoolean(),
                        TypeCode.String => Text(reader),
                        _ => throw new InvalidDataException("Unsupported parameter constant")
                    };
                    if (command == 37)
                    {
                        fieldConstants.Add(id, value);
                        break;
                    }
                    MethodRow optional = methodRows[id];
                    (optional.ParameterDefaults ??= []).Add(slot, value);
                    optional.ParameterFlags![slot] |= (int)(ParameterAttributes.Optional | ParameterAttributes.HasDefault);
                    break;
                default: throw new InvalidDataException("Unknown IL plan command");
            }
        }
    }

    EntityHandle Handle(int id) => id == 0 ? default : handles[id];
    const int FirstTypeParameter = -64;
    const int FirstMethodParameter = -128;
    internal static int MethodParameter(int index) => FirstMethodParameter - index;
    internal static int TypeParameter(int index) => FirstTypeParameter - index;

    void EncodeType(SignatureTypeEncoder encoder, int type)
    {
        if (type == objectType)
        {
            encoder.Object();
            return;
        }
        if (pointerTypes.TryGetValue(type, out int pointee))
        {
            EncodeType(encoder.Pointer(), pointee);
            return;
        }
        if (arrayTypes.TryGetValue(type, out int element))
        {
            if (arrayRanks.TryGetValue(type, out int rank))
                encoder.Array(item => EncodeType(item, element), shape => shape.Shape(rank, [], [.. new int[rank]]));
            else EncodeType(encoder.SZArray(), element);
            return;
        }
        if (constructedTypes.TryGetValue(type, out var instance))
        {
            var arguments = encoder.GenericInstantiation(Handle(instance.Generic), instance.Arguments.Length,
                isValueType: valueTypes.Contains(instance.Generic));
            foreach (int argument in instance.Arguments) EncodeType(arguments.AddArgument(), argument);
            return;
        }
        switch (type)
        {
            case -2: encoder.Boolean(); break;
            case -3: encoder.Double(); break;
            case -4: encoder.String(); break;
            case -5: encoder.Object(); break;
            case -6: encoder.Int32(); break;
            case -7: encoder.SZArray().Object(); break;
            case -8: encoder.GenericMethodTypeParameter(0); break;
            case <= FirstMethodParameter: encoder.GenericMethodTypeParameter(FirstMethodParameter - type); break;
            case -9: encoder.IntPtr(); break;
            case -10: encoder.GenericInstantiation(nullableType, 1, isValueType: true).AddArgument().Double(); break;
            case -11: encoder.GenericInstantiation(nullableType, 1, isValueType: true).AddArgument().Boolean(); break;
            case -12: encoder.SZArray().Double(); break;
            case -13: encoder.SZArray().Byte(); break;
            case -14: encoder.SZArray().Boolean(); break;
            case -15: encoder.SZArray().String(); break;
            case -16: encoder.Int64(); break;
            case -17: encoder.GenericTypeParameter(0); break;
            case -18: encoder.UInt32(); break;
            case -19: encoder.GenericTypeParameter(1); break;
            case -20: encoder.Byte(); break;
            case -21: encoder.UInt16(); break;
            case -22: encoder.SByte(); break;
            case -23: encoder.Int16(); break;
            case -24: encoder.Char(); break;
            case -25: encoder.Single(); break;
            case -26: encoder.UInt64(); break;
            case -27: encoder.UIntPtr(); break;
            case <= FirstTypeParameter and >= FirstTypeParameter - 16:
                encoder.GenericTypeParameter(FirstTypeParameter - type); break;
            default: encoder.Type(Handle(type), isValueType: valueTypes.Contains(type)); break;
        }
    }
    BlobHandle Signature(MethodRow method, bool external)
    {
        var signature = new BlobBuilder();
        bool instance = external ? (method.Attributes & 1) != 0 : (method.Attributes & (int)MethodAttributes.Static) == 0;
        int genericCount = external && (method.Attributes & 2) != 0 ? 1 : method.GenericParameters.Count;
        new BlobEncoder(signature).MethodSignature(genericParameterCount: genericCount, isInstanceMethod: instance).Parameters(method.Parameters.Length,
            result =>
            {
                if (method.RequiredReturnModifier != 0)
                    result.CustomModifiers().AddModifier(Handle(method.RequiredReturnModifier), isOptional: false);
                if (method.Result == -1) result.Void();
                else if (byReferenceTypes.TryGetValue(method.Result, out int element)) EncodeType(result.Type(isByRef: true), element);
                else EncodeType(result.Type(), method.Result);
            },
            parameters => {
                for (int i = 0; i < method.Parameters.Length; i++) {
                    int parameter = method.Parameters[i];
                    ParameterTypeEncoder slot = parameters.AddParameter();
                    if (method.RequiredParameterModifiers?.TryGetValue(i, out int modifier) == true)
                        slot.CustomModifiers().AddModifier(Handle(modifier), isOptional: false);
                    bool byReference = byReferenceTypes.TryGetValue(parameter, out int element);
                    EncodeType(slot.Type(isByRef: byReference), byReference ? element : parameter);
                }
            });
        return metadata.GetOrAddBlob(signature);
    }
    int MaxStack(MethodRow method)
    {
        var instructions = method.Instructions;
        var labels = new Dictionary<int, int>();
        for (int i = 0; i < instructions.Count; i++)
            if (instructions[i].Code == -1) labels.Add(instructions[i].Operand, i);
        var depths = new Dictionary<int, int>();
        var pending = new Queue<int>();
        int maximum = 0;
        void Visit(int index, int depth)
        {
            if (index >= instructions.Count) throw new InvalidDataException($"Method falls through: {method.Name}");
            if (depths.TryGetValue(index, out int previous))
            {
                if (previous != depth) throw new InvalidDataException($"Inconsistent stack at branch in {method.Name}");
                return;
            }
            depths.Add(index, depth); pending.Enqueue(index);
            maximum = Math.Max(maximum, depth);
        }
        Visit(0, 0);
        foreach (var region in method.ExceptionRegions) Visit(labels[region.Handler], region.CatchType.HasValue ? 1 : 0);
        while (pending.TryDequeue(out int index))
        {
            var instruction = instructions[index];
            int pop = 0, push = 0;
            switch (instruction.Code)
            {
                case -1: case 0x00: case 0x38: case 0xdc: case 0xdd: case 0xfe1a: break;
                case 0x14:
                case 0x16:
                case 0x20:
                case 0x21:
                case 0x22:
                case 0x23:
                case 0x72:
                case 0xd0: // ldtoken
                case 0x7e:
                case 0x7f: // ldsflda
                case 0xfe1c: // sizeof
                case 0xfe06:
                case 0xfe09:
                case 0xfe0a:
                case 0xfe0d:
                case 0xfe0c: push = 1; break;
                case 0xfe16: break; // constrained.
                case 0xfe13: break; // volatile. modifies the next field access
                case 0x25: pop = 1; push = 2; break;
                case 0xfe07: pop = 1; push = 1; break; // ldvirtftn
                case 0x7a: case 0x26: case 0x39: case 0x3a: case 0x80: case 0xfe0b: case 0xfe0e: pop = 1; break;
                case 0x58:
                case 0x59:
                case 0x5a:
                case 0x5b:
                case 0x5c:
                case 0x5d:
                case 0x5e:
                case 0x5f:
                case 0x60:
                case 0x61:
                case 0x62:
                case 0x63:
                case 0x64:
                case 0xfe01:
                case 0xfe02:
                case 0xfe03:
                case 0xfe04:
                case 0xfe05: pop = 2; push = 1; break;
                case 0x8f: case 0x90: case 0x91: case 0x92: case 0x93: case 0x94: case 0x95: case 0x96: case 0x97: case 0x98: case 0x99: case 0x9a: case 0xa3: pop = 2; push = 1; break;
                case 0x71: // ldobj
                case 0x46: // ldind.i1
                case 0x48: // ldind.i2
                case 0x49: // ldind.u2
                case 0x4b: // ldind.u4
                case 0x4d: // ldind.i
                case 0x4c: // ldind.i8
                case 0x4e: // ldind.r4
                case 0x47: // ldind.u1
                case 0x4a: // ldind.i4
                case 0x4f: // ldind.r8
                case 0x50: // ldind.ref
                case 0x65:
                case 0x66:
                case 0xe0: // conv.u
                case 0xd3: // conv.i
                case 0x69:
                case 0x6a:
                case 0xb7: // conv.ovf.i4
                case 0x6b:
                case 0x6c:
                case 0x6e: // conv.u8
                case 0x74:
                case 0x75:
                case 0x76:
                case 0x7b:
                case 0x7c: // ldflda
                case 0x8c:
                case 0x8d:
                case 0x8e:
                case 0xa5: pop = 1; push = 1; break;
                case 0xfe15: pop = 1; break; // initobj
                case 0x51: // stind.ref
                case 0x81: // stobj
                case 0x53: // stind.i2
                case 0xdf: // stind.i
                case 0x55: // stind.i8
                case 0x56: // stind.r4
                case 0x52: // stind.i1
                case 0x54: // stind.i4
                case 0x7d: pop = 2; break;
                case 0x57: pop = 2; break;
                case 0x9b: case 0x9c: case 0x9d: case 0x9e: case 0x9f: case 0xa0: case 0xa1: case 0xa2: case 0xa4: pop = 3; break;
                case 0x28:
                case 0x6f:
                case 0x73:
                    int target = instruction.Operand;
                    if (!methodRows.ContainsKey(target)) target = specifications.First(s => s.Id == target).Method;
                    var called = methodRows[target];
                    bool instance = members.Contains(called) ? (called.Attributes & 1) != 0 :
                        (called.Attributes & (int)MethodAttributes.Static) == 0;
                    pop = called.Parameters.Length + (instance && instruction.Code != 0x73 ? 1 : 0);
                    push = instruction.Code == 0x73 || called.Result != -1 ? 1 : 0;
                    break;
                case 0x2a: pop = method.Result == -1 ? 0 : 1; break;
                default: throw new InvalidDataException($"Missing stack accounting for opcode {instruction.Code:x}");
            }
            int depth = depths[index];
            if (depth < pop) throw new InvalidDataException($"Stack underflow in {method.Name}");
            depth = depth - pop + push;
            maximum = Math.Max(maximum, depth);
            if (maximum > ushort.MaxValue) throw new InvalidDataException("Method stack exceeds CLR limit");
            if (instruction.Code == 0x2a)
            {
                if (depth != 0) throw new InvalidDataException($"Nonempty return stack in {method.Name}");
                continue;
            }
            if (instruction.Code == 0xdc)
            {
                if (depth != 0) throw new InvalidDataException($"Nonempty finally stack in {method.Name}");
                continue;
            }
            if (instruction.Code is 0x7a or 0xfe1a) continue;
            if (instruction.Code is 0x38 or 0x39 or 0x3a or 0xdd) Visit(labels[instruction.Operand], instruction.Code==0xdd?0:depth);
            if (instruction.Code is not (0x38 or 0xdd)) Visit(index + 1, depth);
        }
        return maximum;
    }
    int Body(MethodRow method, MethodBodyStreamEncoder bodies)
    {
        if (method.Implementation == MethodImplAttributes.Runtime)
        {
            if (method.Instructions.Count != 0) throw new InvalidDataException("A delegate method cannot have a body");
            return -1;
        }
        if ((method.Attributes & (int)MethodAttributes.Abstract) != 0) return -1;
        var code = new BlobBuilder();
        var flow = new ControlFlowBuilder();
        var il = new InstructionEncoder(code, flow);
        var labels = new Dictionary<int, LabelHandle>();
        LabelHandle Label(int id) { if (!labels.TryGetValue(id, out var label)) labels.Add(id, label = il.DefineLabel()); return label; }
        int point = 0;
        for (int index = 0; index < method.Instructions.Count; index++)
        {
            while (point < method.Locations.Count && method.Locations[point].Instruction == index)
                method.DebugOffsets[il.Offset] = method.Locations[point++];
            var instruction = method.Instructions[index];
            int operand = instruction.Operand;
            switch (instruction.Code)
            {
                case -1: il.MarkLabel(Label(operand)); break;
                case 0x20: il.LoadConstantI4(operand); break;
                case 0x21: il.LoadConstantI8(instruction.Integer); break;
                case 0x22: il.LoadConstantR4(BitConverter.Int32BitsToSingle(operand)); break;
                case 0x23: il.LoadConstantR8(instruction.Number); break;
                case 0x72: il.LoadString(metadata.GetOrAddUserString(instruction.Text!)); break;
                case 0xfe09: il.LoadArgument(operand); break;
                case 0xfe0a: il.LoadArgumentAddress(operand); break;
                case 0xfe0b: il.StoreArgument(operand); break;
                case 0xfe0c: il.LoadLocal(operand); break;
                case 0xfe0d: il.LoadLocalAddress(operand); break;
                case 0xfe0e: il.StoreLocal(operand); break;
                case 0x38: case 0x39: case 0x3a: case 0xdd: il.Branch((ILOpCode)instruction.Code, Label(operand)); break;
                case 0x28:
                case 0x6f:
                case 0x73:
                case 0x74:
                case 0x75:
                case 0x7b:
                case 0x7c:
                case 0x7f:
                case 0x8f:
                case 0x7d:
                case 0x7e:
                case 0x80:
                case 0x81:
                case 0x71:
                case 0x8c:
                case 0x8d:
                case 0xa3:
                case 0xa4:
                case 0xa5:
                case 0xfe06:
                case 0xfe07:
                case 0xfe1c:
                case 0xfe15:
                case 0xd0:
                case 0xfe16:
                    if (operand == 0) throw new InvalidDataException($"Missing IL operand in {method.Name}, opcode {instruction.Code:x}");
                    if ((operand <= FirstMethodParameter || operand is <= FirstTypeParameter and >= FirstTypeParameter - 16) && !handles.ContainsKey(operand))
                    {
                        BlobBuilder signature = new();
                        EncodeType(new BlobEncoder(signature).TypeSpecificationSignature(), operand);
                        handles.Add(operand, metadata.AddTypeSpecification(metadata.GetOrAddBlob(signature)));
                    }
                    il.OpCode((ILOpCode)instruction.Code); il.Token(Handle(operand)); break;
                default: il.OpCode((ILOpCode)instruction.Code); break;
            }
        }
        foreach (var region in method.ExceptionRegions)
        {
            var start = Label(region.Start);
            var end = Label(region.End);
            var handler = Label(region.Handler);
            var handlerEnd = Label(region.HandlerEnd);
            if (region.CatchType is int type) flow.AddCatchRegion(start, end, handler, handlerEnd, Handle(type));
            else flow.AddFinallyRegion(start, end, handler, handlerEnd);
        }
        StandaloneSignatureHandle locals = default;
        if (method.Locals.Count != 0)
        {
            var signature = new BlobBuilder();
            var encoder = new BlobEncoder(signature).LocalVariableSignature(method.Locals.Count);
            foreach (int local in method.Locals)
            {
                bool byReference = byReferenceTypes.TryGetValue(local, out int element);
                EncodeType(encoder.AddVariable().Type(isByRef: byReference, isPinned: false), byReference ? element : local);
            }
            locals = metadata.AddStandaloneSignature(metadata.GetOrAddBlob(signature));
        }
        method.LocalSignature = MetadataTokens.GetRowNumber(locals);
        return bodies.AddMethodBody(il, maxStack: MaxStack(method), localVariablesSignature: locals, attributes: MethodBodyAttributes.InitLocals);
    }
    // Strong names use the CLR public key header and a little-endian RSA signature.
    static byte[] PublicKey(RSACryptoServiceProvider key, string path)
    {
        byte[] privateKey = File.ReadAllBytes(path);
        try
        {
            key.ImportCspBlob(privateKey);
            if (key.PublicOnly) throw new InvalidDataException("Strong-name signing requires a private key");
        }
        catch (CryptographicException error)
        {
            throw new InvalidDataException("Invalid strong-name key file: " + path, error);
        }
        finally { CryptographicOperations.ZeroMemory(privateKey); }

        byte[] publicKey = key.ExportCspBlob(false);
        // The CSP can label the same key for key exchange. Roslyn uses
        // CALG_RSA_SIGN in both headers when computing the assembly token.
        const uint rsaSign = 0x2400;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32LittleEndian(publicKey.AsSpan(4), rsaSign);
        BlobBuilder header = new();
        header.WriteUInt32(rsaSign);
        header.WriteUInt32(0x8004); // CALG_SHA1
        header.WriteInt32(publicKey.Length);
        header.WriteBytes(publicKey);
        return header.ToArray();
    }

    static byte[] Sign(RSA key, IEnumerable<Blob> content)
    {
        using IncrementalHash hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
        foreach (Blob blob in content) hash.AppendData(blob.GetBytes().AsSpan());
        byte[] signature = key.SignHash(hash.GetHashAndReset(), HashAlgorithmName.SHA1, RSASignaturePadding.Pkcs1);
        Array.Reverse(signature);
        return signature;
    }

    public byte[] Build(bool debug = false, Version? assemblyVersion = null, string? keyFile = null)
    {
        metadata.AddModule(0, metadata.GetOrAddString(name + ".dll"), metadata.GetOrAddGuid(Guid.NewGuid()), default, default);
        using RSACryptoServiceProvider? key = keyFile == null ? null : new() { PersistKeyInCsp = false };
        BlobHandle publicKey = key == null ? default : metadata.GetOrAddBlob(PublicKey(key, keyFile!));
        AssemblyDefinitionHandle definition = metadata.AddAssembly(metadata.GetOrAddString(name), assemblyVersion ?? new Version(1, 0, 0, 0),
            default, publicKey, key == null ? 0 : AssemblyFlags.PublicKey,
            key == null ? AssemblyHashAlgorithm.None : AssemblyHashAlgorithm.Sha1);
        var assemblies = new Dictionary<string, AssemblyReferenceHandle>();
        foreach (var reference in references)
        {
            if (!assemblies.TryGetValue(reference.Assembly, out var assembly))
            {
                AssemblyName identity = new(reference.Assembly);
                bool framework = identity.Version == null && reference.Assembly.StartsWith("System.", StringComparison.Ordinal);
                byte[]? token = framework ? [0xb0, 0x3f, 0x5f, 0x7f, 0x11, 0xd5, 0x0a, 0x3a] : identity.GetPublicKeyToken();
                assembly = metadata.AddAssemblyReference(metadata.GetOrAddString(identity.Name!),
                    identity.Version ?? (framework ? new Version(10, 0, 0, 0) : new Version(1, 0, 0, 0)),
                    metadata.GetOrAddString(identity.CultureName ?? ""), token is { Length: > 0 } ? metadata.GetOrAddBlob(token) : default, 0, default);
                assemblies.Add(reference.Assembly, assembly);
            }
            EntityHandle scope = assembly;
            StringHandle space = metadata.GetOrAddString(reference.Namespace);
            foreach (string part in reference.Name.Split('+'))
            {
                scope = metadata.AddTypeReference(scope, space, metadata.GetOrAddString(part));
                space = default;
            }
            handles.Add(reference.Id, scope);
            if (reference is { Assembly: "System.Runtime", Namespace: "System", Name: "Object" }) objectType = reference.Id;
        }
        metadata.AddTypeDefinition(0, default, metadata.GetOrAddString("<Module>"), default, MetadataTokens.FieldDefinitionHandle(1), MetadataTokens.MethodDefinitionHandle(1));
        nullableType = metadata.AddTypeReference(assemblies["System.Runtime"], metadata.GetOrAddString("System"), metadata.GetOrAddString("Nullable`1"));
        int typeIndex = 2, fieldIndex = 1, methodIndex = 1;
        foreach (var type in types)
        {
            handles.Add(type.Id, MetadataTokens.TypeDefinitionHandle(typeIndex++));
            foreach (var field in type.Fields) handles.Add(field.Id, MetadataTokens.FieldDefinitionHandle(fieldIndex++));
            foreach (var method in type.Methods) handles.Add(method.Id, MetadataTokens.MethodDefinitionHandle(methodIndex++));
        }
        foreach (int type in constructedTypes.Keys.Concat(arrayTypes.Keys))
        {
            var signature = new BlobBuilder();
            EncodeType(new BlobEncoder(signature).TypeSpecificationSignature(), type);
            handles.Add(type, metadata.AddTypeSpecification(metadata.GetOrAddBlob(signature)));
        }
        foreach (var member in members) handles.Add(member.Id, metadata.AddMemberReference(Handle(member.Owner), metadata.GetOrAddString(member.Name), Signature(member, true)));
        foreach ((int id, int owner, int type, int modifier, string fieldName) in fieldReferences)
        {
            BlobBuilder signature = new();
            SignatureTypeEncoder field = new BlobEncoder(signature).FieldSignature();
            if (modifier != 0) field.CustomModifiers().AddModifier(Handle(modifier), isOptional: false);
            EncodeType(field, type);
            handles.Add(id, metadata.AddMemberReference(Handle(owner), metadata.GetOrAddString(fieldName), metadata.GetOrAddBlob(signature)));
        }
        foreach (var specification in specifications)
        {
            var signature = new BlobBuilder();
            GenericTypeArgumentsEncoder arguments = new BlobEncoder(signature).MethodSpecificationSignature(specification.Types.Length);
            foreach (int type in specification.Types) EncodeType(arguments.AddArgument(), type);
            handles.Add(specification.Id, metadata.AddMethodSpecification(Handle(specification.Method), metadata.GetOrAddBlob(signature)));
        }
        var il = new BlobBuilder();
        var bodies = new MethodBodyStreamEncoder(il);
        MemberReferenceHandle readOnly = default, paramArray = default, tupleNames = default;
        fieldIndex = methodIndex = 1;
        List<(EntityHandle Owner, List<(string Name, int[] Bounds)> Parameters)> genericOwners = [];
        foreach (var type in types)
        {
            TypeDefinitionHandle typeHandle = metadata.AddTypeDefinition((TypeAttributes)type.Attributes, metadata.GetOrAddString(type.Namespace), metadata.GetOrAddString(type.Name), Handle(type.Parent),
                MetadataTokens.FieldDefinitionHandle(fieldIndex), MetadataTokens.MethodDefinitionHandle(methodIndex));
            if (type.GenericParameters.Count != 0) genericOwners.Add((typeHandle, type.GenericParameters));
            if (type.EnclosingType != 0) metadata.AddNestedType(typeHandle, (TypeDefinitionHandle)Handle(type.EnclosingType));
            foreach (int implemented in type.Interfaces) metadata.AddInterfaceImplementation((TypeDefinitionHandle)Handle(type.Id), Handle(implemented));
            if (type.Events.Count != 0)
            {
                metadata.AddEventMap(typeHandle, MetadataTokens.EventDefinitionHandle(metadata.GetRowCount(TableIndex.Event) + 1));
                foreach ((string name, int handler, int add, int remove) in type.Events)
                {
                    EventDefinitionHandle eventHandle = metadata.AddEvent(EventAttributes.None, metadata.GetOrAddString(name), Handle(handler));
                    metadata.AddMethodSemantics(eventHandle, MethodSemanticsAttributes.Adder, (MethodDefinitionHandle)Handle(add));
                    metadata.AddMethodSemantics(eventHandle, MethodSemanticsAttributes.Remover, (MethodDefinitionHandle)Handle(remove));
                }
            }
            if (type.Properties.Count != 0)
            {
                metadata.AddPropertyMap(typeHandle, MetadataTokens.PropertyDefinitionHandle(metadata.GetRowCount(TableIndex.Property) + 1));
                string? defaultMember = null;
                foreach ((int propertyId, string name, int propertyType, int getter, int setter) in type.Properties)
                {
                    BlobBuilder signature = new();
                    MethodRow accessor = methodRows[getter != 0 ? getter : setter];
                    bool instance = (accessor.Attributes & (int)MethodAttributes.Static) == 0;
                    int count = accessor.Parameters.Length - (getter == 0 ? 1 : 0);
                    if (count > 0)
                    {
                        if (defaultMember == null) AddDefaultMember(typeHandle, assemblies["System.Runtime"], name);
                        defaultMember = name;
                    }
                    new BlobEncoder(signature).PropertySignature(instance).Parameters(count,
                        result => EncodeType(result.Type(), propertyType), keys =>
                        {
                            for (int i = 0; i < count; i++)
                                EncodeType(keys.AddParameter().Type(), accessor.Parameters[i]);
                        });
                    PropertyDefinitionHandle property = metadata.AddProperty(PropertyAttributes.None,
                        metadata.GetOrAddString(name), metadata.GetOrAddBlob(signature));
                    handles.Add(propertyId, property);
                    if (getter != 0)
                        metadata.AddMethodSemantics(property, MethodSemanticsAttributes.Getter, (MethodDefinitionHandle)Handle(getter));
                    if (setter != 0)
                        metadata.AddMethodSemantics(property, MethodSemanticsAttributes.Setter, (MethodDefinitionHandle)Handle(setter));
                }
            }
            foreach (var field in type.Fields)
            {
                var signature = new BlobBuilder();
                EncodeType(new BlobEncoder(signature).FieldSignature(), field.Type);
                FieldDefinitionHandle handle = metadata.AddFieldDefinition((FieldAttributes)field.Attributes,
                    metadata.GetOrAddString(field.Name), metadata.GetOrAddBlob(signature));
                if (fieldConstants.TryGetValue(field.Id, out object? literal)) metadata.AddConstant(handle, literal);
                fieldIndex++;
            }
            foreach (var method in type.Methods)
            {
                var firstParameter = MetadataTokens.ParameterHandle(metadata.GetRowCount(TableIndex.Param) + 1);
                if (method.ParameterFlags is { } annotations)
                    foreach (var annotation in annotations)
                    {
                        ParameterHandle parameter = metadata.AddParameter((ParameterAttributes)annotation.Value,
                            metadata.GetOrAddString(method.ParameterNames?.GetValueOrDefault(annotation.Key) ?? ""), annotation.Key);
                        if (method.ParameterAnnotations?.TryGetValue(annotation.Key, out List<(int Constructor, byte[] Blob)>? items) == true)
                            foreach ((int ctor, byte[] blob) in items)
                                metadata.AddCustomAttribute(parameter, Handle(ctor), metadata.GetOrAddBlob(blob));
                        if (annotation.Key == 0 && method.RequiredReturnModifier != 0 && byReferenceTypes.ContainsKey(method.Result) ||
                            annotation.Value == (int)ParameterAttributes.In && annotation.Key > 0 &&
                            byReferenceTypes.ContainsKey(method.Parameters[annotation.Key - 1]))
                        {
                            if (readOnly.IsNil) readOnly = MarkerConstructor(assemblies["System.Runtime"], "IsReadOnlyAttribute");
                            metadata.AddCustomAttribute(parameter, readOnly, metadata.GetOrAddBlob(new byte[] { 1, 0, 0, 0 }));
                        }
                        if (method.TupleNames?.TryGetValue(annotation.Key, out string?[]? labels) == true)
                        {
                            if (tupleNames.IsNil)
                            {
                                TypeReferenceHandle attribute = metadata.AddTypeReference(assemblies["System.Runtime"],
                                    metadata.GetOrAddString("System.Runtime.CompilerServices"), metadata.GetOrAddString("TupleElementNamesAttribute"));
                                BlobBuilder signature = new();
                                new BlobEncoder(signature).MethodSignature(isInstanceMethod: true).Parameters(1,
                                    result => result.Void(), parameters => parameters.AddParameter().Type().SZArray().String());
                                tupleNames = metadata.AddMemberReference(attribute, metadata.GetOrAddString(".ctor"), metadata.GetOrAddBlob(signature));
                            }
                            BlobBuilder value = new();
                            value.WriteUInt16(1);
                            value.WriteInt32(labels.Length);
                            foreach (string? label in labels) value.WriteSerializedString(label);
                            value.WriteUInt16(0);
                            metadata.AddCustomAttribute(parameter, tupleNames, metadata.GetOrAddBlob(value));
                        }
                        if (method.ParamArray && annotation.Key == method.Parameters.Length)
                        {
                            if (paramArray.IsNil) paramArray = MarkerConstructor(assemblies["System.Runtime"], "ParamArrayAttribute", "System");
                            metadata.AddCustomAttribute(parameter, paramArray, metadata.GetOrAddBlob(new byte[] { 1, 0, 0, 0 }));
                        }
                        if (method.ParameterDefaults?.TryGetValue(annotation.Key, out object? constant) == true)
                            metadata.AddConstant(parameter, constant);
                    }
                MethodDefinitionHandle methodHandle = metadata.AddMethodDefinition((MethodAttributes)method.Attributes, method.Implementation, metadata.GetOrAddString(method.Name),
                    Signature(method, false), Body(method, bodies), firstParameter);
                if (method.GenericParameters.Count != 0) genericOwners.Add((methodHandle, method.GenericParameters));
                methodIndex++;
            }
        }
        // The GenericParam table interleaves types and methods by coded owner.
        foreach ((EntityHandle owner, List<(string Name, int[] Bounds)> parameters) in
            genericOwners.OrderBy(row => CodedIndex.TypeOrMethodDef(row.Owner)))
        {
            for (int i = 0; i < parameters.Count; i++)
            {
                (string parameterName, int[] bounds) = parameters[i];
                GenericParameterHandle parameter = metadata.AddGenericParameter(owner,
                    GenericParameterAttributes.None, metadata.GetOrAddString(parameterName), i);
                foreach (int bound in bounds) metadata.AddGenericParameterConstraint(parameter, Handle(bound));
            }
        }
        if (debug) AddDebuggableAttribute(definition, assemblies["System.Runtime"]);
        if (setsRequiredMembers.Count > 0)
        {
            MemberReferenceHandle marker = MarkerConstructor(assemblies["System.Runtime"], "SetsRequiredMembersAttribute", "System.Diagnostics.CodeAnalysis");
            BlobHandle value = metadata.GetOrAddBlob(new byte[] { 1, 0, 0, 0 });
            foreach (int method in setsRequiredMembers) metadata.AddCustomAttribute(Handle(method), marker, value);
        }
        if (extensions.Count > 0) AddExtensionAttributes(definition, assemblies["System.Runtime"]);
        foreach ((int target, int constructor, byte[] blob) in customAttributes)
            metadata.AddCustomAttribute(Handle(target), Handle(constructor), metadata.GetOrAddBlob(blob));
        foreach(var source in functionSources)
        {
            var blob = new BlobBuilder(); blob.WriteUInt16(1); blob.WriteSerializedString(source.Source); blob.WriteUInt16(0);
            metadata.AddCustomAttribute(Handle(source.Method),Handle(source.Constructor),metadata.GetOrAddBlob(blob));
        }
        ManagedPEBuilder pe = new(new PEHeaderBuilder(imageCharacteristics: Characteristics.ExecutableImage), new MetadataRootBuilder(metadata), il,
            debugDirectoryBuilder: DebugDirectory(), entryPoint: (MethodDefinitionHandle)Handle(entry),
            strongNameSignatureSize: key == null ? 128 : key.KeySize / 8,
            flags: key == null ? CorFlags.ILOnly : CorFlags.ILOnly | CorFlags.StrongNameSigned);
        BlobBuilder result = new();
        pe.Serialize(result);
        if (key != null) pe.Sign(result, content => Sign(key, content));
        return result.ToArray();
    }
    MemberReferenceHandle MarkerConstructor(AssemblyReferenceHandle runtime, string name, string space = "System.Runtime.CompilerServices")
    {
        TypeReferenceHandle attribute = metadata.AddTypeReference(runtime,
            metadata.GetOrAddString(space), metadata.GetOrAddString(name));
        BlobBuilder signature = new();
        new BlobEncoder(signature).MethodSignature(isInstanceMethod: true).Parameters(0, result => result.Void(), _ => { });
        return metadata.AddMemberReference(attribute, metadata.GetOrAddString(".ctor"), metadata.GetOrAddBlob(signature));
    }

    void AddDefaultMember(TypeDefinitionHandle type, AssemblyReferenceHandle runtime, string name)
    {
        TypeReferenceHandle attribute = metadata.AddTypeReference(runtime,
            metadata.GetOrAddString("System.Reflection"), metadata.GetOrAddString("DefaultMemberAttribute"));
        BlobBuilder signature = new();
        new BlobEncoder(signature).MethodSignature(isInstanceMethod: true).Parameters(1,
            result => result.Void(), parameters => parameters.AddParameter().Type().String());
        MemberReferenceHandle constructor = metadata.AddMemberReference(attribute, metadata.GetOrAddString(".ctor"),
            metadata.GetOrAddBlob(signature));
        BlobBuilder value = new();
        value.WriteUInt16(1);
        value.WriteSerializedString(name);
        value.WriteUInt16(0);
        metadata.AddCustomAttribute(type, constructor, metadata.GetOrAddBlob(value));
    }

    void AddExtensionAttributes(AssemblyDefinitionHandle definition, AssemblyReferenceHandle runtime)
    {
        MemberReferenceHandle constructor = MarkerConstructor(runtime, "ExtensionAttribute");
        BlobHandle value = metadata.GetOrAddBlob(new byte[] { 1, 0, 0, 0 });
        metadata.AddCustomAttribute(definition, constructor, value);
        HashSet<int> owners = [];
        foreach (int method in extensions)
        {
            int owner = methodRows[method].Owner;
            if (owners.Add(owner)) metadata.AddCustomAttribute(Handle(owner), constructor, value);
            metadata.AddCustomAttribute(Handle(method), constructor, value);
        }
    }

    void AddDebuggableAttribute(AssemblyDefinitionHandle definition, AssemblyReferenceHandle runtime)
    {
        TypeReferenceHandle attribute = metadata.AddTypeReference(runtime,
            metadata.GetOrAddString("System.Diagnostics"), metadata.GetOrAddString("DebuggableAttribute"));
        BlobBuilder signature = new();
        new BlobEncoder(signature).MethodSignature(isInstanceMethod: true).Parameters(2,
            result => result.Void(), parameters =>
            {
                parameters.AddParameter().Type().Boolean();
                parameters.AddParameter().Type().Boolean();
            });
        MemberReferenceHandle constructor = metadata.AddMemberReference(attribute,
            metadata.GetOrAddString(".ctor"), metadata.GetOrAddBlob(signature));
        // DebuggableAttribute(isJITTrackingEnabled: true, isJITOptimizerDisabled: true)
        metadata.AddCustomAttribute(definition, constructor, metadata.GetOrAddBlob(new byte[] { 1, 0, 1, 1, 0, 0 }));
    }

    DebugDirectoryBuilder DebugDirectory()
    {
        var debug = new MetadataBuilder();
        var documents = new Dictionary<string, DocumentHandle>(StringComparer.Ordinal);
        DocumentHandle Document(string file)
        {
            if (!documents.TryGetValue(file, out var handle)) {
                handle = debug.AddDocument(debug.GetOrAddDocumentName(file), default, default, default);
                documents.Add(file, handle);
            }
            return handle;
        }
        foreach (var type in types) foreach (var method in type.Methods)
        {
            if (method.DebugOffsets.Count == 0) { debug.AddMethodDebugInformation(default, default); continue; }
            var sequence = new BlobBuilder();
            sequence.WriteCompressedInteger(method.LocalSignature);
            int document = 0, offset = 0, line = 0, column = 0;
            bool first = true;
            foreach (var pair in method.DebugOffsets)
            {
                var location = pair.Value;
                int nextDocument = MetadataTokens.GetRowNumber(Document(location.File));
                if (nextDocument != document) {
                    if (!first) sequence.WriteCompressedInteger(0);
                    sequence.WriteCompressedInteger(nextDocument);
                    document = nextDocument;
                }
                sequence.WriteCompressedInteger(first ? pair.Key : pair.Key - offset);
                sequence.WriteCompressedInteger(0);
                sequence.WriteCompressedInteger(1);
                if (first) {
                    sequence.WriteCompressedInteger(location.Line);
                    sequence.WriteCompressedInteger(location.Column);
                } else {
                    sequence.WriteCompressedSignedInteger(location.Line - line);
                    sequence.WriteCompressedSignedInteger(location.Column - column);
                }
                offset = pair.Key; line = location.Line; column = location.Column; first = false;
            }
            debug.AddMethodDebugInformation(default, debug.GetOrAddBlob(sequence));
        }
        var pdb = new BlobBuilder();
        var builder = new PortablePdbBuilder(debug, metadata.GetRowCounts(), (MethodDefinitionHandle)Handle(entry));
        var id = builder.Serialize(pdb);
        var directory = new DebugDirectoryBuilder();
        directory.AddCodeViewEntry(name + ".pdb", id, builder.FormatVersion);
        directory.AddEmbeddedPortablePdbEntry(pdb, builder.FormatVersion);
        return directory;
    }

}
