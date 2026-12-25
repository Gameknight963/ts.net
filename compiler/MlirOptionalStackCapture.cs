using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> OmittedStackCaptureGuards = [];
    internal readonly HashSet<int> OmittedStackCaptureProperties = [];
    readonly HashSet<int> omittedStackCaptureReads = [];

    internal bool IsOmittedStackCaptureRead(int id) => omittedStackCaptureReads.Contains(id);
    internal bool IsOmittedStackCaptureProperty(int id) => OmittedStackCaptureProperties.Contains(id);

    void PlanOptionalStackCapture(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        var guards = Enumerable.Range(1, c.node_store.count()).Where(id =>
            N(id) is { kind: NodeKind.If, left: not 0, right: not 0, third: 0, fourth: 0, children: 0 } test &&
            StackCaptureProperty(test.left)).ToArray();
        if (guards.Length == 0) return;
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);

        foreach (int guard in guards)
        {
            // ErrorConstructors in the runtime do not provide captureStackTrace.
            // Only erase the optional call, leaving other branches and uses on
            // the ordinary path. Executed writes to Error require compatibility.
            int body = N(guard).right;
            if (incoming[body] != 1) continue;
            if (N(body) is { kind: NodeKind.Block, children: not 0 } block)
            {
                body = block.children;
                if (N(body).next != 0 || incoming[body] != 1) continue;
            }
            if (N(body) is not { kind: NodeKind.Expression, left: not 0 } statement ||
                incoming[statement.left] != 1 ||
                N(statement.left) is not { kind: NodeKind.Call, left: not 0, right: 0, third: 0, fourth: 0, children: not 0 } call ||
                !StackCaptureProperty(call.left)) continue;
            int target = call.children;
            if (!SimpleRead(target)) continue;
            int constructor = N(target).next;
            if (constructor != 0 && (!SimpleRead(constructor) || N(constructor).next != 0)) continue;
            OmittedStackCaptureGuards.Add(guard);
            OmittedStackCaptureProperties.Add(N(guard).left);
            OmittedStackCaptureProperties.Add(call.left);
            omittedStackCaptureReads.Add(target);
            if (constructor != 0) omittedStackCaptureReads.Add(constructor);
        }

        bool StackCaptureProperty(int id) =>
            N(id) is { kind: NodeKind.Property, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } member &&
            is_text(member.name, "captureStackTrace", c) &&
            N(member.left) is { kind: NodeKind.BuiltinError } builtin &&
            is_text(get_token(builtin.token, c).text, "Error", c);

        bool SimpleRead(int id) => incoming[id] == 1 && N(id) is
            { kind: NodeKind.Name, symbol: not 0, left: 0, right: 0, third: 0, fourth: 0, children: 0 };
    }
}
