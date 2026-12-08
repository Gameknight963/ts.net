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

function checkTraversal(): number {
    const consecutive = new Map<number, number>();
    consecutive.set(-0, 4).set(1, 5).set(2, 6).set(1, 8);
    let denseSum = 0;
    consecutive.forEach((value: number, key: number): void => { denseSum += value + key; });
    console.log(denseSum);
    let firstKey = 10;
    consecutive.forEach((_value: number, key: number): void => { firstKey = firstKey * key; });
    console.log(1 / firstKey);
    consecutive.delete(1);
    consecutive.set(1, 7);
    let denseOrder = 0;
    consecutive.forEach((value: number): void => { denseOrder = denseOrder * 10 + value; });
    console.log(denseOrder);

    const ordered = new Map<number, number>();
    ordered.set(5, 2).set(3, 3).set(7, 1);
    ordered.set(5, 4);
    ordered.delete(3);
    ordered.set(3, 5);

    let order = 0;
    ordered.forEach((value: number): void => { order = order * 10 + value; });
    console.log(order);

    const empty: number[] = [];
    const missing = empty[0];
    const nan = 0 / 0;
    ordered.set(missing, 6).set(-0, -0).set(nan, 8).set(nan, 9);
    let lastKey = 123;
    ordered.forEach((_value: number, key: number): void => { lastKey = key; });
    console.log(lastKey);
    ordered.delete(0);
    ordered.delete(nan);
    ordered.forEach((_value: number, key: number): void => { lastKey = key; });
    console.log(lastKey);

    ordered.set(4, missing);
    let sum = 0;
    ordered.forEach((value: number): void => { sum += value; });
    console.log(sum);
    ordered.clear();
    ordered.forEach((): void => { order++; });
    console.log(ordered.size);
    const withEffects = new Map<number | undefined, number>();
    let effects = 0;
    withEffects.set(void (effects = effects * 10 + 1), effects = effects * 10 + 2);
    console.log(effects, withEffects.get(undefined));
    ordered.set(missing, 11).set(0, 21);
    for (let i = 1; i < 100; i++) {
        ordered.set(i, i);
        ordered.delete(i);
    }
    let survivingOrder = 0;
    ordered.forEach((value: number): void => { survivingOrder = survivingOrder * 10 + value; });
    console.log(survivingOrder, ordered.get(missing), ordered.size);
    ordered.delete(missing);
    ordered.delete(0);
    ordered.set(5, 9);
    let latest = 0;
    ordered.forEach((value: number): void => { latest = value; });
    console.log(latest, ordered.size);
    return order;
}

console.log(checkTraversal());
