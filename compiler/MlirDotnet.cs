using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    IReadOnlyDictionary<string, MlirMethodExport> DotnetExports(string assemblyName)
    {
        if (Source.DotnetOwners.Count == 0) return null;
        Dictionary<string, MlirMethodExport> exports = new(StringComparer.Ordinal);
        foreach ((int symbol, int owner) in Source.DotnetOwners)
        {
            if (!functions.TryGetValue(symbol, out Node function))
                throw new CompilationException("An @dotnet export was removed during compilation");
            string name = Text(function.name);
            string qualified = Text(owner);
            bool useFileName = qualified.Length == 0;
            if (useFileName)
            {
                string file = Path.GetFileNameWithoutExtension(Text(CompilerFunctions.get_token(function.token, Source).file));
                if (file.Length == 0) throw Error(function, "Specify @dotnet Namespace.Class for an unnamed file");
                qualified = assemblyName + "." + char.ToUpperInvariant(file[0]) + file[1..];
            }
            int separator = qualified.LastIndexOf('.');
            string space = separator < 0 ? "" : qualified[..separator];
            string type = qualified[(separator + 1)..];
            if (!ValidIdentifier(name) || (separator >= 0 && !space.Split('.').All(ValidIdentifier)) ||
                !type.Split('+').All(ValidIdentifier) || (useFileName && type.Contains('+')) ||
                (space.Length == 0 && (type == "Program" || type.StartsWith("Program+", StringComparison.Ordinal))))
                throw Error(function, $"Invalid CLR name '{qualified}.{name}'. Specify @dotnet Namespace.Class");
            MlirExportParameter[] inputs = SourceParameters(function).Select(parameter =>
                new MlirExportParameter(Text(parameter.name), Source.DotnetTypes[parameter.symbol])).ToArray();
            exports.Add(FunctionName(function), new MlirMethodExport(
                space, type, name, inputs, Source.DotnetTypes[symbol],
                Source.DotnetGenerics.GetValueOrDefault(symbol, []).Select(Text).ToArray()));
        }
        return exports;

        static bool ValidIdentifier(string name) => name.Length != 0 && !char.IsDigit(name[0]) &&
            name.All(c => c == '_' || char.IsLetterOrDigit(c));
    }

    sealed partial class Body
    {
        Value ExplicitInteger(Value value) => FromInt32(ToInt32(value), false) with { ExplicitInt = true };

        // A literal fitting Int32 may participate in integer arithmetic. An ordinary
        // number variable stays a double even if its value happens to be integral.
        bool TryIntegerArithmetic(string op, Value left, Value right, out Value result)
        {
            result = default;
            if (op is not ("+" or "-" or "*" or "/" or "%") || !IsOperand(left) || !IsOperand(right)) return false;
            Value a = ToInt32(left);
            Value b = ToInt32(right);
            Value integer = op switch
            {
                "+" => Instruction($"arith.addi {a.Name}, {b.Name} : i32", "i32"),
                "-" => Instruction($"arith.subi {a.Name}, {b.Name} : i32", "i32"),
                "*" => Instruction($"arith.muli {a.Name}, {b.Name} : i32", "i32"),
                // MLIR divsi/remsi allow undefined behavior on exceptional inputs.
                // Keep CLR division observable even when its result is discarded.
                "/" => Call("__tsnet_clr_div", "i32", a, b),
                _ => Call("__tsnet_clr_rem", "i32", a, b)
            };
            result = ExplicitInteger(integer);
            return true;

            static bool IsOperand(Value value) => value.ExplicitInt ||
                value.NumberConstant is double literal && literal >= int.MinValue && literal <= int.MaxValue && literal == Math.Truncate(literal);
        }
    }
}
