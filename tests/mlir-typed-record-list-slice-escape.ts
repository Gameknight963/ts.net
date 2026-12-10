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

function writeAfterConditionalPush(fill: boolean): number {
    const items: Item[] = [];
    if (fill) items.push({ value: 2 }, { value: 3 });
    items[1] = { value: 4 };
    return items.length * 10 + Number(items[0] === undefined);
}
console.log(writeAfterConditionalPush(false), writeAfterConditionalPush(true));

function writePastLength(): number {
    const items: Item[] = [{ value: 2 }];
    const size = items.length;
    if (!size) return 0;
    if (size === 2) return 2;
    let write = 1;
    while (write !== size - 1) {
        items[write++] = { value: 3 };
        if (write >= 3) break;
    }
    return items.length;
}
console.log(writePastLength());

function inspectTable(text: string): { header: Item[]; rows: Item[][] } {
    const item: { header: Item[]; rows: Item[][] } = { header: [], rows: [] };
    item.header.push({ value: 42 });
    item.rows.push(text.split("|").map((part: string): Item => ({ value: part.length })));
    return item;
}
const inspected = inspectTable("a|bb");
console.log(Object.keys(inspected.header[0]).join(","), inspected.rows[0][1].value);
function observeReboundList(): number {
    let entries: { value: number }[] = [{ value: 1 }];
    const append = (): void => { entries.push({ value: 2 }); };
    const original = entries;
    entries = [{ value: 3 }];
    append();
    return original.length + entries.length * 10;
}
console.log(observeReboundList());

function returnedEntries(): { value: number }[] {
    const entries = [{ value: 4 }];
    return entries;
}
const reflectedEntries = returnedEntries();
console.log(reflectedEntries.length, Object.keys(reflectedEntries).join(","));

function mixedForwarding(forward: boolean): { value: number }[] {
    if (forward) return returnedEntries();
    return [{ value: 5 }];
}
console.log(mixedForwarding(false)[0].value, mixedForwarding(true)[0].value);

function readBorrowed(items: Item[]): number {
    return items[0].value;
}
console.log(readBorrowed(returnedEntries()), readBorrowed([{ value: 6 }]));
