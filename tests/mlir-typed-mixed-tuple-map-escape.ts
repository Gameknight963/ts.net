export {};

type Entries = Record<string, Uint8Array | [Uint8Array, { level: number }]>;

function print(entries: Entries): void {
    for (const key in entries) {
        const entry = entries[key];
        if (Array.isArray(entry)) console.log(entry[1].level);
        console.log(typeof entry[0]);
    }
}

print({ "10": new Uint8Array([1]), "2": [new Uint8Array([2]), { level: 3 }] });
