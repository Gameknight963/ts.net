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
Map.prototype.get = (): number => 42;
changedOnPrototype();
