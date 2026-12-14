export {};

type Entry = Uint8Array | [Uint8Array, number] | Directory;
type Directory = { [name: string]: Entry };

function visit(directory: Directory): void {
    for (const key in directory) {
        let entry = directory[key], level = 0;
        if (Array.isArray(entry)) level = entry[1], entry = entry[0];
        if (ArrayBuffer.isView(entry)) console.log(key, entry.length, level);
        else {
            console.log(key);
            visit(entry as Directory);
        }
    }
}

function length(value: number): number {
    console.log("initialize", value);
    return value;
}

const shared = { "2": new Uint8Array(length(2)), empty: new Uint8Array(0) };
visit({ folder: { "9": new Uint8Array(length(9)), "2": new Uint8Array(length(3)), empty: {}, shared }, again: shared });
