using System.Text;
using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    string ClassFactories()
    {
        var types=new HashSet<int>();var code=new StringBuilder();
        for(int id=1;id<=c.node_store.count();id++) {
            Node n=Node(id);if(n.kind!=NodeKind.ClassValue)continue;
            int type=Node(n.fourth).type;if(!types.Add(type))continue;
            if(c.class_sources.TryGetValue(type,out int source))code.AppendLine($"[FunctionSource({Literal(Text(source))})]");
            code.AppendLine($"static object AllocateClass{type}(object[] ignored)=>{NewConstructedClass(type)};");
        }
        return code.ToString();
    }
    string ClassExpression(int id)
    {
        Node n=Node(id);int type=Node(n.fourth).type;string result="klass"+id;
        string name=Node(n.fourth).left==0?Literal(Text(n.name)):$"Js.PropertyKey({Box(Node(n.fourth).left)})";
        var code=new StringBuilder($"((Func<object>)(()=>{{object {result}=Js.CreateClass({name},(FunctionBody)AllocateClass{type},{Box(n.left)},{(n.right==0?"Js.GetUndefined()":Box(n.right))},{(n.third==0?"Js.GetUndefined()":Box(n.third))},{(n.third==0?"false":"true")});\n");
        foreach(int member in Chain(n.children)) {
            Node method=Node(member);
            if(method.kind==NodeKind.Expression){code.Append(Statement(member));continue;}
            if(method.kind==NodeKind.Variable){code.AppendLine($"{Name(method.symbol)}=Js.PropertyKey({Box(method.left)});{Flag(method.symbol)}=true;");continue;}
            if(method.fourth!=0) {
                int kind=checked((int)number(get_token(Node(method.fourth).token,c).text,c));
                code.AppendLine($"{Name(method.symbol)}=Js.DefinePrivateMember({result},{Literal(Text(method.name))},{kind},{(method.left==0?"Js.GetUndefined()":Box(method.left))},{Box(method.right)});{Flag(method.symbol)}=true;");
                continue;
            }
            string key=method.right==0?Literal(Text(method.name)):$"Js.PropertyKey({Box(method.right)})";
            if(method.symbol!=0&&method.left==0) {
                code.AppendLine($"{Name(method.symbol)}=Js.DefineAutoAccessor({result},{key},{(method.constant?"true":"false")});{Flag(method.symbol)}=true;");continue;
            }
            int mode=method.third==0?0:Node(method.third).constant?1:2;
            code.AppendLine($"Js.DefineClassMethod({result},{key},{Box(method.left)},{(method.constant?"true":"false")},{mode});");
        }
        return code.Append($"return {result};}}))()").ToString();
    }
    string ClassFieldStatement(int id)
    {
        Node n=Node(id);
        if(n.symbol!=0) {
            int mode=checked((int)number(get_token(Node(n.third).token,c).text,c));
            return $"Js.InitializePrivateMember({Box(n.left)},{Box(n.fourth)},{Box(n.right)},{mode},{(n.constant?"true":"false")});\n";
        }
        if(n.fourth!=0)return n.children!=0?$"Js.AssignAutoAccessorBacking({Box(n.left)},{Box(n.fourth)},{Box(n.right)});\n":
            $"Js.InitializeAutoAccessor({Box(n.left)},{Box(n.fourth)},{Box(n.right)},{(n.constant?"true":"false")});\n";
        if(NativeFieldDefinition(id) is string definition)return definition;
        string key=n.third==0?Literal(Text(n.name)):$"Js.PropertyKey({Box(n.third)})";
        return $"DefineField({Box(n.left)},{key},{Box(n.right)},{(n.constant?"true":"false")});\n";
    }
    string SuperCallExpression(int id)
    {
        Node n=Node(id);
        return $"FinishSuper(BeginSuper({Box(n.left)}),{ArgumentList(n.children)})";
    }
    const string ClassHelpers="""
static void DefineField(object target,string key,object value,bool inferName)=>Js.DefineClassField(target,key,inferName?Js.NamePropertyFunction(value,key):value);
sealed class SuperTarget(object receiver,object constructor) { public readonly object Receiver=receiver,Constructor=constructor; }
static SuperTarget BeginSuper(object receiver)=>new(receiver,Js.GetSuperConstructor(receiver));
static object FinishSuper(SuperTarget target,object arguments)=>Js.SuperCall(target.Receiver,target.Constructor,arguments);
""";
}
