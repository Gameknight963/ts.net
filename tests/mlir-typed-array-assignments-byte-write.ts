export {};

const bytes = new Uint8Array([2]);
const words = new Uint16Array(2);
words[bytes[0] - 1]++;
bytes[0] = 1;
console.log(bytes[0], words[0], words[1]);
