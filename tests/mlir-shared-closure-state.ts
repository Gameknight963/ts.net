function createCursor(initialPosition: number) {
    let position = initialPosition;
    let token = "";

    function advance(value: string): number {
        position += value.length;
        token += value;
        return position;
    }

    function current(): string {
        return token;
    }

    function reset(): void {
        position = initialPosition;
        token = "";
    }

    return { advance, current, reset };
}

const first = createCursor(2);
const second = createCursor(10);

console.log(first.advance("ab"), first.current());
first.reset();
console.log(first.advance("x"), first.current(), second.current());

function readThroughLocalFactory(value: number): number {
    function makeReader(): () => number {
        return () => value;
    }
    const firstReader = makeReader();
    const secondReader = makeReader();
    return firstReader() + secondReader();
}

function readInitializedLocal(initial: number): number {
    const value = initial + 1;
    function makeReader(): () => number {
        return () => value;
    }
    return makeReader()();
}

console.log(readThroughLocalFactory(4), readInitializedLocal(8));

function makeBox(value: number) {
    return {
        read: (): number => value,
        write: (next: number): void => { value = next; }
    };
}

type Counter = { advance(delta: number): number; current(): number };
function makeCounter(initial: number): Counter {
    let value = initial;
    return {
        advance(delta: number): number { value += delta; return value; },
        current(): number { return value; }
    };
}
class CounterOwner {
    private readonly counter: Counter = makeCounter(4);
    advance(delta: number): number { return this.counter.advance(delta); }
    current(): number { return this.counter.current(); }
}

function readBoxThroughFactory(initial: number, updated: number): number {
    const box = makeBox(initial);
    const alias = box;
    function makeReader(): () => number {
        return () => box.read();
    }
    const read = makeReader();
    alias.write(updated);
    return read();
}

console.log(readBoxThroughFactory(7, 11), readBoxThroughFactory(2, 5));
const owner = new CounterOwner();
console.log(owner.advance(3), owner.current(), owner.advance(-2), owner.current());
