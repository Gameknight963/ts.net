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

class PackedPoint {
    value = 0;
    name = "point";
    enabled = true;
    constructor(value: number) { this.value = value; }
}
function packed() {
    const points: PackedPoint[] = [];
    for (let i = 0; i < 4; i++) points.push(new PackedPoint(i));
    let sum = 0;
    for (let i = 0; i < points.length; i++)
        sum += points[i].value + points[i].name.length + (points[i].enabled ? 1 : 0);
    return sum;
}
console.log(packed());
const push = Array.prototype.push;
let reads = 0;
try {
    Object.defineProperty(Array.prototype, "push", { configurable: true, get() { reads++; return push; } });
    console.log(packed(), reads);
} finally {
    Object.defineProperty(Array.prototype, "push", { configurable: true, writable: true, value: push });
}

function capturedFactory(base: number) {
    class LocalPoint {
        value = 0;
        constructor(value: number = 1) { this.value = value; }
    }
    const points: LocalPoint[] = [];
    for (let i = 0; i < 4; i++) points.push(new LocalPoint(i + 2));
    let sum = base;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
console.log(capturedFactory(3), capturedFactory(8));

class ConstantPoint {
    value = -0;
    name = "\ud800x";
    enabled = false;
}
function constants() {
    const points: ConstantPoint[] = [];
    for (let i = 0; i < 5; i++) points.push(new ConstantPoint());
    let sum = 0;
    for (let i = 0; i < points.length; i++)
        sum += 1 / points[i].value + points[i].name.length + (points[i].enabled ? 1 : 0);
    return sum;
}
console.log(constants());

function integerLoopControl(): number {
    let sum = 0;
    outer: for (let i = 0; i < 9; i++) {
        for (let j = 0; j < 3; j++) {
            if (i === 2) continue outer;
            if (i === 5) break outer;
            if (j === 1) continue;
            sum += i * 10 + j;
        }
    }
    return sum;
}
function integerLoopExit(): number {
    for (let i = 0; i < 2147483647; i++) {
        if (i === 3) return i;
    }
    return -1;
}
function integerLoopFirst(): number {
    for (let i = 0; i < 5; i++) return i;
    return -1;
}
function integerLoopWrites(): number {
    let sum = 0;
    for (let i = 0; i < 7; i++) {
        if (i === 0) [i] = [4];
        sum += i;
    }
    for (let i = 0; i < 5; i++) {
        if (i === 0) for (i of [3]) sum += i;
        sum += i;
    }
    return sum;
}
function integerLoopFinally(): number {
    for (let i = 0; i < 6; i++) {
        try {if (i >= 0) continue;}
        finally {if (i === 2) return i;}
    }
    return -1;
}
const integerSlots = [0, 0, 0];
for (let i = 0; i < 3; i++) integerSlots[i] = (i & 1) + i;
for (let i = 0; i < 0; i++) throw new Error('empty loop ran');
console.log('integer loops', integerLoopControl(), integerLoopExit(), integerLoopFirst(),
    integerLoopWrites(), integerLoopFinally(), integerSlots.join(','));
function guardedIntegerLoop(input: number): number {
    const limit = input;
    let sum = 0;
    for (let i = 0; i < limit; i++) sum += i + 1;
    return sum;
}
const checkedIndices: number[] = [];
function stopAtFour(index: number): void {
    checkedIndices.push(index);
    if (index === 4) throw new Error('limit');
}
function guardedOversizedLoop(input: number): void {
    const limit = input;
    for (let i = 0; i < limit; i++) stopAtFour(i);
}
console.log('guarded integer limits', guardedIntegerLoop(4.5), guardedIntegerLoop(NaN),
    guardedIntegerLoop(-Infinity), guardedIntegerLoop(undefined as unknown as number));
for (const input of [2147483648, Infinity]) {
    try { guardedOversizedLoop(input); }
    catch { console.log('oversized integer limit', checkedIndices.splice(0).join(',')); }
}

class MixedPoint {
    row = 0;
    adjusted = 0;
    constructor(row: number, adjusted: number) { this.row = row; this.adjusted = adjusted; }
}
function mixed(count: number) {
    const points: MixedPoint[] = [];
    for (let i = 0; i < count; i++) points.push(new MixedPoint(i, i + 3));
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].row * 10 + points[i].adjusted;
    return sum;
}
console.log(mixed(4), mixed(2.5), mixed(0), mixed(-1), mixed(NaN));

function replacedClass() {
    class ReplaceablePoint { value = 1; }
    class ReplacementPoint { value = 2; }
    // @ts-expect-error Exercise the runtime path for a reassigned class.
    [ReplaceablePoint] = [ReplacementPoint];
    const points: ReplaceablePoint[] = [];
    for (let i = 0; i < 4; i++) points.push(new ReplaceablePoint());
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
console.log(replacedClass());

function classBeforeInitialization() {
    const points: LaterPoint[] = [];
    for (let i = 0; i < 0; i++) points.push(new LaterPoint());
    let sum = 0;
    for (let i = 0; i < points.length; i++) sum += points[i].value;
    return sum;
}
console.log(classBeforeInitialization());
class LaterPoint { value = 1; }

function freshInstances(count: number, offset: number): number {
    const Build: any = function (this: any, value: number): void { this.freshNumericValue = value; };
    let sum = offset;
    for (let i = 0; i < count; i++) {
        const item = new Build(i) as { freshNumericValue: number };
        sum += item.freshNumericValue;
    }
    return sum;
}
console.log(freshInstances(4, 1), freshInstances(2.5, -0), Object.is(freshInstances(0, -0), -0));
let fieldWrites = 0;
try {
    Object.defineProperty(Object.prototype, "freshNumericValue", {
        configurable: true,
        get() { return 10; },
        set() { fieldWrites++; }
    });
    console.log(freshInstances(3, 1), fieldWrites);
} finally {
    delete (Object.prototype as any).freshNumericValue;
}

function changingBound(): number {
    const Build: any = function (this: any, value: number) { this.value = value; };
    let limit = 4;
    for (let i = 0; i < limit; i++) {
        const item = new Build(i) as { value: number };
        limit += item.value / 8;
    }
    return limit;
}
function replacementResult(): number {
    const Build: any = function (this: any, value: number) { this.value = value; return { value: 7 }; };
    let total = 0;
    for (let i = 0; i < 4; i++) {
        const item = new Build(i) as { value: number };
        total += item.value;
    }
    return total;
}
console.log(changingBound(), replacementResult());

function possiblyMissingField(count: number, input: number): number {
    const Build: any = function (this: any, value: number, unused: number) { this.value = value; };
    let total = 0;
    for (let i = 0; i < count; i++) {
        const item = new Build(input, i) as { value: number };
        total += item.value;
    }
    return total;
}
console.log(possiblyMissingField(3, 2), possiblyMissingField(2, undefined as any), possiblyMissingField(NaN, 2));

interface PackedToken { kind: string; width: number; raw: string }
function packedTokens(count: number): number {
    const tokens: PackedToken[] = [];
    for (let i = 0; i < count; i++) tokens.push({ kind: i & 1 ? "even" : "odd", width: i, raw: "source" });
    let total = 0;
    for (let i = 0; i < tokens.length; i++) {
        const token = tokens[i];
        total += token.kind.length + token.width + token.raw.length;
    }
    return total;
}
console.log(packedTokens(4), packedTokens(2.5), packedTokens(0));
let recordReads = 0;
try {
    Object.defineProperty(Array.prototype, "push", { configurable: true, get() { recordReads++; return push; } });
    console.log(packedTokens(4), recordReads);
} finally {
    Object.defineProperty(Array.prototype, "push", { configurable: true, writable: true, value: push });
}
