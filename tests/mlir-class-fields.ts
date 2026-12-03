export {};
class Small {
    value = 3;
    label = "small";
    enabled = true;
    missing: number | undefined;
    read(): number { return this.value; }
}
const a = new Small(), b = new Small();
console.log(a.value, a.label, a.enabled, a.missing, a.read(), a !== b, a instanceof Small);
console.log(Object.hasOwn(a, "missing"), Object.keys(a).join(","));
a.value = 8; a.label = "changed"; a.enabled = false; a.missing = 4;
console.log(a.read(), a.label, a.enabled, a.missing, b.read());
const changed: any = new Small();
changed.label = null;
changed.enabled = undefined;
console.log(changed.label, changed.enabled, Object.hasOwn(changed, "enabled"));
changed.value = "text";
changed.extra = 9;
console.log(changed.value, changed.label, changed.enabled, changed.extra, Object.keys(changed).join(","));
const descriptor: any = new Small();
Object.defineProperty(descriptor, "value", { get() { return 19; }, enumerable: false });
console.log(descriptor.value, Object.keys(descriptor).join(","));
delete descriptor.label; descriptor.label = "again";
console.log(Object.keys(descriptor).join(","), descriptor.label);
const frozen = Object.freeze(new Small());
try { (frozen as any).value = 10; } catch (error) { console.log(error instanceof TypeError); }
console.log(frozen.value, Object.isFrozen(frozen));
class Other { label = 7; value = "other"; read(): string { return this.value; } }
const other = new Other();
console.log(other.label, other.read(), other instanceof Small, a instanceof Other);
function factory(seed: number) {
    return class Local { value = seed; read(): number { return this.value + seed; } };
}
const A = factory(5), B = factory(9);
console.log(new A().read(), new B().read(), A !== B, new A() instanceof B);
class Derived extends Small { extra = 6; read(): number { return super.read() + this.extra; } }
const derived = new Derived();
console.log(derived.read(), derived instanceof Small, derived instanceof Derived);
const alternate: any = Reflect.construct(Small, [], Other);
console.log(alternate.value, alternate.label, alternate instanceof Small, alternate instanceof Other);
class EmptyKey { "" = 11; read(): number { return this[""]; } }
console.log(new EmptyKey().read());
class OutOfOrder {
    first = this.initialize();
    second = 2;
    initialize(): number { (this as any).second = 9; return 1; }
}
const ordered = new OutOfOrder();
console.log(ordered.first, ordered.second, Object.keys(ordered).join(","));
class Wide { a = 1; b = 2; c = 3; d = 4; e = 5; }
class NonScalar { value = { a: 4 }; }
console.log(Object.values(new Wide()).join(","), new NonScalar().value.a);
class Returns { value = 1; constructor() { return { value: 31 }; } }
console.log(new Returns().value);
class Throws { value = 1; constructor() { throw new Error("constructor"); } }
try { new Throws(); } catch (error) { console.log((error as Error).message); }
const cloned = structuredClone(new Small());
console.log(cloned.value, cloned.label, cloned.enabled, cloned.missing, cloned instanceof Small);

class Labeled {label = 'before';}
class OtherLabel {label = 'different';}
function setLabels(input: Labeled[]): void {
    const rows = input;
    for (let i = 0; i < rows.length; i++) rows[i].label = 'updated';
}
function labelLengths(input: Labeled[], initial: number): number {
    const rows = input;
    let total = initial;
    for (let i = 0; i < rows.length; i++) total += rows[i].label.length;
    return total;
}
const repeated = new Labeled();
const dense = [repeated, repeated, new Labeled()];
setLabels(dense);
console.log('string slots', dense[0] === dense[1], repeated.label, labelLengths(dense, 4),
    Object.is(labelLengths([], -0), -0));
const first = new Labeled(), fixed = Object.freeze(new Labeled()), last = new Labeled();
try {setLabels([first, fixed, last]);} catch (error) {console.log('ordered write', error instanceof TypeError);}
console.log('frozen order', first.label, fixed.label, last.label);
const accessor = new Labeled();
let labelGets = 0, labelSets = 0;
Object.defineProperty(accessor, 'label', {
    get() {labelGets++; return 'get';},
    set(value: string) {labelSets++; console.log('accessor received', value, first.label);}
});
setLabels([first, accessor]);
console.log('accessor counts', labelLengths([first, accessor], 0), labelGets, labelSets);
const inheritedLabel = new Labeled();
delete (inheritedLabel as any).label;
Object.setPrototypeOf(inheritedLabel, {
    set label(value: string) {console.log('inherited write', value);},
    get label() {return 'inherited';}
});
setLabels([first, inheritedLabel]);
console.log('inherited length', labelLengths([first, inheritedLabel], 0), Object.hasOwn(inheritedLabel, 'label'));
const different = new OtherLabel();
setLabels([first, different]);
console.log('mixed owners', labelLengths([first, different], 0));
const indexed = [first, last];
Object.defineProperty(indexed, '1', {get() {console.log('index getter'); return last;}});
console.log('index accessor', labelLengths(indexed, 0));
const missing = new Labeled();
(missing as any).label = null;
try {labelLengths([first, missing, last], 0);} catch (error) {console.log('null label', error instanceof TypeError);}

class ProjectionRow {
    amount = 1;
    text = 'abc';
    enabled = true;
}
class CompatibleRow {
    amount = 2;
    text = 'z';
    enabled = false;
}
function projectRows(items: ProjectionRow[], initial: number): number {
    const rows = items;
    let total = initial;
    for (let i = 0; i < rows.length; i++)
        total += rows[i].amount * 2 + (rows[i].enabled ? rows[i].text.length : -i);
    return total;
}
const projected = new ProjectionRow(), compatible = new CompatibleRow();
console.log('field projection', projectRows([projected, compatible, projected], 7),
    Object.is(projectRows([], -0), -0), Number.isNaN(projectRows([projected], NaN)));
let projectionReads = 0;
const observed = new ProjectionRow();
Object.defineProperty(observed, 'amount', {get() {
    projectionReads++;
    return projected.amount++;
}});
console.log('projection getter', projectRows([projected, observed, projected], 7), projectionReads);
const indexedRows = [projected, compatible];
Object.defineProperty(indexedRows, '1', {get() {projectionReads++; return compatible;}});
console.log('projected index getter', projectRows(indexedRows, 7), projectionReads);
const dynamicText = new ProjectionRow();
(dynamicText as any).text = {get length() {projectionReads++; return 9;}};
console.log('projected dynamic text', projectRows([projected, dynamicText], 7), projectionReads);
const absent = new ProjectionRow();
(absent as any).amount = undefined;
console.log('projected missing field', Number.isNaN(projectRows([projected, absent], 7)));
const hole = [projected, compatible];
delete hole[1];
try {projectRows(hole, 7);} catch (error) {console.log('projected hole', error instanceof TypeError);}

class MethodProjection {
    value = 3;
    alternate = 19;
    text = 'abc';
    read(): number {return this.value;}
    other(): number {return this.alternate;}
}
class CompatibleMethodProjection {
    value = 5;
    alternate = 29;
    text = 'def';
    read(): number {return this.value;}
    other(): number {return this.alternate;}
}
function sumMethods(input: MethodProjection[]): number {
    const rows = input;
    let sum = 1;
    for (let i = 0; i < rows.length; i++) sum += rows[i]!.read() + rows[i].value;
    return sum;
}
const methodRow = new MethodProjection(), otherMethodRow = new CompatibleMethodProjection();
const methodRows = [methodRow, methodRow];
const originalMethodRead = MethodProjection.prototype.read;
console.log('method projection', sumMethods(methodRows), sumMethods([methodRow, otherMethodRow]));
MethodProjection.prototype.read = CompatibleMethodProjection.prototype.read;
console.log('same field method', sumMethods(methodRows));
MethodProjection.prototype.read = MethodProjection.prototype.other;
console.log('changed method field', sumMethods(methodRows));
let methodGets = 0;
Object.defineProperty(MethodProjection.prototype, 'read', {configurable: true, get() {
    methodGets++;
    return originalMethodRead;
}});
console.log('prototype method getter', sumMethods(methodRows), methodGets);
Object.defineProperty(MethodProjection.prototype, 'read', {
    value: originalMethodRead, configurable: true, writable: true
});
const shadow = new MethodProjection();
shadow.read = function(): number {methodGets++; return this.value + 5;};
console.log('late method shadow', sumMethods([methodRow, shadow, methodRow]), methodGets);
const missingMethodValue = new MethodProjection();
(missingMethodValue as any).value = undefined;
console.log('missing method value', Number.isNaN(sumMethods([methodRow, missingMethodValue])));
function sumMethodsAndText(input: MethodProjection[]): number {
    const rows = input;
    let sum = 0;
    for (let i = 0; i < rows.length; i++) sum += rows[i].read() + rows[i].text.length;
    return sum;
}
const changedMethodText = new MethodProjection();
(changedMethodText as any).text = {get length() {methodGets++; return 10;}};
console.log('mixed method projection', sumMethodsAndText([methodRow, changedMethodText]), methodGets);

let mutableRows: ProjectionRow[] = [];
function sumMutableRows(): number {
    let sum = 2;
    for (let i = 0; i < mutableRows.length; i++)
        sum += mutableRows[i].amount + mutableRows[i].text.length;
    return sum;
}
console.log('mutable rows empty', sumMutableRows());
mutableRows = [new ProjectionRow(), new CompatibleRow()];
console.log('mutable rows reassigned', sumMutableRows());
const rebindsRows = new ProjectionRow();
let reboundReads = 0;
Object.defineProperty(rebindsRows, 'amount', {get() {
    reboundReads++;
    mutableRows = [new ProjectionRow(), new CompatibleRow()];
    return 20;
}});
mutableRows = [new ProjectionRow(), rebindsRows, new ProjectionRow()];
console.log('mutable rows getter', sumMutableRows(), reboundReads, mutableRows.length);
function sumLateRows(): number {
    let sum = 0;
    for (let i = 0; i < lateRows.length; i++) sum += lateRows[i].amount;
    return sum;
}
try {sumLateRows();} catch (error) {console.log('mutable rows tdz', error instanceof ReferenceError);}
let lateRows = [new ProjectionRow()];
console.log('mutable rows initialized', sumLateRows());
