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
            if (f.right != 0 || f.fourth != 0 || f.internal_continuation) Unsupported(fn);
            functions.Add(f.symbol,fn);
            foreach (int p in Chain(f.children)) {
                if (Node(p).third != 0 || Node(p).right != 0 || Node(p).children != 0) Unsupported(p);
                owners[Node(p).symbol] = fn; parameters.Add(Node(p).symbol);
            }
            Gather(f.left,fn);
        }
        foreach (int statement in Chain(c.statements)) Gather(statement,0);
        var output = new StringBuilder("using System;\npublic static class Program {\n");
        foreach (var (symbol,scope) in owners.Where(p => p.Value == 0))
            output.AppendLine($"static {Storage(symbol)} v{symbol} = {Initial(symbol)}; static bool i{symbol} = {(vars.Contains(symbol)?"true":"false")};");
        foreach (var (symbol,fn) in functions) {
            if (proofs.written_symbols.at(symbol) != 0) throw new CompilationException("C# backend does not yet support reassigned function declarations");
            if(Node(fn).constant)throw new CompilationException("C# backend does not yet support named function expression self values");
            output.AppendLine($"static readonly object fn{symbol} = {FunctionObject(fn)};");
            if(c.function_sources.TryGetValue(fn,out int source))output.AppendLine($"[FunctionSource({Literal(Text(source))})]");
            output.AppendLine($"static object adapter{symbol}(object[] a) => {BoxCode(DirectCall(fn, Chain(Node(fn).children).Select((p,index) => ConvertObject($"Js.FunctionArgument(a,{index})",Node(p).type)).ToArray()),Node(fn).type)};");
        }
        foreach (var (_,fn) in functions) output.AppendLine(EmitFunction(fn));
        owner = 0; temporaries.Clear();
        string body = string.Concat(Chain(c.statements).Select(Statement));
        output.AppendLine("public static void Body() {" + string.Join("\n",temporaries) + body + "}");
        output.AppendLine("public static int Main() => Js.Run(Body);");
        output.AppendLine(Helpers);
        return output.AppendLine("}").ToString();
    }
    string FunctionObject(int fn) {
        Node f=Node(fn);int length=Chain(f.children).TakeWhile(p=>Node(p).left==0).Count();
        string value=$"new JsFunction((FunctionBody)adapter{f.symbol},null,{Literal(Text(get_symbol(f.symbol,c).name))},{length})";
        return f.third!=0?$"Js.MarkFunctionPrototype({value})":value;
    }
    string EmitFunction(int fn)
    {
        Node f=Node(fn); owner=fn; temporaries.Clear();
        var declarations = new StringBuilder();
        foreach (int p in Chain(f.children)) declarations.AppendLine($"bool i{Node(p).symbol} = false;");
        foreach (var (symbol,scope) in owners.Where(p => p.Value == fn && !parameters.Contains(p.Key)))
            declarations.AppendLine($"{Storage(symbol)} v{symbol} = {Initial(symbol)}; bool i{symbol} = {(vars.Contains(symbol)?"true":"false")};");
        foreach (int p in Chain(f.children)) {
            Node parameter=Node(p);
            if(parameter.left!=0) {
                string absent=Kind(parameter.type) is TypeKind.Number or TypeKind.Boolean ? $"!v{parameter.symbol}.HasValue" : $"Js.IsUndefined(v{parameter.symbol})";
                declarations.AppendLine($"if ({absent}) v{parameter.symbol} = {As(parameter.left,parameter.type)};");
            }
            declarations.AppendLine($"i{parameter.symbol}=true;");
        }
        string body=Statement(f.left);
        return $"public static {TypeName(f.type)} {Function(f.symbol)}({string.Join(",",Chain(f.children).Select(p => TypeName(Node(p).type)+" v"+Node(p).symbol))}) {{\n" +
            string.Join("\n",temporaries)+"\n"+declarations+body+"\nreturn "+Missing(f.type)+";\n}";
    }
}
