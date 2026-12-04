namespace Tsnet.Mlir;

internal static partial class MlirAssemblyEmitter
{
    // The packed callback can keep a borrowed input buffer across invocations.
    // Require a complete scalar body with no effectful calls and a present result.
    static bool HasPackedNumericResult(Function adapter)
    {
        if (adapter.Source.Blocks.Length != 1) return false;
        var body = adapter.Source.Blocks[0];
        if (body.Operations.IsEmpty || body.Operations[^1] is not { Name: "func.return", Operands.Length: 1 } result)
            return false;
        foreach (var operation in body.Operations)
            if (operation.Name is not ("arith.constant" or "arith.addf" or "arith.subf" or "arith.mulf" or "arith.divf" or
                "arith.remf" or "arith.negf" or "arith.cmpf" or "arith.select" or "arith.andi" or "arith.ori" or "arith.xori" or
                "tsnet.number_pack" or "tsnet.number_payload" or "tsnet.number_defined" or "func.return"))
                return false;

        int returned = result.Operands[0];
        // The raw entry point always supplies a present first argument.
        if (returned == body.Arguments[2].Id) return true;
        var pack = body.Operations.FirstOrDefault(operation => operation.Name == "tsnet.number_pack" &&
            operation.Results.Length == 1 && operation.Results[0].Id == returned);
        if (pack is null) return false;
        int presence = pack.Operands[1];
        return body.Operations.Any(operation => operation.Name == "arith.constant" &&
            operation.Results.Length == 1 && operation.Results[0].Id == presence &&
            operation.Attributes.Length == 1 && Text(operation.Attributes[0].NameHex) == "value" &&
            operation.Attributes[0].Value is { Kind: "integer", Width: 1 } flag && Bits(flag) == 1);
    }
}
