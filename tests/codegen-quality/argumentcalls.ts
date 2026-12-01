export {};
const item = {value: 7};
const callback = (item: {value: number}, value: number): number => item.value + value;
function invoke(callback: (item: {value: number}, value: number) => number, item: {value: number}, value: number): number {
    return callback(item, value);
}
function work(): number {
    let sum = 0;
    for (let i = 0; i < 100000; i++) sum += invoke(callback, item, i);
    return sum;
}
console.log(work());
