export {};

type Options = Record<string, number | undefined>;
type Entries = Record<string, [Uint8Array, Options]>;

function merge(base: Options | undefined, overrides: Options): Options {
    const result: Options = {};
    for (const key in base) result[key] = base[key];
    for (const key in overrides) result[key] = overrides[key];
    return result;
}

function print(entries: Entries, remaining: number, defaults?: Options): void {
    if (remaining > 0) {
        print(entries, remaining - 1, defaults);
        return;
    }
    for (const key in entries) {
        const entry = entries[key];
        if (Array.isArray(entry)) {
            const options = merge(defaults, entry[1]);
            console.log(key, options.level, options.keep);
        }
    }
}

function start(entries: Entries, defaults?: Options): void {
    print(entries, 2, defaults);
}

const entries: Entries = { file: [new Uint8Array([1]), { level: 4 }] };
start(entries);
start(entries, undefined);
