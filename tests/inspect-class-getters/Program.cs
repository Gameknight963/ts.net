using System;
using System.Runtime.CompilerServices;
try {
foreach (bool read in new[] {false, true}) {
    var state = Setup(read);
    if (!state.Owner.Prototype.DeleteOwn("value")) throw new Exception("Getter deletion failed");
    for (int i=0;i<3;i++) {GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();}
    if (state.Getter.TryGetTarget(out _)) throw new Exception("Getter cache retains a deleted function");
    GC.KeepAlive(state.Owner); GC.KeepAlive(state.Instance);
    Console.WriteLine("PASS deleted getter is collectible with class alive; read=" + read);
}
var sharedState = Setup(false);
var shared = new JsFunction((FunctionBody)(static _ => 17d), null, "value", 0);
Js.DefineSimpleClassGetter(sharedState.Owner, "value", shared, 1);
if (Js.MatchesSimpleClassGetter(sharedState.Instance, 1)) throw new Exception("Shared delegate type was accepted as a source getter");
Console.WriteLine("PASS shared runtime function types use the ordinary getter path");

foreach (bool read in new[] {false, true}) {
    var state = SetupIndexed(read);
    if (!state.Array.DeleteOwn("1")) throw new Exception("Indexed getter deletion failed");
    for (int i=0;i<3;i++) {GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();}
    if (state.Getter.TryGetTarget(out _)) throw new Exception("Numeric index cache retains a deleted getter");
    GC.KeepAlive(state.Array);
    Console.WriteLine("PASS deleted indexed getter is collectible with array alive; read=" + read);
}
var sparse = new NumberArray(0);
sparse.ReservePushes(100000);
for (int i=0;i<100000;i++) sparse.PushNumber(i);
sparse.SetLength(1);sparse.SetLength(100000);
sparse.DefineAccessor("1",new JsFunction((FunctionBody)(static _=>7d),null,"",0),1);
object map = Js.Get(sparse,"map");object[] mapArgs = {new IdentityNumberCallback()};
for (int i=0;i<10;i++) Js.CallMethod(map,sparse,mapArgs);
long allocatedBefore=GC.GetAllocatedBytesForCurrentThread();
var mapped=(JsArray)Js.CallMethod(map,sparse,mapArgs);
long allocated=GC.GetAllocatedBytesForCurrentThread()-allocatedBefore;
if (allocated>65536 || mapped.Length()!=100000 || !mapped.HasElement(1) || mapped.HasElement(2))
    throw new Exception("Sparse getter map allocated dense storage or lost holes: "+allocated);
Console.WriteLine("PASS sparse getter map preserves holes without dense allocation: "+allocated+" bytes");
} catch (Exception error) {Console.Error.WriteLine(error);Environment.ExitCode=1;}

[MethodImpl(MethodImplOptions.NoInlining)]
static (JsClassFunction Owner, object Instance, WeakReference<JsFunction> Getter) Setup(bool read) {
    var fields = new JsFunction((FunctionBody)(static _ => Js.Undefined), null, "", 0);
    var owner = new JsClassFunction("Holder", (FunctionBody)(static _ => new Sample()), fields, null, null, false);
    var getter = new SourceGetter();
    Js.DefineSimpleClassGetter(owner, "value", getter, 0);
    object instance = owner.Construct(Array.Empty<object>());
    if (read && !Js.MatchesSimpleClassGetter(instance, 0)) throw new Exception("Default getter was not recognized");
    return (owner, instance, new WeakReference<JsFunction>(getter));
}
[MethodImpl(MethodImplOptions.NoInlining)]
static (NumberArray Array, WeakReference<JsFunction> Getter) SetupIndexed(bool read) {
    var source = new NumberArray(3);
    for (int i=0;i<3;i++) source.InitializeLiteralNumber(i,i);
    var getter = new JsFunction((FunctionBody)(static _ => 7d), null, "", 0);
    source.DefineAccessor("1",getter,1);
    if (read && source.GetNumberAt(1)!=7d) throw new Exception("Indexed getter read failed");
    return (source,new WeakReference<JsFunction>(getter));
}
sealed class Sample : JsClassInstance { }
sealed class SourceGetter() : JsFunction((FunctionBody)(static _ => 13d), null, "value", 0) { }

sealed class IdentityNumberCallback():JsFunction(null,null,"",1) {
    public override bool SupportsArrayNumber()=>true;
    public override bool SupportsNumberResult()=>true;
    public override bool HasPureNumericBody()=>true;
    public override double? InvokeNumber2(double? first,double? second)=>first;
}
