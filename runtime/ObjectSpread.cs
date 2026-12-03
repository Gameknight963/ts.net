using System;
using System.Collections.Generic;
using System.Globalization;

public abstract partial class TsObject
{
    internal static object CreateIteratorResult(object value, object done)
    {
        // Both entries are ordinary own data properties on a fresh object.
        // Initializing their store directly avoids general property-write checks.
        return new JsDynamicObject { extra = new OwnProperties(value, done) };
    }
    public void DefineOwn(string key, object value)
    {
        if (this is JsNumericClassInstance numeric) numeric.MaterializeProperties();
        if (!IsExtensible && !HasOwn(key)) throw new InvalidOperationException("Object is not extensible");
        accessors?.Remove(key); (extra ??= new OwnProperties())[key] = value;
    }
    public virtual void MarkPresent(string key) { }
    internal bool TrySpreadOrdinaryDataTo(TsObject destination)
    {
        if (ReferenceEquals(this, destination) ||
            GetType() != typeof(JsDynamicObject) || destination.GetType() != typeof(JsDynamicObject) ||
            ((JsDynamicObject)this).HasPropertyDescriptors || ((JsDynamicObject)destination).HasPropertyDescriptors ||
            accessors != null || destination.accessors != null) return false;

        OwnProperties properties = extra;
        if (properties == null || properties.Count == 0) return true;
        if (properties.MayHaveIndexKeys || properties.HasSymbolKeys) return false;
        // No accessors or exotic keys means the store is already in spread order.
        // Copying it also detaches mutable numeric cells from the source.
        if (destination.extra == null)
        {
            destination.extra = new OwnProperties(properties);
            return true;
        }
        foreach (string key in properties.Keys)
            if (properties.TryGetValue(key, out object stored)) destination.DefineOwn(key, stored);
        return true;
    }
    public void CopySpreadExtras(object destination)
    {
        if (this is JsNumericClassInstance sourceNumeric) sourceNumeric.MaterializeProperties();
        if (destination is JsNumericClassInstance destinationNumeric) destinationNumeric.MaterializeProperties();
        if (extra != null) ((TsObject)destination).extra = new OwnProperties(extra);
    }
    public virtual object CloneForSpread()
    {
        var result = (TsObject)MemberwiseClone();
        ObjectMetadata metadata = propertyState?.Metadata?.Copy();
        if (extra is { } properties) result.propertyState = new OwnProperties(properties) {Accessors = accessors, Metadata = metadata};
        else if (propertyState != null) result.propertyState = new ObjectPropertyState {Accessors = accessors, Metadata = metadata};
        return result;
    }
}

public static partial class Js
{
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static bool IsExactSpread<T>(object source) => source != null && source.GetType() == typeof(T);

    // Only generated data classes with the exact expected layout may be cloned.
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static object TryCloneSpread<T>(object source) =>
        source is TsObject value && source.GetType() == typeof(T) ? value.CloneForSpread() : null;

    public static void ObjectSpread(object destination, object source)
    {
        var target = (TsObject)destination;
        if (source == null || ReferenceEquals(source, Undefined)) return;
        if (source is TsObject value) {
            if (value.TrySpreadOrdinaryDataTo(target)) return;
            var keys = (JsArray)value.OwnPropertyNames();
            for (int i = 0; i < keys.Length(); i++) {
                string key = (string)keys.Get(i.ToString(CultureInfo.InvariantCulture));
                if (value.HasOwn(key) && value.ForInEnumerable(key)) target.DefineOwn(key, value.Get(key));
            }
        } else if (source is string text) {
            for (int i = 0; i < text.Length; i++) target.DefineOwn(i.ToString(CultureInfo.InvariantCulture), text[i].ToString());
        }
    }
}
