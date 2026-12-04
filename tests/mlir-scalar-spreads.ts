export {};

function sumCopies(count: number, seed: number): number {
    const source = {x: seed, y: 2};
    let total = 0;
    for (let i = 0; i < count; i++) {
        source.x = i + seed;
        const copy = {...source};
        copy.y = i;
        total += copy.x + copy.y;
    }
    return total;
}
console.log(sumCopies(0, 5), sumCopies(3.5, 2), sumCopies(4, NaN));

function snapshotTwice(seed: number, replacement: number): number {
    const source = {x: seed, y: 2};
    const first = {...source};
    source.x = replacement;
    const second = {...source};
    first.y = first.x;
    second.y = first.y;
    return first.x + second.x + second.y;
}
console.log(snapshotTwice(3, 7), snapshotTwice(-0, -0), snapshotTwice(NaN, 7));

function optionalField(value: number | undefined): void {
    const source = {x: value, y: 2};
    const copy = {...source};
    console.log(copy.x === undefined, Object.is(copy.x, -0), Number.isNaN(copy.x));
}
optionalField(undefined);
optionalField(-0);
optionalField(NaN);

function conditionalWrite(change: boolean): number {
    const source = {x: 3, y: 7};
    if (change) source.x = 5;
    const copy = {...source};
    return copy.x + copy.y;
}
function overwrittenWrite(change: boolean): number {
    const source = {x: 3, y: 7};
    if (change) source.x = 5;
    source.x = 6;
    const copy = {...source};
    return copy.x + copy.y;
}
console.log(conditionalWrite(false), conditionalWrite(true), overwrittenWrite(false), overwrittenWrite(true));

function escapingCopy(seed: number) {
    const source = {x: seed, y: 2};
    const copy = {...source};
    return copy;
}
const escaped = escapingCopy(11);
console.log(escaped !== escapingCopy(11), Object.keys(escaped).join(","));

function inheritedSetter(): number {
    const source = {x: 1, y: 2};
    const copy = {...source};
    (copy as any).inheritedSpreadField = 9;
    return copy.x + copy.y;
}
let setterValue = 0;
Object.defineProperty(Object.prototype, "inheritedSpreadField", {
    configurable: true, set(value: number) { setterValue = value; }
});
console.log(inheritedSetter(), setterValue);
delete (Object.prototype as any).inheritedSpreadField;

let getterCalls = 0;
const accessor = {get x() { return ++getterCalls; }, y: 2};
const fromAccessor = {...accessor};
console.log(fromAccessor.x, fromAccessor.y, getterCalls);
