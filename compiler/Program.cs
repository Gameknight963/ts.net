using System.Text;
using System.Text.Json;
namespace Tsnet.Compiler;

internal static class NativeFrontend
{
    internal static byte[] Read(string path, bool experimentalDecorators = false, string project = null)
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
        if (project != null) { start.ArgumentList.Add("--project"); start.ArgumentList.Add(project); }
        start.ArgumentList.Add(path);
        using var process = System.Diagnostics.Process.Start(start) ?? throw new CompilationException("Cannot start TypeScript frontend");
        var errors = process.StandardError.ReadToEndAsync();
        using var data = new MemoryStream();
        process.StandardOutput.BaseStream.CopyTo(data);
        process.WaitForExit();
        string report = errors.GetAwaiter().GetResult();
        if (process.ExitCode != 0) throw new CompilationException(FormatReport(report.Trim()));
        return data.ToArray();
    }
    static string FormatReport(string report)
    {
        try
        {
            using var document = JsonDocument.Parse(report);
            if (document.RootElement.ValueKind != JsonValueKind.Object) return report;
            foreach (string key in new[] { "formatted", "error" })
                if (document.RootElement.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.String &&
                    value.GetString() is string text && !string.IsNullOrWhiteSpace(text)) return text.TrimEnd();
        }
        catch (JsonException) { }
        return report;
    }
}
internal static class Program
{
    static int Main(string[] args)
    {
        try
        {
            bool experimentalDecorators = args.Contains("--experimentalDecorators");
            args = args.Where(arg => arg != "--experimentalDecorators").ToArray();
            string project = null;
            string backend = "il", mlirOutput = null, mlirPipeline = null;
            var positional = new List<string>();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "--backend")
                {
                    if (++i == args.Length || args[i] is not ("il" or "mlir"))
                        throw new CompilationException("--backend requires il or mlir");
                    backend = args[i];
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
                else if (args[i] is "--project" or "-p")
                {
                    if (project != null || ++i == args.Length || args[i].Length == 0 || args[i].StartsWith('-'))
                        throw new CompilationException("--project requires one config file or directory");
                    project = args[i];
                }
                else positional.Add(args[i]);
            }
            args = positional.ToArray();
            if (args.Length != 2) { Console.Error.WriteLine("Usage: tsnetc [--backend il|mlir] [--emit-mlir FILE] [--mlir-pipeline PASSES] [--project TSCONFIG] [--experimentalDecorators] INPUT.ts OUTPUT.dll"); return 2; }
            if (backend != "mlir" && mlirOutput != null) throw new CompilationException("--emit-mlir requires --backend mlir");
            if (backend != "mlir" && mlirPipeline != null) throw new CompilationException("--mlir-pipeline requires --backend mlir");
            if (mlirOutput != null && (Path.GetFullPath(mlirOutput).Equals(Path.GetFullPath(args[0]), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal) ||
                Path.GetFullPath(mlirOutput).Equals(Path.GetFullPath(args[1]), OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal)))
                throw new CompilationException("--emit-mlir must differ from the input source and output assembly");
            var compiler = Compiler.create(args[0]);
            CompilerFunctions.import_frontend(args[0], compiler, experimentalDecorators, project);
            if (backend == "mlir") MlirFrontend.Compile(args[1], compiler, mlirOutput, mlirPipeline ?? Tsnet.Mlir.MlirSession.DefaultPipeline);
            else CompilerFunctions.emit_assembly(args[1], compiler);
            return 0;
        }
        catch (Exception error) { Console.Error.WriteLine("tsnetc: " + error.Message); return 1; }
    }
}
