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
