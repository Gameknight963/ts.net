function make(seed: number) {
    return class Item {
        value = seed;
        read(): number { return this.value; }
    };
}
const One = make(1), Two = make(2);
type Item = InstanceType<typeof One>;
function sum(values: Item[]): number {
    let total = 0;
    for (let i = 0; i < values.length; i++) total += values[i]!.read();
    return total;
}
function sumWithField(values: Item[]): number {
    let total = 0;
    for (let i = 0; i < values.length; i++) {
        const item = values[i]!;
        total += item.read() + item.value;
    }
    return total;
}
function items(): Item[] {return [new One(), new Two(), new One(), new Two()];}
console.log('ordinary', sum([]), sum(items()), sumWithField(items()));
const own = items(); own[1]!.read = function() {return this.value + 10;};
console.log('own method', sum(own), sumWithField(own));
const original = One.prototype.read;
One.prototype.read = function() {return this.value + 20;};
console.log('prototype method', sum(items()));
One.prototype.read = original;
// Different factory owners share method code, but each prototype is checked.
Two.prototype.read = function() {return this.value + 30;};
console.log('second owner', sum(items()));
Two.prototype.read = original;
console.log('equivalent method code', sum(items()));
let order = '';
const getter = items();
Object.defineProperty(getter[1], 'read', {get() {order += 'get;'; return function() {order += 'call;'; return 40;};}, configurable: true});
console.log('method getter', sum(getter), order);
const changed = items();
let reads = 0;
Object.defineProperty(changed[1], 'value', {get() {reads++; changed.length = 2; return 8;}, configurable: true});
console.log('value getter', sum(changed), reads, changed.length);
const alternate = items();
Object.setPrototypeOf(alternate[1]!, {read() {return 50;}});
console.log('alternate prototype', sum(alternate));
const frozen = items(); Object.freeze(frozen[1]);
console.log('frozen', sum(frozen));
const holes = items(); delete holes[1];
try {sum(holes);} catch {console.log('hole throws');}
class Other {value = 9; read(): number {return this.value + 1;}}
console.log('other class', sum([new One(), new Other(), new Two()]));
const special = items(); special[0]!.value = NaN; special[1]!.value = Infinity;
console.log('special', sum(special));
const missing = items(); missing[1]!.value = undefined!;
console.log('undefined', sum(missing));
const proxy = items(); let proxyReads = 0;
proxy[1] = new Proxy(proxy[1]!, {get(target, key, receiver) {proxyReads++; return Reflect.get(target, key, receiver);}});
console.log('proxy instance', sum(proxy), proxyReads);
const inherited = items(); delete inherited[1];
const arrayPrototype = Object.create(Array.prototype);
let inheritedReads = 0;
Object.defineProperty(arrayPrototype, '1', {get() {inheritedReads++; return new Two();}});
Object.setPrototypeOf(inherited, arrayPrototype);
console.log('inherited element', sum(inherited), inheritedReads);
const large: Item[] = [];
for (let i = 0; i < 1000; i++) large.push(i % 2 ? new One() : new Two());
console.log('large', sum(large), sumWithField(large));
const manyOwners: Item[] = [];
for (let i = 0; i < 16; i++) {const Many = make(i); manyOwners.push(new Many());}
console.log('many owners', sum(manyOwners), sumWithField(manyOwners));
