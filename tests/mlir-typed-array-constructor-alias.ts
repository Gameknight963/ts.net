export {};

const u8 = Uint8Array;
const bytes = new u8([1, 257, -1]);
const empty = new u8(0);
console.log(bytes.length, bytes[0], bytes[1], bytes[2], empty.length);
