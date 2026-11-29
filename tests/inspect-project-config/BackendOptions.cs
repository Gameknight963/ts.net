using System.Diagnostics;
using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;

static class BackendOptions
{
    public static void Check()
    {
        string root = Directory.GetCurrentDirectory();
        string compilerDirectory = Path.Combine(root, "compiler/bin/Release/net10.0");
        string compiler = Path.Combine(compilerDirectory, "tsnetc.dll");
        Require(File.ReadAllBytes(Path.Combine(compilerDirectory, "LLVM-LICENSE.txt")).AsSpan().SequenceEqual(
            File.ReadAllBytes(Path.Combine(root, "backend/mlir/native/LLVM-LICENSE.txt"))), "Compiler package omitted or changed the LLVM license");
        string directory = Path.Combine(root, "artifacts/backend-options");
        Directory.CreateDirectory(directory);
        string input = Path.Combine(directory, "input.ts");
        File.WriteAllText(input, """
            class Counter {
                value = 3;
                read(): number { return this.value; }
            }
            function compute(n: number): number {
                const counter = new Counter();
                let result = 0;
                for (let i = 0; i < n; i++) result += counter.read();
                return result;
            }
            console.log(compute(10));
            """);
        File.Copy(Path.Combine(root, "runtime/bin/Release/net10.0/Tsnet.Runtime.dll"), Path.Combine(directory, "Tsnet.Runtime.dll"), true);
        File.WriteAllText(Path.Combine(directory, "App.runtimeconfig.json"),
            """{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}""");
        string output = Path.Combine(directory, "App.dll");

        var help = Execute(compiler, "--help");
        Require(help.Code == 0 && help.Output.Contains("mlir (default)") && help.Output.Contains("--no-optimize"), "Missing backend help");
        var generated = new Dictionary<string, string>();
        foreach (var (name, options, mlir) in new (string, string[], bool)[] {
            ("default", [], true), ("explicit MLIR", ["--backend", "mlir"], true),
            ("unoptimized", ["--no-optimize"], true),
            ("empty pipeline", ["--mlir-pipeline", "builtin.module()"], true),
            ("legacy IL", ["--backend", "il"], false)
        }) {
            var build = Execute(compiler, [..options, input, output]);
            Require(build.Code == 0, $"{name} compilation failed: {build.Error}");
            using (var stream = File.OpenRead(output))
            using (var pe = new PEReader(stream)) {
                var metadata = pe.GetMetadataReader();
                bool hasMlirEntry = metadata.MethodDefinitions.Any(handle =>
                    metadata.GetString(metadata.GetMethodDefinition(handle).Name) == "__tsnet_initialize");
                Require(hasMlirEntry == mlir, $"{name} selected the wrong backend");
                generated[name] = string.Join("|", metadata.MethodDefinitions.Select(handle => {
                    var method = metadata.GetMethodDefinition(handle);
                    return metadata.GetString(method.Name) + ":" + (method.RelativeVirtualAddress == 0 ? "" :
                        Convert.ToHexString(pe.GetMethodBody(method.RelativeVirtualAddress).GetILBytes()!));
                }));
            }
            var run = Execute(output);
            Require(run.Code == 0 && run.Output == "30\n" && run.Error == "", $"{name} produced different output: {run}");
        }
        Require(generated["default"] == generated["explicit MLIR"], "Default and explicit MLIR generated different code");
        Require(generated["unoptimized"] == generated["empty pipeline"], "No-optimize did not select the empty pass pipeline");
        Require(generated["default"] != generated["unoptimized"], "Fixture did not exercise optimization");

        Reject("--no-optimize requires --backend mlir", "--backend", "il", "--no-optimize");
        Reject("--no-optimize cannot be combined", "--no-optimize", "--mlir-pipeline", "builtin.module()");

        // An isolated compiler without the bridge must still compile through IL.
        // Copy files rather than linking: the test must not change installed binaries.
        string isolated = Path.Combine(directory, "without-bridge");
        Directory.CreateDirectory(isolated);
        foreach (string name in new[] { "tsnet_mlir.dll", "libtsnet_mlir.so", "libtsnet_mlir.dylib" })
            File.Delete(Path.Combine(isolated, name));
        foreach (string path in Directory.GetFiles(compilerDirectory)) {
            string name = Path.GetFileName(path);
            if (name is "tsnet_mlir.dll" or "libtsnet_mlir.so" or "libtsnet_mlir.dylib") continue;
            File.Copy(path, Path.Combine(isolated, name), true);
        }
        string isolatedCompiler = Path.Combine(isolated, "tsnetc.dll");
        File.WriteAllText(output, "sentinel");
        var missing = Execute(isolatedCompiler, input, output);
        Require(missing.Code != 0 && missing.Error.Contains("native MLIR bridge was not found") &&
            missing.Error.Contains("--backend il"), "Missing bridge did not give an actionable error: " + missing.Error);
        Require(File.ReadAllText(output) == "sentinel", "Missing bridge overwrote output");
        Require(Execute(isolatedCompiler, "--backend", "il", input, output).Code == 0, "IL unexpectedly requires the native bridge");
        Require(Execute(output).Output == "30\n", "Isolated IL output changed");
        Console.WriteLine("PASS default MLIR, unoptimized MLIR, explicit IL, option conflicts and missing-bridge fallback");

        void Reject(string message, params string[] options) {
            File.WriteAllText(output, "sentinel");
            var result = Execute(compiler, [..options, input, output]);
            Require(result.Code != 0 && result.Error.Contains(message), "Expected option rejection: " + message);
            Require(File.ReadAllText(output) == "sentinel", "Rejected options overwrote output");
        }
    }

    static void Require(bool condition, string message) {
        if (!condition) throw new InvalidOperationException(message);
    }

    static (int Code, string Output, string Error) Execute(string assembly, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") {
            UseShellExecute = false, CreateNoWindow = true,
            RedirectStandardOutput = true, RedirectStandardError = true
        };
        start.ArgumentList.Add(assembly);
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Cannot start dotnet");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(120_000)) {
            process.Kill(true); process.WaitForExit();
            throw new TimeoutException("Timed out: " + assembly);
        }
        return (process.ExitCode, stdout.GetAwaiter().GetResult().Replace("\r\n", "\n"),
            stderr.GetAwaiter().GetResult().Replace("\r\n", "\n"));
    }
}
