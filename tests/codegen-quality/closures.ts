export {};
function work(): number {
    const callbacks: (() => number)[] = [];
    for (let i = 0; i < 100000; i++) callbacks.push(() => i);
    let sum = 0;
    for (let i = 0; i < callbacks.length; i++) sum += callbacks[i]();
    return sum;
}
console.log(work());
