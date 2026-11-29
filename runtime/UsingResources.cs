using System;
using System.Collections.Generic;

public static partial class Js
{
    sealed class UsingResources
    {
        readonly List<(object Value, JsFunction Dispose, bool Await, bool AsyncMethod)> resources = new();
        internal bool HasError;
        internal object Error;
        internal object Add(object value)
        {
            if (IsNullish(value)) return value;
            if (value is not TsObject resource) throw new InvalidOperationException("Using resource must be an object");
            if (resource.Get(PropertyKey(DisposeSymbol)) is not JsFunction dispose) throw new InvalidOperationException("Using resource has no callable Symbol.dispose method");
            resources.Add((resource, dispose, false, false));
            return value;
        }
        internal object AddAsync(object value)
        {
            if (IsNullish(value)) { resources.Add((null, null, true, false)); return value; }
            if (value is not TsObject resource) throw new InvalidOperationException("Using resource must be an object");
            object method = resource.Get(PropertyKey(AsyncDisposeSymbol));
            bool asyncMethod = !IsNullish(method);
            if (!asyncMethod) method = resource.Get(PropertyKey(DisposeSymbol));
            if (method is not JsFunction dispose) throw new InvalidOperationException("Using resource has no callable disposal method");
            resources.Add((resource, dispose, true, asyncMethod));
            return value;
        }
        internal void Defer(JsFunction callback, bool asynchronous) => resources.Add((Undefined, callback, asynchronous, asynchronous));
        internal object DisposeAsync()
        {
            object pending = Error; bool failed = HasError;
            Error = null; HasError = false;
            var result = new JsPromise();
            void Record(object reason)
            {
                if (failed) {
                    var combined = new JsCaughtError("SuppressedError", "An error was suppressed during disposal.");
                    combined.DefineHidden("error", reason); combined.DefineHidden("suppressed", pending); pending = combined;
                } else {pending = reason; failed = true;}
            }
            void Advance()
            {
                while (resources.Count != 0) {
                    int index = resources.Count - 1;
                    var resource = resources[index]; resources.RemoveAt(index);
                    object value;
                    try { value = resource.Dispose == null ? Undefined : resource.Dispose.InvokeWithReceiver(resource.Value, Array.Empty<object>()); }
                    catch (Exception exception) {
                        object reason = CaughtValue(exception);
                        if (resource.Await && !resource.AsyncMethod) {
                            // The async-from-sync disposal wrapper rejects a
                            // promise even when its synchronous method throws.
                            var rejected = new JsPromise(); rejected.Settle(reason, true);
                            rejected.Then(new PromiseContinuationReaction((failure, _) => { Record(failure); Advance(); }));
                            return;
                        }
                        Record(reason); continue;
                    }
                    if (!resource.Await) continue;
                    var awaited = new JsPromise();
                    // A synchronous fallback ignores its return value.
                    awaited.ResolveValue(resource.AsyncMethod ? value : Undefined);
                    awaited.Then(new PromiseContinuationReaction((reason, rejected) => { if (rejected) Record(reason); Advance(); }));
                    return;
                }
                result.Settle(failed ? pending : Undefined, failed);
            }
            Advance();
            return result;
        }
        internal object Dispose()
        {
            object pending = Error; bool failed = HasError;
            Error = null; HasError = false;
            while (resources.Count != 0) {
                int index = resources.Count - 1;
                var resource = resources[index]; resources.RemoveAt(index);
                try { resource.Dispose.InvokeWithReceiver(resource.Value, Array.Empty<object>()); }
                catch (Exception exception) {
                    object reason = CaughtValue(exception);
                    if (failed) {
                        var combined = new JsCaughtError("SuppressedError", "An error was suppressed during disposal.");
                        combined.DefineHidden("error", reason); combined.DefineHidden("suppressed", pending);
                        pending = combined;
                    } else { pending = reason; failed = true; }
                }
            }
            if (failed) throw MakeThrown(pending);
            return Undefined;
        }
    }
    static class UsingFunctions
    {
        internal static readonly JsFunction AddAsync = new((FunctionBody)(static args => ((UsingResources)FunctionArgument(args, 0)).AddAsync(FunctionArgument(args, 1))), null, "", 2);
        internal static readonly JsFunction DisposeAsync = new((FunctionBody)(static args => ((UsingResources)FunctionArgument(args, 0)).DisposeAsync()), null, "", 1);
        internal static readonly JsFunction Stack = new((FunctionBody)(static _ => new UsingResources()), null, "", 0);
        internal static readonly JsFunction Add = new((FunctionBody)(static args => ((UsingResources)FunctionArgument(args, 0)).Add(FunctionArgument(args, 1))), null, "", 2);
        internal static readonly JsFunction Error = new((FunctionBody)(static args => {
            var stack = (UsingResources)FunctionArgument(args, 0); stack.Error = FunctionArgument(args, 1); stack.HasError = true; return Undefined;
        }), null, "", 2);
        internal static readonly JsFunction Dispose = new((FunctionBody)(static args => ((UsingResources)FunctionArgument(args, 0)).Dispose()), null, "", 1);
    }
}
