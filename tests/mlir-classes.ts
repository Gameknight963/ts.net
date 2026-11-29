export {};
class Counter {
    value = 1;
    missing: number | undefined;
    static label = "counter";
    constructor(public step = 2) { }
    increment(): number { return this.value += this.step; }
    get twice(): number { return this.value * 2; }
    set twice(value: number) { this.value = value / 2; }
    static read(): string { return this.label; }
    arrow = () => this.value;
}
const first = new Counter(), second = new Counter(3);
console.log(first.increment(), second.increment(), first.twice, second.twice);
first.twice = 10;
console.log(first.value, first.arrow.call({ value: 99 }), second.arrow(), first.arrow !== second.arrow);
console.log(Object.hasOwn(first, "missing"), typeof first.missing, Counter.read());
console.log(first instanceof Counter, first.constructor === Counter, Counter.name, Counter.length);
console.log(Counter.toString().includes("class Counter"), first.increment.name, Object.keys(Counter.prototype).join(","));
class Derived extends Counter {
    extra = 4;
    constructor(step: number) { super(step); this.value += this.extra; }
    increment(): number { return super.increment() + this.extra; }
    get twice(): number { return super.twice + 1; }
    set twice(value: number) { super.twice = value - 1; }
    static read(): string { return super.read() + "!"; }
}
const derived = new Derived(3);
console.log(derived.value, derived.increment(), derived.twice, Derived.read());
derived.twice = 21;
console.log(derived.value, derived instanceof Derived, derived instanceof Counter);
class DefaultDerived extends Counter { extra = 7; }
console.log(new DefaultDerived(4).increment(), new DefaultDerived(4).extra);
function factory(seed: number) { return class { value = seed; read(): number { return this.value; } }; }
const A = factory(7), B = factory(9);
console.log(new A().read(), new B().read(), A !== B, new A() instanceof B);
const object = { value: 3, get doubled(): number { return this.value * 2; }, set doubled(value: number) { this.value = value / 2; } };
console.log(object.doubled); object.doubled = 10; console.log(object.value);
const home = { __proto__: object, read(): number { return super.doubled; } };
const moved = { value: 8, read: home.read };
console.log(home.read(), moved.read());
class TargetBase { target: unknown; constructor() { this.target = new.target; } }
class TargetDerived extends TargetBase { }
console.log(new TargetDerived().target === TargetDerived);
