export {};

type Options = Record<string, number | undefined>;
type Entries = Record<string, [Uint8Array, Options]>;

function merge(base: Options, overrides: Options): Options {
    const result: Options = {};
    for (const key in base) result[key] = base[key];
    for (const key in overrides) result[key] = overrides[key];
    return result;
}

function encode(entries: Entries): void {
    const output: Entries = {};
    for (const key in entries) {
        const [bytes, options] = entries[key];
        const first = merge(options, { keep: 9 });
        output["file/" + key] = [bytes, first];
    }
    for (const key in output) {
        const entry = output[key];
        if (Array.isArray(entry)) {
            const result = merge({ level: 6 }, entry[1]);
            console.log(key, result.level);
        }
    }
}

const own: Options = { level: undefined };
const missing: Options = {};
encode({ own: [new Uint8Array([1]), own], missing: [new Uint8Array([2]), missing] });
