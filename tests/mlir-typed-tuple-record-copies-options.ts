export {};

type Options = { level?: number; note?: string; stamp?: number };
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

function headerSize(header: { level?: number; stamp: number }): number {
    return (header.level ?? 6) + header.stamp;
}

function printFiles(options?: Options): void {
    if (!options) options = {};
    const entries: Entries = {};
    addFile(entries, options);
    for (const name in entries) {
        const [bytes, fileOptions] = entries[name];
        const header = merge(fileOptions, { stamp: 9 });
        console.log(name, bytes[0], headerSize(header), header.note || "-");
    }
}

printFiles();
printFiles({ level: undefined });
printFiles({ level: 2, note: "archive", stamp: 99 });
