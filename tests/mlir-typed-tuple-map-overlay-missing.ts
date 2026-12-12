export {};

type Options = Record<string, number | undefined>;
type Entries = Record<string, [Uint8Array, Options]>;

function merge(base: Options, overrides: Options): Options {
    const result: Options = {};
    for (const key in base) result[key] = base[key];
    for (const key in overrides) result[key] = overrides[key];
    return result;
}

function print(entries: Entries): void {
    for (const key in entries) {
        const entry = entries[key];
        if (Array.isArray(entry)) {
            const options = merge({ level: 9 }, entry[1]);
            console.log(key, options.level);
        }
    }
}

print({ first: [new Uint8Array([1]), { level: undefined }], second: [new Uint8Array([2]), {}] });
