using System;

sealed partial class OwnProperties
{
    object BeginNumberWrite(ref object value)
    {
        if (value is NumberCell) return value;
        if (value is not double number) return null;
        numericWrites |= HasNumberCells;
        return value = new NumberCell(number) { Boxed = value };
    }
    internal object BeginNumberWrite(string key)
    {
        if (key == key0) return BeginNumberWrite(ref value0);
        if (key == key1) return BeginNumberWrite(ref value1);
        if (key == key2) return BeginNumberWrite(ref value2);
        if (key == key3) return BeginNumberWrite(ref value3);
        if (tail != null && tail.TryGetValue(key, out object stored)) {
            object token = BeginNumberWrite(ref stored);
            if (token != null) tail[key] = stored;
            return token;
        }
        return tailOrder is SingleProperty single && key == single.Key ? BeginNumberWrite(ref single.Value) : null;
    }
    internal static double ReadNumberWrite(object token) => ((NumberCell)token).Value;
    internal static void FinishNumberWrite(object token, double value)
    {
        var cell = (NumberCell)token;
        cell.Value = value;
        cell.Boxed = null;
    }
}

public abstract partial class TsObject
{
    public virtual object TryBeginNumberPropertyWrite(string key)
    {
        // Only ordinary own data properties pass. CLR overrides, descriptors,
        // proxies, accessors and absent properties keep the original loop.
        if (GetType() != typeof(JsDynamicObject) && GetType() != typeof(JsClassInstance) && this is not JsCreatedObject) return null;
        return BeginStoredNumberWrite(key);
    }
    // Compiler-generated sealed dynamic records explicitly opt into this path.
    protected object BeginStoredNumberWrite(string key)
    {
        if (IsModuleNamespace || ((JsDescriptorObject)this).HasPropertyDescriptors || TryOwnAccessor(key, out _)) return null;
        return extra?.BeginNumberWrite(key);
    }
}

public static partial class Js
{
    // The permitted body cannot run user code or expose intermediate writes.
    // Keep the mutable primitive cell, not the receiver, until commit.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
    public static object BeginNumberPropertyWrite(object receiver, string key) =>
        receiver is TsObject obj ? obj.TryBeginNumberPropertyWrite(key) : null;
    public static double ReadNumberPropertyWrite(object token) => OwnProperties.ReadNumberWrite(token);
    public static void FinishNumberPropertyWrite(object token, double value) => OwnProperties.FinishNumberWrite(token, value);
}
