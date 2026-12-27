using Tsnet.Mlir;

namespace Tsnet.Compiler;

using static CompilerFunctions;

internal sealed partial class MlirFrontend
{
    // Parse the magnitude before applying the sign so Int64.MinValue fits.
    bool TryWideLiteralBits(int id, string type, out long bits)
    {
        bits = 0;
        if (type is not ("i64" or "ui64")) return false;
        Node node = get_node(id, Source);
        bool negative = node.kind == NodeKind.Unary && Op(node) == "-";
        int text = il_bigint_literal_text(negative ? node.left : id, Source);
        if (text == 0) return false;
        string digits = Text(text);
        uint radix = digits.Length >= 2 && digits[0] == '0' ? digits[1] switch
        {
            'x' or 'X' => 16u, 'o' or 'O' => 8u, 'b' or 'B' => 2u, _ => 10u
        } : 10u;
        ulong limit = type == "ui64" ? negative ? 0UL : ulong.MaxValue :
            negative ? 1UL << 63 : long.MaxValue;
        ulong magnitude = 0;
        for (int i = radix == 10 ? 0 : 2; i < digits.Length; i++)
        {
            char c = digits[i];
            uint digit = (uint)(c <= '9' ? c - '0' : char.ToLowerInvariant(c) - 'a' + 10);
            if (digit >= radix || digit > limit || magnitude > (limit - digit) / radix)
                throw Error(node, "Integer literal is outside the CLR 64-bit range");
            magnitude = magnitude * radix + digit;
        }
        bits = unchecked(negative ? -(long)magnitude : (long)magnitude);
        return true;
    }

    sealed partial class Body
    {
        static bool Wide(string type) => type is "i64" or "ui64" or MlirClrType.NativeInt or MlirClrType.NativeUInt;
        static bool UnsignedWide(string type) => type is "ui64" or MlirClrType.NativeUInt;

        string WideType(int id)
        {
            Node node = N(id);
            string type = node.kind switch
            {
                NodeKind.Name => C.DotnetTypes.GetValueOrDefault(node.symbol),
                NodeKind.Assert => C.WideAssertions.GetValueOrDefault(id),
                NodeKind.Index when C.DotnetTypes.GetValueOrDefault(N(node.left).symbol) is string array && IsClrVector(array) => MlirClrType.StackType(MlirClrType.ArrayElementSignature(array[9..^1])),
                NodeKind.Call when owner.clrTargets.TryGetValue(id, out string symbol) => owner.clrBindings[symbol].ClrCall.Result,
                NodeKind.Call => C.DotnetTypes.GetValueOrDefault(N(node.left).symbol),
                _ => null
            };
            return Wide(type) ? type : null;
        }

        Value WideBits(Value value, string type) => value.Type == type ? value :
            Instruction($"builtin.unrealized_conversion_cast {value.Name} : {value.Type} to {type}", type);

        Value WideConstant(long bits, string type) =>
            WideBits(Instruction($"arith.constant {bits} : i64", "i64"), type);

        bool TryWideLiteral(int id, string type, out Value result)
        {
            if (!Wide(type)) { result = default; return false; }
            bool found = owner.TryWideLiteralBits(id, UnsignedWide(type) ? "ui64" : "i64", out long bits);
            result = found ? WideConstant(bits, type) : default;
            return found;
        }

        Value ContextualExpression(int id, string type)
        {
            if (type is "nint" or "nuint") type = MlirClrType.StackType(type);
            if (!Wide(type)) return Expression(id);
            if (TryWideLiteral(id, type, out Value literal)) return literal;
            if (EagerBinary(N(id), id)) return BinaryExpression(id, type);
            return Expression(id);
        }

        Value WideBinary(string op, Value left, Value right, Node node)
        {
            if (!Wide(left.Type) || left.Type != right.Type)
                throw Error(node, "Use matching long or ulong operands");
            string type = left.Type;
            bool unsigned = UnsignedWide(type);
            Value a = WideBits(left, "i64"), b = WideBits(right, "i64");
            string predicate = op switch
            {
                "==" or "===" => "eq", "!=" or "!==" => "ne",
                "<" => unsigned ? "ult" : "slt", "<=" => unsigned ? "ule" : "sle",
                ">" => unsigned ? "ugt" : "sgt", ">=" => unsigned ? "uge" : "sge",
                _ => null
            };
            if (predicate != null) return Instruction($"arith.cmpi {predicate}, {a.Name}, {b.Name} : i64", "i1");
            if (op is "/" or "%")
            {
                // MLIR division can discard a divide-by-zero fault. Keep it a CLR call until IL emission.
                string name = op == "/" ? "div" : "rem";
                return WideBits(Call($"__tsnet_clr_{name}64{(unsigned ? "_un" : "")}", "i64", a, b), type);
            }
            string operation = op switch
            {
                "+" => "addi", "-" => "subi", "*" => "muli",
                "&" => "andi", "|" => "ori", "^" => "xori",
                "<<" => "shli", ">>" => unsigned ? "shrui" : "shrsi",
                _ => throw Error(node, "Unsupported 64-bit operator " + op)
            };
            if (op is "<<" or ">>")
            {
                Value mask = WideConstant(63, "i64");
                b = Instruction($"arith.andi {b.Name}, {mask.Name} : i64", "i64");
            }
            return WideBits(Instruction($"arith.{operation} {a.Name}, {b.Name} : i64", "i64"), type);
        }
    }
}
