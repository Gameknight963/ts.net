export {};

type Counter = { add(delta: number): number; read(): number };

function makeCounter(initial: number): Counter {
    let value = initial;
    return {
        add(delta: number): number { value += delta; return value; },
        read(): number { return value; }
    };
}

class Owner {
    private counter!: Counter;

    constructor(initial: number) {
        this.counter = makeCounter(initial);
    }

    add(delta: number): number { return this.counter.add(delta); }
    read(): number { return this.counter.read(); }
}

const left = new Owner(2);
const right = new Owner(10);
console.log(left.add(3), left.read(), right.add(-1), right.read());
