export {};

function first(): number {
    return table[0];
}

try {
    first();
} catch {
    console.log("early read failed");
}
console.log("before factory");
const table = (() => {
    const values = new Int32Array(4);
    for (let i = 0; i < values.length; i++) values[i] = i * 3 + 1;
    return values;
})();
console.log("after factory");

function replaceThird(value: number): void {
    table[2] = value;
}

replaceThird(77);
console.log(first(), first(), table[2], table.length);
