export {};

type Options = Record<string, number | undefined>;
type Entries = Record<string, [Uint8Array, Options]>;

function merge(base: Options | undefined, overrides: Options): Options {
    const result: Options = {};
    for (const key in base) result[key] = base[key];
    for (const key in overrides) result[key] = overrides[key];
    return result;
}

function print(entries: Entries, defaults?: Options): void {
    for (const key in entries) {
        const entry = entries[key];
        if (Array.isArray(entry)) {
            const options = merge(defaults, entry[1]);
            console.log(key, options.level, options.keep);
        }
    }
}

function keep(): number {
    console.log("evaluated defaults");
    return 9;
}

const entries: Entries = { file: [new Uint8Array([1]), { level: 4 }] };
print(entries);
print(entries, { level: 7, keep: keep() });
