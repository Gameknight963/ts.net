export {};

class Counter {
    value: number = 0;
    add(amount: number): number { return this.value += amount; }
    throughHelper(amount: number): number { return forward(this, amount); }
}

function forward(counter: Counter, amount: number): number {
    return mutate(counter, amount);
}

function mutate(counter: Counter, amount: number): number {
    return counter.add(amount);
}

function accumulate(count: number, counter: Counter): number {
    if (count === 0) return counter.value;
    forward(counter, count);
    return accumulate(count - 1, counter);
}

const first = new Counter();
const second = new Counter();
console.log(forward(first, 4), first.throughHelper(2), first.value);
console.log(forward(second, 8), first.value, second.value);
console.log(forward(new Counter(), 7), accumulate(3, first), first.value);

class Startup {
    value: number;
    constructor(value: number) {
        console.log(readStartup(this) === undefined);
        this.value = value;
    }
}

function readStartup(instance: Startup): number {
    return instance.value;
}

console.log(readStartup(new Startup(9)));
