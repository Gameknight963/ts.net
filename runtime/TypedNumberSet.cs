public sealed class TypedNumberSet
{
    readonly OrderedNumberEntries entries = new(keysOnly: true);

    TypedNumberSet() { }

    public static TypedNumberSet Create() => new();
    public static double Size(TypedNumberSet set) => set.entries.Count;
    public static bool Has(TypedNumberSet set, double? value) => set.entries.Has(value);
    public static bool HasRaw(TypedNumberSet set, double value) => Has(set, value);
    public static bool Delete(TypedNumberSet set, double? value) => set.entries.Delete(value);
    public static bool DeleteRaw(TypedNumberSet set, double value) => Delete(set, value);
    public static void Clear(TypedNumberSet set) => set.entries.Clear();

    public static TypedNumberSet Add(TypedNumberSet set, double? value)
    {
        set.entries.Set(value, null);
        return set;
    }

    public static TypedNumberSet AddRaw(TypedNumberSet set, double value) => Add(set, value);
    public static int SlotCount(TypedNumberSet set) => set.entries.SlotCount;
    public static bool IsLive(TypedNumberSet set, int slot) => set.entries.IsLive(slot);
    public static double? KeyAt(TypedNumberSet set, int slot) => set.entries.KeyAt(slot);
    public static bool IsDense(TypedNumberSet set) => set.entries.IsDense;
    public static double FirstKey(TypedNumberSet set) => set.entries.FirstKey;
}
