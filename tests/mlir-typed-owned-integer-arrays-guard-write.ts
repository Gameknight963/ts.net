export {};

const source = new Uint16Array(1);
const output = new Int32Array(1);
for (let index = source[0]; index < (index = source[99], 1); index++) {
    output[index] = 8;
}
console.log(output[source[99]], output[0]);
