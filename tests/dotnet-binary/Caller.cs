using System;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;

AssemblyName bridge = typeof(Updates.Api).Assembly.GetName();
AssemblyName referenced = typeof(Updates.Api).Assembly.GetReferencedAssemblies().Single((AssemblyName name) => name.Name == "Values");
AssemblyName original = Assembly.GetExecutingAssembly().GetReferencedAssemblies().Single((AssemblyName name) => name.Name == "Bridge");
if (original.Version != new Version(1, 2, 3, 4) || referenced.Version != new Version(2, 3, 4, 5) ||
    bridge.Version != Version.Parse(args[0]) || !bridge.Flags.HasFlag(AssemblyNameFlags.PublicKey) ||
    original.GetPublicKeyToken().Length != 8 || !original.GetPublicKeyToken().SequenceEqual(referenced.GetPublicKeyToken()) ||
    !bridge.GetPublicKeyToken().SequenceEqual(original.GetPublicKeyToken()))
{
    Console.Error.WriteLine($"Assembly identity mismatch: {original}, {referenced}, {bridge}");
    return 1;
}

try { Console.WriteLine(Invoke()); }
catch (MissingMethodException) { Console.WriteLine("incompatible"); }
return 0;

[MethodImpl(MethodImplOptions.NoInlining)]
static int Invoke() => Updates.Api.increment(40);
