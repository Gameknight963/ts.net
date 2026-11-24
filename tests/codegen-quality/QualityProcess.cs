using System.Diagnostics;
using System.Runtime.InteropServices;

static class QualityProcess
{
    // Inherited by our children, so a crashing benchmark cannot flood the desktop.
    internal static void PreventErrorDialogs()
    {
        if (OperatingSystem.IsWindows()) SetErrorMode(0x8003);
    }

    [DllImport("kernel32.dll")]
    static extern uint SetErrorMode(uint mode);

    internal static ProcessResult Run(string root, string[] command,
        IReadOnlyDictionary<string, string>? environment = null, int timeoutSeconds = 120)
    {
        var start = new ProcessStartInfo(command[0]) {
            WorkingDirectory = root,
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true
        };
        foreach (string argument in command.Skip(1)) start.ArgumentList.Add(argument);
        if (environment is not null)
            foreach (var pair in environment) start.Environment[pair.Key] = pair.Value;

        var timer = Stopwatch.StartNew();
        using var process = Process.Start(start) ?? throw new IOException($"Cannot start {command[0]}");
        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();
        if (!process.WaitForExit(timeoutSeconds * 1000)) {
            process.Kill(entireProcessTree: true);
            process.WaitForExit();
            throw new TimeoutException($"Timed out: {string.Join(' ', command)}\n{stdout.GetAwaiter().GetResult()}\n{stderr.GetAwaiter().GetResult()}");
        }
        return new(command, process.ExitCode, timer.Elapsed.TotalSeconds,
            stdout.GetAwaiter().GetResult(), stderr.GetAwaiter().GetResult());
    }

    internal static ProcessResult Checked(string root, string[] command,
        IReadOnlyDictionary<string, string>? environment = null)
    {
        var result = Run(root, command, environment);
        if (result.ExitCode != 0) throw new InvalidOperationException(QualityJson.Write(result));
        return result;
    }
}
