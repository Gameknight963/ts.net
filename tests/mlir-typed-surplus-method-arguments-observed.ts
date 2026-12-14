export {};

class Counter {
    count(): number { return arguments.length; }
}

const counter: { count(first: number, second: number): number } = new Counter();
console.log(counter.count(1, 2));
