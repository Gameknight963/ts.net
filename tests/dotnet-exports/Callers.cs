using System.IO;
using System.Runtime.CompilerServices;

namespace Example;

public static class Callers
{
    public static string Describe(int value = 1,
        [CallerArgumentExpression(nameof(value))] string expression = "default",
        [CallerMemberName] string member = "",
        [CallerFilePath] string path = "",
        [CallerLineNumber] int line = 0)
        => $"{value}|{expression}|{member}|{Path.GetFileName(path)}|{line}";

    public static string DescribeText(this string value,
        [CallerArgumentExpression(nameof(value))] string expression = null)
        => expression;
}
