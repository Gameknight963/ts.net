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

function sortBeforeInitialization(): number {
    const items: Item[] = [];
    items.sort((a: Item, b: Item): number => keys[a.value] - keys[b.value]);
    const keys: Uint16Array = new Uint16Array(1);
    items.push({ value: 1 });
    return items.length;
}
console.log(sortBeforeInitialization());
