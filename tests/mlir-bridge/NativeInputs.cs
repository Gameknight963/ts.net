using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

static class NativeInputs
{
    const string Library = "tsnet_mlir";
    sealed class SessionHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SessionHandle() : base(true) { }
        protected override bool ReleaseHandle() { Destroy(handle); return true; }
    }
    [DllImport(Library, EntryPoint = "tsnet_mlir_create", CallingConvention = CallingConvention.Cdecl)]
    static extern SessionHandle Create();
    [DllImport(Library, EntryPoint = "tsnet_mlir_destroy", CallingConvention = CallingConvention.Cdecl)]
    static extern void Destroy(nint session);
    [DllImport(Library, EntryPoint = "tsnet_mlir_run", CallingConvention = CallingConvention.Cdecl)]
    static extern int Run(SessionHandle session, byte[] source, nuint length, byte[] pipeline, nuint pipelineLength, int options);

    internal static void Check()
    {
        using var session = Create();
        if (session.IsInvalid) throw new Exception("Native input test could not create a session");
        byte[] pipeline = Encoding.UTF8.GetBytes("builtin.module()@");
        foreach (int padding in new[] { 0, 1, 7, 64, 4096 })
        {
            byte[] text = Encoding.UTF8.GetBytes("// 雪\n" + new string(' ', padding) + "module {}\n");
            byte[] poisoned = [.. text, (byte)'@', (byte)'!'];
            if (Run(session, poisoned, (nuint)text.Length, pipeline, (nuint)(pipeline.Length - 1), 0) != 0)
                throw new Exception("Native parser read beyond an explicitly sized input");
        }
        byte[] malformed = Encoding.UTF8.GetBytes("module {@");
        if (Run(session, malformed, (nuint)(malformed.Length - 1), pipeline, (nuint)(pipeline.Length - 1), 0) != 2)
            throw new Exception("Native parser accepted incomplete source");
        byte[] embeddedNul = Encoding.UTF8.GetBytes("module {}\0@");
        if (Run(session, embeddedNul, (nuint)(embeddedNul.Length - 1), pipeline, (nuint)(pipeline.Length - 1), 0) != 1)
            throw new Exception("Native parser accepted an embedded NUL");
        byte[] valid = Encoding.UTF8.GetBytes("module {}@");
        if (Run(session, valid, (nuint)(valid.Length - 1), pipeline, (nuint)(pipeline.Length - 1), 0) != 0)
            throw new Exception("Native parser did not recover after rejected input");
        Console.WriteLine("PASS sized UTF-8 inputs, poisoned trailing bytes, embedded NUL rejection and parse recovery");
    }
}
