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

const numbers = new WeakMap<object, number | undefined>();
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

function store(key: object, value: number): void {
    numbers.set(key, value);
}

function load(key: Key): number | undefined {
    return numbers.get(key);
}

store(first, 30);
store(second, 40);
console.log(load(first), load(second), load(new Key(7)));

const receiverValues = new WeakMap<object, number>();
function saveReceiver(key: object, value: number): void { receiverValues.set(key, value); }
function readReceiver(key: object): number | undefined { return receiverValues.get(key); }

class Receiver {
    id = 9;
    save(value: number): void { saveReceiver(this, value); }
    read(): number | undefined { return readReceiver(this); }
}
const receiver = new Receiver();
const otherReceiver = new Receiver();
receiver.save(50);
otherReceiver.save(60);
console.log(receiver.read(), otherReceiver.read());

const payloadValues = new WeakMap<object, number>();
function savePayload(key: object, value: number): void { payloadValues.set(key, value); }
function readPayload(key: object): number | undefined { return payloadValues.get(key); }

class Holder {
    payload = { name: "same" };
    save(value: number): void { savePayload(this.payload, value); }
    read(): number | undefined { return readPayload(this.payload); }
}
const holder = new Holder();
const otherHolder = new Holder();
holder.save(70);
otherHolder.save(80);
console.log(holder.read(), otherHolder.read(), holder.payload.name);
