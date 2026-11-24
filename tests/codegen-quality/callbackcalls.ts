export {};
const callbacks: (() => number)[] = [];
for (let i = 0; i < 100000; i++) callbacks.push(() => i);
function work(): number {
    let sum = 0;
    for (let i = 0; i < callbacks.length; i++) sum += callbacks[i]();
    return sum;
}
console.log(work());
