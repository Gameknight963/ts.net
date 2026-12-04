namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    static bool IsPrimitiveCallbackOperation(MlirOperation operation) =>
        operation.Name is "arith.constant" or "arith.addf" or "arith.subf" or "arith.mulf" or "arith.divf" or
            "arith.remf" or "arith.negf" or "arith.cmpf" or "arith.select" or "arith.andi" or "arith.ori" or "arith.xori" or
            "tsnet.number_pack" or "tsnet.number_payload" or "tsnet.number_defined" or "func.return";

    static bool HasTrueConstant(MlirBlock body, int id) =>
        body.Operations.Any(operation => operation.Name == "arith.constant" &&
            operation.Results.Length == 1 && operation.Results[0].Id == id &&
            operation.Attributes.Length == 1 && Text(operation.Attributes[0].NameHex) == "value" &&
            operation.Attributes[0].Value is { Kind: "integer", Width: 1 } flag && Bits(flag) == 1);

    // The packed callback can keep a borrowed input buffer across invocations.
    // Require a complete scalar body with no effectful calls and a present result.
    static bool HasPackedNumericResult(Function adapter)
    {
        if (adapter.Source.Blocks.Length != 1) return false;
        var body = adapter.Source.Blocks[0];
        if (body.Operations.IsEmpty || body.Operations[^1] is not { Name: "func.return", Operands.Length: 1 } result)
            return false;
        if (!body.Operations.All(IsPrimitiveCallbackOperation)) return false;

        int returned = result.Operands[0];
        // The raw entry point always supplies a present first argument.
        if (returned == body.Arguments[2].Id) return true;
        var pack = body.Operations.FirstOrDefault(operation => operation.Name == "tsnet.number_pack" &&
            operation.Results.Length == 1 && operation.Results[0].Id == returned);
        return pack is not null && HasTrueConstant(body, pack.Operands[1]);
    }

    static MlirFunction? RawPredicateBody(Function adapter, IReadOnlyDictionary<string, Function> functions,
        IReadOnlyDictionary<string, MlirExternalBinding>? bindings)
    {
        if (adapter.Source.Blocks.Length != 1 || bindings is null) return null;
        var body = adapter.Source.Blocks[0];
        if (body.Operations.Length < 3 ||
            body.Operations[^1] is not { Name: "func.return", Operands.Length: 1 } result ||
            body.Operations[^2] is not { Name: "func.call", Operands.Length: 1, Results.Length: 1, Attributes.Length: 1 } box ||
            body.Operations[^3] is not { Name: "tsnet.boolean_pack", Operands.Length: 2, Results.Length: 1 } pack ||
            result.Operands[0] != box.Results[0].Id || box.Operands[0] != pack.Results[0].Id ||
            !HasTrueConstant(body, pack.Operands[1]) || !body.Operations.Take(body.Operations.Length - 3).All(IsPrimitiveCallbackOperation))
            return null;
        var symbol = box.Attributes[0];
        if (Text(symbol.NameHex) != "callee" || symbol.Value.Kind != "symbol" ||
            !functions.TryGetValue(Text(symbol.Value.Hex), out var boxer) || !boxer.Source.Blocks.IsEmpty ||
            boxer.Output != new Storage(Kind.Value) || !boxer.Inputs.SequenceEqual([new Storage(Kind.OptionalBoolean)]) ||
            !bindings.TryGetValue(boxer.Name, out var binding) || binding != new MlirExternalBinding("Tsnet.Runtime", "", "Js", "BoxBoolean"))
            return null;

        // The only boxed and optional results are at the end of the block.
        // All other SSA computations and source locations are preserved.
        var operations = body.Operations.SetItem(body.Operations.Length - 1, result with { Operands = [pack.Operands[0]] })
            .RemoveRange(body.Operations.Length - 3, 2);
        return adapter.Source with {
            Outputs = [new MlirType { Kind = "integer", Width = 1, Signedness = "signless" }],
            Blocks = [body with { Operations = operations }]
        };
    }
}
