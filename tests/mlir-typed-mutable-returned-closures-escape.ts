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
