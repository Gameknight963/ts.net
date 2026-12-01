export {};
function make(base: number): (value: number) => number {
    return value => value + base;
}
const callback = make(7);
function work(): number {
    let sum = 0;
    for (let i = 0; i < 100000; i++) sum += callback(i);
    return sum;
}
console.log(work());
