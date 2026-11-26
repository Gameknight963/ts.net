using System.Globalization;
using System.Text;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

// An experimental source backend over the same checked frontend nodes. There
// is no TypeScript parser here, and unsupported input is rejected explicitly.
internal sealed class CSharpBackend
{
    readonly Compiler c;
    readonly IlBackend proofs;
    readonly Dictionary<int, int> owners = [];
    readonly Dictionary<int, int> functions = [];
    readonly HashSet<int> parameters = [];
    readonly HashSet<int> vars = [];
    readonly HashSet<(int Node,int Scope,bool Repeated)> gathered = [];
    readonly HashSet<int> repeatedBindings = [];
    readonly List<string> temporaries = [];
    readonly Stack<(int Node,string Label)> breaks = [];
    readonly Stack<int> loops = [];
    int owner;
    string caught;
    CSharpBackend(Compiler compiler) {c = compiler; proofs = IlBackend.create(c); il_prove_locals(c, proofs);}
    internal static void Emit(string path, Compiler compiler)
    {
        var backend = new CSharpBackend(compiler);
        string source = backend.Generate(); // Validate completely before output.
        CSharpCompilation.Emit(path, source);
    }
    Node Node(int id) => get_node(id, c);
    TypeKind Kind(int type) => type == 0 ? TypeKind.Any : get_type(type, c).kind;
    string Text(int id)
    {
        byte[] bytes = new byte[text_size(id, c)];
        for (int i = 0; i < bytes.Length; i++) bytes[i] = text_byte(id, i, c);
        // Preserve the frontend's WTF-8 surrogate triples as UTF-16 code units.
        var result = new StringBuilder(); int start = 0;
        for (int i = 0; i + 2 < bytes.Length; i++) {
            if (bytes[i] != 0xed || bytes[i+1] < 0xa0 || bytes[i+1] > 0xbf || (bytes[i+2] & 0xc0) != 0x80) continue;
            result.Append(Encoding.UTF8.GetString(bytes, start, i-start));
            result.Append((char)(((bytes[i]&15)<<12)|((bytes[i+1]&63)<<6)|(bytes[i+2]&63)));
            i += 2; start = i+1;
        }
        return result.Append(Encoding.UTF8.GetString(bytes, start, bytes.Length-start)).ToString();
    }
    string Op(Node n) => Text(get_token(n.token, c).text);
    string Literal(string text) => "\""+string.Concat(text.Select(ch => ch is >= ' ' and <= '~' && ch is not ('"' or '\\') ? ch.ToString() : "\\u"+((int)ch).ToString("x4",CultureInfo.InvariantCulture)))+"\"";
    string TypeName(int type) => Kind(type) switch {TypeKind.Number => "double?", TypeKind.Boolean => "bool?", _ => "object"};
    bool Raw(int symbol) => owners.GetValueOrDefault(symbol, -1) != 0 && !parameters.Contains(symbol) && !vars.Contains(symbol) &&
        proofs.raw_slots.at(symbol) is -6 or -3 or -2;
    string Storage(int symbol) => Raw(symbol) ? Kind(get_symbol(symbol,c).type) == TypeKind.Boolean ? "bool" : "double" : TypeName(get_symbol(symbol,c).type);
    string Name(int symbol)
    {
        if (!owners.TryGetValue(symbol, out int scope) || scope != 0 && scope != owner || owner != 0 && repeatedBindings.Contains(symbol))
            throw new CompilationException("C# backend does not yet support captured bindings");
        return "v" + symbol;
    }
    string Function(int symbol)
    {
        string name = Text(get_symbol(symbol,c).name);
        return new string(name.Select(ch => char.IsAsciiLetterOrDigit(ch) || ch == '_' ? ch : '_').ToArray()) + "_f" + symbol;
    }
    string Temp() {string name = "t" + temporaries.Count; temporaries.Add("object " + name + " = null;"); return name;}
    void Unsupported(int id)
    {
        Node n = Node(id); var token = get_token(n.token,c);
        throw new CompilationException($"C# backend does not yet support {n.kind} at {token.line}:{token.column}");
    }
    IEnumerable<int> Chain(int first) {for (int id=first; id!=0; id=Node(id).next) yield return id;}
    void Gather(int id, int scope, bool repeated = false)
    {
        if (id == 0 || !gathered.Add((id,scope,repeated))) return;
        Node n = Node(id);
        if (n.kind is NodeKind.FunctionValue or NodeKind.Break or NodeKind.Continue) return;
        repeated |= n.kind is NodeKind.For or NodeKind.While or NodeKind.Do;
        if (n.kind == NodeKind.Variable) {
            owners[n.symbol] = scope;if(n.fourth!=0)vars.Add(n.symbol);
            // These bindings need a fresh captured cell on each iteration.
            // A shared static field is only valid when they are not captured.
            if(scope==0 && repeated && n.fourth==0)repeatedBindings.Add(n.symbol);
        }
        Gather(n.left,scope,repeated); Gather(n.right,scope,repeated); Gather(n.third,scope,repeated); Gather(n.fourth,scope,repeated);
        foreach (int child in Chain(n.children)) Gather(child,scope,repeated);
    }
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
    string Initial(int symbol) => Raw(symbol) ? "default" : Missing(get_symbol(symbol,c).type);
    string Missing(int type) => Kind(type) is TypeKind.Number or TypeKind.Boolean ? "default" : "Js.GetUndefined()";
    string DirectCall(int fn, string[] args) => Function(Node(fn).symbol)+"("+string.Join(",",args)+")";
    string BoxCode(string code, int type) => Kind(type) switch {TypeKind.Number => $"Js.BoxNumber({code})", TypeKind.Boolean => $"Js.BoxBoolean({code})", _ => code};
    string Box(int id) => BoxCode(Expression(id),Node(id).type);
    string ConvertObject(string code,int type) => Kind(type) switch {
        TypeKind.Number => $"Js.Cast<double?>({code},\"checked conversion failed\")",
        TypeKind.Boolean => $"Js.CastBoolean({code},\"checked conversion failed\")",
        TypeKind.String => $"Js.Check<string>({code},\"checked conversion failed\")", _ => code};
    string As(int id,int type) => Node(id).kind==NodeKind.Array&&Kind(type)==TypeKind.Array ? ArrayExpression(id,type) :
        Kind(type)==Kind(Node(id).type) ? Expression(id) : ConvertObject(Box(id),type);
    string ArrayExpression(int id,int target) {
        Node n=Node(id);
        if(Chain(n.children).Any(x=>Node(x).kind==NodeKind.Spread))return FailExpression(id);
        int element=get_type(target,c).element;
        return $"ArrayLiteral(new object[] {{{string.Join(",",Chain(n.children).Select(x=>BoxCode(As(x,element),element)))}}}, new bool[] {{{string.Join(",",Chain(n.children).Select(x=>Node(x).kind==NodeKind.Undefined&&Node(x).constant?"true":"false"))}}}, {(Kind(element)==TypeKind.Number?"true":"false")})";
    }
    string Number(int id) {
        Node n=Node(id);
        if(n.kind==NodeKind.Number) {if(Kind(n.type)!=TypeKind.Number)return FailExpression(id);double value=number(get_token(n.token,c).text,c);return double.IsNaN(value)?"double.NaN":double.IsPositiveInfinity(value)?"double.PositiveInfinity":double.IsNegativeInfinity(value)?"double.NegativeInfinity":value.ToString("R",CultureInfo.InvariantCulture)+"d";}
        if(n.kind==NodeKind.Name && n.symbol!=0 && Raw(n.symbol) && Kind(n.type)==TypeKind.Number) return $"Read(i{n.symbol},{Name(n.symbol)})";
        return Kind(n.type)==TypeKind.Number?$"Js.NumberValue({Expression(id)})":$"Js.Number({Box(id)})";
    }
    string AsNumber(int id) => Kind(Node(id).type)==TypeKind.Number ? Expression(id) : ConvertObject(Box(id),FindType(TypeKind.Number));
    int FindType(TypeKind kind) {for(int i=1;i<=c.type_store.count();i++)if(Kind(i)==kind)return i;throw new CompilationException("Missing primitive type");}
    string Condition(int id) => Kind(Node(id).type) switch {
        TypeKind.Boolean => $"Js.BooleanValue({Expression(id)})",
        TypeKind.Number => $"Js.NumberTruthy({Expression(id)})", _ => $"Js.Truthy({Box(id)})"};
    string Expression(int id)
    {
        Node n=Node(id);
        switch(n.kind) {
            case NodeKind.Number:
                if(Kind(n.type)!=TypeKind.Number)return FailExpression(id);
                return "((double?)("+Number(id)+"))";
            case NodeKind.String: return Literal(Op(n));
            case NodeKind.Boolean: return "((bool?)"+Op(n)+")";
            case NodeKind.Null: return "((object)null)";
            case NodeKind.Undefined: return Kind(n.type)==TypeKind.Number?"((double?)null)":Kind(n.type)==TypeKind.Boolean?"((bool?)null)":"Js.GetUndefined()";
            case NodeKind.Name:
                if(n.symbol==0) return $"Js.BuiltinNamespace({Literal(Text(n.name))})";
                if(functions.ContainsKey(n.symbol))return "fn"+n.symbol;
                string name=Name(n.symbol);
                name=$"Read(i{n.symbol},{name})";
                if(Raw(n.symbol))name="(("+TypeName(n.type)+")"+name+")";
                return Kind(n.type)==Kind(get_symbol(n.symbol,c).type)?name:ConvertObject(BoxCode(name,get_symbol(n.symbol,c).type),n.type);
            case NodeKind.BuiltinNamespace: return $"Js.BuiltinNamespace({Literal(Op(n))})";
            case NodeKind.ObjectKeysFunction: return "Js.Get(Js.BuiltinNamespace(\"Object\"),\"keys\")";
            case NodeKind.ObjectValuesFunction: return "Js.Get(Js.BuiltinNamespace(\"Object\"),\"values\")";
            case NodeKind.ObjectEntriesFunction: return "Js.Get(Js.BuiltinNamespace(\"Object\"),\"entries\")";
            case NodeKind.TypeOf: return $"Js.TypeOf({Box(n.left)})";
            case NodeKind.BuiltinError: return $"Js.GetErrorConstructor({Literal(Op(n))})";
            case NodeKind.Construct:
                if(Node(n.left).kind is not (NodeKind.BuiltinError or NodeKind.BuiltinNamespace))return FailExpression(id);
                return ConvertObject($"Js.Construct({Box(n.left)},new object[] {{{string.Join(",",Chain(n.children).Select(Box))}}})",n.type);
            case NodeKind.CatchValue:
                if(caught==null)return FailExpression(id);
                return $"Js.CaughtValue({caught})";
            case NodeKind.Assert:
                if(Kind(n.type)==TypeKind.Shape)return FailExpression(id);
                return As(n.left,n.type);
            case NodeKind.Binary: return Binary(id);
            case NodeKind.Unary:
                if(Op(n)=="-" && Kind(Node(n.left).type)!=TypeKind.Number)return ConvertObject($"Js.NumericNegate({Box(n.left)})",n.type);
                if(Op(n)=="~" && Kind(Node(n.left).type)!=TypeKind.Number)return ConvertObject($"Js.NumericBitNot({Box(n.left)})",n.type);
                return Op(n) switch {"-"=>$"((double?)(-{Number(n.left)}))", "+"=>$"((double?){Number(n.left)})", "!"=>$"((bool?)(!{Condition(n.left)}))", "~"=>$"((double?)(~Js.ToInt32({Number(n.left)})))", _=>FailExpression(id)};
            case NodeKind.Conditional: return $"({Condition(n.left)} ? {As(n.right,n.type)} : {As(n.third,n.type)})";
            case NodeKind.Nullish: {
                string temp=Temp(); return $"(Js.IsNullish({temp}={Box(n.left)}) ? {As(n.right,n.type)} : {ConvertObject(temp,n.type)})";
            }
            case NodeKind.Sequence: return $"Sequence({Box(n.left)},{Expression(n.right)})";
            case NodeKind.Array: return ArrayExpression(id,n.type);
            case NodeKind.Index: return ConvertObject($"Js.IndexGet({Box(n.left)},{Box(n.right)})",n.type);
            case NodeKind.Property:
                if(Text(n.name)=="length" && Kind(Node(n.left).type)==TypeKind.Array) return $"((double?)Js.ArrayLength({Box(n.left)}))";
                if(Text(n.name)=="length" && Kind(Node(n.left).type)==TypeKind.String) return $"((double?)Js.StringLength({Expression(n.left)}))";
                return ConvertObject($"Js.Get({Box(n.left)},{Literal(Text(n.name))})",n.type);
            case NodeKind.Call: return Call(id);
            case NodeKind.Assign: return Assign(id);
            case NodeKind.Update: {
                Node target=Node(n.left);
                if(target.kind!=NodeKind.Name||Kind(target.type)!=TypeKind.Number) return FailExpression(id);
                string v=Name(target.symbol), amount=Op(n)=="++"?"1":"-1";
                if(Raw(target.symbol))return $"((double?)Update(ref {v},ref i{target.symbol},{amount},{(n.constant?"true":"false")}))";
                return $"UpdateNullable(ref {v},ref i{target.symbol},{amount},{(n.constant?"true":"false")})";
            }
            case NodeKind.FunctionValue: {
                int fn=get_symbol(n.symbol,c).function;
                return FunctionObject(fn);
            }
            default:
                if(n.kind>=NodeKind.NumberIsNaN&&n.kind<=NodeKind.NumberIsSafeInteger) {
                    int value=n.children!=0?n.children:n.left;
                    return $"((bool?)Js.NumberPredicate({(value==0?"Js.GetUndefined()":Box(value))},{(int)n.kind-(int)NodeKind.NumberIsNaN}))";
                }
                return FailExpression(id);
        }
    }
    string FailExpression(int id) {Unsupported(id); return "";}
    string Binary(int id)
    {
        Node n=Node(id); string op=Op(n);
        if(op is "&&" or "||") {
            string temp=Temp(); return $"(Js.Truthy({temp}={Box(n.left)}) ? "+(op=="&&"?As(n.right,n.type):ConvertObject(temp,n.type))+" : "+(op=="&&"?ConvertObject(temp,n.type):As(n.right,n.type))+")";
        }
        if(op is "===" or "!==" or "==" or "!=") {
            if(Kind(Node(n.left).type)==Kind(Node(n.right).type)&&Kind(Node(n.left).type) is TypeKind.Number or TypeKind.Boolean) {
                string equal=Kind(Node(n.left).type)==TypeKind.Number?"Js.EqualNumbers":"Js.EqualBooleans";
                return $"((bool?)({(op.StartsWith('!')?"!":"")}{equal}({Expression(n.left)},{Expression(n.right)})))";
            }
            string call=op.Length==3?"Js.Equal":"Js.LooseEqual";
            return $"((bool?)({(op.StartsWith('!')?"!":"")}{call}({Box(n.left)},{Box(n.right)})))";
        }
        if(op is "<" or ">" or "<=" or ">=") {
            if(Kind(Node(n.left).type)==TypeKind.Number && Kind(Node(n.right).type)==TypeKind.Number)
                return $"((bool?)({Number(n.left)} {op} {Number(n.right)}))";
            int mode=op switch {"<"=>0,">"=>1,"<="=>2,_=>3};
            return $"((bool?)Js.Relational({Box(n.left)},{Box(n.right)},{mode}))";
        }
        if(op=="+" && (Kind(Node(n.left).type)!=TypeKind.Number || Kind(Node(n.right).type)!=TypeKind.Number))
            return ConvertObject($"Js.Add({Box(n.left)},{Box(n.right)})",n.type);
        if(Kind(Node(n.left).type)!=TypeKind.Number && Kind(Node(n.right).type)!=TypeKind.Number && op is "-" or "*" or "/" or "%" or "**" or "&" or "|" or "^" or "<<" or ">>" or ">>>")
            return ConvertObject($"Js.NumericBinary({Box(n.left)},{Box(n.right)},{Literal(op)})",n.type);
        if(op=="**") return $"((double?)Js.Power({Number(n.left)},{Number(n.right)}))";
        if(op is "+" or "-" or "*" or "/" or "%") return $"((double?)({Number(n.left)} {op} {Number(n.right)}))";
        if(op==">>>")return $"((double?)((uint)Js.ToInt32({Number(n.left)}) >> Js.ToInt32({Number(n.right)})))";
        if(op is "&" or "|" or "^" or "<<" or ">>")return $"((double?)(Js.ToInt32({Number(n.left)}) {op} Js.ToInt32({Number(n.right)})))";
        return FailExpression(id);
    }
    string Assign(int id)
    {
        Node n=Node(id), target=Node(n.left); string op=Op(n);
        if(op!="=") {
            if(target.kind!=NodeKind.Name || op is not ("+=" or "-=" or "*=" or "/=" or "%="))return FailExpression(id);
            string value=op=="+=" && (Kind(target.type)!=TypeKind.Number || Kind(Node(n.right).type)!=TypeKind.Number)
                ? ConvertObject($"Js.Add({Box(n.left)},{Box(n.right)})",target.type)
                : Kind(target.type)!=TypeKind.Number && Kind(Node(n.right).type)!=TypeKind.Number
                ? ConvertObject($"Js.NumericBinary({Box(n.left)},{Box(n.right)},{Literal(op)})",target.type)
                : $"((double?)({Number(n.left)} {op[..^1]} {Number(n.right)}))";
            return Store(target.symbol,value);
        }
        if(target.kind==NodeKind.Name) return Store(target.symbol,As(n.right,target.type));
        if(target.kind==NodeKind.Index) return ConvertObject($"SetIndex({Box(target.left)},{Box(target.right)},{Box(n.right)})",n.type);
        if(target.kind==NodeKind.Property) return ConvertObject($"Js.Set({Box(target.left)},{Literal(Text(target.name))},{Box(n.right)})",n.type);
        return FailExpression(id);
    }
    string Store(int symbol,string value) {
        if(Raw(symbol) && Kind(get_symbol(symbol,c).type)==TypeKind.Number)value=$"Js.NumberValue({value})";
        if(Raw(symbol) && Kind(get_symbol(symbol,c).type)==TypeKind.Boolean)value=$"Js.BooleanValue({value})";
        string store=$"Set(ref {Name(symbol)},ref i{symbol},{value})";
        return Raw(symbol)?$"(({TypeName(get_symbol(symbol,c).type)}){store})":store;
    }
    string Call(int id)
    {
        Node n=Node(id), callee=Node(n.left); var args=Chain(n.children).ToArray();
        if(callee.kind==NodeKind.Name && functions.TryGetValue(callee.symbol,out int fn)) {
            var pars=Chain(Node(fn).children).ToArray();
            if(args.Length<=pars.Length)return DirectCall(fn,pars.Select((p,i)=>i<args.Length?As(args[i],Node(p).type):ConvertObject("Js.GetUndefined()",Node(p).type)).ToArray());
        }
        if(callee.kind==NodeKind.Property) {
            string receiver=Temp(), method=Text(callee.name);
            string first=receiver+"="+Box(callee.left), lookup=$"Js.Get({receiver},{Literal(method)})";
            if(method=="push" && args.Length==1 && Kind(Node(callee.left).type)==TypeKind.Array && Kind(get_type(Node(callee.left).type,c).element)==TypeKind.Number)
                return $"((double?)PushNumber({first},{lookup},{AsNumber(args[0])}))";
            if(args.Length==1) {
                if(Kind(Node(args[0]).type)==TypeKind.Number) {
                    if(Kind(n.type)==TypeKind.Number)return $"NumericMemberCall({first},{lookup},{Expression(args[0])})";
                    return ConvertObject($"NumberArgumentMemberCall({first},{lookup},{Expression(args[0])})",n.type);
                }
                return ConvertObject($"ArgumentMemberCall({first},{lookup},{Box(args[0])})",n.type);
            }
            // Assignment to the receiver is the first argument evaluated.
            return ConvertObject($"MemberCall({first},{lookup},new object[] {{{string.Join(",",args.Select(Box))}}})",n.type);
        }
        return ConvertObject($"Js.CallFunction({Box(n.left)},new object[] {{{string.Join(",",args.Select(Box))}}})",n.type);
    }
    string Statement(int id)
    {
        if(id==0)return "";
        Node n=Node(id);
        switch(n.kind) {
            case NodeKind.Block:return "{\n"+ResetLexicalBindings(id)+string.Concat(Chain(n.children).Select(Statement))+"}\n";
            case NodeKind.Variable: {
                if(vars.Contains(n.symbol)&&(n.left==0||Node(n.left).kind==NodeKind.Undefined&&Node(n.left).constant))return "";
                string value=n.left==0?ConvertObject("Js.GetUndefined()",n.type):As(n.left,n.type);
                if(Raw(n.symbol))value=Kind(n.type)==TypeKind.Number?$"Js.NumberValue({value})":$"Js.BooleanValue({value})";
                return $"{Name(n.symbol)}={value}; i{n.symbol}=true;\n";
            }
            case NodeKind.Expression:return $"Discard({Expression(n.left)});\n";
            case NodeKind.Return:return "return "+(n.left==0?ConvertObject("Js.GetUndefined()",Node(owner).type):As(n.left,Node(owner).type))+";\n";
            case NodeKind.If:return $"if({Condition(n.left)}) {{ {Statement(n.right)} }}"+(n.third==0?"":$" else {{ {Statement(n.third)} }}")+"\n";
            case NodeKind.While:
            case NodeKind.For:
            case NodeKind.Do: {
                string label="break"+id;breaks.Push((id,label));loops.Push(id);
                string body=Statement(n.kind==NodeKind.For?n.fourth:n.right);
                loops.Pop();breaks.Pop();
                string loop=n.kind==NodeKind.While?$"while({Condition(n.left)}) {{ {body} }}":n.kind==NodeKind.Do?$"do {{ {body} }} while({Condition(n.left)});":Statement(n.left)+$"for(;{(n.right==0?"true":Condition(n.right))};{(n.third==0?"":$"Discard({Expression(n.third)})")}) {{ {body} }}";
                return loop+$"\n{label}:;\n";
            }
            case NodeKind.Break: {
                var target=breaks.FirstOrDefault(x=>n.left==0||x.Node==n.left);
                if(target.Label==null)Unsupported(id);return "goto "+target.Label+";\n";
            }
            case NodeKind.Continue:
                if(loops.Count==0||n.left!=0&&loops.Peek()!=n.left)Unsupported(id);return "continue;\n";
            case NodeKind.Switch: return Switch(id);
            case NodeKind.Throw:return $"throw new JsThrownException({Box(n.left)});\n";
            case NodeKind.Try: {
                string body=Statement(n.left), handler="";
                if(n.right!=0) {
                    string previous=caught; caught="exception"+id;
                    handler=$"catch(Exception {caught}) {{ {Statement(n.right)} }}"; caught=previous;
                }
                return $"try {{ {body} }} {handler}"+(n.third==0?"":$" finally {{ {Statement(n.third)} }}")+"\n";
            }
            default: Unsupported(id);return "";
        }
    }
    string ResetLexicalBindings(int root) {
        var seen=new HashSet<int>();var symbols=new HashSet<int>();
        void Visit(int id) {
            if(id==0||!seen.Add(id))return;Node n=Node(id);
            if(n.kind is NodeKind.FunctionValue or NodeKind.Break or NodeKind.Continue)return;
            if(n.kind==NodeKind.Variable&&!vars.Contains(n.symbol)&&owners.GetValueOrDefault(n.symbol,-1)==owner)symbols.Add(n.symbol);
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
        var code=new StringBuilder(ResetLexicalBindings(id)+(constant?$"switch({(scalar?Expression(n.left):Box(n.left))}) {{\n":$"{input}={Box(n.left)};\n"));
        var emitted=new HashSet<string>();int defaultCase=0;
        foreach(int clause in cases) {
            int value=Node(clause).left;if(value==0){defaultCase=clause;continue;}
            if(!constant){code.AppendLine($"if(Js.Equal({input},{Box(value)})) goto case{clause};");continue;}
            string literal=Node(value).kind switch {NodeKind.String=>Literal(Op(Node(value))),NodeKind.Number=>Number(value),NodeKind.Boolean=>Op(Node(value)),NodeKind.Null=>"null",_=>FailExpression(value)};
            if(emitted.Add(literal))code.AppendLine($"case {literal}: goto case{clause};");
        }
        code.AppendLine((constant?"default: ":"")+$"goto {(defaultCase==0?done:"case"+defaultCase)};"+(constant?" }":""));
        breaks.Push((id,done));
        for(int i=0;i<cases.Length;i++)code.AppendLine($"case{cases[i]}: {{ {string.Concat(Chain(Node(cases[i]).children).Select(Statement))} goto {(i+1<cases.Length?"case"+cases[i+1]:done)}; }}");
        breaks.Pop();return code.AppendLine(done+":;").ToString();
    }
    const string Helpers = """
static T Read<T>(bool initialized,T value) {Js.CheckInitialized(initialized);return value;}
static T Set<T>(ref T storage,ref bool initialized,T value) {Js.CheckInitialized(initialized);storage=value;return value;}
static T Sequence<T>(object ignored,T value)=>value;
static void Discard<T>(T value) {}
static double Update(ref double value,ref bool initialized,double step,bool prefix) {Js.CheckInitialized(initialized);double old=value;value+=step;return prefix?value:old;}
static double? UpdateNullable(ref double? value,ref bool initialized,double step,bool prefix) {Js.CheckInitialized(initialized);double old=Js.NumberValue(value);value=old+step;return prefix?value:old;}
static object ArrayLiteral(object[] values,bool[] holes,bool numeric) {JsArray a=numeric?new NumberArray(0):new JsArray(0);for(int i=0;i<values.Length;i++){if(holes[i])Js.ArrayHole(a);else if(numeric)((NumberArray)a).AppendLiteralNumber(Js.Cast<double?>(values[i],"checked conversion failed"));else Js.ArrayAppend(a,values[i]);}return a;}
static object MemberCall(object receiver,object method,object[] args)=>Js.CallMethod(method,receiver,args);
static object ArgumentMemberCall(object receiver,object method,object value)=>Js.CallMethodArgument(method,receiver,value);
static object NumberArgumentMemberCall(object receiver,object method,double? value)=>Js.CallMethodNumberArgument(method,receiver,value);
static double? NumericMemberCall(object receiver,object method,double? value)=>Js.CallMethodNumber1(method,receiver,value);
static object SetIndex(object receiver,object key,object value) {Js.IndexSet(receiver,key,value);return value;}
static double PushNumber(object receiver,object method,double? value)=>Js.IsArrayBuiltin(receiver,method,"push")?Js.ArrayPushNumber(receiver,value):Js.NumberValue(Js.Cast<double?>(Js.CallMethodNumberArgument(method,receiver,value),"checked conversion failed"));
""";
}
