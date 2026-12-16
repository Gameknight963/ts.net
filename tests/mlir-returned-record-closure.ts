type Box = { value: number; label: string };

function makeReader(box: Box): () => number {
    return (): number => box.value;
}

function makeAdder(box: Box): (amount: number) => number {
    return (amount: number): number => box.value + amount;
}

function makeMixer(box: Box): (base: number, scale: number) => number {
    return (base: number, scale: number): number => box.value + base * scale;
}

function makeTriplet(box: Box): (first: number, second: number, third: number) => number {
    return (first: number, second: number, third: number): number =>
        box.value + first * 100 + second * 10 + third;
}

const firstBox: Box = { value: 1, label: "first" };
const secondBox: Box = { value: 4, label: "second" };
const first = makeReader(firstBox);
const second = makeReader(secondBox);
firstBox.value = 7;
secondBox.value = 9;
console.log(first(), second(), makeReader({ value: 12, label: "inline" })());
console.log(makeAdder(firstBox)(5), makeAdder(secondBox)(-2));
console.log(makeMixer(firstBox)(2, 3), makeMixer(secondBox)(-1, 4));
let argumentIndex = 0;
console.log(makeTriplet(firstBox)(argumentIndex++, argumentIndex++, argumentIndex++), argumentIndex);
