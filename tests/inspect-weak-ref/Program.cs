using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

static class Program
{
    static object Deref(TsObject reference) => Js.CallMethod(reference.Get("deref"), reference, Array.Empty<object>());
    [MethodImpl(MethodImplOptions.NoInlining)]
    static (TsObject Reference, WeakReference Witness) Create(bool symbol = false)
    {
        object target = symbol ? ((JsFunction)Js.BuiltinNamespace("Symbol")).InvokeWithReceiver(Js.Undefined, new object[] { "weak" }) : new JsDynamicObject();
        return ((TsObject)((JsFunction)Js.BuiltinNamespace("WeakRef")).Construct(new object[] { target }), new WeakReference(target));
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static (TsObject Reference, WeakReference Witness, List<object> Holder) CreateHeld()
    {
        var pair = Create(); return (pair.Reference, pair.Witness, new List<object> { pair.Witness.Target });
    }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static void RetainAndDrop(TsObject reference, List<object> holder) { Deref(reference); holder.Clear(); }
    static void Collect() { for (int i = 0; i < 3; i++) { GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect(); } }
    static void Check(bool condition, string message) { if (!condition) throw new Exception(message); }
    [MethodImpl(MethodImplOptions.NoInlining)]
    static WeakReference AttachCapturedHandler(TsObject pending)
    {
        var target = new JsDynamicObject();
        var witness = new WeakReference(target);
        var fulfilled = new JsFunction((FunctionBody)(_ => {
            GC.KeepAlive(target); return Js.Undefined;
        }), null, "", 1);
        var rejected = new JsFunction((FunctionBody)(_ => Js.Undefined), null, "", 1);
        Js.CallMethod(pending.Get("then"), pending, new object[] {fulfilled, rejected});
        return witness;
    }
    static void CheckPromiseJobs()
    {
        (TsObject Reference, WeakReference Witness) created = default;
        bool checkedNextJob = false;
        Check(Js.Run(() => {
            JsFunction finish = null;
            var executor = new JsFunction((FunctionBody)(args => {
                finish = (JsFunction)args[0]; return Js.Undefined;
            }), null, "", 1);
            var pending = (TsObject)((JsFunction)Js.BuiltinNamespace("Promise")).Construct(new object[] {executor});
            var captured = AttachCapturedHandler(pending);
            var first = new JsFunction((FunctionBody)(_ => {
                created = Create();
                Collect(); Check(created.Witness.IsAlive, "A promise callback must retain its WeakRef target for its job");
                return Js.Undefined;
            }), null, "", 1);
            var second = new JsFunction((FunctionBody)(_ => {
                Collect(); Check(!created.Witness.IsAlive, "A WeakRef target must be collectible before the next promise callback");
                Check(!captured.IsAlive, "A completed promise callback must release its captures before the next callback");
                checkedNextJob = true; return Js.Undefined;
            }), null, "", 1);
            Js.CallMethod(pending.Get("then"), pending, new object[] {first});
            Js.CallMethod(pending.Get("then"), pending, new object[] {second});
            finish.InvokeWithReceiver(Js.Undefined, new object[] {1d});
        }) == 0, "Promise callback WeakRef checks failed");
        Check(checkedNextJob, "Both promise callbacks must run");
        GC.KeepAlive(created.Reference);
    }
    static void Main()
    {
        (TsObject Reference, WeakReference Witness) created = default;
        Check(Js.Run(() => { created = Create(); Collect(); Check(created.Witness.IsAlive, "Construction must retain its target for the current job"); }) == 0, "Construction job failed");
        Collect(); Check(!created.Witness.IsAlive, "WeakRef retained its target after the job");
        Check(Js.IsUndefined(Deref(created.Reference)), "Collected targets must return undefined");
        (TsObject Reference, WeakReference Witness) createdSymbol = default;
        Check(Js.Run(() => { createdSymbol = Create(true); Collect(); Check(createdSymbol.Witness.IsAlive, "Construction must retain its symbol for the current job"); }) == 0, "Symbol construction job failed");
        Collect(); Check(!createdSymbol.Witness.IsAlive, "WeakRef retained its symbol after the job");
        Check(Js.IsUndefined(Deref(createdSymbol.Reference)), "Collected symbols must return undefined");
        var live = CreateHeld();
        Check(Js.Run(() => { }) == 0, "Initial job failed");
        Check(Js.Run(() => { RetainAndDrop(live.Reference, live.Holder); Collect(); Check(live.Witness.IsAlive, "deref must retain its result for the current job"); }) == 0, "deref job failed");
        Collect(); Check(!live.Witness.IsAlive, "deref retained its target after the job");
        Check(Js.IsUndefined(Deref(live.Reference)), "Collected deref target must return undefined");
        CheckPromiseJobs();
        GC.KeepAlive(createdSymbol.Reference); GC.KeepAlive(created.Reference); GC.KeepAlive(live.Reference);
        Console.WriteLine("PASS WeakRef targets survive their job and are collectible afterward");
    }
}
