export {};

type Options = { level?: number; extra?: ExtraFields };
type Entries = Record<string, [Uint8Array, Options]>;

const merge = <A, B>(left: A, right: B): A & B => {
    const result = {} as Record<string, unknown>;
    for (const key in left) result[key] = left[key];
    for (const key in right) result[key] = right[key];
    return result as A & B;
};

function addFile(entries: Entries, options: Options): void {
    entries["file.bin"] = [new Uint8Array([3, 4]), options];
}

type ExtraFields = Record<string, Uint8Array>;
type Header = { stamp: number; extra?: ExtraFields };

function extraLength(fields?: ExtraFields): number {
    let length = 0;
    for (const key in fields) length += fields[key].length;
    return length;
}

function headerSize(header: Header): number {
    const fields = header.extra;
    return header.stamp + extraLength(fields);
}

function printFiles(options?: Options): void {
    if (!options) options = {};
    const entries: Entries = {};
    addFile(entries, options);
    for (const name in entries) {
        const [bytes, fileOptions] = entries[name];
        const headers: Header[] = [];
        headers.push(merge(fileOptions, { stamp: 9 }));
        const header = headers[0];
        console.log(name, bytes[0], headerSize(header), extraLength(header.extra), extraLength(fileOptions.extra));
    }
}

printFiles();

type Directory = { [key: string]: Uint8Array | Directory | [Uint8Array] };
function byteCount(directory: Directory): number {
    let size = 0;
    for (const name in directory) {
        let entry = directory[name];
        if (Array.isArray(entry)) {
            console.log(merge(entry, { name }).name);
            entry = entry[0];
        }
        if (ArrayBuffer.isView(entry)) size += entry.length;
        else size += byteCount(entry);
    }
    return size;
}

console.log(byteCount({ file: new Uint8Array([1, 2]) }));
