using System.Diagnostics;
using System.Text;

namespace Tsnet.Compiler;

// Use the compiler in the installed SDK, rather than shipping a second copy of
// Roslyn or relying on implementation assemblies as compilation references.
internal static class CSharpCompilation
{
    internal static void Emit(string output, string source, bool library = false)
    {
        output = Path.GetFullPath(output);
        string directory = Path.GetDirectoryName(output)!;
        Directory.CreateDirectory(directory);
        string runtime = Path.Combine(AppContext.BaseDirectory, "Tsnet.Runtime.dll");
        if (!File.Exists(runtime)) runtime = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory,
            "../../../../runtime/bin/Release/net10.0/Tsnet.Runtime.dll"));
        if (!library && !File.Exists(runtime)) throw new CompilationException("Build Tsnet.Runtime in Release before using the C# backend");
        string sdks = Run("dotnet", ["--list-sdks"]);
        var candidates = new List<(Version Version, string Directory)>();
        foreach (string line in sdks.Split('\n')) {
            int bracket = line.IndexOf('['), end = line.IndexOf(']');
            if (bracket < 0 || end < bracket || !Version.TryParse(line[..bracket].Trim(), out var version) || version.Major != 10) continue;
            candidates.Add((version, Path.Combine(line[(bracket + 1)..end], version.ToString())));
        }
        if (candidates.Count == 0) throw new CompilationException("C# backend requires an installed .NET 10 SDK");
        string sdk = candidates.OrderByDescending(c => c.Version).First().Directory;
        string root = Path.GetDirectoryName(Path.GetDirectoryName(sdk))!;
        string pack = Directory.GetDirectories(Path.Combine(root, "packs/Microsoft.NETCore.App.Ref"))
            .Where(p => Version.TryParse(Path.GetFileName(p), out var v) && v.Major == 10)
            .OrderByDescending(p => Version.Parse(Path.GetFileName(p))).First();
        string staging = Path.Combine(directory, ".csharp-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try {
            string generated = Path.Combine(staging, "Program.cs"), assembly = Path.Combine(staging, Path.GetFileName(output));
            File.WriteAllText(generated, source, new UTF8Encoding(false));
            var options = new List<string> {"/nologo", "/nostdlib+", library ? "/target:library" : "/target:exe", "/optimize+", "/checked-", "/langversion:14", "/nullable:disable",
                "/out:" + Quote(assembly)};
            if (!library) options.Add("/reference:" + Quote(runtime));
            options.AddRange(Directory.GetFiles(Path.Combine(pack, "ref/net10.0"), "*.dll").Select(p => "/reference:" + Quote(p)));
            options.Add(Quote(generated));
            string response = Path.Combine(staging, "compile.rsp");
            File.WriteAllLines(response, options, new UTF8Encoding(false));
            try { Run("dotnet", [Path.Combine(sdk, "Roslyn/bincore/csc.dll"), "/noconfig", "@" + response]); }
            catch (CompilationException error) {
                string failed=Path.ChangeExtension(output,".failed.g.cs");
                File.WriteAllText(failed,source,new UTF8Encoding(false));
                throw new CompilationException(error.Message+"\nGenerated C#: "+failed);
            }
            File.Move(assembly, output, overwrite: true);
            File.WriteAllText(Path.ChangeExtension(output, ".g.cs"), source, new UTF8Encoding(false));
            if (library) return;
            string targetRuntime=Path.Combine(directory,"Tsnet.Runtime.dll");
            if(!Path.GetFullPath(runtime).Equals(targetRuntime,StringComparison.OrdinalIgnoreCase))File.Copy(runtime,targetRuntime,overwrite:true);
            File.WriteAllText(Path.ChangeExtension(output, ".runtimeconfig.json"),
                """{"runtimeOptions":{"tfm":"net10.0","framework":{"name":"Microsoft.NETCore.App","version":"10.0.0"}}}""");
        }
        finally {
            // Only the unique staging directory just created under the output
            // directory is recursively removed.
            if (!Path.GetFullPath(staging).StartsWith(directory + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Invalid compiler staging path");
            Directory.Delete(staging, recursive: true);
        }
    }
    static string Quote(string value) => "\"" + value.Replace("\"", "\\\"") + "\"";
    static string Run(string command, string[] arguments)
    {
        var start = new ProcessStartInfo(command) {UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true, CreateNoWindow = true};
        foreach (string argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new CompilationException("Cannot start " + command);
        var errors = process.StandardError.ReadToEndAsync();
        string output = process.StandardOutput.ReadToEnd();
        process.WaitForExit();
        string error = errors.GetAwaiter().GetResult();
        if (process.ExitCode != 0) throw new CompilationException(output + error);
        return output;
    }
}
