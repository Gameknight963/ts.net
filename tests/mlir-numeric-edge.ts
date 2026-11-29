export {};
function effects(): number {
    let x = 1;
    let y = x + (x = 2);
    console.log(y);
    x = 1;
    x += (x = 2);
    console.log(x);
    x = 4;
    y = x++ + ++x;
    console.log(y);
    console.log(x);
    return 0;
}
function pick(x: number, y: number): number {
    if (x === y) return 1;
    if (x !== y) return 2;
    return 3;
}
function comparisons(x: number): number {
    let result = 0;
    if (x < 0) result += 1;
    if (x > 0) result += 2;
    if (x <= 0) result += 4;
    if (x >= 0) result += 8;
    if (x === x) result += 16;
    if (x !== x) result += 32;
    if (!(x < 0)) result += 64;
    return result;
}
function order(a: number, b: number): number { return a * 10 + b; }
function echo(n: number): number { console.log(n); return n; }
effects();
console.log(pick(0 / 0, 0 / 0));
console.log(pick(-0, 0));
console.log(comparisons(0 / 0));
console.log(comparisons(-0));
console.log(comparisons(-1));
console.log(comparisons(1));
console.log(comparisons(1 / 0));
console.log(comparisons(-1 / 0));
console.log(1 / -0);
console.log(1 / -(-0));
let x = 1;
console.log(order(x++, x++));
console.log(x);
if (true) console.log(11);
if (false) console.log(99);
console.log(order(echo(4), echo(5)));
