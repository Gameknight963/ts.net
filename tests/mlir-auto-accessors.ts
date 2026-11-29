export {};
class Counter {
    accessor value = 1;
    accessor missing: number | undefined;
    accessor callback = () => 3;
    static accessor value = 7;
    accessor #private = 2;
    read(): number { return this.#private; }
    write(value: number): void { this.#private = value; }
}
const first = new Counter(), second = new Counter();
first.value = 4; first.write(5);
console.log(first.value, second.value, first.read(), second.read(), typeof first.missing);
console.log(Object.hasOwn(first, "value"), Object.keys(first).join(","));
const descriptor = Object.getOwnPropertyDescriptor(Counter.prototype, "value")!;
console.log(descriptor.enumerable, descriptor.configurable, descriptor.get!.name, descriptor.set!.name);
console.log(first.callback(), first.callback.name, first.callback !== second.callback);
class Derived extends Counter { }
console.log(Derived.value, new Derived().value);
Derived.value = 9;
const staticDescriptor = Object.getOwnPropertyDescriptor(Counter, "value")!;
console.log(Counter.value, staticDescriptor.get!.call({}));
staticDescriptor.set!.call({}, 11);
console.log(Counter.value, Derived.value);
const name = "computed";
class Computed { accessor [name] = 13; }
console.log(new Computed().computed);
const existing = [() => 17][0];
class Names {
    accessor named = function retained() { return 1; };
    accessor existing = existing;
    accessor #anonymous = () => 2;
    accessor #named = function retainedPrivate() { return 3; };
    accessor #existing = existing;
    names(): string[] { return [this.#anonymous.name, this.#named.name, this.#existing.name]; }
}
const names = new Names();
console.log(names.named.name, names.existing.name, names.names().join(","));
