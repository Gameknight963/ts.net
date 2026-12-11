export {};

let builds = 0;
function make() {
    builds++;
    const values = new Uint16Array(2);
    values[1] = 18;
    return { values, alias: values };
}

function readEarly(): number {
    return first[1];
}

try {
    console.log(readEarly());
} catch {
    console.log("uninitialized");
}

const { alias: first, values: second } = make();
first[1] = 27;
console.log(second[1], builds);

function local(): number {
    let { values: value, values: sameValue } = make();
    sameValue[0] = 43;
    return value[0];
}
console.log(local(), builds);

function codes(words: Uint16Array, start: number) {
    const view = words.subarray(start).subarray(0, 2);
    return { count: view.length, values: view, present: true };
}

const words = new Uint16Array([128, 513, 600, 1027]);
const { values: window, count, present } = codes(words, 1);
window[0] = 300;
window[2] = 999;
console.log(count, present, words[1], words[3], window[2]);

const sourceView = words.subarray(1, 3);
const narrowed = new Uint8Array(sourceView);
sourceView[1] = 999;
console.log(narrowed.length, narrowed[0], narrowed[1], words[2]);

const sharedBytes = new Uint8Array([7]);
let initializerOrder = 0;
function noteInitializer(digit: number): number {
    initializerOrder = initializerOrder * 10 + digit;
    return digit;
}

function makeBytes(size: number): { buffer: Uint8Array; alias: Uint8Array; first: number; second: number } {
    if (size === 0)
        return { buffer: sharedBytes, first: noteInitializer(1), alias: sharedBytes, second: noteInitializer(2) };
    if (size < 0) throw new Error("invalid size");
    const buffer = new Uint8Array(size);
    buffer[0] = ((value: number): number => value + 1)(size);
    return { second: noteInitializer(3), alias: buffer, first: noteInitializer(4), buffer };
}

function bumpBytes(bytes: Uint8Array, increase: number): number {
    bytes[0] += increase;
    return bytes[0];
}
function bumpReused(): number {
    return bumpBytes(reused, 1);
}
function bumpLocal(): number {
    const { buffer } = makeBytes(2);
    return bumpBytes(buffer, 2);
}

console.log(bumpBytes(new Uint8Array([5]), 1));
try { console.log(bumpReused()); } catch { console.log("uninitialized bytes"); }
const { buffer: reused, alias: sameBytes, first: zeroFirst, second: zeroSecond } = makeBytes(0);
reused[0] = 8;
const { buffer: freshBytes, first: freshFirst, second: freshSecond } = makeBytes(2);
console.log(sharedBytes[0], sameBytes[0], zeroFirst, zeroSecond, freshBytes[0], freshFirst, freshSecond, initializerOrder);
console.log(bumpReused(), sharedBytes[0], sameBytes[0], bumpLocal());
try { makeBytes(-1); } catch { console.log("caught invalid size"); }

function labelBuffer(label: string): { label: string; buffer: Uint8Array } {
    const buffer = new Uint8Array(label.length);
    return { label: label + "", buffer };
}

function readLocalLabel(input: string): boolean {
    const { label: text, buffer } = labelBuffer(input);
    return text === input && text.length === buffer.length;
}

const { label: moduleLabel, buffer: moduleBuffer } = labelBuffer("zip");
console.log(moduleLabel, moduleLabel.length, moduleBuffer.length);
console.log(readLocalLabel(""), readLocalLabel("entry"));

const headerBytes = new Uint8Array([1, 2]);
function section(input: Uint8Array, reuse: boolean): readonly [Uint8Array, number] {
    if (reuse) return [input, noteInitializer(1)] as unknown as readonly [Uint8Array, number];
    return [new Uint8Array([255, 7, 8]), noteInitializer(2)] as const;
}

function payloadLength(bytes: Uint8Array): number { return bytes.length; }
const [sectionBytes, sectionStart] = section(headerBytes, false);
const [sectionAlias, aliasStart] = section(headerBytes, true);
const [, skippedStart] = section(headerBytes, true);
sectionAlias[0] = 111;
console.log(sectionBytes.join("|"), payloadLength(sectionBytes), headerBytes[0]);
console.log(sectionStart, aliasStart, skippedStart, initializerOrder);

function replaceEntry(first: Uint8Array, replacement: Uint8Array): number {
    const entries: Record<string, [Uint8Array, number]> = {};
    const alias = entries;
    entries["example.txt"] = [first, noteInitializer(5)];
    const [previous, previousSize] = alias["example.txt"];
    alias["example.txt"] = [replacement, noteInitializer(6)];
    const [current, currentSize] = entries["example.txt"];
    previous[0] = 12;
    current[0] = 19;
    console.log(first[0], previousSize, replacement[0], currentSize);
    return previous[0] + current[0];
}

console.log(replaceEntry(new Uint8Array([1]), new Uint8Array([2])), initializerOrder);
const entries: Record<string, [Uint8Array, number]> = {};
entries["present.txt"] = [new Uint8Array([3]), 14];
try {
    const [missing, size] = entries["missing.txt"];
    console.log(missing[0], size);
} catch {
    console.log("missing entry");
}
const [data, size] = entries["present.txt"];
console.log(data[0], size);

function entryPrefix(fail: boolean): string {
    console.log("key");
    if (fail) throw new Error("key");
    return "docs";
}

function computedEntry(name: string): number {
    const files: Record<string, [Uint8Array, number]> = {};
    let folder: string = name;
    const file = name + ".txt";
    files[file] = [new Uint8Array([1]), noteInitializer(7)];
    files[folder += "/"] = [new Uint8Array([3]), noteInitializer(8)];
    files["./" + name] = [new Uint8Array([5]), noteInitializer(9)];
    try {
        files[entryPrefix(true) + "/"] = [new Uint8Array([7]), noteInitializer(0)];
    } catch { console.log("bad key"); }
    const [first, length] = files[file];
    const [second] = files[name + "/"];
    const [, other] = files["./" + name];
    console.log(folder, first[0], second[0]);
    return length + other;
}

console.log(computedEntry("docs"), initializerOrder);

const byteSource = new Uint8Array([11, 12, 13, 14]);
const wordSource = new Uint16Array([21, 22, 23, 24]);
const ranges: Record<string, [Uint8Array, Uint16Array]> = {};
ranges["first"] = [byteSource, wordSource.subarray(2, 4)];
ranges["second"] = [byteSource.subarray(1, 3), wordSource];
ranges["empty"] = [byteSource.subarray(2, 2), wordSource.subarray(1, 1)];
const [allBytes, someWords] = ranges["first"];
const [someBytes, allWords] = ranges["second"];
const [emptyBytes, emptyWords] = ranges["empty"];
someBytes[0] = 70;
someWords[0] = 700;
allBytes[2] = 71;
allWords[3] = 701;
emptyBytes[0] = 9;
emptyWords[0] = 99;
console.log(allBytes[1], someBytes[1], allWords[2], someWords[1], emptyBytes.length, emptyWords.length);
console.log(byteSource[2], wordSource[1]);

const manifest: Record<string, [Uint8Array, number]> = {};
manifest["readme.txt"] = [new Uint8Array([1]), 11];
manifest["10"] = [new Uint8Array([2]), 12];
manifest["2"] = [new Uint8Array([3]), 13];
manifest["01"] = [new Uint8Array([4]), 14];
manifest["4294967295"] = [new Uint8Array([5]), 15];
manifest["4294967294"] = [new Uint8Array([6]), 16];
for (const key in manifest) {
    if (key === "2") {
        manifest["10"] = [new Uint8Array([7]), 17];
        manifest["added.txt"] = [new Uint8Array([8]), 18];
    }
    const [content, count] = manifest[key];
    console.log(key, content[0], count);
}
const [added, addedCount] = manifest["added.txt"];
console.log(added[0], addedCount);

function optionLabel(label: string): string {
    console.log("label", label);
    return label;
}

type ManifestEntry = [Uint8Array, { level: number, label: string }];

function readManifestOptions(directory: string): number {
    const files: Record<string, ManifestEntry> = {};
    const payload = new Uint8Array([9, 20, 30, 40]);
    files[directory + "/first"] = [payload.subarray(1, 3), {
        level: noteInitializer(1),
        label: optionLabel("a"),
    }] as unknown as ManifestEntry;
    files[directory + "/second"] = [payload, { label: optionLabel("raw"), level: noteInitializer(2) }];
    let total = 0;
    for (const key in files) {
        const [bytes, options] = files[key];
        console.log(key, options.label, bytes[0]);
        total += options.label.length + options.level + bytes.length;
    }
    return total;
}

console.log(readManifestOptions("zip"), initializerOrder);

type FileTable = Record<string, [Uint8Array, { level: number, label: string }]>;

function addFiles(files: FileTable, depth: number): number {
    const output: FileTable = files;
    const bytes = new Uint8Array(1);
    bytes[0] = depth;
    output[depth + ".bin"] = [bytes, { level: depth, label: "entry" }];
    if (depth > 0) return addFiles(output, depth - 1);
    return depth;
}

function recursiveManifest(): number {
    const files: FileTable = {};
    addFiles(files, 3);
    let result = 0;
    for (const key in files) {
        const [content, options] = files[key];
        result = result * 100 + content[0] + options.level + options.label.length;
    }
    return result;
}

console.log(recursiveManifest());

function nullPrototypeEntry(key: string): number {
    const files = Object.create(null) as Record<string, [Uint8Array, number]>;
    const data = new Uint8Array(1);
    data[0] = key.length;
    files[key] = [data, 3];
    const [bytes, count] = files[key];
    let result = bytes[0] + count;
    for (const name in files) {
        const [stored, extra] = files[name];
        result += stored[0] + extra;
    }
    return result;
}

console.log(nullPrototypeEntry("file.txt"), nullPrototypeEntry("__proto__"),
    nullPrototypeEntry("toString"), nullPrototypeEntry("0"));

function pathTail(): string {
    console.log("key evaluated");
    return "file";
}

function mutableManifest(slash: boolean): void {
    const entries: Record<string, [Uint8Array, number]> = {};
    let name = "archive/" + pathTail();
    if (slash) name += "/";
    else name = "replacement";
    entries[name] = [new Uint8Array([6]), noteInitializer(20)];
    for (const key in entries) {
        const [data, marker] = entries[key];
        console.log(key, data[0], marker);
    }
}

mutableManifest(true);
mutableManifest(false);

function addPrefixedFiles(source: Record<string, Uint8Array>, prefix: string,
    output: Record<string, [Uint8Array, number]>, depth: number): void {
    for (const key in source) {
        const bytes = source[key];
        let name = prefix + key;
        output[name] = [bytes, bytes.length];
        if (depth > 0) {
            output[name += "/"] = [new Uint8Array(0), 0];
            addPrefixedFiles(source, name, output, depth - 1);
        }
    }
}

function printPrefixedManifest(source: Record<string, Uint8Array>): void {
    const entries: Record<string, [Uint8Array, number]> = {};
    addPrefixedFiles(source, "", entries, 1);
    addPrefixedFiles({ constructor: new Uint8Array([7]) }, "safe/", entries, 0);
    for (const key in entries) {
        const [bytes, length] = entries[key];
        console.log(key, length, bytes[0]);
    }
}

printPrefixedManifest({ "2": new Uint8Array([8]), file: new Uint8Array([6]) });

type ByteDirectory = { [key: string]: Uint8Array | ByteDirectory | [Uint8Array | ByteDirectory] };
type ByteOptions = { level: number };
type ByteManifest = Record<string, [Uint8Array, ByteOptions]>;

function markLevel(level: number): number {
    console.log("level", level);
    return level;
}

const mergeByteOptions = <A, B>(left: A, right: B): A & B => {
    const result: Record<string, unknown> = {};
    for (const key in left) result[key] = left[key];
    for (const key in right) result[key] = right[key];
    return result as A & B;
};

function flattenBytes<D extends ByteDirectory>(source: D, output: ByteManifest, prefix: string, options: ByteOptions): void {
    for (const key in source) {
        let entry = source[key];
        let selected = options;
        const name = prefix + key;
        if (Array.isArray(entry)) {
            var tupleMarker: number | undefined = 9;
            console.log("tuple", name);
            selected = mergeByteOptions(options, { level: markLevel(9) });
            entry = entry[0] as unknown as D[Extract<keyof D, string>];
        }
        if (ArrayBuffer.isView(entry)) output[name] = [entry, selected];
        else {
            console.log("directory", name);
            const directory = { level: 0, directory: true };
            output[name + "/"] = [new Uint8Array(0), directory];
            flattenBytes(entry as ByteDirectory, output, name + "/", options);
        }
        console.log("visited", name, typeof tupleMarker);
    }
}

function printFlatBytes(): void {
    const output: ByteManifest = {};
    const bytes = new Uint8Array([5, 128]);
    flattenBytes({ "2": bytes.subarray(1), empty: new Uint8Array(0) }, output, "", { level: markLevel(6) });
    for (const key in output) {
        const [view, options] = output[key];
        console.log(key, options.level, view[0]);
    }
}

printFlatBytes();

const mergedArchiveOptions = mergeByteOptions({ level: 5 }, { stamp: 9 });
console.log(mergedArchiveOptions.level, mergedArchiveOptions.stamp);

function addFileOptions(files: FileTable, options: { level: number, label: string }): void {
    files["passed"] = [new Uint8Array([5]), options];
}

function printSharedOptions(): void {
    const files: FileTable = {};
    let options = { level: 1, label: "first" };
    files["local"] = [new Uint8Array([4]), options];
    const [first, earlier] = files["local"];
    console.log("before", first[0], earlier.level, earlier.label);
    options.level = 2;
    addFileOptions(files, options);
    options = { level: 3, label: "new" };
    files["new"] = [new Uint8Array([6]), options];
    for (const key in files) {
        const [bytes, settings] = files[key];
        console.log(key, bytes[0], settings.level, settings.label);
    }
}

printSharedOptions();
