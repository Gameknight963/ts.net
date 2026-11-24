export {};

class Item {
    value = 1;
    name = 'initial';
}
function names(values: Item[]): number {
    for (let i = 0; i < values.length; i++) values[i].name = 'changed';
    let sum = 0;
    for (let i = 0; i < values.length; i++) sum += values[i].name.length;
    return sum;
}
function make(id: number) {
    class Owned { value = 1; name = 'initial'; owner(): number { return id; } }
    return new Owned();
}
function ownedNames(values: ReturnType<typeof make>[]): number {
    for (let i = 0; i < values.length; i++) values[i].name = 'changed';
    let sum = 0;
    for (let i = 0; i < values.length; i++) sum += values[i].name.length;
    return sum;
}
for (const count of [0, 1, 2, 3, 33, 64, 65]) {
    const values: Item[] = [];
    for (let i = 0; i < count; i++) {
        const item = new Item();
        if ((i & 1) !== 0) item.value = undefined as any;
        if (i % 3 === 0) (item as any).extra = i;
        values.push(item);
    }
    console.log('layouts', count, names(values), names(values));
}
console.log('owners', names([make(1), make(2), make(3)]));
const owned = [make(1), make(2), make(3)];
console.log('factory layouts', ownedNames(owned), ownedNames(owned), owned[2].owner());

const privateItem = new Item();
(privateItem as any).extra = true;
console.log('private', names([privateItem]));
privateItem.name = undefined as any;
console.log('private undefined', names([privateItem]), privateItem.name);
delete (privateItem as {name?: string}).name;
console.log('private deleted', names([privateItem]), Object.hasOwn(privateItem, 'name'));

const values = [new Item(), new Item(), new Item()];
let calls = 0;
Object.defineProperty(values[1], 'name', {
    set(value: string) { calls++; values[2].name = undefined as any; },
    get() { return 'setter'; }, configurable: true
});
console.log('fallback', names(values), values[0].name, values[2].name, calls);
console.log('next invocation', names(values), calls);

// A prototype is a CLR class instance too, but its fields start absent.
console.log('prototype', names([Item.prototype]), Object.hasOwn(Item.prototype, 'name'));
