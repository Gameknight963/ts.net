export {};
function make(seed: number) {
    return class Item {
        value = seed;
        name = 'text';
        choose = false;
        read(): number {return this.value;}
    };
}
const One = make(1), Two = make(2);
type Item = InstanceType<typeof One>;
function sum(values: Item[]): number {
    let total = 0;
    for (let i = 0; i < values.length; i++) total += values[i].read();
    return total;
}
const original = One.prototype.read;
const stable = [new One(), new Two(), new One()];
console.log('first loop', sum(stable));
One.prototype.read = function() {return this.value + 10;};
console.log('next loop', sum(stable));
One.prototype.read = original;
console.log('restored loop', sum(stable));

const alternating: Item[] = [];
for (let i = 0; i < 100; i++) alternating.push(i % 2 ? new One() : new Two());
console.log('two layouts', sum(alternating));
const owners: Item[] = [];
for (let i = 0; i < 16; i++) {const Owner = make(i + 1); owners.push(new Owner());}
console.log('many layouts', sum(owners));

const lateGetter = [new One(), new One(), new One()];
let fieldReads = 0;
Object.defineProperty(lateGetter[1], 'value', {get() {
    fieldReads++;
    lateGetter[0].value = 100;
    lateGetter.length = 2;
    return 8;
}, configurable: true});
console.log('field fallback prefix', sum(lateGetter), fieldReads, lateGetter[0].value);

const lateMethod: Item[] = [];
for (let i = 0; i < 12; i++) {const Owner = make(1); lateMethod.push(new Owner());}
let methodReads = 0, methodCalls = 0;
Object.defineProperty(lateMethod[10], 'read', {get() {
    methodReads++;
    lateMethod[0].value = 100;
    lateMethod.length = 11;
    return function() {methodCalls++; return 7;};
}, configurable: true});
console.log('method fallback prefix', sum(lateMethod), methodReads, methodCalls, lateMethod[0].value);

let selected: Item[] = [new One(), new One(), new One()];
function selectedSum(): number {
    let total = 0;
    for (let i = 0; i < selected.length; i++) total += selected[i].read();
    return total;
}
Object.defineProperty(selected[1], 'read', {get() {
    selected = [new Two()];
    return function() {return 9;};
}, configurable: true});
console.log('source replacement', selectedSum(), selected.length);

const missing = [new One(), new One(), new One()];
missing[1].value = undefined!;
console.log('undefined field', sum(missing));
delete (missing[1] as any).value;
console.log('deleted field', sum(missing));
const privateState = [new One(), new One()];
(privateState[1] as any).extra = 3;
console.log('private state', sum(privateState));
const accessorPrototype = make(4);
let prototypeReads = 0;
Object.defineProperty(accessorPrototype.prototype, 'read', {get() {
    prototypeReads++;
    return function(this: Item) {return this.value + 1;};
}, configurable: true});
console.log('prototype accessor', sum([new accessorPrototype(), new accessorPrototype()]), prototypeReads);

function prefixOnThrow(values: Item[]): number {
    let total = 0;
    try {
        for (let i = 0; i < values.length; i++) total += values[i].read();
    } catch {return total;}
    return -1;
}
const throwing = [new One(), new Two(), new One()];
Object.defineProperty(throwing[2], 'value', {get() {throw new Error('stop');}, configurable: true});
console.log('throw preserves prefix', prefixOnThrow(throwing));

function repeatedEntries(values: Item[]): string {
    let output = '';
    for (let pass = 0; pass < 3; pass++) {
        let total = 0;
        for (let i = 0; i < values.length; i++) total += values[i].read();
        output += total + ',';
        One.prototype.read = pass === 0 ? function(this: Item) {return this.value + 10;} : original;
    }
    One.prototype.read = original;
    return output;
}
console.log('repeated dynamic entries', repeatedEntries([new One(), new Two()]));

function lengthAfter(values: Item[]): string {
    let total = 0;
    try {
        for (let i = 0; i < values.length; i++) total += values[i].read() + values[i].name.length;
    } catch {return 'caught:' + total;}
    return 'complete:' + total;
}
function lengthBefore(values: Item[]): string {
    let total = 0;
    try {
        for (let i = 0; i < values.length; i++) total += values[i].name.length + values[i].read();
    } catch {return 'caught:' + total;}
    return 'complete:' + total;
}
function selectedLength(values: Item[]): string {
    let total = 0;
    try {
        for (let i = 0; i < values.length; i++)
            total += values[i].read() + (values[i].choose ? values[i].name : 'ok').length;
    } catch {return 'caught:' + total;}
    return 'complete:' + total;
}
const nullLength = [new One(), new One()];
nullLength[1].name = null!;
console.log('null length prefix', lengthAfter(nullLength), lengthBefore(nullLength));
console.log('untaken null', selectedLength(nullLength));
nullLength[1].choose = true;
console.log('selected null', selectedLength(nullLength));
let throwingMethodCalls = 0;
One.prototype.read = function() {throwingMethodCalls++; throw new Error('method');};
const nullAndOverride = new One(); nullAndOverride.name = null!;
console.log('method before null', lengthAfter([nullAndOverride]), throwingMethodCalls);
throwingMethodCalls = 0;
console.log('null before method', lengthBefore([nullAndOverride]), throwingMethodCalls);
One.prototype.read = original;
