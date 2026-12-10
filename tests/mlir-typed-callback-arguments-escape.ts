export {};

interface Item { value: number }
type Read = (item: Item, extra: number) => number;

const add: Read = (item: Item, extra: number): number => item.value + extra;
const fallback: Read = (item: Item): number => item.value;

function invoke(callback: Read, item: Item, extra: number): number {
    return callback(item, extra);
}
console.log(invoke(add, { value: 7 }, 3), invoke(fallback, { value: 4 }, 2));

interface Options { callback?: (item: Item) => number }

function createItem(): Item {
    console.log("argument");
    return { value: 5 };
}

function invokeOptional(options?: Options): number {
    const callback = options && options.callback;
    return callback!(createItem());
}

try { invokeOptional(); } catch (error) { console.log(error instanceof TypeError); }
console.log(invokeOptional({ callback: (item: Item): number => item.value }));
