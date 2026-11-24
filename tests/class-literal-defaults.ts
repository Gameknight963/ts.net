export {};
class Item {
    value = 0;
    tag = 'item';
    enabled = true;
    constructor(value: number) {this.value = value;}
}
export function create(value: number): Item {return new Item(value);}
class Reference {
    value = 0;
    tag = 'item';
    other = 'start';
    constructor(other: string) {this.other = other;}
}
export function createReference(other: string): Reference {return new Reference(other);}
export function sumTags(items: Item[]): number {
    let total = 0;
    for (let i = 0; i < items.length; i++) total += items[i].value + items[i].tag.length + (items[i].enabled ? 1 : 0);
    return total;
}
function put(target: object, key: string, value: unknown): void {Reflect.set(target, key, value);}
const first = create(1), second = create(2);
console.log('defaults', first.tag, second.tag, sumTags([first, second]));
put(first, 'tag', ['it', 'em'].join(''));
console.log('same text', first.tag, sumTags([first, second]));
put(first, 'tag', 'changed');
console.log('different', first.tag, second.tag, sumTags([first, second]));
put(second, 'tag', undefined);
console.log('undefined', (second as any).tag === undefined, Object.hasOwn(second, 'tag'));
put(second, 'tag', 'item');
console.log('restored', second.tag);
const flags = create(0);
put(flags, 'enabled', undefined);
console.log('boolean undefined', (flags as any).enabled === undefined, Object.hasOwn(flags, 'enabled'));
put(flags, 'enabled', true);
console.log('boolean restored', flags.enabled);
put(flags, 'enabled', false);
console.log('boolean opposite', flags.enabled, sumTags([flags]));
const boxedBoolean = new Boolean(true);
put(flags, 'enabled', boxedBoolean);
console.log('boxed boolean', (flags as any).enabled === boxedBoolean);
put(second, 'tag', null);
console.log('null', (second as any).tag === null);
const boxed = new String('item');
put(second, 'tag', boxed);
console.log('boxed', (second as any).tag === boxed);
Reflect.deleteProperty(first, 'tag');
put(first, 'tag', 'again');
console.log('order', Object.keys(first).join(','), first.tag);
console.log('json', JSON.stringify(create(3)));

const descriptor = create(4);
Object.defineProperty(descriptor, 'tag', {value: 'defined', writable: false, configurable: true});
console.log('descriptor', descriptor.tag, Reflect.set(descriptor, 'tag', 'rejected'));
let reads = 0;
Object.defineProperty(descriptor, 'tag', {get() {reads++; return 'getter';}, configurable: true});
console.log('getter', descriptor.tag, reads);
const frozen = Object.freeze(create(5));
console.log('frozen', frozen.tag, Reflect.set(frozen, 'tag', 'rejected'));
console.log('frozen boolean', Reflect.set(frozen, 'enabled', false), frozen.enabled);
const sealed = Object.seal(create(6));
console.log('sealed', Reflect.deleteProperty(sealed, 'tag'), Reflect.set(sealed, 'tag', 'sealed'), sealed.tag);
const forwarded = new Proxy(create(7), {});
console.log('proxy', forwarded.tag, Reflect.set(forwarded, 'tag', 'forwarded'), forwarded.tag);

class Child extends Item {other = 4;}
const child = new Child(8);
console.log('subclass', child.tag, child.value, child.other, sumTags([child]));
put(child, 'tag', 'child');
console.log('subclass write', child.tag);
function makeOwner() {return class Owned {value = 1; tag = 'owner';};}
const One = makeOwner(), Two = makeOwner();
const one = new One(), two = new Two();
put(one, 'tag', 'one');
console.log('owners', one.tag, two.tag);
Object.defineProperty(One.prototype, 'tag', {set(_value: string) {throw new Error('inherited setter');}, configurable: true});
console.log('own initializer', new One().tag);
Reflect.deleteProperty(One.prototype, 'tag');
Object.defineProperty(Item.prototype, 'enabled', {set(_value: boolean) {throw new Error('inherited boolean setter');}, configurable: true});
console.log('own boolean initializer', create(9).enabled);
Reflect.deleteProperty(Item.prototype, 'enabled');

class Empty {value = 1; text = '';}
class Escaped {value = 2; text = 'a\n"é😀';}
console.log('literals', new Empty().text.length, JSON.stringify(new Escaped().text));
function early(): Later {return new Later();}
try {early();} catch {console.log('class tdz');}
class Later {value = 1; tag = 'later';}
console.log('later', early().tag);
console.log('mixed storage', createReference('changed').tag, createReference('changed').other);
let loopTotal = 0;
for (const value of [1, 2]) loopTotal += value;
for (const key in {x: 1, yy: 2}) loopTotal += key.length;
console.log('local loop bindings', loopTotal, create(9).tag);
class Disabled {value = 1; active = false; tail = 2;}
export function createDisabled(): Disabled {return new Disabled();}
const copiedFalse = createDisabled();
put(copiedFalse, 'extra', 'value');
console.log('false copied', copiedFalse.active);
const disabled = createDisabled();
console.log('false default', disabled.active);
put(disabled, 'active', undefined);
console.log('false undefined', (disabled as any).active === undefined);
put(disabled, 'active', false);
console.log('false restored', disabled.active);
put(disabled, 'active', true);
console.log('false opposite', disabled.active);
put(disabled, 'active', null);
console.log('boolean null', (disabled as any).active === null);
Reflect.deleteProperty(disabled, 'active');
put(disabled, 'active', false);
console.log('false reinsert', disabled.active, Object.keys(disabled).join(','));
