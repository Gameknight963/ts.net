using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly Dictionary<int, string> ClosedScalarParameters = [];
    internal readonly HashSet<int> OmittedParameters = [];
    internal readonly HashSet<int> OmittedOptionAliases = [];

    void PlanClosedScalarParameters(Compiler c, bool beforeLocalArrows = false)
    {
        Node N(int id) => get_node(id, c);
        bool ErasedRequired(Node parameter) => !parameter.constant && get_type(parameter.type, c).kind == TypeKind.Any &&
            OrdinaryForwardingParameter(parameter);
        bool Candidate(Node parameter) => parameter.type != 0 && !EmptyOptionParameters.Contains(parameter.symbol) &&
            !ProjectedCallbackArguments.Contains(parameter.symbol) && !ProjectedCallbackBindings.Contains(parameter.symbol) && (beforeLocalArrows
            ? ErasedRequired(parameter) && (!Captured.Contains(parameter.symbol) || CapturedOnlyByLocalArrows(parameter.symbol))
            : !Captured.Contains(parameter.symbol) && !OmittedParameters.Contains(parameter.symbol) &&
                (ErasedRequired(parameter) || MlirPlainClasses.OptionalRecordCandidate(parameter, c)));
        if ((beforeLocalArrows || OmittedParameters.Count == 0) &&
            !Declarations.Values.Any(binding => binding.IsParameter && Candidate(binding.Source))) return;

        var ids = Enumerable.Range(1, c.node_store.count());
        var names = ids.Where(id => N(id).kind == NodeKind.Name).ToLookup(id => N(id).symbol);
        if (names.SelectMany(group => group).Any(id => is_text(N(id).name, "eval", c))) return;
        var functions = ids.Where(id => N(id).kind == NodeKind.FunctionValue).ToLookup(id => N(id).symbol);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);
        var declarations = Declarations.Values.ToLookup(binding => binding.Storage.symbol);
        var omittedInputs = new Dictionary<int, Dictionary<int, int>>();
        var parameterInputs = new Dictionary<int, Dictionary<int, int>>();
        var parameterOwners = new Dictionary<int, int>();
        var ambiguousOmittedInputs = new HashSet<int>();
        var ambiguousParameterInputs = new HashSet<int>();
        var classForwardedParameters = new HashSet<int>();
        var callSites = MlirPlainClasses.FindRootCallSites(c, this, names, functions, incoming)
            .Concat(PlainClasses.ClosedClassCallSites(c, this, names, incoming))
            .Concat(PlainClasses.ClosedClosureCallSites(c, this, names, incoming));
        foreach (var (function, calls, arguments) in callSites)
        {
            if (calls.Length != arguments.Length)
            {
                for (int id = function.children; id != 0; id = N(id).next)
                {
                    int symbol = N(id).symbol;
                    if (!Candidate(N(id))) continue;
                    ambiguousOmittedInputs.Add(symbol);
                    ambiguousParameterInputs.Add(symbol);
                    omittedInputs.Remove(symbol);
                    parameterInputs.Remove(symbol);
                    parameterOwners.Remove(symbol);
                }
                continue;
            }
            if (arguments.Length == 0) continue;
            int position = 0;
            for (int id = function.children; id != 0; id = N(id).next, position++)
            {
                var parameter = N(id);
                int symbol = parameter.symbol;
                if (ClosedScalarParameters.GetValueOrDefault(symbol) == PrimitiveValueStorage ||
                    !Candidate(parameter) || declarations[symbol].Count() != 1 ||
                    !names[symbol].All(read => incoming[read] == 1 && MlirPlainClasses.ReadOnlyUse(read, c, Parents)))
                    continue;
                if (beforeLocalArrows)
                {
                    if (PlainClasses.LocalInstances.ContainsKey(symbol) ||
                        StringOrRegExpParameters.Contains(symbol) || RegExpBindings.Contains(symbol) ||
                        TypedArrayBindings.ContainsKey(symbol) || TypedCallbackBindings.ContainsKey(symbol) ||
                        ProjectedCallbackArguments.Contains(symbol) || ProjectedCallbackBindings.Contains(symbol) ||
                        ErrorBindings.Contains(symbol))
                    {
                        ambiguousOmittedInputs.Add(symbol);
                        omittedInputs.Remove(symbol);
                        parameterOwners.Remove(symbol);
                        continue;
                    }
                    int owner = get_symbol(function.symbol, c).function;
                    if (ambiguousOmittedInputs.Contains(symbol) ||
                        parameterOwners.TryGetValue(symbol, out int previousOwner) && previousOwner != owner)
                    {
                        omittedInputs.Remove(symbol);
                        parameterOwners.Remove(symbol);
                        ambiguousOmittedInputs.Add(symbol);
                        continue;
                    }
                    parameterOwners.TryAdd(symbol, owner);
                    if (!omittedInputs.TryGetValue(symbol, out var inputs)) omittedInputs[symbol] = inputs = [];
                    for (int index = 0; index < calls.Length; index++)
                    {
                        int input = arguments[index][position];
                        if (input == 0 || incoming[input] != 1 ||
                            N(input).kind != NodeKind.Name && !IsExplicitUndefined(input, c) ||
                            inputs.TryGetValue(calls[index], out int previousInput) && previousInput != input)
                        {
                            omittedInputs.Remove(symbol);
                            parameterOwners.Remove(symbol);
                            ambiguousOmittedInputs.Add(symbol);
                            break;
                        }
                        inputs[calls[index]] = input;
                    }
                    continue;
                }
                if (!parameterInputs.TryGetValue(symbol, out var parameterInputsByCall))
                    parameterInputs[symbol] = parameterInputsByCall = [];
                int functionOwner = get_symbol(function.symbol, c).function;
                if (parameterOwners.TryGetValue(symbol, out int previousParameterOwner) && previousParameterOwner != functionOwner)
                {
                    parameterInputs.Remove(symbol);
                    ambiguousParameterInputs.Add(symbol);
                    continue;
                }
                parameterOwners.TryAdd(symbol, functionOwner);
                bool conflictingInput = false;
                for (int index = 0; index < calls.Length; index++)
                {
                    int input = arguments[index][position];
                    if (parameterInputsByCall.TryGetValue(calls[index], out int previousInput) && previousInput != input)
                    {
                        conflictingInput = true;
                        break;
                    }
                    parameterInputsByCall[calls[index]] = input;
                }
                if (conflictingInput)
                {
                    parameterInputs.Remove(symbol);
                    ambiguousParameterInputs.Add(symbol);
                    continue;
                }
                if (calls.Length != 0 && PlainClasses.ClassMethodCalls.Contains(calls[0]))
                    classForwardedParameters.Add(symbol);
            }
        }

        foreach (var (symbol, inputs) in parameterInputs)
        {
            if (ambiguousParameterInputs.Contains(symbol) || inputs.Count == 0) continue;
            var parameter = declarations[symbol].Single().Source;
            if (parameter.constant)
            {
                if (PlainClasses.OptionalRecordParameters.Contains(symbol) ||
                    OptionalOwnedArrayParameters.Contains(symbol) || StringDefaultParameters.Contains(symbol) ||
                    StringFallbackParameters.Contains(symbol) || StringOrRegExpParameters.Contains(symbol) ||
                    RegExpBindings.Contains(symbol) || TypedArrayBindings.ContainsKey(symbol) ||
                    TypedCallbackBindings.ContainsKey(symbol) || PlainClasses.LocalInstances.ContainsKey(symbol)) continue;
                if (inputs.Values.All(input => IsMissingOwnedArrayArgument(input, c)))
                {
                    // Keep the existing argument position using an absent scalar.
                    // Reads still have the meaning of undefined.
                    OmittedParameters.Add(symbol);
                    ClosedScalarParameters.TryAdd(symbol, "i1");
                }
                else if (parameter.left == 0 && get_type(parameter.type, c).kind == TypeKind.Any &&
                    inputs.Values.Any(StringArgument) &&
                    inputs.Values.All(input => input == 0 || N(input).kind == NodeKind.Undefined || StringArgument(input)))
                    ClosedScalarParameters.TryAdd(symbol, "!tsnet.string");
                continue;
            }
            if (BindingAlreadyTyped(symbol) || PlainClasses.Lists.ContainsKey(symbol) || RegExpBindings.Contains(symbol) ||
                StringOrRegExpParameters.Contains(symbol) || IsStringOrByteViewParameter(symbol) || ErrorBindings.Contains(symbol) ||
                StringDefaultParameters.Contains(symbol) || StringFallbackParameters.Contains(symbol)) continue;
            string storage = ScalarArgument(inputs.Values.First());
            if (storage != null && inputs.Values.All(input => ScalarArgument(input) == storage))
                ClosedScalarParameters.TryAdd(symbol, storage);
            else if (storage == null && inputs.Values.All(StringArgument))
                ClosedScalarParameters.TryAdd(symbol, "!tsnet.string");
        }

        var forwardedClassInputs = parameterInputs.Where(entry => classForwardedParameters.Contains(entry.Key) &&
            !ambiguousParameterInputs.Contains(entry.Key) && !ClosedScalarParameters.ContainsKey(entry.Key))
            .ToDictionary(entry => entry.Key, entry => entry.Value);

        // Only explicit undefined can start a chain. A forwarded parameter
        // becomes known once every incoming argument has been proved.
        bool found;
        do
        {
            found = false;
            foreach (var (parameter, inputs) in omittedInputs)
            {
                if (ambiguousOmittedInputs.Contains(parameter) || OmittedParameters.Contains(parameter) ||
                    !inputs.Values.All(AbsentInput)) continue;
                OmittedParameters.Add(parameter);
                ClosedScalarParameters.Add(parameter, "i1");
                found = true;
            }
        } while (found);

        do
        {
            found = false;
            foreach (var (parameter, inputs) in forwardedClassInputs)
            {
                if (ClosedScalarParameters.ContainsKey(parameter)) continue;
                string storage = inputs.Count == 0 ? null : ClassScalarArgument(inputs.Values.First());
                if (storage == null || !inputs.Values.All(input => ClassScalarArgument(input) == storage)) continue;
                ClosedScalarParameters.Add(parameter, storage);
                found = true;
            }
        } while (found);

        if (!beforeLocalArrows && OmittedParameters.Count != 0)
            foreach (var (id, declaration) in Declarations.OrderBy(entry => entry.Key))
            {
                var node = declaration.Source;
                if (declaration.Scope <= 0 || declaration.IsParameter || declaration.IsVar ||
                    node is not { kind: NodeKind.Variable, constant: true, left: not 0, right: 0, third: 0, fourth: 0 } ||
                    Captured.Contains(node.symbol) || declarations[node.symbol].Count() != 1 ||
                    !IsOmittedOption(node.left, c) ||
                    !names[node.symbol].All(read => BindingPrecedes(id, read, incoming, c) &&
                        MlirPlainClasses.ReadOnlyUse(read, c, Parents))) continue;
                OmittedOptionAliases.Add(node.symbol);
            }

        string ScalarArgument(int id)
        {
            if (id == 0 || incoming[id] != 1 || N(id).type == 0) return null;
            TypeKind kind = get_type(N(id).type, c).kind;
            string storage = kind switch
            {
                TypeKind.Boolean => "i1",
                TypeKind.Number => "f64",
                _ => null,
            };
            return storage != null && DefinitelyScalarArgument(id, kind, []) ? storage : null;
        }

        bool DefinitelyScalarArgument(int id, TypeKind kind, HashSet<int> visited)
        {
            if (id == 0 || !visited.Add(id) || N(id).type == 0 ||
                get_type(N(id).type, c).kind != kind) return false;
            var node = N(id);
            if (node.kind == NodeKind.Assert)
            {
                return node.left != 0 && DefinitelyScalarArgument(node.left, kind, visited);
            }
            if (node.kind == NodeKind.Name)
            {
                if (IsOmittedOptionBinding(node.symbol) || declarations[node.symbol].Count() != 1) return false;
                var binding = declarations[node.symbol].Single();
                if (binding.IsParameter)
                    return !binding.Source.constant || binding.Source.left != 0 &&
                        DefinitelyScalarArgument(binding.Source.left, kind, visited);
                return !binding.IsVar && binding.Source is { kind: NodeKind.Variable, constant: true, left: not 0 } &&
                    DefinitelyScalarArgument(binding.Source.left, kind, visited);
            }
            if (node.kind is NodeKind.Number or NodeKind.Boolean) return true;
            if (node.kind == NodeKind.Conditional)
                return DefinitelyScalarArgument(node.right, kind, visited) &&
                    DefinitelyScalarArgument(node.third, kind, visited);
            if (node.kind == NodeKind.Binary)
            {
                var token = get_token(node.token, c);
                if (is_text(token.text, "&&", c) || is_text(token.text, "||", c) || is_text(token.text, "??", c))
                    return DefinitelyScalarArgument(node.left, kind, visited) &&
                        DefinitelyScalarArgument(node.right, kind, visited);
                if (is_text(token.text, "===", c) || is_text(token.text, "!==", c) ||
                    is_text(token.text, "==", c) || is_text(token.text, "!=", c) ||
                    is_text(token.text, "<", c) || is_text(token.text, "<=", c) ||
                    is_text(token.text, ">", c) || is_text(token.text, ">=", c) ||
                    is_text(token.text, "in", c) || is_text(token.text, "instanceof", c))
                    return kind == TypeKind.Boolean;
                if (kind != TypeKind.Number ||
                    !(is_text(token.text, "+", c) || is_text(token.text, "-", c) ||
                      is_text(token.text, "*", c) || is_text(token.text, "/", c) ||
                      is_text(token.text, "%", c) || is_text(token.text, "**", c) ||
                      is_text(token.text, "&", c) || is_text(token.text, "|", c) ||
                      is_text(token.text, "^", c) || is_text(token.text, "<<", c) ||
                      is_text(token.text, ">>", c) || is_text(token.text, ">>>", c))) return false;
                return DefinitelyScalarArgument(node.left, TypeKind.Number, []) &&
                    DefinitelyScalarArgument(node.right, TypeKind.Number, []);
            }
            if (node.kind == NodeKind.Unary)
            {
                var token = get_token(node.token, c);
                if (is_text(token.text, "!", c)) return kind == TypeKind.Boolean;
                return kind == TypeKind.Number &&
                    (is_text(token.text, "+", c) || is_text(token.text, "-", c) || is_text(token.text, "~", c)) &&
                    DefinitelyScalarArgument(node.left, TypeKind.Number, []);
            }
            return false;
        }

        bool StringArgument(int id) => id != 0 && incoming[id] == 1 && N(id).type != 0 &&
            get_type(N(id).type, c).kind == TypeKind.String;

        string ClassScalarArgument(int id)
        {
            if (id == 0 || incoming[id] != 1) return null;
            var name = N(id);
            if (name.kind == NodeKind.Name && (EmptyOptionParameters.Contains(name.symbol) ||
                IsOmittedOptionBinding(name.symbol) || ProjectedCallbackArguments.Contains(name.symbol)))
                return null;
            if (name.kind == NodeKind.Name &&
                declarations[name.symbol].Count() == 1 && declarations[name.symbol].Single().IsParameter &&
                !BindingAlreadyTyped(name.symbol) &&
                !PlainClasses.Lists.ContainsKey(name.symbol) && !RegExpBindings.Contains(name.symbol) &&
                !StringOrRegExpParameters.Contains(name.symbol) && !IsStringOrByteViewParameter(name.symbol) &&
                !ErrorBindings.Contains(name.symbol) && ClosedScalarParameters.GetValueOrDefault(name.symbol) is
                    "f64" or "i1" or "!tsnet.string")
                return ClosedScalarParameters[name.symbol];
            return ScalarArgument(id) ?? (StringArgument(id) ? "!tsnet.string" : null);
        }

        bool AbsentInput(int id)
        {
            if (IsExplicitUndefined(id, c)) return true;
            int symbol = N(id).symbol;
            if (!OmittedParameters.Contains(symbol) || !parameterOwners.TryGetValue(symbol, out int owner)) return false;
            int enclosing = Parents.at(id);
            while (enclosing != 0 && N(enclosing).kind != NodeKind.Function) enclosing = Parents.at(enclosing);
            return enclosing == owner;
        }
    }

    internal bool IsOmittedOptionBinding(int symbol) =>
        OmittedParameters.Contains(symbol) || OmittedOptionAliases.Contains(symbol);

    bool IsOmittedOption(int id, Compiler c)
    {
        // A missing left operand prevents every right operand from running.
        for (; id != 0;)
        {
            var node = get_node(id, c);
            if (node.kind == NodeKind.Name) return IsOmittedOptionBinding(node.symbol);
            if (node.kind != NodeKind.Binary || !is_text(get_token(node.token, c).text, "&&", c)) return false;
            id = node.left;
        }
        return false;
    }
}

internal sealed partial class MlirFrontend
{
    sealed partial class Body
    {
        bool? KnownClosedScalarTypeof(int id)
        {
            var comparison = N(id);
            if (comparison.kind != NodeKind.Binary || owner.Op(comparison) is not ("===" or "!=="))
                return null;
            int typeOfId = N(comparison.left).kind == NodeKind.TypeOf ? comparison.left : comparison.right;
            int literalId = typeOfId == comparison.left ? comparison.right : comparison.left;
            var typeOf = N(typeOfId);
            var literal = N(literalId);
            if (typeOf.kind != NodeKind.TypeOf || literal.kind != NodeKind.String ||
                N(typeOf.left) is not { kind: NodeKind.Name } name)
                return null;
            var declarations = owner.captures.Declarations.Values
                .Where(binding => binding.Storage.symbol == name.symbol).Take(2).ToArray();
            if (declarations is not [var parameter] || !parameter.IsParameter || parameter.Source.constant ||
                owner.captures.OmittedParameters.Contains(name.symbol)) return null;
            string storage = owner.captures.ClosedScalarParameters.GetValueOrDefault(name.symbol);
            string type = storage switch
            {
                "!tsnet.string" => "string",
                "f64" => "number",
                "i1" => "boolean",
                _ => null,
            };
            if (type == null) return null;
            bool equal = is_text(get_token(literal.token, C).text, type, C);
            return owner.Op(comparison) == "===" ? equal : !equal;
        }

        bool? OmittedOptionCondition(int id, int budget = 64)
        {
            if (budget == 0 || owner.captures.OmittedParameters.Count == 0 && owner.captures.AbsentOptionReads.Count == 0)
                return null;
            var node = N(id);
            if (IsAbsent(id)) return false;
            if (node.kind == NodeKind.Unary && owner.Op(node) == "!")
                return !OmittedOptionCondition(node.left, budget - 1);
            if (node.kind != NodeKind.Binary) return null;
            string op = owner.Op(node);
            if (op is "===" or "!==" or "==" or "!=" &&
                (IsAbsentComparison(node.left, node.right) || IsAbsentComparison(node.right, node.left)))
                return op is "===" or "==";
            if (op is not ("&&" or "||")) return null;
            if (OmittedOptionCondition(node.left, budget - 1) is not bool left) return null;
            return left == (op == "||") ? left : OmittedOptionCondition(node.right, budget - 1);

            bool IsAbsent(int expression) => owner.captures.AbsentOptionReads.Contains(expression) ||
                N(expression) is { kind: NodeKind.Name } name && owner.captures.IsOmittedOptionBinding(name.symbol);
            bool IsAbsentComparison(int variable, int literal) => IsAbsent(variable) &&
                N(literal) is { left: 0, right: 0, third: 0, fourth: 0, children: 0 } value &&
                (value.kind == NodeKind.Undefined || value.kind == NodeKind.Null && op is "==" or "!=");
        }
    }
}
