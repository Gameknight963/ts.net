using System.Reflection;
try {
_=typeof(Js).Assembly;
var assembly=Assembly.LoadFile(Path.GetFullPath(args[0]));
var method=assembly.GetType("Program")!.GetMethods().Single(m=>m.Name.StartsWith("work_f"));
var work=method.CreateDelegate<Func<double?,double?>>();
for(int i=0;i<30;i++)work(1000);
long before=GC.GetAllocatedBytesForCurrentThread();
var result=work(2000000);
long allocated=GC.GetAllocatedBytesForCurrentThread()-before;
if(result!=2000000 || allocated>8192)throw new Exception($"Numeric property update result/allocation changed: {result}, {allocated}");
Console.WriteLine($"PASS two million numeric property updates: {allocated} bytes");

var guardedRecord = new JsDynamicObject();
guardedRecord.Set("value", 1d);
var guardedToken = Js.BeginNumberPropertyWrite(guardedRecord, "value");
if (guardedToken == null) throw new Exception("Ordinary numeric property did not pass its write guard");
Js.FinishNumberPropertyWrite(guardedToken, 9);
if (Js.ReadNumberPropertyWrite(guardedToken) != 9d || !Equals(guardedRecord.Get("value"), 9d)) throw new Exception("Guarded write leaked a cell or retained its old number box");
var guardedWarmup=System.Diagnostics.Stopwatch.StartNew();
do {RewriteNumbers(guardedRecord,1000);} while(guardedWarmup.ElapsedMilliseconds<250);
long guardedStart = GC.GetAllocatedBytesForCurrentThread();
RewriteNumbers(guardedRecord, 100000);
long guardedBytes=GC.GetAllocatedBytesForCurrentThread()-guardedStart;
if (guardedBytes != 0) throw new Exception($"Repeated guarded property writes allocate: {guardedBytes} bytes");
var overriddenRecord = new NumberWriteOverride();
overriddenRecord.Set("value", 1d);
if (Js.BeginNumberPropertyWrite(overriddenRecord, "value") != null || overriddenRecord.Reads != 0)
    throw new Exception("Numeric write guard bypassed a CLR override or invoked Get");
var droppedRecord = DropPropertyWriteReceiver();
CollectPropertyReceivers();
if (droppedRecord.Item2.IsAlive) throw new Exception("Numeric write token retained its receiver");
Js.FinishNumberPropertyWrite(droppedRecord.Item1, 7);
Console.WriteLine("PASS guarded numeric writes preserve values, avoid allocations, reject CLR overrides, and release receivers");
[System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
static (object, WeakReference) DropPropertyWriteReceiver() {
    var receiver = new JsDynamicObject(); receiver.Set("value", 1d);
    return (Js.BeginNumberPropertyWrite(receiver, "value"), new WeakReference(receiver));
}
static void RewriteNumbers(JsDynamicObject receiver,int count) {
    for(int i=0;i<count;i++)Js.FinishNumberPropertyWrite(Js.BeginNumberPropertyWrite(receiver,"value"),i);
}
static void CollectPropertyReceivers() {
    for (int i=0;i<3;i++){GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();}
}
}
catch(Exception error){Console.Error.WriteLine(error);Environment.ExitCode=1;}
sealed class NumberWriteOverride : JsDynamicObject
{
    public int Reads;
    public override object Get(string key) { Reads++; return 99d; }
}
