export {};

function make() {
    const values = new Uint16Array(1);
    return { values };
}

function unusedDefault(): never {
    throw new Error("default evaluated");
}

const { values = unusedDefault() } = make();
console.log(values[0], values.length);
