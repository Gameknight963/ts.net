export {};

class Item {
    name = 'initial';
    other = 'source';
    count = 0;
    enabled = false;
}

function names(items: Item[]): void {
    for (let i = 0; i < items.length; i++) items[i].name = 'changed';
}
function counts(items: Item[]): void {
    for (let i = 0; i < items.length; i++) items[i].count = i * 2;
}
function flags(items: Item[]): void {
    for (let i = 0; i < items.length; i++) {
        const item = items[i];
        item.enabled = true;
    }
}
function clearFlags(items: Item[]): void {
    for (let i = 0; i < items.length; i++) items[i].enabled = false;
}
function nonfinite(items: Item[]): void {
    for (let i = 0; i < items.length; i++) items[i].count = i / 0;
}
function negativeZero(items: Item[]): void {
    for (let i = 0; i < items.length; i++) items[i].count = i * -0;
}
function conditional(items: Item[]): void {
    for (let i = 0; i < items.length; i++) items[i].name = items[i].enabled ? items[i].other : 'disabled';
}
function copies(items: Item[]): void {
    for (let i = 0; i < items.length; i++) items[i].name = items[i].name;
}
function increment(items: Item[]): void {
    for (let i = 0; i < items.length; i++) items[i].count = items[i].count + 1;
}
export function transfer(items: Item[]): void {
    for (let i = 0; i < items.length; i++) items[i].name = items[i].other;
}
export function createItems(): Item[] { return [new Item(), new Item(), new Item()]; }
function shifted(items: Item[]): void {
    for (let i = 2; i < items.length; i++) items[i].name = 'shifted';
}
const ordinary = [new Item(), new Item(), new Item()];
names(ordinary); counts(ordinary); flags(ordinary); copies(ordinary);
console.log(ordinary.map(item => [item.name, item.count, item.enabled].join(':')).join(','));
const repeated = new Item();
increment([repeated, repeated, repeated]);
console.log('repeated', repeated.count);
shifted([]); shifted([null as any]);
const shiftedItems = [null as any, null as any, new Item()];
shifted(shiftedItems);
console.log('shifted', shiftedItems[2].name);
const transferred = createItems();
transferred[0].other = 'copied';
transfer(transferred);
console.log('transfer', transferred[0].name, transferred[1].name);
transferred[1].other = null as any;
transferred[2].other = undefined as any;
transfer(transferred);
console.log('nullable RHS', transferred[1].name === null, transferred[2].name === undefined);
const special = [new Item(), new Item(), new Item()];
nonfinite(special);
console.log('nonfinite', Number.isNaN(special[0].count), special[1].count === Infinity);
negativeZero(special);
console.log('negative zero', Object.is(special[0].count, -0), Object.is(special[1].count, -0));
flags(special); clearFlags(special); conditional(special);
console.log('false', special[0].enabled === false, special[0].name, Object.hasOwn(special[0], 'enabled'));
special[1].enabled = true;
special[1].other = null as any;
conditional(special);
console.log('conditional null', special[1].name === null);

function differentMasks(items: Item[]): void {
    for (let i = 0; i < items.length; i++) items[i].name = 'first mask';
    for (let i = 0; i < items.length; i++) items[i].count = i;
}
const differentStates = [new Item(), new Item()];
differentStates[0].count = undefined as any;
differentStates[1].count = undefined as any;
differentMasks(differentStates);
console.log('separate masks', differentStates[0].count, differentStates[1].count);

// Write plans cannot be consumed as read-only column storage plans.
function localWrites(): number {
    const items: Item[] = [];
    for (let i = 0; i < 4; i++) items.push(new Item());
    for (let i = 0; i < items.length; i++) items[i].name = 'local';
    let sum = 0;
    for (let i = 0; i < items.length; i++) sum += items[i].name.length;
    return sum;
}
console.log('local writes', localWrites());

// A failed guard must resume at that item. Its setter can replace the source
// array's backing storage and extend the loop's current length.
const log: string[] = [];
let replacement: Item[] = [];
function replace(items: Item[]): void {
    for (let i = 0; i < items.length; i++) items[i].name = 'changed';
}
const withSetter = [new Item(), new Item(), new Item()];
Object.defineProperty(withSetter[1], 'name', {
    set(value: string) {
        log.push(withSetter[0].name + ':' + value);
        withSetter.push(new Item());
        withSetter[2] = new Item();
    },
    configurable: true
});
replace(withSetter);
console.log(log.join(','), withSetter.length, withSetter[2].name, withSetter[3].name);

// Replacing the source variable in an accessor also changes the next bound.
replacement = [new Item(), new Item(), new Item()];
Object.defineProperty(replacement[1], 'name', {
    set(value: string) { log.push(value); replacement = [new Item()]; }
});
for (let i = 0; i < replacement.length; i++) replacement[i].name = 'changed';
console.log(replacement.length, replacement[0].name, log.length);

const undefinedField = new Item();
undefinedField.name = undefined as any;
const deleted = new Item();
delete (deleted as {name?: string}).name;
names([new Item(), undefinedField, deleted]);
console.log(undefinedField.name, deleted.name, Object.hasOwn(deleted, 'name'));

const inherited = new Item();
delete (inherited as {name?: string}).name;
Object.defineProperty(Item.prototype, 'name', {
    set(value: string) { log.push('inherited:' + value); }, configurable: true
});
names([new Item(), inherited]);
console.log(log[log.length - 1], Object.hasOwn(inherited, 'name'));
delete (Item.prototype as {name?: string}).name;

const target = new Item();
const proxy = new Proxy(target, {
    set(object, key, value, receiver) {
        log.push(String(key));
        return Reflect.set(object, key, value, receiver);
    }
});
class Derived extends Item { extra = 1; }
const derived = new Derived();
const structural = {name: 'structural', other: 'source', count: 0, enabled: false};
names([new Item(), proxy, derived, structural]);
console.log(target.name, derived.name, structural.name, log[log.length - 1]);

const frozen = Object.freeze(new Item());
const beforeFrozen = new Item();
try { names([beforeFrozen, frozen, new Item()]); }
catch { console.log('frozen', beforeFrozen.name, frozen.name); }

const hole: Item[] = [new Item(), new Item(), new Item()];
delete hole[1];
try { names(hole); } catch { console.log('hole', hole[0].name, hole[2].name); }

const indexed = [new Item(), new Item()];
Object.defineProperty(indexed, '0', {get() { log.push('index'); return target; }});
names(indexed);
console.log(target.name, indexed[1].name, log[log.length - 1]);

// Reads on the right can themselves require the ordinary accessor path.
const sourceGetter = [new Item(), new Item(), new Item()];
Object.defineProperty(sourceGetter[1], 'name', {
    get() { log.push('read'); return 'getter'; },
    set(value: string) { log.push(value); }
});
copies(sourceGetter);
console.log(log.slice(-2).join(','));

// Both halves of the state mask must participate in a write guard.
class Wide {
    a0 = 0; a1 = 0; a2 = 0; a3 = 0; a4 = 0; a5 = 0; a6 = 0; a7 = 0;
    a8 = 0; a9 = 0; a10 = 0; a11 = 0; a12 = 0; a13 = 0; a14 = 0; a15 = 0;
    a16 = 0; a17 = 0; a18 = 0; a19 = 0; a20 = 0; a21 = 0; a22 = 0; a23 = 0;
    a24 = 0; a25 = 0; a26 = 0; a27 = 0; a28 = 0; a29 = 0; a30 = 0; text = '';
}
function wide(items: Wide[]): void {
    for (let i = 0; i < items.length; i++) items[i].text = 'wide';
}
const wideItems = [new Wide(), new Wide(), new Wide()];
Object.defineProperty(wideItems[1], 'text', {
    set(value: string) { log.push(value); wideItems.length = 2; }
});
wide(wideItems);
console.log('wide', wideItems[0].text, wideItems.length, log[log.length - 1]);

function effectful(items: Item[]): void {
    function value(): string { log.push('rhs'); return 'result'; }
    for (let i = 0; i < items.length; i++) items[i].name = value();
}
effectful([new Item(), new Item()]);
console.log(log.slice(-2).join(','));
