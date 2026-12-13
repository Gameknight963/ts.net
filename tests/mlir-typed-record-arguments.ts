export {};

interface Entry { value: number; name: string; active: boolean }

function read(entry: Entry): number {
    return entry.value + entry.name.length + (entry.active ? 1 : 0);
}

function forward(entry: Entry, count: number): number {
    const alias: Entry = entry;
    return count > 0 ? forward(alias, count - 1) : read(alias);
}

function readModule(): number { return forward(moduleEntry, 2); }

try { readModule(); } catch { console.log("module record not initialized"); }
const moduleEntry: Entry = { value: 10, name: "module", active: true };
console.log(readModule());

function observe(value: number): number { console.log("evaluate", value); return value; }

function run(): number {
    const local: Entry = { name: "local", active: observe(2) < 0, value: observe(4) };
    const alias: Entry = local;
    return forward(alias, 1) + read({ value: observe(6), active: observe(8) > 0, name: "direct" });
}
console.log(run());

interface State { total: number; ready: boolean }

function update(state: State, other: State, next: number): number {
    const assigned: number = (other.total = (state.total = observe(next)));
    state.ready = !state.ready;
    return assigned;
}

function interruptedValue(): number { throw new Error("update interrupted"); }

function updateState(useFirst: boolean): number {
    const first: State = { total: 4, ready: false };
    const second: State = { ready: true, total: 8 };
    const state: State = useFirst ? first : second;
    const alias: State = state;
    console.log(update(state, second, 12), alias.total, alias.ready, second.total);
    try { state.total = interruptedValue(); } catch { console.log(alias.total); }
    return first.total + second.total;
}
console.log(updateState(true), updateState(false));

function copyArrayValue(index: number): number {
    const data = new Uint16Array(2);
    const state: State = { total: 13, ready: false };
    const assigned: number = (state.total = data[index]);
    console.log(state.total, assigned);
    return state.total;
}
console.log(copyArrayValue(1), copyArrayValue(99));

interface ArrayState { final: number; previous?: Uint16Array }

function allocationSize(size: number): number {
    console.log("allocate", size);
    return size;
}

function updateArrayState(state: ArrayState, value: number): number {
    const previous = state.previous || new Uint16Array(allocationSize(4));
    const first: number = previous[3];
    previous[3] = value;
    if (!state.final) state.previous = previous;
    return first;
}

function reuseArrayField(): number {
    const saved = new Uint16Array(4);
    const missing: ArrayState = { final: 0 };
    const present: ArrayState = { previous: saved, final: 0 };
    const empty: ArrayState = { final: 0, previous: new Uint16Array(0) };
    console.log(updateArrayState(missing, 8), updateArrayState(missing, 13));
    console.log(updateArrayState(present, 21), saved[3]);
    console.log(updateArrayState(empty, 34));
    const previous = missing.previous ?? new Uint16Array(allocationSize(4));
    return previous[3];
}
console.log(reuseArrayField());

interface OffsetState { offset: number }

function addOffset(state: OffsetState, value: number): number {
    state.offset = state.offset + value;
    return state.offset;
}

const prepare = (input: Uint8Array, state?: OffsetState): number => {
    if (!state) {
        state = { offset: 1 };
        const replacement = new Uint8Array(1);
        replacement[0] = input[0] + 5;
        input = replacement;
    }
    const alias: OffsetState = state;
    return addOffset(alias, input[0]);
};

function readOptional(state?: OffsetState): number {
    if (!state) return -1;
    return state.offset;
}

const original = new Uint8Array([12]);
const supplied: OffsetState = { offset: 20 };
console.log(prepare(original), prepare(original, undefined), original[0]);
console.log(prepare(original, supplied), supplied.offset);
console.log(readOptional(), readOptional(undefined), readOptional(supplied));

interface TableState { table?: Uint16Array | null }

function readAndClear(state: TableState, clear: boolean): number {
    let table = state.table;
    if (!table) table = new Uint16Array([3, 4]);
    const first = table[0];
    table[0]++;
    if (clear) table = null;
    state.table = table;
    return first;
}

function cycleTable(state: TableState, cycles: number): number {
    let table = state.table;
    let total = 0;
    do {
        if (!table) table = new Uint16Array([9, 10]);
        total += table.length;
        if (--cycles > 0) table = undefined, total += 1;
    } while (cycles > 0);
    state.table = table;
    return total;
}

function sumTables(state: TableState, skipFirst: boolean, stopEarly: boolean): number {
    let total = 0;
    for (let i = 0; i < 3; ++i) {
        let table = state.table;
        if (!table) {
            if (skipFirst && i === 0) {
                continue;
            } else if (stopEarly && i === 2) {
                break;
            } else {
                table = new Uint16Array(1);
                table[0] = i + 1;
            }
        }
        total += table[0];
    }
    return total;
}

function clearOnBreak(state: TableState, last: number): number {
    let table = state.table;
    if (!table) table = new Uint16Array([3]);
    let total = 0;
    for (let i = 0; i < 5; ++i) {
        total += table[0];
        if (i === last) {
            total += i, table = null;
            break;
        }
    }
    state.table = table;
    return total;
}

const savedTable = new Uint16Array([8]);
const tableState: TableState = { table: savedTable };
console.log(readAndClear(tableState, true), savedTable[0]);
console.log(readAndClear(tableState, false), readAndClear(tableState, false));
console.log(cycleTable({}, 3), cycleTable({ table: new Uint16Array(0) }, 1));
console.log(sumTables({}, true, false), sumTables({}, false, true), sumTables({ table: savedTable }, true, true));
console.log(clearOnBreak({}, 2), clearOnBreak({ table: new Uint16Array([5]) }, 8));
console.log(sumTables({ table: null }, true, false), sumTables({ table: undefined }, false, true));

let initializationOrder = 0;
function markInitialization(digit: number): number {
    initializationOrder = initializationOrder * 10 + digit;
    return digit;
}

function readInitializedTable(state: TableState & { first: number; second: number }): number {
    const table = state.table ?? new Uint16Array([6]);
    return state.first * 100 + table.length * 10 + state.second;
}

console.log(readInitializedTable({ first: markInitialization(1), table: null, second: markInitialization(2) }));
console.log(readInitializedTable({ second: markInitialization(3), table: undefined, first: markInitialization(4) }));
console.log(readInitializedTable({ first: 1, table: new Uint16Array(0), second: 2 }), initializationOrder);

const baseRow = { inherited: 7, label: "base" };
const inheritedRows: any[] = [];
function recordArgument(label: string, value: number): number {
    console.log(label);
    return value;
}
function pushRow(value: number): number {
    const row: any = Object.create(baseRow);
    row.first = recordArgument("first own field", value);
    row.second = recordArgument("second own field", value + 1);
    inheritedRows.push(row);
    return row.inherited;
}
function inheritedTotal(index: number): number {
    return inheritedRows[index]["inherited"] + inheritedRows[index]["first"] + inheritedRows[index]["second"];
}
console.log(pushRow(9), pushRow(13));
console.log(inheritedTotal(0), inheritedTotal(1), inheritedRows[1]["label"]);
try {
    console.log(inheritedTotal(4));
} catch {
    console.log("missing prototype row");
}

function sumInheritedRows(): number {
    let total = 0;
    for (let i = 0; i < inheritedRows.length; ++i)
        total += inheritedRows[i]["\u0069nherited"] as number;
    return total;
}

function readPastLastRow(): number {
    let total = 0;
    for (let i = 0; i < inheritedRows.length; ++i) {
        total += inheritedRows[i]["inherited"] as number;
        total += inheritedRows[i + 1]["inherited"] as number;
    }
    return total;
}

function growThenSumRows(): number {
    let total = 0;
    for (let i = 0; i < inheritedRows.length; ++i) {
        if (i === 0) pushRow(17);
        total += inheritedRows[i]["inherited"] as number;
    }
    return total;
}

console.log(sumInheritedRows());
try {
    console.log(readPastLastRow());
} catch {
    console.log("unbounded row still throws");
}
console.log(growThenSumRows());

const scalarPrototype = { zero: -0, enabled: true, disabled: false };
function readPrototypeScalars(index: number): number {
    const values: number[] = [3, 4];
    const row: any = Object.create(scalarPrototype);
    row.own = values[index];
    console.log(1 / row["zero"], row["enabled"], row["disabled"], row["own"]);
    return 0;
}
readPrototypeScalars(2);
readPrototypeScalars(1);

let tableIndexCalls = 0;
function tableIndex(index: number): number {
    ++tableIndexCalls;
    return index;
}

function readNullableTable(state: TableState, index: number, reset: boolean): number {
    let table = state.table;
    if (index === 2) table = new Uint16Array([13]);
    if (reset) table = null;
    state.table = table;
    return table![tableIndex(index)];
}

console.log(readNullableTable({ table: new Uint16Array([8]) }, 0, false));
console.log(readNullableTable({ table: new Uint16Array(0) }, 0, false));
try { console.log(readNullableTable({}, -0, false)); }
catch { console.log("missing table"); }
try { console.log(readNullableTable({ table: null }, -0, false)); }
catch { console.log("null table"); }
try { console.log(readNullableTable({ table: new Uint16Array([8]) }, 0, true)); }
catch { console.log("cleared table"); }
console.log(tableIndexCalls);

function readNullableTableLength(state: TableState, reset: boolean, allocate: boolean): number {
    let table = state.table;
    if (allocate) table = new Uint16Array(3);
    if (reset) table = null;
    state.table = table;
    return table!.length;
}

console.log(readNullableTableLength({ table: new Uint16Array([8]) }, false, false));
console.log(readNullableTableLength({ table: new Uint16Array(0) }, false, false));
console.log(readNullableTableLength({}, false, true));
try { console.log(readNullableTableLength({}, false, false)); }
catch { console.log("missing table length"); }
try { console.log(readNullableTableLength({ table: null }, false, false)); }
catch { console.log("null table length"); }
try { console.log(readNullableTableLength({ table: new Uint16Array([8]) }, true, false)); }
catch { console.log("cleared table length"); }

interface BufferOptions {
    out?: Uint8Array;
    dictionary?: Uint8Array;
}

function expandBuffer(data: Uint8Array, out?: Uint8Array, dictionary?: Uint8Array): number {
    if (out === undefined) out = new Uint8Array(1);
    out[0] = data[0] + (dictionary ? dictionary[0] : 1);
    return out[0];
}

function forwardBuffers(data: Uint8Array, options?: BufferOptions): number {
    return expandBuffer(data, options && options.out, options && options.dictionary);
}

function forwardOmittedBuffers(data: Uint8Array, options?: BufferOptions): number {
    return expandBuffer(data, options && options.out, options && options.dictionary);
}

const bufferOutput = new Uint8Array([9]);
console.log(forwardBuffers(new Uint8Array([3])));
console.log(forwardBuffers(new Uint8Array([5]), {}));
console.log(forwardBuffers(new Uint8Array([6]), { dictionary: new Uint8Array([4]), out: bufferOutput }), bufferOutput[0]);
console.log(forwardBuffers(new Uint8Array([7]), { out: new Uint8Array(0), dictionary: undefined }));
console.log(forwardOmittedBuffers(new Uint8Array([8])), forwardOmittedBuffers(new Uint8Array([9]), undefined));

let outputAllocations = 0;
function outputSize(): number {
    outputAllocations++;
    return 3;
}

function fillOutput(options?: BufferOptions): number {
    const output = (options && options.out) || new Uint8Array(outputSize());
    output[0] = 17;
    return output.length;
}

const suppliedOutput = new Uint8Array(2);
console.log(fillOutput(), fillOutput({}), fillOutput({ out: suppliedOutput }), suppliedOutput[0]);
console.log(fillOutput({ out: new Uint8Array(0) }), outputAllocations);

function missingDictionary(dictionary?: unknown): boolean { return !dictionary; }

function dictionaryLength(dictionary?: Uint8Array): number {
    const present = dictionary || new Uint8Array(3);
    return present.length;
}

function readDictionaryOptions(options?: BufferOptions): number {
    const missing = missingDictionary(options && options.dictionary);
    return dictionaryLength(options && options.dictionary) + (missing ? 100 : 0);
}

console.log(readDictionaryOptions(), readDictionaryOptions({}));
console.log(readDictionaryOptions({ dictionary: new Uint8Array(0) }),
    readDictionaryOptions({ dictionary: new Uint8Array(4) }));

interface WordOptions { words?: Uint16Array }
function readOptionalWord(words?: Uint16Array): number {
    return words![tableIndex(-0)];
}
function forwardOptionalWords(options?: WordOptions): number {
    return readOptionalWord(options && options.words);
}
console.log(forwardOptionalWords({ words: new Uint16Array([81]) }));
let beforeMissingWord = tableIndexCalls;
try { console.log(forwardOptionalWords()); }
catch { console.log("missing word receiver", tableIndexCalls - beforeMissingWord); }

interface DictionaryOptions { dictionary?: Uint8Array | null; level: number }
function prependDictionary(data: Uint8Array, options: DictionaryOptions): number {
    if (options.dictionary) {
        const dictionary = options.dictionary.subarray(-2);
        if (dictionary.length > 0) dictionary[0] += 1;
        const output = new Uint8Array(dictionary.length + data.length);
        output.set(dictionary);
        output.set(data, dictionary.length);
        return output.length * 100 + output[0];
    }
    return data[0] + options.level;
}

const dictionaryBytes = new Uint8Array([9, 4, 5]);
console.log(prependDictionary(new Uint8Array([8]), { level: 1 }));
console.log(prependDictionary(new Uint8Array([8]), { level: 1, dictionary: null }));
console.log(prependDictionary(new Uint8Array([8]), { level: 1, dictionary: new Uint8Array(0) }));
console.log(prependDictionary(new Uint8Array([8]), { level: 1, dictionary: dictionaryBytes }), dictionaryBytes[1]);

function countBytes(length: number, bytes: Uint8Array): number { return length + bytes.length; }

let headerReads = 0;
function readHeader(): number { return ++headerReads; }

function guardedDictionary(options: DictionaryOptions): number {
    if (options.dictionary) return countBytes(readHeader(), options.dictionary);
    return -1;
}

console.log(countBytes(10, new Uint8Array(1)));
console.log(guardedDictionary({ level: 1 }), guardedDictionary({ level: 1, dictionary: null }));
console.log(guardedDictionary({ level: 1, dictionary: new Uint8Array(0) }));
console.log(guardedDictionary({ level: 1, dictionary: new Uint8Array(4) }), headerReads);

function dictionaryFlags(options: DictionaryOptions): number {
    if (options.dictionary) countBytes(0, options.dictionary);
    // @ts-ignore Exercise bitwise coercion with optional fields in non-strict input.
    return (8 | (options.dictionary && readHeader())) + ((options.dictionary && readHeader()) << 1);
}

console.log(dictionaryFlags({ level: 1 }), dictionaryFlags({ level: 1, dictionary: null }), headerReads);
console.log(dictionaryFlags({ level: 1, dictionary: new Uint8Array(0) }), headerReads);

interface WindowState {
    table?: Uint16Array;
    position?: number;
    limit?: number;
    enabled?: boolean;
    finished: number;
}
function advanceWindow(state: WindowState): number {
    const alias = state;
    const table = state.table || new Uint16Array([5]);
    const limit = state.limit || table.length;
    state.position = (state.position || 0) + table[0];
    state.table = table;
    return alias.position! + limit + state.finished;
}

function reportWindowOptions(state: WindowState): number {
    console.log(state.limit ?? 8, state.limit || 9, state.enabled ?? true);
    console.log((state.limit = undefined) === undefined, state.limit === undefined);
    return state.finished;
}

const windowState: WindowState = { finished: 2 };
console.log(advanceWindow(windowState), advanceWindow(windowState));
console.log(advanceWindow({ finished: 3, limit: 8, table: new Uint16Array([4]), position: 2 }));
reportWindowOptions({ finished: 1 });
reportWindowOptions({ limit: undefined, finished: 1, enabled: undefined });
reportWindowOptions({ limit: 0, enabled: false, finished: 1 });
reportWindowOptions({ limit: 0 / 0, enabled: true, finished: 1 });

function testTableTruth(state: TableState, clear: boolean): number {
    const before = !state.table;
    let table = state.table;
    if (!table) table = new Uint16Array([5]);
    const length = table.length;
    if (clear) table = null;
    state.table = table;
    let result = before ? 100 : 0;
    for (; state.table;) {
        result += 1;
        break;
    }
    return result + length;
}
console.log(testTableTruth({}, false));
console.log(testTableTruth({ table: null }, true));
console.log(testTableTruth({ table: new Uint16Array(0) }, false));

function checkWindowCondition(state: WindowState, length: number): number {
    const table = state.table || new Uint16Array(0);
    if (!length || state.limit && !state.table) return 1;
    return table.length;
}
console.log(checkWindowCondition({ finished: 0 }, 0));
console.log(checkWindowCondition({ finished: 0, limit: 1 }, 4));
console.log(checkWindowCondition({ finished: 0, limit: 1, table: new Uint16Array(3) }, 4));
console.log(checkWindowCondition({ finished: 0 }, 4));

interface LevelOptions { level?: number }
let levelDefaults = 0;
function nextLevelDefault(): number { ++levelDefaults; return 4; }

function incrementLevel(options: LevelOptions): number {
    options.level = (options.level ?? 0) + 1;
    return options.level;
}
function forwardLevel(options?: LevelOptions): number {
    return incrementLevel(options || { level: nextLevelDefault() });
}
function forwardEmptyLevel(options?: LevelOptions): number {
    return incrementLevel(options || {});
}

const sharedOptions: LevelOptions = { level: 8 };
console.log(forwardLevel(), forwardLevel(sharedOptions), sharedOptions.level, levelDefaults);
console.log(forwardEmptyLevel(), forwardEmptyLevel(sharedOptions), sharedOptions.level);

interface OptionalOffset { offset?: number }

function localOffset(input: Uint8Array, present: boolean, replace: boolean): number {
    const state: OptionalOffset = {};
    if (present) {
        state.offset = input.length;
        if (replace) state.offset = 7;
    }
    try { state.offset = interruptedValue(); } catch {}
    console.log(state.offset);
    return state.offset || 0;
}
console.log(localOffset(new Uint8Array(3), false, true));
console.log(localOffset(new Uint8Array(0), true, false));
console.log(localOffset(new Uint8Array(3), true, false));
console.log(localOffset(new Uint8Array(3), true, true));

interface TreeNode { weight: number; child?: TreeNode }
let childWriteEffects = 0;
function markChildWrite(): number { ++childWriteEffects; return 21; }

function linkedRecords(): number {
    const leaf: TreeNode = { weight: 1 };
    const branch: TreeNode = { child: leaf, weight: 2 };
    const root: TreeNode = { weight: 3, child: branch };
    leaf.weight = 8;
    if (root.child && root.child.child) console.log(root.child.child.weight);
    branch.child!.weight = 12;
    console.log(leaf.weight, !leaf.child);
    try { console.log(leaf.child!.weight); }
    catch { console.log("missing child read"); }
    try { leaf.child!.weight = markChildWrite(); }
    catch { console.log("missing child write", childWriteEffects); }
    return branch.weight + root.weight;
}
console.log(linkedRecords());

interface ParentEntry { weight: number; parent?: ParentEntry }

function walkParents(depth: number): number {
    let current: ParentEntry | undefined = { weight: 2 };
    const first = current;
    for (let index = 0; index < depth; index++) {
        current = { weight: index + 3, parent: current };
    }
    let total = 0;
    while (current !== undefined) {
        total += current.weight;
        if (current === first) {
            console.log("first", current.weight);
            if (depth === 1) break;
        }
        current = current.parent;
    }
    console.log(current === undefined, first.weight);
    try { console.log((current as ParentEntry).weight); }
    catch { console.log("missing parent"); }
    return total;
}

console.log(walkParents(0), walkParents(1), walkParents(3));

function walkParentsThroughHelpers(depth: number): number {
    let current: ParentEntry | undefined = { weight: 2 };
    const push = (weight: number): void => {
        current = { weight, parent: current };
        if (weight === 4) throw new Error("after push");
    };
    const pop = (): number => {
        if (!current) return 0;
        const weight = current.weight;
        current = current.parent;
        return weight;
    };
    const first = current;
    for (let index = 0; index < depth; index++) {
        try { push(index + 3); }
        catch { console.log("push threw", current && current.weight); }
    }
    const total = pop() + pop() + pop() + pop();
    console.log(current === undefined, first.weight);
    return total;
}

console.log(walkParentsThroughHelpers(0), walkParentsThroughHelpers(2), walkParentsThroughHelpers(3));

interface TreeEntry { weight: number; parent?: TreeEntry; children?: TreeEntry[] }

interface LabeledTreeEntry {
    weight: number;
    label?: string;
    parent?: LabeledTreeEntry;
    children?: LabeledTreeEntry[];
}

function observeLinkedLabels(label: string): void {
    const root: LabeledTreeEntry = { weight: 1, children: [] };
    const branch: LabeledTreeEntry = { weight: 2, label, parent: root, children: [] };
    const leaf: LabeledTreeEntry = { weight: 3, label: undefined, parent: branch };
    root.children!.push(branch);
    branch.children!.push(leaf);
    const first = root.children![0];
    const last = branch.children![0];
    console.log(last.parent!.label ?? "missing branch", first.parent!.label ?? "missing root");
    console.log(last.label === undefined, first === branch, last === leaf);
    console.log(Array.isArray(root.children), Array.isArray(leaf.children));
    if (Array.isArray(root.children)) console.log(root.children.length);
}

observeLinkedLabels("title");
observeLinkedLabels("");

function walkGrowingChildren(stop: boolean): number {
    const root: TreeEntry = { weight: 0, children: [] };
    const leaf: TreeEntry = { weight: 1, parent: root };
    root.children!.push(leaf, { weight: 2, parent: root });
    let total = 0;
    for (const child of root.children!) {
        if (child.weight === 1) {
            root.children!.push({ weight: 3, parent: root });
            continue;
        }
        if (stop && child.weight === 3) break;
        total += child.weight;
    }
    try {
        for (const missing of leaf.children!) console.log(missing.weight);
    } catch {
        console.log("missing children during iteration");
    }
    return total;
}

console.log(walkGrowingChildren(false), walkGrowingChildren(true));

function observeSavedParent(label: string): void {
    const root: LabeledTreeEntry = { weight: 1, label, children: [] };
    const child: LabeledTreeEntry = { weight: 2, parent: root };
    root.children!.push(child);
    const first = root.children![0];
    const saved = child.parent!;
    delete child.parent;
    const missing = child.parent!;
    console.log(saved === root, saved.label ?? "missing label", first === child, missing === undefined);
}

observeSavedParent("root");
observeSavedParent("");

interface TaggedTreeEntry { label: string; parent?: TaggedTreeEntry; children?: TaggedTreeEntry[] }

function lookupTreeLabel(index: number): string {
    const labels: string[] = ["computed"];
    console.log("lookup", index);
    return labels[index];
}

function describeTaggedTree(index: number): void {
    const root: TaggedTreeEntry = { label: "", children: [] };
    const child: TaggedTreeEntry = { label: lookupTreeLabel(index), parent: root };
    root.children!.push(child);
    const first = root.children![0];
    console.log(root.label ?? "missing root", first.label ?? "missing child", first === child);
}

describeTaggedTree(0);
describeTaggedTree(10);

function childCount(node: TreeEntry): number { return node.children!.length; }

function markTreeOperand(label: string, value: number): number {
    console.log(label);
    return value;
}

function observeChildren(useMissing: boolean, index: number): number {
    const root: TreeEntry = { children: [], weight: 1 };
    const empty: TreeEntry = { weight: 2, parent: root };
    const branch: TreeEntry = { weight: 3, parent: root, children: [empty] };
    console.log(root.children!.push(empty, branch));
    branch.children!.push({ weight: 4, parent: branch });
    const first = root.children![index];
    if (first) {
        let original: TreeEntry | undefined = root;
        original = first.parent;
        console.log(first.weight, original === root);
    } else console.log("no child");
    const selected: TreeEntry = useMissing ? empty : branch;
    try {
        const child = selected.children![markTreeOperand("index", 0)];
        if (child) console.log("indexed", child.weight);
    } catch { console.log("missing list read"); }
    try {
        selected.children!.push({ weight: markTreeOperand("push argument", 5), parent: selected });
    } catch { console.log("missing push receiver"); }
    try { console.log(childCount(selected)); }
    catch { console.log("missing length receiver"); }
    return branch.children!.length + childCount(root);
}

console.log(observeChildren(false, 1), observeChildren(true, 0.5), observeChildren(false, 100));

function makeChild(parent: TreeEntry, weight: number): TreeEntry {
    const child: TreeEntry = { weight, parent, children: [] };
    parent.children!.push(child);
    return child;
}

function sameTreeNode(node: TreeEntry): TreeEntry { return node; }

function observeReturnedChild(weight: number): number {
    const root: TreeEntry = { weight: 1, children: [] };
    const leaf = sameTreeNode(makeChild(root, weight));
    const first = root.children![0];
    let parent: TreeEntry | undefined = root;
    parent = leaf.parent;
    console.log(first === leaf, parent === root);
    return leaf.weight + childCount(root);
}

console.log(observeReturnedChild(7), observeReturnedChild(-2));

function childAt(root: TreeEntry, index: number): TreeEntry | undefined {
    if (index < 0) return undefined;
    return root.children![index];
}

function forwardChildAt(root: TreeEntry, index: number): TreeEntry | undefined {
    const child = childAt(root, index);
    return child;
}

function checkChildResult(index: number): number {
    const root: TreeEntry = { weight: 1, children: [] };
    const expected = makeChild(root, 7);
    const result = forwardChildAt(root, index);
    console.log(result === expected, result === undefined);
    if (childAt(root, index)) console.log("present");
    try {
        // @ts-expect-error Exercise a write through an undefined return.
        childAt(root, index).weight = markTreeOperand("set child", 5);
    } catch { console.log("missing child write"); }
    try {
        // @ts-expect-error Exercise a read through an undefined return.
        console.log(childAt(root, index).weight);
    } catch { console.log("missing child read"); }
    return expected.weight;
}

console.log(checkChildResult(0), checkChildResult(1), checkChildResult(0.5), checkChildResult(-1));

function detachTreeChild(index: number): number {
    const root: TreeEntry = { weight: 1, children: [] };
    const child = makeChild(root, 7);
    const entry = forwardChildAt(root, index);
    if (entry) console.log(delete entry.parent, !child.parent);
    else console.log("nothing to detach");
    console.log(delete root["children"]);
    try { console.log(childCount(root)); }
    catch { console.log("deleted children"); }
    return child.weight;
}

console.log(detachTreeChild(0), detachTreeChild(1));

function readSavedChildren(root: TreeEntry): number {
    const children = root.children;
    console.log(Array.isArray(children));
    delete root.children;
    let sum = 0;
    // @ts-expect-error Exercise the runtime length check before the loop.
    for (let index = 0; index < children.length; index++) {
        // @ts-expect-error The loop's runtime receiver check runs first.
        sum += children[index].weight;
    }
    return sum;
}

function observeChildAliases(include: boolean): number {
    const root: TreeEntry = { weight: 1, children: [] };
    makeChild(root, 7);
    if (!include) delete root.children;
    const children = root.children;
    try { console.log(readSavedChildren(root)); }
    catch { console.log("missing saved length"); }
    if (Array.isArray(children)) console.log(children.length, children[0].weight);
    try {
        // @ts-expect-error Exercise the index evaluation before the receiver check.
        console.log(children[markTreeOperand("saved child index", 0)].weight);
    } catch { console.log("missing saved child"); }
    return root.weight;
}

console.log(observeChildAliases(true), observeChildAliases(false));

function searchChildren(): number {
    const root: TreeEntry = { weight: 0, children: [] };
    const first = makeChild(root, 7);
    const second = makeChild(root, 7);
    const absent: TreeEntry = { weight: 7, children: [] };
    const saved = root.children;
    if (Array.isArray(saved)) {
        console.log(saved.indexOf(first), saved.indexOf(second), saved.indexOf(absent));
        root.children!.push(first, absent);
        console.log(saved.indexOf(first), saved.indexOf(absent));
    }
    delete root.children;
    try { console.log(root.children!.indexOf(first)); }
    catch { console.log("missing search receiver"); }
    return root.weight;
}

console.log(searchChildren());

function searchParentChildren(): number {
    const root: TreeEntry = { weight: 0, children: [] };
    console.log(root.children ? "present empty list" : "missing empty list");
    const first = makeChild(root, 7);
    const second = makeChild(root, 7);
    const leaf = makeChild(first, 11);
    console.log(first.parent!.children!.indexOf(second), first.parent!.children![0].weight);
    console.log(leaf.parent!.parent!.children!.length);
    if (!first.parent || !first.parent.children) return -1;

    try { console.log(root.parent!.children!.indexOf(first)); }
    catch { console.log("missing parent"); }
    delete root.children;
    try { console.log(first.parent!.children!.indexOf(first)); }
    catch { console.log("missing parent list"); }
    try { console.log(first.parent!.children![markTreeOperand("linked index", 0)].weight); }
    catch { console.log("missing linked index receiver"); }
    return root.weight;
}

console.log(searchParentChildren());

interface NameOptions { filename?: string }

function printFilename(options: NameOptions): number {
    const filename = options.filename;
    console.log(filename === undefined);
    if (!filename) return 0;
    console.log(filename.charCodeAt(0), filename.charCodeAt(filename.length));
    return filename.length;
}

console.log(printFilename({}));
console.log(printFilename({ filename: "" }));
console.log(printFilename({ filename: "a\u00e9" }));
console.log(printFilename({ filename: undefined }));

function filenameLength(options: NameOptions): number {
    const filename = options.filename;
    return filename!.length;
}

console.log(filenameLength({ filename: "" }));
try { console.log(filenameLength({})); }
catch { console.log("missing filename"); }

interface TimestampOptions { mtime?: number | string | Date }

function numericTimestamp(options: TimestampOptions): number {
    const stamp = (options.mtime as number | undefined);
    console.log(stamp === 0, stamp === undefined);
    return stamp || 42;
}

console.log(numericTimestamp({}), numericTimestamp({ mtime: 0 }), numericTimestamp({ mtime: 123 }));
console.log(8 as unknown, "text" as unknown, true as unknown);

function omittedTimestamp(options: TimestampOptions): number {
    const absent = options.mtime != markChildWrite();
    console.log(absent, options.mtime === undefined);
    return (options.mtime as number | undefined) || 17;
}

console.log(omittedTimestamp({}), omittedTimestamp({ mtime: undefined }), childWriteEffects);

function scanRecord(source: Uint8Array, prefix: string): { label: string; bytes: Uint8Array; index: number } {
    for (let i = 0;; ++i) {
        switch (source[i]) {
            case 0: continue;
            default: break;
        }
        const label = prefix + "!";
        return { label, bytes: source, index: i };
    }
}

const scan = scanRecord(new Uint8Array([0, 0, 7]), "match");
console.log(scan.label, scan.index, scan.bytes[scan.index]);

function scanWithExit(source: Uint8Array, stop: boolean, outer: boolean): { bytes: Uint8Array; index: number } {
    finish: {
        for (let i = 0;; ++i) {
            if (outer) break finish;
            if (stop) break;
            return { bytes: source, index: i };
        }
        return { bytes: source, index: 8 };
    }
    return { bytes: source, index: 9 };
}
const exitSource = new Uint8Array([7]);
console.log(scanWithExit(exitSource, false, false).index, scanWithExit(exitSource, true, false).index, scanWithExit(exitSource, false, true).index);

let tupleReads = 0;
function markTupleRead(value: number): number {
    tupleReads = tupleReads * 10 + value;
    return value;
}

function readTupleHeader(bytes: Uint8Array, extended: boolean): readonly [number, string, boolean, number] {
    if (extended) return [markTupleRead(2), "extended", true, markTupleRead(3)] as const;
    return [bytes[0], "short", false, markTupleRead(4)] as const;
}

function readHeaderName(bytes: Uint8Array): number {
    const [method, name] = readTupleHeader(bytes, true);
    return method + name.length;
}

const tupleInput = new Uint8Array([5]);
const [tupleMethod, , tupleExtended, tupleNext] = readTupleHeader(tupleInput, false);
console.log(tupleMethod, tupleExtended, tupleNext, readHeaderName(tupleInput), tupleReads);

function readTupleOffsets(wide: boolean) {
    if (wide) return [10, 20, 30, 1] as const;
    return [1, 2, 3, 0] as const;
}

const [tupleOffset, tupleSize, , tupleWide] = readTupleOffsets(true);
console.log(tupleOffset, tupleSize, tupleWide);

type ScanOptions = { filter?: (value: number) => boolean };

function filterInput(value: number): number {
    console.log("unexpected filter input", value);
    return value;
}

function traceScan(value: number): boolean {
    console.log("scan", value);
    return value > 0;
}

function scanWithOptions(value: number, options?: ScanOptions): number {
    const supplied = options;
    const filter = supplied && supplied.filter;
    if (traceScan(value) && (!filter || filter(filterInput(value)))) return value * 2;
    return 0;
}

console.log(scanWithOptions(3), scanWithOptions(5, undefined), scanWithOptions(-1));

function lineEnding(options: { eol?: string }): string {
    return (options && options.eol) || "\n";
}
console.log(lineEnding({}).length, lineEnding({ eol: "" }).length, lineEnding({ eol: "\r\n" }).length);

function maybeFlags(present: boolean): { enabled: boolean } | undefined {
    return present ? { enabled: false } : undefined;
}
function flagMissing(present: boolean): boolean {
    const flags = maybeFlags(present);
    return (flags && flags.enabled) === undefined;
}
console.log(flagMissing(true), flagMissing(false));

function omittedEnding(options: { width: number; ending?: string }): string {
    const guarded = (options && options.ending) || "default";
    const bare = options.ending ?? "missing";
    return guarded + ":" + bare;
}

console.log(omittedEnding({ width: 5 }));

function suppliedEnding(options: { width: number; ending?: string }): string {
    const guarded = (options && options.ending) || "default";
    const bare = options.ending ?? "missing";
    return guarded + ":" + bare;
}

console.log(suppliedEnding({ width: 5 }), suppliedEnding({ width: 7, ending: "" }));

type Bounds = { offset: number; length: number };

function adjustPresentRange(range: Bounds | undefined): number {
    const adjust = (amount: number): number => range ? range.offset + amount : amount;
    return adjust(3) + adjust(4);
}

function passPresentRange(range: Bounds | undefined): number {
    return adjustPresentRange(range);
}

console.log(passPresentRange({ offset: 21, length: 1 }), passPresentRange({ offset: 2, length: 5 }));

function readMixedRange(range: Bounds | undefined): number {
    const read = (): number => {
        // @ts-expect-error Exercise the runtime receiver check for undefined.
        return range.offset;
    };
    const missing = (): boolean => range === undefined;
    console.log(missing(), (range && range.length) === undefined);
    return read();
}

function passMixedRange(range: Bounds | undefined): number {
    return readMixedRange(range);
}

console.log(passMixedRange({ offset: 17, length: 0 }));
try { passMixedRange(undefined); } catch { console.log("missing range receiver"); }
function chooseRange(include: boolean): number {
    return passMixedRange(include ? { offset: 23, length: 2 } : undefined);
}
console.log(chooseRange(true));
try { chooseRange(false); } catch { console.log("missing chosen range receiver"); }

type ScoreOptions = { enabled: boolean; weight: number };

function nextDefaultScore(options: ScoreOptions = sharedScoreOptions): number {
    options.weight = options.weight + 1;
    return options.enabled ? options.weight : options.weight * 2;
}

console.log(nextDefaultScore({ enabled: true, weight: 2 }));
try { nextDefaultScore(); } catch { console.log("default is not initialized"); }
const sharedScoreOptions: ScoreOptions = { enabled: false, weight: 5 };

function missingScoreArgument(): number {
    console.log("evaluate missing score argument");
    return 7;
}

console.log(nextDefaultScore(), nextDefaultScore(undefined), nextDefaultScore(void missingScoreArgument()));
console.log(sharedScoreOptions.weight);

function nextLiteralScore(options: ScoreOptions = { enabled: true, weight: 7 }): number {
    options.weight = options.weight + 1;
    return options.enabled ? options.weight : 0;
}

const suppliedScoreOptions: ScoreOptions = { enabled: true, weight: 13 };
console.log(nextLiteralScore(), nextLiteralScore(), nextLiteralScore(suppliedScoreOptions));
console.log(suppliedScoreOptions.weight);

function defaultIncludeEnd(): boolean {
    console.log("default boundary");
    return true;
}

function rangeEndsAt(range: Bounds, offset: number, includeEnd = defaultIncludeEnd()): boolean {
    return includeEnd && range.offset + range.length === offset;
}

function checkRangeDefaults(): void {
    const range: Bounds = { offset: 3, length: 4 };
    console.log(rangeEndsAt(range, 7), rangeEndsAt(range, 7, false), rangeEndsAt(range, 7, true));
    console.log(rangeEndsAt(range, 7, void console.log("evaluate missing boundary")));
}

checkRangeDefaults();

function readWordView(values: Uint16Array): number {
    return values.length ? values[0] + values.length : 100;
}

function readWordViewOptions(options?: { words?: Uint16Array | null }): number {
    if (options && options.words) return readWordView(options.words);
    return 0;
}

const viewWords = new Uint16Array(3);
viewWords[0] = 700;
viewWords[1] = 800;
console.log(readWordView(viewWords),
    readWordViewOptions({ words: viewWords.subarray(1) }),
    readWordViewOptions({ words: viewWords }),
    readWordViewOptions({ words: null }),
    readWordViewOptions({ words: viewWords.subarray(3) }),
    readWordViewOptions());

interface OptionalRecordItem { value: number }

function resetPrevious(value: number): number {
    const item: OptionalRecordItem = { value: 0 };
    let previous: OptionalRecordItem | undefined = undefined;
    if (value > 0) {
        item.value = value;
        previous = item;
    }
    const copy = previous;
    previous = undefined;
    if (copy === undefined) return -1;
    copy.value = value + 1;
    return previous === undefined ? item.value : -2;
}

function reportAssignment(): number {
    console.log("evaluated field assignment");
    return 9;
}

function uncheckedPrevious(present: boolean): number {
    let previous: OptionalRecordItem | undefined = undefined;
    if (present) previous = { value: 1 };
    // @ts-ignore: exercise unchecked access to a missing record.
    previous.value = reportAssignment();
    // @ts-ignore: exercise unchecked access to a missing record.
    return previous.value;
}

console.log(resetPrevious(0), resetPrevious(8));
console.log(uncheckedPrevious(true));
try { uncheckedPrevious(false); } catch { console.log("missing previous record"); }

interface NestedRecordComponent { count: number; }
interface NestedRecordPath { position: number; last?: NestedRecordComponent; }
class NestedRecordBuilder {
    push(path: NestedRecordPath, next: NestedRecordComponent): NestedRecordPath {
        return { position: path.position + 1, last: next };
    }
}
function nestedRecordCount(path: NestedRecordPath): number {
    const last = path.last;
    return last ? last.count : 0;
}
function uncheckedNestedRecord(path: NestedRecordPath): number {
    const last = path.last;
    return last!.count;
}
const nestedRecordBuilder = new NestedRecordBuilder();
const nestedRecordSeed: NestedRecordPath = { position: 0, last: undefined };
const nestedRecordOmitted: NestedRecordPath = { position: 0 };
const nestedRecordComponent: NestedRecordComponent = { count: 2 };
const nestedRecordEnd = nestedRecordBuilder.push(nestedRecordSeed, nestedRecordComponent);
const nestedRecordFresh: NestedRecordPath = { position: 2, last: { count: 7 } };
nestedRecordComponent.count = 4;
console.log(nestedRecordCount(nestedRecordSeed), nestedRecordCount(nestedRecordOmitted), nestedRecordEnd.position,
    nestedRecordCount(nestedRecordEnd), nestedRecordCount(nestedRecordFresh), uncheckedNestedRecord(nestedRecordEnd));
try { uncheckedNestedRecord(nestedRecordSeed); } catch { console.log("missing nested record"); }

interface LinkedStep { count: number; priorStep?: LinkedStep; }
interface LinkedPosition { offset: number; currentStep: LinkedStep | undefined; }
function advanceLinkedPosition(position: LinkedPosition, coalesce: boolean): LinkedPosition {
    const last = position.currentStep;
    if (last && coalesce) {
        return { offset: position.offset + 1, currentStep: { count: last.count + 1, priorStep: last.priorStep } };
    }
    return { offset: position.offset + 1, currentStep: { count: 1, priorStep: last } };
}
function inspectLinkedPosition(position: LinkedPosition, bump: boolean): void {
    const last = position.currentStep;
    if (last && last.priorStep && bump) last.priorStep.count = last.priorStep.count + 5;
    console.log(position.offset, last ? last.count : 0, last && last.priorStep ? last.priorStep.count : 0);
}
const linkedStart: LinkedPosition = { offset: 0, currentStep: undefined };
const linkedFirst = advanceLinkedPosition(linkedStart, false);
const linkedMerged = advanceLinkedPosition(linkedFirst, true);
const linkedSecond = advanceLinkedPosition(linkedMerged, false);
const linkedMergedAgain = advanceLinkedPosition(linkedSecond, true);
inspectLinkedPosition(linkedMergedAgain, true);
inspectLinkedPosition(linkedFirst, false);
inspectLinkedPosition(linkedMerged, false);
inspectLinkedPosition(linkedSecond, false);

console.log(linkedSecond.currentStep!.priorStep!.count,
    linkedMergedAgain.currentStep!.priorStep === linkedMerged.currentStep,
    linkedMergedAgain.currentStep === linkedSecond.currentStep,
    linkedFirst.currentStep!.priorStep === linkedMerged.currentStep!.priorStep);
try { console.log(linkedStart.currentStep!.priorStep!.count); }
catch { console.log("missing intermediate step"); }

interface SparsePathRecord { position: number; }
function sparseRecordKeys(index: number): void {
    const numbers: number[] = [0];
    const missing = numbers[index];
    const paths: (SparsePathRecord | undefined)[] = [{ position: 1 }, , { position: 9 }];
    const save = (key: number, position: number): void => {
        paths[key] = { position };
    };
    save(missing, 2);
    save(0 / 0, 3);
    save(-0, 4);
    save(-2, 5);
    save(2.5, 6);
    save(1 / 0, 7);
    save(-1 / 0, 8);
    const absentKey = paths[missing];
    const nanKey = paths[(0 / 0) * -1];
    const zeroKey = paths[0];
    const negativeKey = paths[-2];
    const fractionalKey = paths[2.5];
    const infiniteKey = paths[1 / 0];
    const negativeInfiniteKey = paths[-1 / 0];
    paths[-2] = undefined;
    const cleared = paths[-2];
    const untouched = paths[1];
    const afterHole = paths[2];
    console.log(absentKey ? absentKey.position : 0, nanKey ? nanKey.position : 0,
        zeroKey ? zeroKey.position : 0, negativeKey ? negativeKey.position : 0,
        fractionalKey ? fractionalKey.position : 0, infiniteKey ? infiniteKey.position : 0,
        negativeInfiniteKey ? negativeInfiniteKey.position : 0, cleared === undefined, untouched === undefined,
        afterHole ? afterHole.position : 0);
}
sparseRecordKeys(12);

function checkSparsePath(index: number, limit: number): string {
    const paths: (SparsePathRecord | undefined)[] = [{ position: 1 }];
    paths[2] = { position: 9 };
    paths[3] = undefined;
    const path = paths[index];
    const allowed = path && (console.log("checking", index), path.position + 1 < limit);
    if (allowed === undefined) return "missing";
    return allowed === false ? "no" : "yes";
}

console.log(checkSparsePath(0, 5), checkSparsePath(2, 5), checkSparsePath(3, 5), checkSparsePath(-1, 5));

interface IndexedChild { size: number; }
interface IndexedParent { position: number; child?: IndexedChild; }

function indexedParentKey(key: number): number {
    console.log("index", key);
    return key;
}

function indexedParentOffset(): number {
    console.log("offset");
    return 1;
}

class IndexedParentReader {
    read(child: IndexedChild | undefined, offset: number): number {
        return child ? child.size + offset : -1;
    }

    run(key: number): number {
        const parents: IndexedParent[] = [{ position: 0, child: { size: 7 } }];
        parents[2] = { position: 2, child: undefined };
        parents[10] = parents[0];
        return this.read(parents[indexedParentKey(key)].child, indexedParentOffset());
    }
}

const indexedParentReader = new IndexedParentReader();
console.log(indexedParentReader.run(0), indexedParentReader.run(2), indexedParentReader.run(10));
try { indexedParentReader.run(5); } catch { console.log("missing indexed parent"); }

interface JoinedRecord<T> { count: number; text?: T; }

class GenericRecordJoiner<T, V> {
    join(parts: T[]): V {
        return (parts as string[]).join("") as unknown as V;
    }

    private stitch(parts: T[]): V {
        return this.join(parts);
    }

    build(parts: T[]): JoinedRecord<V>[] {
        const records: JoinedRecord<V>[] = [];
        records.push({ count: 1 });
        const first = records[0];
        first.text = this.stitch(parts);
        return records;
    }
}

class LineRecordJoiner extends GenericRecordJoiner<string, string> {}
const recordJoiner = new LineRecordJoiner();
console.log(recordJoiner.build(["a", "b"])[0].text, recordJoiner.build([])[0].text === "");

function capturedOptionsRecord(): void {
    const change = (count: number): void => { options.count = count; };
    const options = { count: 0 };
    change(9);
    console.log(options.count);
}
capturedOptionsRecord();

interface ReplaceablePart { size: number; previous?: ReplaceablePart; }
interface ReplaceablePointer { index: number; part?: ReplaceablePart; }
function replacePart(pointer: ReplaceablePointer, nextSize: number): void {
    pointer.part = { size: nextSize, previous: pointer.part };
}
function clearPart(pointer: ReplaceablePointer): void {
    pointer.part = undefined;
}
function partSize(pointer: ReplaceablePointer): number {
    const part = pointer.part;
    return part ? part.size : 0;
}
const originalPart: ReplaceablePart = { size: 2 };
const partPointer: ReplaceablePointer = { index: 0, part: originalPart };
const partPointerAlias = partPointer;
replacePart(partPointer, 5);
originalPart.size = 7;
console.log(partSize(partPointerAlias), partPointerAlias.part!.previous!.size);
clearPart(partPointerAlias);
console.log(partSize(partPointer));

interface StartingPart { size: number; previous?: StartingPart; }
interface StartingPointer { offset: number; currentPart: StartingPart | undefined; }
function createStartingPart(pointer: StartingPointer): StartingPointer {
    const previous = pointer.currentPart;
    return {
        offset: pointer.offset + 1,
        currentPart: { size: previous ? previous.size + 1 : 3, previous }
    };
}
const startingPointer: StartingPointer = { offset: 1, currentPart: undefined };
const createdPointer = createStartingPart(startingPointer);
console.log(createdPointer.offset, createdPointer.currentPart!.size);

interface CollectedLink { count: number; priorLink?: CollectedLink; label?: string; }
function describeLink(count: number): string {
    return count === 1 ? "first" : "later";
}
class LinkCollector {
    collect(cursor: CollectedLink | undefined): CollectedLink[] {
        const collected: CollectedLink[] = [];
        let next;
        while (cursor) {
            collected.push(cursor);
            next = cursor.priorLink;
            delete cursor.priorLink;
            cursor = next;
        }
        for (let i = 0; i < collected.length; i++) {
            const link = collected[i];
            link.label = describeLink(link.count);
        }
        return collected;
    }
}
const collectionStart: CollectedLink = { count: 1 };
const collectionEnd: CollectedLink = { count: 2, priorLink: collectionStart };
const linkCollector = new LinkCollector();
const collectedLinks = linkCollector.collect(collectionEnd);
collectionStart.count = 5;
for (const link of collectedLinks) console.log(link.count, link.label);
console.log(collectionStart.label);
console.log(collectionEnd.priorLink ? "still linked" : "unlinked");
console.log(linkCollector.collect(collectionStart.priorLink).length);

function reverseRecordAliases(): void {
    const records = [{ count: 1 }, { count: 2 }];
    const alias = records;
    const reversed = records.reverse();
    reversed.push({ count: 3 });
    console.log(alias.length, alias[0].count, alias[1].count, records[2].count);
}
reverseRecordAliases();
const moduleReverseRecords = [{ count: 4 }, { count: 5 }];
moduleReverseRecords.reverse();
console.log(moduleReverseRecords[0].count);

function iterateGrowingRecords(): void {
    const records: { count: number }[] = [{ count: 1 }];
    for (const record of records) {
        if (record.count === 1) {
            records.push({ count: 2 }, { count: 3 });
            continue;
        }
        console.log(record.count);
        break;
    }
    console.log(records.length);
}
iterateGrowingRecords();

interface TextRecord { label?: string }

function updateLabel(label: string, clear: boolean): string {
    const record: TextRecord = { label: "seed" };
    const alias = record;
    record.label = label;
    if (clear) record.label = undefined;
    return alias.label === undefined ? "missing" : "[" + alias.label + "]";
}

function updateLiteralLabel(replace: boolean): number {
    const record = { label: "seed" };
    record.label = replace ? "new" : "";
    return record.label.length;
}

console.log(updateLabel("", false), updateLabel("new", false), updateLabel("old", true));
console.log(updateLiteralLabel(false), updateLiteralLabel(true));

type PatchLines = { hunks: { lines: string[] }[] };

function markLine(line: string): string {
    console.log("line", line);
    return line;
}

function measurePatchLines(patch: PatchLines, limit: number, options: { bonus?: number } = {}): number {
    const hunks = patch.hunks;
    function measure(lines: string[], index: number): number {
        if (index >= limit || index >= lines.length) return 0;
        return lines[index].length + measure(lines, index + 1);
    }
    let total = options.bonus || 0;
    for (let index = 0; index < hunks.length; index++) {
        const hunk = hunks[index];
        total += measure(hunk.lines, 0);
    }
    return total;
}

console.log(measurePatchLines({ hunks: [
    { lines: [markLine("one"), markLine("two")] },
    { lines: [markLine("three")] }
] }, 2));
const patchLines: PatchLines = { hunks: [{ lines: [markLine("four"), markLine("five")] }] };
const savedPatchLines = patchLines;
console.log(measurePatchLines(savedPatchLines, 1, undefined), measurePatchLines(savedPatchLines, 2, {}));

function chooseRecord(text: string, skipThrough: number): number {
    function attempt(position: number): { selected: number } | undefined {
        console.log("attempt", position);
        if (position === 0) return (text && (attempt(1) || attempt(2))) || attempt(3);
        if (position <= skipThrough) return undefined;
        return { selected: position };
    }
    const result = attempt(0);
    return result ? result.selected : -1;
}

console.log(chooseRecord("line", 0), chooseRecord("line", 1), chooseRecord("", 1), chooseRecord("line", 3));

type LineMatch = { line: string; index: number };

function pickLine(index: number): LineMatch | undefined {
    if (index < 0 || index > 1) return undefined;
    if (index === 0) return { line: "first", index };
    return { line: "later", index };
}

function searchLines(count: number, check: boolean): string {
    let match: LineMatch | undefined = undefined;
    for (let index = 0; index < count; index++) match = pickLine(index - 1);
    if (!check) return (match as LineMatch).line;
    return match ? match.line : "none";
}

console.log(searchLines(0, true), searchLines(1, true), searchLines(2, true), searchLines(3, true), searchLines(4, true));
try { searchLines(0, false); } catch { console.log("missing line"); }
