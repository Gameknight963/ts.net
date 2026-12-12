export {};

function makeCounter(): (delta: number) => number {
    let total: number = 0;
    return (delta: number): number => total += delta;
}

function escape(): (delta: number) => number {
    const counter: (delta: number) => number = makeCounter();
    return counter;
}

const add: (delta: number) => number = escape();
console.log(add(3), add(4), escape()(1));

function makeNamedCounter(seed: number): () => number {
    let total = seed, increment = 2;
    return function count(): number {
        total += increment;
        return total + count.name.length;
    };
}

const named = makeNamedCounter(1);
console.log(named(), named(), makeNamedCounter(4)());
