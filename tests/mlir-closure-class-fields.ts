type Counter = { advance(delta: number): number; current(): number };

function makeCounter(initial: number): Counter {
    let value = initial;
    return {
        advance(delta: number): number { value += delta; return value; },
        current(): number { return value; }
    };
}

function initial(value: number): number {
    console.log("init", value);
    return value;
}

class CounterOwner {
    private readonly first: Counter = makeCounter(initial(2));
    private readonly second: Counter = makeCounter(initial(10));

    advanceFirst(delta: number): number { return this.first.advance(delta); }
    advanceSecond(delta: number): number { return this.second.advance(delta); }
    currentFirst(): number { return this.first.current(); }
    currentSecond(): number { return this.second.current(); }
}

const left = new CounterOwner();
const right = new CounterOwner();
console.log(left.advanceFirst(3), left.advanceSecond(-1), right.advanceFirst(1));
console.log(left.currentFirst(), left.currentSecond(), right.currentFirst(), right.currentSecond());
