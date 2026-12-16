export {};

const empty = new Uint8Array(0);
const decoder = new TextDecoder();

const prefix = new Uint8Array([0xe2]);
console.log(decoder.decode(prefix, { stream: true }).length);
console.log(decoder.decode(empty, { stream: true }).length);
const suffix = new Uint8Array([0x82, 0xac]);
console.log(decoder.decode(suffix).charCodeAt(0));
