using System.Text.Json;
using System.Text.Json.Serialization;

enum CheckStatus { Running, Pass, Fail, Inconclusive, Error }

static class QualityJson
{
    internal static readonly JsonSerializerOptions Options = new() {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.SnakeCaseUpper) }
    };

    internal static T Read<T>(string json) where T : class =>
        JsonSerializer.Deserialize<T>(json, Options) ?? throw new InvalidDataException($"Missing {typeof(T).Name}");

    internal static string Write<T>(T value) => JsonSerializer.Serialize(value, Options);
}

sealed record CaseContract(string Name, double Result, int Batch, double MaxCSharpTimeRatio,
    double MaxNodeTimeRatio, double MaxCSharpAllocationRatio, long AllocationSlackBytes);
sealed record ContractFile(int Version, string Description, CaseContract[] Cases);
sealed record ProcessResult(string[] Command, int ExitCode, double WallSeconds, string Stdout, string Stderr);
sealed record WorkerResult(double[] SamplesMs, long[]? AllocationBytes, double Result);
sealed record ProcessMeasurement(double MedianMs, double[] SamplesMs, double? AllocationBytes = null,
    ProcessResult? Process = null);
sealed record MeasurementRound(ProcessMeasurement Generated,
    [property: JsonPropertyName("csharp")] ProcessMeasurement CSharp, ProcessMeasurement Node,
    ProcessMeasurement? OtherBackend = null);
sealed record VariantTimes(double Generated, [property: JsonPropertyName("csharp")] double CSharp, double Node);
sealed record ManagedAllocations(double Generated, [property: JsonPropertyName("csharp")] double CSharp);
sealed record TimeCheck(CheckStatus Status, double[] Ratios, double Limit);
sealed record AllocationCheck(CheckStatus Status, double ActualBytes, double LimitBytes);
sealed record CaseChecks([property: JsonPropertyName("csharpTime")] TimeCheck CSharpTime,
    TimeCheck NodeTime, AllocationCheck Allocations);
sealed record QualityResult(CheckStatus Status, VariantTimes TimesMs, ManagedAllocations Allocations,
    CaseChecks Checks, double Priority);
sealed record ComparisonResult(bool AllocationImproved, bool RuntimeImproved, bool AllocationRegressed,
    bool RuntimeRegressed, string Note);
sealed record CorrectnessResults(ProcessResult Generated, ProcessResult Node);
sealed record MachineIdentity(string Host, string OS, string Architecture);
sealed record ControlIdentity(Dictionary<string, string> Sources, string RunnerAssemblySha256,
    int ProcessCount, Dictionary<string, string> ToolVersions, MachineIdentity Machine);

sealed class CaseResult(CaseContract contract, string sourceSha256)
{
    public CaseContract Contract { get; } = contract;
    public string SourceSha256 { get; } = sourceSha256;
    public List<MeasurementRound> Rounds { get; init; } = [];
    public ProcessResult? Compilation { get; set; }
    public ProcessResult? Transpilation { get; set; }
    public CorrectnessResults? Correctness { get; set; }
    public ProcessResult? OtherBackendCorrectness { get; set; }
    public QualityResult? Quality { get; set; }
    public ComparisonResult? Comparison { get; set; }
    public TimeCheck? BackendComparison { get; set; }
}

sealed class QualityReport
{
    public int Schema { get; init; } = 4;
    public CheckStatus Status { get; set; } = CheckStatus.Running;
    public CheckStatus? TargetStatus { get; set; }
    public CheckStatus? ChangeStatus { get; set; }
    public CheckStatus? BackendStatus { get; set; }
    public string? Baseline { get; set; }
    public string? Error { get; set; }
    public ControlIdentity? Controls { get; set; }
    public string? CompilerSha256 { get; set; }
    public string CompilerBackend { get; set; } = "il";
    public string? OtherCompilerBackend { get; set; }
    public bool NoDynamic { get; set; }
    public string? RuntimeSha256 { get; set; }
    public Dictionary<string, CaseResult> Cases { get; init; } = new(StringComparer.Ordinal);
    public List<ProcessResult> Commands { get; init; } = [];
    public string Protocol { get; } = "Release; source initialized once with jobs drained; >=1s warmup; seven batches; fresh process per variant per round; timings exclude startup/compilation; allocations measured on the executing thread";
    public string[] Limits { get; } = [
        "Three microbenchmarks do not establish application-wide performance.",
        "C# references are target-quality implementations, not equivalent-emitter controls.",
        "Node allocation is not compared; runtimes use different allocation accounting.",
        "Promise C# control uses queued single-threaded Task continuations."
    ];
}

static class QualityChecks
{
    internal static TimeCheck CompareBackends(IReadOnlyList<MeasurementRound> rounds)
    {
        if (rounds.Count < 3 || rounds.Any(r => r.OtherBackend is null ||
            !double.IsFinite(r.Generated.MedianMs) || r.Generated.MedianMs <= 0 ||
            !double.IsFinite(r.OtherBackend.MedianMs) || r.OtherBackend.MedianMs <= 0))
            throw new InvalidDataException("Missing or invalid paired backend measurements");
        double[] ratios = rounds.Select(r => r.Generated.MedianMs / r.OtherBackend!.MedianMs).ToArray();
        return new(Classify(ratios, 1), ratios, 1);
    }

    // A win over a previous build cannot override losing to the other backend.
    internal static CheckStatus AcceptanceStatus(CheckStatus targets, CheckStatus? change,
        bool requireImprovement, CheckStatus? backend) =>
        Combine([requireImprovement ? change ?? throw new InvalidDataException("Missing improvement check") : targets,
            backend ?? CheckStatus.Pass]);

    internal static double Median(IEnumerable<double> values)
    {
        double[] sorted = values.Order().ToArray();
        if (sorted.Length == 0) throw new InvalidDataException("No measurements");
        int middle = sorted.Length / 2;
        return sorted.Length % 2 == 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    internal static CheckStatus Classify(double[] values, double maximum)
    {
        // One lucky process must not turn a noisy borderline result into a pass.
        if (values.All(value => value <= maximum)) return CheckStatus.Pass;
        if (values.All(value => value > maximum)) return CheckStatus.Fail;
        return CheckStatus.Inconclusive;
    }

    internal static CheckStatus Combine(IEnumerable<CheckStatus> statuses)
    {
        var values = statuses.ToArray();
        return values.Contains(CheckStatus.Fail) ? CheckStatus.Fail
            : values.Contains(CheckStatus.Inconclusive) ? CheckStatus.Inconclusive : CheckStatus.Pass;
    }

    internal static QualityResult Evaluate(CaseContract contract, IReadOnlyList<MeasurementRound> rounds)
    {
        double[] csharpRatios = rounds.Select(r => r.Generated.MedianMs / r.CSharp.MedianMs).ToArray();
        double[] nodeRatios = rounds.Select(r => r.Generated.MedianMs / r.Node.MedianMs).ToArray();
        var times = new VariantTimes(Median(rounds.Select(r => r.Generated.MedianMs)),
            Median(rounds.Select(r => r.CSharp.MedianMs)), Median(rounds.Select(r => r.Node.MedianMs)));
        var allocations = new ManagedAllocations(Median(rounds.Select(r => r.Generated.AllocationBytes!.Value)),
            Median(rounds.Select(r => r.CSharp.AllocationBytes!.Value)));
        double limit = allocations.CSharp * contract.MaxCSharpAllocationRatio + contract.AllocationSlackBytes;
        var checks = new CaseChecks(
            new(Classify(csharpRatios, contract.MaxCSharpTimeRatio), csharpRatios, contract.MaxCSharpTimeRatio),
            new(Classify(nodeRatios, contract.MaxNodeTimeRatio), nodeRatios, contract.MaxNodeTimeRatio),
            new(allocations.Generated <= limit ? CheckStatus.Pass : CheckStatus.Fail, allocations.Generated, limit));
        double priority = Math.Max(Math.Max(Median(nodeRatios) / contract.MaxNodeTimeRatio,
            Median(csharpRatios) / contract.MaxCSharpTimeRatio), allocations.Generated / limit);
        return new(Combine([checks.CSharpTime.Status, checks.NodeTime.Status, checks.Allocations.Status]),
            times, allocations, checks, priority);
    }

    internal static void ValidateFixture(CaseResult entry, CaseResult baseline)
    {
        if (entry.SourceSha256 != baseline.SourceSha256 || baseline.Quality is null || baseline.Rounds.Count < 3)
            throw new InvalidDataException("Missing or changed baseline fixture");
    }

    internal static ComparisonResult Compare(CaseResult entry, CaseResult baseline)
    {
        ValidateFixture(entry, baseline);
        var current = entry.Quality ?? throw new InvalidDataException("Missing measurements");
        var previous = baseline.Quality!;
        double[] times = entry.Rounds.Select(r => r.Generated.MedianMs).ToArray();
        double[] oldTimes = baseline.Rounds.Select(r => r.Generated.MedianMs).ToArray();
        double[] ratios = current.Checks.CSharpTime.Ratios, oldRatios = previous.Checks.CSharpTime.Ratios;
        return new(
            current.Allocations.Generated < previous.Allocations.Generated * 0.95,
            times.Max() < oldTimes.Min() * 0.95 && ratios.Max() < oldRatios.Min() * 0.95,
            current.Allocations.Generated > previous.Allocations.Generated * 1.05 + entry.Contract.AllocationSlackBytes,
            times.Min() > oldTimes.Max() * 1.10 || ratios.Min() > oldRatios.Max() * 1.10,
            "Runtime wins require >=5% improvement with separated process ranges in both elapsed time and paired C# ratios. Small/noisy changes are inconclusive.");
    }

    internal static CheckStatus ChangeStatus(IEnumerable<ComparisonResult> comparisons)
    {
        var results = comparisons.ToArray();
        if (results.Any(c => c.AllocationRegressed || c.RuntimeRegressed)) return CheckStatus.Fail;
        return results.Any(c => c.RuntimeImproved) ? CheckStatus.Pass : CheckStatus.Inconclusive;
    }

    internal static void ValidateBaseline(QualityReport current, QualityReport baseline)
    {
        var a = current.Controls;
        var b = baseline.Controls;
        if (current.Schema != baseline.Schema || current.CompilerBackend != baseline.CompilerBackend ||
            current.OtherCompilerBackend != baseline.OtherCompilerBackend || current.NoDynamic != baseline.NoDynamic ||
            a is null || b is null ||
            a.RunnerAssemblySha256 != b.RunnerAssemblySha256 || a.ProcessCount != b.ProcessCount ||
            a.Machine != b.Machine || !Same(a.Sources, b.Sources) || !Same(a.ToolVersions, b.ToolVersions))
            throw new InvalidDataException("Baseline controls, protocol or machine differ; take a fresh baseline");
        if (baseline.Status is CheckStatus.Error or CheckStatus.Running)
            throw new InvalidDataException("Baseline did not complete successfully");
    }

    static bool Same(Dictionary<string, string> a, Dictionary<string, string> b) =>
        a.Count == b.Count && a.All(pair => b.TryGetValue(pair.Key, out string? value) && value == pair.Value);
}
