export {};

const ids = new Set<number>();
const alias = ids.add(-0).add(0).add(1).add(2);
console.log(ids.size, alias.has(1));

function readDense(): number {
    let total = 0;
    ids.forEach((value: number, key: number): void => { total += value + key; });
    let sign = 1;
    alias.forEach((value: number): void => { sign *= value; });
    console.log(1 / sign);
    return total;
}
console.log(readDense());
console.log(alias.delete(1));
ids.add(1);
function readOrder(): number {
    let digits = 0;
    alias.forEach((value: number): void => { digits = digits * 10 + value; });
    return digits;
}
console.log(readOrder());

function readSparse(): number {
    const values = new Set<number>();
    const empty: number[] = [];
    const missing = empty[0];
    const nan = 0 / 0;
    values.add(5).add(3).add(9).add(3);
    values.delete(3);
    values.add(3);
    let digits = 0;
    values.forEach((value: number): void => { digits = digits * 10 + value; });
    console.log(digits);

    values.add(nan).add(nan);
    let result = 0;
    values.forEach((value: number, _key: number): void => { result = value; });
    console.log(values.has(nan), values.size, result);
    values.add(missing);
    values.forEach((value: number, _key: number): void => { result = value; });
    console.log(result);
    values.forEach((_value: number, key: number): void => { result = key; });
    console.log(result);
    values.clear();
    let count = 0;
    values.forEach((): void => { count++; });
    console.log(count, values.has(missing));
    values.add(2);
    values.forEach((): void => { count++; });
    return count;
}
console.log(readSparse());
