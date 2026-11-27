using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    string ObjectExpression(int id)
    {
        Node n=Node(id);
        string value=n.right!=0?NewConstructedObject(Node(n.right).type):n.constant?NewConstructedObject(n.type):"new JsDynamicObject()";
        if(n.constant)value=$"EnumLiteral({value})";
        foreach(int property in Chain(n.children)) {
            Node p=Node(property);
            if(p.kind==NodeKind.Spread){value=$"SpreadLiteral({value},{Box(p.left)})";continue;}
            if(p.fourth!=0&&Node(p.fourth).kind==NodeKind.Undefined) {
                value=$"PrototypeLiteral({value},{Box(p.left)})";continue;
            }
            string key=p.right==0?Literal(Text(p.name)):$"Js.PropertyKey({Box(p.right)})";
            // Nested calls finish all preceding entries before converting this
            // key, evaluating its value and creating the own data property.
            int mode=p.third==0?0:Node(p.third).constant?1:2;
            value=$"DefineLiteral({value},{key},{Box(p.left)},{(p.constant?"true":"false")},{(p.fourth!=0?"true":"false")},{mode})";
        }
        return n.fourth==0?value:$"ModuleLiteral({value})";
    }
}
