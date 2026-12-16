type Box = { value: number; label: string };

function makeReader(box: Box): () => number {
    return (): number => box.value;
}

function makeAdder(box: Box): (amount: number) => number {
    return (amount: number): number => box.value + amount;
}

const firstBox: Box = { value: 1, label: "first" };
const secondBox: Box = { value: 4, label: "second" };
const first = makeReader(firstBox);
const second = makeReader(secondBox);
firstBox.value = 7;
secondBox.value = 9;
console.log(first(), second(), makeReader({ value: 12, label: "inline" })());
console.log(makeAdder(firstBox)(5), makeAdder(secondBox)(-2));
