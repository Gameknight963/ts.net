using System.Text;
using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    LexicalCapturePlan captures;
    readonly Dictionary<int,SortedSet<int>> freeCells=[];
    bool Captured(int symbol)=>captures!=null&&captures.Scopes.ContainsKey(symbol);
    string Flag(int symbol)=>Captured(symbol)?$"cell{symbol}.Initialized":"i"+symbol;
    string CellType(int symbol)=>$"Cell<{TypeName(get_symbol(symbol,c).type)}>";
    string CellParameters(int fn)=>string.Join(",",freeCells[fn].Select(s=>CellType(s)+" cell"+s));
    string CellArguments(int fn)=>string.Join(",",freeCells[fn].Select(s=>"cell"+s));
    void PrepareCaptures()
    {
        proofs.node_parents=il_node_parents(c);
        captures=LexicalCapturePlan.Create(c,proofs);
        var moduleGlobals=captures.Declarations.Where(pair=>il_module_binding(pair.Value,c,proofs)).Select(pair=>pair.Key).ToHashSet();
        foreach(int symbol in moduleGlobals){owners[symbol]=0;captures.Scopes.Remove(symbol);}
        // Scope markers retain the source declaration kind after suspension.
        foreach(var pair in captures.Declarations) {
            Node declaration=Node(pair.Value);
            if(declaration.kind!=NodeKind.AsyncBindingScope)continue;
            if(declaration.name!=0&&Text(declaration.name)=="var")vars.Add(pair.Key);else vars.Remove(pair.Key);
        }
        foreach(var pair in captures.Scopes) {
            proofs.raw_slots.at_mut(pair.Key)=0;
            owners[pair.Key]=scalar_owner(pair.Value,proofs.node_parents,c);
        }
        var references=new Dictionary<int,HashSet<int>>();
        foreach(int fn in functions.Values){freeCells[fn]=[];references[fn]=[];}
        for(int id=1;id<=c.node_store.count();id++) {
            int fn=scalar_owner(id,proofs.node_parents,c);
            if(!freeCells.ContainsKey(fn))continue;
            Node n=Node(id);
            if(n.kind is NodeKind.Name or NodeKind.Variable or NodeKind.Binding&&Captured(n.symbol)&&owners[n.symbol]!=fn)freeCells[fn].Add(n.symbol);
            int target=n.kind==NodeKind.FunctionValue?get_symbol(n.symbol,c).function:
                n.kind==NodeKind.Name?functions.GetValueOrDefault(n.symbol):0;
            if(target!=0)references[fn].Add(target);
        }
        bool changed;
        do {
            changed=false;
            foreach(var pair in references)foreach(int target in pair.Value.Where(t=>t!=pair.Key))foreach(int symbol in freeCells[target])
                if(owners[symbol]!=pair.Key)changed|=freeCells[pair.Key].Add(symbol);
        }while(changed);
    }
    string ScopeCells(int scope,bool clone=false)
    {
        if(captures==null)return "";
        return string.Concat(captures.Scopes.Where(p=>p.Value==scope).OrderBy(p=>p.Key).Select(p=>
            clone?$"cell{p.Key}=cell{p.Key}.Copy();\n":$"cell{p.Key}=new {CellType(p.Key)}({Missing(get_symbol(p.Key,c).type)},{(vars.Contains(p.Key)&&!parameterBindings.Contains(p.Key)?"true":"false")});\n"));
    }
    string CloneExpressions(int scope)=>string.Join(",",captures.Scopes.Where(p=>p.Value==scope).OrderBy(p=>p.Key).Select(p=>$"cell{p.Key}=cell{p.Key}.Copy()"));
    string LocalStorage(int fn)=>string.Concat(owners.Where(p=>p.Value==fn&&!parameters.Contains(p.Key)).Select(p=>
        Captured(p.Key)?$"{CellType(p.Key)} cell{p.Key}=null;\n":fn==0?"":$"{Storage(p.Key)} v{p.Key}={Initial(p.Key)};bool i{p.Key}={(vars.Contains(p.Key)&&!parameterBindings.Contains(p.Key)?"true":"false")};\n"));
    string AdapterCall(int fn,string array)
    {
        var args=Chain(Node(fn).children).Select((p,index)=>ConvertObject(Node(p).third==0?$"Js.FunctionArgument({array},{index})":
            $"Js.FunctionRest({array},{index},{(il_number_array(Node(p).type,c)?"true":"false")})",Node(p).type)).ToArray();
        return BoxCode(DirectCall(fn,args),Node(fn).type);
    }
    string EmitClosureAdapter(int fn)
    {
        Node f=Node(fn);var code=new StringBuilder($"sealed class Closure{f.symbol} {{\n");
        foreach(int symbol in freeCells[fn])code.AppendLine($"readonly {CellType(symbol)} cell{symbol};");
        code.AppendLine($"public Closure{f.symbol}({CellParameters(fn)}) {{"+string.Concat(freeCells[fn].Select(s=>$"this.cell{s}=cell{s};"))+"}");
        if(c.function_sources.TryGetValue(fn,out int source))code.AppendLine($"[FunctionSource({Literal(Text(source))})]");
        code.AppendLine($"public object Invoke(object[] a)=>{AdapterCall(fn,"a")};\n}}");
        code.AppendLine($"static object Create{f.symbol}({CellParameters(fn)})=>{FunctionInstance(fn,$"new Closure{f.symbol}({CellArguments(fn)}).Invoke")};");
        return code.ToString();
    }
    const string CellSource="""
sealed class Cell<T>(T value,bool initialized) {
    public T Value=value;
    public bool Initialized=initialized;
    public Cell<T> Copy()=>new(Value,Initialized);
}
""";
}
