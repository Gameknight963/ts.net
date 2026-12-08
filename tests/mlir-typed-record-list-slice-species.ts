export {};

type Item = { value: number };

class Copy extends Array<Item> {
    constructor(length: number) {
        super(length);
        console.log("copy", length);
    }
}

function first(): number {
    const source: Item[] = [{ value: 3 }];
    const copy = source.slice();
    return copy[0].value;
}

Object.defineProperty(Array, Symbol.species, { value: Copy, configurable: true });
try {
    console.log(first());
} finally {
    Reflect.deleteProperty(Array, Symbol.species);
}
