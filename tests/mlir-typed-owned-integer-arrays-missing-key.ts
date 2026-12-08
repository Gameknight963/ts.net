export {};

const source = new Uint16Array(1);
const output = new Int32Array(1);
for (let index = source[0]; index < 1; index++) {
    index = source[99];
    output[index] = 7;
}
console.log(output[source[99]], output[0]);
