export {};

function clamp(value: number): number {
    return Math.max(0, Math.min(3, value));
}

function mark(label: string, value: number): number {
    console.log(label);
    return value;
}

console.log(clamp(0.5), clamp(-1), clamp(8));
console.log(Math.min(), Math.max(), Math.min(7), Math.max(9));
console.log(1 / Math.min(-0, 0), 1 / Math.min(0, -0), 1 / Math.min(-0, -0));
console.log(1 / Math.max(-0, 0), 1 / Math.max(0, -0), 1 / Math.max(-0, -0));
console.log(Math.max(mark("first", 0 / 0), mark("second", 2), mark("third", 5)));
console.log(Math.min(1 / 0, -1 / 0, 4), Math.max(-1 / 0, 1 / 0, 4));
const values: number[] = [6];
console.log(Math.min(values[0], 7), Math.max(values[2], 7));
// @ts-expect-error The runtime still coerces explicit undefined.
console.log(Math.min(void mark("void operand", 0), mark("after void", 2)));
console.log(Math.ceil(mark("ceil", 1.5)), Math.ceil(-1.5), 1 / Math.ceil(-0.1), 1 / Math.ceil(-0));
console.log(Math.ceil(values[2]), Math.ceil(1 / 0), Math.ceil(-1 / 0));

console.log(Math.log(mark("log", 1)), Math.log(-1), Math.log(-0), Math.log(0));
console.log(Math.log(values[2]), Math.log(1 / 0), Math.log(-1 / 0));
console.log(Math.ceil(Math.max(8, Math.min(13, Math.log(65536))) * 1.5));
