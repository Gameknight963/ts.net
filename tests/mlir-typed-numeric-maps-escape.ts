export {};

function changedOnInstance(): void {
    const map = new Map<number, number>();
    map.set(1, 4);
    map.get = (key: number): number => key + 10;
    console.log(map.get(1));
}

function changedOnPrototype(): void {
    const map = new Map<number, number>();
    map.set(1, 4);
    console.log(map.get(1));
}

changedOnInstance();

function nestedMap(): () => number {
    const local = new Map<number, number>();
    local.set(1, 6);
    return (): number => local.get(1)!;
}
console.log(nestedMap()());

const shared = new Map<number, number>();
shared.set(1, 7);
function escape(): Map<number, number> { return shared; }
console.log(escape() === shared);

const changing = new Map<number, number>();
changing.set(1, 2).set(2, 3);
let sum = 0;
changing.forEach((value: number, key: number): void => {
    if (key === 1) changing.delete(2);
    sum += value;
});
console.log(sum);

function lateCapture(nonempty: boolean): number {
    const entries = new Map<number, number>();
    if (nonempty) entries.set(1, 2);
    entries.forEach((value: number): void => { total += value; });
    let total = 0;
    return total;
}
console.log(lateCapture(false));
try {
    lateCapture(true);
} catch {
    console.log("map callback before initialization");
}

Map.prototype.get = (): number => 42;
changedOnPrototype();
console.log(shared.get(1));
