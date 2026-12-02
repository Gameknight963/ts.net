public static class NumericArrayConstructors
{
    sealed class OtherConstructor() : JsFunction(null, null, "other", 1)
    {
        internal readonly object Marker = new();
        internal double? Value;
        internal int Calls;
        public override object Construct0() { Calls++; return Marker; }
        public override object ConstructNumber1(double? value) { Calls++; Value = value; return Marker; }
    }
    static void Require(bool condition, string message) { if (!condition) throw new Exception(message); }
    internal static void Check()
    {
        object constructor = Js.BuiltinNamespace("Array");
        var empty = (JsArray)Js.MlirConstructNumericArray0(constructor);
        Require(empty is TaggedArray && empty.Length() == 0, "Numeric empty construction did not choose tagged storage");
        var sized = (JsArray)Js.MlirConstructNumericArray1(constructor, 3);
        Require(sized is TaggedArray && sized.Length() == 3 && !sized.HasElement(0) && !sized.HasElement(2), "Numeric length construction changed holes");
        Require(ReferenceEquals(sized.Get("constructor"), constructor), "Array constructor/prototype identity changed");
        sized.Set("1", "mixed");
        Js.IndexSetNumberKeyValue(sized, 2, 5);
        Require(Equals(sized.Get("1"), "mixed") && Equals(sized.Get("2"), 5d), "Mixed aliases lost array values");
        var missing = (JsArray)Js.MlirConstructNumericArray1(constructor, null);
        Require(missing.Length() == 1 && missing.HasElement(0) && ReferenceEquals(missing.Get("0"), Js.Undefined), "Array(undefined) became a hole or empty array");
        foreach (double length in new[] { -1d, .5, double.NaN, double.PositiveInfinity, 4294967296d }) {
            bool threw = false;
            try { Js.MlirConstructNumericArray1(constructor, length); } catch (InvalidOperationException) { threw = true; }
            Require(threw, "Invalid array length accepted");
        }
        var sparse = (JsArray)Js.MlirConstructNumericArray1(constructor, 4294967295d);
        Require(sparse.Length() == 4294967295d && !sparse.HasElement(4294967294), "Sparse maximum length changed");
        var other = new OtherConstructor();
        Require(ReferenceEquals(Js.MlirConstructNumericArray0(other), other.Marker) && other.Calls == 1, "Custom zero-argument constructor bypassed");
        Require(ReferenceEquals(Js.MlirConstructNumericArray1(other, null), other.Marker) && other.Calls == 2 && other.Value == null, "Custom numeric constructor lost undefined");
        var prototype = (TsObject)Js.Get(constructor, "prototype");
        int calls = 0;
        var descriptor = new JsDynamicObject();
        descriptor.Set("set", new JsFunction((FunctionBody)(_ => { calls++; return Js.Undefined; }), null, "setter", 1));
        descriptor.Set("configurable", true);
        object objectNamespace = Js.BuiltinNamespace("Object");
        Js.CallMethod(Js.Get(objectNamespace, "defineProperty"), objectNamespace, [prototype, "43", descriptor]);
        try {
            var tagged = new TaggedArray(64);
            tagged.SetNumberAt(32, 1); // Force conversion to ordinary sparse backing storage.
            Js.CallMethod(Js.Get(objectNamespace, "setPrototypeOf"), objectNamespace, [tagged, null!]);
            tagged.SetNumberAt(43, 2);
            tagged.DeleteOwn("43");
            tagged.SetReferenceAt(43, "mixed");
            tagged.DeleteOwn("43");
            tagged.Set("43", "general");
            Require(calls == 0 && tagged.HasElement(43) && Equals(tagged.Get("43"), "general"), "Inner backing storage consulted the wrong prototype");
            var inherited = new TaggedArray(64);
            inherited.SetNumberAt(32, 1);
            inherited.SetNumberAt(43, 2);
            Require(calls == 1 && !inherited.HasElement(43), "Outer inherited setter changed or ran twice");
        } finally { prototype.DeleteOwn("43"); }
        Console.WriteLine("PASS guarded numeric array constructors, mixed aliases and materialized prototype ownership");
    }
}
