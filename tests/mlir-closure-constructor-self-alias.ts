export {};

type Counter = { read(): number };

function makeCounter(value: number): Counter {
    let current = value;
    return { read(): number { return current; } };
}

class Owner {
    private counter!: Counter;

    constructor(initial: number) {
        const self: Owner = this;
        self.counter = makeCounter(initial);
    }

    read(): number { return this.counter.read(); }
}

console.log(new Owner(6).read());
