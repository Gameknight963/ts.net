export {};

class Counter {
    value: number = 0;
    add(amount: number): number { return this.value += amount; }
}

class Countdown {
    value: number = 0;
    add(amount: number): number { return this.value -= amount; }
}

function update(counter: Counter, amount: number): number {
    return counter.add(amount);
}

console.log(update(new Counter(), 5), update(new Countdown(), 3));
