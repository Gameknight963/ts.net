using System.Collections.Generic;

public sealed class TypedNumberStringArray
{
    enum SlotKind : byte { Hole, Undefined, Number, String, Null, Boolean }

    readonly struct Slot(SlotKind kind, double number = 0, string text = null)
    {
        internal SlotKind Kind => kind;
        internal static Slot FromNumber(double? value) =>
            value is double number ? new(SlotKind.Number, number) : new(SlotKind.Undefined);
        internal static Slot FromString(string value) =>
            value == null ? new(SlotKind.Undefined) : new(SlotKind.String, text: value);
        internal static Slot FromPrimitive(PrimitiveValue value) => value.Kind switch
        {
            PrimitiveValue.Tag.Number => FromNumber(PrimitiveValue.AsNumber(value)),
            PrimitiveValue.Tag.String => FromString(PrimitiveValue.AsString(value)),
            PrimitiveValue.Tag.Boolean => new(SlotKind.Boolean, PrimitiveValue.AsBoolean(value) ? 1 : 0),
            PrimitiveValue.Tag.Null => new(SlotKind.Null),
            PrimitiveValue.Tag.Undefined => new(SlotKind.Undefined),
            _ => throw new System.InvalidOperationException("Unsupported primitive value")
        };
        internal double ToNumber() => kind switch
        {
            SlotKind.Number => number,
            SlotKind.String => Js.Number(text),
            SlotKind.Boolean => number,
            SlotKind.Null => 0,
            _ => double.NaN
        };
        internal PrimitiveValue ToPrimitive() => kind switch
        {
            SlotKind.Number => PrimitiveValue.Number(number),
            SlotKind.String => PrimitiveValue.String(text),
            SlotKind.Boolean => PrimitiveValue.Boolean(number != 0),
            SlotKind.Null => PrimitiveValue.Null(),
            _ => PrimitiveValue.Undefined()
        };
    }

    readonly struct MissingSlot : IArrayMissing<Slot>
    {
        public static Slot Missing => default;
    }

    ArrayStorage<Slot, MissingSlot> elements;
    Dictionary<double, Slot> numericProperties;
    Slot undefinedProperty;

    TypedNumberStringArray(uint length)
    {
        elements = new((int)System.Math.Min(length, int.MaxValue)) { Length = length };
    }

    TypedNumberStringArray(ArrayStorage<Slot, MissingSlot> elements) => this.elements = elements;

    public static TypedNumberStringArray Slice(TypedNumberStringArray array, double? start, double? end)
    {
        ref var elements = ref array.elements;
        uint first = JsArray.SliceBound(start.GetValueOrDefault(), elements.Length);
        uint last = end.HasValue ? JsArray.SliceBound(end.Value, elements.Length) : elements.Length;
        return new(elements.Slice(first, last > first ? last - first : 0));
    }

    public static TypedNumberStringArray Create(double length) => new(JsArray.CheckedLength(length));

    public static double Length(TypedNumberStringArray array) => array.elements.Length;

    public static PrimitiveValue ReadIteration(TypedNumberStringArray array, double index) =>
        array.Read(index).ToPrimitive();

    public static PrimitiveValue ReadValue(TypedNumberStringArray array, double? key) =>
        array.Read(key).ToPrimitive();

    Slot Read(double? key)
    {
        if (key is not double number) return undefinedProperty;
        return JsArray.Index(number, out uint index) ? elements.Get(index) : numericProperties?.GetValueOrDefault(number) ?? default;
    }

    void Write(double? key, Slot value)
    {
        if (key is not double number) undefinedProperty = value;
        else if (JsArray.Index(number, out uint index)) elements.Set(index, value);
        else (numericProperties ??= [])[number] = value;
    }

    public static void WriteNumber(TypedNumberStringArray array, double? key, double? value) =>
        array.Write(key, Slot.FromNumber(value));

    public static void WriteString(TypedNumberStringArray array, double? key, string value) =>
        array.Write(key, Slot.FromString(value));

    double Push(Slot value)
    {
        uint index = elements.Length;
        if (index != uint.MaxValue)
        {
            elements.Set(index, value);
            return elements.Length;
        }
        Write(index, value);
        return TypedNumberArray.CheckPushLength((double)index + 1);
    }

    public static double PushNumber(TypedNumberStringArray array, double? value) => array.Push(Slot.FromNumber(value));

    public static double PushString(TypedNumberStringArray array, string value) => array.Push(Slot.FromString(value));
    public static double PushPrimitive(TypedNumberStringArray array, PrimitiveValue value) => array.Push(Slot.FromPrimitive(value));

    public static void DiscardPop(TypedNumberStringArray array)
    {
        if (array.elements.Length == 0) return;
        uint index = array.elements.Length - 1;
        array.elements.Remove(index);
        array.elements.Length = index;
    }

    public static double Update(TypedNumberStringArray array, double? key, bool increment, bool prefix)
    {
        double previous = array.Read(key).ToNumber();
        double next = previous + (increment ? 1 : -1);
        array.Write(key, Slot.FromNumber(next));
        return prefix ? next : previous;
    }

    public static string TypeOf(TypedNumberStringArray array, double? key) => array.Read(key).Kind switch
    {
        SlotKind.Number => "number",
        SlotKind.String => "string",
        SlotKind.Boolean => "boolean",
        SlotKind.Null => "object",
        _ => "undefined"
    };
}
