export {};
const data = new Set<number>();
for (let i = 0; i < 10000; i++) data.add(i);
function work(): number {
    let total = 0;
    for (let pass = 0; pass < 10; pass++) data.forEach((value, key) => {total += value + key;});
    return total;
}
console.log(work());
