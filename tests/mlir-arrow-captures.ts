export {};
const make = (seed: number) => () => ++seed;
const first = make(1), second = make(9);
console.log(first(), first(), second(), first());
