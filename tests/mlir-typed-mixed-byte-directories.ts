export {};

type Directory = { [key: string]: Uint8Array | Directory | [Uint8Array | Directory] };

function byteCount(source: Directory): number {
    let count = 0;
    for (const key in source) {
        let entry = source[key];
        if (Array.isArray(entry)) {
            console.log("tuple", key);
            entry = entry[0];
        }
        if (ArrayBuffer.isView(entry)) count += entry.length;
        else {
            console.log("directory", key);
            count += byteCount(entry);
        }
    }
    return count;
}

console.log(byteCount({ file: new Uint8Array([1, 2]) }));
console.log(byteCount({ folder: { pair: [new Uint8Array([3])] } }));
