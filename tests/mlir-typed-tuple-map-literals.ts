export {};

type Entries = Record<string, [Uint8Array, { level: number }]>;

function bytes(value: number): Uint8Array {
    console.log("make", value);
    const result = new Uint8Array(1);
    result[0] = value;
    return result;
}

function print(entries: Entries): void {
    for (const key in entries) {
        const [data, options] = entries[key];
        console.log(key, data[0], options.level);
    }
}

print({
    "10": [bytes(10), { level: 3 }],
    "2": [bytes(2), { level: 2 }],
    "file.txt": [bytes(7), { level: 1 }]
});
