type Counter = {
    advance(delta: number): void;
    current(): number;
};

function makeCounter(initial: number): Counter {
    let value = initial;
    return {
        advance(delta: number): void { value += delta; },
        current(): number { return value; }
    };
}

class CounterOwner {
    comment?: string;
    private readonly counter: Counter;

    constructor(initial: number) {
        this.counter = makeCounter(initial);
    }

    advance(delta: number): number {
        this.counter.advance(delta);
        return this.counter.current();
    }

    current(): number {
        return this.counter.current();
    }
}

const owner = new CounterOwner(4);
console.log(owner.comment === undefined, owner.current());
console.log(owner.advance(3));
owner.comment = "saved";
console.log(owner.comment);
owner.comment = undefined;
console.log(owner.comment === undefined, owner.current());
