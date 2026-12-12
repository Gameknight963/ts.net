export {};

type Options = { level: number };
type Entries = Record<string, Uint8Array | [Uint8Array, Options]>;

function bytes(value: number, offset: number): Uint8Array {
    console.log("bytes", value);
    const storage = new Uint8Array(4);
    storage[1] = value;
    storage[2] = value + 5;
    return storage.subarray(offset, 3);
}

function print(entries: Entries): void {
    for (const key in entries) {
        const entry = entries[key];
        if (Array.isArray(entry)) {
            entry[0][0] += 1;
            console.log(key, entry[0][0], entry[1].level, entry[0][99]);
        } else {
            entry[0] += 2;
            console.log(key, entry[0], entry.length, entry[99]);
        }
    }
}

function level(value: number): number {
    console.log("level", value);
    return value;
}

print({ "10": bytes(10, 1), "2": [bytes(2, 2), { level: level(4) }], raw: new Uint8Array([3]) });
