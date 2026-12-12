export {};

type Options = Record<string, number | undefined>;
type Entries = Record<string, [Uint8Array, Options]>;

function merge(base: Options, overrides: Options): Options {
    const result: Options = {};
    for (const key in base) result[key] = base[key];
    for (const key in overrides) result[key] = overrides[key];
    return result;
}

function evaluate(value: number): number {
    console.log("default", value);
    return value;
}

function encode(entries: Entries): void {
    const output: Entries = {};
    for (const key in entries) {
        const entry = entries[key];
        if (Array.isArray(entry)) {
            const options = merge({ level: evaluate(9), keep: 9 }, entry[1]);
            output["file/" + key] = [entry[0], options];
        }
    }
    const direct: Options = { keep: 12 };
    output["file/direct"] = [new Uint8Array([9]), direct];
    for (const key in output) {
        const [bytes, options] = output[key];
        const result = merge(options, { size: bytes.length, keep: 17 });
        console.log(key, result.level, result.keep, result.size);
    }
}

encode({ one: [new Uint8Array([1]), { level: 4 }], two: [new Uint8Array([2, 3]), { level: 5 }] });
