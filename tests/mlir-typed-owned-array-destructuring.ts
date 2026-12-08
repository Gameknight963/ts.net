export {};

let builds = 0;
function make() {
    builds++;
    const values = new Uint16Array(2);
    values[1] = 18;
    return { values, alias: values };
}

function readEarly(): number {
    return first[1];
}

try {
    console.log(readEarly());
} catch {
    console.log("uninitialized");
}

const { alias: first, values: second } = make();
first[1] = 27;
console.log(second[1], builds);

function local(): number {
    let { values: value, values: sameValue } = make();
    sameValue[0] = 43;
    return value[0];
}
console.log(local(), builds);
