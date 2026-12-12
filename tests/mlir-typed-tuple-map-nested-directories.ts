export {};

type Entry = Uint8Array | [Uint8Array, number] | Entries;
type Entries = { [name: string]: Entry };

function visit(entries: Entries): number {
    let total = 0;
    for (const key in entries) {
        let value = entries[key], level = 0;
        if (Array.isArray(value)) level = value[1], value = value[0];
        if (ArrayBuffer.isView(value)) {
            console.log(key, value.length, level);
            total += value.length + level;
        } else {
            console.log(key);
            total += visit(value as Entries);
        }
    }
    return total;
}

console.log(visit({ folder: {
    third: {},
    "7": new Uint8Array(0),
    "2": [new Uint8Array([5]), 9],
    after: { ok: [new Uint8Array([6]), 3] },
} }));
