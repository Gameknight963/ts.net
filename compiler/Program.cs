using System.Text;
using System.Text.Json;
namespace Tsnet.Compiler;

internal static class NativeFrontend
{
    internal static byte[] Read(string path, bool experimentalDecorators = false, string project = null, string declarations = null,
        bool callerInfo = false, Compiler compiler = null)
    {
        string executable = Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "tsnet-frontend.exe" : "tsnet-frontend");
        var start = new System.Diagnostics.ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        if (experimentalDecorators) start.ArgumentList.Add("--experimentalDecorators");
        start.Environment.Remove("TSNET_REFERENCE_TYPES");
        start.Environment["TSNET_CALLER_INFO"] = callerInfo ? "1" : "0";
        if (declarations != null) start.Environment["TSNET_REFERENCE_TYPES"] = declarations;
        if (project != null) { start.ArgumentList.Add("--project"); start.ArgumentList.Add(project); }
        start.ArgumentList.Add(path);
        using var process = System.Diagnostics.Process.Start(start) ?? throw new CompilationException("Cannot start TypeScript frontend");
        var errors = process.StandardError.ReadToEndAsync();
        using var data = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(data);
        process.WaitForExit();
        string report = errors.GetAwaiter().GetResult();
        if (process.ExitCode != 0) throw FrontendFailure(report.Trim(), compiler);
        return data.ToArray();
    }
    static Exception FrontendFailure(string report, Compiler compiler)
    {
        try
        {
            using JsonDocument document = JsonDocument.Parse(report);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return new CompilationException(report);
            foreach (string key in new[] { "formatted", "error" })
                if (document.RootElement.TryGetProperty(key, out JsonElement value) && value.ValueKind == JsonValueKind.String &&
                    value.GetString() is string text && !string.IsNullOrWhiteSpace(text))
                    return key == "formatted" ? new TypeScriptDiagnosticsException(text.TrimEnd() +
                        compiler?.ImportErrors.Explain(document.RootElement, compiler.DotnetClasses)) : new CompilationException(text.TrimEnd());
        }
        catch (JsonException) { }
        return new CompilationException(report);
    }
}
internal sealed class TypeScriptDiagnosticsException(string message) : Exception(message);
internal static class Program
{
    const string Usage = "Usage: tsnetc [--reference [ALIAS=]LIB.dll] [--reference-list FILE] [--emit-reference-types FILE.d.ts] [--assembly-version VERSION] [--key-file KEY.snk] [--backend mlir|il] [--debug] [--allow-unsafe] [--no-dynamic] [--no-optimize] [--emit-mlir FILE] [--mlir-pipeline PASSES] [--project TSCONFIG] [--experimentalDecorators] INPUT.ts OUTPUT.dll\n       tsnetc [--reference [ALIAS=]LIB.dll] [--reference-list FILE] --emit-reference-types FILE.d.ts [LIBRARY.dll]\nReference aliases use dotnet:@ALIAS.Namespace in TypeScript imports.\n--allow-unsafe permits CLR pointer types and operations. --debug disables JIT optimization for managed debugging. --no-dynamic requires typed MLIR output and rejects dynamic runtime operations. --no-optimize disables MLIR optimization passes.";
    static int Main(string[] args)
    {
        try
        {
            if (args.Length == 1 && args[0] is "--help" or "-h") { Console.WriteLine(Usage); return 0; }
            bool experimentalDecorators = args.Contains("--experimentalDecorators");
            args = args.Where(arg => arg != "--experimentalDecorators").ToArray();
            string project = null;
            string referenceTypes = null;
            string referenceList = null;
            string keyFile = null;
            Version assemblyVersion = null;
            Dictionary<string, string> references = new(OperatingSystem.IsWindows() ? StringComparer.OrdinalIgnoreCase : StringComparer.Ordinal);
            void AddReference(string argument, string directory)
            {
                int separator = argument.IndexOf('=');
                string alias = null;
                if (separator > 0 && DotnetReference.Identifier(argument[..separator]) &&
                    !File.Exists(Path.Combine(directory, argument)))
                {
                    alias = argument[..separator];
                    argument = argument[(separator + 1)..];
                    if (argument.Length == 0) throw new CompilationException($"Missing assembly path for alias {alias}");
                }
                string path = Path.GetFullPath(argument, directory);
                if (!references.TryAdd(path, alias) && references[path] != alias)
                    throw new CompilationException($"Conflicting reference aliases for {path}");
            }
            string backend = "mlir", mlirOutput = null, mlirPipeline = null;
            bool noOptimize = false, noDynamic = false, debug = false, allowUnsafe = false;
            List<string> positional = [];
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--backend")
                {
                    if (++i == args.Length || args[i] is not ("il" or "mlir"))
                        throw new CompilationException("--backend requires il or mlir");
                    backend = args[i];
                }
                else if (args[i] == "--emit-reference-types")
                {
                    if (referenceTypes != null || ++i == args.Length || args[i].StartsWith('-') ||
                        !args[i].EndsWith(".d.ts", StringComparison.Ordinal) ||
                        Path.GetFileName(args[i]).Equals("dotnet.d.ts", StringComparison.OrdinalIgnoreCase))
                        throw new CompilationException("--emit-reference-types requires a .d.ts path other than dotnet.d.ts");
                    referenceTypes = Path.GetFullPath(args[i]);
                }
                else if (args[i] == "--emit-mlir")
                {
                    if (mlirOutput != null || ++i == args.Length || args[i].Length == 0 || args[i].StartsWith('-'))
                        throw new CompilationException("--emit-mlir requires one output path");
                    mlirOutput = args[i];
                }
                else if (args[i] == "--mlir-pipeline")
                {
                    if (mlirPipeline != null || ++i == args.Length || args[i].Length == 0 || args[i].StartsWith('-'))
                        throw new CompilationException("--mlir-pipeline requires one pass pipeline");
                    mlirPipeline = args[i];
                }
                else if (args[i] == "--assembly-version")
                {
                    if (assemblyVersion != null || ++i == args.Length || !Version.TryParse(args[i], out Version version) ||
                        version.Major >= ushort.MaxValue || version.Minor >= ushort.MaxValue ||
                        version.Build >= ushort.MaxValue || version.Revision >= ushort.MaxValue)
                        throw new CompilationException("--assembly-version requires two to four components between 0 and 65534");
                    assemblyVersion = new(version.Major, version.Minor, Math.Max(0, version.Build), Math.Max(0, version.Revision));
                }
                else if (args[i] == "--key-file")
                {
                    if (keyFile != null || ++i == args.Length || args[i].Length == 0 || args[i].StartsWith('-'))
                        throw new CompilationException("--key-file requires a private strong-name key file");
                    keyFile = Path.GetFullPath(args[i]);
                }
                else if (args[i] == "--reference-list")
                {
                    if (referenceList != null || ++i == args.Length || args[i].Length == 0 || args[i].StartsWith('-'))
                        throw new CompilationException("--reference-list requires one file path");
                    referenceList = Path.GetFullPath(args[i]);
                    string directory = Path.GetDirectoryName(referenceList);
                    foreach (string path in File.ReadLines(referenceList))
                        if (!string.IsNullOrWhiteSpace(path)) AddReference(path, directory);
                }
                else if (args[i] is "--reference" or "-r")
                {
                    if (++i == args.Length || args[i].Length == 0 || args[i].StartsWith('-'))
                        throw new CompilationException("--reference requires an assembly path");
                    AddReference(args[i], Environment.CurrentDirectory);
                }
                else if (args[i] == "--debug") debug = true;
                else if (args[i] == "--no-optimize") noOptimize = true;
                else if (args[i] == "--allow-unsafe") allowUnsafe = true;
                else if (args[i] == "--no-dynamic") noDynamic = true;
                else if (args[i] is "--project" or "-p")
                {
                    if (project != null || ++i == args.Length || args[i].Length == 0 || args[i].StartsWith('-'))
                        throw new CompilationException("--project requires one config file or directory");
                    project = args[i];
                }
                else positional.Add(args[i]);
            }
            args = positional.ToArray();
            if ((assemblyVersion != null || keyFile != null) && (backend != "mlir" || args.Length != 2))
                throw new CompilationException("Assembly versions and strong names require an MLIR assembly build");
            if (keyFile != null && new[] { referenceTypes, mlirOutput, args[1] }
                .Any(path => path != null && keyFile.Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)))
                throw new CompilationException("--key-file must differ from output files");
            if (referenceList != null && new[] { referenceTypes, mlirOutput, args.ElementAtOrDefault(1) }
                .Any(path => path != null && referenceList.Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)))
                throw new CompilationException("--reference-list must differ from output files");
            if (referenceTypes != null && args.Concat(references.Keys).Append(mlirOutput).Append(project)
                .Any(path => path != null && referenceTypes.Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase)))
                throw new CompilationException("--emit-reference-types must differ from other inputs and outputs");
            if (referenceTypes != null && (args.Length == 0 ||
                args.Length == 1 && args[0].EndsWith(".dll", StringComparison.OrdinalIgnoreCase)))
            {
                if (backend != "mlir" || debug || noOptimize || noDynamic || experimentalDecorators ||
                    mlirOutput != null || mlirPipeline != null || project != null)
                    throw new CompilationException("Standalone --emit-reference-types accepts only assembly references");
                DotnetForwarders library = null;
                if (args.Length == 1)
                {
                    string path = Path.GetFullPath(args[0]);
                    library = new(System.Reflection.AssemblyName.GetAssemblyName(path).FullName);
                    references.TryAdd(path, null);
                }
                DotnetReference[] imports = DotnetReference.Read(references, out Tsnet.Mlir.MlirClrType[] classes, library);
                DotnetReference.WriteDeclarations(referenceTypes, imports, classes, library);
                return 0;
            }
            if (args.Length != 2) { Console.Error.WriteLine(Usage); return 2; }
            if (backend != "mlir" && debug) throw new CompilationException("--debug requires --backend mlir");
            if (backend == "il" && noDynamic)
                throw new CompilationException("Dynamic code is disabled. --no-dynamic requires the MLIR backend.");
            if (backend != "mlir" && mlirOutput != null) throw new CompilationException("--emit-mlir requires --backend mlir");
            if (backend != "mlir" && mlirPipeline != null) throw new CompilationException("--mlir-pipeline requires --backend mlir");
            if (backend != "mlir" && noOptimize) throw new CompilationException("--no-optimize requires --backend mlir");
            if (noOptimize && mlirPipeline != null) throw new CompilationException("--no-optimize cannot be combined with --mlir-pipeline");
            if (mlirOutput != null && (Path.GetFullPath(mlirOutput).Equals(Path.GetFullPath(args[0]), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
                Path.GetFullPath(mlirOutput).Equals(Path.GetFullPath(args[1]), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
                throw new CompilationException("--emit-mlir must differ from the input source and output assembly");
            var compiler = Compiler.create(args[0]);
            if (references.Count != 0 && backend != "mlir")
                throw new CompilationException("--reference requires the MLIR backend");
            if (references.Keys.Any(path => path.Equals(Path.GetFullPath(args[1]), StringComparison.OrdinalIgnoreCase) ||
                mlirOutput != null && path.Equals(Path.GetFullPath(mlirOutput), StringComparison.OrdinalIgnoreCase)))
                throw new CompilationException("Output must differ from referenced assemblies");
            compiler.DotnetReferences = DotnetReference.Read(references, out compiler.DotnetClasses, diagnostics: compiler.ImportErrors);
            if (referenceTypes != null) DotnetReference.WriteDeclarations(referenceTypes, compiler.DotnetReferences, compiler.DotnetClasses);
            CompilerFunctions.import_frontend(args[0], compiler, experimentalDecorators, project, referenceTypes, Path.GetFileNameWithoutExtension(args[1]));
            if (!allowUnsafe)
            {
                static bool Pointer(string type) => Tsnet.Mlir.MlirClrType.PointerElement(type) != null;
                if (compiler.DotnetTypes.Values.Any(Pointer) ||
                    compiler.DotnetClasses.Any(type => type.IsExportedType && type.ContractMethods?.Any(method =>
                        Pointer(method.Result) || method.Parameters.Any(parameter => Pointer(parameter.Type))) == true) ||
                    compiler.DotnetCalls.Values.Any(call =>
                    call.Reference != 0 && compiler.DotnetReferences[call.Reference - 1].Method is { } signature &&
                    (Pointer(signature.Result) || signature.Parameters.Any(parameter => Pointer(parameter.Type)))))
                    throw new CompilationException("CLR pointer use requires --allow-unsafe");
            }
            if (backend == "il" && (compiler.DotnetTypes.Count != 0 || compiler.DotnetClasses.Length != 0))
                throw new CompilationException("CLR numeric types and @dotnet exports require the MLIR backend.");
            if (backend == "mlir") MlirFrontend.Compile(args[1], compiler, mlirOutput,
                noOptimize ? "builtin.module()" : mlirPipeline ?? Tsnet.Mlir.MlirSession.DefaultPipeline, noDynamic, debug, assemblyVersion, keyFile);
            else CompilerFunctions.emit_assembly(args[1], compiler);
            return 0;
        }
        // MSBuild recognizes file(line,column) only at the start of the diagnostic.
        catch (TypeScriptDiagnosticsException error) { Console.Error.WriteLine(error.Message); return 1; }
        catch (Exception error) { Console.Error.WriteLine("tsnetc: " + error.Message); return 1; }
    }
}
