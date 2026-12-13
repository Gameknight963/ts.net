using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirPlainClasses
{
    internal readonly record struct CallbackRouting(int Statement, int OptionsParameter, int CallbackParameter,
        int EmptyOptions, int[] Names);

    static CallbackRouting? FindConstructorCallbackRouting(Compiler c, Node constructor, int[] incoming)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);

        var receiver = N(constructor.fourth);
        if (receiver.constant) return null; // The constructor observes new.target.
        var options = N(receiver.next);
        var callback = N(options.next);
        if (options is not { kind: NodeKind.Variable, constant: true, left: 0 } ||
            callback is not { kind: NodeKind.Variable, constant: true, left: 0, next: 0 }) return null;

        int statement = N(constructor.left).children;
        return N(statement).third == 0
            ? FindCallbackFirstRouting(c, statement, options.symbol, callback.symbol, incoming)
            : null;
    }

    internal static CallbackRouting? FindCallbackFirstRouting(Compiler c, int statement, int options, int callback,
        int[] incoming)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        bool Text(Node node, string text) => is_text(get_token(node.token, c).text, text, c);
        bool Name(int id, int symbol) => incoming[id] == 1 &&
            N(id) is { kind: NodeKind.Name } name && name.symbol == symbol;
        if (incoming[statement] != 1 || N(statement) is not
            { kind: NodeKind.If, left: not 0, right: not 0, fourth: 0, children: 0 } branch ||
            incoming[branch.left] != 1 || incoming[branch.right] != 1) return null;
        var comparison = N(branch.left);
        var typeOf = N(comparison.left);
        var expected = N(comparison.right);
        if (comparison.kind != NodeKind.Binary || !Text(comparison, "===") && !Text(comparison, "==") ||
            incoming[comparison.left] != 1 || incoming[comparison.right] != 1 ||
            typeOf.kind != NodeKind.TypeOf || !Name(typeOf.left, options) ||
            expected.kind != NodeKind.String || !Text(expected, "function")) return null;

        var body = N(branch.right);
        int firstStatement = body.kind == NodeKind.Block ? body.children : branch.right;
        var first = N(firstStatement);
        if (incoming[firstStatement] != 1 || first.kind != NodeKind.Expression || incoming[first.left] != 1)
            return null;
        int setCallback = first.left, setOptions;
        if (first.next != 0 && body.kind == NodeKind.Block)
        {
            if (incoming[first.next] != 1 || N(first.next) is not { kind: NodeKind.Expression, next: 0 } second)
                return null;
            setOptions = second.left;
        }
        else if (N(first.left) is { kind: NodeKind.Sequence } sequence)
        {
            setCallback = sequence.left;
            setOptions = sequence.right;
        }
        else return null;

        var copy = N(setCallback);
        var reset = N(setOptions);
        if (incoming[setCallback] != 1 || incoming[setOptions] != 1 ||
            !MlirCapturePlan.PlainAssignment(copy, c) || !MlirCapturePlan.PlainAssignment(reset, c) ||
            !Name(copy.left, callback) || !Name(reset.left, options) ||
            incoming[reset.right] != 1 || N(reset.right) is not { kind: NodeKind.Object, children: 0 })
            return null;
        int source = copy.right;
        if (incoming[source] == 1 && N(source) is { kind: NodeKind.Assert } assertion && Text(assertion, "as"))
            source = assertion.left;
        if (!Name(source, options)) return null;
        return new(statement, options, callback, reset.right,
            [typeOf.left, copy.left, source, reset.left]);
    }
}
