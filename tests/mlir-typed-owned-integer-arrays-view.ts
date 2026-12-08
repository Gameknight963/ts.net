export {};

const source = new Uint16Array(1);
const bytes = new Uint8Array(source.buffer);
bytes[0] = 1;
bytes[1] = 2;
console.log(source[0], bytes[0], bytes[1]);
