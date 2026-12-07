static class QualitySelfTests
{
    static readonly CaseContract Contract = new("objects", 5000450000, 20, 1.25, 1, 1.05, 128);

    internal static int Run()
    {
        (string Name, Action Test)[] tests = [
            ("Parity output and fixture selection", ParityCommand.SelfTest),
            ("Registered workloads have valid contracts", () => {
                var contracts = QualityJson.Read<ContractFile>(File.ReadAllText(Path.Combine(
                    QualityCommand.FindRoot(), "tests/codegen-quality/contracts.json")));
                QualityCommand.ValidateContracts(contracts);
                var unknown = contracts with {Cases = [Contract with {Name = "unregistered"}]};
                Throws<InvalidDataException>(() => QualityCommand.ValidateContracts(unknown), "Invalid quality contracts");
            }),
            ("Passing targets", () => Equal(CheckStatus.Pass, Entry([1, 1.1, 1.2]).Quality!.Status)),
            ("Slow output fails", () => {
                var checks = Entry([4, 4.1, 4.2]).Quality!.Checks;
                Equal(CheckStatus.Fail, checks.CSharpTime.Status);
                Equal(CheckStatus.Fail, checks.NodeTime.Status);
            }),
            ("Extra allocations fail despite fast execution", () =>
                Equal(CheckStatus.Fail, Entry([1, 1, 1], allocation: 300).Quality!.Status)),
            ("Borderline timing is inconclusive", () =>
                Equal(CheckStatus.Inconclusive, Entry([1, 1.1, 1.3]).Quality!.Status)),
            ("Backend parity requires no slower execution", () => {
                var entry = Entry([0.8, 0.9, 1]);
                var rounds = entry.Rounds.Select(r => r with {OtherBackend = new(1, [], 100)}).ToArray();
                var check = QualityChecks.CompareBackends(rounds);
                Equal(CheckStatus.Pass, check.Status);
                Equal(1.0, check.Limit);
                Equal(CheckStatus.Fail, QualityChecks.CompareBackends(rounds.Select(r => r with {
                    Generated = r.Generated with {MedianMs = 1.01}}).ToArray()).Status);
                Equal(CheckStatus.Inconclusive, QualityChecks.CompareBackends(rounds.Select((r, i) => r with {
                    Generated = r.Generated with {MedianMs = i == 0 ? 1.01 : 0.99}}).ToArray()).Status);
            }),
            ("Missing backend measurements cannot pass", () => {
                var rounds = Entry([1, 1, 1]).Rounds;
                Throws<InvalidDataException>(() => QualityChecks.CompareBackends(rounds), "backend measurements");
                Throws<InvalidDataException>(() => QualityChecks.CompareBackends([]), "backend measurements");
                foreach (double value in new[] {0, -1, double.NaN, double.PositiveInfinity})
                    Throws<InvalidDataException>(() => QualityChecks.CompareBackends(rounds.Select(r => r with {
                        OtherBackend = new(value, [], 100)}).ToArray()), "backend measurements");
            }),
            ("Improvement cannot hide a backend regression", () => {
                Equal(CheckStatus.Fail, QualityChecks.AcceptanceStatus(CheckStatus.Pass, CheckStatus.Pass, true, CheckStatus.Fail));
                Equal(CheckStatus.Inconclusive, QualityChecks.AcceptanceStatus(CheckStatus.Pass, CheckStatus.Pass, true, CheckStatus.Inconclusive));
                Equal(CheckStatus.Fail, QualityChecks.AcceptanceStatus(CheckStatus.Fail, null, false, CheckStatus.Pass));
                Equal(CheckStatus.Pass, QualityChecks.AcceptanceStatus(CheckStatus.Fail, CheckStatus.Pass, true, CheckStatus.Pass));
            }),
            ("Slower reference cannot fabricate a win", () => {
                var before = Entry([4, 4.1, 4.2]);
                var after = Entry([4, 4.1, 4.2], [2, 2, 2]);
                Equal(false, QualityChecks.Compare(after, before).RuntimeImproved);
            }),
            ("Faster machine cannot fabricate a win", () => {
                var before = Entry([4, 4.1, 4.2]);
                var after = Entry([2, 2.1, 2.2], [0.5, 0.5, 0.5]);
                Equal(false, QualityChecks.Compare(after, before).RuntimeImproved);
            }),
            ("Progress can pass while overall targets still fail", () => {
                var before = Entry([4, 4.1, 4.2]);
                var after = Entry([3, 3.1, 3.2]);
                Equal(CheckStatus.Fail, after.Quality!.Status);
                Equal(CheckStatus.Pass, QualityChecks.ChangeStatus([QualityChecks.Compare(after, before)]));
            }),
            ("Allocation reduction alone is not a runtime win", () => {
                var before = Entry([4, 4.1, 4.2], allocation: 300);
                var after = Entry([4, 4.1, 4.2], allocation: 100);
                var comparison = QualityChecks.Compare(after, before);
                Equal(true, comparison.AllocationImproved);
                Equal(CheckStatus.Inconclusive, QualityChecks.ChangeStatus([comparison]));
            }),
            ("Regression in another case blocks a win", () => {
                var before = Entry([4, 4.1, 4.2]);
                var faster = Entry([3, 3.1, 3.2]);
                var slower = Entry([5, 5.1, 5.2]);
                Equal(CheckStatus.Fail, QualityChecks.ChangeStatus([
                    QualityChecks.Compare(faster, before), QualityChecks.Compare(slower, before)]));
            }),
            ("Changed workload is rejected", () => {
                var before = Entry([4, 4.1, 4.2]);
                var after = new CaseResult(Contract, "different-workload");
                Throws<InvalidDataException>(() => QualityChecks.Compare(after, before), "changed baseline fixture");
            }),
            ("Reports can be read back as comparable baselines", () => {
                var current = Report();
                var baseline = QualityJson.Read<QualityReport>(QualityJson.Write(current));
                QualityChecks.ValidateBaseline(current, baseline);
                var comparison = QualityChecks.Compare(current.Cases["objects"], baseline.Cases["objects"]);
                Equal(CheckStatus.Inconclusive, QualityChecks.ChangeStatus([comparison]));
            }),
            ("Changed controls are rejected", () => {
                var current = Report();
                var baseline = QualityJson.Read<QualityReport>(QualityJson.Write(current));
                baseline.Controls!.Sources["References.cs"] = "changed-reference";
                Throws<InvalidDataException>(() => QualityChecks.ValidateBaseline(current, baseline), "controls, protocol or machine differ");
            }),
            ("Changed compiler backend is rejected", () => {
                var current = Report();
                var baseline = QualityJson.Read<QualityReport>(QualityJson.Write(current));
                baseline.CompilerBackend = "mlir";
                Throws<InvalidDataException>(() => QualityChecks.ValidateBaseline(current, baseline), "controls, protocol or machine differ");
            }),
            ("Changed dynamic code setting is rejected", () => {
                var current = Report();
                var baseline = QualityJson.Read<QualityReport>(QualityJson.Write(current));
                baseline.NoDynamic = true;
                Throws<InvalidDataException>(() => QualityChecks.ValidateBaseline(current, baseline), "controls, protocol or machine differ");
            }),
            ("Changed backend comparison protocol is rejected", () => {
                var current = Report();
                var baseline = QualityJson.Read<QualityReport>(QualityJson.Write(current));
                current.OtherCompilerBackend = "mlir";
                Throws<InvalidDataException>(() => QualityChecks.ValidateBaseline(current, baseline), "controls, protocol or machine differ");
                var roundTrip = QualityJson.Read<QualityReport>(QualityJson.Write(current));
                Equal("mlir", roundTrip.OtherCompilerBackend);
            }),
            ("Invalid worker data is rejected", () => {
                var valid = new WorkerResult([1, 1, 1, 1, 1, 1, 1], [100, 100, 100, 100, 100], Contract.Result);
                QualityCommand.ValidateMeasurement(valid, Contract, node: false);
                Throws<InvalidDataException>(() => QualityCommand.ValidateMeasurement(valid with { Result = -1 }, Contract, false), "result");
                Throws<InvalidDataException>(() => QualityCommand.ValidateMeasurement(valid with { SamplesMs = [double.NaN, 1, 1, 1, 1, 1, 1] }, Contract, false), "timing");
                Throws<InvalidDataException>(() => QualityCommand.ValidateMeasurement(valid with { AllocationBytes = [-1, 0, 0, 0, 0] }, Contract, false), "allocation");
            }),
            ("Wrong result is rejected by the real worker", () => {
                var result = QualityProcess.Run(QualityCommand.FindRoot(),
                    ["dotnet", typeof(Program).Assembly.Location, "measure", "reference", "objects", "-1", "1"]);
                Equal(1, result.ExitCode);
                Equal("", result.Stdout);
                if (!result.Stderr.Contains("Result 5000450000, expected -1", StringComparison.Ordinal))
                    throw new InvalidOperationException(result.Stderr);
            })
        ];
        int failures = 0;
        foreach (var (name, test) in tests) {
            try { test(); Console.WriteLine($"PASS {name}"); }
            catch (Exception error) { failures++; Console.Error.WriteLine($"FAIL {name}: {error}"); }
        }
        Console.WriteLine($"{tests.Length - failures}/{tests.Length} checks passed");
        return failures == 0 ? 0 : 1;
    }

    static CaseResult Entry(double[] times, double[]? referenceTimes = null, double allocation = 100)
    {
        referenceTimes ??= [1, 1, 1];
        var result = new CaseResult(Contract, "unchanged-fixture");
        for (int i = 0; i < times.Length; i++) result.Rounds.Add(new(
            new(times[i], [], allocation), new(referenceTimes[i], [], 100), new(2, [])));
        result.Quality = QualityChecks.Evaluate(Contract, result.Rounds);
        return result;
    }

    static QualityReport Report() => new() {
        Status = CheckStatus.Fail,
        Cases = new() { ["objects"] = Entry([4, 4.1, 4.2]) },
        Controls = new(new() { ["References.cs"] = "same-reference" }, "same-runner", 3,
            new() { ["dotnet"] = "same-version" }, new("test", "test", "test"))
    };

    static void Equal<T>(T expected, T actual)
    {
        if (!EqualityComparer<T>.Default.Equals(expected, actual))
            throw new InvalidOperationException($"Expected {expected}, got {actual}");
    }

    static void Throws<T>(Action test, string message) where T : Exception
    {
        try { test(); }
        catch (T error) when (error.Message.Contains(message, StringComparison.Ordinal)) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name} containing '{message}'");
    }
}
