using System;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.InteropServices;

namespace Example;

public static unsafe class Buffers
{
    public static int Calls { get; private set; }
    public static int* Allocate() => (int*)NativeMemory.AllocZeroed(4, sizeof(int));
    public static void Free(int* buffer) => NativeMemory.Free(buffer);
    public static Small* AllocateFlags() => (Small*)NativeMemory.AllocZeroed(2, sizeof(Small));
    public static void FreeFlags(Small* flags) => NativeMemory.Free(flags);
    public static int* Observe(int* buffer)
    {
        Calls++;
        return buffer;
    }

    internal static void Check()
    {
        int* numbers = stackalloc int[] { 10, 20, 30 };
        if (Config.Pointers.next(numbers + 1, -1) != numbers || numbers[0] != 11 ||
            Config.Pointers.previous(numbers + 2, 1) != numbers + 1 || numbers[1] != 27 || numbers[2] != 30)
            throw new Exception("Incorrect pointer offset or mutation");
        byte* bytes = stackalloc byte[] { 1, 2, 3, 4 };
        Config.Pointers.fill(bytes + 1, 2, 255);
        if (bytes[0] != 1 || bytes[1] != 255 || bytes[2] != 255 || bytes[3] != 4)
            throw new Exception("Incorrect byte pointer writes");

        uint* bits = stackalloc uint[] { 1, uint.MaxValue };
        char* units = stackalloc char[] { 'A', 'x' };
        float* single = stackalloc float[] { 1.25f, 0 };
        bool* flags = stackalloc bool[] { true, true };
        double* values = stackalloc double[] { 0.75, 0 };
        Config.Pointers.widths(bits, units, single, flags, values);
        if (bits[1] != 0 || units[1] != 'B' || single[1] != 1.5f || flags[1] || values[1] != 1.5)
            throw new Exception("Incorrect pointer element size");

        nuint* native = stackalloc nuint[] { nuint.MaxValue, 0 };
        Config.Pointers.native(native);
        if (native[1] != (nuint)nint.MaxValue) throw new Exception("Incorrect native pointer access");

        long* signed = stackalloc long[] { long.MinValue, 0 };
        ulong* high = stackalloc ulong[] { ulong.MaxValue, 0 };
        Config.Pointers.wide(signed, high);
        if (signed[1] != long.MaxValue || high[1] != long.MaxValue)
            throw new Exception("Incorrect 64-bit pointer access");

        MethodInfo next = typeof(Config.Pointers).GetMethod("next");
        OpCode[] instructions = IlInstructions.Read(next.GetMethodBody().GetILAsByteArray()).Select(i => i.Code).ToArray();
        if (next.ReturnType != typeof(int*) || next.GetParameters()[0].ParameterType != typeof(int*) ||
            !instructions.Contains(OpCodes.Ldind_I4) || !instructions.Contains(OpCodes.Stind_I4) ||
            instructions.Contains(OpCodes.Box) || instructions.Contains(OpCodes.Newobj))
            throw new Exception("Expected direct CLR pointer access");
    }
}
