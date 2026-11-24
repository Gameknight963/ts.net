using System;

public static partial class Js
{
    readonly record struct SetRecord(TsObject Object, double Size, JsFunction Has, JsFunction Keys);
    static SetRecord ReadSetRecord(object value)
    {
        if (value is not TsObject source) throw new InvalidOperationException("Set-like argument must be an object");
        double size = Number(source.Get("size"));
        if (double.IsNaN(size)) throw new InvalidOperationException("Set-like size is NaN");
        size = Math.Truncate(size);
        if (size < 0) throw new ArgumentOutOfRangeException(nameof(value), "Set-like size is negative");
        if (source.Get("has") is not JsFunction has) throw new InvalidOperationException("Set-like has is not callable");
        if (source.Get("keys") is not JsFunction keys) throw new InvalidOperationException("Set-like keys is not callable");
        return new(source, size, has, keys);
    }
    static object SetKeysIterator(SetRecord record)
    {
        object value = record.Keys.InvokeWithReceiver(record.Object, Array.Empty<object>());
        if (value is not TsObject iterator) throw new InvalidOperationException("Set-like keys did not return an object");
        if (iterator is JsCollectionIterator native) return StartCollectionIterator(native);
        if (iterator.Get("next") is not JsFunction next) throw new InvalidOperationException("Iterator next is not callable");
        return new JsProtocolIterator(iterator, next);
    }
    static bool SetKeysNext(object iterator, out object value)
    {
        if (iterator is JsCollectionIterator native) return native.Take(out value, out _);
        var protocol = (JsProtocolIterator)iterator;
        if (!protocol.Ensure()) { value = Undefined; return false; }
        value = protocol.TakeValue(); return true;
    }
    static JsKeyedCollection CopySet(JsKeyedCollection source)
    {
        var result = new JsKeyedCollection(true);
        for (int i = 0; i < source.Entries.Count; i++) {
            ref var slot = ref source.Entries[i];
            if (!slot.Active) continue;
            slot.ReadSnapshot(out object key, out _);
            result.Write(key, key);
        }
        return result;
    }
    static object SetIntersection(JsKeyedCollection source, object other)
    {
        SetRecord record = ReadSetRecord(other);
        var result = new JsKeyedCollection(true);
        if (source.Size <= record.Size)
        {
            var cursor = new JsCollectionIterator(source, 0);
            try
            {
                while (cursor.Take(out object key, out _))
                    if (Truthy(record.Has.InvokeWithReceiver(record.Object, new[] { key }))) result.Write(key, key);
            }
            finally { cursor.Finish(); }
        }
        else
        {
            object iterator = SetKeysIterator(record);
            while (SetKeysNext(iterator, out object key)) if (source.Contains(key)) result.Write(key, key);
        }
        return result;
    }
    static object SetDifference(JsKeyedCollection source, object other)
    {
        SetRecord record = ReadSetRecord(other);
        var result = CopySet(source);
        if (source.Size <= record.Size)
        {
            // Unlike intersection, this branch traverses the original snapshot.
            var cursor = new JsCollectionIterator(result, 0);
            try
            {
                while (cursor.Take(out object key, out _))
                    if (Truthy(record.Has.InvokeWithReceiver(record.Object, new[] { key }))) result.Remove(key);
            }
            finally { cursor.Finish(); }
        }
        else
        {
            object iterator = SetKeysIterator(record);
            while (SetKeysNext(iterator, out object key)) result.Remove(key);
        }
        return result;
    }
    static object SetSymmetricDifference(JsKeyedCollection source, object other)
    {
        SetRecord record = ReadSetRecord(other);
        object iterator = SetKeysIterator(record);
        var result = CopySet(source);
        while (SetKeysNext(iterator, out object key))
        {
            // Membership is checked against the live receiver, so duplicates in
            // an arbitrary keys iterator do not simply toggle the result.
            if (source.Contains(key)) result.Remove(key);
            else result.Write(key, key);
        }
        return result;
    }
    enum SetRelation { Subset, Superset, Disjoint }
    static object TestSetRelation(JsKeyedCollection source, object other, SetRelation relation)
    {
        SetRecord record = ReadSetRecord(other);
        if (relation == SetRelation.Subset && source.Size > record.Size ||
            relation == SetRelation.Superset && source.Size < record.Size) return BoxBoolean(false);
        if (relation == SetRelation.Subset || relation == SetRelation.Disjoint && source.Size <= record.Size)
        {
            var cursor = new JsCollectionIterator(source, 0);
            try
            {
                while (cursor.Take(out object key, out _))
                {
                    bool present = Truthy(record.Has.InvokeWithReceiver(record.Object, new[] { key }));
                    if (relation == SetRelation.Subset ? !present : present) return BoxBoolean(false);
                }
            }
            finally { cursor.Finish(); }
        }
        else
        {
            object iterator = SetKeysIterator(record);
            while (SetKeysNext(iterator, out object key))
            {
                bool present = source.Contains(key);
                if (relation == SetRelation.Superset ? !present : present)
                {
                    // A successful iterator step followed by an early answer
                    // must observe return(), including any exception it throws.
                    CloseIteration(iterator, false);
                    return BoxBoolean(false);
                }
            }
        }
        return BoxBoolean(true);
    }
    static object SetUnion(JsKeyedCollection source, object other)
    {
        SetRecord record = ReadSetRecord(other);
        object iterator = SetKeysIterator(record);
        // keys() and the lookup of next run before the receiver is copied.
        var result = CopySet(source);
        while (SetKeysNext(iterator, out object key)) result.Write(key, key);
        return result;
    }
}
