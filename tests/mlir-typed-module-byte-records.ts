export {};

interface Directory { [key: string]: Uint8Array | Directory | [Uint8Array | Directory]; }
type Manifest = Record<string, [Uint8Array, number]>;

function flatten<D extends Directory>(directory: D, prefix: string, files: Manifest): void {
    for (const key in directory) {
        let entry = directory[key];
        let path = prefix + key;
        if (Array.isArray(entry)) entry = entry[0] as unknown as D[Extract<keyof D, string>];
        if (ArrayBuffer.isView(entry)) files[path] = [entry, entry.length];
        else {
            files[path += "/"] = [new Uint8Array(0), 0];
            flatten(entry as Directory, path, files);
        }
    }
}

const bytes = new Uint8Array([3, 4]);
const empty = new Uint8Array(0);
const files: Manifest = {};
flatten({ file: bytes, window: bytes.subarray(1), empty }, "", files);
bytes[1] = 9;
for (const key in files) {
    const [value, size] = files[key];
    console.log(key, size, value[0]);
}
