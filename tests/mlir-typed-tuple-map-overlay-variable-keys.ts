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
        console.log(key, options.level, options.comment, defaults.level, defaults.comment);
    }
}

const entries: Entries = {
    explicit: [new Uint8Array([1]), { level: undefined }],
    absent: [new Uint8Array([2]), { comment: "override" }],
    value: [new Uint8Array([3]), { level: 0, comment: "" }],
};
print(entries, { level: 9, comment: "default" });
print(entries);
