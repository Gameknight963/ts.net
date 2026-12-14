export {};

class Counter {
    total: number = 0;
    add(amount: number): number { return this.total += amount; }
}

class ReverseCounter {
    total: number = 0;
    add(amount: number): number { return this.total -= amount; }
}

class Runner {
    run(counter: { add(amount: number): number }, amount: number): number {
        return counter.add(amount);
    }
}

function delegate(runner: Runner, counter: ReverseCounter): number { return runner.run(counter, 3); }

const runner = new Runner();
const counter = new Counter();
const reverse = new ReverseCounter();
console.log(runner.run(counter, 5), delegate(runner, reverse), counter.total, reverse.total);
