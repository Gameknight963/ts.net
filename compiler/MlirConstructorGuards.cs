using Tsnet.Mlir;
using static Tsnet.Compiler.CompilerFunctions;

namespace Tsnet.Compiler;

internal sealed partial class MlirCapturePlan
{
    internal readonly HashSet<int> ConstructorGuardReads = [];
    internal readonly HashSet<int> ConstructorGuardReceivers = [];
    internal readonly HashSet<int> ConstructorGuardStatements = [];
    internal readonly Dictionary<int, ConstructorCallbackFallback> ConstructorCallbackFallbacks = [];
    internal readonly HashSet<int> OmittedLogicalArms = [];
    readonly Dictionary<int, int> constructorGuardClasses = [];

    internal readonly record struct ConstructorCallbackFallback(int Declaration, int ParameterRead,
        int Store, int FieldName);

    void PlanClosedConstructorProofs(Compiler c)
    {
        Node N(int id) => id == 0 ? default : get_node(id, c);
        int Parent(int id) => id == 0 ? 0 : Parents.at(id);
        bool Operator(int id, string name) => id != 0 && is_text(get_token(N(id).token, c).text, name, c);
        var incoming = MlirPlainClasses.RecordIncomingEdges(c);

        for (int classId = 1; classId <= c.node_store.count(); classId++)
        {
            var klass = N(classId);
            if (klass is not { kind: NodeKind.ClassValue, right: not 0, third: 0 } ||
                N(klass.right) is not { kind: NodeKind.FunctionValue, left: not 0 } constructorValue ||
                N(constructorValue.left) is not { kind: NodeKind.Function, left: not 0, fourth: not 0 } constructor ||
                N(constructor.left) is not { kind: NodeKind.Block, children: not 0 } body)
                continue;

            int innerId = Parent(classId), factoryBodyId = Parent(innerId), factoryId = Parent(factoryBodyId);
            int factoryValueId = Parent(factoryId), callId = Parent(factoryValueId), declarationId = Parent(callId);
            var inner = N(innerId);
            var declaration = N(declarationId);
            if (inner is not { kind: NodeKind.Variable, symbol: not 0 } || inner.left != classId ||
                N(factoryBodyId).kind != NodeKind.Block || N(factoryId).kind != NodeKind.Function ||
                N(factoryValueId).kind != NodeKind.FunctionValue || N(factoryValueId).left != factoryId ||
                N(callId) is not { kind: NodeKind.Call, right: 0, third: 0, fourth: 0 } call ||
                !Operator(callId, "class definition") || call.left != factoryValueId ||
                declaration is not { kind: NodeKind.Variable, symbol: not 0 } ||
                declaration.left != callId ||
                !Declarations.TryGetValue(declarationId, out var binding) ||
                binding.Scope != 0 || binding.IsVar || binding.IsParameter ||
                incoming[classId] != 1 || incoming[innerId] != 1 || incoming[callId] != 1 ||
                incoming[declarationId] != 1)
                continue;

            // Field initializers run before the constructor body. The direct
            // class proof below will also have to account for every field.
            if (MembersHaveComputedNames(klass.children)) continue;
            int thisId = constructor.fourth;
            int thisSymbol = N(thisId).symbol;
            if (thisSymbol == 0 || N(thisId).kind != NodeKind.Variable ||
                ParametersHaveInitializers(N(thisId).next)) continue;

            // The RHS is tentative dead code until every construction site
            // proves the callback non-null and the whole class is selected.
            var parameters = new HashSet<int>();
            for (int parameter = N(thisId).next; parameter != 0; parameter = N(parameter).next)
                parameters.Add(N(parameter).symbol);
            for (int candidate = body.children; candidate != 0; candidate = N(candidate).next)
            {
                var expression = N(candidate);
                var store = N(expression.left);
                var field = N(store.left);
                var value = N(store.right);
                var receiverValue = N(field.left);
                if (expression.kind != NodeKind.Expression ||
                    !PlainAssignment(store, c) ||
                    field is not { kind: NodeKind.Property, left: not 0, right: 0,
                        third: 0, fourth: 0, children: 0, name: not 0 } ||
                    receiverValue is not { kind: NodeKind.ResolveThis, left: not 0, constant: false } ||
                    N(receiverValue.left) is not { kind: NodeKind.Name } self || self.symbol != thisSymbol ||
                    value is not { kind: NodeKind.Binary, left: not 0, right: not 0,
                        third: 0, fourth: 0, children: 0 } || !Operator(store.right, "||") ||
                    N(value.left) is not { kind: NodeKind.Name } argument || !parameters.Contains(argument.symbol) ||
                    incoming[candidate] != 1 || incoming[expression.left] != 1 ||
                    incoming[store.left] != 1 || incoming[store.right] != 1 ||
                    incoming[value.left] != 1 || incoming[value.right] != 1)
                    continue;
                int member = CompilerFunctions.field(N(klass.fourth).type, field.name, c);
                if (member == 0 || !get_field(member, c).mayBeCallable) continue;
                ConstructorCallbackFallbacks.Add(store.right,
                    new(declarationId, value.left, expression.left, field.name));
                OmittedLogicalArms.Add(value.right);
            }

            int statementId = body.children;
            var statement = N(statementId);
            var condition = N(statement.left);
            var test = N(condition.left);
            var receiver = N(test.left);
            var classRead = N(test.right);
            if (statement.kind != NodeKind.If || statement.left == 0 || statement.right == 0 ||
                condition is not { kind: NodeKind.Unary, left: not 0, right: 0, third: 0, fourth: 0, children: 0 } ||
                !Operator(statement.left, "!") ||
                test is not { kind: NodeKind.Binary, left: not 0, right: not 0,
                    third: 0, fourth: 0, children: 0 } || !Operator(condition.left, "instanceof") ||
                receiver is not { kind: NodeKind.ResolveThis, left: not 0, constant: false } ||
                N(receiver.left) is not { kind: NodeKind.Name } thisRead || thisRead.symbol != thisSymbol ||
                classRead.kind != NodeKind.Name || classRead.symbol != inner.symbol ||
                incoming[statementId] != 1 || incoming[statement.left] != 1 ||
                incoming[condition.left] != 1 || incoming[test.left] != 1 || incoming[test.right] != 1)
                continue;

            // These assumptions are tentative. A later whole-class proof must
            // select this declaration, or typed compilation is rejected.
            if (!KnownBranches.TryAdd(statementId, false)) continue;
            ConstructorGuardReads.Add(test.right);
            ConstructorGuardReceivers.Add(receiver.left);
            ConstructorGuardStatements.Add(statementId);
            constructorGuardClasses.Add(statementId, declarationId);
        }

        bool MembersHaveComputedNames(int first)
        {
            for (int id = first; id != 0; id = N(id).next)
                if (N(id) is not { kind: NodeKind.Property, name: not 0, children: 0 }) return true;
            return false;
        }

        bool ParametersHaveInitializers(int first)
        {
            for (int id = first; id != 0; id = N(id).next)
                if (N(id) is not { kind: NodeKind.Variable, left: 0, right: 0,
                    third: 0, fourth: 0, children: 0 }) return true;
            return false;
        }
    }

    void ValidateClosedConstructorProofs()
    {
        foreach (var declaration in constructorGuardClasses.Values)
            if (!PlainClasses.ClassDeclarations.ContainsKey(declaration))
                throw new MlirTypedRejectionException(
                    "Dynamic code is disabled. A constructor instanceof guard needs a closed class.");
        foreach (var (logical, fallback) in ConstructorCallbackFallbacks)
            if (!PlainClasses.ClassDeclarations.ContainsKey(fallback.Declaration) ||
                !PlainClasses.ConstructorCallbackFallbacks.Contains(logical))
                throw new MlirTypedRejectionException(
                    "Dynamic code is disabled. A callback fallback needs a closed class and callable arguments.");
    }
}
