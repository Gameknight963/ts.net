export {};

interface Item { value: number }
type Read = (item: Item, extra: number) => number;

const add: Read = (item: Item, extra: number): number => item.value + extra;
const fallback: Read = (item: Item): number => item.value;

function invoke(callback: Read, item: Item, extra: number): number {
    return callback(item, extra);
}
console.log(invoke(add, { value: 7 }, 3), invoke(fallback, { value: 4 }, 2));
