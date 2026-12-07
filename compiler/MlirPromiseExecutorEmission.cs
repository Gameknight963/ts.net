namespace Tsnet.Compiler;

internal sealed partial class MlirFrontend
{
    const string NumberResolverType = "!tsnet.clr_number_resolver";
    const string NumberExecutorType = "!tsnet.clr_number_executor";
    const string NumberResolverRecordType = "!tsnet.clr_record<{resolve = !tsnet.clr_number_resolver}>";

    sealed partial class Body
    {
        bool IsPromiseExecutor => function is {} fn && owner.captures.NumberPromiseExecutors.ContainsKey(fn.symbol);
        bool IsVoidPromiseCallback => IsPromiseExecutor ||
            function is {} fn && owner.captures.NumberPromiseDiscardedHandlers.Contains(fn.symbol);

        IEnumerable<string> ExecutorCaptureParameters()
        {
            if (function is {} fn && owner.captures.NumberPromiseExecutors.GetValueOrDefault(fn.symbol) != 0)
                yield return $"%resolver_scope: {NumberResolverRecordType}";
        }

        Value NewTypedPromise(Node node)
        {
            var fn = N(node.children);
            int saved = owner.captures.NumberPromiseExecutors[fn.symbol];
            var record = saved == 0 ? default : Read(Binding(saved));
            string type = saved == 0 ? "" : NumberResolverRecordType;
            var executor = Instruction($"\"tsnet.clr_number_delegate\"({record.Name}) {{callee = @{owner.FunctionName(owner.functions[fn.symbol])}}} : ({type}) -> {NumberExecutorType}", NumberExecutorType);
            return Call("__tsnet_typed_promise_create", NumberPromiseType, executor);
        }

        Value DeclarePromiseResolver() =>
            Instruction($"\"tsnet.clr_record_new\"() : () -> {NumberResolverRecordType}", NumberResolverRecordType);

        Value AssignPromiseResolver(Node assignment)
        {
            var resolver = Expression(assignment.right);
            Line($"\"tsnet.clr_record_write\"(%resolver_scope, {resolver.Name}) {{field = \"resolve\"}} : ({NumberResolverRecordType}, {NumberResolverType}) -> ()");
            return resolver;
        }

        Value CallPromiseResolver(Node call)
        {
            var resolver = Expression(call.left);
            if (resolver.Type == NumberResolverRecordType)
                resolver = Instruction($"\"tsnet.clr_record_read\"({resolver.Name}) {{field = \"resolve\"}} : ({NumberResolverRecordType}) -> {NumberResolverType}", NumberResolverType);
            var argument = Pack(Convert(Expression(call.children), "f64", call));
            Line($"\"tsnet.clr_number_resolve\"({resolver.Name}, {argument.Name}) : ({NumberResolverType}, !tsnet.number) -> ()");
            return new("", "void");
        }
    }
}
