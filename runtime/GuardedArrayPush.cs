using System;
using System.Runtime.CompilerServices;

public abstract partial class TsObject
{
    public static bool IsPlainDataRecord<T>(object value) => value is TsObject record &&
        value.GetType() == typeof(T) && !record.HasPropertyOverrides;
}

public partial class JsArray
{
    internal void AppendGuarded(object value) => values.Set(values.Length, value);
    internal object[] ClassElementStorage() => GetType() == typeof(JsArray) && !HasIndexedAccessors &&
        values.Length <= (uint)values.Dense.Length ? values.Dense : null;
    internal object[] ClassElements<T>(int lowMask, int highMask = 0) where T : JsNumericClassInstance
    {
        if (GetType() != typeof(JsArray) || HasIndexedAccessors || values.Length > (uint)values.Dense.Length) return null;
        object[] elements = values.Dense;
        ulong mask = (uint)lowMask | (ulong)(uint)highMask << 32;
        for (int i = 0; i < (int)values.Length; i++)
            if (elements[i] is not T item || item.GetType() != typeof(T) || !item.HasDefinedClassFields(mask)) return null;
        return elements;
    }

    internal object[] PlainRecordElements<T>() where T : TsObject
    {
        if (GetType() != typeof(JsArray) || HasIndexedAccessors || values.Length > (uint)values.Dense.Length) return null;
        object[] elements = values.Dense;
        for (int i = 0; i < (int)values.Length; i++)
            if (!TsObject.IsPlainDataRecord<T>(elements[i])) return null;
        return elements;
    }

}

public static partial class Js
{
    public static object[] TryClassArrayStorage(object receiver) =>
        receiver is JsArray array ? array.ClassElementStorage() : null;

    public static bool HasClassArrayStorage(object[] buffer) => buffer != null;
    public static int ClassArrayLength(object receiver) => (int)((JsArray)receiver).Length();

    public static object[] TryClassArray<T>(object receiver, int mask) where T : JsNumericClassInstance =>
        receiver is JsArray array ? array.ClassElements<T>(mask) : null;

    public static object[] TryClassArrayWide<T>(object receiver, int lowMask, int highMask) where T : JsNumericClassInstance =>
        receiver is JsArray array ? array.ClassElements<T>(lowMask, highMask) : null;

    public static object[] TryPlainRecordArray<T>(object receiver) where T : TsObject =>
        receiver is JsArray array ? array.PlainRecordElements<T>() : null;

    public static bool CanGuardPrivateArrayPush(object receiver, double limit)
    {
        if (receiver is not JsArray array || receiver.GetType() != typeof(JsArray) ||
            !(limit > 0 && limit <= 1048576) || array.Length() != 0 || !array.LengthWritable || array.HasOwn("push") || !array.CanAppendDirectly) return false;
        var prototype = ArrayPrototype;
        if (!prototype.HasOwn("push") || prototype.TryOwnAccessor("push", out _) ||
            !ReferenceEquals(prototype.Get("push"), ArrayMethods.Push)) return false;
        return true;
    }

    public static bool GuardPrivateArrayPush(object receiver, double limit)
    {
        if (!CanGuardPrivateArrayPush(receiver, limit)) return false;
        ((JsArray)receiver).ReserveCapacity((int)Math.Ceiling(limit));
        return true;
    }

    public static object[] GuardArrayPushStringArguments(object receiver, object input, double limit)
    {
        if (!CanGuardPrivateArrayPush(receiver, limit) || input is not JsArray names ||
            names.ClassElementStorage() is not { } values) return null;
        int count = (int)Math.Ceiling(limit);
        if ((uint)count > names.Length()) return null;
        for (int i = 0; i < count; i++) if (values[i] is not string) return null;
        ((JsArray)receiver).ReserveCapacity(count);
        return values;
    }

    // Emitted only inside a loop whose guard and body proof keep these checks valid.
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double ArrayPushGuarded(object receiver, object value)
    {
        var array = (JsArray)receiver;
        array.AppendGuarded(value);
        return array.Length();
    }
}
