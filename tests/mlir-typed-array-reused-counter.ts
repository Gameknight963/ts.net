export {};

function build(): Int32Array {
    const input = new Uint16Array(2);
    input[0] = 1;
    const output = new Int32Array(3);
    let index: number = input[0];
    for (; index < 3; index++) output[index] = index + 5;
    return output;
}

const output = build();
console.log(output[0], output[1], output[2]);
