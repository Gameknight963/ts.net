using System;
using System.Collections.Generic;

public sealed class TypedByteRecord
{
    readonly Dictionary<string, ArraySegment<byte>> entries = new(StringComparer.Ordinal);
    readonly List<string> keys;
    int arrayPrototypeLength = -1;

    TypedByteRecord(bool enumerable)
    {
        if (enumerable) keys = new();
    }

    public static TypedByteRecord Create() => new(false);

    public static TypedByteRecord CreateEnumerable() => new(true);

    public static TypedStringArray KeysForIn(TypedByteRecord record) =>
        record == null ? TypedStringArray.FromDense(Array.Empty<string>()) : Keys(record);

    public static TypedStringArray Keys(TypedByteRecord record)
    {
        var names = record.keys.ToArray();
        Js.OrderOwnKeyNames(names, recognizeSymbols: false);
        return TypedStringArray.FromDense(names);
    }

    // Only reads that cannot observe the inherited properties are lowered here.
    public static ArraySegment<byte> Get(TypedByteRecord record, string key) => record.entries.GetValueOrDefault(key);

    public static void Set(TypedByteRecord record, string key, ArraySegment<byte> value)
    {
        key ??= "null";
        if (key == "__proto__")
        {
            record.arrayPrototypeLength = value.Count;
            return;
        }
        var entries = record.entries;
        if (record.arrayPrototypeLength >= 0 &&
            key is ("buffer" or "byteLength" or "byteOffset" or "length" or "BYTES_PER_ELEMENT") &&
            !entries.ContainsKey(key))
        {
            string message = key == "BYTES_PER_ELEMENT"
                ? "Cannot assign to read only property 'BYTES_PER_ELEMENT' of object '[object Object]'"
                : $"Cannot set property {key} of [object Object] which has only a getter";
            throw Js.MakeThrown(new JsCaughtError("TypeError", message));
        }
        if (record.keys == null)
        {
            entries[key] = value;
            return;
        }
        // Inherited integer-indexed properties only permit new own keys at
        // valid indices. An earlier own property still accepts an update.
        if (record.arrayPrototypeLength >= 0 && Js.IsTypedArrayNumericKey(key, out double index) &&
            !(index >= 0 && index < record.arrayPrototypeLength && index == Math.Truncate(index)) &&
            !entries.ContainsKey(key)) return;
        if (entries.TryAdd(key, value)) record.keys.Add(key);
        else entries[key] = value;
    }
}
