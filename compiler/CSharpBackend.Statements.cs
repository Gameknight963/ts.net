using System.Globalization;
using System.Text;
using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    readonly Stack<HashSet<int>> finalizerTargets=[];
    readonly HashSet<int> jumpTargets=[];
    bool returnCompletionUsed;
    string Statement(int id)
    {
        if(id==0)return "";
        Node n=Node(id);
        switch(n.kind) {
            case NodeKind.AsyncBindingScope:return "";
            case NodeKind.Debugger:return "Js.DebugStatement();\n";
            case NodeKind.Label: {
                string done="labelDone"+id;breaks.Push((id,done));
                string body=Statement(n.left);breaks.Pop();
                return BreakTarget(id,body,done)+done+":;\n";
            }
            case NodeKind.Destructure:return Destructure(id,Box(n.left));
            case NodeKind.ClassField:return ClassFieldStatement(id);
            case NodeKind.ClassStatic:return $"Js.InitializeClass({Box(n.left)},{Box(n.right)});\n";
            case NodeKind.SuperInitializer:return $"Js.SuperInitializer({Box(n.left)},{Box(n.right)});\n";
            case NodeKind.ForOf:
            case NodeKind.ForIn:return IterationStatement(id);
            case NodeKind.Block:return "{\n"+ScopeCells(id)+ResetLexicalBindings(id)+string.Concat(Chain(n.children).Select(Statement))+"}\n";
            case NodeKind.Variable: {
                if(vars.Contains(n.symbol)&&(n.left==0||Node(n.left).kind==NodeKind.Undefined&&Node(n.left).constant))return "";
                string value=n.left==0?ConvertObject("Js.GetUndefined()",n.type):As(n.left,n.type);
                if(Raw(n.symbol))value=Kind(n.type)==TypeKind.Number?$"Js.NumberValue({value})":$"Js.BooleanValue({value})";
                return $"{Name(n.symbol)}={value}; {Flag(n.symbol)}=true;\n";
            }
            case NodeKind.Expression:return $"Discard({Expression(n.left)});\n";
            case NodeKind.Return:
                if(finalizerTargets.Count!=0) {
                    returnCompletionUsed=true;
                    return $"throw new ReturnCompletion({(n.left==0?"Js.GetUndefined()":BoxCode(As(n.left,Node(owner).type),Node(owner).type))});\n";
                }
                return "return "+(n.left==0?ConvertObject("Js.GetUndefined()",Node(owner).type):As(n.left,Node(owner).type))+";\n";
            case NodeKind.If:return $"if({Condition(n.left)}) {{ {Statement(n.right)} }}"+(n.third==0?"":$" else {{ {Statement(n.third)} }}")+"\n";
            case NodeKind.While:
            case NodeKind.For:
            case NodeKind.Do: {
                string label="break"+id;breaks.Push((id,label));loops.Push(id);
                string body=LoopBody(id,Statement(n.kind==NodeKind.For?n.fourth:n.right));
                loops.Pop();breaks.Pop();
                string increment=string.Join(",",new[]{CloneExpressions(id),n.third==0?"":$"Discard({Expression(n.third)})"}.Where(s=>s.Length!=0));
                string loop=n.kind==NodeKind.While?$"while({Condition(n.left)}) {{ {body} }}":n.kind==NodeKind.Do?$"do {{ {body} }} while({Condition(n.left)});":ScopeCells(id)+Statement(n.left)+ScopeCells(id,clone:true)+$"for(;{(n.right==0?"true":Condition(n.right))};{increment}) {{ {body} }}";
                return loop+$"\n{label}:;\n";
            }
            case NodeKind.Break: {
                var target=breaks.FirstOrDefault(x=>n.left==0||x.Node==n.left);
                if(target.Label==null)Unsupported(id);
                return Jump(target.Node,false,target.Label);
            }
            case NodeKind.Continue: {
                int target=loops.FirstOrDefault(loop=>n.left==0||loop==n.left);
                if(target==0)Unsupported(id);
                return Jump(target,true,"continue"+target);
            }
            case NodeKind.Switch: return Switch(id);
            case NodeKind.Throw:return $"throw new JsThrownException({Box(n.left)});\n";
            case NodeKind.Try: {
                string body=Statement(n.left), handler="";
                if(n.right!=0) {
                    string previous=caught; caught="exception"+id;
                    handler=$"catch(Exception {caught}) when({caught} is not ControlCompletion) {{ {Statement(n.right)} }}"; caught=previous;
                }
                string finalizer="";
                if(n.third!=0) {
                    finalizerTargets.Push(breaks.Select(target=>target.Node).ToHashSet());
                    finalizer=$" finally {{ {Statement(n.third)} }}";
                    finalizerTargets.Pop();
                }
                return $"try {{ {body} }} {handler}"+finalizer+"\n";
            }
            default: Unsupported(id);return "";
        }
    }
    string Jump(int target,bool next,string label)
    {
        if(!finalizerTargets.Any(targets=>targets.Contains(target)))return "goto "+label+";\n";
        jumpTargets.Add(target);
        return $"throw new JumpCompletion({target},{(next?"true":"false")});\n";
    }
    string LoopBody(int id,string body)
    {
        if(jumpTargets.Contains(id))body=$"try {{ {body} }} catch(JumpCompletion jump{id}) when(jump{id}.Target=={id}) {{ if(!jump{id}.IsContinue)goto break{id}; }}\n";
        return body+$"continue{id}:;\n";
    }
    string BreakTarget(int id,string body,string done)=>jumpTargets.Contains(id)?
        $"try {{ {body} }} catch(JumpCompletion jump{id}) when(jump{id}.Target=={id}&&!jump{id}.IsContinue) {{ goto {done}; }}\n":body;
    string ResetLexicalBindings(int root) {
        var seen=new HashSet<int>();var symbols=new HashSet<int>();
        void Visit(int id) {
            if(id==0||!seen.Add(id))return;Node n=Node(id);
            if(n.kind is NodeKind.FunctionValue or NodeKind.Break or NodeKind.Continue)return;
            if(n.kind is NodeKind.Variable or NodeKind.Binding && n.symbol!=0&&!Captured(n.symbol)&&!vars.Contains(n.symbol)&&owners.GetValueOrDefault(n.symbol,-1)==owner)symbols.Add(n.symbol);
            Visit(n.left);Visit(n.right);Visit(n.third);Visit(n.fourth);
            foreach(int child in Chain(n.children))Visit(child);
        }
        Visit(root);return string.Concat(symbols.Order().Select(s=>$"i{s}=false;\n"));
    }
    string Switch(int id) {
        Node n=Node(id);var cases=Chain(n.children).ToArray();string done="switchDone"+id;
        bool constant=cases.All(clause=>Node(clause).left==0||Node(Node(clause).left).kind is NodeKind.String or NodeKind.Boolean or NodeKind.Null||
            Node(Node(clause).left).kind==NodeKind.Number&&!double.IsNaN(number(get_token(Node(Node(clause).left).token,c).text,c)));
        bool scalar=constant&&(Kind(Node(n.left).type) is TypeKind.Number or TypeKind.Boolean)&&
            cases.All(clause=>Node(clause).left==0||Kind(Node(Node(clause).left).type)==Kind(Node(n.left).type));
        string input=constant?null:Temp();
        var code=new StringBuilder(ScopeCells(id)+ResetLexicalBindings(id)+(constant?$"switch({(scalar?Expression(n.left):Box(n.left))}) {{\n":$"{input}={Box(n.left)};\n"));
        var emitted=new HashSet<string>();int defaultCase=0;
        var stringPlan=StringSwitchPlan.TryCreate(id,c);
        if(stringPlan!=null)foreach(var item in stringPlan.Cases)code.AppendLine($"case {Literal(item.Value)}: goto case{item.Clause};");
        foreach(int clause in cases) {
            int value=Node(clause).left;if(value==0){defaultCase=clause;continue;}
            if(stringPlan!=null)continue;
            if(!constant){code.AppendLine($"if(Js.Equal({input},{Box(value)})) goto case{clause};");continue;}
            string literal=Node(value).kind switch {NodeKind.String=>Literal(Op(Node(value))),NodeKind.Number=>Number(value),NodeKind.Boolean=>Op(Node(value)),NodeKind.Null=>"null",_=>FailExpression(value)};
            if(emitted.Add(literal))code.AppendLine($"case {literal}: goto case{clause};");
        }
        code.AppendLine((constant?"default: ":"")+$"goto {(defaultCase==0?done:"case"+defaultCase)};"+(constant?" }":""));
        breaks.Push((id,done));
        for(int i=0;i<cases.Length;i++)code.AppendLine($"case{cases[i]}: {{ {string.Concat(Chain(Node(cases[i]).children).Select(Statement))} goto {(i+1<cases.Length?"case"+cases[i+1]:done)}; }}");
        breaks.Pop();return BreakTarget(id,code.ToString(),done)+done+":;\n";
    }
}
