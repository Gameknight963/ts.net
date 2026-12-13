export {};

class Key {
    readonly id: number;
    constructor(id: number) { this.id = id; }
}

const first = new Key(7);
const second = new Key(7);

function lookupFirst(): number | undefined {
    return numbers.get(first);
}

try { console.log(lookupFirst()); }
catch { console.log("weak map uninitialized"); }

const numbers = new WeakMap<Key, number | undefined>();
console.log(numbers.get(first), numbers.has(first));
numbers.set(first, 10).set(second, 20);
console.log(lookupFirst(), numbers.get(second), first.id, second.id);
numbers.set(first, undefined);
console.log(numbers.get(first), numbers.has(first), numbers.delete(first), numbers.delete(first));
console.log(numbers.has(first), numbers.get(second));

function localWeakMaps(): void {
    const strings = new WeakMap<Key, string>();
    const flags = new WeakMap<Key, boolean>();
    strings.set(first, "");
    strings.set(second, "second");
    flags.set(first, false);
    console.log(strings.get(first) === "", strings.get(second), flags.get(first), flags.get(second));
}

localWeakMaps();
