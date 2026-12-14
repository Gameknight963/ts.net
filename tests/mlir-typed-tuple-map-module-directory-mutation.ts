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

const tree: Directory = { folder: { "file.bin": new Uint8Array([1, 2, 3]) } };
const first: Files = {};
flatten(tree, "", first);
Object.defineProperty(tree, "later.bin", { enumerable: true, value: new Uint8Array([4]) });
const second: Files = {};
flatten(tree, "", second);
console.log(Object.keys(first).join(","), Object.keys(second).join(","));
