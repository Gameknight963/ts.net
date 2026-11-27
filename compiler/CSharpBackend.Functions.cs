using System.Globalization;
using System.Text;
using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
    string Generate()
    {
        foreach (int fn in Chain(c.functions)) {
            Node f = Node(fn);
            functions.Add(f.symbol,fn);
            foreach (int p in Chain(f.children)) {
                if (Node(p).right!=0&&Node(Node(p).right).kind!=NodeKind.Destructure || Node(p).children != 0) Unsupported(p);
                owners[Node(p).symbol] = fn; parameters.Add(Node(p).symbol);
                parameterBindings.Add(Node(p).symbol);
                if(Node(p).right!=0) {
                    Gather(Node(p).right,fn);
                    // The frontend also marks parameter-pattern leaves as var.
                    // Only declarations in the body create a separate var cell.
                    foreach(int symbol in PatternBindings(Node(p).right)){parameterBindings.Add(symbol);vars.Remove(symbol);}
                }
            }
            Gather(f.left,fn);
        }
        foreach (int statement in Chain(c.statements)) Gather(statement,0);
        PrepareCaptures();
        var output = new StringBuilder("using System;\npublic static class Program {\n");
        output.AppendLine(CellSource);
        output.AppendLine(ClassFactories());
        foreach (var (symbol,scope) in owners.Where(p => p.Value == 0&&!Captured(p.Key)))
            output.AppendLine($"static {Storage(symbol)} v{symbol} = {Initial(symbol)}; static bool i{symbol} = {(vars.Contains(symbol)?"true":"false")};");
        foreach (var (symbol,fn) in functions) {
            if (proofs.written_symbols.at(symbol) != 0) throw new CompilationException("C# backend does not yet support reassigned function declarations");
            if(TypedMethod(fn)) {
                output.AppendLine(EmitMethodObject(fn));
                if(freeCells[fn].Count==0)output.AppendLine($"static readonly object fn{symbol} = {FunctionObject(fn)};");
                continue;
            }
            if(freeCells[fn].Count!=0){output.AppendLine(EmitClosureAdapter(fn));continue;}
            output.AppendLine($"static readonly object fn{symbol} = {FunctionObject(fn)};");
            if(c.function_sources.TryGetValue(fn,out int source))output.AppendLine($"[FunctionSource({Literal(Text(source))})]");
            output.AppendLine($"static object adapter{symbol}(object[] a) => {AdapterCall(fn,"a")};");
        }
        foreach (var (_,fn) in functions) output.AppendLine(EmitFunction(fn));
        owner = 0; temporaries.Clear();jumpTargets.Clear();
        string body = string.Concat(Chain(c.statements).Select(Statement));
        output.AppendLine("public static void Body() {" + LocalStorage(0) + string.Join("\n",temporaries) + body + "}");
        output.AppendLine("public static int Main() => Js.Run(Body);");
        output.AppendLine(Helpers);
        output.AppendLine(ClassHelpers);
        output.AppendLine(PropertyHelpers);
        output.AppendLine(ArgumentHelpers);
        output.AppendLine(OptionalHelpers);
        output.AppendLine(KnownClassHelpers());
        output.AppendLine(ShapeChecks());
        return output.AppendLine("}").ToString();
    }
    string FunctionObject(int fn) {
        if(TypedMethod(fn))return MethodObject(fn);
        return freeCells[fn].Count==0?FunctionInstance(fn,"adapter"+Node(fn).symbol):$"Create{Node(fn).symbol}({CellArguments(fn)})";
    }
    string FunctionInstance(int fn,string adapter) {
        Node f=Node(fn);int length=Chain(f.children).Where(p=>p!=f.fourth).TakeWhile(p=>Node(p).left==0&&Node(p).third==0).Count();
        string kind=f.fourth==0?"JsFunction":"JsReceiverFunction";
        string value=$"new {kind}((FunctionBody){adapter},null,{Literal(Text(get_symbol(f.symbol,c).name))},{length})";
        if(f.fourth!=0) {
            if(Node(f.fourth).constant)value=$"Js.EnableNewTarget({value})";
            if(Node(f.fourth).name!=0)value=$"Js.EnableArguments({value})";
        }
        if(f.right!=0) {
            string marker=Text(Node(f.right).name);
            value=$"Js.{(marker=="async generator"?"AsyncGeneratorFunction":marker=="generator"?"GeneratorFunction":"AsyncFunction")}({value})";
        }
        return f.third!=0?$"Js.MarkFunctionPrototype({value})":value;
    }
    string EmitFunction(int fn)
    {
        Node f=Node(fn); owner=fn; temporaries.Clear();returnCompletionUsed=false;jumpTargets.Clear();
        var declarations = new StringBuilder();
        foreach (int p in Chain(f.children)) {
            int symbol=Node(p).symbol;
            declarations.AppendLine(Captured(symbol)?$"{CellType(symbol)} cell{symbol}=null;":$"bool i{symbol}=false;");
        }
        declarations.Append(LocalStorage(fn));
        declarations.Append(ScopeCells(fn));
        foreach(int p in Chain(f.children))if(Captured(Node(p).symbol))declarations.AppendLine($"{Name(Node(p).symbol)}=v{Node(p).symbol};");
        foreach (int p in Chain(f.children)) {
            Node parameter=Node(p);
            if(parameter.left!=0) {
                string absent=Kind(parameter.type) is TypeKind.Number or TypeKind.Boolean ? $"!{Name(parameter.symbol)}.HasValue" : $"Js.IsUndefined({Name(parameter.symbol)})";
                declarations.AppendLine($"if ({absent}) {Name(parameter.symbol)} = {As(parameter.left,parameter.type)};");
            }
            declarations.AppendLine($"{Flag(parameter.symbol)}=true;");
            if(parameter.right!=0)declarations.Append(Destructure(parameter.right,BoxCode(Name(parameter.symbol),parameter.type)));
        }
        // Default/rest parameter closures retain the parameter environment.
        // A body var with the same name gets a separate, initially copied cell.
        if(Chain(f.children).Any(p=>Node(p).left!=0||Node(p).right!=0||Node(p).third!=0))
            foreach(int symbol in parameterBindings.Where(s=>owners[s]==fn&&Captured(s)&&vars.Contains(s)))
                declarations.AppendLine($"cell{symbol}=cell{symbol}.Copy();");
        string body=Statement(f.left);
        if(returnCompletionUsed)body=$"try {{ {body} }} catch(ReturnCompletion completion) {{ return {RestoreStorage("completion.Value",f.type)}; }}";
        string signature=string.Join(",",freeCells[fn].Select(s=>CellType(s)+" cell"+s).Concat(Chain(f.children).Select(p=>TypeName(Node(p).type)+" v"+Node(p).symbol)));
        return $"{(freeCells[fn].Count==0?"public":"private")} static {TypeName(f.type)} {Function(f.symbol)}({signature}) {{\n" +
            string.Join("\n",temporaries)+"\n"+declarations+body+"\nreturn "+Missing(f.type)+";\n}";
    }
}
