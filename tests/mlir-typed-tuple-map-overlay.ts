export {};
type Options = Record<string, number | undefined>;
type Entry = Uint8Array | [Uint8Array, Options];
type Entries = Record<string, Entry>;
function merge(base: Options | undefined, overrides: Options): Options {
    const result: Options = {};
    for (const key in base) result[key] = base[key];
    for (const key in overrides) result[key] = overrides[key];
    return result;
}
function observed(value: number): number {
    console.log("base", value);
    return value;
}
function print(entries: Entries): void {
    for (const key in entries) {
        const entry = entries[key];
        if (Array.isArray(entry)) {
            const options = merge({ level: observed(9), keep: 12 }, entry[1]);
            const onlyOptions = merge(undefined, entry[1]);
            console.log(key, options.level, options.keep, onlyOptions.level, onlyOptions.keep);
        }
    }
}
print({ one: [new Uint8Array([1]), { level: 4 }], two: [new Uint8Array([2]), { level: undefined }] });
