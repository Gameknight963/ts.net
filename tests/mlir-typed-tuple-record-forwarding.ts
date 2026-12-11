export {};

type Options = { level?: number };
type Entries = Record<string, [Uint8Array, Options]>;

function addFile(entries: Entries, options: Options): void {
    entries["file.bin"] = [new Uint8Array([3, 4]), options];
}

function nextLevel(options: Options): number {
    const previous = options.level ?? 6;
    options.level = previous + 1;
    return previous;
}

function printFiles(options?: Options): void {
    if (!options) options = {};
    const entries: Entries = {};
    addFile(entries, options);
    for (const name in entries) {
        const [bytes, fileOptions] = entries[name];
        console.log(name, bytes[0], nextLevel(fileOptions), options.level);
    }
}

printFiles();
printFiles({ level: 2 });
