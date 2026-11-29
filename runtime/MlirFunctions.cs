using System;

public delegate object MlirFunctionBody(object environment, object receiver, object arguments);

public static partial class Js
{
    sealed class MlirCallable(MlirFunctionBody body, object environment, string name, int length, string source)
        : JsMethodFunction(null, null, name, length)
    {
        TsObject home;
        internal override void SetObjectHome(TsObject value) => home = value;
        public override object InvokeWithReceiver(object receiver, object[] arguments)
            => body(environment, home == null ? receiver : new JsObjectMethodReceiver(home, receiver), arguments);
        public override string GetSourceText() => source;
    }

    public static object MlirFunction(MlirFunctionBody body, object environment, string name, int length, string source, bool ordinary)
    {
        var function = new MlirCallable(body, environment, name, length, source);
        return ordinary ? MarkFunctionPrototype(function) : function;
    }
    public static object MlirArgument(object arguments, int index) => FunctionArgument((object[])arguments, index);
    public static object MlirRest(object arguments, int index) => FunctionRest((object[])arguments, index, false);
    public static object MlirRawArguments(object arguments) => JsFunctionMethod.ApplyArguments(arguments);
    public static object MlirArgumentsReceiver(object receiver, object arguments)
    {
        var source = (object[])arguments;
        var values = new object[source.Length + 1];
        values[0] = receiver; Array.Copy(source, 0, values, 1, source.Length);
        return new JsArgumentsReceiver(receiver, values);
    }
    static readonly FunctionBody MlirClassAllocator = static _ => new JsClassInstance();
    public static object MlirCreateClass(string name, object fields, object constructor, object parent, bool derived, string source)
        => new JsClassFunction(name, MlirClassAllocator, fields, constructor, parent, derived) { DeclaredSource = source };
    public static object MlirPrivateMember(string name, int kind) => new JsPrivateMember(name, (JsPrivateKind)kind);
}
