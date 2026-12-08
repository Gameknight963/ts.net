export {};

function checkMap(): number {
    const map = new Map<number, number>();
    for (let i = 0; i < 40; i++) map.set(i, i + 1);
    console.log(map.size, map.delete(3), map.has(3));

    const alias = map.set(3, 30);
    const empty: number[] = [];
    const missing: number = empty[0];
    const nan: number = 0 / 0;
    let order: number = 0;
    alias.set(order = order * 10 + 1, order = order * 10 + 2).set(-0, -0);
    map.set(nan, 3).set(missing, 4).set(2, missing);
    console.log(order, map.get(1), map.get(3), 1 / map.get(0)!);
    console.log(map.get(nan), map.get(missing), map.has(2), map.get(2));
    console.log(map.size, map.delete(-0), map.delete(0), map.delete(nan), alias.size);
    console.log(5 + map.get(999)!);
    alias.clear();
    console.log(map.size, map.has(missing));
    map.set(5, 5);
    return alias.get(5)!;
}

console.log(checkMap());

function put(key: number, count: number): number {
    counts.set(key, count);
    return counts.size;
}

function readAlias(key: number): number {
    return alias.get(key)!;
}

try {
    put(1, 2);
} catch {
    console.log("map before initialization");
}
const counts = new Map<number, number>();
const alias = counts.set(1, 2);
put(2, 3);
console.log(readAlias(2), counts.size, alias.delete(1), counts.has(1));
