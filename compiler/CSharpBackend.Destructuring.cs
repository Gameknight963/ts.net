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
            if(binding.kind!=NodeKind.Binding)return FailExpression(child);
            bool assignment=binding.name!=0&&Text(binding.name)=="$assignment";
            bool exported=binding.fourth!=0&&!assignment;
            if(exported&&(Node(binding.fourth).kind!=NodeKind.Property||Node(binding.fourth).fourth!=0))return FailExpression(child);
            string key=n.constant&&!binding.constant?Box(binding.third):"Js.GetUndefined()";
            // Source property coercion precedes evaluation of an assignment target.
            if(n.constant&&!binding.constant&&assignment) {
                body.AppendLine($"object sourceKey{child}=Js.PropertyKey({key});");
                key="sourceKey"+child;
            }
            Func<string,string> store=assignment&&binding.fourth!=0?PrepareBindingAssignment(binding.fourth,child,body):null;
            string value="bindingValue"+child;
            string read=binding.constant?$"Js.RestDestructuring({cursor},{(n.constant?NewConstructedObject(binding.type):il_number_array(binding.type,c)?"new NumberArray(0)":"new JsArray(0)")})":
                $"Js.ReadDestructuring({cursor},{key})";
            body.AppendLine($"object {value}={read};");
            if(binding.left!=0)body.AppendLine($"if(Js.IsUndefined({value})){value}={Box(binding.left)};");
            if(binding.right!=0)body.Append(Destructure(binding.right,value));
            else if(store!=null)body.AppendLine(store(value));
            else if(exported) {
                Node target=Node(binding.fourth);string converted="exportValue"+child;
                body.AppendLine($"{TypeName(binding.type)} {converted}={ConvertObject(value,binding.type)};");
                body.AppendLine($"Js.Set({Box(target.left)},{Literal(Text(target.name))},{BoxCode(converted,binding.type)});");
            }
            else {
                int type=get_symbol(binding.symbol,c).type;
                string converted=ConvertObject(value,binding.type);
                converted=ConvertCode(converted,binding.type,type);
                body.AppendLine($"{Name(binding.symbol)}={converted};{Flag(binding.symbol)}=true;");
            }
        }
        return $$"""
            {
                object {{cursor}}=Js.BeginDestructuring({{source}},{{(n.constant?"true":"false")}});
                bool {{suppress}}=false;
                try {
                    {{body}}
                }catch(Exception bindingError{{id}}) when(bindingError{{id}} is not ControlCompletion) { {{suppress}}=true;throw; }
                finally {
                    if({{suppress}}) {
                        try { Js.CloseDestructuring({{cursor}}); } catch { }
                    } else Js.CloseDestructuring({{cursor}});
                }
            }
            """;
    }
    Func<string,string> PrepareBindingAssignment(int assignment,int binding,StringBuilder body)
    {
        return PrepareTargetAssignment(Node(assignment).left,binding,body);
    }
    Func<string,string> PrepareTargetAssignment(int id,int binding,StringBuilder body)
    {
        while(Node(id).kind==NodeKind.Assert)id=Node(id).left;
        Node target=Node(id);
        if(target.kind==NodeKind.Name)
            return value=>$"Discard({Store(target.symbol,ConvertObject(value,get_symbol(target.symbol,c).type))});";
        if(target.kind is not (NodeKind.Property or NodeKind.Index)){Unsupported(id);return null;}
        string receiver="bindingReceiver"+binding,key="bindingKey"+binding;
        body.AppendLine($"object {receiver}={Box(target.left)};");
        if(target.kind==NodeKind.Index) {
            body.AppendLine($"object {key}={Box(target.right)};");
            return value=>$"Js.IndexSet({receiver},{key},{value});";
        }
        if(target.fourth!=0) {
            body.AppendLine($"object {key}={Box(target.fourth)};");
            return value=>$"Js.PrivateSet({receiver},{key},{value});";
        }
        return value=>$"Js.Set({receiver},{Literal(Text(target.name))},{value});";
    }
}
