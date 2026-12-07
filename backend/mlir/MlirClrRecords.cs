using System.Globalization;

namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    sealed class ClrRecordStorage(Plan plan, int objectType, Func<Kind, int> fieldType)
    {
        internal sealed record RecordType(int Type, int Constructor, Dictionary<string, (int Token, Kind Kind)> Fields);
        internal sealed record ListType(int Type, int Constructor, int SizedConstructor, int Add, int Read, int Count);

        readonly Dictionary<string, RecordType> records = new(StringComparer.Ordinal);
        readonly Dictionary<int, ListType> lists = [];
        int objectConstructor, genericList;

        internal static string Layout(IEnumerable<(string Name, Kind Kind)> fields) =>
            string.Join(";", fields.OrderBy(field => field.Name, StringComparer.Ordinal)
                .Select(field => Convert.ToHexString(Utf8.GetBytes(field.Name)) + ":" +
                    ((int)field.Kind).ToString(CultureInfo.InvariantCulture)));

        internal RecordType Record(string layout)
        {
            if (records.TryGetValue(layout, out var existing)) return existing;
            int type = plan.DefineType("__record" + records.Count, objectType, flags: 0x100);
            int constructor = plan.Method(5, type, ".ctor", -1, [], flags: 0x1886);
            if (objectConstructor == 0)
                objectConstructor = plan.Method(6, objectType, ".ctor", -1, [], flags: 1);
            plan.Instruction(constructor, 0xfe09, 0);
            plan.Instruction(constructor, 0x28, objectConstructor);
            plan.Instruction(constructor, 0x2a);
            var fields = new Dictionary<string, (int Token, Kind Kind)>(StringComparer.Ordinal);
            foreach (string field in layout.Split(';'))
            {
                int separator = field.IndexOf(':');
                string name = Text(field[..separator]);
                var kind = (Kind)int.Parse(field.AsSpan(separator + 1), CultureInfo.InvariantCulture);
                int token = plan.Field(type, fieldType(kind), name, flags: 0x06);
                fields.Add(name, (token, kind));
            }
            var record = new RecordType(type, constructor, fields);
            records.Add(layout, record);
            return record;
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
                plan.Method(6, type, "get_Count", -6, [], flags: 1));
            lists.Add(elementType, list);
            return list;
        }
    }
}
