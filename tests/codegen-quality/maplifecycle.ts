export {};
function work(): number {
    const map = new Map<number, number>();
    for (let i = 0; i < 10000; i++) map.set(i, i + 1);
    let total = 0;
    for (let i = 0; i < 10000; i++) total += map.get(i)!;
    for (let i = 0; i < 10000; i += 2) map.delete(i);
    return total + map.size;
}
console.log(work());
