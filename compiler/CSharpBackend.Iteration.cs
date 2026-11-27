using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    string IterationStatement(int id)
    {
        Node n=Node(id);int binding=n.left;
        if(Node(binding).kind==NodeKind.Block) {
            binding=Node(binding).children;
            if(binding==0||Node(binding).next!=0)return FailExpression(id);
        }
        Node target=Node(binding);
        bool pattern=target.kind==NodeKind.Destructure;
        bool named=target.kind is NodeKind.Variable or NodeKind.Name;
        int type=named?get_symbol(target.symbol,c).type:0;
        string iterator="iterator"+id,position="position"+id,closeable="closeable"+id,suppress="suppress"+id,item="item"+id;
        string done="break"+id;
        breaks.Push((id,done));loops.Push(id);
        string body=LoopBody(id,Statement(n.fourth));
        loops.Pop();breaks.Pop();
        string value=pattern?item:ConvertObject(item,type);
        string store;
        if(pattern)store=Destructure(binding,item);
        else if(target.kind==NodeKind.Variable)store=$"{Name(target.symbol)}={value};{Flag(target.symbol)}=true;";
        else {
            var prelude=new System.Text.StringBuilder();
            var write=PrepareTargetAssignment(binding,id,prelude);
            store=prelude+write(item);
        }
        string patternReset=pattern?string.Concat(PatternBindings(binding).Where(s=>!vars.Contains(s)).Select(s=>$"{Flag(s)}=false;")):"";
        string reset=ScopeCells(id)+(pattern?patternReset:
            target.kind==NodeKind.Variable&&!vars.Contains(target.symbol)?$"{Flag(target.symbol)}=false;":"");
        if(n.kind==NodeKind.ForIn)return "{"+reset+$$"""
            object {{iterator}}=Js.ForInStart({{Box(n.right)}});
            for(;;) {
                object {{item}}=Js.ForInNext({{iterator}});
                if(Js.IsUndefined({{item}}))break;
                {{ScopeCells(id)}}
                {{patternReset}}
                {{store}}
                {{body}}
            }
            }
            {{done}}:;
            """;
        return "{"+reset+$$"""
            object {{iterator}}=Js.IterationStart({{Box(n.right)}});
            int {{position}}=0;bool {{closeable}}=false,{{suppress}}=false;
            try {
                for(;;) {
                    {{closeable}}=false;
                    if(!((double)(uint){{position}}<Iteration.Length({{iterator}})))break;
                    object {{item}}=Iteration.Value({{iterator}},{{position}});
                    {{closeable}}=true;
                    {{position}}=unchecked({{position}}+Iteration.Step({{iterator}},{{position}}));
                    {{ScopeCells(id)}}
                    {{patternReset}}
                    {{store}}
                    {{body}}
                }
            }
            catch(Exception iterationError{{id}}) when(iterationError{{id}} is not ControlCompletion) { {{suppress}}=true;throw; }
            finally { if({{closeable}})Js.CloseIterationAt({{iterator}},{{position}},{{suppress}}); }
            }
            {{done}}:;
            """;
    }
}
