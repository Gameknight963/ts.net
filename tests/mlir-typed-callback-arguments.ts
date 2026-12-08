export {};

interface Item { value: number }
type Read = (item: Item, extra: number) => number;

function effect(label: number, value: number): number {
    console.log(label, value);
    return value;
}

const add: Read = (item: Item, extra: number): number => effect(1, item.value + extra);
const subtract: Read = (item: Item, extra: number): number => effect(2, item.value - extra);

function invoke(callback: Read, item: Item, extra: number): number {
    return callback(item, extra);
}

function run(): number {
    const local: Read = (item: Item, extra: number): number => effect(3, item.value * extra);
    return invoke(add, { value: effect(4, 7) }, effect(5, 3))
        + invoke(subtract, { value: 7 }, 3)
        + invoke(local, { value: 7 }, 3)
        + invoke((item: Item, extra: number): number => item.value / extra, { value: 9 }, 3);
}
console.log(run());

function invokeOne(callback: Read, item: Item, extra: number): number {
    return callback(item, extra);
}
function callLater(): number {
    return invokeOne(later, { value: effect(7, 6) }, 2);
}
try { callLater(); } catch { console.log(6); }
const later: Read = (item: Item, extra: number): number => item.value - extra;
console.log(callLater());
