export {};

const bytes = new Uint8Array([5, 9]);
const files: Record<string, Uint8Array> = {};
files["part.bin"] = bytes.subarray(1);
files["empty.bin"] = new Uint8Array(0);

function flag(value: boolean): boolean {
    console.log("argument", value);
    return value;
}

function key(): number {
    console.log("index");
    return 0;
}

function inspect(file: Uint8Array, read: boolean, indexed: boolean): number {
    if (!read) return -2;
    if (indexed) return file[key()] ?? -1;
    return file.length;
}

console.log(inspect(bytes, true, true));
console.log(inspect(files["part.bin"], true, true));
console.log(inspect(files["empty.bin"], true, false));
console.log(inspect(files["missing.bin"], flag(false), false));
try { inspect(files["missing.bin"], flag(true), true); }
catch { console.log("missing entry"); }
