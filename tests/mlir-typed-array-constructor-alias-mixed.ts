export {};

const u8 = Uint8Array;
const constructors = [u8];
const bytes = new u8(3);
console.log(constructors[0] === Uint8Array, bytes.length, bytes[0], bytes[1], bytes[2]);
