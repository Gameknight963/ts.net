using Tsnet.Mlir;

namespace Tsnet.Compiler;

internal sealed partial record DotnetReference
{
    internal static DotnetReference TaskOperation(string operation, int arity, MlirClrType[] types, DotnetTypeInstances instances)
    {
        const string tasks = "System.Threading.Tasks";
        int Definition(string space, string name)
        {
            int index = Array.FindIndex(types, type => type.Definition == 0 && type.Namespace == space &&
                type.Name == name && FrameworkAssembly(type.Assembly));
            if (index < 0) throw new CompilationException($"Managed await requires {space}.{name}");
            return index + 1;
        }

        int task = Definition(tasks, "Task");
        string PlainTask() => MlirClrType.StorageName(task);
        string ResultTask(string element) => instances.Construct(Definition(tasks, "Task`1"), [element]);
        string[] names = arity switch
        {
            0 => [], 1 => ["T"], 2 => ["T", "R"],
            _ => throw new CompilationException("Invalid managed await arity")
        };
        bool continuation = operation is "Then" or "ThenVoid";
        bool hasResult = operation != "ThenVoid" && arity > 0;
        string result = hasResult ? ResultTask(arity == 2 ? "!clr.m1" : "!clr.m0") : PlainTask();
        if (operation is "FromResult" or "get_CompletedTask")
            return new(types[task - 1].Assembly, new(tasks, "Task", operation,
                hasResult ? [new("value", "!clr.m0")] : [], result, names), ClrMember.Static);

        List<MlirExportParameter> parameters = [];
        if (operation == "Using")
        {
            parameters.Add(new("resource", MlirClrType.StorageName(Definition("System", "IAsyncDisposable"))));
            parameters.Add(new("body", instances.Construct(Definition("System", "Func`1"), [result])));
        }
        else if (operation == "Fail")
            parameters.Add(new("error", MlirClrType.StorageName(Definition("System", "Exception"))));
        else
        {
            if (!continuation && operation != "Wait") throw new CompilationException("Invalid managed await operation");
            bool inputValue = arity > (operation == "Then" ? 1 : 0);
            parameters.Add(new("input", inputValue ? ResultTask("!clr.m0") : PlainTask()));
            if (continuation)
            {
                string func = inputValue ? instances.Construct(Definition("System", "Func`2"), ["!clr.m0", result])
                    : instances.Construct(Definition("System", "Func`1"), [result]);
                parameters.Add(new("next", func));
            }
        }
        return new("Tsnet.Runtime", new("", "ManagedAwait", operation, parameters.ToArray(), result, names), ClrMember.Static);
    }
}
