export {};

type Directory = { [key: string]: Uint8Array | Directory | [Uint8Array] };

const merge = <A, B>(left: A, right: B): A & B => {
    const result: Record<string, unknown> = {};
    for (const key in left) result[key] = left[key];
    for (const key in right) result[key] = right[key];
    return result as A & B;
};

function byteCount(directory: Directory): number {
    let size = 0;
    for (const name in directory) {
        let entry = directory[name];
        if (Array.isArray(entry)) {
            console.log(merge({ mode: "tuple" }, { name }).mode);
            entry = entry[0];
        }
        if (ArrayBuffer.isView(entry)) size += entry.length;
        else size += byteCount(entry);
    }
    return size;
}

console.log(byteCount({ file: new Uint8Array([1, 2]) }));
console.log(merge({ mode: "old" }, { mode: "live" }).mode);
