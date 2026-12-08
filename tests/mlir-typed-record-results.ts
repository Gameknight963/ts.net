export {};

interface Item { value: number }

function choose(item: Item, flag: boolean): Item | undefined {
    return flag ? item : undefined;
}
function forward(item: Item, flag: boolean): Item | undefined {
    return choose(item, flag);
}
function fresh(): Item {
    return { value: 7 };
}
function work(flag: boolean): number {
    const original: Item = { value: 7 };
    const same: Item | undefined = forward(original, flag);
    const another = fresh();
    console.log(same === undefined, same === original, another === original);
    return same === undefined ? another.value + 1 : same.value + 2;
}

console.log(work(false), work(true));

type Select = (item: Item) => Item | undefined;
const keep: Select = (item: Item): Item | undefined => item;
const discard: Select = (item: Item): Item | undefined => item.value ? undefined : item;
const samples: Item[] = [{ value: 7 }, { value: 7 }];

function invoke(select: Select, item: Item): Item | undefined {
    return select(item);
}
function callbacks(index: number): number {
    const item = samples[index];
    const kept = invoke(keep, item);
    console.log(kept === item, kept === undefined, kept === samples[1]);
    return kept === undefined ? 0 : kept.value;
}
function useDiscard(index: number): number {
    const result = invoke(discard, samples[index]);
    return result === undefined ? 0 : result.value;
}
console.log(callbacks(0), callbacks(1), callbacks(1.5), callbacks(2), useDiscard(0));
try { useDiscard(-1); } catch { console.log("missing callback argument"); }
