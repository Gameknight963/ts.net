export {};

type Item = { value: number };

function getCopy(): Item[] {
    const source: Item[] = [{ value: 42 }];
    const copy = source.slice();
    return copy;
}

const copy = getCopy();
copy[0].value++;
console.log(copy[0].value);
