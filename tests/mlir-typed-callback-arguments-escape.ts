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

function escapedReader(item: Item): boolean {
    return item.value === 5;
}

function useGuardedOption(options?: { callback?: (item: Item) => boolean }): boolean {
    const callback = options && options.callback;
    return !callback || callback(createItem());
}

const savedReaders = [escapedReader];
console.log(useGuardedOption(), useGuardedOption({ callback: escapedReader }), savedReaders[0]({ value: 3 }));

type FilterOptions = { callback?: (item: Item) => boolean };
function passes(item: Item): boolean { return item.value > 0; }

function applyOptions(options?: FilterOptions): boolean {
    const callback = options && options.callback;
    return !callback || callback({ value: 3 });
}

const mutableOptions: FilterOptions = { callback: passes };
const optionsAliases = [mutableOptions];
optionsAliases[0].callback = (item: Item): boolean => item.value < 0;
console.log(applyOptions(mutableOptions));

function observe(callback: () => void): void {
    return callback();
}

const returnsNumber: () => void = () => 42;
console.log(observe(returnsNumber));

function callInElse(callback?: () => void): number {
    if (callback) return 0;
    else callback!();
    return 1;
}

try { callInElse(undefined); } catch (error) { console.log(error instanceof TypeError); }
console.log(callInElse((): void => { console.log("unexpected call"); }));
