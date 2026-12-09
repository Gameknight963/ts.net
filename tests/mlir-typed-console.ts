export {};

function argument(name: string, value: number): number {
    console.log(name);
    return value;
}

function display(value?: number): number {
    console.log(value, false, "");
    return 0;
}

console.log();
console.log("", "", "value", "");
console.log(argument("left", -0), true, argument("right", 9), "ready");
console.log(-0, NaN, Infinity, -Infinity, false);
console.log(console.log("inner"), argument("after inner", 2));
display(-0);

const start = performance.now();
const finish = performance.now();
console.log(start >= 0, finish >= start);
