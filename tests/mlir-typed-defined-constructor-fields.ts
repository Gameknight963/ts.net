class Counter {
    private values: number[];
    private count: number;

    constructor() {
        this.values = [];
        this.count = 0;
    }

    next(): number {
        this.values[this.count] = this.count + 1;
        this.count += 1;
        return this.count;
    }

    sum(): number {
        return this.values[0] + this.values[1];
    }
}

const counter = new Counter();
console.log(counter.next(), counter.next(), counter.sum());
