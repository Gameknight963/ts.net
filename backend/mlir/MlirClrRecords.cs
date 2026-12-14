namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    sealed class RecordLayout(IEnumerable<(string Name, Storage Storage)> fields, string? className = null) : IEquatable<RecordLayout>
    {
        internal readonly (string Name, Storage Storage)[] Fields = fields.OrderBy(field => field.Name, StringComparer.Ordinal).ToArray();
        internal readonly string? ClassName = className;
        public bool Equals(RecordLayout? other) => other != null && ClassName == other.ClassName &&
            (ClassName != null || Fields.AsSpan().SequenceEqual(other.Fields));
        public override bool Equals(object? obj) => obj is RecordLayout layout && Equals(layout);
        public override int GetHashCode()
        {
            if (ClassName != null) return StringComparer.Ordinal.GetHashCode(ClassName);
            var hash = new HashCode();
            foreach (var (name, storage) in Fields)
            {
                hash.Add(name, StringComparer.Ordinal);
                hash.Add(storage);
            }
            return hash.ToHashCode();
        }
    }

    sealed class ClrRecordStorage(Plan plan, int objectType, Func<Storage, int> fieldType)
    {
        internal sealed record RecordType(int Type, int Constructor, Dictionary<string, (int Token, Storage Storage)> Fields);
        internal sealed record ListType(int Type, int Constructor, int SizedConstructor, int Add, int Read, int Write, int Count);
        internal sealed record MapType(int Type, int Constructor, int Read, int Write);

        readonly Dictionary<(RecordLayout Layout, int BaseError), RecordType> records = [];
        readonly Dictionary<int, ListType> lists = [];
        readonly Dictionary<(int Element, bool Ordered, bool Numeric), MapType> maps = [];
        readonly Dictionary<int, int> listGetRanges = [];
        readonly Dictionary<int, int> listIndexOf = [];
        readonly Dictionary<int, int> listReverses = [];
        readonly Dictionary<int, int> listRemoves = [];
        int objectConstructor, errorConstructor, genericList, openListType;
        int genericMap, genericOrderedMap;

        internal RecordType Record(RecordLayout layout, int baseError = 0)
        {
            if (records.TryGetValue((layout, baseError), out var existing)) return existing;
            if (layout.ClassName != null) throw Unsupported($"Missing CLR layout for class '{layout.ClassName}'");
            // Recursive fields use the owner's token once it has been defined.
            var fieldTypes = layout.Fields.Select(field => field.Storage.Kind is
                Kind.ClrRecordSelf or Kind.ClrRecordSelfList or Kind.ClrRecordSelfOrderedMap
                ? 0 : fieldType(field.Storage)).ToArray();
            var record = DefineRecord(baseError);
            AddFields(record, layout, fieldTypes);
            records.Add((layout, baseError), record);
            return record;
        }

        internal void DefineClasses(IReadOnlyDictionary<string, MlirType> layouts,
            IReadOnlyDictionary<string, MlirType> listBases, Func<Storage, ListType> listStorage)
        {
            // A list base may use another generated type as its element. Reserve
            // every type handle before resolving bases or encoding field signatures.
            var classes = new List<(RecordLayout Key, RecordLayout Layout, int Handle, string Name)>();
            foreach (var (name, definition) in layouts)
            {
                if (definition.Kind != "clr_record" || name.Length == 0)
                    throw Unsupported("Expected a CLR class definition with named fields");
                var layout = MlirAssemblyEmitter.Type(definition).Layout!;
                if (layout.Fields.Any(field => field.Storage.Kind is
                    Kind.ClrRecordSelf or Kind.ClrRecordSelfList or Kind.ClrRecordSelfOrderedMap))
                    throw Unsupported("Use the CLR class name for self references");
                int handle = plan.ReserveType();
                var key = new RecordLayout([], name);
                classes.Add((key, layout, handle, "__record" + records.Count));
                records.Add((key, 0), new(handle, 0, new(StringComparer.Ordinal)));
            }
            foreach (var (key, _, handle, name) in classes)
            {
                var list = listBases.TryGetValue(key.ClassName!, out var listBase)
                    ? listStorage(MlirAssemblyEmitter.Type(listBase)) : null;
                records[(key, 0)] = DefineRecord(0, handle, name, list);
            }
            foreach (var (key, layout, _, _) in classes)
                AddFields(records[(key, 0)], layout, layout.Fields.Select(field => fieldType(field.Storage)).ToArray());
        }

        RecordType DefineRecord(int baseError, int reservedType = 0, string? name = null, ListType? list = null)
        {
            int parent = list?.Type ?? (baseError == 0 ? objectType : baseError);
            int type = reservedType == 0 ? plan.DefineType("__record" + records.Count, parent, flags: 0x100)
                : plan.DefineType(reservedType, name!, parent, flags: 0x100);
            int[] parameters = baseError == 0 ? [] : [-4, -2];
            int constructor = plan.Method(5, type, ".ctor", -1, parameters, flags: 0x1886);
            plan.Instruction(constructor, 0xfe09, 0);
            if (list != null)
                plan.Instruction(constructor, 0x28, list.Constructor);
            else if (baseError == 0)
            {
                if (objectConstructor == 0) objectConstructor = plan.Method(6, objectType, ".ctor", -1, [], flags: 1);
                plan.Instruction(constructor, 0x28, objectConstructor);
            }
            else
            {
                if (errorConstructor == 0) errorConstructor = plan.Method(6, baseError, ".ctor", -1, parameters, flags: 1);
                plan.Instruction(constructor, 0xfe09, 1);
                plan.Instruction(constructor, 0xfe09, 2);
                plan.Instruction(constructor, 0x28, errorConstructor);
            }
            plan.Instruction(constructor, 0x2a);
            return new(type, constructor, new(StringComparer.Ordinal));
        }

        void AddFields(RecordType record, RecordLayout layout, int[] fieldTypes)
        {
            int type = record.Type;
            for (int i = 0; i < layout.Fields.Length; i++)
            {
                var (name, storage) = layout.Fields[i];
                int fieldType = storage.Kind switch
                {
                    Kind.ClrRecordSelf => type,
                    Kind.ClrRecordSelfList => List(type).Type,
                    Kind.ClrRecordSelfOrderedMap => Map(type, ordered: true).Type,
                    _ => fieldTypes[i]
                };
                int token = plan.Field(type, fieldType, name, flags: 0x06);
                storage = storage.Kind switch
                {
                    Kind.ClrRecordSelf => new(Kind.ClrRecord, Layout: layout),
                    Kind.ClrRecordSelfList => new(Kind.ClrRecordList, Layout: layout),
                    Kind.ClrRecordSelfOrderedMap => new(Kind.ClrOrderedRecordMap, Layout: layout),
                    _ => storage
                };
                record.Fields.Add(name, (token, storage));
            }
        }

        internal ListType List(int elementType)
        {
            if (lists.TryGetValue(elementType, out var existing)) return existing;
            if (genericList == 0) genericList = plan.Ref("System.Collections", "System.Collections.Generic", "List`1");
            int type = plan.GenericType(genericList, elementType);
            // Member references on a constructed generic type describe
            // the declaring type's parameter, even for a closed List<T>.
            const int element = -17;
            var list = new ListType(type,
                plan.Method(6, type, ".ctor", -1, [], flags: 1),
                plan.Method(6, type, ".ctor", -1, [-6], flags: 1),
                plan.Method(6, type, "Add", -1, [element], flags: 1),
                plan.Method(6, type, "get_Item", element, [-6], flags: 1),
                plan.Method(6, type, "set_Item", -1, [-6, element], flags: 1),
                plan.Method(6, type, "get_Count", -6, [], flags: 1));
            lists.Add(elementType, list);
            return list;
        }

        internal int GetRange(ListType list)
        {
            if (listGetRanges.TryGetValue(list.Type, out int method)) return method;
            if (openListType == 0) openListType = plan.GenericType(genericList, -17);
            method = plan.Method(6, list.Type, "GetRange", openListType, [-6, -6], flags: 1);
            listGetRanges.Add(list.Type, method);
            return method;
        }

        internal int IndexOf(ListType list)
        {
            if (listIndexOf.TryGetValue(list.Type, out int method)) return method;
            method = plan.Method(6, list.Type, "IndexOf", -6, [-17], flags: 1);
            listIndexOf.Add(list.Type, method);
            return method;
        }

        internal int Reverse(ListType list)
        {
            if (listReverses.TryGetValue(list.Type, out int method)) return method;
            method = plan.Method(6, list.Type, "Reverse", -1, [], flags: 1);
            listReverses.Add(list.Type, method);
            return method;
        }

        internal int RemoveAt(ListType list)
        {
            if (listRemoves.TryGetValue(list.Type, out int method)) return method;
            method = plan.Method(6, list.Type, "RemoveAt", -1, [-6], flags: 1);
            listRemoves.Add(list.Type, method);
            return method;
        }

        internal int OrderedMapType(int elementType)
        {
            if (genericOrderedMap == 0)
                genericOrderedMap = plan.Ref("System.Collections", "System.Collections.Generic", "OrderedDictionary`2");
            return plan.GenericType(genericOrderedMap, [-4, elementType]);
        }

        internal MapType Map(RecordLayout layout, Kind kind) =>
            Map(Record(layout).Type, kind == Kind.ClrOrderedRecordMap, kind == Kind.ClrNumericRecordMap);

        MapType Map(int elementType, bool ordered, bool numeric = false)
        {
            if (maps.TryGetValue((elementType, ordered, numeric), out var existing)) return existing;
            int type;
            if (ordered) type = OrderedMapType(elementType);
            else
            {
                if (genericMap == 0)
                    genericMap = plan.Ref("System.Collections", "System.Collections.Generic", "Dictionary`2");
                type = plan.GenericType(genericMap, [numeric ? -16 : -4, elementType]);
            }
            const int key = -17, value = -19;
            var map = new MapType(type,
                plan.Method(6, type, ".ctor", -1, [], flags: 1),
                plan.Method(6, type, "TryGetValue", -2, [key, plan.ByReference(value)], flags: 1),
                plan.Method(6, type, "set_Item", -1, [key, value], flags: 1));
            maps.Add((elementType, ordered, numeric), map);
            return map;
        }
    }
}
