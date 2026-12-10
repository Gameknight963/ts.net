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

function mixedLength(): number {
    const source: (number | string)[] = ["root", 3];
    return source.slice().length;
}

Object.defineProperty(Array, Symbol.species, { value: Copy, configurable: true });
try {
    console.log(first());
    console.log(mixedLength());
} finally {
    Reflect.deleteProperty(Array, Symbol.species);
}
