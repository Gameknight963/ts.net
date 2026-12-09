export {};

interface Entry { value: number }

function read(entry: Entry): number { return entry.value; }
const plain: Entry = { value: 8 };
const accessor: Entry = { get value(): number { console.log("getter"); return 5; } };
console.log(read(plain), read(accessor));

function replace(entry: Entry): number {
    entry = { value: entry.value + 2 };
    return entry.value;
}
console.log(replace(plain), plain.value);

function write(entry: Entry, value: number): number { return (entry.value = value); }
const setter: Entry = {
    get value(): number { return 0; },
    set value(value: number) { console.log("setter", value); }
};
console.log(write(plain, 6), plain.value, write(setter, 4), setter.value);

interface ArrayHook { slots?: Uint16Array }
function readSlots(state: ArrayHook): number {
    const slots = state.slots || new Uint16Array(2);
    return slots.length;
}

const arrayHook: ArrayHook = {
    get slots(): Uint16Array { console.log("array getter"); return new Uint16Array(4); }
};
console.log(readSlots(arrayHook));

function inheritedSlots(state: { __lookupGetter__?: Uint16Array }): number {
    const slots = state.__lookupGetter__ || new Uint16Array(7);
    return slots.length;
}
console.log(inheritedSlots({}));

function demand(state: { offset: number }): number { return state.offset; }
function forwardTooEarly(state?: { offset: number }): number {
    try { return demand(state!); } catch { return -1; }
}
console.log(forwardTooEarly(), forwardTooEarly({ offset: 8 }));

function observesClear(state: { table?: Uint16Array | null }): boolean {
    const alias = state;
    let table = state.table;
    if (!table) table = new Uint16Array([7]);
    table = null;
    state.table = table;
    return alias.table === null;
}
console.log(observesClear({}));
