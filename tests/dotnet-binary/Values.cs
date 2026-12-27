using System.Reflection;

#if CHANGED
[assembly: AssemblyVersion("2.3.4.6")]
#else
[assembly: AssemblyVersion("2.3.4.5")]
#endif

namespace Versions;

public static class Values
{
#if BREAKING
    public static int Read(string input) => input.Length;
#elif CHANGED
    public static int Read(int input) => input + 2;
#else
    public static int Read(int input) => input + 1;
#endif
}
