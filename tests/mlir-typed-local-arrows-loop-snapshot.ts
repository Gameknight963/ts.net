export {};

function work(): number {
    let total = 0;
    for (let i = 0; i < 4; i++) {
        const read = (): number => i;
        const add = (x: number): number => i + x;
        total += read() + add(1);
    }
    return total;
}

console.log(work());
