export {};

function select(flag: boolean): Uint16Array | Int32Array {
    let output: Uint16Array | Int32Array;
    if (flag) output = new Uint16Array(1);
    else output = new Int32Array(1);
    output[0] = -1;
    return output;
}

console.log(select(true)[0], select(false)[0]);

function branch(flag: boolean): Uint16Array | Int32Array {
    return flag ? new Uint16Array([65537]) : new Int32Array([65537]);
}

console.log(branch(true)[0], branch(false)[0]);

function output(value?: Uint16Array | Int32Array): Uint16Array | Int32Array {
    return value || new Uint16Array([65537]);
}

console.log(output(new Int32Array([65537]))[0], output()[0]);

const searchValues: number[] = [2, 5, 5];
const start: any = "-1";
const needle: any = "5";
console.log(searchValues.indexOf(needle), searchValues.indexOf(5, start));
