public static class NumericArrayWrites
{
    sealed class CustomArray() : JsArray(0)
    {
        internal string Key = null!;
        internal double? Value;
        public override bool TrySetNumberProperty(string key, double? value) { Key = key; Value = value; return true; }
        public override object Set(string key, object value) => throw new Exception("Subclass numeric-property entry bypassed");
    }
    sealed class CustomObject : TsObject
    {
        internal string Key = null!;
        internal double? Value;
        public override bool TrySetNumberProperty(string key, double? value) { Key = key; Value = value; return true; }
        public override object Get(string key) => throw new NotSupportedException();
        public override object Set(string key, object value) => throw new Exception("Object numeric-property entry bypassed");
    }
    internal static void Check()
    {
        foreach (JsArray array in new JsArray[] { new JsArray(0), new NumberArray(0), new TaggedArray(0) }) {
            Js.IndexSetNumberKeyValue(array, -0d, -0d);
            if (BitConverter.DoubleToInt64Bits((double)array.Get("0")) != long.MinValue || array.Length() != 1)
                throw new Exception("Numeric array write changed signed zero or length");
            Js.IndexSetNumberKeyValue(array, 2, null);
            if (!ReferenceEquals(array.Get("2"), Js.Undefined) || !array.HasElement(2) || array.HasElement(1))
                throw new Exception("Numeric array write changed holes/undefined");
            Js.IndexSetNumberKeyValue(array, 0, double.NaN);
            if (!double.IsNaN((double)array.Get("0"))) throw new Exception("Numeric array write changed NaN");
            Js.IndexSetNumberKeyValue(array, int.MaxValue, 7);
            if (!Equals(array.Get(int.MaxValue.ToString()), 7d) || array.Length() != (double)int.MaxValue + 1)
                throw new Exception("Sparse numeric array write changed");
        }
        var subclass = new CustomArray();
        Js.IndexSetNumberKeyValue(subclass, 0, 3);
        if (subclass.Key != "0" || subclass.Value != 3 || subclass.Length() != 0)
            throw new Exception("Subclass fallback changed");
        var other = new CustomObject();
        Js.IndexSetNumberKeyValue(other, 1, 4);
        if (other.Key != "1" || other.Value != 4) throw new Exception("Arbitrary receiver fallback changed");

        var tagged = new TaggedArray(new object[] { 1d, 2d, 3d });
        object copy = tagged.Get("copyWithin");
        Js.CallMethod(copy, tagged, new object[] { 0d, 0d, 3d });
        byte[] tags = tagged.TryTags(3);
        tags[1] = 0;
        Js.CallMethod(copy, tagged, new object[] { 0d, 1d, 2d });
        if (tagged.HasElement(0))
            throw new Exception("Numeric copy reused a prefix verified before the tags were exported");

        Console.WriteLine("PASS numeric array index writes, storage layouts, sparse values and exact subclass fallbacks");
    }
}
