export {};

function sumRead(row: { value: number }, count: number): number {
    let total = 0;
    for (let i = 0; i < count; i++) total += 1 / row.value;
    return total;
}

const row = { value: 2 };
console.log(sumRead(row, 4));
row.value = -0;
console.log(sumRead(row, 2) === -Infinity);
row.value = NaN;
console.log(Number.isNaN(sumRead(row, 2)));
row.value = undefined as any;
console.log(Number.isNaN(sumRead(row, 2)));

let reads = 0;
Object.defineProperty(row, "value", { get() { return ++reads; }, configurable: true });
console.log(sumRead(row, 0), reads);
console.log(sumRead(row, 4), reads);
delete (row as { value?: number }).value;
Object.setPrototypeOf(row, { value: 4 });
console.log(sumRead(row, 4));

const proxy = new Proxy({ value: 1 }, {
    get(target, key, receiver) {
        if (key === "value") return ++target.value;
        return Reflect.get(target, key, receiver);
    }
});
console.log(sumRead(proxy, 3));
console.log(sumRead(null as any, 0));
try { sumRead(null as any, 1); }
catch (error) { console.log(error instanceof TypeError); }

function sumWithWrites(row: { value: number }): number {
    let total = 0;
    for (let i = 0; i < 4; i++) {
        total += row.value;
        row.value++;
    }
    return total;
}

const mutable = { value: 1 };
console.log(sumWithWrites(mutable), mutable.value);
