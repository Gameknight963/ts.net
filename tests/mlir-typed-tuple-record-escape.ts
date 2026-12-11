export {};

const files: Record<string, [Uint8Array, { level: number }]> = {};
const options = { level: 1 };
files["file"] = [new Uint8Array([17]), options];
Object.defineProperty(options, "level", { get: (): number => 12 });
const [bytes, saved] = files["file"];
console.log(bytes[0], saved.level);
