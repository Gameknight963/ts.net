export {};
let effects = 0;
function effect(value: number): number { effects++; return value; }
function work(): number {
    const source = { x: 0, y: 2 };
    const copies: { x: number; y: number }[] = [];
    for (let i = 0; i < 3; i++) {
        source.x = effect(i + 7);
        const copy = { ...source };
        copy.y = i;
        copies.push(copy);
    }
    let total = 0;
    for (const copy of copies) total += copy.x + copy.y;
    return total;
}
console.log(work(), effects);
