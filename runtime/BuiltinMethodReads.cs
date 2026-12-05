public abstract partial class TsObject
{
    internal void WatchBuiltinMethods() => extra?.WatchBuiltinMethods();
    internal bool HasStableBuiltinMethods => extra?.HasStableBuiltinMethods == true;
}

public static partial class Js
{
    sealed class WatchedBuiltinMethods
    {
        readonly TsObject prototype;
        internal readonly JsFunction CharCodeAt, CharAt, Slice, Substring, Includes, Replace, Split, Trim, IndexOf;
        internal readonly JsFunction Test, Exec;

        internal WatchedBuiltinMethods(JsFunction constructor, bool text)
        {
            prototype = constructor.Get("prototype") as TsObject;
            // Cache only own data methods on ordinary intrinsic prototypes.
            // An accessor has to run with the original receiver on every read.
            if (text ? prototype is not JsBoxedPrimitive : prototype?.GetType() != typeof(JsClassInstance)) return;

            prototype.WatchBuiltinMethods();
            JsFunction Read(string name) => prototype.OwnDataValue(name) as JsFunction;
            if (text)
            {
                CharCodeAt = Read("charCodeAt");
                CharAt = Read("charAt");
                Slice = Read("slice");
                Substring = Read("substring");
                Includes = Read("includes");
                Replace = Read("replace");
                Split = Read("split");
                Trim = Read("trim");
                IndexOf = Read("indexOf");
            }
            else
            {
                Exec = Read("exec");
                Test = Read("test");
            }
        }

        // A write or deletion clears the store's bit. Adding an accessor
        // over a data method also writes the store before exposing the getter.
        internal bool IsValid(JsFunction constructor) =>
            prototype != null && prototype.HasStableBuiltinMethods && constructor.HasObjectPrototype(prototype);
    }

    static class StringMethodsSnapshot
    {
        internal static readonly WatchedBuiltinMethods Current = new(RuntimeNamespaces.String, text: true);
    }

    static class RegExpMethodsSnapshot
    {
        internal static readonly WatchedBuiltinMethods Current = new(RuntimeNamespaces.RegExp, text: false);
    }
}
