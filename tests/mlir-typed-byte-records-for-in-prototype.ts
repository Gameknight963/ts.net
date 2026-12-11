export {};

function addPrototype(entries: Record<string, Uint8Array>, data: Uint8Array): void {
    const alias = entries;
    alias["__proto__"] = data;
}

const files: Record<string, Uint8Array> = {};
files["file.txt"] = new Uint8Array([9]);
addPrototype(files, new Uint8Array([1, 2]));
for (const name in files) console.log(name);
