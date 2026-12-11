export {};

type Options = { level?: number };
type Entries = Record<string, [Uint8Array, Options]>;

function addFile(entries: Entries, options: Options): void {
    entries["file.bin"] = [new Uint8Array([3]), options];
}

function levelOf(options: Options): number {
    return options.level ?? 6;
}

function printFiles(options?: Options): void {
    const entries: Entries = {};
    // @ts-expect-error Deliberately store the possibly absent record.
    addFile(entries, options);
    for (const name in entries) {
        const [bytes, fileOptions] = entries[name];
        console.log(name, bytes[0], levelOf(fileOptions));
    }
}

try {
    printFiles();
} catch (error) {
    console.log(error instanceof TypeError);
}
printFiles({ level: 2 });
