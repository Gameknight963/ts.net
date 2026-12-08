export {};

function select(flag: boolean): Uint16Array | Int32Array {
    let output: Uint16Array | Int32Array;
    if (flag) output = new Uint16Array(1);
    else output = new Int32Array(1);
    output[0] = -1;
    return output;
}

console.log(select(true)[0], select(false)[0]);
