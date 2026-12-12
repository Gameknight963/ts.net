export {};

type Entry = Uint8Array | Entries | [Uint8Array | Entries, number];
type Entries = { [name: string]: Entry };

function visit(entries: Entries): void {
    for (const key in entries) {
        let value = entries[key], level = 0;
        if (Array.isArray(value)) {
            console.log(Object.keys(value[0]).join(","));
            level = value[1], value = value[0];
        }
        if (ArrayBuffer.isView(value)) console.log(key, value.length, level);
        else visit(value as Entries);
    }
}

visit({ folder: [{ file: [new Uint8Array([5]), 1] }, 2] });
