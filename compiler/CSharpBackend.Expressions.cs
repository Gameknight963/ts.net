using System.Globalization;
using System.Text;
using static Tsnet.Compiler.CompilerFunctions;
namespace Tsnet.Compiler;
internal sealed partial class CSharpBackend
{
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
            case NodeKind.Object: return ObjectExpression(id);
            case NodeKind.Number:
                if(Kind(n.type)!=TypeKind.Number)return FailExpression(id);
                return "((double?)("+Number(id)+"))";
            case NodeKind.String: return Literal(Op(n));
            case NodeKind.Boolean: return "((bool?)"+Op(n)+")";
            case NodeKind.Null: return "((object)null)";
            case NodeKind.Undefined: {
                string missing=Kind(n.type)==TypeKind.Number?"((double?)null)":Kind(n.type)==TypeKind.Boolean?"((bool?)null)":"Js.GetUndefined()";
                return n.left==0?missing:$"Sequence({Box(n.left)},{missing})";
            }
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
}
