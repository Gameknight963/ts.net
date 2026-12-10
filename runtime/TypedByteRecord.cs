using System;
using System.Collections.Generic;

public sealed class TypedByteRecord
{
    readonly Dictionary<string, ArraySegment<byte>> entries = new(StringComparer.Ordinal);
    bool hasArrayPrototype;

    TypedByteRecord() { }

    public static TypedByteRecord Create() => new();

    // Only reads that cannot observe the inherited properties are lowered here.
    public static ArraySegment<byte> Get(TypedByteRecord record, string key) => record.entries.GetValueOrDefault(key);

    public static void Set(TypedByteRecord record, string key, ArraySegment<byte> value)
    {
        key ??= "null";
        if (key == "__proto__")
        {
            record.hasArrayPrototype = true;
            return;
        }
        var entries = record.entries;
        if (record.hasArrayPrototype &&
            key is ("buffer" or "byteLength" or "byteOffset" or "length" or "BYTES_PER_ELEMENT") &&
            !entries.ContainsKey(key))
        {
            string message = key == "BYTES_PER_ELEMENT"
                ? "Cannot assign to read only property 'BYTES_PER_ELEMENT' of object '[object Object]'"
                : $"Cannot set property {key} of [object Object] which has only a getter";
            throw Js.MakeThrown(new JsCaughtError("TypeError", message));
        }
        entries[key] = value;
    }
}
