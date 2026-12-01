using System;

public static partial class Js
{
    static class AmbientGlobals
    {
        internal static readonly object Reference = new JsFunction((FunctionBody)(static arguments =>
            new GlobalBindingReference(Text(FunctionArgument(arguments, 0)))), null, "__globalReference", 1);
    }

    // Internal compiler reference, never a value exposed by a source identifier.
    // A plain assignment checks the host binding after evaluating its RHS.
    sealed class GlobalBindingReference(string name) : TsObject
    {
        static Exception Missing(string name) => MakeThrown(new JsCaughtError("ReferenceError", name + " is not defined"));
        public override object Get(string key)
        {
            if (key != "value" && key != "typeofValue") throw new InvalidOperationException("Invalid global reference read");
            if (!GlobalEnvironment.Value.HasProperty(name)) {
                if (key == "typeofValue") return Undefined;
                throw Missing(name);
            }
            return GlobalEnvironment.Value.Get(name);
        }
        public override object GetWithReceiver(string key, object receiver) => Get(key);
        public override object Set(string key, object value)
        {
            if (key != "value") throw new InvalidOperationException("Invalid global reference write");
            if (!GlobalEnvironment.Value.TryWriteExistingGlobal(name, value)) throw Missing(name);
            return value;
        }
    }
}

public abstract partial class TsObject
{
    internal bool TryWriteExistingGlobal(string key, object value)
    {
        if (HasOwn(key)) { Set(key, value); return true; }
        return SetInheritedProperty(key, value);
    }
}
