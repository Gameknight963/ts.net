namespace Tsnet.Mlir;

public sealed record MlirClrCall(MlirMethodExport Definition, string[] Arguments, string? Local)
{
    public string Resolve(string type)
    {
        if (!type.StartsWith("!clr.m", StringComparison.Ordinal)) return type;
        int index = int.Parse(type.AsSpan(6));
        return Arguments[index];
    }
}

internal static partial class MlirAssemblyEmitter
{
    static bool MatchesClrCall(Function function, MlirClrCall call) =>
        call.Arguments.Length == call.Definition.GenericParameters.Length &&
        function.Output == ClrStorage(call.Resolve(call.Definition.Result)) &&
        function.Inputs.SequenceEqual(call.Definition.Parameters.Select(p => ClrStorage(call.Resolve(p.Type))));

    static int BindClrCall(Plan plan, MlirExternalBinding binding, MlirClrCall call, Dictionary<string, Function> functions)
    {
        MlirMethodExport signature = call.Definition;
        int method;
        if (call.Local != null) method = functions[call.Local].Method;
        else
        {
            int owner = plan.Ref(binding.Assembly, signature.Namespace, signature.Type);
            method = plan.Method(6, owner, signature.Method, ClrStorage(signature.Result).IlType,
                signature.Parameters.Select(p => ClrStorage(p.Type).IlType).ToArray());
            foreach (string parameter in signature.GenericParameters) plan.GenericParameter(method, parameter);
        }
        return call.Arguments.Length == 0 ? method :
            plan.SpecializeMethod(method, call.Arguments.Select(t => ClrStorage(t).IlType).ToArray());
    }

    static Storage ClrStorage(string type) => type switch
    {
        "i32" => new(Kind.Int32), "f64" => new(Kind.Double), "i1" => new(Kind.Boolean),
        "!tsnet.string" => new(Kind.String), "void" => new(Kind.Void),
        _ when type.StartsWith("!clr.m", StringComparison.Ordinal) && int.TryParse(type.AsSpan(6), out int i) && i >= 0 =>
            new(Kind.MethodParameter, Parameter: i),
        _ => throw Unsupported($"Unsupported CLR type {type}")
    };

    static void ValidateExports(IReadOnlyDictionary<string, MlirMethodExport> exports, Dictionary<string, Function> functions)
    {
        HashSet<(string, string, string)> names = [];
        HashSet<string> visited = new(StringComparer.Ordinal);
        foreach ((string symbol, MlirMethodExport export) in exports)
        {
            string name = $"{export.Type}.{export.Method}";
            if (!names.Add((export.Namespace, export.Type, export.Method)))
                throw Unsupported($"Duplicate @dotnet export {name}");
            if (!functions.TryGetValue(symbol, out Function? function) || function.Source.Blocks.IsEmpty ||
                function.Source.Visibility != "public" || function.Output != ClrStorage(export.Result) ||
                !function.Inputs.SequenceEqual(export.Parameters.Select(parameter => ClrStorage(parameter.Type))))
                throw Unsupported($"@dotnet export {name} requires a standalone method without hidden parameters");
            CheckDependencies(function, name);
        }
        foreach (MlirMethodExport export in exports.Values)
        {
            string[] parts = export.Type.Split('+');
            for (int i = 1; i < parts.Length; i++)
            {
                string owner = string.Join("+", parts, 0, i);
                if (names.Contains((export.Namespace, owner, parts[i])))
                    throw Unsupported($"Nested type {owner}+{parts[i]} conflicts with an @dotnet method");
            }
        }

        // A library caller never executes Program.Main. Follow helper calls too.
        void CheckDependencies(Function function, string name)
        {
            if (!visited.Add(function.Name)) return;
            CheckBlocks(function.Source.Blocks, name);
        }

        void CheckBlocks(IEnumerable<MlirBlock> blocks, string name)
        {
            foreach (MlirBlock block in blocks)
            foreach (MlirOperation op in block.Operations)
            {
                if (op.Name.StartsWith("tsnet.static_", StringComparison.Ordinal))
                    throw Unsupported($"@dotnet export {name} requires module initialization");
                if (op.Name == "func.call")
                {
                    string callee = Text(op.Attributes.Single(a => Text(a.NameHex) == "callee").Value.Hex);
                    CheckDependencies(functions[callee], name);
                }
                foreach (MlirRegion region in op.Regions) CheckBlocks(region.Blocks, name);
            }
        }
    }
}
