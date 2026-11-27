using System.Text;
using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    readonly HashSet<int> parameterBindings=[];
    IEnumerable<int> PatternBindings(int id)
    {
        if(id==0)yield break;
        Node n=Node(id);
        if(n.kind==NodeKind.Binding) {
            if(n.symbol!=0)yield return n.symbol;
            foreach(int symbol in PatternBindings(n.right))yield return symbol;
        }else if(n.kind==NodeKind.Destructure)foreach(int child in Chain(n.children))foreach(int symbol in PatternBindings(child))yield return symbol;
    }
    string Destructure(int id,string source)
    {
        Node n=Node(id);string cursor="cursor"+id,suppress="cursorError"+id;
        var body=new StringBuilder();
        foreach(int child in Chain(n.children)) {
            Node binding=Node(child);
            if(binding.kind==NodeKind.Undefined){body.AppendLine($"Js.SkipDestructuring({cursor});");continue;}
            if(binding.kind!=NodeKind.Binding||binding.fourth!=0||binding.name!=0&&Text(binding.name)=="$assignment")return FailExpression(child);
            string value="bindingValue"+child;
            string read=binding.constant?$"Js.RestDestructuring({cursor},new {(n.constant?"JsDynamicObject":il_number_array(binding.type,c)?"NumberArray":"JsArray")}({(n.constant?"":"0")}))":
                $"Js.ReadDestructuring({cursor},{(n.constant?Box(binding.third):"Js.GetUndefined()")})";
            body.AppendLine($"object {value}={read};");
            if(binding.left!=0)body.AppendLine($"if(Js.IsUndefined({value})){value}={Box(binding.left)};");
            if(binding.right!=0)body.Append(Destructure(binding.right,value));
            else {
                int type=get_symbol(binding.symbol,c).type;
                string converted=ConvertObject(value,binding.type);
                if(Kind(type)!=Kind(binding.type))converted=ConvertObject(BoxCode(converted,binding.type),type);
                body.AppendLine($"{Name(binding.symbol)}={converted};{Flag(binding.symbol)}=true;");
            }
        }
        return $$"""
            {
                object {{cursor}}=Js.BeginDestructuring({{source}},{{(n.constant?"true":"false")}});
                bool {{suppress}}=false;
                try {
                    {{body}}
                }catch { {{suppress}}=true;throw; }
                finally {
                    if({{suppress}}) {
                        try { Js.CloseDestructuring({{cursor}}); } catch { }
                    } else Js.CloseDestructuring({{cursor}});
                }
            }
            """;
    }
}
