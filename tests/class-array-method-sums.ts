export {};
function make(seed: number) {
    return class Item {
        value = seed;
        extra = 2;
        enabled = true;
        name = 'item';
        read(): number {return this.value;}
    };
}
const One = make(1), Two = make(2);
type Item = InstanceType<typeof One>;
function items(count: number): Item[] {
    const values: Item[] = [];
    for (let i = 0; i < count; i++) values.push(new One());
    return values;
}
export function sum(values: Item[]): number {
    let total = 0;
    for (let i = 0; i < values.length; i++) total += values[i].read();
    return total;
}
export function offset(values: Item[]): number {
    let total = 0;
    for (let i = 3; i < values.length; i++) total += values[i].read() + i;
    return total;
}
export function weighted(values: Item[]): number {
    let total = 0;
    for (let i = 0; i < values.length; i++) {
        const item = values[i];
        total += item.read() * 2 + (item.enabled ? i : item.extra);
    }
    return total;
}
export function fieldsOnly(values: Item[]): number {
    let total = 0;
    for (let i = 0; i < values.length; i++) total += values[i].value;
    return total;
}
export function strings(values: Item[]): number {
    let total = 0;
    for (let i = 0; i < values.length; i++) total += values[i].read() + values[i].name.length;
    return total;
}
export function literalString(values: Item[]): number {
    let total = 0;
    for (let i = 0; i < values.length; i++) total += values[i].read() + 'x'.length;
    return total;
}
export function parameter(values: Item[], total: number): number {
    for (let i = 0; i < values.length; i++) total += values[i].read();
    return total;
}
export function captured(values: Item[]): number {
    let total = 0;
    const peek = () => total;
    for (let i = 0; i < values.length; i++) total += values[i].read();
    return peek();
}
for (const count of [0, 1, 31, 32, 33, 63, 64, 65, 66, 67, 68]) {
    const values = items(count);
    console.log('count', count, sum(values), offset(values), weighted(values), parameter(values, 7));
}
const spare = items(70); spare.length = 64; spare[10].enabled = false;
console.log('spare', sum(spare), offset(spare), weighted(spare), fieldsOnly(spare), captured(spare));
console.log('strings', strings(spare), literalString(spare));
const mixed: Item[] = [];
for (let i = 0; i < 64; i++) mixed.push(i % 2 ? new One() : new Two());
console.log('two owners', sum(mixed), weighted(mixed));
const many: Item[] = [];
const owners = Array.from({length: 16}, (_, i) => make(i));
for (let i = 0; i < 64; i++) many.push(new owners[i % owners.length]());
console.log('many owners', sum(many), weighted(many));
const original = One.prototype.read;
One.prototype.read = function() {return this.value + 10;};
console.log('prototype changed', sum(spare));
One.prototype.read = original;
console.log('prototype restored', sum(spare));
const getters = items(64); let getterReads = 0;
Object.defineProperty(getters[34], 'value', {get() {
    getterReads++; getters[0].value = 100; getters.length = 35; return 8;
}, configurable: true});
console.log('late getter', sum(getters), getterReads, getters.length, getters[0].value);
export function caught(values: Item[]): number {
    let total = 0;
    try {for (let i = 0; i < values.length; i++) total += values[i].read();}
    catch {return total;}
    return -1;
}
const throwing = items(64);
Object.defineProperty(throwing[34], 'value', {get() {throw new Error('stop');}, configurable: true});
console.log('caught prefix', caught(throwing));
const missing = items(64); missing[34].value = undefined!;
console.log('undefined', sum(missing));
const special = items(64); special[17].value = NaN; special[33].value = Infinity;
console.log('nonfinite', sum(special));
const holes = items(64); delete holes[34];
const prototype = Object.create(Array.prototype); let inheritedReads = 0;
Object.defineProperty(prototype, '34', {get() {inheritedReads++; return new Two();}});
Object.setPrototypeOf(holes, prototype);
console.log('inherited', sum(holes), inheritedReads);
const proxyItems = items(64); let instanceGets = 0;
proxyItems[34] = new Proxy(proxyItems[34], {get(target, key, receiver) {instanceGets++; return Reflect.get(target, key, receiver);}});
console.log('instance proxy', sum(proxyItems), instanceGets);
let arrayGets = 0;
const proxyArray = new Proxy(items(64), {get(target, key, receiver) {arrayGets++; return Reflect.get(target, key, receiver);}});
console.log('array proxy', sum(proxyArray), arrayGets);
let selected = items(64);
export function selectedSum(): number {
    let total = 0;
    for (let i = 0; i < selected.length; i++) total += selected[i].read();
    return total;
}
Object.defineProperty(selected[34], 'read', {get() {selected = [new Two()]; return () => 7;}, configurable: true});
console.log('source replaced', selectedSum(), selected.length);
export function zeroOnThrow(values: Item[]): boolean {
    let total = -0;
    try {for (let i = 0; i < values.length; i++) total += values[i].read();}
    catch {return Object.is(total, -0);}
    return false;
}
const firstFailure = items(64);
Object.defineProperty(firstFailure[0], 'value', {get() {throw new Error('first');}, configurable: true});
console.log('first failure negative zero', zeroOnThrow(firstFailure));

const guardedRows = items(64);
function guardedSum(): number {
    let total = -0;
    for (let i = 0; i < guardedRows.length; i++) total += guardedRows[i].read();
    return total;
}
console.log('guarded sum', guardedSum());
guardedRows[63] = new Two();
console.log('guarded late second owner', guardedSum());
for (let i = 0; i < guardedRows.length; i++) guardedRows[i] = i % 2 ? new One() : new Two();
console.log('guarded alternating owners', guardedSum());
One.prototype.read = function() {return this.value + 10;};
console.log('guarded changed method', guardedSum());
One.prototype.read = original;
let guardedGetterCalls = 0;
Object.defineProperty(guardedRows[31], 'value', {get() {
    guardedGetterCalls++;
    guardedRows[0].value = 100;
    guardedRows.length = 32;
    return 9;
}});
console.log('guarded materialized row', guardedSum(), guardedGetterCalls, guardedRows.length, guardedRows[0].value);
guardedRows.length = 0;
console.log('guarded empty negative zero', Object.is(guardedSum(), -0));
