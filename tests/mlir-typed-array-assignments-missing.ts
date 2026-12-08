export {};

function select(flag: boolean): Uint16Array | undefined {
    let output: Uint16Array | undefined;
    if (flag) output = new Uint16Array(2);
    return output;
}

const selected = select(false);
console.log(selected === undefined);
