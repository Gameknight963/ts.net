export {};

const Bytes = Uint8Array, bytes = new Bytes([1, 256, -1]);
console.log(bytes[0], bytes[1], bytes[2], bytes.length, bytes[3]);
