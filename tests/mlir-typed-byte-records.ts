export {};

function makeFiles(prefix: string, data: Uint8Array, empty: boolean): Record<string, Uint8Array> {
    const files: Record<string, Uint8Array> = {};
    if (empty) return {};
    files[prefix + ".txt"] = data;
    return files;
}

const bytes = new Uint8Array([9, 17]);
const files = makeFiles("sample", bytes, false);
const part = files["sample.txt"];
bytes[0] = 52;
console.log(part.length, part[0]);
try { console.log(makeFiles("sample", bytes, true)["sample.txt"].length); }
catch { console.log("missing"); }
function bitwiseKey(): number {
    console.log("key evaluated");
    return 0;
}
try { console.log(makeFiles("sample", bytes, true)["sample.txt"][bitwiseKey()] | 0); }
catch { console.log("missing bitwise receiver"); }

const windows: Record<string, Uint8Array> = {};
windows["part.bin"] = bytes.subarray(1);
const window = windows["part.bin"];
bytes[1] = 61;
console.log(window.length, window[0], window[1]);

let writes = 0;
function nextBytes(): Uint8Array {
    writes++;
    return new Uint8Array([54, 3]);
}

function writeFile(name: string, value: Uint8Array, own: boolean): number {
    const entries: Record<string, Uint8Array> = {};
    if (own) entries[name] = value;
    entries["__proto__"] = value;
    entries[name] = nextBytes();
    entries["sample.txt"] = value;
    return entries["sample.txt"].length;
}

console.log(writeFile("other.txt", bytes, false), writeFile("length", bytes, true));
try { console.log(writeFile("length", bytes, false)); } catch { console.log("inherited getter"); }
try { console.log(writeFile("BYTES_PER_ELEMENT", bytes, false)); } catch { console.log("inherited read-only value"); }
console.log(writes);

function fileNames(data: Uint8Array): string[] {
    const entries: Record<string, Uint8Array> = {};
    entries["notes.txt"] = data;
    entries["10"] = data;
    entries["2"] = data;
    entries["01"] = data;
    entries["4294967294"] = data;
    entries["4294967295"] = data;
    entries["__proto__"] = data;
    entries["0"] = data;
    entries["20"] = data;
    entries["-0"] = data;
    entries["NaN"] = data;
    entries["10"] = data;
    entries["__proto__"] = data.subarray(0, 1);
    entries["1"] = data;
    entries["notes.txt"] = data;
    const snapshot: string[] = Object.keys(entries);
    entries["late.txt"] = data;
    return snapshot;
}

const names: string[] = fileNames(bytes);
console.log(names.length);
for (const name of names) console.log(name);

function listFiles(data: Uint8Array): number {
    const entries: Record<string, Uint8Array> = {};
    entries["constructor"] = data;
    entries["é.txt"] = data.subarray(1);
    const keys: string[] = Object.keys(entries);
    console.log(keys.length);
    let total: number = 0;
    for (const name of keys) {
        const file = entries[name];
        entries["later.txt"] = data;
        entries[name] = new Uint8Array([42]);
        console.log(name, file.length, file[0], entries[name][0]);
        total += file.length;
    }
    return total;
}

console.log(listFiles(bytes));

function relayFiles(data: Uint8Array, depth: number, empty: boolean): Record<string, Uint8Array> {
    if (depth > 0) return relayFiles(data, depth - 1, empty);
    if (empty) return {};
    return makeFiles("wrapped", data, false);
}

function wrappedFiles(data: Uint8Array): Record<string, Uint8Array> {
    const entries = relayFiles(data, 2, false);
    return entries;
}

const wrapped = wrappedFiles(bytes);
const received = wrapped["wrapped.txt"];
bytes[0] = 73;
console.log(Object.keys(wrapped).length, received.length, received[0]);
console.log(Object.keys(relayFiles(bytes, 1, true)).length);

function windowFiles(data: Uint8Array): Record<string, Uint8Array> {
    console.log("create window");
    const entries: Record<string, Uint8Array> = {};
    entries["window.bin"] = data.subarray(1);
    return entries;
}

function chooseWrapped(mode: number): boolean {
    console.log("select files", mode);
    return mode > 0;
}

function chooseFiles(data: Uint8Array, mode: number): Record<string, Uint8Array> {
    return chooseWrapped(mode) ? wrappedFiles(data) : mode < 0 ? windowFiles(data) : {};
}

const chosen = chooseFiles(bytes, -1);
const chosenWindow = chosen["window.bin"];
const chosenAlias = chosen;
chosenAlias["added.bin"] = bytes;
bytes[1] = 89;
console.log(Object.keys(chosen).length, chosenWindow[0], chosen["added.bin"][1]);
console.log(chooseFiles(bytes, 1)["wrapped.txt"][0], Object.keys(chooseFiles(bytes, 0)).length);

function addFile(entries: Record<string, Uint8Array>, data: Uint8Array, depth: number): number {
    if (depth > 0) return addFile(entries, data, depth - 1);
    entries["forwarded.bin"] = data;
    return entries["forwarded.bin"].length;
}

function countBytes(entries: Record<string, Uint8Array>): number {
    let length = 0;
    for (const name of Object.keys(entries)) length += entries[name].length;
    return length;
}

function reuseFiles(entries: Record<string, Uint8Array>): Record<string, Uint8Array> {
    return entries;
}

const forwarded: Record<string, Uint8Array> = {};
console.log(addFile(forwarded, bytes, 2));
const reused = reuseFiles(forwarded);
reused["also.bin"] = bytes.subarray(1);
console.log(countBytes(forwarded), countBytes(chosen), forwarded["forwarded.bin"][1]);

function printFiles(entries: Record<string, Uint8Array>): void {
    const same = entries;
    for (const name in same) {
        if (name === "2") {
            same["10"] = new Uint8Array([10, 12]);
            same["later.txt"] = new Uint8Array([50]);
        }
        const data = same[name];
        same[name] = new Uint8Array([33]);
        console.log(name, data.length, data[0], same[name][0]);
    }
}

function ownFiles(data: Uint8Array, name: string): void {
    const entries: Record<string, Uint8Array> = {};
    entries["10"] = data;
    entries["2"] = data.subarray(1);
    entries["archive/" + name] = data;
    entries["constructor"] = data;
    printFiles(entries);
    console.log(entries["later.txt"][0]);
}

ownFiles(bytes, "__proto__");

const sourceFiles: Record<string, Uint8Array> = {};
sourceFiles["first"] = bytes;
sourceFiles["second"] = bytes;
sourceFiles["empty"] = new Uint8Array(0);
const indexedFiles: Record<string, Uint8Array> = {};
for (const name of Object.keys(sourceFiles)) indexedFiles["copy/" + name] = sourceFiles[name];
bytes[0] = 77;
for (const name in indexedFiles) console.log(name, indexedFiles[name].length, indexedFiles[name][0]);

function initialBytes(value: number): Uint8Array {
    console.log("initialize", value);
    if (value < 0) throw new Error("initializer failed");
    const data = new Uint8Array(1);
    data[0] = value;
    return data;
}

function showLiteral(files: Record<string, Uint8Array>): void {
    for (const name in files) console.log(name, files[name].length, files[name][0]);
}

const literal: Record<string, Uint8Array> = {
    "10": initialBytes(10),
    "01": bytes.subarray(1),
    "2": initialBytes(2),
    "empty": new Uint8Array(0),
};
bytes[1] = 58;
showLiteral(literal);
showLiteral({ inline: bytes });
try {
    showLiteral({ first: initialBytes(1), fail: initialBytes(-1), skipped: initialBytes(3) });
} catch {
    console.log("initializer failed");
}

function bumpFirst(data: Uint8Array): number {
    if (data.length === 0) return -1;
    data[0] = data[0] + 1;
    return data[0];
}

const views: Record<string, Uint8Array> = { window: bytes.subarray(1), empty: new Uint8Array(0) };
for (const name in views) console.log(name, bumpFirst(views[name]));
console.log(bumpFirst(bytes), bytes[0], bytes[1]);

const manifest: Record<string, [Uint8Array, number]> = {};
manifest["raw"] = [new Uint8Array([21, 22]), 2];
for (const name in views) manifest["./" + name] = [views[name], views[name].length];
for (const name in manifest) {
    const [view, size] = manifest[name];
    if (view.length !== 0) view[0] = view[0] + 1;
    console.log(name, size, view[0]);
}
console.log(bytes[1]);

function showSelected(entries: Record<string, Uint8Array>): void {
    for (const name in entries) {
        let view = entries[name];
        if (view.length > 1) view = view.subarray(1);
        else view = entries[name];
        console.log(name, view.length, view[0]);
    }
}

showSelected(indexedFiles);

function showTypes(entries: Record<string, Uint8Array>): void {
    for (const key in entries) {
        const view = entries[key];
        console.log(key, Array.isArray(view), ArrayBuffer.isView(view), view.length);
    }
}

showTypes({ constructor: new Uint8Array([1, 2]), empty: new Uint8Array(0) });

function showGenericKeys<D extends Record<string, Uint8Array>>(entries: D): void {
    for (const key in entries) {
        {
            const key = 7;
            console.log(typeof key, key + 1);
        }
        console.log(typeof key, key, entries[key].length);
    }
}

showGenericKeys({ sample: new Uint8Array([9]) });
