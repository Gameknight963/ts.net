using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using System.Diagnostics;
using Microsoft.Win32.SafeHandles;

namespace Tsnet.Mlir;

/// <summary>Owns an in-process MLIR context and its most recently optimized module.</summary>
public sealed class MlirSession : IDisposable
{
    // LLVM 19's top-down branch folding can repeatedly redirect an incoming
    // edge around an empty cycle. Process the cycle before its incoming edges,
    // including the canonicalizer run internally by the inliner.
    // Byte-read guards use the original unpack/pack structure to prove key and presence.
    const string InlinePass = "inline{default-pipeline=\"canonicalize{top-down=false}\"}";
    const string AfterInlining = ",sroa,mem2reg,sccp,canonicalize{top-down=false},cse,tsnet-guard-loop-reads,tsnet-guard-loop-stores,tsnet-forward-byte-copies,tsnet-byte-prefixes,tsnet-prove-byte-indices{mark-only=true},tsnet-guard-byte-reads,tsnet-regexp-match-views,tsnet-integer-results,tsnet-const-capture-arguments,tsnet-increment-number-indices,tsnet-scalar-spreads,tsnet-scalar-records,sccp,tsnet-remove-scalar-repacks,tsnet-move-number-indices,tsnet-narrow-integer-quotients,canonicalize{top-down=false},cse,tsnet-prove-byte-indices,tsnet-narrow-character-indices,tsnet-fold-uint32-bitwise-reads,tsnet-narrow-integer-carries,tsnet-string-scans,canonicalize{top-down=false},tsnet-reuse-static-reads,symbol-dce";
    const string TypedCleanup = ",tsnet-drop-unused-string-proofs)";
    public const string DefaultPipeline = "builtin.module(" + InlinePass + AfterInlining + ")";
    public const string TypedDefaultPipeline = "builtin.module(tsnet-inline-typed" + AfterInlining + TypedCleanup;
    const string TypedBoundedInliningPipeline = "builtin.module(tsnet-inline-typed{inlining-threshold=100}" + AfterInlining + TypedCleanup;
    const string TypedFullInliningPipeline = "builtin.module(tsnet-inline-typed{full-inlining=true}" + AfterInlining + TypedCleanup;
    static readonly string KeptCallsAttribute = Convert.ToHexString("tsnet.kept_large_calls"u8);
    static readonly string InlineLimitSkippedAttribute = Convert.ToHexString("tsnet.skipped_inlining_limit"u8);
    static readonly Encoding Utf8 = new UTF8Encoding(false, true);
    readonly object gate = new();
    readonly SessionHandle handle;
    bool disposed;

    public MlirSession()
    {
        try {
            if (Native.AbiVersion() != 32)
                throw new NotSupportedException("The MLIR bridge has an incompatible ABI. Rebuild the bridge and compiler together.");
        }
        catch (DllNotFoundException error) {
            throw new NotSupportedException("The native MLIR bridge was not found. Build backend/mlir/native and rebuild the compiler with -p:TsnetMlirNativeLibrary=PATH.", error);
        }
        catch (Exception error) when (error is BadImageFormatException or EntryPointNotFoundException) {
            throw new NotSupportedException("The native MLIR bridge is incompatible with this compiler or platform. Rebuild the bridge and compiler together.", error);
        }
        handle = Native.Create();
        if (handle.IsInvalid)
        {
            handle.Dispose();
            throw new InvalidOperationException("MLIR could not create a native session.");
        }
    }

    public string Optimize(string source, string pipeline = DefaultPipeline, bool allowUnregisteredDialects = false)
    {
        lock (gate)
        {
            Run(source, pipeline, allowUnregisteredDialects);
            return CopyText(0);
        }
    }

    public MlirModuleSnapshot OptimizeSnapshot(string source, string pipeline = DefaultPipeline,
        bool allowUnregisteredDialects = false)
        => OptimizeSnapshotMeasured(source, pipeline, allowUnregisteredDialects).Module;

    public MlirSnapshotResult OptimizeSnapshotMeasured(string source, string pipeline = DefaultPipeline,
        bool allowUnregisteredDialects = false)
    {
        lock (gate)
        {
            Run(source, pipeline, allowUnregisteredDialects, skipText: true);
            long start = Stopwatch.GetTimestamp();
            int status = Native.Snapshot(handle);
            if (status != 0) throw new MlirException(status, CopyText(1));
            long exported = Stopwatch.GetTimestamp();
            string json = CopyText(2);
            long copied = Stopwatch.GetTimestamp();
            var module = JsonSerializer.Deserialize(json, SnapshotJsonContext.Default.MlirModuleSnapshot)
                ?? throw new InvalidDataException("MLIR returned an empty snapshot.");
            long decoded = Stopwatch.GetTimestamp();
            return new(module, new(Utf8.GetByteCount(json),
                Stopwatch.GetElapsedTime(start, exported).TotalMilliseconds,
                Stopwatch.GetElapsedTime(exported, copied).TotalMilliseconds,
                Stopwatch.GetElapsedTime(copied, decoded).TotalMilliseconds));
        }
    }

    public byte[] CompileAssembly(string source, string assemblyName,
        IReadOnlyDictionary<string, MlirExternalBinding>? bindings = null,
        string pipeline = DefaultPipeline, bool allowUnregisteredDialects = false, string? entryFunction = null,
        bool useRuntimeEntry = false, bool noDynamic = false, bool debug = false) =>
        CompileAssembly(source, assemblyName, bindings, null, pipeline, allowUnregisteredDialects,
            entryFunction, useRuntimeEntry, noDynamic, debug);

    public byte[] CompileAssembly(string source, string assemblyName,
        IReadOnlyDictionary<string, MlirExternalBinding>? bindings, IReadOnlyDictionary<string, MlirMethodExport>? exports,
        string pipeline = DefaultPipeline, bool allowUnregisteredDialects = false, string? entryFunction = null,
        bool useRuntimeEntry = false, bool noDynamic = false, bool debug = false, IReadOnlyList<MlirClrType>? importedTypes = null,
        IReadOnlyList<MlirConstantExport>? constants = null, Version? assemblyVersion = null, string? keyFile = null,
        MlirAssemblyAttributes? assemblyAttributes = null)
    {
        byte[] Emit(MlirModuleSnapshot module) =>
            MlirAssemblyEmitter.Emit(module, assemblyName, bindings, entryFunction, useRuntimeEntry, noDynamic,
                optimizeStops: pipeline == TypedDefaultPipeline, debug: debug, exports: exports, importedTypes: importedTypes, constants: constants,
                assemblyVersion: assemblyVersion, keyFile: keyFile, assemblyAttributes: assemblyAttributes);

        bool RuntimeBinding(string symbol, string method, string type = "Js") =>
            bindings != null && bindings.TryGetValue(symbol, out var binding) &&
            binding == new MlirExternalBinding("Tsnet.Runtime", "", type, method);
        // A caller of the managed bridge can bind the same external symbol to
        // different code. The built-in pipelines may only combine these calls
        // when the assembly will use the corresponding runtime methods.
        bool requireString = RuntimeBinding("__tsnet_require_string", "MlirRequireString");
        bool optionalCharRead = RuntimeBinding("__tsnet_read_char_code", "MlirReadCharCode");
        bool scalarCharRead = RuntimeBinding("__tsnet_read_char_code_at", "MlirReadCharCodeAt");
        bool stringScans = requireString && (optionalCharRead || scalarCharRead) &&
            RuntimeBinding("__tsnet_scan_code_unit", "MlirScanCodeUnit");
        bool stringGuards = requireString && RuntimeBinding("__tsnet_require_nullable_string", "MlirRequireNullableString");
        bool scanAny = stringScans && RuntimeBinding("__tsnet_scan_any_code_unit", "MlirScanAnyCodeUnit");
        bool trimmedEquality = RuntimeBinding("__tsnet_trim_text", "MlirTrimText") &&
            RuntimeBinding("__tsnet_trimmed_text_equals", "MlirTrimmedTextEquals");
        string scanPass = !stringScans && !stringGuards && !trimmedEquality ? "," :
            $",tsnet-string-scans{{allow-scans={Flag(stringScans)} allow-optional-read={Flag(optionalCharRead)} allow-scalar-read={Flag(scalarCharRead)} allow-any={Flag(scanAny)} fold-guards={Flag(stringGuards)} fold-trim-equality={Flag(trimmedEquality)}}},";
        string integerCarries = RuntimeBinding("__tsnet_int32", "ToInt32")
            ? ",tsnet-narrow-integer-carries{coerce-seeds=true}," : ",";
        string integerQuotients = RuntimeBinding("__tsnet_int32", "ToInt32")
            ? ",tsnet-narrow-integer-quotients{trusted-binding=true}," : ",";
        bool bitwiseReads = RuntimeBinding("__tsnet_int32", "ToInt32") &&
            RuntimeBinding("__tsnet_read_uint32_array", "MlirReadUint32Array") &&
            RuntimeBinding("__tsnet_read_uint32_array_at", "MlirReadUint32ArrayAt") &&
            RuntimeBinding("__tsnet_read_uint32_bits", "MlirReadUint32Bits") &&
            RuntimeBinding("__tsnet_read_uint32_bits_at", "MlirReadUint32BitsAt");
        bool numericBitwiseReads = RuntimeBinding("__tsnet_int32", "ToInt32") &&
            RuntimeBinding("__tsnet_read_numeric_array", "Read", "TypedNumberArray") &&
            RuntimeBinding("__tsnet_read_numeric_bits", "ReadBits", "TypedNumberArray") &&
            RuntimeBinding("__tsnet_read_numeric_bits_at", "ReadBitsAt", "TypedNumberArray");
        string bitwiseReadPass = bitwiseReads || numericBitwiseReads
            ? $",tsnet-fold-uint32-bitwise-reads{{trusted-bindings={Flag(bitwiseReads)} trusted-numeric-bindings={Flag(numericBitwiseReads)}}},"
            : ",";
        static string Flag(bool enabled) => enabled ? "true" : "false";
        MlirModuleSnapshot OptimizeForBindings(string passes) => OptimizeSnapshot(source,
            passes.Replace(",tsnet-string-scans,", scanPass, StringComparison.Ordinal)
                .Replace(",tsnet-fold-uint32-bitwise-reads,", bitwiseReadPass, StringComparison.Ordinal)
                .Replace(",tsnet-narrow-integer-quotients,", integerQuotients, StringComparison.Ordinal)
                .Replace(",tsnet-narrow-integer-carries,", integerCarries, StringComparison.Ordinal), allowUnregisteredDialects);

        // Validate before simplification can discard an illegal read or write.
        if (importedTypes?.Any(type => type.IsByRefLike) == true ||
            exports?.Values.Any(method => method.ReadOnlyReceiver || method.Parameters.Any(p => p.Direction != 0) ||
                MlirClrType.ReferenceElement(method.Result) != null) == true ||
            bindings?.Values.Any(binding => MlirClrType.ReferenceElement(binding.ClrCall?.Definition.Result) != null) == true)
            MlirAssemblyEmitter.CheckReferenceParameters(OptimizeForBindings("builtin.module()"), exports, bindings, importedTypes: importedTypes);

        if (pipeline != TypedDefaultPipeline) return Emit(OptimizeForBindings(pipeline));
        var module = OptimizeForBindings(TypedBoundedInliningPipeline);
        if (module.Attributes.FirstOrDefault(attribute =>
            string.Equals(attribute.NameHex, InlineLimitSkippedAttribute, StringComparison.OrdinalIgnoreCase)) is { } skipped)
            module = module with { Attributes = module.Attributes.Remove(skipped) };
        else
        {
            try
            {
                return Emit(KeptCalls(module) is { } retained
                    ? module with { Attributes = module.Attributes.Remove(retained) } : module);
            }
            catch (Exception error) when (error is MlirTypedRejectionException or MlirStringRepresentationException)
            {
                // An inlined call can be required for a typed argument or result proof.
                module = OptimizeForBindings(pipeline);
            }
        }

        var marker = KeptCalls(module);
        if (marker == null) return Emit(module);
        try
        {
            return Emit(module with { Attributes = module.Attributes.Remove(marker) });
        }
        catch (Exception error) when (error is MlirTypedRejectionException or MlirStringRepresentationException)
        {
            // Restore a caller-side proof without reopening every large body.
            if (error is MlirTypedRejectionException { FunctionName: { } function } &&
                marker.Value is { Kind: "string", Hex: { } names })
            {
                string symbol = Convert.ToHexString(Utf8.GetBytes(function));
                if (Utf8.GetString(Convert.FromHexString(names)).Split(',').Contains(symbol, StringComparer.Ordinal))
                {
                    string retryPipeline = "builtin.module(tsnet-inline-typed{inline-function=" + symbol + "}" +
                        AfterInlining + TypedCleanup;
                    var retry = OptimizeForBindings(retryPipeline);
                    if (KeptCalls(retry) is { } retained)
                        retry = retry with { Attributes = retry.Attributes.Remove(retained) };
                    try
                    {
                        return Emit(retry);
                    }
                    catch (Exception retryError) when (retryError is MlirTypedRejectionException or MlirStringRepresentationException)
                    {
                        // Other functions may also require inlining.
                    }
                }
            }
            return Emit(OptimizeForBindings(TypedFullInliningPipeline));
        }
    }

    static MlirNamedAttribute? KeptCalls(MlirModuleSnapshot module) =>
        module.Attributes.FirstOrDefault(attribute =>
            string.Equals(attribute.NameHex, KeptCallsAttribute, StringComparison.OrdinalIgnoreCase));

    void Run(string source, string pipeline, bool allowUnregisteredDialects, bool skipText = false)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(pipeline);
        byte[] input = Utf8.GetBytes(source), passes = Utf8.GetBytes(pipeline);
        lock (gate)
        {
            ObjectDisposedException.ThrowIf(disposed, this);
            int status = Native.Run(handle, input, (nuint)input.Length, passes, (nuint)passes.Length,
                (allowUnregisteredDialects ? 1 : 0) | (skipText ? 2 : 0));
            if (status != 0)
                throw new MlirException(status, CopyText(1));
        }
    }

    string CopyText(int field)
    {
        int status = Native.Copy(handle, field, null, 0, out nuint length);
        if (status != 0 && status != 6)
            throw new InvalidOperationException($"MLIR buffer query failed ({status}).");
        byte[] buffer = new byte[checked((int)length)];
        status = Native.Copy(handle, field, buffer, (nuint)buffer.Length, out nuint actual);
        if (status != 0 || actual != length)
            throw new InvalidOperationException($"MLIR buffer copy failed ({status}).");
        return Utf8.GetString(buffer);
    }

    public void Dispose()
    {
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            handle.Dispose();
        }
    }

    sealed class SessionHandle : SafeHandleZeroOrMinusOneIsInvalid
    {
        public SessionHandle() : base(true) { }
        protected override bool ReleaseHandle()
        {
            Native.Destroy(handle);
            return true;
        }
    }

    static class Native
    {
        const string Library = "tsnet_mlir";
        // Retained for the process lifetime: finalizers may still need the DLL.
        static readonly Lazy<nint> Loaded = new(LoadBundledLibrary);

        static Native() => NativeLibrary.SetDllImportResolver(typeof(Native).Assembly,
            (name, _, _) => name == Library ? Loaded.Value : 0);

        static nint LoadBundledLibrary()
        {
            string file = OperatingSystem.IsWindows() ? "tsnet_mlir.dll" :
                OperatingSystem.IsMacOS() ? "libtsnet_mlir.dylib" : "libtsnet_mlir.so";
            string directory = Path.GetDirectoryName(typeof(Native).Assembly.Location)
                ?? throw new InvalidOperationException("Cannot locate the bundled MLIR bridge.");
            // No PATH/current-directory probing for a compiler plugin.
            return NativeLibrary.Load(Path.Combine(directory, file), typeof(Native).Assembly,
                DllImportSearchPath.SafeDirectories);
        }

        [DllImport(Library, EntryPoint = "tsnet_mlir_abi_version", CallingConvention = CallingConvention.Cdecl)]
        internal static extern uint AbiVersion();
        [DllImport(Library, EntryPoint = "tsnet_mlir_create", CallingConvention = CallingConvention.Cdecl)]
        internal static extern SessionHandle Create();
        [DllImport(Library, EntryPoint = "tsnet_mlir_destroy", CallingConvention = CallingConvention.Cdecl)]
        internal static extern void Destroy(nint session);
        [DllImport(Library, EntryPoint = "tsnet_mlir_run", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int Run(SessionHandle session, [In] byte[] source, nuint sourceLength,
            [In] byte[] pipeline, nuint pipelineLength, int allowUnregistered);
        [DllImport(Library, EntryPoint = "tsnet_mlir_snapshot", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int Snapshot(SessionHandle session);
        [DllImport(Library, EntryPoint = "tsnet_mlir_copy", CallingConvention = CallingConvention.Cdecl)]
        internal static extern int Copy(SessionHandle session, int field, [Out] byte[]? buffer,
            nuint capacity, out nuint required);
    }
}

public sealed class MlirException(int status, string diagnostics)
    : Exception($"MLIR failed ({status}): {diagnostics.Trim()}")
{
    public int Status { get; } = status;
    public string Diagnostics { get; } = diagnostics;
}
