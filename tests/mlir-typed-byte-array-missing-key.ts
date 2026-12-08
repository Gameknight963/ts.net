export {};

const output = new Uint8Array(2);
output[output[99]] = 257;
console.log(output[output[99]], output[0]);
