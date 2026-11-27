// Compiler contracts for sealed subclasses that add only type metadata. They
// must inherit the matching runtime class's property behavior without overrides
// or additional storage. Ordinary CLR subclasses retain their virtual fallback.
public interface IStoredDynamicObject { }
public interface IStoredClassInstance { }

public abstract partial class TsObject
{
    internal bool UsesDynamicObjectStorage => GetType() == typeof(JsDynamicObject) || this is JsDynamicObject and IStoredDynamicObject;
    internal bool UsesClassInstanceStorage => GetType() == typeof(JsClassInstance) || this is JsClassInstance and IStoredClassInstance;
}
