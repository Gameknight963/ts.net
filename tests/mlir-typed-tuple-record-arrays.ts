export {};
type Options = { dictionary?: Uint8Array; level?: number };
type Entries = Record<string, [Uint8Array, Options]>;
function addFile(entries: Entries, options: Options): void {
    entries["file.bin"] = [new Uint8Array([3, 4]), options];
}
function readOptions(options: Options): number {
    if (options.dictionary) {
        const view = options.dictionary.subarray(1);
        const output = new Uint8Array(4);
        output.set(view);
        if (view.length !== 0) view[0] += 1;
        return output[0] + view.length;
    }
    return options.level ?? 6;
}
function printFiles(options?: Options): void {
    if (!options) options = {};
    const entries: Entries = {};
    addFile(entries, options);
    for (const name in entries) {
        const [bytes, fileOptions] = entries[name];
        console.log(name, bytes[0], readOptions(fileOptions));
    }
}
const backing = new Uint8Array([11, 22, 30, 60]);
printFiles({ dictionary: backing });
console.log(backing[1]);
printFiles();
printFiles({ dictionary: new Uint8Array(0), level: 17 });
printFiles({ level: 9 });
