export {};

type Options = { level: number };
type Entry = Uint8Array | [Uint8Array, Options];
type Entries = Record<string, Entry>;

function readLevel(options: Options): number {
    const value = options.level;
    console.log("level", value);
    return value;
}

function print(entries: Entries): void {
    for (const key in entries) {
        let entry = entries[key], level = 0;
        if (Array.isArray(entry)) level = readLevel(entry[1]), entry = entry[0] as unknown as Entry;
        if (ArrayBuffer.isView(entry)) {
            entry[0] += 1;
            console.log(key, entry[0], level, Array.isArray(entry));
        }
    }
}

function view(value: number): Uint8Array {
    const storage = new Uint8Array(4);
    storage[1] = value;
    return storage.subarray(1, 3);
}

const options: Options = { level: 6 };
print({ "10": view(10), "2": [view(2), { level: 4 }], "4": [view(4), options] });
