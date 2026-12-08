export {};

const Bytes = Uint8Array, bytes = new Bytes([1, 256, -1]);
console.log(bytes[0], bytes[1], bytes[2], bytes.length, bytes[3]);
const sized = new Bytes(2);
const empty = new Bytes();
sized[1] = 258;
bytes[0] = sized[1];
console.log(bytes[0], sized[0], sized[1], empty.length);
