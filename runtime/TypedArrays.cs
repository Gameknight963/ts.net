using System;
using System.Collections.Generic;
using System.Globalization;
using System.Numerics;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

public static partial class Js
{
    internal static bool IsTypedArrayNumericKey(string key, out double index) =>
        TypedArrayValue.NumericKey(key, out index);

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void IncrementNumberIndex(object receiver, double? index)
    {
        if (index.HasValue && receiver is TypedArrayValue typed && typed.TryIncrementUint16(index.GetValueOrDefault())) return;
        IndexSetNumberKeyValue(receiver, index, NumberValue(IndexGetNumber(receiver, index)) + 1);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? TryMoveNumberIndex(object source, int sourceIndex, object target, int targetIndex, int replacement)
    {
        if (source is not TypedArrayValue from || target is not TypedArrayValue to ||
            !from.TryFixedUint16Element(sourceIndex, out var sourceBytes) ||
            !to.TryFixedUint16Element(targetIndex, out var targetBytes)) return null;

        // The two elements may alias. Keep the source read, target write and
        // source replacement in their original order.
        ushort previous = MemoryMarshal.Read<ushort>(sourceBytes);
        MemoryMarshal.Write(targetBytes, in previous);
        ushort updated = unchecked((ushort)replacement);
        MemoryMarshal.Write(sourceBytes, in updated);
        return previous;
    }

    static readonly string[] TypedArrayNames = { "Int8Array", "Uint8Array", "Uint8ClampedArray", "Int16Array", "Uint16Array", "Int32Array", "Uint32Array", "Float16Array", "Float32Array", "Float64Array", "BigInt64Array", "BigUint64Array" };
    static readonly Dictionary<string, JsFunction> TypedArrayConstructors = new();
    static JsFunction GetTypedArrayConstructor(string name)
    {
        if (!TypedArrayConstructors.TryGetValue(name, out var result)) TypedArrayConstructors.Add(name, result = new TypedArrayConstructor(name));
        return result;
    }
    sealed class TypedArrayValue : JsDescriptorObject
    {
        internal override object GetIndexedProperty(object key) => key is double number
            ? ReadIndex(number) : base.GetIndexedProperty(key);

        internal readonly BinaryBuffer Buffer;
        TsObject prototype;
        internal readonly int Offset, FixedCount, Size;
        internal readonly bool Tracking;
        internal bool OutOfBounds => Buffer.Detached || Buffer.Resizable && (Offset > Buffer.Bytes.Length || !Tracking && FixedCount > (Buffer.Bytes.Length - Offset) / Size);
        internal int Count => !Buffer.Detached && !Buffer.Resizable ? FixedCount : OutOfBounds ? 0 : Tracking ? (Buffer.Bytes.Length - Offset) / Size : FixedCount;
        internal readonly string Name, Kind;
        readonly TypedArrayNumberKind numberKind;
        internal TypedArrayValue(string name, BinaryBuffer buffer, int offset, int count, bool tracking = false)
        {
            Name = name; Kind = name == "Uint8ClampedArray" ? "Uint8" : name[..^5];
            numberKind = TypedArrayNumberKindFrom(Kind);
            Size = BinarySize(Kind); Buffer = buffer; Offset = offset; FixedCount = count; Tracking = tracking;
            prototype = (TsObject)GetTypedArrayConstructor(name).Get("prototype");
        }
        internal override TsObject PropertyPrototype => prototype;
        internal override void SetPrototype(TsObject value) { if (CanSetPrototype(value)) prototype = value; }
        internal object Read(int index)
        {
            if (Buffer.Detached || Buffer.Resizable && (uint)index >= (uint)Count) return Undefined;
            var bytes = Buffer.Bytes.AsSpan(Offset + index * Size, Size);
            return numberKind == TypedArrayNumberKind.None ? ReadBinary(bytes, Kind, BitConverter.IsLittleEndian) : ReadBoxedTypedArrayNumber(bytes, numberKind);
        }
        // The callback loop excludes BigInt views and supplies an integer index.
        // A previous callback may have detached or resized the buffer.
        internal double? ReadCallbackNumber(int index) => Buffer.Detached || Buffer.Resizable && (uint)index >= (uint)Count ? null :
            ReadTypedArrayNumber(Buffer.Bytes.AsSpan(Offset + index * Size, Size), numberKind);
        internal void Write(int index, object value)
        {
            if (numberKind == TypedArrayNumberKind.None) {
                BigInteger integer = BigIntValue(value, false);
                if ((uint)index < (uint)Count) WriteBinary(Buffer.Bytes.AsSpan(Offset + index * Size, Size), Kind, BitConverter.IsLittleEndian, 0, integer);
            } else WriteNumber(index, Number(value));
        }
        void WriteNumber(int index, double number)
        {
            if (Name == "Uint8ClampedArray") number = double.IsNaN(number) ? 0 : Math.Round(Math.Clamp(number, 0, 255), MidpointRounding.ToEven);
            if ((uint)index < (uint)Count) WriteTypedArrayNumber(Buffer.Bytes.AsSpan(Offset + index * Size, Size), numberKind, number);
        }
        internal void WriteNumberIndex(double index, double? value)
        {
            int position = index >= 0 && index <= int.MaxValue && index == Math.Truncate(index) ? (int)index : -1;
            WriteNumberIndex(position, value);
        }
        internal void WriteNumberIndex(int index, double? value)
        {
            // BigInt conversion throws even for an invalid or detached index.
            if (numberKind == TypedArrayNumberKind.None) { Write(index, BoxNumber(value)); return; }
            WriteNumber(index, value.GetValueOrDefault(double.NaN));
        }
        internal static bool NumericKey(string key, out double index)
        {
            if (key == "-0") { index = -1; return true; }
            return double.TryParse(key, NumberStyles.Float, CultureInfo.InvariantCulture, out index) && NumberKeyString(index) == key;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal double? ReadNumberIndex(double index) => Valid(index) ? ReadNumberAt((int)index) : null;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal double? ReadNumberIndex(int index) => (uint)index < (uint)Count ? ReadNumberAt(index) : null;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        double? ReadNumberAt(int position)
        {
            if (numberKind == TypedArrayNumberKind.Uint8) return Buffer.Bytes[Offset + position];
            if (numberKind == TypedArrayNumberKind.Int8) return unchecked((sbyte)Buffer.Bytes[Offset + position]);
            if (numberKind == TypedArrayNumberKind.None) return Cast<double?>(Read(position), "checked conversion failed");
            return ReadTypedArrayNumber(Buffer.Bytes.AsSpan(Offset + position * Size, Size), numberKind);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool TryIncrementUint16(double index)
        {
            int position = (int)index;
            if (position != index || !TryFixedUint16Element(position, out var bytes)) return false;
            ushort previous = MemoryMarshal.Read<ushort>(bytes);
            ushort next = unchecked((ushort)(previous + 1));
            MemoryMarshal.Write(bytes, in next);
            return true;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal bool TryFixedUint16Element(int index, out Span<byte> element)
        {
            if (numberKind == TypedArrayNumberKind.Uint16 && !Buffer.Resizable && !Buffer.Detached &&
                Buffer is not SharedBuffer && (uint)index < (uint)FixedCount)
            {
                element = Buffer.Bytes.AsSpan(Offset + index * sizeof(ushort), sizeof(ushort));
                return true;
            }
            element = default;
            return false;
        }
        internal object ReadIndex(double index) => Valid(index) ? Read((int)index) : Undefined;
        // Conversion can resize the buffer. Preserve the integer index and let
        // Write check the current bounds after converting the value.
        internal void WriteIndex(double index, object value) => Write(
            index >= 0 && index <= int.MaxValue && index == Math.Truncate(index) ? (int)index : -1, value);
        internal bool Valid(double index) => index >= 0 && index < Count && index == Math.Truncate(index);
        internal double? ReadNumberProperty(string key)
        {
            if (key is "length" or "byteLength" or "byteOffset" or "buffer") {
                if (!base.HasOwn(key) && TryTypedArrayGetter(PropertyPrototype, key, out var getter))
                    return getter.ReadNumber(this);
            }
            if (JsArray.Index(key, out uint index)) return ReadNumberIndex(index);
            return Cast<double?>(Get(key), "checked conversion failed");
        }
        public override object Get(string key)
        {
            if (key is "length" or "byteLength" or "byteOffset" or "buffer")
            {
                if (!base.HasOwn(key) && TryTypedArrayGetter(PropertyPrototype, key, out var getter))
                    return getter.Read(this);
            }
            return NumericKey(key, out double index) ? Valid(index) ? Read((int)index) : Undefined : base.Get(key);
        }
        public override object Set(string key, object value)
        {
            if (!NumericKey(key, out double index)) return base.Set(key, value);
            WriteIndex(index, value); return value;
        }
        public override object SetOwnValue(string key, object value) => NumericKey(key, out _) ? Set(key, value) : base.SetOwnValue(key, value);
        public override bool HasOwn(string key) => NumericKey(key, out double index) ? Valid(index) : base.HasOwn(key);
        public override bool DeleteOwn(string key) => NumericKey(key, out double index) ? !Valid(index) : base.DeleteOwn(key);
        object PropertyNames(bool enumerable)
        {
            var result = new JsArray(0);
            for (int i = 0; i < Count; i++) result.Append(i.ToString(CultureInfo.InvariantCulture));
            var extra = (JsArray)(enumerable ? base.OwnKeys() : base.ForInOwnKeys());
            for (uint i = 0; i < extra.Length(); i++) result.Append(extra.ElementAt(i));
            return result;
        }
        internal object ExtraPropertyNames() => base.ForInOwnKeys();
        public override object OwnKeys() => PropertyNames(true);
        internal override object OwnPropertyNames() => PropertyNames(false);
        internal override object ForInOwnKeys() => OwnPropertyNames();
        internal bool CanPreventExtensions => !Buffer.Resizable || Buffer is SharedBuffer && !Tracking;
    }
    static bool TryTypedArrayGetter(TsObject prototype, string key, out TypedArrayGetter getter)
    {
        for (var current = prototype; current != null; current = current.PropertyPrototype) {
            if (IsProxy(current)) { getter = null; return false; }
            if (!current.HasOwn(key)) continue;
            getter = current.TryOwnAccessor(key, out var accessor) ? accessor.Getter as TypedArrayGetter : null;
            return getter != null;
        }
        getter = null;
        return false;
    }
    public static byte[] TryUint8Buffer(object value)
    {
        if (value is not TypedArrayValue array || array.Kind is not ("Uint8" or "Uint8Clamped") || array.Offset != 0 || array.Buffer.Detached || array.Buffer.Resizable || array.FixedCount != array.Buffer.Bytes.Length || array.HasOwn("length")) return null;
        return TryTypedArrayGetter(array.PropertyPrototype, "length", out var getter) && getter.IsLength ? array.Buffer.Bytes : null;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static byte[] MlirProbeByteReadBuffer(object value)
    {
        // Numeric index reads do not consult the view's length property.
        if (value is not TypedArrayValue array || array.Kind != "Uint8" || array.Offset != 0) return null;
        var buffer = array.Buffer;
        if (buffer is SharedBuffer || buffer.Detached || buffer.Resizable) return null;
        var bytes = buffer.Bytes;
        return array.FixedCount == bytes.Length ? bytes : null;
    }
    public static bool MlirHasByteReadBuffer(byte[] bytes) => bytes != null;
    public static bool MlirTryFrameForwardByteCopy(object receiver, int symbol, int slot,
        double start, bool present, double end, double distance) =>
        receiver is MlirFrame frame && MlirTryForwardByteCopy(frame.ProbeOwnValue(symbol, slot), start, present, end, distance);

    public static bool MlirTryForwardByteCopy(object receiver, double start, bool present, double end, double distance) =>
        CanCopyForward(start, present, end, distance) &&
        TryCopyBytesForward(MlirProbeByteReadBuffer(receiver), start, end, distance);

    public static bool MlirTryTypedForwardByteCopy(byte[] bytes, double start, bool present, double end, double distance) =>
        CanCopyForward(start, present, end, distance) && TryCopyBytesForward(bytes, start, end, distance);

    static bool CanCopyForward(double start, bool present, double end, double distance) =>
        present && start >= 0 && start < end && distance > 0 && distance <= start;

    static bool TryCopyBytesForward(byte[] bytes, double start, double end, double distance)
    {
        if (bytes == null || end > bytes.Length) return false;
        int first = (int)start, last = (int)end, previous = (int)distance;
        if (start != first || end != last || distance != previous) return false;

        // Copy only from bytes that already exist when each range is read.
        int count = last - first;
        int filled = Math.Min(previous, count);
        bytes.AsSpan(first - previous, filled).CopyTo(bytes.AsSpan(first, filled));
        while (filled < count) {
            int next = Math.Min(filled, count - filled);
            bytes.AsSpan(first, next).CopyTo(bytes.AsSpan(first + filled, next));
            filled += next;
        }
        return true;
    }

    public static int MlirFrameBytePrefix(object receiver, int symbol, int slot, double first, double distance, double limit) =>
        receiver is MlirFrame frame ? MlirBytePrefix(frame.ProbeValue(symbol, slot), first, distance, limit) : -1;

    public static int MlirBytePrefix(object receiver, double first, double distance, double limit)
    {
        if (!TryBytePrefixIndices(first, distance, limit, out int left, out int gap, out int count)) return -1;
        return BytePrefix(MlirProbeByteReadBuffer(receiver), left, gap, count);
    }

    public static int MlirTypedBytePrefix(byte[] bytes, double first, double distance, double limit) =>
        TryBytePrefixIndices(first, distance, limit, out int left, out int gap, out int count)
            ? BytePrefix(bytes, left, gap, count) : -1;

    public static int MlirByteViewPrefix(ArraySegment<byte> bytes, double first, double distance, double limit) =>
        TryBytePrefixIndices(first, distance, limit, out int left, out int gap, out int count)
            ? BytePrefix(bytes.AsSpan(), left, gap, count) : -1;

    static bool TryBytePrefixIndices(double first, double distance, double limit, out int left, out int gap, out int count)
    {
        left = unchecked((int)first);
        gap = unchecked((int)distance);
        count = unchecked((int)limit);
        return left >= 0 && count > 0 && first == left && distance == gap && limit == count;
    }

    static int BytePrefix(ReadOnlySpan<byte> bytes, int left, int gap, int count)
    {
        long right = (long)left - gap;
        if (right < 0 || right > bytes.Length - count || left > bytes.Length - count) return -1;
        return bytes.Slice(left, count).CommonPrefixLength(bytes.Slice((int)right, count));
    }

    public static byte[] MlirProbeInt32WriteBuffer(object value, int limit)
    {
        if (value is not TypedArrayValue array || array.Kind is not ("Int32" or "Uint32") ||
            array.Offset != 0 || limit <= 0 || limit > array.FixedCount) return null;
        var buffer = array.Buffer;
        if (buffer is SharedBuffer || buffer.Detached || buffer.Resizable) return null;
        var bytes = buffer.Bytes;
        return (long)array.FixedCount * sizeof(int) == bytes.Length ? bytes : null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static void MlirWriteInt32Buffer(byte[] bytes, int index, double value)
    {
        System.Runtime.InteropServices.MemoryMarshal.Cast<byte, int>(bytes.AsSpan())[index] = ToInt32(value);
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirReadByteNumber(byte[] bytes, double index)
    {
        int position = BytePosition(bytes, index);
        return position >= 0 ? bytes[position] : null;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirReadByteOrZero(byte[] bytes, double index)
    {
        int position = BytePosition(bytes, index);
        return position >= 0 ? bytes[position] : 0;
    }

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static double? MlirReadByteNumberAtLong(byte[] bytes, long index) =>
        (ulong)index < (uint)bytes.Length ? bytes[(int)index] : null;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirReadByteOrZeroAtLong(byte[] bytes, long index) =>
        (ulong)index < (uint)bytes.Length ? bytes[(int)index] : 0;

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    static int BytePosition(byte[] bytes, double index)
    {
        int position = unchecked((int)index);
        return index == position && (uint)position < (uint)bytes.Length ? position : -1;
    }
    public static int MlirByteWindowPosition(byte[] bytes, double index, bool present, int first, int last)
    {
        int position = unchecked((int)index);
        return bytes != null && present && position >= 0 && index == position &&
            (long)position + first >= 0 && (long)position + last < bytes.Length ? position : -1;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirTypedByteWindowPosition(byte[] bytes, double index, int first, int last)
    {
        int position = unchecked((int)index);
        return bytes != null && position >= 0 && index == position &&
            (long)position + first >= 0 && (long)position + last < bytes.Length ? position : -1;
    }
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirReadByteAt(byte[] bytes, int index) => bytes[index];

    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    public static int MlirReadTypedByteAtUnchecked(byte[] bytes, int index) =>
        Unsafe.Add(ref MemoryMarshal.GetArrayDataReference(bytes), (nint)(uint)index);

    public static int Float64BufferLength(byte[] bytes) => bytes.Length / 8;
    public static byte[] TryFloat64Buffer(object value)
    {
        if (value is not TypedArrayValue array || array.Kind != "Float64" || array.Offset != 0 || array.Buffer.Detached || array.Buffer.Resizable || (long)array.FixedCount * 8 != array.Buffer.Bytes.Length || array.HasOwn("length")) return null;
        return TryTypedArrayGetter(array.PropertyPrototype, "length", out var getter) && getter.IsLength ? array.Buffer.Bytes : null;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    public static double ReadFloat64Buffer(byte[] bytes, int index) => BitConverter.ToDouble(bytes.AsSpan(index * 8, 8));
    static TypedArrayValue RequireTypedArray(object value) => value as TypedArrayValue ?? throw new InvalidOperationException("Typed array receiver required");
    static TypedArrayValue RequireTypedArrayMethod(object value)
    {
        var array = RequireTypedArray(value);
        if (array.OutOfBounds) throw new InvalidOperationException("Typed array is out of bounds");
        return array;
    }
    static TypedArrayValue AllocateTypedArray(string name, int count)
    {
        int size = BinarySize(name == "Uint8ClampedArray" ? "Uint8" : name[..^5]);
        if (count > Array.MaxLength / size) throw new ArgumentOutOfRangeException(null, "Typed array is too large");
        return new TypedArrayValue(name, new BinaryBuffer(count * size), 0, count);
    }
    static int TypedArrayInput(object input, out List<object> values, out TsObject source)
    {
        values = null; source = null;
        var method = CustomIterableMethod(input, out bool disabled);
        bool iterating = method != null || !disabled && (input is string or JsArray or JsArguments or JsKeyedCollection or JsCollectionIterator or JsSequenceIterator or JsRegexIterator or JsBoxedPrimitive { Value: string } || IsIteratorObject(input));
        if (iterating)
        {
            object iterable = method != null ? StartIteratorObject(InvokeIterableMethod(method, input)) : Iteration.Start(input);
            values = new List<object>();
            int position = 0;
            while (position < Iteration.Length(iterable))
            {
                values.Add(Iteration.Value(iterable, position));
                position += Iteration.Step(iterable, position);
            }
            return values.Count;
        }
        source = ToObject(input);
        long length = IndexedLength(source);
        if (length > Array.MaxLength) throw new ArgumentOutOfRangeException(null, "Typed array is too large");
        return (int)length;
    }
    // Generic array algorithms see the typed array's captured internal length,
    // while all element access still goes through its buffer checks.
    sealed class TypedArrayMethodView(TypedArrayValue array) : TsObject
    {
        readonly int length = array.Count;
        internal override TsObject PropertyPrototype => null;
        public override bool HasOwn(string key) => key == "length" || array.HasOwn(key);
        public override object Get(string key) => key == "length" ? (double)length : array.Get(key);
        public override object SetOwnValue(string key, object value) => array.SetOwnValue(key, value);
        public override object Set(string key, object value) => array.Set(key, value);
        public override bool DeleteOwn(string key) => array.DeleteOwn(key);
    }
    sealed class TypedArrayGetter(string name, Func<TypedArrayValue, object> read) : JsFunction((FunctionBody)(static _ => throw new InvalidOperationException("Typed array getter requires a receiver")), null, "get " + name, 0)
    {
        internal bool IsLength => name == "length";
        internal object Read(TypedArrayValue value) => read(value);
        internal double? ReadNumber(TypedArrayValue value) => name switch {
            "length" => value.Count, "byteLength" => value.Count * value.Size,
            "byteOffset" => value.OutOfBounds ? 0 : value.Offset,
            _ => Cast<double?>(read(value), "checked conversion failed")
        };
        public override object InvokeWithReceiver(object receiver, object[] args) => read(RequireTypedArray(receiver));
    }
    static class TypedArrayPrototypeMethods
    {
        internal static readonly TsObject Prototype = Create();
        static TsObject Create()
        {
            var prototype = new JsClassInstance {ParentPrototype = DefaultClassObjectPrototype};
            prototype.DefineClassAccessor(PropertyKey(ToStringTagSymbol), new CollectionMethod("get [Symbol.toStringTag]", 0,
                (receiver, _) => receiver is TypedArrayValue value ? value.Name : Undefined), 1);
            void Getter(string key, Func<TypedArrayValue, object> read) => prototype.DefineClassAccessor(key, new TypedArrayGetter(key, read), 1);
            Getter("length", a => (double)a.Count); Getter("byteLength", a => (double)(a.Count * a.Size));
            Getter("byteOffset", a => (double)(a.OutOfBounds ? 0 : a.Offset)); Getter("buffer", a => a.Buffer);
            foreach (string method in new[] { "at", "join", "indexOf", "lastIndexOf", "includes", "forEach", "every", "some", "find", "findIndex", "findLast", "findLastIndex", "reduce", "reduceRight", "fill", "copyWithin", "reverse", "keys", "values", "entries" })
                prototype.DefineMethod(method, new CollectionMethod(method, ((JsFunction)ArrayMethodValue(method)).Get("length") is double length ? (int)length : 0, (receiver, args) =>
                {
                    var array = RequireTypedArrayMethod(receiver);
                    if (method is "keys" or "values" or "entries") return new TypedArrayIterator(array, method);
                    if (method == "fill") return FillTypedArray(array, args);
                    if (method == "copyWithin") return CopyWithinTypedArray(array, args);
                    object result = method is "forEach" or "every" or "some" or "find" or "findIndex" or "findLast" or "findLastIndex" or "reduce" or "reduceRight"
                        ? TypedArrayCallback(array, method, args) : CallMethod(ArrayMethodValue(method), new TypedArrayMethodView(array), args);
                    return method is "fill" or "copyWithin" or "reverse" ? array : result;
                }));
            prototype.DefineMethod(PropertyKey(IteratorSymbol), prototype.Get("values"));
            prototype.DefineMethod("toString", ArrayStringMethod.Value);
            foreach (string method in new[] { "slice", "subarray", "set", "map", "filter", "toReversed", "with", "sort", "toSorted", "toLocaleString" })
                prototype.DefineMethod(method, new CollectionMethod(method, method is "slice" or "subarray" or "with" ? 2 : method is "toLocaleString" or "toReversed" ? 0 : 1, (receiver, args) => TypedArrayMethod(method == "subarray" ? RequireTypedArray(receiver) : RequireTypedArrayMethod(receiver), method, args)));
            return prototype;
        }
    }
    static class TypedArrayBaseConstructor
    {
        internal static readonly JsFunction Value = new AbstractTypedArrayConstructor();
    }
    sealed class AbstractTypedArrayConstructor : NativeNamespaceFunction
    {
        internal AbstractTypedArrayConstructor() : base("TypedArray", static _ => throw new InvalidOperationException("Abstract typed array constructor"), 0)
        {
            var prototype = (JsClassInstance)TypedArrayPrototypeMethods.Prototype;
            prototype.DefineMethod("constructor", this);
            Member("prototype", prototype);
            string speciesKey = PropertyKey(SpeciesSymbol); var speciesGetter = new ConstructorSpeciesGetter();
            Member(speciesKey, Undefined); DefineAccessor(speciesKey, speciesGetter, 1); speciesGetter.InferPropertyName("get [Symbol.species]");
            Member("of", new CollectionMethod("of", 0, (receiver, args) => TypedArrayFromValues(receiver, args)));
            Member("from", new CollectionMethod("from", 1, (receiver, args) =>
            {
                if (receiver is not JsFunction constructor || !constructor.CanInitializeDerived)
                    throw new InvalidOperationException("Typed array constructor required");
                object mapper = FunctionArgument(args, 1);
                if (!IsUndefined(mapper) && mapper is not JsFunction) throw new InvalidOperationException("TypedArray.from mapper must be callable");
                int count = TypedArrayInput(FunctionArgument(args, 0), out var values, out var source);
                var result = CreateTypedArrayResult(receiver, count);
                for (int i = 0; i < count; i++) {
                    object value = values != null ? values[i] : IndexedValue(source, i);
                    result.Write(i, IsUndefined(mapper) ? value : CallMethod(mapper, FunctionArgument(args, 2), new object[] { value, (double)i }));
                }
                return result;
            }));
        }
        public override object Construct(object[] args) => throw new InvalidOperationException("Abstract typed array constructor");
        internal override bool CanInitializeDerived => true;
    }
    sealed class TypedArrayConstructor : NativeNamespaceFunction
    {
        readonly string name;
        internal TypedArrayConstructor(string name) : base(name, static _ => throw new InvalidOperationException("Typed array requires new"), 3)
        {
            this.name = name;
            SetPrototype(TypedArrayBaseConstructor.Value);
            var prototype = new JsClassInstance { ParentPrototype = TypedArrayPrototypeMethods.Prototype }; UseObjectPrototype(prototype);
            int size = BinarySize(name == "Uint8ClampedArray" ? "Uint8" : name[..^5]);
            Define(new Descriptor("BYTES_PER_ELEMENT", (double)size, null, null, false, false, false, false));
            prototype.Define(new Descriptor("BYTES_PER_ELEMENT", (double)size, null, null, false, false, false, false));
            prototype.DefineMethod("constructor", this);
            if (name == "Uint8Array") DefineByteEncoding(this, prototype);
        }
        public override object Construct(object[] args) => ConstructArray(args, null);
        static TypedArrayValue WithPrototype(TypedArrayValue value, TsObject prototype)
        {
            if (prototype != null) value.SetPrototype(prototype);
            return value;
        }
        TypedArrayValue ConstructArray(object[] args, JsFunction newTarget)
        {
            object input = FunctionArgument(args, 0);
            if (input is TypedArrayValue source)
            {
                var prototype = newTarget == null ? null : ConstructionPrototype(newTarget);
                if (source.OutOfBounds) throw new InvalidOperationException("Typed array is out of bounds");
                if (source.Kind.StartsWith("Big", StringComparison.Ordinal) != name.StartsWith("Big", StringComparison.Ordinal))
                    throw new InvalidOperationException("Typed array content types do not match");
                var copy = WithPrototype(AllocateTypedArray(name, source.Count), prototype);
                // Typed-array construction copies internal elements, without consulting
                // iterator or length overrides. Same-kind copies preserve NaN payload bits.
                if (source.Kind == copy.Kind)
                    source.Buffer.Bytes.AsSpan(source.Offset, source.Count * source.Size).CopyTo(copy.Buffer.Bytes);
                else
                    for (int index = 0; index < source.Count; index++) copy.Write(index, source.Read(index));
                return copy;
            }
            if (input is BinaryBuffer buffer)
            {
                var prototype = newTarget == null ? null : ConstructionPrototype(newTarget);
                int size = BinarySize(name == "Uint8ClampedArray" ? "Uint8" : name[..^5]);
                double requestedOffset = BinarySafeIndex(FunctionArgument(args, 1));
                if (requestedOffset % size != 0) throw new ArgumentOutOfRangeException(null, "Typed array offset is not aligned");
                bool automatic = IsUndefined(FunctionArgument(args, 2));
                double requestedLength = automatic ? 0 : BinarySafeIndex(args[2]);
                EnsureAttached(buffer);
                if (requestedOffset > buffer.Bytes.Length) throw new ArgumentOutOfRangeException(null, "Typed array offset is invalid");
                int offset = (int)requestedOffset;
                int length;
                if (automatic)
                {
                    if (!buffer.Resizable && (buffer.Bytes.Length - offset) % size != 0) throw new ArgumentOutOfRangeException(null, "Buffer length is not aligned");
                    length = (buffer.Bytes.Length - offset) / size;
                }
                else {
                    if (requestedLength > (buffer.Bytes.Length - offset) / size) throw new ArgumentOutOfRangeException(null, "Typed array length is invalid");
                    length = (int)requestedLength;
                }
                if (length > (buffer.Bytes.Length - offset) / size) throw new ArgumentOutOfRangeException(null, "Typed array length is invalid");
                return WithPrototype(new TypedArrayValue(name, buffer, offset, length, buffer.Resizable && IsUndefined(FunctionArgument(args, 2))), prototype);
            }
            if (input is not TsObject) {
                int length = BinaryIndex(input);
                var prototype = newTarget == null ? null : ConstructionPrototype(newTarget);
                return WithPrototype(AllocateTypedArray(name, length), prototype);
            }
            int count = TypedArrayInput(input, out var values, out var indexed);
            var arrayPrototype = newTarget == null ? null : ConstructionPrototype(newTarget);
            var result = WithPrototype(AllocateTypedArray(name, count), arrayPrototype);
            for (int i = 0; i < count; i++) result.Write(i, values != null ? values[i] : IndexedValue(indexed, i));
            return result;
        }
        internal override bool CanInitializeDerived => true;
        internal override object InitializeDerived(object instance, object[] args) { var result = (TsObject)Construct(args); result.SetPrototype(((TsObject)instance).PropertyPrototype); return result; }
        internal override object InitializeDerived(object instance, object[] args, JsFunction newTarget) => ConstructArray(args, newTarget);
    }
    static TypedArrayValue CreateTypedArrayResult(object receiver, int count)
    {
        if (receiver is not JsFunction constructor || constructor.Construct(new object[] { (double)count }) is not TypedArrayValue result || result.OutOfBounds || result.Count < count)
            throw new InvalidOperationException("Typed array constructor required");
        return result;
    }
    static object TypedArrayFromValues(object receiver, object[] values)
    {
        var result = CreateTypedArrayResult(receiver, values.Length);
        for (int i = 0; i < values.Length; i++) result.Write(i, values[i]);
        return result;
    }
    static double CompareTypedArrayNumbers(double a, double b)
    {
        if (double.IsNaN(a)) return double.IsNaN(b) ? 0d : 1d;
        if (double.IsNaN(b)) return -1d;
        if (a == 0 && b == 0) return double.IsNegative(b).CompareTo(double.IsNegative(a));
        return a.CompareTo(b);
    }
    sealed class TypedArrayComparisonFunction() : JsFunction((FunctionBody)(static args =>
        args[0] is BigInteger left ? (double)left.CompareTo((BigInteger)args[1])
            : CompareTypedArrayNumbers((double)args[0], (double)args[1])), null, "", 2)
    {
        // This internal comparator cannot observe its receiver or argument object.
        public override bool SupportsArrayNumber() => true;
        public override bool SupportsNumberResult() => true;
        public override double? InvokeNumber2(double? first, double? second) =>
            CompareTypedArrayNumbers(NumberValue(first), NumberValue(second));
    }
    static class TypedArrayComparison
    {
        internal static readonly JsFunction Value = new TypedArrayComparisonFunction();
    }
    static object TypedArrayMethod(TypedArrayValue array, string method, object[] args)
    {
        if (method == "with") return WithTypedArray(array, args);
        if (method is "slice" or "subarray")
        {
            int originalLength = array.Count;
            int first = BufferSliceIndex(FunctionArgument(args, 0), originalLength);
            int end = IsUndefined(FunctionArgument(args, 1)) ? originalLength : BufferSliceIndex(args[1], originalLength);
            int count = Math.Max(end - first, 0);
            if (method == "subarray") return TypedArraySpeciesCreate(array, count, array.Buffer, array.Offset + first * array.Size, array.Tracking && IsUndefined(FunctionArgument(args, 1)));
            var result = TypedArraySpeciesCreate(array, count);
            if (count == 0) return result;
            if (array.OutOfBounds) throw new InvalidOperationException("Typed array is out of bounds");
            int available = Math.Min(count, Math.Max(array.Count - first, 0));
            if (array.Kind.StartsWith("Big", StringComparison.Ordinal) != result.Kind.StartsWith("Big", StringComparison.Ordinal)) throw new InvalidOperationException("Typed array content types do not match");
            if (array.Name == result.Name)
            {
                var sourceBytes = array.Buffer.Bytes.AsSpan(array.Offset + Math.Min(first, array.Count) * array.Size, available * array.Size);
                var targetBytes = result.Buffer.Bytes.AsSpan(result.Offset, count * result.Size);
                if (ReferenceEquals(array.Buffer, result.Buffer))
                    for (int i = 0; i < sourceBytes.Length; i++) targetBytes[i] = sourceBytes[i];
                else sourceBytes.CopyTo(targetBytes);
            }
            else for (int i = 0; i < available; i++) result.Write(i, array.Read(first + i));
            return result;
        }
        if (method == "set")
        {
            double offset = Number(FunctionArgument(args, 1));
            offset = double.IsNaN(offset) ? 0 : Math.Truncate(offset);
            if (offset < 0) throw new ArgumentOutOfRangeException(null, "Typed array offset is negative");
            if (array.OutOfBounds) throw new InvalidOperationException("Target typed array is out of bounds");
            int targetLength = array.Count;
            var source = ToObject(FunctionArgument(args, 0));
            if (source is TypedArrayValue typed)
            {
                if (typed.OutOfBounds) throw new InvalidOperationException("Source typed array is out of bounds");
                int length = typed.Count;
                if (length > targetLength - offset) throw new ArgumentOutOfRangeException(null, "Typed array set exceeds target length");
                int targetOffset = (int)offset;
                if (typed.Kind.StartsWith("Big", StringComparison.Ordinal) != array.Kind.StartsWith("Big", StringComparison.Ordinal))
                    throw new InvalidOperationException("Typed array content types do not match");
                var bytes = typed.Buffer.Bytes.AsSpan(typed.Offset, length * typed.Size);
                if (typed.Kind == array.Kind)
                    bytes.CopyTo(array.Buffer.Bytes.AsSpan(array.Offset + targetOffset * array.Size, length * array.Size));
                else
                {
                    // Different element widths can overlap in either direction.
                    // Snapshot raw bytes only when the source and target share storage.
                    if (ReferenceEquals(typed.Buffer.Bytes, array.Buffer.Bytes)) bytes = bytes.ToArray();
                    for (int i = 0; i < length; i++)
                        array.Write(targetOffset + i, ReadBinary(bytes.Slice(i * typed.Size, typed.Size), typed.Kind, BitConverter.IsLittleEndian));
                }
            }
            else
            {
                long length = IndexedLength(source);
                if (length > targetLength - offset) throw new ArgumentOutOfRangeException(null, "Typed array set exceeds target length");
                int targetOffset = (int)offset;
                for (int i = 0; i < length; i++) array.Write(targetOffset + i, IndexedValue(source, i));
            }
            return Undefined;
        }
        if (method == "toLocaleString") return CallMethod(ArrayMethodValue(method), new TypedArrayMethodView(array), args);
        if (method is "sort" or "toSorted")
        {
            object comparator = FunctionArgument(args, 0);
            if (!IsUndefined(comparator) && comparator is not JsFunction) throw new InvalidOperationException("Typed array comparator must be callable");
            if (IsUndefined(comparator) && TrySortIntegerTypedArray(array, method == "toSorted", out var sorted)) return sorted;
            var values = new object[array.Count];
            for (int i = 0; i < values.Length; i++) values[i] = array.Read(i);
            StableSort(values, new object[values.Length], 0, values.Length, comparator as JsFunction ?? TypedArrayComparison.Value);
            var result = method == "sort" ? array : AllocateTypedArray(array.Name, values.Length);
            for (int i = 0; i < values.Length; i++) result.Write(i, values[i]);
            return result;
        }
        if (method is "map" or "filter")
        {
            object callback = FunctionArgument(args, 0);
            if (callback is not JsFunction) throw new InvalidOperationException("Typed array callback must be callable");
            int length = array.Count;
            var result = method == "map" ? TypedArraySpeciesCreate(array, length) : null;
            var selected = method == "filter" ? new List<object>() : null;
            for (int i = 0; i < length; i++)
            {
                object value = array.Read(i), mapped = CallMethod(callback, FunctionArgument(args, 1), new object[] { value, (double)i, array });
                if (result != null) result.Write(i, mapped); else if (Truthy(mapped)) selected.Add(value);
            }
            if (result != null) return result;
            result = TypedArraySpeciesCreate(array, selected.Count);
            for (int i = 0; i < selected.Count; i++) result.Write(i, selected[i]);
            return result;
        }
        var copied = AllocateTypedArray(array.Name, array.Count);
        for (int i = 0; i < array.Count; i++) copied.Write(i, array.Read(method == "toReversed" ? array.Count - i - 1 : i));
        return copied;
    }
}
