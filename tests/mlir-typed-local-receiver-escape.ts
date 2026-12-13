export {};

let pending: () => number = (): number => -1;

class Counter {
    value = 2;

    advance(change: number): number {
        const read = (): number => this.value;
        const step = (): number => this.value += change;
        pending = read;
        return step();
    }
}

const first = new Counter(), second = new Counter();
console.log(first.advance(3), pending());
const readFirst = pending;
console.log(second.advance(8), pending(), readFirst());
console.log(first.advance(1), pending(), readFirst());
