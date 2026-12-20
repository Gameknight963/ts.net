using System.Globalization;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;

static class QualityCommand
{
    internal static void Help() => Console.WriteLine("""
        Code generation acceptance checks

        dotnet run --project tests/codegen-quality -c Release -- check [OPTIONS]
        dotnet run --project tests/codegen-quality -c Release -- self-test
        dotnet run --project tests/codegen-quality -c Release -- parity [--case NAME] [--skip N] [--take N]

        Parity compares checked-in positive fixtures with Node using existing Release
        binaries. Options: --backend mlir|il, --compiler PATH, --runtime PATH,
        --typescript PATH, --diagnose-il. Generated server fixtures are reported as
        excluded. Run parity --self-test for its output and selection checks.

        --case NAME             Select a registered workload (repeatable)
        --backend mlir|il       Compiler backend (default: mlir)
        --no-dynamic            Compile with the typed-only MLIR path
        --compare-backend NAME  Require execution time no worse than the other backend
        --skip-build            Use existing compiler/runtime Release builds
        --compiler PATH         Use a different compiler assembly
        --runtime PATH          Use a different runtime assembly
        --processes N           Fresh processes per variant (minimum/default: 3)
        --compare REPORT        Compare with an unchanged baseline protocol
        --require-improvement   Require a clear runtime win without regressions
        --inspect               Save separate JIT-disassembly runs after timing

        Reports and generated assemblies go under artifacts/codegen-quality.
        Exit 0: pass; 1: failed/inconclusive check; 2: build, result or protocol error.
        With --require-improvement the exit code reflects progress; overall targets
        are reported separately and may still fail. When --compare-backend is set,
        losing to that backend or an inconclusive comparison still blocks a pass.
        """);

    sealed record Options(HashSet<string> Cases, bool SkipBuild, string? Compiler, string? Runtime,
        int Processes, string? Compare, bool RequireImprovement, bool Inspect, string Backend,
        string? OtherBackend, bool NoDynamic)
    {
        internal static Options Parse(string[] args)
        {
            var cases = new HashSet<string>(StringComparer.Ordinal);
            bool skip = false, improve = false, inspect = false, noDynamic = false;
            string? compiler = null, runtime = null, compare = null;
            int processes = 3;
            string backend = "mlir";
            string? otherBackend = null;
            for (int i = 0; i < args.Length; i++) {
                string Value() => ++i < args.Length ? args[i] : throw new ArgumentException($"Missing value for {args[i - 1]}");
                switch (args[i]) {
                    case "--no-dynamic": noDynamic = true; break;
                    case "--case": cases.Add(Value()); break;
                    case "--skip-build": skip = true; break;
                    case "--compiler": compiler = Path.GetFullPath(Value()); break;
                    case "--runtime": runtime = Path.GetFullPath(Value()); break;
                    case "--backend": backend = Value(); if (backend is not ("il" or "mlir")) throw new ArgumentException("Backend must be il or mlir"); break;
                    case "--compare-backend": otherBackend = Value(); break;
                    case "--compare": compare = Path.GetFullPath(Value()); break;
                    case "--processes":
                        if (!int.TryParse(Value(), out processes)) throw new ArgumentException("Invalid process count");
                        break;
                    case "--require-improvement": improve = true; break;
                    case "--inspect": inspect = true; break;
                    default: throw new ArgumentException($"Unknown option: {args[i]}");
                }
            }
            if (processes < 3) throw new ArgumentException("At least three fresh processes are required");
            if (improve && compare is null) throw new ArgumentException("--require-improvement requires --compare");
            if (otherBackend is not null && (otherBackend is not ("il" or "mlir") || otherBackend == backend))
                throw new ArgumentException("--compare-backend must select a different backend: il or mlir");
            if (noDynamic && (backend != "mlir" || otherBackend != null))
                throw new ArgumentException("--no-dynamic requires MLIR without an alternate backend");
            return new(cases, skip, compiler, runtime, processes, compare, improve, inspect, backend, otherBackend, noDynamic);
        }
    }

    internal static int Run(string[] args)
    {
        if (args.Contains("--help")) { Help(); return 0; }
        var report = new QualityReport();
        string? reportPath = null;
        void Save() { if (reportPath is not null) File.WriteAllText(reportPath, QualityJson.Write(report)); }
        try {
            var options = Options.Parse(args);
            report.CompilerBackend = options.Backend;
            report.OtherCompilerBackend = options.OtherBackend;
            report.NoDynamic = options.NoDynamic;
            string root = FindRoot(), fixtures = Path.Combine(root, "tests/codegen-quality");
            string runner = typeof(Program).Assembly.Location;
            if (typeof(Program).Assembly.GetCustomAttribute<AssemblyConfigurationAttribute>()?.Configuration != "Release")
                throw new InvalidOperationException("Run acceptance checks with -c Release");
            var contracts = QualityJson.Read<ContractFile>(File.ReadAllText(Path.Combine(fixtures, "contracts.json")));
            ValidateContracts(contracts);
            if (options.Cases.Any(name => !contracts.Cases.Any(c => c.Name == name)))
                throw new ArgumentException("Unknown case; use --help to list the supported cases");
            var cases = contracts.Cases.Where(c => options.Cases.Count == 0 || options.Cases.Contains(c.Name)).ToArray();
            string stamp = DateTime.UtcNow.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture) + "-" + Guid.NewGuid().ToString("N")[..6];
            string output = Path.Combine(root, "artifacts/codegen-quality", stamp);
            Directory.CreateDirectory(output);
            reportPath = Path.Combine(output, "report.json");
            Console.WriteLine($"Report: {reportPath}");
            Save();

            string config = Path.Combine(output, "NuGet.Config");
            File.WriteAllText(config, "<configuration><packageSources><clear /></packageSources></configuration>");
            if (!options.SkipBuild) {
                // The runner was already built by dotnet run. Do not rebuild a running executable.
                if (options.Compiler is null) Build("compiler");
                if (options.Runtime is null) Build("runtime");
            }
            void Build(string project) => report.Commands.Add(QualityProcess.Checked(root,
                ["dotnet", "build", Path.Combine(root, project), "-c", "Release", "--configfile", config,
                 "-p:UseSharedCompilation=false", "--nologo", "-v", "quiet"]));

            string compiler = options.Compiler ?? Path.Combine(root, "compiler/bin/Release/net10.0/tsnetc.dll");
            string runtime = options.Runtime ?? Path.Combine(root, "runtime/bin/Release/net10.0/Tsnet.Runtime.dll");
            report.CompilerSha256 = Digest(compiler);
            report.RuntimeSha256 = Digest(runtime);
            void CheckBinaries() {
                if (Digest(compiler) != report.CompilerSha256 || Digest(runtime) != report.RuntimeSha256)
                    throw new InvalidOperationException("Compiler/runtime changed during acceptance checks; take a fresh run");
            }
            string[] tsc = OperatingSystem.IsWindows() ? ["cmd.exe", "/c", "tsc.cmd"] : ["tsc"];
            var sources = Directory.EnumerateFiles(fixtures).Where(p => p.EndsWith(".cs", StringComparison.Ordinal)
                || p.EndsWith(".csproj", StringComparison.Ordinal) || Path.GetFileName(p) == "contracts.json")
                .Order(StringComparer.Ordinal).ToDictionary(p => Path.GetFileName(p), Digest, StringComparer.Ordinal);
            report.Controls = new(sources, Digest(runner), options.Processes, new() {
                ["dotnet"] = QualityProcess.Checked(root, ["dotnet", "--info"]).Stdout.Trim(),
                ["node"] = QualityProcess.Checked(root, ["node", "--version"]).Stdout.Trim(),
                ["typescript"] = QualityProcess.Checked(root, [.. tsc, "--version"]).Stdout.Trim()
            }, new(Environment.MachineName, RuntimeInformation.OSDescription, RuntimeInformation.ProcessArchitecture.ToString()));
            var baseline = options.Compare is null ? null : QualityJson.Read<QualityReport>(File.ReadAllText(options.Compare));
            if (baseline is not null) QualityChecks.ValidateBaseline(report, baseline);
            // Refuse a changed/missing workload before spending time on measurements.
            foreach (var contract in cases) {
                var entry = new CaseResult(contract, Digest(Path.Combine(fixtures, contract.Name + ".ts")));
                report.Cases.Add(contract.Name, entry);
                if (baseline is not null) {
                    if (!baseline.Cases.TryGetValue(contract.Name, out var previous))
                        throw new InvalidDataException($"Missing baseline fixture: {contract.Name}");
                    QualityChecks.ValidateFixture(entry, previous);
                }
            }
            Save();

            foreach (var contract in cases) {
                CheckBinaries();
                var entry = report.Cases[contract.Name];
                string target = Path.Combine(output, contract.Name), nodeDirectory = Path.Combine(target, "node");
                Directory.CreateDirectory(nodeDirectory);
                string source = Path.Combine(fixtures, contract.Name + ".ts"), app = Path.Combine(target, "App.dll");
                string[] compileCommand = options.NoDynamic
                    ? ["dotnet", compiler, "--backend", options.Backend, "--no-dynamic", source, app]
                    : ["dotnet", compiler, "--backend", options.Backend, source, app];
                entry.Compilation = QualityProcess.Checked(root, compileCommand);
                File.Copy(runtime, Path.Combine(target, "Tsnet.Runtime.dll"), overwrite: true);
                File.WriteAllText(Path.Combine(target, "App.runtimeconfig.json"),
                    """{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}""");
                entry.Transpilation = QualityProcess.Checked(root,
                    [.. tsc, "--strict", "--target", "es2022", "--module", "commonjs", "--outDir", nodeDirectory, source]);
                File.WriteAllText(Path.Combine(nodeDirectory, "package.json"), """{"type":"commonjs"}""");
                string node = Path.Combine(nodeDirectory, contract.Name + ".js");
                var generatedResult = QualityProcess.Checked(root, ["dotnet", app]);
                var nodeResult = QualityProcess.Checked(root, ["node", node]);
                if (generatedResult.Stdout.Trim() != nodeResult.Stdout.Trim() ||
                    nodeResult.Stdout.Trim() != contract.Result.ToString("R", CultureInfo.InvariantCulture))
                    throw new InvalidDataException($"{contract.Name}: standalone result differs from Node or contract");
                entry.Correctness = new(generatedResult, nodeResult);
                string? otherApp = null;
                if (options.OtherBackend is not null) {
                    string otherDirectory = Path.Combine(target, options.OtherBackend);
                    Directory.CreateDirectory(otherDirectory);
                    otherApp = Path.Combine(otherDirectory, "App.dll");
                    report.Commands.Add(QualityProcess.Checked(root,
                        ["dotnet", compiler, "--backend", options.OtherBackend, source, otherApp]));
                    File.Copy(runtime, Path.Combine(otherDirectory, "Tsnet.Runtime.dll"), overwrite: true);
                    File.Copy(Path.Combine(target, "App.runtimeconfig.json"),
                        Path.Combine(otherDirectory, "App.runtimeconfig.json"), overwrite: true);
                    var otherResult = QualityProcess.Checked(root, ["dotnet", otherApp]);
                    entry.OtherBackendCorrectness = otherResult;
                    if (otherResult.Stdout.Trim() != nodeResult.Stdout.Trim())
                        throw new InvalidDataException($"{contract.Name}: comparison backend result differs from Node");
                    var otherIl = QualityProcess.Checked(root, ["dotnet", runner, "inspect", otherApp]);
                    File.WriteAllText(Path.Combine(otherDirectory, "il.json"), otherIl.Stdout);
                }
                string benchmark = Path.Combine(target, "benchmark.cjs");
                File.WriteAllText(benchmark, NodeHarness(File.ReadAllText(node), contract));
                var inspected = QualityProcess.Checked(root, ["dotnet", runner, "inspect", app]);
                File.WriteAllText(Path.Combine(target, "il.json"), inspected.Stdout);
                using (var il = JsonDocument.Parse(inspected.Stdout)) {
                    if (il.RootElement.GetProperty("methods").GetArrayLength() == 0)
                        throw new InvalidDataException("No work method found for IL inspection");
                }
                var commands = new Dictionary<string, string[]> {
                    ["generated"] = WorkerCommand(runner, app, contract),
                    ["csharp"] = WorkerCommand(runner, "reference", contract),
                    ["node"] = ["node", benchmark]
                };
                if (otherApp is not null) commands.Add("otherBackend", WorkerCommand(runner, otherApp, contract));
                CheckBinaries();
                var random = new Random(7321);
                for (int round = 0; round < options.Processes; round++) {
                    string[] order = commands.Keys.ToArray();
                    random.Shuffle(order);
                    var row = new Dictionary<string, ProcessMeasurement>();
                    foreach (string variant in order) {
                        var process = QualityProcess.Checked(root, commands[variant]);
                        var measured = QualityJson.Read<WorkerResult>(process.Stdout);
                        ValidateMeasurement(measured, contract, variant == "node");
                        row.Add(variant, new(QualityChecks.Median(measured.SamplesMs), measured.SamplesMs,
                            measured.AllocationBytes is null ? null : QualityChecks.Median(measured.AllocationBytes.Select(x => (double)x)), process));
                        string label = variant == "otherBackend" ? options.OtherBackend! : variant;
                        Console.WriteLine(FormattableString.Invariant($"{contract.Name} {round + 1}/{options.Processes} {label}: {row[variant].MedianMs:F3} ms"));
                    }
                    entry.Rounds.Add(new(row["generated"], row["csharp"], row["node"], row.GetValueOrDefault("otherBackend")));
                    Save();
                }
                entry.Quality = QualityChecks.Evaluate(contract, entry.Rounds);
                if (otherApp is not null) entry.BackendComparison = QualityChecks.CompareBackends(entry.Rounds);
                if (baseline is not null) entry.Comparison = QualityChecks.Compare(entry, baseline.Cases[contract.Name]);
                CheckBinaries();
                Save();
            }
            // Profiles cannot overlap accepted timing processes.
            if (options.Inspect) {
                foreach (var contract in cases) {
                    string target = Path.Combine(output, contract.Name);
                    string[] directories = options.OtherBackend is null ? [target] : [target, Path.Combine(target, options.OtherBackend)];
                    foreach (string directory in directories) {
                        string disassembly = Path.Combine(directory, "jit.txt");
                        QualityProcess.Checked(root, WorkerCommand(runner, Path.Combine(directory, "App.dll"), contract),
                            new Dictionary<string, string> { ["DOTNET_JitDisasm"] = "*work_f* *transition_f* *Sum_class_array_* *Write_class_array_*", ["DOTNET_JitStdOutFile"] = disassembly });
                        if (!File.Exists(disassembly) || new FileInfo(disassembly).Length == 0)
                            throw new InvalidDataException("JIT disassembly was not captured");
                    }
                }
            }
            report.TargetStatus = QualityChecks.Combine(report.Cases.Values.Select(c => c.Quality!.Status));
            CheckBinaries();
            if (options.OtherBackend is not null)
                report.BackendStatus = QualityChecks.Combine(report.Cases.Values.Select(c => c.BackendComparison!.Status));
            if (baseline is not null) {
                report.Baseline = options.Compare;
                report.ChangeStatus = QualityChecks.ChangeStatus(report.Cases.Values.Select(c => c.Comparison!));
            }
            report.Status = QualityChecks.AcceptanceStatus(report.TargetStatus.Value, report.ChangeStatus,
                options.RequireImprovement, report.BackendStatus);
            Save();
            Console.WriteLine("\nCase             Status          ts.net ms    C# ms   Node ms   Alloc / C#");
            foreach (var entry in report.Cases.Values.OrderByDescending(c => c.Quality!.Priority)) {
                var q = entry.Quality!;
                Console.WriteLine(FormattableString.Invariant($"{entry.Contract.Name,-16} {Label(q.Status),-14} {q.TimesMs.Generated,10:F3} {q.TimesMs.CSharp,8:F3} {q.TimesMs.Node,9:F3}   {q.Allocations.Generated:F0} / {q.Allocations.CSharp:F0}"));
                if (entry.BackendComparison is {} comparison) {
                    double otherTime = QualityChecks.Median(entry.Rounds.Select(r => r.OtherBackend!.MedianMs));
                    Console.WriteLine(FormattableString.Invariant($"  vs {options.OtherBackend}: {otherTime:F3} ms; {Label(comparison.Status)} (required ratio <= 1; measured {QualityChecks.Median(comparison.Ratios):F3})"));
                }
            }
            Console.WriteLine($"\n{Label(report.Status)}: {reportPath}\nOverall targets: {Label(report.TargetStatus.Value)}");
            if (report.ChangeStatus is { } change) Console.WriteLine($"Runtime improvement without measured regressions: {Label(change)}");
            if (report.BackendStatus is {} backendStatus) Console.WriteLine($"No slower than {options.OtherBackend}: {Label(backendStatus)}");
            return report.Status == CheckStatus.Pass ? 0 : 1;
        } catch (Exception error) {
            report.Status = CheckStatus.Error;
            report.Error = error.ToString();
            Save();
            Console.Error.WriteLine($"ERROR: {error.Message}");
            if (reportPath is not null) Console.Error.WriteLine($"Report: {reportPath}");
            return 2;
        }
    }

    internal static string FindRoot()
    {
        foreach (string start in new[] { Environment.CurrentDirectory, AppContext.BaseDirectory })
            for (var directory = new DirectoryInfo(start); directory is not null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "compiler/Tsnet.Compiler.csproj")) &&
                    File.Exists(Path.Combine(directory.FullName, "tests/codegen-quality/Runner.csproj"))) return directory.FullName;
        throw new DirectoryNotFoundException("Cannot locate the ts.net checkout");
    }

    static string Digest(string path) => Convert.ToHexStringLower(SHA256.HashData(File.ReadAllBytes(path)));
    static string Label(CheckStatus status) => status.ToString().ToUpperInvariant();
    static string[] WorkerCommand(string runner, string assembly, CaseContract contract) =>
        ["dotnet", runner, "measure", assembly, contract.Name, contract.Result.ToString("R", CultureInfo.InvariantCulture), contract.Batch.ToString(CultureInfo.InvariantCulture)];

    internal static void ValidateContracts(ContractFile contracts)
    {
        if (contracts.Cases is not { Length: > 0 } || contracts.Cases.Select(c => c.Name).Distinct().Count() != contracts.Cases.Length ||
            contracts.Cases.Any(c => c.Name is not ("capturefields" or "numbercalls" or "typedstores" or "integerarraycopies" or "bytearrayparameters" or "bytearraywindows" or "arraystores" or "literalrecords" or "recordarrayloops" or "mappedrecordnumbers" or "mixedarrayliterals" or "argumentcalls" or "tokencallbacks" or "copywithin" or "objects" or "escapingobjects" or "classstringwrites" or "classreferencewrites" or "classmethodreads" or "privatemethods" or "indexdispatch" or "inheritedproperties" or "stringconstructors" or "constructors" or "closures" or "callbackcalls" or "mapforeach" or "setforeach" or "maplifecycle" or "promises" or "numericjoin" or "stringswitch") || !double.IsFinite(c.Result) ||
                c.Batch < 1 || !double.IsFinite(c.MaxCSharpTimeRatio) || c.MaxCSharpTimeRatio <= 0 ||
                !double.IsFinite(c.MaxNodeTimeRatio) || c.MaxNodeTimeRatio <= 0 ||
                !double.IsFinite(c.MaxCSharpAllocationRatio) || c.MaxCSharpAllocationRatio <= 0 || c.AllocationSlackBytes < 0))
            throw new InvalidDataException("Invalid quality contracts");
    }

    internal static void ValidateMeasurement(WorkerResult measured, CaseContract contract, bool node)
    {
        if (measured.SamplesMs is not { Length: 7 } || measured.Result != contract.Result ||
            measured.SamplesMs.Any(x => !double.IsFinite(x) || x <= 0)) throw new InvalidDataException("Invalid timing protocol or result");
        if (!node && (measured.AllocationBytes is not { Length: 5 } || measured.AllocationBytes.Any(x => x < 0)))
            throw new InvalidDataException("Invalid allocation protocol");
    }

    internal static string NodeHarness(string source, CaseContract contract)
    {
        string marker = contract.Name == "promises" ? "work().then(value => console.log(value));" : "console.log(work());";
        int index = source.IndexOf(marker, StringComparison.Ordinal);
        if (index < 0 || source.IndexOf(marker, index + marker.Length, StringComparison.Ordinal) >= 0)
            throw new InvalidDataException("Cannot identify the fixture's single final print");
        string invoke = contract.Name == "promises" ? "await work()" : "work()";
        return source.Remove(index, marker.Length) + "\n" + $$"""
            (async () => {
                const expected = {{contract.Result.ToString("R", CultureInfo.InvariantCulture)}}, batch = {{contract.Batch.ToString(CultureInfo.InvariantCulture)}};
                const check = (actual, wanted) => { if (actual !== wanted) throw new Error(`Result ${actual}, expected ${wanted}`); };
                const warm = performance.now();
                while (performance.now() - warm < 1000) check({{invoke}}, expected);
                const samplesMs = [];
                for (let sample = 0; sample < 7; sample++) {
                    let sum = 0;
                    const start = performance.now();
                    for (let i = 0; i < batch; i++) sum += {{invoke}};
                    samplesMs.push((performance.now() - start) / batch);
                    check(sum, expected * batch);
                }
                console.log(JSON.stringify({ samplesMs, result: expected }));
            })().catch(error => { console.error(error); process.exitCode = 1; });
            """;
    }
}
