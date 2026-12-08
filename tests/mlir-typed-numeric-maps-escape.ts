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

Map.prototype.get = (): number => 42;
changedOnPrototype();
console.log(shared.get(1));
