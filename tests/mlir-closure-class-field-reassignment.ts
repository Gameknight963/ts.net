type Counter = { advance(delta: number): number; current(): number };

function makeCounter(initial: number): Counter {
    let value = initial;
    return {
        advance(delta: number): number { value += delta; return value; },
        current(): number { return value; }
    };
}

class CounterOwner {
    private counter: Counter = makeCounter(2);
    replace(initial: number): void { this.counter = makeCounter(initial); }
    advance(delta: number): number { return this.counter.advance(delta); }
}

const owner = new CounterOwner();
console.log(owner.advance(3));
owner.replace(20);
console.log(owner.advance(1));
