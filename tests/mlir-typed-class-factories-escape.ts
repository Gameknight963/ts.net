export {};

function make(initial: number) {
    return class Counter {
        next(): number { return ++initial; }
    };
}
const First = make(3);
const Second = make(8);
console.log(new First().next(), new First().next(), new Second().next());
console.log(First === Second);
