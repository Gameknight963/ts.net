export {};

type Counter = { read(): number };

function makeCounter(value: number): Counter {
    let current = value;
    return { read(): number { return current; } };
}

class Owner {
    private counter!: Counter;

    constructor(initial: number) {
        this.counter = makeCounter(initial);
    }

    read(): number {
        const alias: Counter = this.counter;
        return alias.read();
    }

    replace(value: number): number {
        this.counter = makeCounter(value);
        return this.counter.read();
    }
}

const owner = new Owner(3);
console.log(owner.read(), owner.replace(8), owner.read());
