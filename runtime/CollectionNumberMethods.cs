using System;
using System.Runtime.CompilerServices;

public static partial class Js
{
    public static void ReserveEmptyMapNumbers(object receiver, double first, double limit)
    {
        double additions = Math.Ceiling(limit) - first;
        // Bound eager reservation without changing the ordinary growth path.
        if (additions > 0 && additions <= (1 << 20) && receiver is JsKeyedCollection collection)
            collection.ReserveNumbers((int)additions);
    }
    // These guards inspect data only. Accessors and custom prototype chains
    // retain the original per-call property lookup and argument evaluation.
    public static bool GuardCollectionNumberMethod(object receiver, int method)
    {
        if (receiver is not JsKeyedCollection collection || (uint)method > 3) return false;
        string name = method switch {0 => "set", 1 => "get", 2 => "has", _ => "delete"};
        if (collection.TryOwnAccessor(name, out _)) return false;
        object target;
        if (collection.HasOwn(name)) target = collection.OwnDataValue(name);
        else {
            var prototype = collection.PropertyPrototype;
            if (prototype?.GetType() != typeof(JsCreatedObject)) return false;
            target = prototype.OwnDataValue(name);
        }
        return method switch {
            0 => !collection.IsSet && target is MapSetFunction,
            1 => !collection.IsSet && target is MapGetFunction,
            _ => target is CollectionKeyFunction function && function.Matches(collection.IsSet, method == 3)
        };
    }

    // Emitted only inside a source-code-free loop after the method/brand guard.
    // Keep native operation bodies out of the caller's fallback dispatch code.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static object CollectionSetNumbers(object receiver, double? key, double? value) =>
        MapSetFunction.SetNumbers((JsKeyedCollection)receiver, key, value);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static double? CollectionGetNumber(object receiver, double? key) =>
        MapGetFunction.ReadNumber((JsKeyedCollection)receiver, key);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool CollectionHasNumber(object receiver, double? key) =>
        CollectionKeyFunction.NumberKey((JsKeyedCollection)receiver, key, false);

    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool CollectionDeleteNumber(object receiver, double? key) =>
        CollectionKeyFunction.NumberKey((JsKeyedCollection)receiver, key, true);

    // Existing value/storage proofs let these calls pass doubles directly.
    // Lookup results remain nullable: a defined key can still be absent.
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static object CollectionSetRawNumbers(object receiver, double key, double value)
    {
        var map = (JsKeyedCollection)receiver;
        map.WriteMapNumbers(key, value);
        return map;
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static double? CollectionGetNumberKey(object receiver, double key) =>
        ((JsKeyedCollection)receiver).ReadNumberValue(key);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool CollectionHasNumberKey(object receiver, double key) =>
        ((JsKeyedCollection)receiver).ContainsNumber(key);
    [MethodImpl(MethodImplOptions.NoInlining)]
    public static bool CollectionDeleteNumberKey(object receiver, double key) =>
        ((JsKeyedCollection)receiver).RemoveNumber(key);
}
