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
        const timestamp = +(new Date(options.time == null ? 6000 : options.time) as unknown as number);
        console.log(key, typeof options.time, timestamp, typeof defaults.time);
    }
}

const entries: Entries = {
    text: [new Uint8Array([1]), { time: "2024-01-01T00:00:00Z" }],
    absent: [new Uint8Array([2]), { comment: "keep the time" }],
    missing: [new Uint8Array([3]), { time: undefined }],
};
print(entries, { time: 9000 });
print(entries);
