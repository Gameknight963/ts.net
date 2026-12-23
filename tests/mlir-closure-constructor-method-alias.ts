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

    reader(): () => number { return this.counter.read; }
    sameReader(): boolean { return this.counter.read === this.counter.read; }
}

const owner = new Owner(6);
const reader = owner.reader();
console.log(reader(), owner.sameReader(), reader === owner.reader());
