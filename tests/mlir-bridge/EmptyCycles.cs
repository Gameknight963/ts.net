using System.Diagnostics;
using System.Text;
using Tsnet.Mlir;

static class EmptyCycles
{
    internal static void Child()
    {
        using var session = new MlirSession();
        foreach (string source in new[] {
            "module { func.func @loop() { cf.br ^a ^a: cf.br ^b ^b: cf.br ^a } }",
            "module { func.func @loop(%value:i32)->i32 { cf.br ^a(%value:i32) ^a(%x:i32): cf.br ^b(%x:i32) ^b(%y:i32): cf.br ^a(%y:i32) } }"
        })
        {
            var snapshot = session.OptimizeSnapshot(source);
            var function = snapshot.Functions.Single(f => Encoding.UTF8.GetString(Convert.FromHexString(f.NameHex)) == "loop");
            if (!function.Blocks.Any(b => b.Operations.Any(o => o.Name == "cf.br" && o.Successors.Any(s => s.Block == b.Id))) ||
                function.Blocks.SelectMany(b => b.Operations).Any(o => o.Name == "func.return"))
                throw new Exception("Empty cycle did not retain its infinite-loop behavior");
            _ = session.CompileAssembly(source, "EmptyCycle"); // Build it; never execute the infinite loop.
        }
    }
    internal static void Check()
    {
        string host = Environment.ProcessPath ?? throw new Exception("Missing test process path");
        var start = new ProcessStartInfo(host) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        if (Path.GetFileNameWithoutExtension(host).Equals("dotnet", StringComparison.OrdinalIgnoreCase)) start.ArgumentList.Add(typeof(EmptyCycles).Assembly.Location);
        start.ArgumentList.Add("--check-empty-cycle");
        using var child = Process.Start(start) ?? throw new Exception("Could not start empty-cycle check");
        var output = child.StandardOutput.ReadToEndAsync(); var errors = child.StandardError.ReadToEndAsync();
        if (!child.WaitForExit(15000))
        {
            child.Kill(entireProcessTree: true); child.WaitForExit();
            throw new Exception("MLIR did not finish optimizing an empty branch cycle within 15 seconds");
        }
        if (child.ExitCode != 0) throw new Exception("Empty-cycle check failed: " + errors.GetAwaiter().GetResult() + output.GetAwaiter().GetResult());
        Console.WriteLine("PASS empty branch cycles optimize and emit within timeout, retaining infinite-loop behavior");
    }
}
