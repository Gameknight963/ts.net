using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    bool HasSpread(int first)=>Chain(first).Any(id=>Node(id).kind==NodeKind.Spread);
    bool HasRest(int fn)=>Chain(Node(fn).children).Any(id=>Node(id).third!=0);
    string ArgumentList(int first)
    {
        string list="new JsArray(0)";
        foreach(int argument in Chain(first)) {
            Node n=Node(argument);
            list=n.kind==NodeKind.Spread?$"SpreadArguments({list},{Box(n.left)})":$"AppendArgument({list},{Box(argument)})";
        }
        return list;
    }
    string ArgumentVector(int first)=>HasSpread(first)?$"ArgumentValues({ArgumentList(first)})":$"new object[] {{{string.Join(",",Chain(first).Select(Box))}}}";
    const string ArgumentHelpers="""
static JsArray AppendArgument(JsArray arguments,object value) {arguments.Append(value);return arguments;}
static JsArray SpreadArguments(JsArray arguments,object value) {arguments.Spread(value,0);return arguments;}
static object[] ArgumentValues(JsArray arguments) {int count=checked((int)arguments.Length());var result=new object[count];for(int i=0;i<count;i++)result[i]=arguments.ElementAt((uint)i);return result;}
static JsArray AppendArrayLiteral(JsArray array,object value) {if(array is NumberArray numbers)numbers.AppendLiteralNumber(Js.Cast<double?>(value,"checked conversion failed"));else array.Append(value);return array;}
static JsArray HoleArrayLiteral(JsArray array) {array.AppendHole();return array;}
static JsArray SpreadArrayLiteral(JsArray array,object source) {Js.RestDestructuring(Js.BeginDestructuring(source,false),array);return array;}
""";
}
