export {};

type Entry = Uint8Array | [Uint8Array, number] | Entries;
type Entries = { [name: string]: Entry };

function flatten(entries: Entries, prefix: string): void {
    for (const key in entries) {
        let value = entries[key], level = 0;
        if (Array.isArray(value)) level = value[1], value = value[0];
        if (ArrayBuffer.isView(value)) console.log(prefix + key, value[0], level);
        else flatten(value as Entries, prefix + key + "/");
    }
}

function view(): Uint8Array {
    return new Uint8Array([0, 4, 5]).subarray(1);
}

flatten({ raw: new Uint8Array([3]), tuple: [view(), 8] }, "");
