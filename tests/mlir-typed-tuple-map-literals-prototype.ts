export {};

type Entries = Record<string, [Uint8Array, { level: number }]>;

function print(entries: Entries): void {
    for (const key in entries) {
        const [data, options] = entries[key];
        console.log(key, data[0], options.level);
    }
}

print({
    constructor: [new Uint8Array([1]), { level: 2 }] as [Uint8Array, { level: number }],
    "file.txt": [new Uint8Array([3]), { level: 4 }]
});
