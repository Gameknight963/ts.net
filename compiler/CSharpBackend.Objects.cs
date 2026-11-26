using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    string ObjectExpression(int id)
    {
        Node n=Node(id);
        // Enum initialization and module namespace sealing require their own
        // representations; do not silently emit an ordinary mutable object.
        if(n.constant||n.fourth!=0)return FailExpression(id);
        string value="new JsDynamicObject()";
        foreach(int property in Chain(n.children)) {
            Node p=Node(property);
            if(p.kind==NodeKind.Spread){value=$"SpreadLiteral({value},{Box(p.left)})";continue;}
            if(p.third!=0)return FailExpression(property);
            if(p.fourth!=0) {
                if(Node(p.fourth).kind!=NodeKind.Undefined)return FailExpression(property);
                value=$"PrototypeLiteral({value},{Box(p.left)})";continue;
            }
            string key=p.right==0?Literal(Text(p.name)):$"Js.PropertyKey({Box(p.right)})";
            // Nested calls finish all preceding entries before converting this
            // key, evaluating its value and creating the own data property.
            value=$"DefineLiteral({value},{key},{Box(p.left)},{(p.constant?"true":"false")})";
        }
        return value;
    }
}
