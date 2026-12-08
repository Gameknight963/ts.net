public sealed class TypedRegExpArray
{
    ReferenceArrayStorage<TypedRegExp> storage;

    TypedRegExpArray(int length) => storage = new((uint)length);

    public static TypedRegExpArray Create(int length) => new(length);
    public static double Length(TypedRegExpArray array) => array.storage.Elements.Length;
    public static TypedRegExp Read(TypedRegExpArray array, double? key) => array.storage.Read(key);
    public static void Write(TypedRegExpArray array, double? key, TypedRegExp value) => array.storage.Write(key, value);
}
