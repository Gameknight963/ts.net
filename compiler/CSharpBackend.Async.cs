using System.Globalization;
using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    string AsyncExpression(int id)
    {
        Node n=Node(id);
        string result=n.kind switch {
            NodeKind.AsyncAwait=>n.right==0?$"Js.AsyncAwait({Box(n.left)})":$"Js.AsyncAwaitContinue({Box(n.left)},{Box(n.right)})",
            NodeKind.AsyncPropertyKey=>$"Js.PropertyKey({Box(n.left)})",
            NodeKind.AsyncResume=>$"Js.AsyncResumeRegion({Box(n.left)},{(n.right==0?"0":AsyncRegion(Node(n.right).token,true))})",
            NodeKind.AsyncTry=>$"Js.AsyncTry({Box(n.left)},{Box(n.right)},{Box(n.third)},{Box(n.fourth)},{AsyncRegion(n.name)})",
            NodeKind.AsyncTryEnd=>$"Js.AsyncTryEnd({AsyncRegion(n.name)})",
            NodeKind.AsyncIteratorTry=>$"Js.AsyncIteratorTry({Box(n.left)},{Box(n.right)},{Box(n.third)},{AsyncRegion(n.name)})",
            NodeKind.CloseAsyncIteration=>$"Js.CloseAsyncIteration({Box(n.left)})",
            NodeKind.CloseDestructuring=>$"Js.CloseDestructuring({Box(n.left)})",
            NodeKind.ForAwaitNext=>$"Js.ForAwaitNext({Box(n.left)})",
            NodeKind.ForAwaitClose=>$"Js.ForAwaitClose({Box(n.left)})",
            NodeKind.RequireIteratorResult=>$"Js.RequireIteratorResult({Box(n.left)})",
            NodeKind.ForAwaitAccept=>$"Js.BoxBoolean(Js.ForAwaitAccept({Box(n.left)},{Box(n.right)}))",
            NodeKind.ForAwaitNeedsClose=>$"Js.BoxBoolean(Js.ForAwaitNeedsClose({Box(n.left)}))",
            NodeKind.AsyncIterationStart=>$"Js.BeginAsyncIteration({Box(n.left)},{(n.constant?"true":"false")})",
            NodeKind.AsyncIterationNext=>$"Js.BoxBoolean(Js.NextAsyncIteration({Box(n.left)}))",
            NodeKind.AsyncIterationValue=>$"Js.AsyncIterationValue({Box(n.left)})",
            NodeKind.DestructuringState=>$"Js.BeginDestructuring({Box(n.left)},{(n.constant?"true":"false")})",
            NodeKind.DestructuringRead=>n.constant?$"Js.SkipDestructuring({Box(n.left)})":$"Js.ReadDestructuring({Box(n.left)},{Box(n.right)})",
            NodeKind.DestructuringRest=>$"Js.RestDestructuring({Box(n.left)},new {(n.constant?"JsDynamicObject":il_number_array(n.type,c)?"NumberArray":"JsArray")}({(n.constant?"":"0")}))",
            NodeKind.SavedCall=>n.right==0?$"Js.CallFunction({Box(n.left)},{ArgumentVector(n.children)})":$"Js.CallMethod({Box(n.left)},{Box(n.right)},{ArgumentVector(n.children)})",
            _=>FailExpression(id)
        };
        return ConvertObject(result,n.type);
    }
    string AsyncRegion(int text,bool token=false)=>(checked((int)number(token?get_token(text,c).text:text,c))).ToString(CultureInfo.InvariantCulture);
}
