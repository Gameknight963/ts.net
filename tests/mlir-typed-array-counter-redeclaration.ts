export {};

function build(): number {
    const input = new Uint16Array(1);
    const output = new Int32Array(1);
    var index: number = 0;
    for (; index < 1; index++) {
        var index: number = input[99];
        output[index] = 7;
        break;
    }
    return output[input[99]];
}

console.log(build());
