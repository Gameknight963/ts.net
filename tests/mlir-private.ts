export {};
class Counter {
    #value = 1;
    #add(value: number): number { return this.#value += value; }
    get #twice(): number { return this.#value * 2; }
    set #twice(value: number) { this.#value = value / 2; }
    increment(value: number): number { return this.#add(value); }
    read(): number { return this.#twice; }
    write(value: number): void { this.#twice = value; }
    name(): string { return this.#add.name; }
    updates(): number[] { return [this.#value++, ++this.#value, this.#value--, --this.#value, this.#value]; }
    has(value: object): boolean { return #value in value; }
    static #staticValue = 3;
    static read(): number { return this.#staticValue; }
}
const first = new Counter(), second = new Counter();
console.log(first.increment(2), first.read(), second.read(), first.name());
first.write(10); console.log(first.read(), first.has(first), first.has(second), first.has({}), Counter.read());
console.log(first.updates().join(","), first.read());
class Pair {
    #backing = 1;
    set #value(value: number) { this.#backing = value; }
    get #value(): number { return this.#backing; }
    read(): number { return this.#value; }
    write(value: number): void { this.#value = value; }
}
const pair = new Pair(); pair.write(4); console.log(pair.read());
function factory(seed: number) {
    return class {
        #value = seed;
        read(): number { return this.#value; }
        has(value: object): boolean { return #value in value; }
    };
}
const A = factory(5), B = factory(7), a = new A(), b = new B();
console.log(a.read(), b.read(), a.has(a), a.has(b), b.has(a));
class Early {
    methodPresent = #method in this;
    fieldPresent = #late in this;
    #late = 2;
    #method(): number { return this.#late; }
    read(): number { return this.#method(); }
}
const early = new Early(); console.log(early.methodPresent, early.fieldPresent, early.read());
class Key {
    // @ts-expect-error Runtime-computed key is observed through an any view below.
    [(() => String(#later in {}))()] = 9;
    #later = 1;
    read(): number { return this.#later; }
}
const key: any = new Key(); console.log(key.false, key.read());
const events: string[] = [];
class Dynamic {
    #value: any = "4";
    get #counter(): any { events.push("get"); return this.#value; }
    set #counter(value: any) { events.push("set" + value); this.#value = value; }
    updates(): number[] { return [this.#counter++, ++this.#counter, this.#counter--, --this.#counter]; }
}
console.log(new Dynamic().updates().join(","), events.join("|"));
const existing = [() => 17][0];
class Names {
    #anonymous = () => 1;
    #named = function retained() { return 2; };
    #existing = existing;
    names(): string[] { return [this.#anonymous.name, this.#named.name, this.#existing.name]; }
}
console.log(new Names().names().join(","));

function methodFactory(seed: number) {
    return class {
        #value = seed + 1;
        #read(): number { return seed + this.#value; }
        read(): number { return this.#read(); }
    };
}
const FirstFactory = methodFactory(9), SecondFactory = methodFactory(20);
class Inherited extends FirstFactory {}
console.log(new FirstFactory().read(), new SecondFactory().read(), new Inherited().read());
try { FirstFactory.prototype.read.call(new SecondFactory()); }
catch (error) { console.log(error instanceof TypeError); }

class ArgumentSensitive {
    #count(): number { return arguments.length; }
    count(): number { return this.#count(); }
}
console.log(new ArgumentSensitive().count());

let order: string = "";
function firstArgument(): number { order += "first "; return 14; }
function secondArgument(): boolean { order += "second "; return true; }
const hiddenResult: () => void = () => 42;
class FixedArguments {
    #value: number = 0;
    #store(value: number, enabled: boolean): void { if (enabled) this.#value = value; }
    #identity(value: { value: number }): { value: number } { return value; }
    #disguised(): void { return hiddenResult(); }
    #defaulted(value: number = 4): number { return value; }
    #rest(...values: number[]): number { return values.length; }
    store(): void { this.#store(firstArgument(), secondArgument()); }
    read(): number { return this.#value; }
    identity(value: { value: number }): boolean { return this.#identity(value) === value; }
    throughVoid(): unknown { return this.#disguised(); }
    fallback(): number { return this.#defaulted() + this.#rest(...[1, 2, 3]); }
}
const fixed = new FixedArguments();
fixed.store();
console.log(fixed.read(), order, fixed.identity({ value: 9 }), fixed.throughVoid(), fixed.fallback());
order = "";
try { FixedArguments.prototype.store.call({}); }
catch (error) { console.log(error instanceof TypeError, order.length); }
