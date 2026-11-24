export {};
const data = new Map<number, number>();
for (let i = 0; i < 10000; i++) data.set(i, i + 1);
function work(): number {
    let total = 0;
    for (let pass = 0; pass < 10; pass++) data.forEach((value, key) => {total += value + key;});
    return total;
}
console.log(work());
