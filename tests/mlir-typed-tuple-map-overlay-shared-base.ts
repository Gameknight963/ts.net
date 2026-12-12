export {};

type Options = Record<string, number | string | undefined>;
type Entries = Record<string, [Uint8Array, Options]>;

function merge(base: Options, overrides: Options): Options {
    const result: Options = {};
    for (const key in base) result[key] = base[key];
    for (const key in overrides) result[key] = overrides[key];
    return result;
}

function print(entries: Entries, defaults?: Options): void {
    if (!defaults) defaults = {};
    for (const key in entries) {
        const entry = entries[key];
        let options = defaults;
        if (Array.isArray(entry)) options = merge(defaults, entry[1]);
        console.log(key, options.level, options.keep, options.comment, defaults.level);
    }
}

const entries: Entries = { file: [new Uint8Array([1]), { level: 4 }] };
print(entries, { level: 9, keep: 5, comment: "default" });
print(entries);
