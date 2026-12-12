export {};

type Entries = Record<string, [Uint8Array, { level: number }]>;

function print(entries: Entries): void {
    for (const key in entries) {
        const entry = entries[key];
        entry[0][0] += 1;
        console.log(key, Array.isArray(entry), Array.isArray(entries[key]), entry[0][0], entry[1].level, entries[key][0][1]);
    }
}

function bytes(value: number): Uint8Array {
    const data = new Uint8Array(4);
    data[1] = value;
    data[2] = value + 5;
    return data.subarray(1, 3);
}

print({ "10": [bytes(10), { level: 3 }], "2": [bytes(2), { level: 4 }] });
