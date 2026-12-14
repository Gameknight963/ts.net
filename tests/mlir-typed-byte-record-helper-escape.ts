export {};

const files: Record<string, Uint8Array> = {};
files["bytes.bin"] = new Uint8Array([5]);

function identity(file: Uint8Array): Uint8Array { return file; }

console.log(identity(files["bytes.bin"])[0], identity(files["missing.bin"]));
