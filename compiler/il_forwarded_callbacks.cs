namespace Tsnet.Compiler;

using static Tsnet.Compiler.CompilerFunctions;

internal sealed record ForwardedCallback(int CallbackIndex, List<int> Parameters, List<int> Arguments, List<int> Forwarded, int Result);

internal static partial class CompilerFunctions
{
    internal static bool OrdinaryForwardingParameter(Node p) => p.symbol != 0 && p.left == 0 && p.right == 0 &&
        p.third == 0 && p.fourth == 0 && p.children == 0;

    internal static ForwardedCallback AnalyzeForwardedCallback(Node call, Node helper, Compiler c)
    {
        if (helper.fourth != 0 || helper.right != 0 || helper.internal_continuation || helper.left == 0) return null;
        Node statement = get_node(helper.left, c);
        if (statement.kind == NodeKind.Block)
        {
            if (statement.children == 0) return null;
            statement = get_node(statement.children, c);
            if (statement.next != 0) return null;
        }
        if (statement.kind != NodeKind.Return || statement.left == 0) return null;
        Node forwarded = get_node(statement.left, c);
        if (forwarded.kind != NodeKind.Call || forwarded.left == 0 || forwarded.right != 0 ||
            forwarded.third != 0 || forwarded.fourth != 0) return null;
        Node target = get_node(forwarded.left, c);
        if (target.kind != NodeKind.Name) return null;
        List<int> parameters = [], arguments = [];
        for (int parameter = helper.children, argument = call.children; parameter != 0 || argument != 0;)
        {
            if (parameter == 0 || argument == 0) return null;
            Node p = get_node(parameter, c), a = get_node(argument, c);
            if (!OrdinaryForwardingParameter(p) || a.kind == NodeKind.Spread) return null;
            parameters.Add(parameter); arguments.Add(argument);
            parameter = p.next; argument = a.next;
        }
        int callbackIndex = parameters.FindIndex(p => get_node(p, c).symbol == target.symbol);
        if (callbackIndex < 0) return null;
        List<int> forwardedArguments = [];
        for (int argument = forwarded.children; argument != 0; argument = get_node(argument, c).next) {
            Node a = get_node(argument, c);
            if (a.kind != NodeKind.Name || forwardedArguments.Count == 2) return null;
            int index = parameters.FindIndex(parameter => get_node(parameter, c).symbol == a.symbol);
            if (index < 0) return null;
            forwardedArguments.Add(index);
        }
        return new(callbackIndex, parameters, arguments, forwardedArguments, statement.left);
    }

    // A forwarding helper does not inspect its callback. Once both bindings are
    // fixed, its erased call can use the callback's existing static entry point.
    internal static bool il_forwarded_callback(int entry, int symbol, Compiler c, IlBackend b)
    {
        Node call = get_node(entry, c), helper = get_node(get_symbol(symbol, c).function, c);
        if (b.function_contexts.at(symbol) != 0 || b.written_symbols.at(symbol) != 0 ||
            get_type(helper.type, c).kind != TypeKind.Number ||
            AnalyzeForwardedCallback(call, helper, c) is not { } proof ||
            get_type(get_node(proof.Result, c).type, c).kind != TypeKind.Number) return false;
        var (callbackIndex, parameters, arguments, forwarded, _) = proof;
        Node reference = get_node(arguments[callbackIndex], c);
        if (reference.symbol != 0 && b.written_symbols.at(reference.symbol) != 0) return false;
        int callback = il_direct_function(arguments[callbackIndex], c, b);
        if (callback == 0 || b.written_symbols.at(callback) != 0 || b.function_contexts.at(callback) != 0) return false;
        Node function = get_node(get_symbol(callback, c).function, c);
        if (function.fourth != 0 || function.right != 0 || get_type(function.type, c).kind != TypeKind.Number) return false;
        List<(int Argument, int Parameter)> forwardedParameters = [];
        int parameterId = function.children;
        foreach (int index in forwarded)
        {
            if (parameterId == 0 || !OrdinaryForwardingParameter(get_node(parameterId, c))) return false;
            forwardedParameters.Add((index, parameterId));
            parameterId = get_node(parameterId, c).next;
        }
        if (parameterId != 0) return false;
        // Evaluate and convert every outer argument before callback argument
        // checks, including unused arguments and the callback reference itself.
        List<int> slots = [];
        for (int i = 0; i < arguments.Count; i++)
        {
            int type = get_node(parameters[i], c).type;
            il_as(arguments[i], type, c, b);
            int slot = b.local(b.type(type, c)); b.emit(0xfe0e, slot); slots.Add(slot);
        }
        foreach (var parameter in forwardedParameters)
        {
            int source = get_node(parameters[parameter.Argument], c).type;
            int destination = get_node(parameter.Parameter, c).type;
            b.emit(0xfe0c, slots[parameter.Argument]);
            // Numeric callback entries already accept nullable numbers. Other
            // arguments retain the checks performed by the erased adapter.
            if (!il_fixed_object_fits(arguments[parameter.Argument], destination, c, b) &&
                (get_type(source, c).kind != TypeKind.Number || get_type(destination, c).kind != TypeKind.Number))
            { b.box(source, c); b.from_object(destination, c); }
        }
        b.emit(0x28, b.function(callback));
        b.convert(function.type, helper.type, c); b.convert(helper.type, call.type, c);
        return true;
    }
}
