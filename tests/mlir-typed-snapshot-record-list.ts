export {};
type Directory = { [name: string]: Uint8Array | Directory | [Uint8Array | Directory] };
type Manifest = Record<string, [Uint8Array, number]>;
type Header = { bytes: Uint8Array; size: number };

function flatten(source: Directory, output: Manifest): void {
    for (const key in source) {
        let entry = source[key];
        const name = "file:" + key;
        if (Array.isArray(entry)) {
            console.log("tuple", name);
            entry = entry[0];
        }
        if (ArrayBuffer.isView(entry)) output[name] = [entry, entry.length];
        else {
            console.log("directory", name);
            output[name + "/"] = [new Uint8Array(0), 0];
            flatten(entry, output);
        }
        console.log("visited", name);
    }
}

function run(index: number): void {
    const output: Manifest = {};
    flatten({ "2": new Uint8Array([128]), empty: new Uint8Array(0) }, output);
    const headers: Header[] = [];
    for (const key in output) {
        const [bytes, size] = output[key];
        headers.push({ bytes, size });
    }
    const target = new Uint8Array(2);
    const header = headers[index];
    target.set(header.bytes);
    console.log(header.size, target[0], target[1]);
}
run(0);
run(1);
