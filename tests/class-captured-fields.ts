function make(seed: number, label: string, enabled: boolean) {
    let value = seed;
    let text = label;
    let flag = enabled;
    class Item {
        value = value;
        text = text;
        flag = flag;
        empty: number = undefined!;
        read(): number { return this.value; }
    }
    return {Item, update(next: number, name: string, state: boolean) { value = next; text = name; flag = state; }};
}
const first = make(1, 'first', true), second = make(2, 'second', false);
const a = new first.Item();
first.update(-0, 'changed', false);
const b = new first.Item(), c = new second.Item();
console.log('values', a.value, a.text, a.flag, b.value, Object.is(b.value, -0), b.text, b.flag, c.read(), c.text, c.flag);
console.log('owners', a instanceof first.Item, a instanceof second.Item, c instanceof second.Item, Object.getPrototypeOf(a) === first.Item.prototype);
console.log('fields', Object.keys(a).join(','), Object.hasOwn(a, 'empty'), a.empty === undefined);
const descriptor = Object.getOwnPropertyDescriptor(a, 'value')!;
console.log('descriptor', descriptor.writable, descriptor.enumerable, descriptor.configurable);
delete (a as any).value;
console.log('independent', a.value, b.read());
Object.defineProperty(first.Item.prototype, 'value', {set() {throw new Error('inherited setter');}, configurable: true});
const own = new first.Item();
console.log('own definition', own.value, Object.hasOwn(own, 'value'));
first.update(undefined!, undefined!, undefined!);
const missing = new first.Item();
console.log('missing', missing.value === undefined, missing.text === undefined, missing.flag === undefined, Object.keys(missing).join(','));
first.update(NaN, 'nan', true);
console.log('NaN', Number.isNaN(new first.Item().value));

let globalValue = 3;
class Global { value = globalValue; label = 'literal'; active = true; }
console.log('global', new Global().value);
globalValue = 7;
console.log('global changed', new Global().value);

function tdz() {
    class Early { value = later; }
    try { new Early(); } catch (error) { console.log('TDZ', error instanceof ReferenceError); }
    const later = 9;
    console.log('after TDZ', new Early().value);
}
tdz();
let calls = 0;
class Effects { first = ++calls; second = this.first + 1; }
const effects = new Effects();
console.log('effects', effects.first, effects.second, calls);
class Explicit { value = globalValue; constructor() {this.value++;} }
console.log('constructor', new Explicit().value);
class Base { base = globalValue; }
class Derived extends Base { derived = globalValue + 1; }
const derived = new Derived();
console.log('derived', derived.base, derived.derived, derived instanceof Derived, derived instanceof Base);
function Other() {}
Other.prototype = {other: true};
const alternate = Reflect.construct(Global, [], Other);
console.log('new target', alternate.value, alternate.other, Object.getPrototypeOf(alternate) === Other.prototype);

function makeWide(value: number) {
    return class Wide {
        a0=value; a1=value; a2=value; a3=value; a4=value; a5=value; a6=value; a7=value;
        a8=value; a9=value; a10=value; a11=value; a12=value; a13=value; a14=value; a15=value;
        a16=value; a17=value; a18=value; a19=value; a20=value; a21=value; a22=value; a23=value;
        a24=value; a25=value; a26=value; a27=value; a28=value; a29=value; a30=value; a31=value;
    };
}
const Wide = makeWide(42), wide = new Wide();
console.log('wide', wide.a0, wide.a16, wide.a31, Object.keys(wide).length);
const EmptyWide = makeWide(undefined!), emptyWide = new EmptyWide();
console.log('wide missing', emptyWide.a0 === undefined, emptyWide.a16 === undefined, emptyWide.a31 === undefined, Object.keys(emptyWide).length);

function collect(Factory: any, count: number): any[] {
    const items: any[] = [];
    for (let i = 0; i < count; i++) items.push(new Factory());
    return items;
}
console.log('collect', collect(Global, 8).map(item => item.value).join(','));
console.log('collect wide', collect(Wide, 3).map(item => item.a31).join(','));
let effectCount = 0;
class Effectful { value = ++effectCount; }
console.log('effectful collect', collect(Effectful, 4).map(item => item.value).join(','), effectCount);
let proxyCount = 0;
const proxy = new Proxy(Global, {construct() {return {value: ++proxyCount};}});
console.log('proxy collect', collect(proxy, 4).map(item => item.value).join(','), proxyCount);

const pushDescriptor = Object.getOwnPropertyDescriptor(Array.prototype, 'push')!;
const originalPush = Array.prototype.push;
let order = '';
try {
    Object.defineProperty(Array.prototype, 'push', {get() {
        order += 'get;';
        return function(this: any[], value: any) {order += 'push;'; return originalPush.call(this, value);};
    }, configurable: true});
    collect(Global, 3);
} finally { Object.defineProperty(Array.prototype, 'push', pushDescriptor); }
console.log('push getter', order);
let replacementCalls = 0;
function replacePush(): number {
    Array.prototype.push = function(this: any[], ...values: any[]): number {replacementCalls++; return originalPush.apply(this, values);};
    return replacementCalls;
}
class ChangesPush { value = replacePush(); }
let changedValues: any[];
try { changedValues = collect(ChangesPush, 3); }
finally { Object.defineProperty(Array.prototype, 'push', pushDescriptor); }
console.log('constructor changes push', replacementCalls, changedValues!.length);

function emptyBeforeBinding(): number {
    const items: any[] = [];
    for (let i = 0; i < 0; i++) items.push(new Later());
    return items.length;
}
console.log('empty before binding', emptyBeforeBinding());
const Later = Global;
function beforeCapturedBinding() {
    class Early {value = later;}
    try { collect(Early, 2); } catch (error) {console.log('collect TDZ', error instanceof ReferenceError);}
    const later = 12;
    console.log('collect after TDZ', collect(Early, 2).map(item => item.value).join(','));
}
beforeCapturedBinding();
function pushBeforeBinding() {
    function run() {
        const items: any[] = [];
        for (let i = 0; i < 2; i++) items.push(new NotReady());
    }
    let observed = '';
    try {
        Object.defineProperty(Array.prototype, 'push', {get() {observed += 'get;'; return originalPush;}, configurable: true});
        run();
    } catch (error) { observed += error instanceof ReferenceError ? 'TDZ' : 'wrong error'; }
    finally { Object.defineProperty(Array.prototype, 'push', pushDescriptor); }
    const NotReady = Global;
    console.log('push before binding', observed);
}
pushBeforeBinding();
