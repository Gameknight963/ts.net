export {};

type Entry = Uint8Array | [Uint8Array, number] | Directory;
type Directory = { [name: string]: Entry };
type Files = Record<string, [Uint8Array, number]>;

function flatten(directory: Directory, prefix: string, files: Files): void {
    for (const key in directory) {
        let entry = directory[key], level = 0;
        const name = prefix + key;
        if (Array.isArray(entry)) level = entry[1], entry = entry[0];
        if (ArrayBuffer.isView(entry)) files[name] = [entry, level];
        else {
            files[name + "/"] = [new Uint8Array(0), 0];
            flatten(entry as Directory, name + "/", files);
        }
    }
}

function printFiles(): void {
    const files: Files = {};
    flatten(tree, "", files);
    for (const key in files) {
        const [bytes, level] = files[key];
        console.log(key, bytes.length, level);
    }
}

try { printFiles(); } catch { console.log("directory not initialized"); }

function makeBytes(): Uint8Array {
    return new Uint8Array([1, 2, 3]);
}

const bytes = makeBytes();
const tree: Directory = { folder: { "file.bin": bytes } };
printFiles();
printFiles();
