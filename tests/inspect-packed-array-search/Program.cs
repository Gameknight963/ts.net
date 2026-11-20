try {
    TaggedArray Create(int count) => new(Enumerable.Range(0, count).Select(i => (object)(double)i).ToArray());
    object start = 0d;
    var warm = Create(32);
    for (int i = 0; i < 100; i++) Js.ArraySearchNumber(warm, 31, start, false);
    var source = Create(10000);
    var tags = source.TryTags(10000) ?? throw new Exception("Fixture has no compact storage");
    long before = GC.GetAllocatedBytesForCurrentThread();
    double found = Js.ArraySearchNumber(source, 9999, start, false);
    long allocated = GC.GetAllocatedBytesForCurrentThread() - before;
    if (found != 9999 || allocated > 256 || !ReferenceEquals(source.TryTags(10000), tags))
        throw new Exception($"Search should preserve numeric storage within 256 bytes, got {found}, {allocated} bytes");
    before = GC.GetAllocatedBytesForCurrentThread();
    for (int i = 0; i < 1000; i++)
        if (Js.ArraySearchNumber(source, 9999, start, false) != 9999) throw new Exception("Search lost a value");
    if (GC.GetAllocatedBytesForCurrentThread() != before) throw new Exception("Repeated numeric searches allocated");
    if (Js.ArraySearch(source, "9999", start, false) != -1 || Js.ArraySearch(source, Js.GetUndefined(), start, true) != -1)
        throw new Exception("Numeric storage matched a non-number");
    source.SetNumberAt(50, double.NaN); source.SetNumberAt(0, -0d);
    if (Js.ArraySearchNumber(source, double.NaN, start, false) != -1 || Js.ArraySearchNumber(source, double.NaN, start, true) != 50 || Js.ArraySearchNumber(source, 0, start, false) != 0)
        throw new Exception("NaN or zero comparison changed");
    if (!ReferenceEquals(source.TryTags(10000), tags)) throw new Exception("Special numeric searches materialized storage");
    source.SetReferenceAt(60, Js.GetUndefined());
    if (Js.ArraySearchNumber(source, null, start, false) != 60) throw new Exception("Mixed-storage fallback lost undefined");
    Console.WriteLine($"PASS first numeric search: {allocated} bytes; repeated searches allocate nothing and preserve compact storage");
} catch (Exception error) { Console.Error.WriteLine(error); Environment.ExitCode = 1; }
