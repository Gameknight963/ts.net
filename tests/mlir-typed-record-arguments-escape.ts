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

function readOptionalSlots(state?: ArrayHook): number {
    const slots = (state && state.slots) || new Uint16Array(2);
    return slots.length;
}
console.log(readOptionalSlots(), readOptionalSlots(arrayHook));

function missingSlots(slots?: unknown): boolean { return !slots; }
function slotCount(slots?: Uint16Array): number { return (slots || new Uint16Array(2)).length; }
function readSlotOptions(state?: ArrayHook): number {
    const missing = missingSlots(state && state.slots);
    return slotCount(state && state.slots) + (missing ? 10 : 0);
}
console.log(readSlotOptions(), readSlotOptions({ slots: new Uint16Array(0) }), missingSlots(0), missingSlots(1));

function readGuardedSlots(state: ArrayHook): number {
    if (state.slots) return slotCount(state.slots);
    return 0;
}
console.log(readGuardedSlots(arrayHook));

function observedSlots(state: ArrayHook): number | undefined { return state.slots && 32; }
console.log(observedSlots({}), observedSlots({ slots: new Uint16Array(0) }));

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

function hasExplicitTable(state: { table?: Uint16Array | null }): boolean {
    const table = state.table ?? new Uint16Array(1);
    return table.length > 0 && "table" in state;
}
console.log(hasExplicitTable({}), hasExplicitTable({ table: null }), hasExplicitTable({ table: undefined }));

function printFallback(): void {
    console.log("table initializer");
}
console.log(readSlots({ slots: void printFallback() }));

const changingPrototype = { inherited: 7 };
const observedRows: any[] = [];
for (let i = 0; i < 1; ++i) {
    const row: any = Object.create(changingPrototype);
    row.value = i;
    observedRows.push(row);
}
changingPrototype.inherited = 9;
console.log(observedRows[0]["inherited"], Object.hasOwn(observedRows[0], "inherited"));

interface Chain { value: number; next?: Chain }
function follow(chain: Chain): number {
    return chain.value < 0 ? follow(chain.next!) + 1 : chain.value;
}
const end: Chain = { value: 9 };
const hooked: Chain = { value: -1, get next() { console.log("next getter"); return end; } };
console.log(follow(hooked));

function isNullFilename(options: { filename?: string | null }): boolean {
    return options.filename === null;
}

console.log(isNullFilename({}), isNullFilename({ filename: null }), isNullFilename({ filename: "a" }));

const readOnDemand = { get score(): number { console.log("default getter"); return 61; } };
function readScore(options: { score: number } = readOnDemand): number {
    return options.score;
}
console.log(readScore({ score: 16 }), readScore());

interface NullableParentEntry { weight: number; parent?: NullableParentEntry | null }

function walkToNullParent(): void {
    let current: NullableParentEntry | null | undefined = { weight: 2, parent: null };
    current = { weight: 3, parent: current };
    while (current) current = current.parent;
    console.log(current === null, current === undefined);
}

walkToNullParent();

function readParentBeforeInitialization(): void {
    try {
        // @ts-expect-error The initializer must not see an initialized binding.
        let current: NullableParentEntry = { weight: 2, parent: current };
        current = { weight: 3, parent: current };
        console.log(current.weight);
    } catch { console.log("parent binding is uninitialized"); }
}

readParentBeforeInitialization();

function callCursorReaderEarly(): number {
    const read = (): number => current.weight;
    try { read(); }
    catch { console.log("early cursor call"); }
    let current: NullableParentEntry = { weight: 2 };
    current = { weight: 3, parent: current };
    return read();
}

function makeEscapingCursor(): () => number {
    let current: NullableParentEntry | null | undefined = { weight: 2 };
    current = { weight: 3, parent: current };
    return (): number => {
        if (!current) return 0;
        const weight = current.weight;
        current = current.parent;
        return weight;
    };
}

const readEscapingCursor = makeEscapingCursor();
console.log(callCursorReaderEarly(), readEscapingCursor(), readEscapingCursor(), readEscapingCursor());

interface SparseTreeEntry { weight: number; children?: SparseTreeEntry[] }

function sparseChildren(): void {
    const root: SparseTreeEntry = { weight: 1, children: [] };
    const child: SparseTreeEntry = { weight: 3 };
    root.children!.push(child);
    root.children![3] = child;
    console.log(root.children!.length, root.children![1] === undefined, root.children![3] === child);
}

sparseChildren();

function chooseChild(root: SparseTreeEntry, index: number): SparseTreeEntry | undefined {
    return root.children![index];
}

function forwardChild(root: SparseTreeEntry, index: number): SparseTreeEntry | undefined {
    const child = root.children![index];
    return child;
}

function observeMissingChildResult(index: number): void {
    const root: SparseTreeEntry = { weight: 1, children: [] };
    const child: SparseTreeEntry = { weight: 3 };
    root.children!.push(child);
    console.log(chooseChild(root, index)?.weight, forwardChild(root, index)?.weight);
}

observeMissingChildResult(0);
observeMissingChildResult(1);

interface DetachEntry { weight: number; parent?: DetachEntry; children?: DetachEntry[] }
function observeParentPresence(index: number): void {
    const root: DetachEntry = { weight: 1, children: [] };
    const child: DetachEntry = { weight: 2, parent: root };
    root.children!.push(child);
    console.log("parent" in child);
    try { delete root.children![index].parent; }
    catch { console.log("missing delete receiver"); }
    console.log("parent" in child);
}

observeParentPresence(0);
observeParentPresence(1);

interface NestedOwnKeyPath { position: number; last?: { count: number } | null; }
function observeNestedOwnKey(path: NestedOwnKeyPath): void {
    const last = path.last;
    console.log("last" in path, last === null, last === undefined, last ? last.count : 0);
}
observeNestedOwnKey({ position: 0 });
observeNestedOwnKey({ position: 0, last: undefined });
observeNestedOwnKey({ position: 0, last: null });
observeNestedOwnKey({ position: 0, last: { count: 2 } });

interface NullableLinkedRecord { count: number; priorStep: NullableLinkedRecord | null | undefined; }
function copyNullableLinkedRecord(last: NullableLinkedRecord): NullableLinkedRecord {
    return { count: last.count + 1, priorStep: last.priorStep };
}
const nullableLinkedRecord = copyNullableLinkedRecord({ count: 1, priorStep: null });
console.log(nullableLinkedRecord.count, nullableLinkedRecord.priorStep === null);

function observeSparseWithLength(): void {
    const paths: { position: number }[] = [{ position: 1 }];
    paths[-1] = { position: 2 };
    paths[4] = { position: 3 };
    console.log(paths.length, Object.keys(paths).join(","));
}
observeSparseWithLength();

function callBeforeRecordInitialization(): void {
    const read = (): number => options.count;
    try { read(); }
    catch (error) { console.log(error instanceof ReferenceError); }
    const options = { count: 3 };
    console.log(read());
}
callBeforeRecordInitialization();

interface NullablePartPointer { index: number; part: { size: number } | null | undefined; }
function inspectNullablePart(pointer: NullablePartPointer): void {
    const part = pointer.part;
    console.log(part === null, part === undefined, part ? part.size : 0);
}
function clearPartWithNull(pointer: NullablePartPointer): void {
    pointer.part = null;
}
const nullablePartPointer: NullablePartPointer = { index: 0, part: { size: 3 } };
inspectNullablePart(nullablePartPointer);
clearPartWithNull(nullablePartPointer);
inspectNullablePart(nullablePartPointer);

interface UnguardedLink { count: number; previous?: UnguardedLink; }
function collectAfterAdvancing(cursor: UnguardedLink | undefined): (UnguardedLink | undefined)[] {
    const collected: (UnguardedLink | undefined)[] = [];
    while (cursor) {
        cursor = cursor.previous;
        collected.push(cursor);
    }
    return collected;
}
const unguardedLink: UnguardedLink = { count: 1 };
const unguardedResult = collectAfterAdvancing(unguardedLink);
console.log(unguardedResult.length, unguardedResult[0] === undefined);

function customRecordIterator(): number {
    const records: { count: number }[] = [{ count: 1 }];
    const iterator = Array.prototype[Symbol.iterator];
    try {
        Array.prototype[Symbol.iterator] = function* (): Generator<{ count: number }, undefined, unknown> {
            yield { count: 9 };
            return undefined;
        };
        for (const record of records) return record.count;
        return 0;
    } finally {
        Array.prototype[Symbol.iterator] = iterator;
    }
}
console.log(customRecordIterator());

interface DeletableCursor { count: number; previous?: DeletableCursor; }
function unlinkAfterAdvancing(cursor: DeletableCursor | undefined): void {
    if (cursor) {
        cursor = cursor.previous;
        // @ts-expect-error The cursor can be missing after advancing.
        delete cursor.previous;
    }
}
try { unlinkAfterAdvancing({ count: 1 }); }
catch (error) { console.log(error instanceof TypeError); }

class EscapingRecordList {
    rows(count: number): { count: number }[] {
        const records: { count: number }[] = [];
        records.push({ count });
        return records;
    }
}
const escapingRecordList = new EscapingRecordList();
console.log(escapingRecordList.rows(5)[0].count);
console.log(Object.keys(escapingRecordList.rows(6)).join(","));

function customRecordReverse(): number {
    const records = [{ count: 1 }, { count: 2 }];
    records.reverse = () => [{ count: 9 }];
    return records.reverse()[0].count;
}
console.log(customRecordReverse());

interface ObservedLink { count: number; formerLink?: ObservedLink; label?: string; }
function labelAndUnlinkObservedRecord(record: ObservedLink): void {
    delete record.formerLink;
    record.label = "saved";
}
const beforeObservedLink: ObservedLink = { count: 1 };
const observedLink: ObservedLink = { count: 2, formerLink: beforeObservedLink };
const observedLinkAlias = observedLink;
labelAndUnlinkObservedRecord(observedLink);
console.log(Object.keys(observedLinkAlias).join(","), observedLinkAlias.label);

function checkNullableRecord(missing: boolean): string {
    const record: { count: number } | null = missing ? null : { count: 2 };
    const allowed = record && record.count > 3;
    if (allowed === null) return "null";
    return allowed === undefined ? "undefined" : allowed ? "yes" : "no";
}

console.log(checkNullableRecord(true), checkNullableRecord(false));

interface ObservedIndexedParent { position: number; child?: { size: number }; }
function readObservedChild(child: { size: number } | undefined): number {
    return child ? child.size : -1;
}
function observedIndexedChild(key: number): number {
    const parents: ObservedIndexedParent[] = [{ position: 0, child: { size: 4 } }];
    parents[2] = { position: 2, child: { size: 8 } };
    console.log(Object.keys(parents).join(","));
    return readObservedChild(parents[key].child);
}
console.log(observedIndexedChild(2));

class MixedJoinResult<T, V> {
    join(parts: T[], numeric: boolean): V {
        if (numeric) return 9 as unknown as V;
        return (parts as string[]).join("") as unknown as V;
    }
}

class MixedStringJoinResult extends MixedJoinResult<string, string | number> {}
const mixedJoinResult = new MixedStringJoinResult();
const overriddenJoin = ["a", "b"];
overriddenJoin.join = (): string => "custom join";
console.log(mixedJoinResult.join(overriddenJoin, false), mixedJoinResult.join(overriddenJoin, true));
