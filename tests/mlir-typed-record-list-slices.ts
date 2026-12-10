export {};

type Entry = { code: number; length: number };

const base: Entry[] = [{ code: 2, length: 3 }];
function readFixed(): number {
    const snapshot = base.slice();
    return snapshot[0].length;
}
console.log(readFixed());

function work(count: number): number {
    const original: Entry[] = [];
    for (let i = 0; i < count; ++i) original.push({ code: i + 1, length: i + 5 });
    const snapshot = original.slice();
    original.push({ code: 20, length: 9 });
    snapshot.push({ code: 30, length: 10 });
    const early = snapshot.slice();
    snapshot.push({ code: 40, length: 11 });
    console.log(original.length, snapshot.length, early.length);
    console.log(original[count].code, snapshot[count].code, early[count].length);
    if (count > 0) console.log(original[0] === snapshot[0], snapshot[0] === early[0]);
    return early[count + 1].code;
}

try { console.log(work(3)); } catch { console.log("missing"); }
try { console.log(work(0)); } catch { console.log("missing"); }

function sortLeaves(): number {
    const leaves: Entry[] = [
        { code: 0, length: 5 }, { code: 1, length: 2 }, { code: 2, length: 5 },
        { code: 3, length: 1 }, { code: 4, length: 5 }
    ];
    const sorted = leaves.slice();
    sorted.sort((a: Entry, b: Entry): number => a.length - b.length);
    console.log(sorted[0].code, sorted[1].code, sorted[2].code, sorted[3].code, sorted[4].code);
    console.log(leaves[0].code, leaves[1].code, leaves[2].code, leaves[3].code, leaves[4].code);
    console.log(sorted[2] === leaves[0], sorted[3] === leaves[2]);
    sorted.sort((a: Entry, b: Entry): number => NaN);
    sorted.sort((a: Entry, b: Entry): number => -0);
    console.log(sorted[2].code, sorted[3].code, sorted[4].code);
    return sorted.length;
}
console.log(sortLeaves());

function sortSmall(count: number): number {
    const leaves: Entry[] = [];
    if (count > 0) leaves.push({ code: 0, length: 5 });
    leaves.sort((a: Entry, b: Entry): number => a.length - b.length);
    return leaves.length;
}
console.log(sortSmall(0), sortSmall(1));

function sortWithTieBreaker(): number {
    const items: Entry[] = [
        { code: 2, length: 8 }, { code: 1, length: 5 },
        { code: 2, length: 3 }, { code: 2, length: 3 },
    ];
    const earlier = items[2];
    items.sort((left: Entry, right: Entry): number => {
        const difference = left.code - right.code;
        if (difference === 0) return left.length - right.length;
        return difference;
    });
    console.log(items[0].code, items[1].length, items[1] === earlier, items[3].length);
    return items.length;
}
console.log(sortWithTieBreaker());

function sortCopy(): number {
    const original: Entry[] = [{ code: 8, length: 1 }, { code: 2, length: 3 }];
    let sorted = original.slice(0).sort((a: Entry, b: Entry): number => a.code - b.code);
    const same = sorted.sort((a: Entry, b: Entry): number => a.length - b.length);
    console.log(original[0].code, sorted[0].code, same[1] === sorted[1]);
    return same.length;
}
console.log(sortCopy());

function collectEntries(first: number): number {
    const entries: Entry[] = [];
    const skipped: Entry[] = [];
    let skip = false;
    const markSkipped = (): void => { skip = true; };
    const append = (code: number): void => {
        if (skip) skipped.push({ code, length: code + 2 });
        else entries.push({ code, length: code + 1 });
    };
    append(first);
    markSkipped();
    append(first + 10);
    append(first + 20);
    console.log(entries.length, skipped.length, entries[0].length);
    return entries.length + skipped.length;
}
console.log(collectEntries(2), collectEntries(30));

type Edit = { offset: number; length: number; content: string };

function collectEdits(early: boolean, content: string): Edit[] {
    const edits: Edit[] = [];
    const append = (offset: number): void => {
        edits.push({ offset, length: 3, content });
    };
    append(0);
    if (early) return edits;
    append(4);
    return edits;
}

const firstEdits = collectEdits(true, "first");
const firstAlias = firstEdits;
const secondEdits = collectEdits(false, "second");
console.log(firstEdits[0].content, firstAlias.length);
console.log(secondEdits[1].offset, secondEdits[0].content, secondEdits.length);
console.log(collectEdits(false, "inline")[1].length);

function summarizeEdits(offset: number, edits: Edit[]): number {
    let copy = edits.slice(0).sort((a: Edit, b: Edit): number => {
        const difference = a.offset - b.offset;
        if (difference === 0) return a.length - b.length;
        return difference;
    });
    let summary = offset;
    for (let i = copy.length - 1; i >= 0; --i) {
        summary = summary * 10 + copy[i].content.length;
    }
    return summary;
}
console.log(summarizeEdits(1, collectEdits(true, "one")));
console.log(summarizeEdits(2, collectEdits(false, "four")));

function selectEditList(edits: Edit[], makeCopy: boolean): Edit[] {
    if (!makeCopy) return edits;
    const sorted = edits.slice(0).sort((a: Edit, b: Edit): number => b.offset - a.offset);
    return sorted;
}

function checkSelectedList(makeCopy: boolean): number {
    const original: Edit[] = [
        { offset: 0, length: 3, content: "first" },
        { offset: 4, length: 3, content: "second" },
    ];
    const selected = selectEditList(original, makeCopy);
    selected.push({ offset: 8, length: 1, content: "last" });
    console.log(original.length, selected.length, original[0].offset, selected[0].offset);
    return original.length;
}
console.log(checkSelectedList(true), checkSelectedList(false));

function traceEditFlag(early: boolean): boolean {
    console.log("edit flag", early);
    return early;
}

function traceEditContent(content: string): string {
    console.log("edit content", content);
    if (content === "stop") throw new Error("stop editing");
    return content;
}

function forwardEdits(early: boolean, content: string): Edit[] {
    return collectEdits(traceEditFlag(early), traceEditContent(content));
}

function forwardAgain(content: string): Edit[] {
    return forwardEdits(false, content);
}

const forwardedEdits = forwardAgain("wrapped");
console.log(forwardedEdits.length, forwardedEdits[1].content);
try { console.log(forwardAgain("stop").length); } catch { console.log("forwarded edit failed"); }

type HuffmanLeaf = { s: number; f: number };

function sortByCodeLength(): number {
    const leaves: HuffmanLeaf[] = [{ s: 0, f: 2 }, { s: 1, f: 3 }, { s: 2, f: 1 }, { s: 3, f: 3 }];
    const copied: HuffmanLeaf[] = leaves.slice();
    const lengths: Uint16Array = new Uint16Array(4);
    lengths[1] = 7;
    lengths[2] = 7;
    lengths[3] = 7;
    copied.sort((a: HuffmanLeaf, b: HuffmanLeaf): number => lengths[b.s] - lengths[a.s] || a.f - b.f);
    console.log(copied[0].s, copied[1].s, copied[2].s, copied[3].s, leaves[0].s);
    lengths[0] = 9;
    lengths[2] = 0;
    copied.sort((a: HuffmanLeaf, b: HuffmanLeaf): number => lengths[b.s] - lengths[a.s] || a.f - b.f);
    console.log(copied[0].s, copied[1].s, copied[2].s, copied[3].s, leaves[0].s);
    return copied.length;
}

console.log(sortByCodeLength());

interface LinkedLeaf { s: number; f: number; child?: LinkedLeaf; right?: LinkedLeaf }
function sortLinkedLeaves(): number {
    const leaf: LinkedLeaf = { s: 0, f: 4 };
    const alias = leaf;
    const nodes: LinkedLeaf[] = [alias, { s: 1, f: 2, child: leaf }];
    nodes.push({ s: 2, f: 2 });
    const copied = nodes.slice();
    const lengths = new Uint16Array([0, 7, 7]);
    nodes.sort((a, b) => lengths[b.s] - lengths[a.s] || a.f - b.f);
    leaf.f = 11;
    console.log(nodes[0].s, nodes[1].s, copied[0].f, copied[1].s);
    if (nodes[0].child) console.log(nodes[0].child.f);
    try { console.log(!nodes[4].child); } catch { console.log("missing list element"); }
    return nodes.length;
}
console.log(sortLinkedLeaves());

const moduleLeaf: Entry = { code: 31, length: 1 };
const moduleAliases: Entry[] = [moduleLeaf];
console.log(moduleAliases.length, moduleAliases[0].code);

let aliasWriteEffects = 0;
function nextAliasWeight(): number { return ++aliasWriteEffects + 20; }

function replaceAlias(index: number): number {
    const leaf: LinkedLeaf = { s: 0, f: 2 };
    const nodes: LinkedLeaf[] = [leaf, { s: 1, f: 3, child: leaf }];
    let current = nodes[0], other = nodes[1];
    const snapshot = current;
    current = nodes[index];
    other = current;
    const alias = other;
    const branch: LinkedLeaf = { s: 2, f: 4, child: current };
    if (alias) console.log(alias.f);
    try { console.log(alias.f); } catch { console.log("missing alias read"); }
    try { alias.f = nextAliasWeight(); }
    catch { console.log("missing alias write", aliasWriteEffects); }
    current = nodes[0];
    console.log(current.f, snapshot.f);
    return branch.child ? branch.child.f : -1;
}
console.log(replaceAlias(1), replaceAlias(9));

function replaceListElement(): number {
    const nodes: LinkedLeaf[] = [];
    nodes.push({ s: 0, f: 2 }, { s: 1, f: 3 });
    const copy = nodes.slice();
    const old = nodes[1];
    nodes[1] = { s: 2, f: 5, child: old };
    old.f = 11;
    console.log(nodes.length, nodes[1].f, copy[1].f);
    return nodes[1].child ? nodes[1].child.f : -1;
}
console.log(replaceListElement());

function replaceDenseRecord(): number {
    const items: Entry[] = [{ code: 1, length: 2 }];
    items[0] = { code: 3, length: 4 };
    return items[0].code;
}
console.log(replaceDenseRecord());

function assignLengths(node: LinkedLeaf, lengths: Uint16Array, depth: number): number {
    return node.s === -1
        ? Math.max(assignLengths(node.child!, lengths, depth + 1), assignLengths(node.right!, lengths, depth + 1))
        : (lengths[node.s] = depth);
}

function mergeWeights(weights: Uint16Array): number {
    const nodes: LinkedLeaf[] = [];
    for (let i = 0; i < weights.length; ++i) {
        if (weights[i]) nodes.push({ s: i, f: weights[i] });
    }
    const size = nodes.length;
    if (!size) return 0;
    if (size === 1) return nodes[0].f;
    nodes.sort((a, b) => a.f - b.f);
    nodes.push({ s: -1, f: 25001 });
    let left = nodes[0], right = nodes[1], head = 0, write = 1, tail = 2;
    nodes[0] = { s: -1, f: left.f + right.f, child: left, right };
    while (write !== size - 1) {
        left = nodes[nodes[head].f < nodes[tail].f ? head++ : tail++];
        right = nodes[head !== write && nodes[head].f < nodes[tail].f ? head++ : tail++];
        nodes[write++] = { s: -1, f: left.f + right.f, child: left, right };
    }
    const lengths = new Uint16Array(weights.length);
    const depth = assignLengths(nodes[write - 1], lengths, 0);
    console.log(lengths[0], lengths[1]);
    return depth;
}
console.log(mergeWeights(new Uint16Array()), mergeWeights(new Uint16Array([3])),
    mergeWeights(new Uint16Array([4, 5])), mergeWeights(new Uint16Array([2, 8, 1, 3, 1, 9])));

function checkedLength(value: number): number {
    if (value === 2) throw new Error("stop");
    return value;
}

function replaceUntilThrow(count: number): number {
    const items: Entry[] = [];
    for (let i = 0; i < count; ++i) items.push({ code: i, length: 0 });
    const size = items.length;
    let skip = true;
    let write = 0;
    try {
        while (write < size) {
            if (skip) { skip = false; continue; }
            items[write++] = { code: write, length: checkedLength(write) };
        }
    } catch { console.log(write, items[0].code, items[1].code); }
    return write;
}
console.log(replaceUntilThrow(0), replaceUntilThrow(3));

const walkWeight = (node: LinkedLeaf, added: number): number =>
    node.s < 0 ? walkWeight(node.child!, added + 1) : node.f + added;

let visits = 0;
function nextVisit(): number { return ++visits; }

function walkChild(parent: LinkedLeaf): number {
    return walkWeight(parent.child!, nextVisit());
}

function walkList(): number {
    const leaf: LinkedLeaf = { s: 0, f: 4 };
    const branch: LinkedLeaf = { s: -1, f: 6, child: leaf };
    const root: LinkedLeaf = { s: -1, f: 8, child: branch };
    const nodes: LinkedLeaf[] = [leaf, branch, root];
    const score = walkWeight(nodes[2], 0);
    console.log(walkChild(nodes[1]));
    try { walkChild(nodes[0]); } catch { console.log("missing child", visits); }
    try { walkChild(nodes[9]); } catch { console.log("missing parent", visits); }
    return score;
}
console.log(walkList());

function assignOptionalWeight(index: number): number {
    const weights = new Uint16Array([9]);
    const child: LinkedLeaf = { s: 0, f: 1 };
    const parent: LinkedLeaf = { s: -1, f: 2, child };
    parent.child!.f = weights[index];
    console.log(child.f, parent.child!.f);
    return parent.s;
}
assignOptionalWeight(0);
assignOptionalWeight(9);

type MappedCell = { text: string; width: number };

function mapCells(csv: string, padding: number): number {
    const cells = csv.split(",");
    const row: MappedCell[] = cells.map((cell: string, index: number): MappedCell => {
        return { text: cell, width: padding + index };
    });
    const first = row[0];
    first.width = 42;
    console.log(first.text, first.width, row[1].width);
    return first.text.length + row[1].width;
}
console.log(mapCells("one,two", 5), mapCells("x,y", 1));

function mappedIndex(index: number, stop: number): number {
    console.log("visit", index);
    if (index === stop) throw new Error("stop mapping");
    return index;
}

function mapWithEffects(text: string, stop: number): number {
    const row: MappedCell[] = text.split("").map((cell: string, index: number): MappedCell => ({
        text: cell,
        width: mappedIndex(index, stop),
    }));
    if (row.length === 0) return 0;
    return row[0].text.charCodeAt(0) + row.length;
}
console.log(mapWithEffects("", -1));
try { console.log(mapWithEffects("abc", 1)); } catch { console.log("stopped"); }
console.log(mapWithEffects("\uD83D\uDE00", -1));

const denseSeparators = { field: /[|;]/ };
function makeDenseRow(text: string, count: number): string[] {
    const cells = text.split(denseSeparators.field);
    if (cells.length > count) cells.splice(count);
    while (cells.length < count) cells.push("");
    for (let i = 0; i < cells.length; i++) cells[i] = cells[i].trim();
    return cells;
}

function scoreDenseRow(text: string, count: number): number {
    const cells = makeDenseRow(text, count);
    const row: MappedCell[] = cells.map((cell: string, index: number): MappedCell => ({ text: cell, width: index }));
    let total = 0;
    for (let i = 0; i < row.length; i++) total += row[i].text.length + row[i].width;
    return total;
}
console.log(scoreDenseRow(" a | b ; c ", 0), scoreDenseRow(" a | b ; c ", 2), scoreDenseRow(" z ", 4));

function nestedCellIndex(): number {
    console.log("evaluate column");
    return 1.5;
}
function collectRows(first: string, second: string, padding: number): number {
    const rows: MappedCell[][] = [];
    rows.push(
        makeDenseRow(first, 2).map((text: string, index: number): MappedCell => ({ text, width: index + padding })),
        makeDenseRow(second, 1).map((text: string, index: number): MappedCell => ({ text, width: index + padding })),
    );
    const firstCell = rows[0][0];
    firstCell.width = 42;
    console.log(rows.length, rows[0].length, rows[1].length, rows[0][0].width, rows[1][0].width);
    try { console.log(rows[-1][nestedCellIndex()].text); }
    catch { console.log("missing row for index"); }
    try { console.log(rows[1.5].length); }
    catch { console.log("missing row for length"); }
    return rows[0][1].text.length + rows[1][0].width;
}
console.log(collectRows("a|title", "b", 3), collectRows("one|two", "", 1));

function missingNestedCell(): boolean {
    const rows: MappedCell[][] = [];
    rows.push("a".split("|").map((text: string, index: number): MappedCell => ({ text, width: index })));
    return rows[0][nestedCellIndex()] === undefined;
}
console.log(missingNestedCell());

type RowHolder = { leading: string; rows: MappedCell[][]; trailing: string };
function traceRowLabel(value: string): string {
    console.log("initialize", value);
    return value;
}
function populateRowFields(): number {
    const left: RowHolder = { leading: traceRowLabel("left"), rows: [], trailing: traceRowLabel("end left") };
    const right: RowHolder = { leading: traceRowLabel("right"), rows: [], trailing: traceRowLabel("end right") };
    left.rows.push("one|two".split("|").map((text: string, index: number): MappedCell => ({ text, width: index })));
    right["rows"].push("three".split("|").map((text: string, index: number): MappedCell => ({ text, width: index })));
    console.log(left.leading, left.trailing, right.leading, right.trailing);
    console.log(left.rows[0][1].text, right.rows[0][0].text, left.rows[0].length, right.rows[0].length);
    try { console.log(left.rows[1][nestedCellIndex()].width); }
    catch { console.log("missing field row"); }
    return left.rows.length + right.rows.length;
}
console.log(populateRowFields());

function returnRowField(text: string, mode: number): RowHolder | undefined {
    if (mode === 0) return;
    if (mode === 1) return undefined;
    const item: RowHolder = { leading: "start", rows: [], trailing: "end" };
    item.rows.push(text.split("|").map((text: string, index: number): MappedCell => ({ text, width: index + mode })));
    return item;
}

const returnedRows = returnRowField("one|two", 2);
const returnedAlias = returnedRows;
const independentRows = returnRowField("three", 3);
if (returnedAlias && independentRows) {
    const cell = returnedAlias.rows[0][0];
    cell.width = 42;
    if (returnedRows) console.log(returnedRows.rows[0][0].width, independentRows.rows[0][0].width);
    console.log(returnedAlias.leading, independentRows.rows[0][0].text);
}
console.log(returnRowField("", 0) === undefined, returnRowField("", 1) === undefined);
const absentRows = returnRowField("", 1);
try {
    // @ts-expect-error Exercise the undefined receiver in the emitted code.
    console.log(absentRows.rows.length);
} catch { console.log("missing named holder"); }
try {
    // @ts-expect-error Exercise an undefined receiver directly from a call.
    console.log(returnRowField("", 0).rows.length);
} catch { console.log("missing returned holder"); }
try {
    // @ts-expect-error Exercise the module binding's temporal dead zone.
    console.log(laterRows.rows.length);
} catch { console.log("holder before initialization"); }
const laterRows = returnRowField("later", 4);
if (laterRows) console.log(laterRows.rows[0][0].text);

type HeaderCell = { label: string };
type Table = { header: HeaderCell[]; rows: MappedCell[][]; footer: HeaderCell[] };
function makeTable(text: string, present: boolean): Table | undefined {
    if (!present) return;
    const item: Table = { header: [], rows: [], footer: [] };
    for (const label of makeDenseRow(text, 2)) item.header.push({ label });
    item.footer.push({ label: "footer" });
    item.rows.push(makeDenseRow(text, 2).map((text: string, index: number): MappedCell => ({ text, width: index })));
    return item;
}
const firstTable = makeTable("one|two", true);
const secondTable = makeTable("three", true);
if (firstTable && secondTable) {
    console.log(firstTable.header[0].label, firstTable.footer[0].label, secondTable.header[0].label);
    console.log(firstTable.header.length, firstTable.rows[0][1].text, firstTable.rows[0][1].width);
    console.log(firstTable.header[4] === undefined, firstTable.rows[0][4] === undefined);
}
try {
    // @ts-expect-error Exercise evaluation order with a missing holder.
    console.log(makeTable("", false).header[nestedCellIndex()].label);
} catch { console.log("missing table before index"); }
