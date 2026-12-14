export {};

type Entry = Uint8Array | [Uint8Array, number] | Directory;
type Directory = { [name: string]: Entry };

function visit(directory: Directory): void {
    for (const key in directory) {
        let entry = directory[key], level = 0;
        if (Array.isArray(entry)) level = entry[1], entry = entry[0];
        if (ArrayBuffer.isView(entry)) console.log(key, entry.length, level);
        else visit(entry as Directory);
    }
}

const isArray = Array.isArray;
Array.isArray = (value: unknown): value is unknown[] => {
    console.log("array test");
    return isArray(value);
};
visit({ folder: { child: new Uint8Array(2) } });
Array.isArray = isArray;
