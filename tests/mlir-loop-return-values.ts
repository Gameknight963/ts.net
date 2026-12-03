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
