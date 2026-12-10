using System;

public static partial class Js
{
    public static ArraySegment<byte> MlirOptionalByteView(byte[] values) => values == null ? default : new(values);
    public static ArraySegment<ushort> MlirOptionalUint16View(ushort[] values) => values == null ? default : new(values);

    public static bool MlirByteViewPresent(ArraySegment<byte> view) => OwnedArrayPresent(view.Array);
    public static bool MlirUint16ViewPresent(ArraySegment<ushort> view) => OwnedArrayPresent(view.Array);
}
