export {};

type Counter = { value: number; read(): number };

function makeCounter(value: number): Counter {
    return {
        value,
        read(): number {
            const getValue = (): number => this.value;
            const getArgumentCount = (): number => arguments.length;
            return getValue() + getArgumentCount();
        }
    };
}

class Owner {
    private counter!: Counter;

    constructor(initial: number) {
        this.counter = makeCounter(initial);
    }

    read(): number { return this.counter.read(); }
}

console.log(new Owner(7).read());
