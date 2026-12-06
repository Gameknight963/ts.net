using System;
using System.Runtime.CompilerServices;
using System.Threading;

internal enum JsPrivateKind { Field, Method, Getter, Setter, AutoAccessor }

// The token has no reference back to the class. A stamped object need not
// keep the original declaration or its captured environment alive.
internal sealed class PrivateMethodBrandLayout
{
    int count;
    internal long AllocateMask()
    {
        if (Volatile.Read(ref count) >= 64) return 0;
        int index = Interlocked.Increment(ref count) - 1;
        return index < 64 ? 1L << index : 0;
    }
}

internal sealed class JsPrivateMethodInstance(PrivateMethodBrandLayout layout) : JsClassInstance, IStoredClassInstance
{
    long bits;
    internal bool MatchesPrivateMethodLayout(PrivateMethodBrandLayout expected) => ReferenceEquals(layout, expected);
    internal bool InstallPrivateMethod(long mask) => (Interlocked.Or(ref bits, mask) & mask) == 0;
    internal bool HasPrivateMethod(long mask) => (Volatile.Read(ref bits) & mask) != 0;
}

internal sealed class JsPrivateMember(string name, JsPrivateKind kind)
{
    sealed class Cell(object value, bool initialized)
    {
        internal object Value = value;
        internal bool Initialized = initialized;
    }
    readonly ConditionalWeakTable<TsObject, Cell> values = new();
    JsFunction method, getter, setter;
    PrivateMethodBrandLayout methodBrands;
    long methodBrandMask;
    static Exception Error(string message) => Js.MakeThrown(new JsCaughtError("TypeError", message));
    static TsObject Target(object receiver) => Js.ResolveThis(receiver) as TsObject ?? throw Error("Private member receiver must be an object");
    Cell Storage(object receiver) => values.TryGetValue(Target(receiver), out var cell) ? cell : throw Error("Receiver does not declare this private member");
    internal void Configure(object home, object function, int declarationKind)
    {
        if (declarationKind == (int)JsPrivateKind.Method) {
            if (kind == JsPrivateKind.Method && method is null && home is JsClassFunction owner) {
                methodBrands = owner.PrivateMethodBrands;
                methodBrandMask = methodBrands.AllocateMask();
            }
            method = (JsFunction)function;
            method.InferPropertyName(name);
        }
        if (declarationKind == (int)JsPrivateKind.Getter) { getter = (JsFunction)function; getter.InferPropertyName("get " + name); }
        if (declarationKind == (int)JsPrivateKind.Setter) { setter = (JsFunction)function; setter.InferPropertyName("set " + name); }
    }
    internal object DecoratorFunction(string declaration)
    {
        if (declaration == "method") return method;
        if (kind != JsPrivateKind.AutoAccessor) return declaration == "getter" ? getter : setter;
        return declaration == "getter" ? getter ?? Js.PrivateDecoratorAccessor(this, name, false) : setter ?? Js.PrivateDecoratorAccessor(this, name, true);
    }
    internal void Decorate(string declaration, JsFunction function)
    {
        if (declaration == "method") method = function;
        else if (declaration == "getter") getter = function;
        else setter = function;
    }
    internal object ReadBacking(object receiver) { var cell = Storage(receiver); return cell.Initialized ? cell.Value : throw Error("Private backing storage is not initialized"); }
    internal object WriteBacking(object receiver, object value) { var cell = Storage(receiver); if (!cell.Initialized) throw Error("Private backing storage is not initialized"); cell.Value = value; return Js.Undefined; }
    bool HasBrand(TsObject target) =>
        methodBrandMask != 0 && target is JsPrivateMethodInstance instance && instance.MatchesPrivateMethodLayout(methodBrands)
            ? instance.HasPrivateMethod(methodBrandMask) : values.TryGetValue(target, out _);
    internal bool Has(object receiver) => HasBrand(Target(receiver));
    internal object Read(object receiver)
    {
        if (kind == JsPrivateKind.Method) {
            if (!Has(receiver)) throw Error("Receiver does not declare this private member");
            return method;
        }
        var cell = Storage(receiver);
        if (kind is JsPrivateKind.Getter or JsPrivateKind.Setter) return getter is null ? throw Error("Private accessor has no getter") : getter.InvokeWithReceiver(receiver, Array.Empty<object>());
        if (kind == JsPrivateKind.AutoAccessor && getter != null) return getter.InvokeWithReceiver(receiver, Array.Empty<object>());
        return cell.Initialized ? cell.Value : throw Error("Private backing storage is not initialized");
    }
    internal object Write(object receiver, object value)
    {
        if (kind == JsPrivateKind.Method) {
            if (!Has(receiver)) throw Error("Receiver does not declare this private member");
            throw Error("Private method is not writable");
        }
        var cell = Storage(receiver);
        if (kind is JsPrivateKind.Getter or JsPrivateKind.Setter)
        {
            if (setter is null) throw Error("Private accessor has no setter");
            setter.InvokeWithReceiver(receiver, new[] { value });
        }
        else if (kind == JsPrivateKind.AutoAccessor && setter != null) setter.InvokeWithReceiver(receiver, new[] { value });
        else { if (!cell.Initialized) throw Error("Private backing storage is not initialized"); cell.Value = value; }
        return value;
    }
    internal void Initialize(object receiver, object value, int mode, bool inferName)
    {
        if (inferName) ((JsFunction)value).InferPropertyName(kind == JsPrivateKind.AutoAccessor ? "#" + name.TrimStart('#') + "_accessor_storage" : name);
        // Methods/accessors install their brand before fields. Auto-accessors
        // install the brand early but initialize their backing value in order.
        if (mode == 2)
        {
            var cell = Storage(receiver);
            if (cell.Initialized) throw Error("Private backing storage already exists");
            cell.Value = value; cell.Initialized = true; return;
        }
        if (mode == 3) { WriteBacking(receiver, value); return; }
        var target = Target(receiver);
        bool installed = methodBrandMask != 0 && target is JsPrivateMethodInstance instance && instance.MatchesPrivateMethodLayout(methodBrands)
            ? instance.InstallPrivateMethod(methodBrandMask) : values.TryAdd(target, new Cell(value, kind != JsPrivateKind.AutoAccessor));
        if (!installed) throw Error("Private member is already installed");
    }
}

public static partial class Js
{
    internal static JsFunction PrivateDecoratorAccessor(JsPrivateMember member, string name, bool setter) => new CollectionMethod((setter ? "set " : "get ") + name, setter ? 1 : 0, (receiver, args) => setter ? member.WriteBacking(receiver, FunctionArgument(args,0)) : member.ReadBacking(receiver));
    public static object DefinePrivateMember(object home, string name, int kind, object function, object existing)
    {
        var member = existing as JsPrivateMember ?? new JsPrivateMember(name, (JsPrivateKind)kind);
        member.Configure(home, function, kind); return member;
    }
    public static void InitializePrivateMember(object receiver, object member, object value, int mode, bool inferName) => ((JsPrivateMember)member).Initialize(receiver, value, mode, inferName);
    public static object PrivateGet(object receiver, object member) => ((JsPrivateMember)member).Read(receiver);
    public static object PrivateSet(object receiver, object member, object value) => ((JsPrivateMember)member).Write(receiver, value);
    public static bool PrivateHas(object member, object receiver) => ((JsPrivateMember)member).Has(receiver);
}
