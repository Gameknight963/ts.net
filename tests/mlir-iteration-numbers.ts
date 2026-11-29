export {};
function sum(input: number[]): number {
    let result = 0;
    for (const value of input) {
        if (value === 2) continue;
        if (value === 4) break;
        result += value;
    }
    return result;
}
function closures(): number {
    const callbacks: (() => number)[] = [];
    for (let value of [1, 2, 3]) { callbacks.push(() => value); value += 10; }
    return callbacks[0]() + callbacks[1]() + callbacks[2]();
}
console.log(sum([1, 2, 3, 4, 5]), sum([]), closures());
