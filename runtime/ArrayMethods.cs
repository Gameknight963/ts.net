using System;

public static partial class Js
{
    sealed class ArrayMethod(string name, int mode, int length) : JsFunction((FunctionBody)(static _ => throw new InvalidOperationException("Array method requires a receiver")), null, name, length)
    {
        object Execute(object receiver, object[] args)
        {
            return mode switch
            {
                0 => ArrayPush(receiver, args),
                1 => ArrayPop(receiver),
                2 => SliceArrayLike(receiver, FunctionArgument(args, 0), FunctionArgument(args, 1)),
                3 => ReverseArrayLike(receiver),
                4 => SearchArrayLike(receiver, FunctionArgument(args, 0), FunctionArgument(args, 1), false),
                _ => BoxBoolean(SearchArrayLike(receiver, FunctionArgument(args, 0), FunctionArgument(args, 1), true) >= 0)
            };
        }
        public override object InvokeWithReceiver(object receiver, object[] args) => Execute(receiver, args);
        public override object InvokeReceiverArgument1(object receiver, object value) => mode == 0
            ? (object)ArrayPushOne(receiver, value) : base.InvokeReceiverArgument1(receiver, value);
        public override double? InvokeMethodNumber0(object receiver) => Cast<double?>(Execute(receiver, Array.Empty<object>()), "Function result violates number type");
        public override double? InvokeMethodNumber1(object receiver, double? first) => Cast<double?>(Execute(receiver, new[] { BoxNumber(first) }), "Function result violates number type");
        public override double? InvokeMethodNumber2(object receiver, double? first, double? second) => Cast<double?>(Execute(receiver, new[] { BoxNumber(first), BoxNumber(second) }), "Function result violates number type");
    }
    static class ArrayMethods
    {
        internal static readonly JsFunction Map = new ArrayCallbackFunction<MapCallbackKind>("map"), Filter = new ArrayCallbackFunction<FilterCallbackKind>("filter"), ForEach = new ArrayCallbackFunction<ForEachCallbackKind>("forEach"), Every = new ArrayCallbackFunction<EveryCallbackKind>("every"), Some = new ArrayCallbackFunction<SomeCallbackKind>("some");
        internal static readonly JsFunction Find = new ArrayCallbackFunction<FindCallbackKind>("find"), FindIndex = new ArrayCallbackFunction<FindIndexCallbackKind>("findIndex"), FindLast = new ArrayCallbackFunction<FindLastCallbackKind>("findLast"), FindLastIndex = new ArrayCallbackFunction<FindLastIndexCallbackKind>("findLastIndex");
        internal static readonly JsFunction Fill = new ArrayFillFunction(), CopyWithin = new ArrayCopyWithinFunction();
        internal static readonly JsFunction ToSorted = new ArrayToSortedFunction(), Sort = new ArrayToSortedFunction(true);
        internal static readonly JsFunction Keys = new ArrayIteratorFunction("keys", 1), Values = new ArrayIteratorFunction("values", 0), Entries = new ArrayIteratorFunction("entries", 2);
        internal static readonly JsFunction LocaleString = new ArrayLocaleFunction();
        internal static readonly JsFunction Concat = new ArrayConcatFunction();
        internal static readonly JsFunction Shift = new ArrayShiftFunction(false), Unshift = new ArrayShiftFunction(true);
        internal static readonly JsFunction ToSpliced = new ArrayToSplicedFunction(), Splice = new ArrayToSplicedFunction(true);
        internal static readonly JsFunction ToReversed = new ArrayCopyFunction("toReversed", false), With = new ArrayCopyFunction("with", true);
        internal static readonly JsFunction LastIndexOf = new ArrayLastIndexOfFunction();
        internal static readonly JsFunction Flat = new ArrayFlattenFunction("flat", false), FlatMap = new ArrayFlattenFunction("flatMap", true);
        internal static readonly JsFunction Reduce = new ArrayReduceFunction("reduce", false), ReduceRight = new ArrayReduceFunction("reduceRight", true);
        internal static readonly JsFunction Join = new ArrayJoinFunction(), Push = new ArrayMethod("push", 0, 1), Pop = new ArrayMethod("pop", 1, 0), Slice = new ArrayMethod("slice", 2, 2), Reverse = new ArrayMethod("reverse", 3, 0), IndexOf = new ArrayMethod("indexOf", 4, 1), Includes = new ArrayMethod("includes", 5, 1);
    }
    public static bool IsArrayBuiltin(object receiver, object target, string key) => receiver is JsArray
        ? ReferenceEquals(target, ArrayMethodValue(key))
        : receiver is string && key == "slice" && ReferenceEquals(target, StringRangeTarget(key));
    internal static bool IsArrayMethod(string key) => key is "toLocaleString" or "keys" or "values" or "entries" or "concat" or "splice" or "shift" or "unshift" or "sort" or "copyWithin" or "fill" or "toSorted" or "toSpliced" or "toReversed" or "with" or "lastIndexOf" or "flat" or "flatMap" or "find" or "findIndex" or "findLast" or "findLastIndex" or "reduce" or "reduceRight" or "map" or "filter" or "forEach" or "every" or "some" or "join" or "at" or "push" or "pop" or "slice" or "reverse" or "indexOf" or "includes";
    internal static object ArrayMethodValue(string key) => key switch { "toLocaleString" => ArrayMethods.LocaleString, "keys" => ArrayMethods.Keys, "values" => ArrayMethods.Values, "entries" => ArrayMethods.Entries, "concat" => ArrayMethods.Concat, "splice" => ArrayMethods.Splice, "shift" => ArrayMethods.Shift, "unshift" => ArrayMethods.Unshift, "sort" => ArrayMethods.Sort, "copyWithin" => ArrayMethods.CopyWithin, "fill" => ArrayMethods.Fill, "toSorted" => ArrayMethods.ToSorted, "toSpliced" => ArrayMethods.ToSpliced, "toReversed" => ArrayMethods.ToReversed, "with" => ArrayMethods.With, "lastIndexOf" => ArrayMethods.LastIndexOf, "flat" => ArrayMethods.Flat, "flatMap" => ArrayMethods.FlatMap, "find" => ArrayMethods.Find, "findIndex" => ArrayMethods.FindIndex, "findLast" => ArrayMethods.FindLast, "findLastIndex" => ArrayMethods.FindLastIndex, "reduce" => ArrayMethods.Reduce, "reduceRight" => ArrayMethods.ReduceRight, "map" => ArrayMethods.Map, "filter" => ArrayMethods.Filter, "forEach" => ArrayMethods.ForEach, "every" => ArrayMethods.Every, "some" => ArrayMethods.Some, "join" => ArrayMethods.Join, "at" => ArrayAtFunction(), "push" => ArrayMethods.Push, "pop" => ArrayMethods.Pop, "slice" => ArrayMethods.Slice, "reverse" => ArrayMethods.Reverse, "indexOf" => ArrayMethods.IndexOf, "includes" => ArrayMethods.Includes, _ => Undefined };
}
