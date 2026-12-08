namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly record struct ByteArrayConversion(int Source, string Storage);
    internal readonly Dictionary<int, ByteArrayConversion> OwnedByteConversions = [];
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        Value ConvertOwnedArrayToBytes(MlirCapturePlan.ByteArrayConversion conversion, Node node)
        {
            var source = Expect(Expression(conversion.Source), conversion.Storage, node);
            string helper = conversion.Storage switch
            {
                MlirCapturePlan.Uint8ArrayStorage => "__tsnet_clone_byte_array",
                MlirCapturePlan.Uint16ArrayStorage => "__tsnet_uint16_array_to_bytes",
                MlirCapturePlan.Int32ArrayStorage => "__tsnet_int32_array_to_bytes",
                _ => throw Error(node, "Unsupported owned array conversion")
            };
            return Call(helper, MlirCapturePlan.Uint8ArrayStorage, source);
        }
    }
}
