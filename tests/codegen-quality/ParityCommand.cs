using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;

// Correctness checks only. This command does not run or alter timing checks.
static class ParityCommand
{
    sealed record Child(string[] Command, int ExitCode, bool TimedOut, string Stdout, string Stderr);
    sealed record Excluded(string Source, string Reason);
    sealed record Fixture(string Source, string Sha256);
    sealed record BinaryStamp(string Sha256, long Length, DateTime Modified);
    sealed record Result(Fixture Fixture, string Status, Child ReferenceBuild, Child? Reference,
        Child? Compile, Child? Execution, string? IlStatus = null, Child? IlCompile = null, Child? IlExecution = null);
    sealed record Report(int Version, string Backend, string Compiler, string CompilerSha256,
        string RuntimeSha256, string NodeVersion, string TypeScriptVersion, string OutputProtocol,
        Fixture[] Selected, Excluded[] Excluded, Dictionary<string, string> CompilerFiles, List<Result> Results,
        string Status = "RUNNING", string? Error = null,
        string SourceProtocol = "Entry files are checked for edits; imported source dependencies must remain unchanged and are not hashed.");
    static readonly UTF8Encoding Utf8 = new(false, true);
    const string Protocol = "UTF-8 stdout and stderr compared separately; only CRLF is normalized to LF. No trimming.";

    internal static int Run(string[] args)
    {
        if (args.SequenceEqual(new[] { "--self-test" })) { SelfTest(); return 0; }
        string root = QualityCommand.FindRoot(), backend = "mlir";
        string compiler = Path.Combine(root, "compiler/bin/Release/net10.0/tsnetc.dll");
        string runtime = Path.Combine(root, "runtime/bin/Release/net10.0/Tsnet.Runtime.dll");
        string? typescript = null;
        int skip = 0, take = int.MaxValue;
        bool diagnoseIl = false;
        var requested = new List<string>();
        for (int i = 0; i < args.Length; i++) {
            string Value() => ++i < args.Length ? args[i] : throw new ArgumentException($"Missing value for {args[i - 1]}");
            switch (args[i]) {
                case "--case": requested.Add(Value()); break;
                case "--skip": skip = int.Parse(Value()); break;
                case "--take": take = int.Parse(Value()); break;
                case "--backend": backend = Value(); break;
                case "--compiler": compiler = Path.GetFullPath(Value()); break;
                case "--runtime": runtime = Path.GetFullPath(Value()); break;
                case "--typescript": typescript = Path.GetFullPath(Value()); break;
                case "--diagnose-il": diagnoseIl = true; break;
                default: throw new ArgumentException($"Unknown parity option: {args[i]}");
            }
        }
        if (backend is not ("mlir" or "il")) throw new ArgumentException("Backend must be mlir or il");
        var excluded = new List<Excluded>();
        var catalog = Catalog(File.ReadAllText(Path.Combine(root, "scripts/test.ps1")), false, excluded)
            .Concat(Catalog(File.ReadAllText(Path.Combine(root, "scripts/test-mlir-frontend.ps1")), true, excluded))
            .Distinct(StringComparer.Ordinal).ToArray();
        CheckSources(root, catalog);
        string[] selected = Select(catalog, requested, skip, take);
        string compilerHash = Digest(compiler), runtimeHash = Digest(runtime);
        var dependencies = Directory.GetFiles(Path.GetDirectoryName(compiler)!)
            .Where(p => Path.GetExtension(p) is ".dll" or ".exe" or ".json")
            .ToDictionary(p => p, p => new BinaryStamp(Digest(p), new FileInfo(p).Length, File.GetLastWriteTimeUtc(p)));
        string tsc = FindTypeScript(typescript);
        Console.OutputEncoding = Utf8;
        string directory = Path.Combine(root, "artifacts/backend-parity", DateTime.UtcNow.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N")[..6]);
        Directory.CreateDirectory(directory);
        File.Copy(runtime, Path.Combine(directory, "Tsnet.Runtime.dll"));
        string config = "{\"runtimeOptions\":{\"tfm\":\"net10.0\",\"framework\":{\"name\":\"Microsoft.NETCore.App\",\"version\":\"10.0.0\"}}}";
        var report = new Report(1, backend, compiler, compilerHash, runtimeHash,
            ToolVersion(root, ["node", "--version"]), ToolVersion(root, ["node", tsc, "--version"]), Protocol,
            selected.Select(s => new Fixture(s, Digest(Path.Combine(root, s)))).ToArray(), excluded.ToArray(),
            dependencies.ToDictionary(p => Path.GetFileName(p.Key), p => p.Value.Sha256), []);
        string reportPath = Path.Combine(directory, "report.json");
        void Save() => File.WriteAllText(reportPath, QualityJson.Write(report), Utf8);
        void CheckBinaries() {
            if (Digest(compiler) != compilerHash || Digest(runtime) != runtimeHash)
                throw new InvalidOperationException($"Compiler/runtime changed during parity checks. Partial report: {reportPath}");
            foreach (string path in dependencies.Keys.ToArray()) {
                var file = new FileInfo(path); var before = dependencies[path];
                if (file.Exists && file.Length == before.Length && file.LastWriteTimeUtc == before.Modified) continue;
                if (!file.Exists || Digest(path) != before.Sha256)
                    throw new InvalidOperationException($"Compiler dependency changed during parity checks: {path}");
                dependencies[path] = before with { Length = file.Length, Modified = file.LastWriteTimeUtc };
            }
        }
        void CheckSource(Fixture fixture) {
            if (Digest(Path.Combine(root, fixture.Source)) != fixture.Sha256)
                throw new InvalidOperationException($"Fixture changed during parity checks: {fixture.Source}");
        }
        Save();
        Console.WriteLine($"Report: {reportPath}");
        try {
        foreach (var fixture in report.Selected) {
            CheckBinaries(); CheckSource(fixture);
            string name = Path.GetFileNameWithoutExtension(fixture.Source);
            string id = report.Results.Count.ToString("D4") + "-" + name;
            string nodeDirectory = Path.Combine(directory, id, "node");
            Directory.CreateDirectory(nodeDirectory);
            bool esm = name == "delete-modules";
            var referenceArgs = new List<string> { "node", tsc, fixture.Source, "--strict", "--skipDefaultLibCheck", "--lib", "esnext,dom",
                "--target", name.StartsWith("regex-", StringComparison.Ordinal) ? "esnext" : "es2022", "--module", esm ? "es2022" : "commonjs", "--rootDir", root, "--outDir", nodeDirectory };
            if (name == "legacy-decorators") referenceArgs.Add("--experimentalDecorators");
            if (name == "export-assignment-interop") referenceArgs.Add("--esModuleInterop");
            bool sourceMap = name.StartsWith("stack-location", StringComparison.Ordinal) || name == "mlir-number-pair-callbacks";
            if (sourceMap) referenceArgs.Add("--sourceMap");
            var referenceBuild = Execute(root, referenceArgs.ToArray(), 30);
            Child? reference = null, compile = null, execution = null, ilCompile = null, ilExecution = null;
            string? ilStatus = null;
            string status = "REFERENCE_ERROR";
            string[] CompilerCommand(string mode, string assembly) =>
                new[] { "dotnet", compiler, "--backend", mode }.Concat(name == "legacy-decorators" ? new[] { "--experimentalDecorators" } : [])
                    .Concat([fixture.Source, assembly]).ToArray();
            if (Succeeded(referenceBuild)) {
                File.WriteAllText(Path.Combine(nodeDirectory, "package.json"), esm ? "{\"type\":\"module\"}" : "{\"type\":\"commonjs\"}", Utf8);
                var nodeArgs = new List<string> { "node" };
                if (sourceMap) nodeArgs.Add("--enable-source-maps");
                if (name == "script-global-this") nodeArgs.Add("tests/run-script.cjs");
                nodeArgs.Add(Path.Combine(nodeDirectory, Path.ChangeExtension(fixture.Source, ".js")));
                reference = Execute(root, nodeArgs.ToArray(), 15);
                if (Succeeded(reference)) {
                    string assembly = Path.Combine(directory, "App-" + id + ".dll");
                    File.WriteAllText(Path.ChangeExtension(assembly, ".runtimeconfig.json"), config, Utf8);
                    compile = Execute(root, CompilerCommand(backend, assembly), 30);
                    if (Succeeded(compile)) execution = Execute(root, ["dotnet", assembly], 15);
                    status = Verdict(referenceBuild, reference, compile, execution);
                    if (status != "PASS" && backend == "mlir" && diagnoseIl) {
                        string il = Path.Combine(directory, "IL-" + id + ".dll");
                        File.WriteAllText(Path.ChangeExtension(il, ".runtimeconfig.json"), config, Utf8);
                        ilCompile = Execute(root, CompilerCommand("il", il), 30);
                        if (Succeeded(ilCompile)) ilExecution = Execute(root, ["dotnet", il], 15);
                        ilStatus = Verdict(referenceBuild, reference, ilCompile, ilExecution);
                    }
                }
            }
            report.Results.Add(new(fixture, status, referenceBuild, reference, compile, execution, ilStatus, ilCompile, ilExecution));
            CheckBinaries(); CheckSource(fixture);
            if (status != "PASS") Console.WriteLine($"{status} {fixture.Source}" + (ilStatus is null ? "" : $" (IL diagnostic: {ilStatus})"));
            if (report.Results.Count % 10 == 0 || status != "PASS" || report.Results.Count == selected.Length) {
                Save(); Console.WriteLine($"{report.Results.Count}/{selected.Length}: {report.Results.Count(r => r.Status == "PASS")} passed");
            }
        }
        report = report with { Status = "COMPLETE" }; Save();
        }
        catch (Exception error) { report = report with { Status = "ERROR", Error = error.Message }; Save(); throw; }
        return report.Results.All(r => r.Status == "PASS") ? 0 : 1;
    }

    static bool Succeeded(Child child) => !child.TimedOut && child.ExitCode == 0;
    static string Verdict(Child referenceBuild, Child? reference, Child? compile, Child? execution)
    {
        if (!Succeeded(referenceBuild) || reference is null || !Succeeded(reference)) return "REFERENCE_ERROR";
        if (compile is null || !Succeeded(compile)) return compile?.TimedOut == true ? "COMPILE_TIMEOUT" : "COMPILE_ERROR";
        if (execution is null || !Succeeded(execution)) return execution?.TimedOut == true ? "RUN_TIMEOUT" : "RUN_ERROR";
        return Normalize(reference.Stdout) == Normalize(execution.Stdout) && Normalize(reference.Stderr) == Normalize(execution.Stderr) ? "PASS" : "MISMATCH";
    }
    static string Normalize(string text) => text.Replace("\r\n", "\n", StringComparison.Ordinal);
    static string Digest(string file) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(file)));
    static string ToolVersion(string root, string[] command) {
        var result = Execute(root, command, 15);
        if (!Succeeded(result)) throw new InvalidOperationException(QualityJson.Write(result));
        return result.Stdout.Trim();
    }
    static Child Execute(string root, string[] command, int seconds)
    {
        // Inherit the UTF-8 console. CreateNoWindow gives Windows CLR programs
        // a legacy code page even when our redirected pipe reader is UTF-8.
        var start = new ProcessStartInfo(command[0]) { WorkingDirectory = root, UseShellExecute = false,
            CreateNoWindow = false, WindowStyle = ProcessWindowStyle.Hidden, RedirectStandardOutput = true,
            RedirectStandardError = true, StandardOutputEncoding = Utf8, StandardErrorEncoding = Utf8 };
        foreach (string arg in command.Skip(1)) start.ArgumentList.Add(arg);
        using var process = Process.Start(start) ?? throw new IOException($"Cannot start {command[0]}");
        var stdout = process.StandardOutput.ReadToEndAsync(); var stderr = process.StandardError.ReadToEndAsync();
        bool timeout = !process.WaitForExit(seconds * 1000);
        if (timeout) {
            try { process.Kill(entireProcessTree: true); } catch (InvalidOperationException) when (process.HasExited) { }
            process.WaitForExit(5000);
        }
        if (!Task.WaitAll([stdout, stderr], TimeSpan.FromSeconds(5)))
            return new(command, -1, true, "", "Output pipes did not close before the cleanup deadline");
        return new(command, timeout ? -1 : process.ExitCode, timeout, stdout.Result, stderr.Result);
    }

    static string[] Catalog(string script, bool names, List<Excluded> excluded)
    {
        var match = Regex.Match(script, @"foreach\s*\(\s*\$fixture\s+in\s+@\(([^)]*)\)\s*\)");
        if (!match.Success) throw new InvalidDataException("Missing positive fixture catalog");
        string entries = match.Groups[1].Value;
        if (Regex.Replace(entries, "'[^']*'", "").Trim(' ', '\t', '\r', '\n', ',').Length != 0)
            throw new InvalidDataException("Fixture catalog must contain literal names");
        var paths = new List<string>();
        foreach (Match item in Regex.Matches(entries, "'([^']*)'")) {
            string path = names ? "tests/" + item.Groups[1].Value + ".ts" : item.Groups[1].Value;
            if (path.StartsWith("artifacts/", StringComparison.Ordinal)) { excluded.Add(new(path, "Generated fixture requires setup/server from scripts/test.ps1")); continue; }
            if (!(path.StartsWith("tests/", StringComparison.Ordinal) || path.StartsWith("examples/", StringComparison.Ordinal)) || path.Contains("..", StringComparison.Ordinal))
                throw new InvalidDataException($"Unsupported fixture path: {path}");
            paths.Add(path);
        }
        if (paths.Count == 0) throw new InvalidDataException("Empty fixture catalog");
        return paths.ToArray();
    }
    static string[] Select(string[] catalog, List<string> requested, int skip, int take)
    {
        if (skip < 0 || take < 1) throw new ArgumentException("Skip must be nonnegative and take must be positive");
        var selected = requested.Count == 0 ? catalog.ToList() : new List<string>();
        foreach (string name in requested) {
            string[] matches = catalog.Where(s => s == name.Replace('\\', '/') || Path.GetFileNameWithoutExtension(s) == name).ToArray();
            if (matches.Length != 1) throw new ArgumentException($"Case must match exactly one fixture: {name}");
            if (!selected.Contains(matches[0], StringComparer.Ordinal)) selected.Add(matches[0]);
        }
        string[] result = selected.Skip(skip).Take(take).ToArray();
        if (result.Length == 0) throw new ArgumentException("No parity fixtures selected");
        return result;
    }
    static void CheckSources(string root, string[] catalog)
    {
        foreach (string source in catalog)
            if (!File.Exists(Path.Combine(root, source))) throw new FileNotFoundException("Missing parity fixture", source);
    }
    static string FindTypeScript(string? supplied)
    {
        var candidates = supplied is null ? (Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)
            .SelectMany(p => new[] { Path.Combine(p, "tsc"), Path.Combine(p, "tsc.cmd") }) : new[] { supplied };
        foreach (string candidate in candidates) {
            if (!File.Exists(candidate)) continue;
            string path = new FileInfo(candidate).ResolveLinkTarget(true)?.FullName ?? Path.GetFullPath(candidate);
            string cli = Path.Combine(Path.GetDirectoryName(path)!, "node_modules/typescript/bin/tsc");
            if (File.Exists(cli)) return cli;
            if (path.EndsWith(".cmd", StringComparison.OrdinalIgnoreCase) || File.ReadLines(path).FirstOrDefault()?.StartsWith("#!/bin/sh", StringComparison.Ordinal) == true)
                continue;
            return path;
        }
        throw new FileNotFoundException("Cannot find TypeScript's CLI; pass --typescript PATH to its bin/tsc JavaScript file");
    }

    internal static void SelfTest()
    {
        var ok = new Child([], 0, false, "value\n", "");
        void Require(bool value) { if (!value) throw new Exception("Parity self-test failed"); }
        Require(Verdict(ok, ok, ok, ok) == "PASS");
        Require(Verdict(ok, ok, ok, ok with { Stdout = "value\r\n" }) == "PASS");
        Require(Verdict(ok, ok, ok, ok with { Stdout = "value" }) == "MISMATCH");
        Require(Verdict(ok, ok, ok, ok with { Stderr = "warning" }) == "MISMATCH");
        Require(Verdict(ok, ok with { ExitCode = 1 }, ok, ok) == "REFERENCE_ERROR");
        Require(Verdict(ok with { ExitCode = 1 }, ok, ok, ok) == "REFERENCE_ERROR");
        Require(Verdict(ok, ok with { TimedOut = true }, ok, ok) == "REFERENCE_ERROR");
        Require(Verdict(ok, ok, ok with { ExitCode = 1 }, ok) == "COMPILE_ERROR");
        Require(Verdict(ok, ok, ok, ok with { ExitCode = 1 }) == "RUN_ERROR");
        Require(Verdict(ok, ok, ok with { TimedOut = true }, null) == "COMPILE_TIMEOUT");
        Require(Verdict(ok, ok, ok, ok with { TimedOut = true }) == "RUN_TIMEOUT");
        var excluded = new List<Excluded>();
        string[] catalog = Catalog("foreach ($fixture in @('artifacts/generated.ts','tests/a.ts','tests/a.ts'))", false, excluded).Distinct().ToArray();
        Require(catalog.SequenceEqual(new[] { "tests/a.ts" }) && excluded.Count == 1);
        Require(Select(catalog, ["a", "a"], 0, 1).Length == 1);
        foreach (Action reject in new Action[] { () => Select(catalog, ["missing"], 0, 1), () => Select(catalog, [], -1, 1),
            () => Select(catalog, [], 0, 0), () => Select(catalog, [], 1, 1),
            () => Select(["tests/a.ts", "tests/nested/a.ts"], ["a"], 0, 1) }) {
            try { reject(); throw new Exception("Invalid parity selection was accepted"); } catch (ArgumentException) { }
        }
        try { CheckSources(QualityCommand.FindRoot(), ["tests/__missing_parity_" + Guid.NewGuid().ToString("N") + ".ts"]); throw new Exception("Missing fixture accepted"); }
        catch (FileNotFoundException) { }
        Console.WriteLine("PASS parity verdicts, exact output comparison, catalogs and selection errors");
    }
}
