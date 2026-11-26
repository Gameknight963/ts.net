using System.Security.Cryptography;
using System.Text;
namespace Tsnet.Compiler;

internal sealed record HybridSwitches(string Assembly,Dictionary<int,StringSwitchPlan> Plans);
internal static class HybridBackend
{
    internal static void Emit(string output,Compiler compiler)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(output))!);
        var plans=new Dictionary<int,StringSwitchPlan>();
        for(int id=1;id<=compiler.node_store.count();id++) {
            var plan=StringSwitchPlan.TryCreate(id,compiler);if(plan!=null)plans.Add(id,plan);
        }
        HybridSwitches helpers=null;
        if(plans.Count!=0) {
            string source="[assembly:System.Reflection.AssemblyVersion(\"1.0.0.0\")]\npublic static class SwitchHelpers {\n"+
                string.Concat(plans.Values.Select(p=>p.MethodSource()))+"}\n";
            string hash=Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source)))[..24];
            string name="Tsnet.Switches."+hash;
            string path=Path.Combine(Path.GetDirectoryName(Path.GetFullPath(output))!,name+".dll");
            // Content-addressed names keep a previously published app valid if
            // compiling its replacement fails. Publish the main assembly last.
            CSharpCompilation.Emit(path,source,library:true);
            helpers=new(name,plans);
        }
        CompilerFunctions.emit_assembly(output,compiler,helpers);
    }
}
