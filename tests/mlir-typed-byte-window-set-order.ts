export {};

let order = 0;
function first(source: Uint8Array): number {
    order = order * 10 + 1;
    source[0] = 11;
    return 0;
}
function last(target: Uint8Array): number {
    order = order * 10 + 2;
    target[3] = 91;
    return 2;
}
function offset(source: Uint8Array, value: number): number {
    order = order * 10 + 3;
    source[0] = 13;
    return value;
}

const target = new Uint8Array(4);
const source = new Uint8Array([5, 7]);
target.set(source.subarray(first(source), last(target)), offset(source, 0.9));
console.log(order, target[0], target[1], target[3]);
try {
    target.set(source.subarray(first(source), last(target)), offset(source, 3));
} catch {
    console.log(order, source[0], target[0], target[1], target[3]);
}

const copied = (target.set(source, 0), order);
target.set(source, 1), target.set(source, 2);
console.log(copied, target[0], target[1], target[2], target[3]);
try {
    target.set(source, 3), order += 1000;
} catch {
    console.log("range", order);
}
