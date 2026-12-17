export {};

const empty = new Uint8Array(0);
const exposed = empty;
const readLength = () => empty.length;
const decoder = new TextDecoder();

console.log(exposed.length);
console.log((() => readLength())());
console.log(decoder.decode(empty, { stream: true }).length);
